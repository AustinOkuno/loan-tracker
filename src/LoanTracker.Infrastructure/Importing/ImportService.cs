namespace LoanTracker.Infrastructure.Importing;

using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Threading.Channels;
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
    /// <summary>
    /// Accepted records per database transaction (one stage COPY, one upsert, one policy COPY). Measured
    /// with tools/LoanTracker.Bench: 2k chunks spent too much on round-trips, 20k chunks left writers idle
    /// at the end of a file; 5k balances both with <see cref="WriterConnections"/> writers.
    /// </summary>
    public const int ChunkSize = 5_000;

    /// <summary>
    /// Connections writing chunks in parallel while this thread parses. PostgreSQL spends most of an
    /// import on per-row index and foreign-key work in one backend, so a few backends scale it until the
    /// parser (or the database's cores) becomes the limit: 1 → 2 → 3 writers measured ~9.5k → 15k → 21k
    /// rows/s for a first import of 100k CSV rows on 4 cores; a 4th added nothing.
    /// </summary>
    public const int WriterConnections = 3;

    private const int ErrorChunkSize = 5_000;

    /// <summary>Chunks parsed ahead of the writers; memory is bounded to about 2 × writers + 1 chunks.</summary>
    private const int PendingChunks = WriterConnections;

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

        var (file, ownsFile) = await EnsureLocalAsync(content, cancellationToken).ConfigureAwait(false);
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
            // Parsing (CPU) and writing (database) overlap: this thread reads, validates and maps records
            // into chunks while WriterConnections writers each upsert a chunk on their own connection. The
            // bounded channel keeps memory flat for 1M-row files. Chunks never share a loan number (the
            // producer de-duplicates across the file), so parallel writers never touch the same row.
            //
            // Transaction per chunk, not per file: memory and lock duration stay bounded and progress is
            // durable. The trade-off is that a file failing midway (e.g. truncated XML) leaves its earlier
            // chunks applied. That is acceptable because files are snapshots and the upsert is idempotent:
            // the batch is marked Failed (so it does not count as a duplicate) and re-sending the corrected
            // file converges to the same state.
            var channel = Channel.CreateBounded<ImportChunk>(new BoundedChannelOptions(PendingChunks)
            {
                SingleReader = false,
                SingleWriter = true,
                FullMode = BoundedChannelFullMode.Wait,
            });

            var writers = Enumerable.Range(0, WriterConnections).Select(_ => new ChunkWriterState()).ToArray();
            var consumer = Task.WhenAll(writers.Select(w =>
                Task.Run(() => WriteChunksAsync(channel, batch, w, cancellationToken), CancellationToken.None)));

            FileRejectedException? rejected = null;
            try
            {
                await ReadChunksAsync(batch, profile, file, today, channel.Writer, cancellationToken).ConfigureAwait(false);
            }
            catch (FileRejectedException ex)
            {
                // Rows accepted before the file broke were already queued; they are persisted below and
                // the batch counters stay truthful.
                rejected = ex;
            }
            catch (ChannelClosedException)
            {
                // The writer failed and closed the channel; its exception is rethrown by awaiting it below.
            }
            catch (Exception ex)
            {
                channel.Writer.TryComplete(ex);
                await Task.WhenAny(consumer).ConfigureAwait(false);
                throw;
            }

            channel.Writer.TryComplete();
            try
            {
                await consumer.ConfigureAwait(false);
            }
            catch (Exception) when (writers.Select(w => w.Failure).FirstOrDefault(f => f is not null) is { } first)
            {
                // Writers that were still draining the channel fail with the same error; report the original.
                ExceptionDispatchInfo.Throw(first);
            }
            finally
            {
                batch.InsertedLoans += writers.Sum(w => w.Inserted);
                batch.UpdatedLoans += writers.Sum(w => w.Updated);
                batch.UnchangedLoans += writers.Sum(w => w.Unchanged);
            }

            if (rejected is not null)
            {
                throw rejected;
            }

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

    /// <summary>
    /// Producer: streams records, maps accepted ones to loans (coverage evaluated, policy set hashed) and
    /// queues them in chunks of <see cref="ChunkSize"/> sorted by loan number. Loan numbers are
    /// de-duplicated across the whole file, so no two chunks ever upsert the same key.
    /// </summary>
    private async Task ReadChunksAsync(
        ImportBatch batch,
        Ingestion.Profiles.LenderProfile profile,
        Stream file,
        DateOnly today,
        ChannelWriter<ImportChunk> output,
        CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var chunk = new ImportChunk();

        try
        {
            await foreach (var result in reader.ReadAsync(file, profile, today, cancellationToken).ConfigureAwait(false))
            {
                batch.TotalRows++;

                if (result.IsValid && seen.Add(result.Record!.LoanNumber))
                {
                    batch.AcceptedRows++;
                    var loan = ToLoan(result.Record, today);
                    chunk.Loans.Add(new StagedLoan(loan, PolicySetHash.Compute(loan.Policies)));
                    if (chunk.Loans.Count >= ChunkSize)
                    {
                        await output.WriteAsync(chunk.Seal(), cancellationToken).ConfigureAwait(false);
                        chunk = new ImportChunk();
                    }

                    continue;
                }

                batch.RejectedRows++;
                chunk.Errors.AddRange(ErrorsFor(result));
                if (chunk.Errors.Count >= ErrorChunkSize)
                {
                    await output.WriteAsync(chunk.Seal(), cancellationToken).ConfigureAwait(false);
                    chunk = new ImportChunk();
                }
            }
        }
        catch (FileRejectedException)
        {
            await output.WriteAsync(chunk.Seal(), cancellationToken).ConfigureAwait(false);
            throw;
        }

        if (!chunk.IsEmpty)
        {
            await output.WriteAsync(chunk.Seal(), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Consumer: writes queued chunks, one transaction each, on its own connection. The first writer to
    /// fail closes the channel with its exception, which stops the producer and the other writers.
    /// </summary>
    private async Task WriteChunksAsync(Channel<ImportChunk> channel, ImportBatch batch, ChunkWriterState state, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            var writer = new BulkImportWriter(connection, batch.LenderId, batch.Id, batch.ReceivedAt);
            await writer.PrepareAsync(cancellationToken).ConfigureAwait(false);

            await foreach (var chunk in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                var outcome = await writer.WriteChunkAsync(chunk.Loans, chunk.Errors, cancellationToken).ConfigureAwait(false);
                state.Inserted += outcome.Inserted;
                state.Updated += outcome.Updated;
                state.Unchanged += outcome.Unchanged;
            }
        }
        catch (Exception ex)
        {
            if (channel.Writer.TryComplete(ex))
            {
                state.Failure = ex;
            }

            throw;
        }
    }

    /// <summary>Per-writer counters (no sharing between threads) and the error that stopped the import, if any.</summary>
    private sealed class ChunkWriterState
    {
        public int Inserted { get; set; }
        public int Updated { get; set; }
        public int Unchanged { get; set; }
        public Exception? Failure { get; set; }
    }

    private sealed class ImportChunk
    {
        public List<StagedLoan> Loans { get; } = new(ChunkSize);
        public List<RecordError> Errors { get; } = [];
        public bool IsEmpty => Loans.Count == 0 && Errors.Count == 0;

        /// <summary>Sorts loans by loan number (index locality for the upsert) and hands the chunk off.</summary>
        public ImportChunk Seal()
        {
            Loans.Sort(static (a, b) => string.CompareOrdinal(a.Loan.LoanNumber, b.Loan.LoanNumber));
            return this;
        }
    }

    private async Task CompleteAsync(ImportBatch batch, long started, CancellationToken cancellationToken)
    {
        batch.DurationMs = (long)timeProvider.GetElapsedTime(started).TotalMilliseconds;
        batch.CompletedAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogCompleted(logger, batch.Id, batch.FileName, batch.Status, batch.TotalRows, batch.AcceptedRows,
            batch.RejectedRows, batch.InsertedLoans, batch.UpdatedLoans, batch.UnchangedLoans, batch.DurationMs);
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
            // Valid on its own but the loan number already appeared in this file; the reader normally
            // catches this, but upserting the same key twice in one statement is an error in PostgreSQL.
            return [new RecordError(result.RowNumber, result.Record!.LoanNumber, CanonicalField.LoanNumber,
                ErrorCodes.DuplicateLoan, "Loan number appears more than once in the file", result.Record.LoanNumber)];
        }

        return result.Errors.Count > 0
            ? result.Errors
            : [new RecordError(result.RowNumber, null, null, ErrorCodes.MalformedRecord, "Record could not be read")];
    }

    private static async Task<(Stream File, bool Owned)> EnsureLocalAsync(Stream content, CancellationToken cancellationToken)
    {
        if (content is FileStream or MemoryStream && content.CanSeek)
        {
            return (content, false);
        }

        // Spool anything else (an upload, a network stream) to a temp file without buffering it in memory:
        // we hash first and then parse, and parsers read local files with faster synchronous readers
        // (XML: ~1.35x), which a request body would not allow.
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
        Message = "Import batch {BatchId} ({FileName}) {Status}: {TotalRows} rows, {Accepted} accepted, {Rejected} rejected, {Inserted} inserted, {Updated} updated, {Unchanged} unchanged in {DurationMs} ms")]
    private static partial void LogCompleted(ILogger logger, long batchId, string fileName, ImportStatus status,
        int totalRows, int accepted, int rejected, int inserted, int updated, int unchanged, long durationMs);
}
