namespace LoanTracker.UnitTests.Ingestion;

using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using static LoanTracker.UnitTests.Ingestion.IngestionTestData;

/// <summary>
/// The hand-written files in samples/ double as demo data and as golden tests: every deliberate defect
/// must be reported with the exact row, field and code, and nothing else may be rejected.
/// </summary>
public class GoldenSampleTests
{
    private static async Task<List<RecordResult>> ReadSampleAsync(string fileName, string lenderCode)
    {
        await using var stream = File.OpenRead(Path.Combine(SamplesDirectory, fileName));
        return await ReadAllAsync(stream, Profile(lenderCode));
    }

    [Fact]
    public async Task Acb_csv_sample_reports_exact_errors()
    {
        var results = await ReadSampleAsync("ACB_portfolio_20261201.csv", "ACB");

        Assert.Equal(12, results.Count);
        Assert.Equal([1, 2, 3, 4, 12], results.Where(r => r.IsValid).Select(r => r.RowNumber));
        Assert.Equal(
            new[]
            {
                "10||MALFORMED_RECORD",
                "11|FloodZone|UNKNOWN_CODE",
                "11|OriginationDate|FUTURE_DATE",
                "11|Policies[1].ExpirationDate|DATE_ORDER",
                "5|PropertyState|INVALID_STATE",
                "5|PropertyZip|INVALID_ZIP",
                "6|LoanType|UNKNOWN_CODE",
                "6|OriginalBalance|INVALID_AMOUNT",
                "6|PrincipalBalance|NON_POSITIVE_AMOUNT",
                "7|MaturityDate|DATE_ORDER",
                "7|PrincipalBalance|BALANCE_EXCEEDS_ORIGINAL",
                "8|LoanNumber|DUPLICATE_LOAN",
                "9|BorrowerName|REQUIRED",
                "9|OriginationDate|INVALID_DATE",
                "9|Policies[0].CoverageAmount|POLICY_INCOMPLETE",
                "9|Policies[0].EffectiveDate|POLICY_INCOMPLETE",
                "9|Policies[0].ExpirationDate|POLICY_INCOMPLETE",
            },
            Keys(results));
    }

    [Fact]
    public async Task Acb_csv_sample_maps_values()
    {
        var results = await ReadSampleAsync("ACB_portfolio_20261201.csv", "ACB");

        var garza = results[0].Record!;
        Assert.Equal("ACB-0000001", garza.LoanNumber);
        Assert.Equal("Maria Garza", garza.BorrowerName);
        Assert.Equal(LoanType.Conventional, garza.LoanType);
        Assert.Equal(245_000.00m, garza.OriginalBalance);
        Assert.Equal(198_431.22m, garza.PrincipalBalance);
        Assert.Equal(new DateOnly(2019, 3, 15), garza.OriginationDate);
        Assert.Equal("X", garza.FloodZone);
        var hazard = Assert.Single(garza.Policies);
        Assert.Equal(CoverageType.Hazard, hazard.CoverageType);
        Assert.Equal(new DateOnly(2027, 3, 1), hazard.ExpirationDate);
        Assert.Null(hazard.CancellationDate);

        var castillo = results[1].Record!;
        Assert.Equal([CoverageType.Hazard, CoverageType.Flood], castillo.Policies.Select(p => p.CoverageType));

        var reyes = results[3].Record!;
        Assert.Equal("TX", reyes.PropertyState);
        Assert.Equal(new DateOnly(2017, 7, 4), reyes.OriginationDate);
        Assert.Null(reyes.FloodZone);

        var malformed = Assert.Single(results[9].Errors);
        Assert.Equal("ACB-0000010", malformed.LoanNumber);
    }

    [Fact]
    public async Task Hcfcu_json_sample_reports_exact_errors()
    {
        var results = await ReadSampleAsync("HCFCU_loans_2026-12-01.json", "HCFCU");

        Assert.Equal(10, results.Count);
        Assert.Equal([1, 2, 3, 4, 10], results.Where(r => r.IsValid).Select(r => r.RowNumber));
        Assert.Equal(
            new[]
            {
                "5|FloodZone|UNKNOWN_CODE",
                "5|LoanType|UNKNOWN_CODE",
                "6|OriginalBalance|NON_POSITIVE_AMOUNT",
                "6|OriginationDate|INVALID_DATE",
                "6|Policies[0].CoverageType|UNKNOWN_CODE",
                "7|Policies[0].CoverageAmount|INVALID_AMOUNT",
                "7|PropertyState|REQUIRED",
                "7|PropertyZip|INVALID_ZIP",
                "8||MALFORMED_RECORD",
                "9|Policies[0].CancellationDate|DATE_ORDER",
                "9|Policies[1].Carrier|POLICY_INCOMPLETE",
                "9|Policies[1].PolicyNumber|POLICY_INCOMPLETE",
            },
            Keys(results));
    }

