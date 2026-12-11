using System.Diagnostics;
using System.Text.Json;
using LoanTracker.DataGen;
using LoanTracker.DataGen.Dialects;
using LoanTracker.DataGen.Generation;
using LoanTracker.DataGen.Model;
using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;

namespace LoanTracker.UnitTests.DataGen;

public class DataGeneratorTests
{
    internal static readonly DateOnly AsOf = new(2026, 12, 1);

    internal static GeneratorOptions Options(int rows, double errorRate = 0.03, int seed = 42, bool messy = false) =>
        new() { Rows = rows, ErrorRate = errorRate, Seed = seed, AsOf = AsOf, Messy = messy };

    internal static (byte[] Data, byte[] Manifest, byte[] Loans) Run(string lender, GeneratorOptions options)
    {
        using var data = new MemoryStream();
        using var manifest = new MemoryStream();
        using var loans = new MemoryStream();
        GenerationRunner.Run(LenderDialect.For(lender), options, data, manifest, loans);
        return (data.ToArray(), manifest.ToArray(), loans.ToArray());
    }

    [Theory]
    [InlineData("ACB", false)]
    [InlineData("ACB", true)]
    [InlineData("HCFCU", false)]
    [InlineData("HCFCU", true)]
    [InlineData("GCS", false)]
    [InlineData("GCS", true)]
    public void SameSeed_ProducesByteIdenticalFiles(string lender, bool messy)
    {
        var first = Run(lender, Options(2_000, messy: messy));
        var second = Run(lender, Options(2_000, messy: messy));

        Assert.Equal(first.Data, second.Data);
        Assert.Equal(first.Manifest, second.Manifest);
        Assert.Equal(first.Loans, second.Loans);
    }

    [Theory]
    [InlineData("ACB")]
    [InlineData("HCFCU")]
    [InlineData("GCS")]
    public void DifferentSeed_ProducesDifferentFiles(string lender)
    {
        Assert.NotEqual(Run(lender, Options(500, seed: 1)).Data, Run(lender, Options(500, seed: 2)).Data);
    }

    [Theory]
    [InlineData("ACB")]
    [InlineData("HCFCU")]
    [InlineData("GCS")]
    public void ChangeRate_LowersThePrincipalOfAboutThatShareOfLoans_AndNothingElse(string lender)
    {
        var dialect = LenderDialect.For(lender);
        var baseRows = DataGenerator.Generate(dialect, Options(4_000)).ToList();
        var nextRows = DataGenerator.Generate(dialect, Options(4_000) with { ChangeRate = 0.05 }).ToList();

        var changed = 0;
        foreach (var (before, after) in baseRows.Zip(nextRows))
        {
            Assert.Equal(before.Loan.Loan.LoanNumber, after.Loan.Loan.LoanNumber);
            Assert.Equal(before.Loan.Loan.OriginalBalance, after.Loan.Loan.OriginalBalance);
            Assert.Equal(
                before.Loan.Loan.Policies.Select(p => (p.PolicyNumber, p.CoverageAmount, p.ExpirationDate)),
                after.Loan.Loan.Policies.Select(p => (p.PolicyNumber, p.CoverageAmount, p.ExpirationDate)));
            Assert.Equal(before.Defect?.Code, after.Defect?.Code);

            if (after.Loan.Loan.PrincipalBalance != before.Loan.Loan.PrincipalBalance)
            {
                changed++;
                Assert.Equal(decimal.Round(before.Loan.Loan.PrincipalBalance * 0.995m, 2), after.Loan.Loan.PrincipalBalance);
            }
        }

        Assert.InRange(changed, 120, 280); // ~5% of 4,000
    }

    [Fact]
    public void ErrorRate_DoesNotChangeTheUnderlyingLoans()
    {
        var dialect = LenderDialect.For("GCS");
        var clean = DataGenerator.Generate(dialect, Options(1_000, errorRate: 0)).Select(r => r.Loan.Loan.PrincipalBalance).ToList();
        var dirty = DataGenerator.Generate(dialect, Options(1_000, errorRate: 0.2)).Select(r => r.Loan.Loan.PrincipalBalance).ToList();
        Assert.Equal(clean, dirty);
    }

