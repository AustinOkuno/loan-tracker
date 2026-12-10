namespace LoanTracker.DataGen;

using System.Globalization;
using LoanTracker.DataGen.Dialects;
using LoanTracker.DataGen.Model;

/// <summary>Hand-rolled parser for the handful of DataGen flags. Returns an error message instead of throwing.</summary>
internal static class CommandLine
{
    public const string Usage = """
        Usage: dotnet run --project tools/LoanTracker.DataGen -- [options]

          --lender ACB|HCFCU|GCS|all   Lender file(s) to generate (default: all)
          --rows N                     Data rows per file (default: 1000)
          --error-rate R               Fraction of rows with exactly one injected defect, 0..1 (default: 0.03)
          --seed N                     Random seed; same options give byte-identical files (default: 42)
          --as-of yyyy-MM-dd           File/snapshot date that statuses are relative to (default: today)
          --out DIR                    Output directory (default: ./artifacts/data)
          --messy                      Add noise that must still validate (whitespace, case, $1,234.00, ZIP+4)
          -h, --help                   Show this help
        """;

    public sealed record Result(GeneratorOptions? Options, string? Error, bool ShowHelp);

    public static Result Parse(IReadOnlyList<string> args, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(args);
        var options = new GeneratorOptions { AsOf = today };

        for (var i = 0; i < args.Count; i++)
        {
            var name = args[i];
            if (name is "-h" or "--help")
            {
                return new Result(null, null, ShowHelp: true);
            }

            if (name == "--messy")
            {
                options = options with { Messy = true };
                continue;
            }

            if (i + 1 >= args.Count)
            {
                return Fail($"Missing value for {name}.");
            }

            var value = args[++i];
            switch (name)
            {
                case "--lender":
                    if (string.Equals(value, "all", StringComparison.OrdinalIgnoreCase))
                    {
                        options = options with { Lenders = [.. LenderDialect.All.Select(d => d.Code)] };
                    }
                    else if (LenderDialect.All.FirstOrDefault(d => string.Equals(d.Code, value, StringComparison.OrdinalIgnoreCase)) is { } dialect)
                    {
                        options = options with { Lenders = [dialect.Code] };
                    }
                    else
                    {
                        return Fail($"Unknown lender '{value}'. Use ACB, HCFCU, GCS or all.");
                    }

                    break;

                case "--rows":
                    if (!int.TryParse(value, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var rows) || rows < 0)
                    {
                        return Fail($"--rows must be a non-negative integer, got '{value}'.");
                    }

                    options = options with { Rows = rows };
                    break;

                case "--error-rate":
                    if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate) || rate is < 0 or > 1)
                    {
                        return Fail($"--error-rate must be a number between 0 and 1, got '{value}'.");
                    }

                    options = options with { ErrorRate = rate };
                    break;

                case "--seed":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed))
                    {
                        return Fail($"--seed must be an integer, got '{value}'.");
                    }

                    options = options with { Seed = seed };
                    break;

                case "--as-of":
                    if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var asOf))
                    {
                        return Fail($"--as-of must be yyyy-MM-dd, got '{value}'.");
                    }

                    options = options with { AsOf = asOf };
                    break;

                case "--out":
                    options = options with { OutputDirectory = value };
                    break;

                default:
                    return Fail($"Unknown option '{name}'.");
            }
        }

        return new Result(options, null, ShowHelp: false);
    }

    private static Result Fail(string error) => new(null, error, ShowHelp: false);
}
