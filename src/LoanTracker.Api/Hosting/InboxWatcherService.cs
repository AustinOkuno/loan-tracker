namespace LoanTracker.Api.Hosting;

using System.Globalization;
using LoanTracker.Api.Endpoints;
using LoanTracker.Domain.Entities;
using LoanTracker.Infrastructure.Importing;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Profiles;
using Microsoft.Extensions.Options;

public sealed class InboxOptions
{
    public const string SectionName = "Inbox";

    /// <summary>Off by default: only deployments that mount an inbox folder turn it on.</summary>
    public bool Enabled { get; set; }

    /// <summary>Root folder; lenders drop files into <c>&lt;Path&gt;/&lt;LENDERCODE&gt;/</c>.</summary>
    public string Path { get; set; } = "/data/inbox";

    /// <summary>
    /// Time between scans. A file is imported once its size and modification time are unchanged across two
    /// consecutive scans, so a file is picked up between one and two intervals after its last write.
    /// </summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);
}

/// <summary>What happened to one inbox file during a scan.</summary>
/// <param name="LenderCode">Lender folder the file was found in.</param>
/// <param name="FileName">Original file name.</param>
/// <param name="MovedTo">Full path of the file after the scan (in <c>processed/</c> or <c>failed/</c>), or null if it could not be moved.</param>
/// <param name="Batch">The import batch, or null when the import threw before a batch was recorded.</param>
/// <param name="Error">Why the file failed, when it did.</param>
internal sealed record InboxFileResult(string LenderCode, string FileName, string? MovedTo, ImportBatch? Batch, string? Error)
{
    public bool Succeeded => Batch is not null && Batch.Status != ImportStatus.Failed;
}

