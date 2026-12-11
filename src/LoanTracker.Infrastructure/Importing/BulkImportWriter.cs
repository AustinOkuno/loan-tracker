namespace LoanTracker.Infrastructure.Importing;

using LoanTracker.Domain.Entities;
using LoanTracker.Infrastructure.Persistence;
using LoanTracker.Ingestion.Abstractions;
using Npgsql;
using NpgsqlTypes;

/// <summary>A loan ready to be written, with the fingerprint of its policy set.</summary>
internal readonly record struct StagedLoan(Loan Loan, long PolicySetHash);

/// <summary>How one chunk was applied. Unchanged loans were left untouched (no row version written).</summary>
internal readonly record struct ChunkOutcome(int Inserted, int Updated, int Unchanged);

/// <summary>
/// Writes accepted loans, their policies and rejected-row errors with PostgreSQL binary COPY.
/// Loans go through a session-local staging table so one set-based
/// <c>INSERT … ON CONFLICT DO UPDATE … WHERE … IS DISTINCT FROM …</c> can upsert a whole chunk, skip
/// loans whose content is identical to what is stored, and report which rows were new or changed.
/// </summary>
internal sealed class BulkImportWriter(NpgsqlConnection connection, int lenderId, long batchId, DateTimeOffset now)
{
    private const string StageTable = "import_loan_stage";

    private const string LoanColumns =
        "loan_number, borrower_name, property_street, property_city, property_state, property_zip, loan_type, " +
        "original_balance, principal_balance, origination_date, maturity_date, flood_zone, coverage_status, " +
        "lpi_stage, coverage_reason, coverage_evaluated_on, coverage_ends_on, lapsed_since, policy_set_hash";

    // Everything a file determines, plus the coverage outcome. Deliberately not coverage_evaluated_on:
    // like the daily re-evaluation, an identical outcome on a later day is not a change.
    private const string ComparedColumns =
        "borrower_name, property_street, property_city, property_state, property_zip, loan_type, " +
        "original_balance, principal_balance, origination_date, maturity_date, flood_zone, coverage_status, " +
        "lpi_stage, coverage_reason, coverage_ends_on, lapsed_since, policy_set_hash";

    // ON COMMIT DELETE ROWS empties the stage at the end of every chunk transaction; the table itself
    // lives for the session (and is dropped when the pooled connection is reset).
    private static readonly string CreateStageSql = $"""
        CREATE TEMP TABLE IF NOT EXISTS {StageTable} (
            loan_number varchar({ColumnLengths.LoanNumber}) NOT NULL,
            borrower_name varchar({ColumnLengths.BorrowerName}) NOT NULL,
            property_street varchar({ColumnLengths.PropertyStreet}) NOT NULL,
            property_city varchar({ColumnLengths.PropertyCity}) NOT NULL,
            property_state char({ColumnLengths.PropertyState}) NOT NULL,
            property_zip varchar({ColumnLengths.PropertyZip}) NOT NULL,
            loan_type integer NOT NULL,
            original_balance {ColumnLengths.Money} NOT NULL,
            principal_balance {ColumnLengths.Money} NOT NULL,
            origination_date date NOT NULL,
            maturity_date date NOT NULL,
            flood_zone varchar({ColumnLengths.FloodZone}),
            coverage_status integer NOT NULL,
            lpi_stage integer NOT NULL,
            coverage_reason varchar({ColumnLengths.CoverageReason}),
            coverage_evaluated_on date NOT NULL,
            coverage_ends_on date,
            lapsed_since date,
            policy_set_hash bigint NOT NULL
        ) ON COMMIT DELETE ROWS
        """;

