namespace LoanTracker.Bench;

using System.Diagnostics;
using LoanTracker.Infrastructure;
using LoanTracker.Infrastructure.Coverage;
using LoanTracker.Infrastructure.Importing;
using LoanTracker.Infrastructure.Persistence;
using LoanTracker.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

/// <summary>
/// End-to-end <see cref="ImportService"/> throughput against a real PostgreSQL: first import into empty
/// tables, re-import of the same content in a different file (all unchanged), re-import with a fraction
/// of loans changed, then the daily coverage re-evaluation 30 days later.
/// </summary>
internal sealed class ImportBench : IAsyncDisposable
{
    public const int ReevaluationDaysLater = 30;

    private readonly ServiceProvider _services;
    private readonly BenchClock _clock = new(BenchOptions.AsOf);
    private readonly NpgsqlDataSource _dataSource;

    private ImportBench(string connectionString)
    {
        _dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton(_dataSource);
        services.AddLoanIngestion();
        services.AddInfrastructure();
        _services = services.BuildServiceProvider();
    }

    public static async Task<ImportBench> CreateAsync(string connectionString)
    {
        var bench = new ImportBench(connectionString);
        await using var scope = bench._services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(migrate: true).ConfigureAwait(false);
        return bench;
    }

    public async Task<string> ServerVersionAsync()
    {
        await using var connection = await _dataSource.OpenConnectionAsync().ConfigureAwait(false);
        return connection.PostgreSqlVersion.ToString();
    }

    public async Task<FormatImportResult> MeasureAsync(Dataset dataset, BenchOptions options)
    {
        var scenarios = new Dictionary<string, List<ImportSample>>
        {
            [Scenario.First] = [],
            [Scenario.Unchanged] = [],
            [Scenario.Changed] = [],
        };
        var reevaluations = new List<ReevaluationSample>();
        DbAgreement? agreement = null;

        for (var run = 0; run < options.Warmup + options.Runs; run++)
        {
            var measured = run >= options.Warmup;
            await ResetAsync().ConfigureAwait(false);
            _clock.Today = BenchOptions.AsOf;

            var first = await ImportAsync(dataset.Format, dataset.BasePath).ConfigureAwait(false);
            agreement ??= await CheckAgreementAsync(dataset).ConfigureAwait(false);
            var unchanged = await ImportAsync(dataset.Format, dataset.ResendPath).ConfigureAwait(false);
            var changed = await ImportAsync(dataset.Format, dataset.ChangedPath).ConfigureAwait(false);

            _clock.Today = BenchOptions.AsOf.AddDays(ReevaluationDaysLater);
            var reevaluation = await ReevaluateAsync().ConfigureAwait(false);

            if (measured)
            {
                scenarios[Scenario.First].Add(first);
                scenarios[Scenario.Unchanged].Add(unchanged);
                scenarios[Scenario.Changed].Add(changed);
                reevaluations.Add(reevaluation);
            }
        }

        var imports = scenarios.Select(s => ImportScenarioResult.From(dataset.Format.Name, s.Key, s.Value)).ToList();
        return new FormatImportResult(dataset.Format.Name, imports, ReevaluationResultSummary.From(dataset.Format.Name, reevaluations), agreement!);
    }

    private async Task<ImportSample> ImportAsync(BenchFormat format, string path)
    {
        await using var scope = _services.CreateAsyncScope();
        var importer = scope.ServiceProvider.GetRequiredService<ImportService>();
        await using var file = ParseBench.OpenRead(path);

        var stopwatch = Stopwatch.StartNew();
        var result = await importer.ImportAsync(format.Lender, Path.GetFileName(path), file).ConfigureAwait(false);
        stopwatch.Stop();

        var b = result.Batch;
        if (result.IsDuplicate || b.Status is Domain.Entities.ImportStatus.Failed)
        {
            throw new InvalidOperationException($"Import of {path} did not run: {b.Status} {b.FailureReason}");
        }

        if (b.InsertedLoans + b.UpdatedLoans + b.UnchangedLoans != b.AcceptedRows)
        {
            throw new InvalidOperationException($"Batch {b.Id} counts do not add up: {b.InsertedLoans} + {b.UpdatedLoans} + {b.UnchangedLoans} != {b.AcceptedRows}");
        }

        return new ImportSample(stopwatch.Elapsed.TotalMilliseconds, b.TotalRows, b.AcceptedRows, b.RejectedRows, b.InsertedLoans, b.UpdatedLoans, b.UnchangedLoans);
    }

