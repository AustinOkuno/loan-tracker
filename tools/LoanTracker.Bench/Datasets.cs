namespace LoanTracker.Bench;

using System.Globalization;
using System.Text.Json;
using LoanTracker.DataGen;
using LoanTracker.DataGen.Dialects;
using LoanTracker.DataGen.Model;

/// <summary>The generated files for one format plus the generator's ground truth for the base file.</summary>
internal sealed record Dataset(
    BenchFormat Format,
    string BasePath,
    string ResendPath,
    string ChangedPath,
    string MessyPath,
    GroundTruth Truth,
    GroundTruth MessyTruth)
{
    public long BaseBytes => new FileInfo(BasePath).Length;
}

/// <summary>Expected defects and per-row outcome from DataGen's truth manifest and truth-loans CSV.</summary>
internal sealed record GroundTruth(
    IReadOnlySet<(int Row, string Code, string? Field)> Defects,
    IReadOnlyDictionary<int, TruthRow> Rows);

internal sealed record TruthRow(string LoanNumber, bool Accepted, string Status, string LpiStage);

/// <summary>Writes the benchmark files with DataGen into a temporary directory.</summary>
internal static class Datasets
{
    public static Dataset Generate(BenchFormat format, BenchOptions options, string directory)
    {
        var dialect = LenderDialect.For(format.Lender);
        var baseOptions = new GeneratorOptions
        {
            Lenders = [format.Lender],
            Rows = options.Rows,
            ErrorRate = options.ErrorRate,
            Seed = options.Seed,
            AsOf = BenchOptions.AsOf,
        };

        var basePath = Path.Combine(directory, $"{format.Name}-base.{format.Name}");
        var truth = Write(dialect, baseOptions, basePath);

        // Same content, different bytes (the SHA-256 duplicate check would skip identical bytes):
        // one trailing newline, which all three parsers ignore.
        var resendPath = Path.Combine(directory, $"{format.Name}-resend.{format.Name}");
        File.Copy(basePath, resendPath, overwrite: true);
        File.AppendAllText(resendPath, "\n");

        var changedPath = Path.Combine(directory, $"{format.Name}-changed.{format.Name}");
        Write(dialect, baseOptions with { ChangeRate = options.ChangeRate }, changedPath);

        var messyPath = Path.Combine(directory, $"{format.Name}-messy.{format.Name}");
        var messyTruth = Write(dialect, baseOptions with { Messy = true }, messyPath);

        return new Dataset(format, basePath, resendPath, changedPath, messyPath, truth, messyTruth);
    }

    private static GroundTruth Write(LenderDialect dialect, GeneratorOptions options, string path)
    {
        using (var data = File.Create(path))
        using (var manifest = File.Create(path + ".truth.json"))
        using (var loans = File.Create(path + ".truth-loans.csv"))
        {
            GenerationRunner.Run(dialect, options, data, manifest, loans);
        }

        return new GroundTruth(ReadDefects(path + ".truth.json"), ReadRows(path + ".truth-loans.csv"));
    }

    private static HashSet<(int, string, string?)> ReadDefects(string manifestPath)
    {
        using var stream = File.OpenRead(manifestPath);
        using var doc = JsonDocument.Parse(stream);
        var set = new HashSet<(int, string, string?)>();
        foreach (var d in doc.RootElement.GetProperty("defects").EnumerateArray())
        {
            set.Add((d.GetProperty("rowNumber").GetInt32(), d.GetProperty("code").GetString()!, d.GetProperty("field").GetString()));
        }

        return set;
    }

    private static Dictionary<int, TruthRow> ReadRows(string loansPath)
    {
        // rowNumber,loanNumber,accepted,status,lpiStage,lapsedSince
        var rows = new Dictionary<int, TruthRow>();
        foreach (var line in File.ReadLines(loansPath).Skip(1))
        {
            if (line.Length == 0)
            {
                continue;
            }

            var parts = line.Split(',');
            rows[int.Parse(parts[0], CultureInfo.InvariantCulture)] = new TruthRow(parts[1], parts[2] == "true", parts[3], parts[4]);
        }

        return rows;
    }
}
