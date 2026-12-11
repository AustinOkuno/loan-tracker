namespace LoanTracker.Bench;

using System.Globalization;

/// <summary>Command-line options. The defaults are a quick run (about a minute or two).</summary>
internal sealed record BenchOptions
{
    public const string Usage = """
        Usage: dotnet run -c Release --project tools/LoanTracker.Bench -- [options]

          --rows N             Data rows per generated file (default: 20000)
          --formats LIST       Comma-separated subset of csv,json,xml (default: all three)
          --runs N             Measured runs per scenario; the median is reported (default: 3)
          --warmup N           Unreported warm-up runs per scenario (default: 1)
          --seed N             Generator seed (default: 42)
          --error-rate R       Fraction of rows with one injected defect (default: 0.03)
          --change-rate R      Fraction of loans changed in the "changed" re-import (default: 0.05)
          --db CONNSTRING      PostgreSQL to use (or env LOANTRACKER_BENCH_DB). Its loan and import
                               tables are TRUNCATED, so --reset-db must be given too. Without it a
                               throwaway postgres:16-alpine container is started (needs Docker).
          --reset-db           Confirms that the --db database may be wiped.
          --skip-db            Only parse/validate and accuracy (no PostgreSQL).
          --out DIR            Where <date>.json goes (default: ./bench-results)
          --docs FILE          Markdown file whose results section is replaced (default: docs/BENCHMARKS.md
                               if it exists under the current directory); "none" to skip.
          -h, --help           Show this help
        """;

    public const string DbEnvironmentVariable = "LOANTRACKER_BENCH_DB";

    public static readonly DateOnly AsOf = new(2026, 12, 1);

    public int Rows { get; init; } = 20_000;
    public IReadOnlyList<BenchFormat> Formats { get; init; } = BenchFormat.All;
    public int Runs { get; init; } = 3;
    public int Warmup { get; init; } = 1;
    public int Seed { get; init; } = 42;
    public double ErrorRate { get; init; } = 0.03;
    public double ChangeRate { get; init; } = 0.05;
    public string? Database { get; init; }
    public bool ResetDatabase { get; init; }
    public bool SkipDatabase { get; init; }
    public string OutputDirectory { get; init; } = "bench-results";
    public string? DocsFile { get; init; } = Path.Combine("docs", "BENCHMARKS.md");

    public sealed record ParseResult(BenchOptions? Options, string? Error, bool ShowHelp);

    public static ParseResult Parse(IReadOnlyList<string> args, string? databaseFromEnvironment)
    {
        var options = new BenchOptions { Database = string.IsNullOrWhiteSpace(databaseFromEnvironment) ? null : databaseFromEnvironment };
        for (var i = 0; i < args.Count; i++)
        {
            var name = args[i];
            switch (name)
            {
                case "-h" or "--help":
                    return new ParseResult(null, null, ShowHelp: true);
                case "--reset-db":
                    options = options with { ResetDatabase = true };
                    continue;
                case "--skip-db":
                    options = options with { SkipDatabase = true };
                    continue;
            }

            if (i + 1 >= args.Count)
            {
                return Fail($"Missing value for {name}.");
            }

            var value = args[++i];
            switch (name)
            {
                case "--rows" when TryInt(value, 1, out var rows):
                    options = options with { Rows = rows };
                    break;
                case "--runs" when TryInt(value, 1, out var runs):
                    options = options with { Runs = runs };
                    break;
                case "--warmup" when TryInt(value, 0, out var warmup):
                    options = options with { Warmup = warmup };
                    break;
                case "--seed" when TryInt(value, int.MinValue, out var seed):
                    options = options with { Seed = seed };
                    break;
                case "--error-rate" when TryRate(value, out var rate):
                    options = options with { ErrorRate = rate };
                    break;
                case "--change-rate" when TryRate(value, out var change):
                    options = options with { ChangeRate = change };
                    break;
                case "--formats":
                    var formats = new List<BenchFormat>();
                    foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (BenchFormat.Find(part) is not { } format)
                        {
                            return Fail($"Unknown format '{part}'. Use csv, json, xml.");
                        }

                        if (!formats.Contains(format))
                        {
                            formats.Add(format);
                        }
                    }

                    if (formats.Count == 0)
                    {
                        return Fail("--formats needs at least one of csv, json, xml.");
                    }

                    options = options with { Formats = formats };
                    break;
                case "--db":
                    options = options with { Database = value };
                    break;
                case "--out":
                    options = options with { OutputDirectory = value };
                    break;
                case "--docs":
                    options = options with { DocsFile = string.Equals(value, "none", StringComparison.OrdinalIgnoreCase) ? null : value };
                    break;
                default:
                    return Fail($"Invalid option or value: {name} {value}");
            }
        }

        if (options.Database is not null && !options.ResetDatabase && !options.SkipDatabase)
        {
            return Fail("The benchmark truncates the loan and import tables of the --db database. Add --reset-db to confirm.");
        }

        return new ParseResult(options, null, ShowHelp: false);
    }

    private static bool TryInt(string value, int min, out int result)
        => int.TryParse(value, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out result) && result >= min;

    private static bool TryRate(string value, out double result)
        => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) && result is >= 0 and <= 1;

    private static ParseResult Fail(string error) => new(null, error, ShowHelp: false);
}

/// <summary>A file format and the generated lender that sends it.</summary>
internal sealed record BenchFormat(string Name, string Lender)
{
    public static IReadOnlyList<BenchFormat> All { get; } = [new("csv", "ACB"), new("json", "HCFCU"), new("xml", "GCS")];

    public static BenchFormat? Find(string name) => All.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
}
