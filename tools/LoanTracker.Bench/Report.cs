namespace LoanTracker.Bench;

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

internal sealed record MachineInfo(string Os, string Architecture, string Runtime, int LogicalCpus, string? CpuModel, double? MemoryGb, string? PostgreSql, string Database)
{
    public static MachineInfo Collect(string? postgreSql, string database)
    {
        string? cpu = null;
        double? memoryGb = null;
        if (OperatingSystem.IsLinux())
        {
            cpu = ReadProcValue("/proc/cpuinfo", "model name");
            if (ReadProcValue("/proc/meminfo", "MemTotal") is { } mem
                && long.TryParse(mem.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0], CultureInfo.InvariantCulture, out var kb))
            {
                memoryGb = Math.Round(kb / 1024d / 1024d, 1);
            }
        }

        return new MachineInfo(RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString(),
            RuntimeInformation.FrameworkDescription, Environment.ProcessorCount, cpu, memoryGb, postgreSql, database);
    }

    private static string? ReadProcValue(string path, string key)
    {
        try
        {
            return File.ReadLines(path)
                .Where(l => l.StartsWith(key, StringComparison.Ordinal))
                .Select(l => l[(l.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim())
                .FirstOrDefault();
        }
        catch (IOException)
        {
            return null;
        }
    }
}

internal sealed record AccuracyRow(string Code, int Expected, int TruePositives, int FalsePositives, int FalseNegatives, double Precision, double Recall);

internal sealed record AccuracyReport(
    int Rows, IReadOnlyList<AccuracyRow> ByCode, AccuracyRow Overall, int RowOutcomeMismatches,
    int StatusCompared, int StatusAgreed, int StageAgreed, IReadOnlyList<DbAgreement> Database)
{
    public static AccuracyReport From(AccuracyCounts counts, IReadOnlyList<DbAgreement> database)
    {
        static AccuracyRow Row(string code, CodeCounts c) => new(code, c.Expected, c.TruePositives, c.FalsePositives, c.FalseNegatives, c.Precision, c.Recall);
        return new AccuracyReport(counts.Rows, [.. counts.ByCode.Select(kv => Row(kv.Key, kv.Value))], Row("overall", counts.Overall()),
            counts.RowOutcomeMismatches, counts.StatusCompared, counts.StatusAgreed, counts.StageAgreed, database);
    }
}

internal sealed record BenchReport(
    string Date,
    string Label,
    IReadOnlyDictionary<string, string> Settings,
    MachineInfo Machine,
    IReadOnlyList<ParseResult> Parse,
    IReadOnlyList<ImportScenarioResult> Imports,
    IReadOnlyList<ReevaluationResultSummary> Reevaluation,
    AccuracyReport Accuracy)
{
    public const string StartMarker = "<!-- bench:results:start -->";
    public const string EndMarker = "<!-- bench:results:end -->";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public string ToMarkdown()
    {
        var md = new StringBuilder();
        var memory = Machine.MemoryGb is { } gb ? Inv($"{gb:0.#} GB RAM, ") : "";
        md.AppendLine(Inv($"Run {Date} · {Label} · {Machine.LogicalCpus} logical CPUs ({Machine.CpuModel ?? "unknown CPU"}), {memory}{Machine.Os}, {Machine.Runtime}, PostgreSQL {Machine.PostgreSql ?? "n/a"} ({Machine.Database})."));
        md.AppendLine();

        md.AppendLine("**Parse + map + validate** (no database, median)");
        md.AppendLine();
        md.AppendLine("| Format | Rows | File MB | Median ms | Rows/s | MB/s |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|");
        foreach (var p in Parse)
        {
            md.AppendLine(Inv($"| {p.Format.ToUpperInvariant()} | {p.Rows:N0} | {p.Bytes / 1024d / 1024d:N1} | {p.MedianMs:N0} | **{p.RowsPerSecond:N0}** | {p.MegabytesPerSecond:N1} |"));
        }

        if (Imports.Count > 0)
        {
            md.AppendLine();
            md.AppendLine("**End-to-end import** (`ImportService`: hash, parse, validate, evaluate coverage, write to PostgreSQL; median)");
            md.AppendLine();
            md.AppendLine("| Format | Scenario | Rows | Median ms | Rows/s | Inserted | Updated | Unchanged | Rejected |");
            md.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|");
            foreach (var i in Imports)
            {
                md.AppendLine(Inv($"| {i.Format.ToUpperInvariant()} | {i.Scenario} | {i.Rows:N0} | {i.MedianMs:N0} | **{i.RowsPerSecond:N0}** | {i.Inserted:N0} | {i.Updated:N0} | {i.Unchanged:N0} | {i.Rejected:N0} |"));
            }

            md.AppendLine();
            md.AppendLine(Inv($"**Coverage re-evaluation** (daily job, {ImportBench.ReevaluationDaysLater} days after the import date; median)"));
            md.AppendLine();
            md.AppendLine("| Format | Loans | Changed | Median ms | Loans/s |");
            md.AppendLine("|---|---:|---:|---:|---:|");
            foreach (var r in Reevaluation)
            {
                md.AppendLine(Inv($"| {r.Format.ToUpperInvariant()} | {r.Loans:N0} | {r.Changed:N0} | {r.MedianMs:N0} | **{r.LoansPerSecond:N0}** |"));
            }
        }

        md.AppendLine();
        md.AppendLine(Inv($"**Validation accuracy** vs. generator ground truth ({Accuracy.Rows:N0} rows: clean + messy files of every format)"));
        md.AppendLine();
        md.AppendLine("| Error code | Injected | Detected | False alarms | Missed | Precision | Recall |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|---:|");
        foreach (var a in Accuracy.ByCode.Append(Accuracy.Overall))
        {
            var name = a.Code == "overall" ? "**overall**" : $"`{a.Code}`";
            md.AppendLine(Inv($"| {name} | {a.Expected:N0} | {a.TruePositives:N0} | {a.FalsePositives:N0} | {a.FalseNegatives:N0} | {a.Precision:P2} | {a.Recall:P2} |"));
        }

        md.AppendLine();
        md.AppendLine(Inv($"Row outcome (accepted vs. rejected) mismatches: {Accuracy.RowOutcomeMismatches:N0}. ") +
            Inv($"Coverage status agreement: {Accuracy.StatusAgreed:N0}/{Accuracy.StatusCompared:N0} ({Ratio(Accuracy.StatusAgreed, Accuracy.StatusCompared):P2}); ") +
            Inv($"LPI stage agreement: {Accuracy.StageAgreed:N0}/{Accuracy.StatusCompared:N0} ({Ratio(Accuracy.StageAgreed, Accuracy.StatusCompared):P2})."));
        if (Accuracy.Database.Count > 0)
        {
            var expected = Accuracy.Database.Sum(d => d.ExpectedLoans);
            var stored = Accuracy.Database.Sum(d => d.StoredLoans);
            var status = Accuracy.Database.Sum(d => d.StatusAgreed);
            md.AppendLine(Inv($"Stored in PostgreSQL after the first import: {stored:N0} loans for {expected:N0} expected; ") +
                Inv($"stored status agrees with the truth for {status:N0} ({Ratio(status, expected):P2})."));
        }

        return md.ToString();
    }

    /// <summary>Replaces the text between the result markers of a Markdown file. Returns false without markers.</summary>
    public bool TryUpdateDocs(string path)
    {
        var text = File.ReadAllText(path);
        var start = text.IndexOf(StartMarker, StringComparison.Ordinal);
        var end = text.IndexOf(EndMarker, StringComparison.Ordinal);
        if (start < 0 || end < start)
        {
            return false;
        }

        var updated = text[..(start + StartMarker.Length)] + "\n" + ToMarkdown() + text[end..];
        File.WriteAllText(path, updated);
        return true;
    }

    private static double Ratio(int a, int b) => b == 0 ? 1 : (double)a / b;

    private static string Inv(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);
}