    private async Task<ReevaluationSample> ReevaluateAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<CoverageReevaluationService>();
        var stopwatch = Stopwatch.StartNew();
        var result = await service.ReevaluateAllAsync().ConfigureAwait(false);
        stopwatch.Stop();
        return new ReevaluationSample(stopwatch.Elapsed.TotalMilliseconds, result.Evaluated, result.Changed);
    }

    /// <summary>Compares the coverage status stored in PostgreSQL with the generator's truth, loan by loan.</summary>
    private async Task<DbAgreement> CheckAgreementAsync(Dataset dataset)
    {
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LoanTrackerDbContext>();
        var stored = await db.Loans.AsNoTracking()
            .Where(l => l.Lender!.Code == dataset.Format.Lender)
            .Select(l => new { l.LoanNumber, l.CoverageStatus, l.LpiStage })
            .ToDictionaryAsync(l => l.LoanNumber, StringComparer.Ordinal).ConfigureAwait(false);

        var expected = dataset.Truth.Rows.Values.Where(r => r.Accepted).ToList();
        var statusAgreed = 0;
        var stageAgreed = 0;
        foreach (var row in expected)
        {
            if (stored.TryGetValue(row.LoanNumber, out var loan))
            {
                statusAgreed += loan.CoverageStatus.ToString() == row.Status ? 1 : 0;
                stageAgreed += loan.LpiStage.ToString() == row.LpiStage ? 1 : 0;
            }
        }

        return new DbAgreement(expected.Count, stored.Count, statusAgreed, stageAgreed);
    }

    private async Task ResetAsync()
    {
        await using var connection = await _dataSource.OpenConnectionAsync().ConfigureAwait(false);
        await using var command = new NpgsqlCommand(
            "TRUNCATE import_errors, insurance_policies, loans, import_batches RESTART IDENTITY CASCADE", connection);
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync().ConfigureAwait(false);
        await _dataSource.DisposeAsync().ConfigureAwait(false);
    }

    internal static class Scenario
    {
        public const string First = "first import (empty DB)";
        public const string Unchanged = "re-import, unchanged";
        public const string Changed = "re-import, changed loans";
    }
}

/// <summary>A clock fixed at midday UTC of <see cref="Today"/>; timestamps (durations) stay real.</summary>
internal sealed class BenchClock(DateOnly today) : TimeProvider
{
    public DateOnly Today { get; set; } = today;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => new(Today.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
}

internal sealed record ImportSample(double Ms, int Total, int Accepted, int Rejected, int Inserted, int Updated, int Unchanged);

internal sealed record ReevaluationSample(double Ms, int Evaluated, int Changed);

internal sealed record DbAgreement(int ExpectedLoans, int StoredLoans, int StatusAgreed, int StageAgreed);

internal sealed record ImportScenarioResult(
    string Format, string Scenario, int Rows, double MedianMs, double RowsPerSecond,
    int Inserted, int Updated, int Unchanged, int Rejected, IReadOnlyList<double> RunsMs)
{
    public static ImportScenarioResult From(string format, string scenario, IReadOnlyList<ImportSample> samples)
    {
        var median = Stats.Median(samples.Select(s => s.Ms).ToList());
        var last = samples[^1];
        return new ImportScenarioResult(format, scenario, last.Total, median, last.Total / (median / 1000),
            last.Inserted, last.Updated, last.Unchanged, last.Rejected, samples.Select(s => s.Ms).ToList());
    }
}

internal sealed record ReevaluationResultSummary(string Format, int Loans, int Changed, double MedianMs, double LoansPerSecond, IReadOnlyList<double> RunsMs)
{
    public static ReevaluationResultSummary From(string format, IReadOnlyList<ReevaluationSample> samples)
    {
        var median = Stats.Median(samples.Select(s => s.Ms).ToList());
        var last = samples[^1];
        return new ReevaluationResultSummary(format, last.Evaluated, last.Changed, median, last.Evaluated / (median / 1000), samples.Select(s => s.Ms).ToList());
    }
}

internal sealed record FormatImportResult(string Format, IReadOnlyList<ImportScenarioResult> Imports, ReevaluationResultSummary Reevaluation, DbAgreement Agreement);