    // xmax is 0 on a freshly inserted row version and non-zero on one produced by the DO UPDATE branch,
    // which lets a single statement report inserted vs updated without a pre-read. Rows the WHERE clause
    // skips (identical content) are not returned at all: no new row version, no index maintenance.
    private static readonly string UpsertSql = $"""
        INSERT INTO loans AS l (lender_id, {LoanColumns}, last_import_batch_id, created_at, updated_at)
        SELECT @lender_id, {LoanColumns}, @batch_id, @now, @now FROM {StageTable}
        ON CONFLICT (lender_id, loan_number) DO UPDATE SET
            borrower_name = EXCLUDED.borrower_name,
            property_street = EXCLUDED.property_street,
            property_city = EXCLUDED.property_city,
            property_state = EXCLUDED.property_state,
            property_zip = EXCLUDED.property_zip,
            loan_type = EXCLUDED.loan_type,
            original_balance = EXCLUDED.original_balance,
            principal_balance = EXCLUDED.principal_balance,
            origination_date = EXCLUDED.origination_date,
            maturity_date = EXCLUDED.maturity_date,
            flood_zone = EXCLUDED.flood_zone,
            coverage_status = EXCLUDED.coverage_status,
            lpi_stage = EXCLUDED.lpi_stage,
            coverage_reason = EXCLUDED.coverage_reason,
            coverage_evaluated_on = EXCLUDED.coverage_evaluated_on,
            coverage_ends_on = EXCLUDED.coverage_ends_on,
            lapsed_since = EXCLUDED.lapsed_since,
            policy_set_hash = EXCLUDED.policy_set_hash,
            last_import_batch_id = EXCLUDED.last_import_batch_id,
            updated_at = EXCLUDED.updated_at
        WHERE (l.{ComparedColumns.Replace(", ", ", l.", StringComparison.Ordinal)})
            IS DISTINCT FROM (EXCLUDED.{ComparedColumns.Replace(", ", ", EXCLUDED.", StringComparison.Ordinal)})
        RETURNING l.id, l.loan_number, (l.xmax = 0) AS inserted
        """;

    private static readonly string RemoveUnchangedSql = $"""
        DELETE FROM {StageTable} AS s USING loans AS l
        WHERE l.lender_id = @lender_id AND l.loan_number = s.loan_number
          AND (l.{ComparedColumns.Replace(", ", ", l.", StringComparison.Ordinal)})
              IS NOT DISTINCT FROM (s.{ComparedColumns.Replace(", ", ", s.", StringComparison.Ordinal)})
        """;

