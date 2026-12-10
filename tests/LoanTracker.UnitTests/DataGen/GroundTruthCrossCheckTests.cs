namespace LoanTracker.UnitTests.DataGen;

using LoanTracker.DataGen;
using LoanTracker.DataGen.Dialects;
using LoanTracker.DataGen.Model;
using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Profiles;

/// <summary>
/// The strongest consistency check in the repo: files written by the generator are read back by the
/// REAL ingestion engine, and every reported error must match the generator's ground truth exactly
/// (no missed defects, no false alarms), and every accepted loan must get the coverage status the
/// generator intended.
/// </summary>
public class GroundTruthCrossCheckTests
{
    private static readonly DateOnly AsOf = new(2026, 12, 1);

    private static readonly FileLenderProfileProvider Profiles = new(new IngestionOptions());

    public static TheoryData<string, bool> Cases()
    {
        var data = new TheoryData<string, bool>();
        foreach (var code in new[] { "ACB", "HCFCU", "GCS" })
        {
            data.Add(code, false);
            data.Add(code, true);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task RealEngine_FindsExactlyTheInjectedDefects_AndIntendedStatuses(string lender, bool messy)
    {
        var dialect = LenderDialect.For(lender);
        var options = new GeneratorOptions { Rows = 5_000, ErrorRate = 0.1, Seed = 7, AsOf = AsOf, Messy = messy, Lenders = [lender] };

        using var data = new MemoryStream();
        using var manifest = new MemoryStream();
        using var truthLoans = new MemoryStream();
        GenerationRunner.Run(dialect, options, data, manifest, truthLoans);

        var expectedStatus = ReadExpectedStatuses(truthLoans);
        var truth = ReadTruthDefects(manifest);

        var reader = new LoanFileReader();
        var profile = Profiles.Find(lender)!;
        data.Position = 0;

        var actualErrors = new HashSet<(int Row, string Code, string? Field)>();
        var statusMismatches = new List<string>();
        var accepted = 0;
        await foreach (var result in reader.ReadAsync(data, profile, AsOf))
        {
            foreach (var e in result.Errors)
            {
                actualErrors.Add((e.RowNumber, e.Code, e.Field));
            }

            if (result.Record is { } record)
            {
                accepted++;
                var status = CoverageEvaluator.Evaluate(ToLoan(record), AsOf).Status;
                if (expectedStatus.TryGetValue(result.RowNumber, out var expected) && expected != status.ToString())
                {
                    statusMismatches.Add($"row {result.RowNumber}: expected {expected}, got {status}");
                }
            }
        }

        var missed = truth.Except(actualErrors).ToList();
        var falseAlarms = actualErrors.Except(truth).ToList();

        Assert.True(missed.Count == 0, $"Missed defects: {string.Join("; ", missed.Take(10))}");
        Assert.True(falseAlarms.Count == 0, $"False alarms: {string.Join("; ", falseAlarms.Take(10))}");
        Assert.Equal(options.Rows - truth.Count, accepted);
        Assert.True(statusMismatches.Count == 0, string.Join("; ", statusMismatches.Take(10)));
    }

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

    private static Dictionary<int, string> ReadExpectedStatuses(MemoryStream truthLoans)
    {
        var result = new Dictionary<int, string>();
        var lines = System.Text.Encoding.UTF8.GetString(truthLoans.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines.Skip(1))
        {
            var parts = line.Split(',');
            if (parts[2] == "true")
            {
                result[int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture)] = parts[3];
            }
        }

        return result;
    }

    private static HashSet<(int Row, string Code, string? Field)> ReadTruthDefects(MemoryStream manifest)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(manifest.ToArray());
        var set = new HashSet<(int, string, string?)>();
        foreach (var d in doc.RootElement.GetProperty("defects").EnumerateArray())
        {
            set.Add((d.GetProperty("rowNumber").GetInt32(), d.GetProperty("code").GetString()!, d.GetProperty("field").GetString()));
        }

        return set;
    }
}
