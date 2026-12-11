using System.Diagnostics;
using System.Globalization;
using LoanTracker.Bench;
using Testcontainers.PostgreSql;

var parsed = BenchOptions.Parse(args, Environment.GetEnvironmentVariable(BenchOptions.DbEnvironmentVariable));
if (parsed.ShowHelp)
{
    Console.WriteLine(BenchOptions.Usage);
    return 0;
}

if (parsed.Options is not { } options)
{
    await Console.Error.WriteLineAsync(parsed.Error);
    await Console.Error.WriteLineAsync(BenchOptions.Usage);
    return 2;
}

var total = Stopwatch.StartNew();
var label = string.Create(CultureInfo.InvariantCulture,
    $"{options.Rows:N0} rows/file, formats {string.Join(",", options.Formats.Select(f => f.Name))}, {options.Runs} runs + {options.Warmup} warm-up, " +
    $"seed {options.Seed}, error rate {options.ErrorRate:P0}, change rate {options.ChangeRate:P0}");
Console.WriteLine($"LoanTracker.Bench: {label}");

var workDir = Directory.CreateTempSubdirectory("loantracker-bench-");
try
{
    var datasets = new List<Dataset>();
    foreach (var format in options.Formats)
    {
        var sw = Stopwatch.StartNew();
        datasets.Add(Datasets.Generate(format, options, workDir.FullName));
        Console.WriteLine($"  generated {format.Name} files in {sw.Elapsed.TotalSeconds:N1} s");
    }

    var parse = new List<ParseResult>();
    foreach (var dataset in datasets)
    {
        var result = await ParseBench.MeasureAsync(dataset, options);
        parse.Add(result);
        Console.WriteLine($"  parse {result.Format}: {result.RowsPerSecond:N0} rows/s");
    }

    var accuracy = new AccuracyCounts();
    foreach (var dataset in datasets)
    {
        accuracy.Add(await ParseBench.MeasureAccuracyAsync(dataset.Format, dataset.BasePath, dataset.Truth));
        accuracy.Add(await ParseBench.MeasureAccuracyAsync(dataset.Format, dataset.MessyPath, dataset.MessyTruth));
    }

    var imports = new List<ImportScenarioResult>();
    var reevaluations = new List<ReevaluationResultSummary>();
    var agreements = new List<DbAgreement>();
    string? postgres = null;
    var database = "none (--skip-db)";

    if (!options.SkipDatabase)
    {
        PostgreSqlContainer? container = null;
        var connectionString = options.Database;
        if (connectionString is null)
        {
            Console.WriteLine("  starting postgres:16-alpine with Testcontainers...");
            container = new PostgreSqlBuilder("postgres:16-alpine").Build();
            await container.StartAsync();
            connectionString = container.GetConnectionString();
            database = "Testcontainers postgres:16-alpine, default settings";
        }
        else
        {
            database = "external (--db)";
        }

        try
        {
            await using var bench = await ImportBench.CreateAsync(connectionString);
            postgres = await bench.ServerVersionAsync();
            foreach (var dataset in datasets)
            {
                var result = await bench.MeasureAsync(dataset, options);
                imports.AddRange(result.Imports);
                reevaluations.Add(result.Reevaluation);
                agreements.Add(result.Agreement);
                foreach (var i in result.Imports)
                {
                    Console.WriteLine($"  import {i.Format} {i.Scenario}: {i.RowsPerSecond:N0} rows/s (median {i.MedianMs:N0} ms)");
                }

                Console.WriteLine($"  re-evaluate {result.Format}: {result.Reevaluation.LoansPerSecond:N0} loans/s");
            }
        }
        finally
        {
            if (container is not null)
            {
                await container.DisposeAsync();
            }
        }
    }

    var date = DateOnly.FromDateTime(TimeProvider.System.GetLocalNow().Date).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    var settings = new Dictionary<string, string>
    {
        ["rows"] = options.Rows.ToString(CultureInfo.InvariantCulture),
        ["formats"] = string.Join(",", options.Formats.Select(f => f.Name)),
        ["runs"] = options.Runs.ToString(CultureInfo.InvariantCulture),
        ["warmup"] = options.Warmup.ToString(CultureInfo.InvariantCulture),
        ["seed"] = options.Seed.ToString(CultureInfo.InvariantCulture),
        ["errorRate"] = options.ErrorRate.ToString(CultureInfo.InvariantCulture),
        ["changeRate"] = options.ChangeRate.ToString(CultureInfo.InvariantCulture),
        ["asOf"] = BenchOptions.AsOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
    };
    var report = new BenchReport(date, label, settings, MachineInfo.Collect(postgres, database), parse, imports, reevaluations,
        AccuracyReport.From(accuracy, agreements));

    Console.WriteLine();
    Console.WriteLine(report.ToMarkdown());

    Directory.CreateDirectory(options.OutputDirectory);
    var jsonPath = Path.Combine(options.OutputDirectory, $"{date}.json");
    await File.WriteAllTextAsync(jsonPath, report.ToJson());
    Console.WriteLine($"Wrote {Path.GetFullPath(jsonPath)}");

    if (options.DocsFile is { } docs && File.Exists(docs))
    {
        Console.WriteLine(report.TryUpdateDocs(docs)
            ? $"Updated results in {Path.GetFullPath(docs)}"
            : $"No {BenchReport.StartMarker} markers in {docs}; not updated.");
    }

    Console.WriteLine($"Total time {total.Elapsed.TotalSeconds:N0} s");
    return 0;
}
finally
{
    workDir.Delete(recursive: true);
}