    public async Task PrepareAsync(CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(CreateStageSql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Persists one chunk atomically: upserts the loans, replaces the policies of new and changed loans
    /// and stores the errors. Loans whose stored content is identical are left untouched.
    /// </summary>
    /// <param name="loans">Transient loans (coverage applied) with their policies, unique by loan number.</param>
    public async Task<ChunkOutcome> WriteChunkAsync(
        IReadOnlyList<StagedLoan> loans,
        IReadOnlyList<RecordError> errors,
        CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var outcome = new ChunkOutcome(0, 0, 0);
        if (loans.Count > 0)
        {
            await CopyLoansToStageAsync(loans, cancellationToken).ConfigureAwait(false);
            var identical = await RemoveUnchangedFromStageAsync(cancellationToken).ConfigureAwait(false);
            var written = identical == loans.Count
                ? []
                : await UpsertFromStageAsync(loans, cancellationToken).ConfigureAwait(false);

            var updatedIds = written.Where(x => !x.Inserted).Select(x => x.Loan.Id).ToArray();
            outcome = new ChunkOutcome(written.Count - updatedIds.Length, updatedIds.Length, loans.Count - written.Count);

            // A file is a snapshot: a changed loan's policy set is replaced by the file's set.
            if (updatedIds.Length > 0)
            {
                await using var delete = new NpgsqlCommand("DELETE FROM insurance_policies WHERE loan_id = ANY(@ids)", connection);
                delete.Parameters.Add(new NpgsqlParameter<long[]>("ids", updatedIds));
                await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            if (written.Count > 0)
            {
                await CopyPoliciesAsync(written.Select(x => x.Loan), cancellationToken).ConfigureAwait(false);
            }
        }

        if (errors.Count > 0)
        {
            await CopyErrorsAsync(errors, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return outcome;
    }

    private async Task CopyLoansToStageAsync(IReadOnlyList<StagedLoan> loans, CancellationToken ct)
    {
        await using var copy = await connection
            .BeginBinaryImportAsync($"COPY {StageTable} ({LoanColumns}) FROM STDIN (FORMAT BINARY)", ct)
            .ConfigureAwait(false);

        foreach (var (loan, policySetHash) in loans)
        {
            await copy.StartRowAsync(ct).ConfigureAwait(false);
            await copy.WriteAsync(loan.LoanNumber, NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
            await copy.WriteAsync(loan.BorrowerName, NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
            await copy.WriteAsync(loan.PropertyStreet, NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
            await copy.WriteAsync(loan.PropertyCity, NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
            await copy.WriteAsync(loan.PropertyState, NpgsqlDbType.Char, ct).ConfigureAwait(false);
            await copy.WriteAsync(loan.PropertyZip, NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
            await copy.WriteAsync((int)loan.LoanType, NpgsqlDbType.Integer, ct).ConfigureAwait(false);
            await copy.WriteAsync(loan.OriginalBalance, NpgsqlDbType.Numeric, ct).ConfigureAwait(false);
            await copy.WriteAsync(loan.PrincipalBalance, NpgsqlDbType.Numeric, ct).ConfigureAwait(false);
            await copy.WriteAsync(loan.OriginationDate, NpgsqlDbType.Date, ct).ConfigureAwait(false);
            await copy.WriteAsync(loan.MaturityDate, NpgsqlDbType.Date, ct).ConfigureAwait(false);
            await WriteNullableAsync(copy, loan.FloodZone, NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
            await copy.WriteAsync((int)loan.CoverageStatus, NpgsqlDbType.Integer, ct).ConfigureAwait(false);
            await copy.WriteAsync((int)loan.LpiStage, NpgsqlDbType.Integer, ct).ConfigureAwait(false);
            await WriteNullableAsync(copy, Truncate(loan.CoverageReason, ColumnLengths.CoverageReason), NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
            await copy.WriteAsync(loan.CoverageEvaluatedOn, NpgsqlDbType.Date, ct).ConfigureAwait(false);
            await WriteNullableAsync(copy, loan.CoverageEndsOn, NpgsqlDbType.Date, ct).ConfigureAwait(false);
            await WriteNullableAsync(copy, loan.LapsedSince, NpgsqlDbType.Date, ct).ConfigureAwait(false);
            await copy.WriteAsync(policySetHash, NpgsqlDbType.Bigint, ct).ConfigureAwait(false);
        }

        await copy.CompleteAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Drops staged loans identical to the stored row with a read-only join, before the upsert. The
    /// upsert's own WHERE would skip them too, but ON CONFLICT locks every conflicting row first, which
    /// writes to each heap page; this keeps an unchanged re-import (nearly) write-free.
    /// </summary>
    private async Task<int> RemoveUnchangedFromStageAsync(CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(RemoveUnchangedSql, connection);
        command.Parameters.Add(new NpgsqlParameter<int>("lender_id", lenderId));
        return await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private async Task<List<(Loan Loan, bool Inserted)>> UpsertFromStageAsync(IReadOnlyList<StagedLoan> loans, CancellationToken ct)
    {
        var byNumber = new Dictionary<string, Loan>(loans.Count, StringComparer.Ordinal);
        foreach (var staged in loans)
        {
            byNumber.Add(staged.Loan.LoanNumber, staged.Loan);
        }

        var result = new List<(Loan Loan, bool Inserted)>(loans.Count);

        await using var upsert = new NpgsqlCommand(UpsertSql, connection);
        upsert.Parameters.Add(new NpgsqlParameter<int>("lender_id", lenderId));
        upsert.Parameters.Add(new NpgsqlParameter<long>("batch_id", batchId));
        upsert.Parameters.Add(new NpgsqlParameter<DateTimeOffset>("now", now));

        await using var reader = await upsert.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var loan = byNumber[reader.GetString(1)];
            loan.Id = reader.GetInt64(0);
            result.Add((loan, reader.GetBoolean(2)));
        }

        return result;
    }

    private async Task CopyPoliciesAsync(IEnumerable<Loan> loans, CancellationToken ct)
    {
        await using var copy = await connection.BeginBinaryImportAsync(
            "COPY insurance_policies (loan_id, coverage_type, carrier, policy_number, coverage_amount, " +
            "effective_date, expiration_date, cancellation_date) FROM STDIN (FORMAT BINARY)", ct).ConfigureAwait(false);

        foreach (var loan in loans)
        {
            foreach (var policy in loan.Policies)
            {
                await copy.StartRowAsync(ct).ConfigureAwait(false);
                await copy.WriteAsync(loan.Id, NpgsqlDbType.Bigint, ct).ConfigureAwait(false);
                await copy.WriteAsync((int)policy.CoverageType, NpgsqlDbType.Integer, ct).ConfigureAwait(false);
                await copy.WriteAsync(policy.Carrier, NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
                await copy.WriteAsync(policy.PolicyNumber, NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
                await copy.WriteAsync(policy.CoverageAmount, NpgsqlDbType.Numeric, ct).ConfigureAwait(false);
                await copy.WriteAsync(policy.EffectiveDate, NpgsqlDbType.Date, ct).ConfigureAwait(false);
                await copy.WriteAsync(policy.ExpirationDate, NpgsqlDbType.Date, ct).ConfigureAwait(false);
                await WriteNullableAsync(copy, policy.CancellationDate, NpgsqlDbType.Date, ct).ConfigureAwait(false);
            }
        }

        await copy.CompleteAsync(ct).ConfigureAwait(false);
    }

    private async Task CopyErrorsAsync(IReadOnlyList<RecordError> errors, CancellationToken ct)
    {
        await using var copy = await connection.BeginBinaryImportAsync(
            "COPY import_errors (import_batch_id, row_number, loan_number, field, code, message, raw_value) " +
            "FROM STDIN (FORMAT BINARY)", ct).ConfigureAwait(false);

        foreach (var error in errors)
        {
            await copy.StartRowAsync(ct).ConfigureAwait(false);
            await copy.WriteAsync(batchId, NpgsqlDbType.Bigint, ct).ConfigureAwait(false);
            await copy.WriteAsync(error.RowNumber, NpgsqlDbType.Integer, ct).ConfigureAwait(false);
            await WriteNullableAsync(copy, Truncate(error.LoanNumber, ColumnLengths.ErrorLoanNumber), NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
            await WriteNullableAsync(copy, Truncate(error.Field, ColumnLengths.ErrorField), NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
            await copy.WriteAsync(Truncate(error.Code, ColumnLengths.ErrorCode)!, NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
            await copy.WriteAsync(Truncate(error.Message, ColumnLengths.ErrorMessage)!, NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
            await WriteNullableAsync(copy, Truncate(error.RawValue, ColumnLengths.ErrorRawValue), NpgsqlDbType.Varchar, ct).ConfigureAwait(false);
        }

        await copy.CompleteAsync(ct).ConfigureAwait(false);
    }

    private static Task WriteNullableAsync<T>(NpgsqlBinaryImporter copy, T? value, NpgsqlDbType type, CancellationToken ct)
        where T : class
        => value is null ? copy.WriteNullAsync(ct) : copy.WriteAsync(value, type, ct);

    private static Task WriteNullableAsync<T>(NpgsqlBinaryImporter copy, T? value, NpgsqlDbType type, CancellationToken ct)
        where T : struct
        => value is { } v ? copy.WriteAsync(v, type, ct) : copy.WriteNullAsync(ct);

    internal static string? Truncate(string? value, int maxLength)
        => value is null || value.Length <= maxLength ? value : value[..maxLength];
}
