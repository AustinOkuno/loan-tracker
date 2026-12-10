namespace LoanTracker.Infrastructure.Importing;

using System.Security.Cryptography;
using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;
using LoanTracker.Infrastructure.Persistence;
using LoanTracker.Ingestion.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

/// <summary>Outcome of <see cref="ImportService.ImportAsync"/>.</summary>
/// <param name="Batch">The batch that was recorded for this upload.</param>
/// <param name="IsDuplicate">True when the same bytes were already imported and nothing was re-applied.</param>
public sealed record ImportResult(ImportBatch Batch, bool IsDuplicate);

/// <summary>
/// Imports one lender file: hash and de-duplicate, stream records from <see cref="ILoanFileReader"/>,
/// evaluate coverage, and bulk-write loans, policies and errors in chunks while keeping batch statistics.
/// </summary>
public sealed partial class ImportService(
    LoanTrackerDbContext db,
    NpgsqlDataSource dataSource,
    ILoanFileReader reader,
    ILenderProfileProvider profiles,
    TimeProvider timeProvider,
    ILogger<ImportService> logger)
{
    /// <summary>Accepted records per database round-trip/transaction.</summary>
    public const int ChunkSize = 2_000;

    private const int ErrorChunkSize = 5_000;

    private static readonly ImportStatus[] AppliedStatuses =
        [ImportStatus.Processing, ImportStatus.Completed, ImportStatus.CompletedWithErrors];

    public async Task<ImportResult> ImportAsync(string lenderCode, string fileName, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        var profile = profiles.Find(lenderCode)
            ?? throw new ArgumentException($"Unknown lender '{lenderCode}'.", nameof(lenderCode));
        var code = profile.Code.ToUpperInvariant();
        var lenderId = await db.Lenders.Where(l => l.Code == code).Select(l => (int?)l.Id)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ArgumentException($"Lender '{code}' has not been initialized in the database.", nameof(lenderCode));

        var (file, ownsFile) = await EnsureSeekableAsync(content, cancellationToken).ConfigureAwait(false);
        try
        {
            var sha256 = await ComputeSha256Async(file, cancellationToken).ConfigureAwait(false);
            var batch = new ImportBatch
            {
                LenderId = lenderId,
                FileName = TrimFileName(fileName),
                Format = profile.Format,
                Sha256 = sha256,
                ReceivedAt = timeProvider.GetUtcNow(),
            };

            var original = await db.ImportBatches.AsNoTracking()
                .Where(b => b.LenderId == lenderId && b.Sha256 == sha256 && AppliedStatuses.Contains(b.Status))
                .OrderBy(b => b.Id)
                .Select(b => (long?)b.Id)
                .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

            if (original is not null)
            {
                // Recorded (not silently dropped) so the import history shows that the bank re-sent a file.
                batch.Status = ImportStatus.Duplicate;
                batch.DuplicateOfBatchId = original;
                batch.CompletedAt = batch.ReceivedAt;
                db.ImportBatches.Add(batch);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                LogDuplicate(logger, batch.FileName, original.Value);
                return new ImportResult(batch, IsDuplicate: true);
            }

            batch.Status = ImportStatus.Processing;
            db.ImportBatches.Add(batch);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            await ProcessAsync(batch, profile, file, cancellationToken).ConfigureAwait(false);
            return new ImportResult(batch, IsDuplicate: false);
        }
        finally
        {
            if (ownsFile)
            {
                await file.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async Task ProcessAsync(ImportBatch batch, Ingestion.Profiles.LenderProfile profile, Stream file, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetTimestamp();
        var today = timeProvider.Today();

        try
        {
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            var writer = new BulkImportWriter(connection, batch.LenderId, batch.Id, batch.ReceivedAt);
            await writer.PrepareAsync(cancellationToken).ConfigureAwait(false);

            var loans = new List<Loan>(ChunkSize);
            var chunkNumbers = new HashSet<string>(StringComparer.Ordinal);
            var errors = new List<RecordError>();

            // Transaction per chunk, not per file: memory and lock duration stay bounded for 1M-row files
            // and progress is durable. The trade-off is that a file failing midway (e.g. truncated XML)
            // leaves its earlier chunks applied. That is acceptable because files are snapshots and the
            // upsert is idempotent: the batch is marked Failed (so it does not count as a duplicate) and
            // re-sending the corrected file converges to the same state.
            async Task FlushAsync()
            {
                var (inserted, updated) = await writer.WriteChunkAsync(loans, errors, cancellationToken).ConfigureAwait(false);
                batch.InsertedLoans += inserted;
                batch.UpdatedLoans += updated;
                loans.Clear();
                chunkNumbers.Clear();
                errors.Clear();
            }

            async Task ReadAllAsync()
            {
                await foreach (var result in reader.ReadAsync(file, profile, today, cancellationToken).ConfigureAwait(false))
                {
                    batch.TotalRows++;

                    if (result.IsValid && chunkNumbers.Add(result.Record!.LoanNumber))
                    {
                        batch.AcceptedRows++;
                        loans.Add(ToLoan(result.Record, today));
                        if (loans.Count >= ChunkSize)
                        {
                            await FlushAsync().ConfigureAwait(false);
                        }

                        continue;
                    }

                    batch.RejectedRows++;
                    errors.AddRange(ErrorsFor(result));
                    if (errors.Count >= ErrorChunkSize)
                    {
                        await FlushAsync().ConfigureAwait(false);
                    }
                }
            }

            try
            {
                await ReadAllAsync().ConfigureAwait(false);
            }
            catch (FileRejectedException)
            {
                // Keep the batch counters truthful: rows accepted before the file broke are persisted.
                await FlushAsync().ConfigureAwait(false);
                throw;
            }

            await FlushAsync().ConfigureAwait(false);
            batch.Status = batch.RejectedRows > 0 ? ImportStatus.CompletedWithErrors : ImportStatus.Completed;
        }
        catch (FileRejectedException ex)
        {
            batch.Status = ImportStatus.Failed;
            batch.FailureReason = BulkImportWriter.Truncate(ex.Message, ColumnLengths.FailureReason);
        }
        catch (Exception ex)
        {
            // Never leave a batch stuck in Processing; record the failure, then let the caller see the error.
            batch.Status = ImportStatus.Failed;
            batch.FailureReason = ex is OperationCanceledException
                ? "Import was cancelled."
                : $"Unexpected error while importing ({ex.GetType().Name}).";
            await CompleteAsync(batch, started, CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        await CompleteAsync(batch, started, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task CompleteAsync(ImportBatch batch, long started, CancellationToken cancellationToken)
    {
        batch.DurationMs = (long)timeProvider.GetElapsedTime(started).TotalMilliseconds;
        batch.CompletedAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogCompleted(logger, batch.Id, batch.FileName, batch.Status, batch.TotalRows, batch.AcceptedRows,
            batch.RejectedRows, batch.InsertedLoans, batch.UpdatedLoans, batch.DurationMs);
    }

    /// <summary>Builds a transient loan and stores its coverage assessment so it is written in the same COPY.</summary>
    internal static Loan ToLoan(LoanRecord record, DateOnly today)
    {
        var loan = new Loan
        {
            LoanNumber = record.LoanNumber,
            BorrowerName = record.BorrowerName,
            PropertyStreet = record.PropertyStreet,
            PropertyCity = record.PropertyCity,
            PropertyState = record.PropertyState.ToUpperInvariant(),
            PropertyZip = record.PropertyZip,
            LoanType = record.LoanType,
            OriginalBalance = record.OriginalBalance,
            PrincipalBalance = record.PrincipalBalance,
            OriginationDate = record.OriginationDate,
            MaturityDate = record.MaturityDate,
            FloodZone = string.IsNullOrWhiteSpace(record.FloodZone) ? null : record.FloodZone.Trim().ToUpperInvariant(),
        };

        foreach (var p in record.Policies)
        {
            loan.Policies.Add(new InsurancePolicy
            {
                CoverageType = p.CoverageType,
                Carrier = p.Carrier,
                PolicyNumber = p.PolicyNumber,
                CoverageAmount = p.CoverageAmount,
                EffectiveDate = p.EffectiveDate,
                ExpirationDate = p.ExpirationDate,
                CancellationDate = p.CancellationDate,
            });
        }

        CoverageEvaluator.Apply(loan, today);
        return loan;
    }

    private static IEnumerable<RecordError> ErrorsFor(RecordResult result)
    {
        if (result.IsValid)
        {
            // Valid on its own but the loan number already appeared in this chunk; the reader normally
            // catches this, but upserting the same key twice in one statement is an error in PostgreSQL.
            return [new RecordError(result.RowNumber, result.Record!.LoanNumber, CanonicalField.LoanNumber,
                ErrorCodes.DuplicateLoan, "Loan number appears more than once in the file", result.Record.LoanNumber)];
        }

        return result.Errors.Count > 0
            ? result.Errors
            : [new RecordError(result.RowNumber, null, null, ErrorCodes.MalformedRecord, "Record could not be read")];
    }

    private static async Task<(Stream File, bool Owned)> EnsureSeekableAsync(Stream content, CancellationToken cancellationToken)
    {
        if (content.CanSeek)
        {
            return (content, false);
        }

        // Spool non-seekable uploads to a temp file so we can hash first and then parse, without buffering in memory.
        var temp = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None,
            bufferSize: 81_920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        try
        {
            await content.CopyToAsync(temp, cancellationToken).ConfigureAwait(false);
            temp.Position = 0;
            return (temp, true);
        }
        catch
        {
            await temp.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<string> ComputeSha256Async(Stream file, CancellationToken cancellationToken)
    {
        var start = file.Position;
        var hash = await SHA256.HashDataAsync(file, cancellationToken).ConfigureAwait(false);
        file.Position = start;
        return Convert.ToHexStringLower(hash);
    }

    private static string TrimFileName(string fileName)
    {
        var name = Path.GetFileName(fileName);
        return BulkImportWriter.Truncate(string.IsNullOrWhiteSpace(name) ? "upload" : name, ColumnLengths.FileName)!;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "File {FileName} is a duplicate of import batch {OriginalBatchId}; not re-applied")]
    private static partial void LogDuplicate(ILogger logger, string fileName, long originalBatchId);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Import batch {BatchId} ({FileName}) {Status}: {TotalRows} rows, {Accepted} accepted, {Rejected} rejected, {Inserted} inserted, {Updated} updated in {DurationMs} ms")]
    private static partial void LogCompleted(ILogger logger, long batchId, string fileName, ImportStatus status,
        int totalRows, int accepted, int rejected, int inserted, int updated, long durationMs);
}
