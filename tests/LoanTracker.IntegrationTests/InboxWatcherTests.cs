namespace LoanTracker.IntegrationTests;

using LoanTracker.Api.Contracts;
using LoanTracker.Api.Hosting;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using static LoanTracker.IntegrationTests.Infrastructure.TestData;

/// <summary>
/// The inbox watcher against the real import pipeline and database (with the fake reader). Scans are
/// triggered directly, so "two polls" is two calls and nothing depends on wall-clock timing.
/// </summary>
public class InboxWatcherTests(ApiFactory factory) : ApiTestBase(factory)
{
    private const string AcbFile = "ACB_portfolio_20261201.csv";

    // ApiFactory.DefaultNow (2026-12-01 12:00 UTC) as the processed/failed prefix.
    private const string Stamp = "20261201T120000Z";

    private InboxWatcherService Watcher => Factory.Services.GetRequiredService<InboxWatcherService>();

    [Fact]
    public async Task StableFile_IsImportedOnSecondScanAndMovedToProcessed()
    {
        Reader.Returns(
            Valid(1, Loan("ACB-1", policies: Hazard(D(2026, 3, 1), D(2027, 3, 1)))),
            Invalid(2, "ACB-2", (CanonicalField.PropertyZip, ErrorCodes.InvalidZip)));
        var path = Drop("ACB", AcbFile, "loan file");

        Assert.Empty(await Watcher.ScanAsync(CancellationToken.None));
        Assert.True(File.Exists(path), "A file seen for the first time is not imported yet.");

        var result = Assert.Single(await Watcher.ScanAsync(CancellationToken.None));

        Assert.True(result.Succeeded);
        Assert.Null(result.Error);
        Assert.Equal(("ACB", AcbFile), (result.LenderCode, result.FileName));
        Assert.False(File.Exists(path));
        var processed = Path.Combine(Factory.InboxPath, "ACB", "processed", $"{Stamp}_{AcbFile}");
        Assert.Equal(processed, result.MovedTo);
        Assert.Equal("loan file", await File.ReadAllTextAsync(processed));

        var batch = await GetAsync<ImportBatchDto>($"/api/imports/{result.Batch!.Id}");
        Assert.Equal((ImportStatus.CompletedWithErrors, AcbFile, 2, 1, 1), (batch.Status, batch.FileName, batch.TotalRows, batch.AcceptedRows, batch.RejectedRows));
        Assert.Equal("ACB-1", (await GetAsync<Paged<LoanSummaryDto>>("/api/loans")).Items.Single().LoanNumber);
    }

    [Fact]
    public async Task GrowingFile_WaitsUntilItStopsChanging()
    {
        Reader.Returns(Valid(1, Loan("ACB-1")));
        var path = Drop("ACB", AcbFile, "part one");

        Assert.Empty(await Watcher.ScanAsync(CancellationToken.None));
        await File.AppendAllTextAsync(path, " and part two");
        Assert.Empty(await Watcher.ScanAsync(CancellationToken.None));
        Assert.True(File.Exists(path));

        var result = Assert.Single(await Watcher.ScanAsync(CancellationToken.None));
        Assert.Equal(ImportStatus.Completed, result.Batch!.Status);
        Assert.Equal("part one and part two", await File.ReadAllTextAsync(result.MovedTo!));
    }

    [Fact]
    public async Task EmptyFile_IsNotImported()
    {
        var path = Drop("ACB", AcbFile, string.Empty);

        Assert.Empty(await Watcher.ScanAsync(CancellationToken.None));
        Assert.Empty(await Watcher.ScanAsync(CancellationToken.None));

        Assert.True(File.Exists(path));
        Assert.Equal(0, (await GetAsync<Paged<ImportBatchDto>>("/api/imports")).TotalCount);
    }

    [Fact]
    public async Task UnreadableFile_MovesToFailedWithAnErrorNote()
    {
        Reader.Rejects("Unexpected end of file at line 3.");
        var path = Drop("ACB", AcbFile, "truncated");

        await Watcher.ScanAsync(CancellationToken.None);
        var result = Assert.Single(await Watcher.ScanAsync(CancellationToken.None));

        Assert.False(result.Succeeded);
        Assert.Equal(ImportStatus.Failed, result.Batch!.Status);
        Assert.Equal("Unexpected end of file at line 3.", result.Error);
        Assert.False(File.Exists(path));
        var failed = Path.Combine(Factory.InboxPath, "ACB", "failed", $"{Stamp}_{AcbFile}");
        Assert.Equal(failed, result.MovedTo);
        var note = await File.ReadAllTextAsync(failed + ".error.txt");
        Assert.Contains($"Batch: {result.Batch.Id}", note, StringComparison.Ordinal);
        Assert.Contains("Unexpected end of file at line 3.", note, StringComparison.Ordinal);

        var batch = await GetAsync<ImportBatchDto>($"/api/imports/{result.Batch.Id}");
        Assert.Equal(ImportStatus.Failed, batch.Status);
    }