    [Fact]
    public async Task Hcfcu_json_sample_maps_values()
    {
        var results = await ReadSampleAsync("HCFCU_loans_2026-12-01.json", "HCFCU");

        var nguyen = results[0].Record!;
        Assert.Equal("James Nguyen", nguyen.BorrowerName);
        Assert.Equal("88 River Rd", nguyen.PropertyStreet);
        Assert.Equal("AE", nguyen.FloodZone);
        Assert.Equal(287_512.40m, nguyen.PrincipalBalance);
        Assert.Equal([CoverageType.Hazard, CoverageType.Flood], nguyen.Policies.Select(p => p.CoverageType));

        // The all-null second insurance entry is "no policy", not an error.
        Assert.Single(results[1].Record!.Policies);
        // Amounts sent as "$215,000.00" strings are accepted.
        Assert.Equal(215_000m, results[2].Record!.OriginalBalance);
        Assert.Equal(LoanType.Heloc, results[3].Record!.LoanType);
        Assert.Empty(results[3].Record!.Policies);
        Assert.Equal(new DateOnly(2026, 11, 20), results[9].Record!.Policies[0].CancellationDate);

        Assert.Equal("HC-2024-000222", Assert.Single(results[7].Errors).LoanNumber);
    }

    [Fact]
    public async Task Gcs_xml_sample_reports_exact_errors()
    {
        var results = await ReadSampleAsync("GCS_PORTFOLIO_20261201.xml", "GCS");

        Assert.Equal(10, results.Count);
        Assert.Equal([1, 2, 3, 9, 10], results.Where(r => r.IsValid).Select(r => r.RowNumber));
        Assert.Equal(
            new[]
            {
                "4|LoanType|UNKNOWN_CODE",
                "4|PropertyZip|INVALID_ZIP",
                "5|LoanNumber|TOO_LONG",
                "5|OriginationDate|FUTURE_DATE",
                "6|BorrowerName|REQUIRED",
                "6|Policies[0].CoverageAmount|NON_POSITIVE_AMOUNT",
                "7|Policies[0].ExpirationDate|INVALID_DATE",
                "7|PrincipalBalance|BALANCE_EXCEEDS_ORIGINAL",
                "8|LoanNumber|DUPLICATE_LOAN",
            },
            Keys(results));
    }

    [Fact]
    public async Task Gcs_xml_sample_maps_values()
    {
        var results = await ReadSampleAsync("GCS_PORTFOLIO_20261201.xml", "GCS");

        var trevino = results[0].Record!;
        Assert.Equal("GCS-1000001", trevino.LoanNumber);
        Assert.Equal("Ana Treviño", trevino.BorrowerName);
        Assert.Equal("78401-2210", trevino.PropertyZip);
        Assert.Equal(LoanType.Fha, trevino.LoanType);
        Assert.Equal(161_220.75m, trevino.PrincipalBalance);
        Assert.Equal(new DateOnly(2048, 8, 1), trevino.MaturityDate);
        Assert.Equal("VE", trevino.FloodZone);
        Assert.Equal([CoverageType.Hazard, CoverageType.Flood, CoverageType.Wind], trevino.Policies.Select(p => p.CoverageType));
        Assert.All(trevino.Policies, p => Assert.Null(p.CancellationDate));

        // HELOC balance above the original line amount is allowed; <FloodZone/> means unknown.
        var whitfield = results[9].Record!;
        Assert.Equal(LoanType.Heloc, whitfield.LoanType);
        Assert.Null(whitfield.FloodZone);
    }

    [Fact]
    public async Task Samples_cover_every_error_code()
    {
        var codes = new HashSet<string>();
        foreach (var (file, lender) in new[]
                 {
                     ("ACB_portfolio_20261201.csv", "ACB"), ("HCFCU_loans_2026-12-01.json", "HCFCU"),
                     ("GCS_PORTFOLIO_20261201.xml", "GCS"),
                 })
        {
            codes.UnionWith((await ReadSampleAsync(file, lender)).SelectMany(r => r.Errors).Select(e => e.Code));
        }

        var allCodes = typeof(ErrorCodes).GetFields().Select(f => (string)f.GetValue(null)!);
        Assert.Empty(allCodes.Except(codes));
    }
}