    [Theory]
    [InlineData("ACB")]
    [InlineData("HCFCU")]
    [InlineData("GCS")]
    public void StatusMix_On10kRows_IsWithinTolerance(string lender)
    {
        var rows = DataGenerator.Generate(LenderDialect.For(lender), Options(10_000, errorRate: 0)).ToList();
        double Share(CoverageStatus status) => rows.Count(r => r.Loan.Expected.Status == status) / (double)rows.Count;

        Assert.InRange(Share(CoverageStatus.Compliant), 0.75, 0.81);
        Assert.InRange(Share(CoverageStatus.ExpiringSoon), 0.065, 0.095);
        Assert.InRange(Share(CoverageStatus.Lapsed), 0.05, 0.07);
        Assert.InRange(Share(CoverageStatus.Underinsured), 0.022, 0.038);
        Assert.InRange(Share(CoverageStatus.Missing), 0.04, 0.06); // 3% missing flood + 2% missing hazard

        // Missing flood specifically: a flood zone loan with no flood policy at all.
        var missingFlood = rows.Count(r => CoverageEvaluator.RequiresFlood(r.Loan.Loan.FloodZone)
            && r.Loan.Loan.Policies.All(p => p.CoverageType != CoverageType.Flood)) / (double)rows.Count;
        Assert.InRange(missingFlood, 0.022, 0.038);
    }

    [Theory]
    [InlineData("ACB")]
    [InlineData("HCFCU")]
    [InlineData("GCS")]
    public void Scenario_MatchesEvaluatedStatus(string lender)
    {
        foreach (var row in DataGenerator.Generate(LenderDialect.For(lender), Options(5_000, errorRate: 0)))
        {
            var expected = row.Loan.Scenario switch
            {
                Scenario.Compliant => CoverageStatus.Compliant,
                Scenario.ExpiringSoon => CoverageStatus.ExpiringSoon,
                Scenario.Lapsed => CoverageStatus.Lapsed,
                Scenario.Underinsured => CoverageStatus.Underinsured,
                _ => CoverageStatus.Missing,
            };
            Assert.True(expected == row.Loan.Expected.Status, $"Row {row.Loan.RowNumber}: {row.Loan.Scenario} evaluated as {row.Loan.Expected.Status}");
        }
    }

    [Fact]
    public void Lapsed_CoversEveryLpiStage_AndStaysWithin120Days()
    {
        var lapsed = DataGenerator.Generate(LenderDialect.For("HCFCU"), Options(10_000, errorRate: 0))
            .Where(r => r.Loan.Expected.Status == CoverageStatus.Lapsed)
            .ToList();

        Assert.Contains(lapsed, r => r.Loan.Expected.LpiStage == LpiStage.FirstNotice);
        Assert.Contains(lapsed, r => r.Loan.Expected.LpiStage == LpiStage.SecondNotice);
        Assert.Contains(lapsed, r => r.Loan.Expected.LpiStage == LpiStage.ForcePlace);
        Assert.All(lapsed, r => Assert.InRange(r.Loan.Expected.Findings.Max(f => f.DaysLapsed ?? 0), 1, 120));
    }

    [Theory]
    [InlineData("HCFCU")]
    [InlineData("GCS")]
    public void NestedLayouts_CarryRenewalsCancellationsAndWind(string lender)
    {
        var loans = DataGenerator.Generate(LenderDialect.For(lender), Options(5_000, errorRate: 0)).Select(r => r.Loan.Loan).ToList();

        Assert.Contains(loans, l => l.Policies.Any(p => p.CancellationDate is not null));
        Assert.Contains(loans, l => l.Policies.GroupBy(p => p.CoverageType).Any(g => g.Count() > 1));
        Assert.Contains(loans, l => l.Policies.Any(p => p.CoverageType == CoverageType.Wind));
    }