    [Fact]
    public async Task SameFileDroppedTwice_SecondIsDuplicateAndKeepsBothCopies()
    {
        Reader.Returns(Valid(1, Loan("ACB-1")));
        Drop("ACB", AcbFile, "same bytes");
        await Watcher.ScanAsync(CancellationToken.None);
        var first = Assert.Single(await Watcher.ScanAsync(CancellationToken.None));

        Drop("ACB", AcbFile, "same bytes");
        await Watcher.ScanAsync(CancellationToken.None);
        var second = Assert.Single(await Watcher.ScanAsync(CancellationToken.None));

        Assert.True(second.Succeeded);
        Assert.Equal(ImportStatus.Duplicate, second.Batch!.Status);
        Assert.Equal(first.Batch!.Id, second.Batch.DuplicateOfBatchId);
        // Same clock second: the second copy gets a counter instead of overwriting the first.
        Assert.Equal(Path.Combine(Factory.InboxPath, "ACB", "processed", $"{Stamp}-1_{AcbFile}"), second.MovedTo);
        Assert.True(File.Exists(first.MovedTo));
    }

    [Fact]
    public async Task OnlyTheLendersOwnFormatIsPickedUp()
    {
        Reader.Returns(Valid(1, Loan("HC-1")));
        var ignored = new[]
        {
            Drop("ACB", "notes.txt", "not a loan file"),
            Drop("ACB", $".{AcbFile}", "upload in progress"),
            Drop("HCFCU", "HCFCU_loans.csv", "HCFCU sends JSON"),
            Drop("UNKNOWN", "UNKNOWN_portfolio.csv", "no such lender"),
            Drop(Path.Combine("ACB", "archive"), AcbFile, "subfolders are not scanned"),
        };
        Drop("HCFCU", "HCFCU_loans_2026-12-01.JSON", "{}");

        await Watcher.ScanAsync(CancellationToken.None);
        var result = Assert.Single(await Watcher.ScanAsync(CancellationToken.None));

        Assert.Equal(("HCFCU", "HCFCU_loans_2026-12-01.JSON"), (result.LenderCode, result.FileName));
        Assert.All(ignored, f => Assert.True(File.Exists(f), f));
        Assert.Equal(1, (await GetAsync<Paged<ImportBatchDto>>("/api/imports")).TotalCount);
    }

    [Fact]
    public async Task BackgroundLoop_CreatesLenderFoldersAndImportsOnItsOwn()
    {
        Reader.Returns(Valid(1, Loan("GCS-1")));
        var root = Path.Combine(Factory.InboxPath, "loop");
        var clock = new FakeTimeProvider(ApiFactory.DefaultNow);
        using var watcher = CreateWatcher(root, enabled: true, clock);

        await watcher.StartAsync(CancellationToken.None);
        try
        {
            // Since .NET 10, ExecuteAsync runs on the thread pool, so StartAsync returns before the first scan.
            await WaitUntilAsync(() => Directory.Exists(Path.Combine(root, "GCS")));
            Assert.All(["ACB", "HCFCU", "GCS"], code => Assert.True(Directory.Exists(Path.Combine(root, code)), code));
            var path = Path.Combine(root, "GCS", "GCS_PORTFOLIO_20261201.xml");
            await File.WriteAllTextAsync(path, "<Portfolio />");

            // Each Advance fires one poll on the fake clock; the file needs two polls to be seen as stable.
            for (var i = 0; i < 100 && File.Exists(path); i++)
            {
                clock.Advance(TimeSpan.FromSeconds(5));
                await Task.Delay(TimeSpan.FromMilliseconds(50));
            }

            Assert.False(File.Exists(path), "The background loop should have imported and moved the file.");
            Assert.Single(Directory.GetFiles(Path.Combine(root, "GCS", "processed")));
            var batch = (await GetAsync<Paged<ImportBatchDto>>("/api/imports")).Items.Single();
            Assert.Equal(("GCS", ImportStatus.Completed), (batch.LenderCode, batch.Status));
        }
        finally
        {
            await watcher.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Disabled_DoesNothing()
    {
        var root = Path.Combine(Factory.InboxPath, "disabled");
        using var watcher = CreateWatcher(root, enabled: false, new FakeTimeProvider(ApiFactory.DefaultNow));

        await watcher.StartAsync(CancellationToken.None);
        await watcher.ExecuteTask!;
        await watcher.StopAsync(CancellationToken.None);

        Assert.False(Directory.Exists(root));
    }

    private InboxWatcherService CreateWatcher(string root, bool enabled, TimeProvider clock) => new(
        Factory.Services.GetRequiredService<IServiceScopeFactory>(),
        Factory.Services.GetRequiredService<ILenderProfileProvider>(),
        Options.Create(new InboxOptions { Enabled = enabled, Path = root, PollInterval = TimeSpan.FromSeconds(5) }),
        clock,
        NullLogger<InboxWatcherService>.Instance);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(25));
        }
    }

    private string Drop(string folder, string fileName, string content)
    {
        var directory = Directory.CreateDirectory(Path.Combine(Factory.InboxPath, folder)).FullName;
        var path = Path.Combine(directory, fileName);
        File.WriteAllText(path, content);
        return path;
    }
}