/// <summary>
/// SFTP-drop style integration: polls <c>&lt;Inbox:Path&gt;/&lt;LENDERCODE&gt;/</c> for files with the lender's
/// extension, waits until each one is stable (same size and modification time on two consecutive scans),
/// imports it through <see cref="ImportService"/> exactly like an upload, and moves it to
/// <c>processed/</c> or <c>failed/</c> with a UTC timestamp prefix.
/// </summary>
/// <remarks>
/// Polling instead of <see cref="FileSystemWatcher"/>: inotify events are not delivered for changes made
/// on the other side of a bind mount on Docker Desktop (macOS/Windows), network shares (SMB/NFS) do not
/// raise them reliably, events can be dropped when the kernel queue overflows, and an event says a file
/// appeared, not that the sender finished writing it. A poll is cheap at inbox volumes, survives all of
/// these, and doubles as the "is it still growing?" check.
/// </remarks>
internal sealed partial class InboxWatcherService(
    IServiceScopeFactory scopes,
    ILenderProfileProvider profiles,
    IOptions<InboxOptions> options,
    TimeProvider timeProvider,
    ILogger<InboxWatcherService> logger) : BackgroundService
{
    public const string ProcessedFolder = "processed";
    public const string FailedFolder = "failed";

    private readonly InboxOptions _options = options.Value;

    /// <summary>Last observed state of files not yet imported, by full path.</summary>
    private readonly Dictionary<string, FileSnapshot> _pending = new(StringComparer.Ordinal);

    /// <summary>Imported files that could not be moved away; skipped until they change so they are not re-imported every scan.</summary>
    private readonly Dictionary<string, FileSnapshot> _stuck = new(StringComparer.Ordinal);

    private readonly SemaphoreSlim _scanLock = new(1, 1);

    public override void Dispose()
    {
        _scanLock.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        EnsureLenderFolders();
        LogStarted(logger, _options.Path, _options.PollInterval);

        try
        {
            using var timer = new PeriodicTimer(_options.PollInterval, timeProvider);
            do
            {
                try
                {
                    await ScanAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A broken scan (e.g. the mount disappeared) must not stop the watcher; the next tick retries.
                    LogScanFailed(logger, ex);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is shutting down. A file mid-import stays in the inbox; its batch is marked Failed
            // (which does not count as a duplicate), so it is imported again after restart.
        }
    }

    /// <summary>
    /// One pass over every lender folder: records new or changed files and imports the ones that have been
    /// stable since the previous pass. Safe to call concurrently with the background loop (scans are serialized).
    /// </summary>
    internal async Task<IReadOnlyList<InboxFileResult>> ScanAsync(CancellationToken cancellationToken)
    {
        await _scanLock.WaitAsync(cancellationToken);
        try
        {
            var results = new List<InboxFileResult>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var profile in profiles.All.OrderBy(p => p.Code, StringComparer.Ordinal))
            {
                foreach (var file in CandidateFiles(profile))
                {
                    seen.Add(file);
                    var snapshot = FileSnapshot.Of(file);
                    if (snapshot is null)
                    {
                        continue; // Deleted or renamed since it was listed.
                    }

                    if (_stuck.TryGetValue(file, out var stuck) && stuck == snapshot)
                    {
                        continue;
                    }

                    _stuck.Remove(file);
                    if (snapshot.Length == 0 || !_pending.TryGetValue(file, out var previous) || previous != snapshot)
                    {
                        // New, still growing, or not written yet (an SFTP client creates the file before writing).
                        _pending[file] = snapshot;
                        continue;
                    }

                    _pending.Remove(file);
                    var result = await ProcessAsync(profile, file, cancellationToken);
                    if (result.MovedTo is null)
                    {
                        _stuck[file] = snapshot;
                    }

                    results.Add(result);
                }
            }

            Forget(_pending, seen);
            Forget(_stuck, seen);
            return results;
        }
        finally
        {
            _scanLock.Release();
        }
    }

    private List<string> CandidateFiles(LenderProfile profile)
    {
        var folder = LenderFolder(profile);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var extension = ImportEndpoints.ExtensionFor(profile.Format);
        return Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly)
            .Where(f =>
            {
                var name = System.IO.Path.GetFileName(f);
                // Dot-files are in-progress uploads by convention (write ".name.tmp", then rename).
                return !name.StartsWith('.')
                    && string.Equals(System.IO.Path.GetExtension(name), extension, StringComparison.OrdinalIgnoreCase);
            })
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private async Task<InboxFileResult> ProcessAsync(LenderProfile profile, string path, CancellationToken cancellationToken)
    {
        var fileName = System.IO.Path.GetFileName(path);
        ImportBatch? batch = null;
        string? error = null;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var importer = scope.ServiceProvider.GetRequiredService<ImportService>();
            await using var stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81_920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            batch = (await importer.ImportAsync(profile.Code, fileName, stream, cancellationToken)).Batch;
            if (batch.Status == ImportStatus.Failed)
            {
                error = batch.FailureReason ?? "The file could not be parsed.";
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            error = $"{ex.GetType().Name}: {ex.Message}";
            LogImportThrew(logger, ex, profile.Code, fileName);
        }

        var succeeded = batch is not null && error is null;
        var movedTo = Move(profile, path, succeeded ? ProcessedFolder : FailedFolder, error, batch);
        if (succeeded)
        {
            LogImported(logger, profile.Code, fileName, batch!.Id, batch.Status, batch.TotalRows, batch.AcceptedRows, batch.RejectedRows, movedTo);
        }
        else
        {
            LogFailed(logger, profile.Code, fileName, batch?.Id, error, movedTo);
        }

        return new InboxFileResult(profile.Code, fileName, movedTo, batch, error);
    }

    /// <summary>Moves the file to <c>&lt;folder&gt;/&lt;yyyyMMddTHHmmssZ&gt;_&lt;name&gt;</c>; for failures also writes a <c>.error.txt</c> next to it.</summary>
    private string? Move(LenderProfile profile, string path, string folder, string? error, ImportBatch? batch)
    {
        try
        {
            var target = Directory.CreateDirectory(System.IO.Path.Combine(LenderFolder(profile), folder)).FullName;
            var stamp = timeProvider.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
            var name = System.IO.Path.GetFileName(path);
            var destination = System.IO.Path.Combine(target, $"{stamp}_{name}");
            for (var n = 1; File.Exists(destination); n++)
            {
                destination = System.IO.Path.Combine(target, $"{stamp}-{n}_{name}");
            }

            File.Move(path, destination);
            if (error is not null)
            {
                var batchLine = batch is null ? "Batch: none" : $"Batch: {batch.Id}";
                File.WriteAllText(destination + ".error.txt", $"{batchLine}{Environment.NewLine}{error}{Environment.NewLine}");
            }

            return destination;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogMoveFailed(logger, ex, path, folder);
            return null;
        }
    }

    private void EnsureLenderFolders()
    {
        foreach (var profile in profiles.All)
        {
            try
            {
                Directory.CreateDirectory(LenderFolder(profile));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogFolderUnavailable(logger, ex, LenderFolder(profile));
            }
        }
    }

    private string LenderFolder(LenderProfile profile)
        => System.IO.Path.Combine(_options.Path, profile.Code.ToUpperInvariant());

    private static void Forget(Dictionary<string, FileSnapshot> state, HashSet<string> seen)
    {
        foreach (var gone in state.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            state.Remove(gone);
        }
    }

    private sealed record FileSnapshot(long Length, DateTime LastWriteUtc)
    {
        public static FileSnapshot? Of(string path)
        {
            var info = new FileInfo(path);
            return info.Exists ? new FileSnapshot(info.Length, info.LastWriteTimeUtc) : null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Inbox watcher is disabled (Inbox:Enabled=false)")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Inbox watcher polling {Path} every {Interval}")]
    private static partial void LogStarted(ILogger logger, string path, TimeSpan interval);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Inbox {LenderCode}/{FileName}: batch {BatchId} {Status}, {TotalRows} rows ({AcceptedRows} accepted, {RejectedRows} rejected), moved to {MovedTo}")]
    private static partial void LogImported(ILogger logger, string lenderCode, string fileName, long batchId, ImportStatus status,
        int totalRows, int acceptedRows, int rejectedRows, string? movedTo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Inbox {LenderCode}/{FileName} failed (batch {BatchId}): {Error}; moved to {MovedTo}")]
    private static partial void LogFailed(ILogger logger, string lenderCode, string fileName, long? batchId, string? error, string? movedTo);

    [LoggerMessage(Level = LogLevel.Error, Message = "Inbox {LenderCode}/{FileName}: import threw")]
    private static partial void LogImportThrew(ILogger logger, Exception exception, string lenderCode, string fileName);

    [LoggerMessage(Level = LogLevel.Error, Message = "Inbox: could not move {Path} to {Folder}; it will be skipped until it changes")]
    private static partial void LogMoveFailed(ILogger logger, Exception exception, string path, string folder);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Inbox folder {Folder} does not exist and could not be created")]
    private static partial void LogFolderUnavailable(ILogger logger, Exception exception, string folder);

    [LoggerMessage(Level = LogLevel.Error, Message = "Inbox scan failed; retrying on the next tick")]
    private static partial void LogScanFailed(ILogger logger, Exception exception);
}