    [Fact]
    public void Loans_AreRealisticTexasMortgages()
    {
        var rows = DataGenerator.Generate(LenderDialect.For("GCS"), Options(10_000, errorRate: 0)).ToList();
        var cities = TexasGeography.Cities.ToDictionary(c => c.Name);

        foreach (var row in rows)
        {
            var loan = row.Loan.Loan;
            Assert.Equal("TX", loan.PropertyState);
            Assert.Contains(loan.PropertyZip, cities[loan.PropertyCity].Zips);
            Assert.InRange(loan.OriginationDate, new DateOnly(1995, 1, 1), AsOf);
            Assert.True(loan.MaturityDate > AsOf, "Loans on the book have not matured yet.");
            Assert.Contains(row.Loan.TermYears, new[] { 15, 30 });
            Assert.True(loan.PrincipalBalance >= 0);
            if (loan.LoanType != LoanType.Heloc)
            {
                Assert.True(loan.PrincipalBalance <= loan.OriginalBalance);
            }

            Assert.All(loan.Policies, p => Assert.Equal(p.EffectiveDate.AddYears(1), p.ExpirationDate));
        }

        Assert.All(rows.Where(r => r.Loan.Loan.LoanType == LoanType.Jumbo), r => Assert.True(r.Loan.Loan.OriginalBalance >= 700_000m));
        Assert.All(rows.Where(r => r.Loan.Loan.LoanType == LoanType.Heloc), r => Assert.True(r.Loan.Loan.OriginalBalance <= 200_000m));
        Assert.Contains(rows, r => r.Loan.Loan.OriginationDate.Year < 2005);

        // Compliant coverage is at or above principal.
        var compliant = rows.Where(r => r.Loan.Expected.Status == CoverageStatus.Compliant).SelectMany(r => r.Loan.Loan.Policies.Select(p => (r.Loan.Loan, p)));
        Assert.All(compliant.Where(x => x.p.IsInForceOn(AsOf)), x => Assert.True(x.p.CoverageAmount >= x.Loan.PrincipalBalance));
    }

    [Fact]
    public void CoastalCities_AreInSpecialFloodHazardAreasMoreOften()
    {
        var rows = DataGenerator.Generate(LenderDialect.For("ACB"), Options(10_000, errorRate: 0)).Select(r => r.Loan.Loan).ToList();
        var exposure = TexasGeography.Cities.ToDictionary(c => c.Name, c => c.Exposure);

        double SfhaShare(FloodExposure e)
        {
            var group = rows.Where(l => exposure[l.PropertyCity] == e).ToList();
            return group.Count(l => CoverageEvaluator.RequiresFlood(l.FloodZone)) / (double)group.Count;
        }

        Assert.True(SfhaShare(FloodExposure.Coastal) > SfhaShare(FloodExposure.Inland) * 2);
        Assert.Contains(rows, l => exposure[l.PropertyCity] == FloodExposure.Coastal && l.FloodZone is "V" or "VE");
    }

    [Theory]
    [InlineData("ACB", 0.03)]
    [InlineData("HCFCU", 0.03)]
    [InlineData("GCS", 0.03)]
    [InlineData("GCS", 0.25)]
    public void Defects_HitExactlyTheRequestedRate_OnePerRow(string lender, double rate)
    {
        var rows = DataGenerator.Generate(LenderDialect.For(lender), Options(10_000, errorRate: rate)).ToList();
        var defects = rows.Where(r => r.Defect is not null).Select(r => r.Defect!).ToList();

        Assert.Equal(DefectInjector.ExpectedDefects(10_000, rate), defects.Count);
        Assert.Equal(defects.Count, defects.Select(d => d.RowNumber).Distinct().Count());
        Assert.All(defects, d => Assert.Contains(d.Code, DefectInjector.SupportedCodes));
    }

    [Theory]
    [InlineData("ACB")]
    [InlineData("HCFCU")]
    [InlineData("GCS")]
    public void Defects_CoverEveryApplicableCode(string lender)
    {
        var codes = DataGenerator.Generate(LenderDialect.For(lender), Options(10_000, errorRate: 0.05))
            .Where(r => r.Defect is not null)
            .Select(r => r.Defect!.Code)
            .ToHashSet();

        Assert.Equal(DefectInjector.SupportedCodes.Order(), codes.Order());
    }

    [Theory]
    [InlineData("ACB", false)]
    [InlineData("ACB", true)]
    [InlineData("HCFCU", false)]
    [InlineData("HCFCU", true)]
    [InlineData("GCS", false)]
    [InlineData("GCS", true)]
    public void EveryDefect_YieldsExactlyItsOneError_AndCleanRowsYieldNone(string lender, bool messy)
    {
        var dialect = LenderDialect.For(lender);
        var validator = new ReferenceValidator(dialect, AsOf);

        foreach (var row in DataGenerator.Generate(dialect, Options(20_000, errorRate: 0.1, seed: 7, messy: messy)))
        {
            var errors = validator.Validate(row.Record);
            if (row.Defect is { } defect)
            {
                var error = Assert.Single(errors);
                Assert.Equal((defect.Code, defect.Field), (error.Code, error.Field));
            }
            else
            {
                Assert.True(errors.Count == 0, $"Row {row.Record.RowNumber} should be valid but got {string.Join(", ", errors)}");
            }
        }
    }

