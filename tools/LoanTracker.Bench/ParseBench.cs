namespace LoanTracker.Bench;

using System.Diagnostics;
using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Profiles;

/// <summary>Parse + map + validate throughput (no database), and accuracy against ground truth.</summary>
internal static class ParseBench
{
    private static readonly FileLenderProfileProvider Profiles = new(new IngestionOptions());

    public static async Task<ParseResult> MeasureAsync(Dataset dataset, BenchOptions options)
    {
        var reader = new LoanFileReader();
        var profile = Profiles.Find(dataset.Format.Lender)!;
        var timings = new List<double>();
        var rows = 0;

        for (var run = 0; run < options.Warmup + options.Runs; run++)
        {
            await using var file = OpenRead(dataset.BasePath);
            var stopwatch = Stopwatch.StartNew();
            rows = 0;
            await foreach (var result in reader.ReadAsync(file, profile, BenchOptions.AsOf).ConfigureAwait(false))
            {
                rows++;
                GC.KeepAlive(result);
            }

            stopwatch.Stop();
            if (run >= options.Warmup)
            {
                timings.Add(stopwatch.Elapsed.TotalMilliseconds);
            }
        }

        var median = Stats.Median(timings);
        return new ParseResult(dataset.Format.Name, rows, dataset.BaseBytes, median, rows / (median / 1000), timings);
    }

    /// <summary>
    /// Reads the file with the real engine and compares every reported error with the injected defects
    /// (row, code, field), and every accepted row's coverage status and LPI stage with the generator's.
    /// </summary>
    public static async Task<AccuracyCounts> MeasureAccuracyAsync(BenchFormat format, string path, GroundTruth truth)
    {
        var reader = new LoanFileReader();
        var profile = Profiles.Find(format.Lender)!;
        var actual = new HashSet<(int Row, string Code, string? Field)>();
        var counts = new AccuracyCounts();

        await using var file = OpenRead(path);
        await foreach (var result in reader.ReadAsync(file, profile, BenchOptions.AsOf).ConfigureAwait(false))
        {
            counts.Rows++;
            var expected = truth.Rows[result.RowNumber];
            if (result.IsValid != expected.Accepted)
            {
                counts.RowOutcomeMismatches++;
            }

            foreach (var e in result.Errors)
            {
                actual.Add((e.RowNumber, e.Code, e.Field));
            }

            if (result.Record is { } record && expected.Accepted)
            {
                counts.StatusCompared++;
                var assessment = CoverageEvaluator.Evaluate(ToLoan(record), BenchOptions.AsOf);
                if (assessment.Status.ToString() == expected.Status)
                {
                    counts.StatusAgreed++;
                }

                if (assessment.LpiStage.ToString() == expected.LpiStage)
                {
                    counts.StageAgreed++;
                }
            }
        }

        foreach (var defect in truth.Defects)
        {
            counts.For(defect.Code).Expected++;
            if (actual.Contains(defect))
            {
                counts.For(defect.Code).TruePositives++;
            }
        }

        foreach (var error in actual.Where(e => !truth.Defects.Contains(e)))
        {
            counts.For(error.Code).FalsePositives++;
        }

        return counts;
    }

    internal static FileStream OpenRead(string path)
        => new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan);

    private static Loan ToLoan(LoanRecord r)
    {
        var loan = new Loan
        {
            LoanNumber = r.LoanNumber,
            BorrowerName = r.BorrowerName,
            PropertyStreet = r.PropertyStreet,
            PropertyCity = r.PropertyCity,
            PropertyState = r.PropertyState,
            PropertyZip = r.PropertyZip,
            LoanType = r.LoanType,
            OriginalBalance = r.OriginalBalance,
            PrincipalBalance = r.PrincipalBalance,
            OriginationDate = r.OriginationDate,
            MaturityDate = r.MaturityDate,
            FloodZone = r.FloodZone,
        };
        foreach (var p in r.Policies)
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

        return loan;
    }
}

internal sealed record ParseResult(string Format, int Rows, long Bytes, double MedianMs, double RowsPerSecond, IReadOnlyList<double> RunsMs)
{
    public double MegabytesPerSecond => Bytes / 1024d / 1024d / (MedianMs / 1000);
}

/// <summary>Per error code: expected (injected), detected with the right row/field, and false alarms.</summary>
internal sealed class CodeCounts
{
    public int Expected { get; set; }
    public int TruePositives { get; set; }
    public int FalsePositives { get; set; }
    public int FalseNegatives => Expected - TruePositives;
    public double Precision => TruePositives + FalsePositives == 0 ? 1 : (double)TruePositives / (TruePositives + FalsePositives);
    public double Recall => Expected == 0 ? 1 : (double)TruePositives / Expected;

    public void Add(CodeCounts other)
    {
        Expected += other.Expected;
        TruePositives += other.TruePositives;
        FalsePositives += other.FalsePositives;
    }
}

internal sealed class AccuracyCounts
{
    public SortedDictionary<string, CodeCounts> ByCode { get; } = new(StringComparer.Ordinal);
    public int Rows { get; set; }
    public int RowOutcomeMismatches { get; set; }
    public int StatusCompared { get; set; }
    public int StatusAgreed { get; set; }
    public int StageAgreed { get; set; }

    public CodeCounts For(string code)
    {
        if (!ByCode.TryGetValue(code, out var counts))
        {
            ByCode[code] = counts = new CodeCounts();
        }

        return counts;
    }

    public CodeCounts Overall()
    {
        var total = new CodeCounts();
        foreach (var c in ByCode.Values)
        {
            total.Add(c);
        }

        return total;
    }

    public void Add(AccuracyCounts other)
    {
        foreach (var (code, c) in other.ByCode)
        {
            For(code).Add(c);
        }

        Rows += other.Rows;
        RowOutcomeMismatches += other.RowOutcomeMismatches;
        StatusCompared += other.StatusCompared;
        StatusAgreed += other.StatusAgreed;
        StageAgreed += other.StageAgreed;
    }
}

internal static class Stats
{
    public static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        var sorted = values.Order().ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