    [Theory]
    [InlineData("ACB")]
    [InlineData("HCFCU")]
    [InlineData("GCS")]
    public void TruthManifest_IsConsistentWithGeneratedRows(string lender)
    {
        var options = Options(5_000, errorRate: 0.04);
        var rows = DataGenerator.Generate(LenderDialect.For(lender), options).ToList();
        var (_, manifestBytes, loansBytes) = Run(lender, options);

        using var manifest = JsonDocument.Parse(manifestBytes);
        var root = manifest.RootElement;
        Assert.Equal(lender, root.GetProperty("lender").GetString());
        Assert.Equal(LenderDialect.For(lender).FileName(AsOf), root.GetProperty("file").GetString());
        Assert.Equal(5_000, root.GetProperty("rows").GetInt32());

        var summary = root.GetProperty("summary");
        var defects = root.GetProperty("defects").EnumerateArray().ToList();
        Assert.Equal(200, defects.Count);
        Assert.Equal(200, summary.GetProperty("rejectedRows").GetInt32());
        Assert.Equal(4_800, summary.GetProperty("acceptedRows").GetInt32());
        Assert.Equal(200, summary.GetProperty("defectsByCode").EnumerateObject().Sum(p => p.Value.GetInt32()));
        Assert.Equal(4_800, summary.GetProperty("statusCounts").EnumerateObject().Sum(p => p.Value.GetInt32()));
        Assert.Equal(4_800, summary.GetProperty("lpiStageCounts").EnumerateObject().Sum(p => p.Value.GetInt32()));

        var expectedDefects = rows.Where(r => r.Defect is not null).Select(r => r.Defect!).ToList();
        for (var i = 0; i < defects.Count; i++)
        {
            Assert.Equal(expectedDefects[i].RowNumber, defects[i].GetProperty("rowNumber").GetInt32());
            Assert.Equal(expectedDefects[i].LoanNumber, defects[i].GetProperty("loanNumber").GetString());
            Assert.Equal(expectedDefects[i].Code, defects[i].GetProperty("code").GetString());
            Assert.Equal(expectedDefects[i].Field, defects[i].GetProperty("field").GetString());
        }

        var compliant = rows.Count(r => r.Defect is null && r.Loan.Expected.Status == CoverageStatus.Compliant);
        Assert.Equal(compliant, summary.GetProperty("statusCounts").GetProperty("Compliant").GetInt32());

        // Duplicates point at an earlier, accepted row with the same loan number.
        foreach (var d in expectedDefects.Where(d => d.Code == ErrorCodes.DuplicateLoan))
        {
            var original = rows[d.DuplicateOfRow!.Value - 1];
            Assert.True(original.Record.RowNumber < d.RowNumber);
            Assert.Null(original.Defect);
            Assert.Equal(original.Record.LoanNumber, d.LoanNumber);
        }

        var loanLines = System.Text.Encoding.UTF8.GetString(loansBytes).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("rowNumber,loanNumber,accepted,status,lpiStage,lapsedSince", loanLines[0]);
        Assert.Equal(5_001, loanLines.Length);
        Assert.Equal(200, loanLines.Count(l => l.Contains(",false,", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("ACB")]
    [InlineData("HCFCU")]
    [InlineData("GCS")]
    public void HundredThousandRows_StreamQuickly(string lender)
    {
        using var sink = new CountingStream();
        var stopwatch = Stopwatch.StartNew();
        var result = GenerationRunner.Run(LenderDialect.For(lender), Options(100_000), sink, Stream.Null, Stream.Null);
        stopwatch.Stop();

        Assert.Equal(100_000, result.Rows);
        Assert.Equal(3_000, result.Defects);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), $"Took {stopwatch.Elapsed}.");

        // Streaming: the writer pushed data out in many chunks instead of buffering the file.
        Assert.True(sink.Writes > 100, $"Only {sink.Writes} writes to the output stream.");
        Assert.True(sink.LargestWrite < 1 << 20, $"A single write of {sink.LargestWrite} bytes suggests buffering.");
    }

    private sealed class CountingStream : Stream
    {
        public int Writes { get; private set; }
        public int LargestWrite { get; private set; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Writes++;
            LargestWrite = Math.Max(LargestWrite, buffer.Length);
        }
    }
}
