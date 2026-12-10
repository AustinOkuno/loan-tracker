using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using LoanTracker.DataGen.Dialects;
using LoanTracker.DataGen.Generation;
using LoanTracker.DataGen.Model;

namespace LoanTracker.UnitTests.DataGen;

/// <summary>Each writer's output is well-formed and matches the layout in docs/DATA_FORMATS.md.</summary>
public partial class WriterLayoutTests
{
    private const int Rows = 1_000;

    [GeneratedRegex(@"^\d{2}/\d{2}/\d{4}$")]
    private static partial Regex AcbDate();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"^\d{8}$")]
    private static partial Regex CompactDate();

    private static List<GeneratedRow> Generate(string lender, bool messy = false, double errorRate = 0) =>
        DataGenerator.Generate(LenderDialect.For(lender), DataGeneratorTests.Options(Rows, errorRate, messy: messy)).ToList();

    private static byte[] Data(string lender, bool messy = false, double errorRate = 0) =>
        DataGeneratorTests.Run(lender, DataGeneratorTests.Options(Rows, errorRate, messy: messy)).Data;

    [Fact]
    public void FileNames_FollowTheDocumentedPatterns()
    {
        var asOf = new DateOnly(2026, 12, 1);
        Assert.Equal("ACB_portfolio_20261201.csv", LenderDialect.For("ACB").FileName(asOf));
        Assert.Equal("HCFCU_loans_2026-12-01.json", LenderDialect.For("HCFCU").FileName(asOf));
        Assert.Equal("GCS_PORTFOLIO_20261201.xml", LenderDialect.For("GCS").FileName(asOf));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0.1)]
    public void AcbCsv_HasDocumentedHeader_And24FieldsPerRow_RoundTripping(bool messy, double errorRate)
    {
        var bytes = Data("ACB", messy, errorRate);
        Assert.False(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble), "No BOM.");
        var records = ParseCsv(Encoding.UTF8.GetString(bytes));

        Assert.Equal(
            "LOAN_NO,BORROWER_NAME,PROP_ADDR,PROP_CITY,PROP_ST,PROP_ZIP,LOAN_TYPE,ORIG_AMT,CUR_PRIN_BAL,ORIG_DT,MAT_DT,FLOOD_ZONE," +
            "HAZ_CARRIER,HAZ_POLICY_NO,HAZ_COV_AMT,HAZ_EFF_DT,HAZ_EXP_DT,HAZ_CXL_DT,FLD_CARRIER,FLD_POLICY_NO,FLD_COV_AMT,FLD_EFF_DT,FLD_EXP_DT,FLD_CXL_DT",
            string.Join(',', records[0]));
        Assert.Equal(Rows + 1, records.Count);
        Assert.All(records, r => Assert.Equal(24, r.Count));

        var generated = Generate("ACB", messy, errorRate);
        for (var i = 0; i < Rows; i++)
        {
            var record = generated[i].Record;
            var fields = records[i + 1];
            Assert.Equal(record.LoanNumber, fields[0]);
            Assert.Equal(record.BorrowerName, fields[1]);
            Assert.Equal(record.PropertyZip, fields[5]);
            Assert.Equal(record.PrincipalBalance, fields[8]);
            Assert.Equal(record.Policies[1].CoverageAmount, fields[20]);
        }
    }

    [Fact]
    public void AcbCsv_CleanFile_UsesDocumentedCodesAndDateFormat()
    {
        var rows = ParseCsv(Encoding.UTF8.GetString(Data("ACB"))).Skip(1).ToList();

        Assert.All(rows, r => Assert.Contains(r[6], new[] { "CONV", "FHA", "VA", "USDA", "HELOC", "JUMBO" }));
        Assert.All(rows, r => Assert.Matches(AcbDate(), r[9]));
        Assert.All(rows, r => Assert.Matches(AcbDate(), r[10]));
        Assert.All(rows.Where(r => r[12].Length > 0), r => Assert.Matches(AcbDate(), r[15]));
        Assert.All(rows, r => Assert.Matches(@"^ACB-\d{7}$", r[0]));
    }

    [Fact]
    public void AcbCsv_MessyFile_HasCurrencyFormattedAmountsAndZipPlus4()
    {
        var rows = ParseCsv(Encoding.UTF8.GetString(Data("ACB", messy: true))).Skip(1).ToList();

        Assert.Contains(rows, r => r[7].StartsWith('$') && r[7].Contains(',', StringComparison.Ordinal));
        Assert.Contains(rows, r => r[5].Length == 10);
        Assert.Contains(rows, r => r[4] == "tx");
        Assert.Contains(rows, r => r[2] != r[2].Trim());
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0.1)]
    public void HcfcuJson_MatchesDocumentedShape(bool messy, double errorRate)
    {
        using var doc = JsonDocument.Parse(Data("HCFCU", messy, errorRate));
        var root = doc.RootElement;

        Assert.Equal("HCFCU", root.GetProperty("institution").GetString());
        Assert.Equal("2026-12-01T06:00:00Z", root.GetProperty("generatedAt").GetString());
        var loans = root.GetProperty("loans").EnumerateArray().ToList();
        Assert.Equal(Rows, loans.Count);

        var generated = Generate("HCFCU", messy, errorRate);
        for (var i = 0; i < Rows; i++)
        {
            var loan = loans[i];
            var record = generated[i].Record;
            Assert.Equal(record.LoanNumber, loan.GetProperty("loanId").GetString());
            _ = loan.GetProperty("borrower").GetProperty("firstName");
            _ = loan.GetProperty("borrower").GetProperty("lastName");
            var address = loan.GetProperty("collateral").GetProperty("address");
            foreach (var name in new[] { "line1", "city", "state", "postalCode" })
            {
                _ = address.GetProperty(name);
            }

            _ = loan.GetProperty("collateral").GetProperty("floodZone");
            foreach (var name in new[] { "product", "originalAmount", "unpaidPrincipal", "originatedOn", "maturesOn" })
            {
                _ = loan.GetProperty(name);
            }

            var insurance = loan.GetProperty("insurance").EnumerateArray().ToList();
            Assert.Equal(record.Policies.Count, insurance.Count);
            foreach (var policy in insurance)
            {
                Assert.Equal(
                    ["type", "carrier", "policyNumber", "dwellingCoverage", "termStart", "termEnd", "cancelledOn"],
                    policy.EnumerateObject().Select(p => p.Name));
            }

            if (generated[i].Defect is null)
            {
                Assert.Equal(JsonValueKind.Number, loan.GetProperty("originalAmount").ValueKind);
                Assert.Equal(JsonValueKind.Number, loan.GetProperty("unpaidPrincipal").ValueKind);
                Assert.Matches(IsoDate(), loan.GetProperty("originatedOn").GetString()!);
                Assert.Matches(IsoDate(), loan.GetProperty("maturesOn").GetString()!);
                Assert.All(insurance, p =>
                {
                    Assert.Contains(p.GetProperty("type").GetString()!.ToUpperInvariant(), new[] { "HOMEOWNERS", "DWELLING_FIRE", "FLOOD", "WINDSTORM" });
                    Assert.Equal(JsonValueKind.Number, p.GetProperty("dwellingCoverage").ValueKind);
                    Assert.Matches(IsoDate(), p.GetProperty("termStart").GetString()!);
                    Assert.True(p.GetProperty("cancelledOn").ValueKind is JsonValueKind.Null or JsonValueKind.String);
                });
            }
        }
    }

    [Fact]
    public void HcfcuJson_InvalidAmountDefects_AreSentAsStrings()
    {
        var generated = Generate("HCFCU", errorRate: 0.3);
        using var doc = JsonDocument.Parse(Data("HCFCU", errorRate: 0.3));
        var loans = doc.RootElement.GetProperty("loans").EnumerateArray().ToList();

        var invalid = generated.Where(r => r.Defect is { Code: "INVALID_AMOUNT", Field: "OriginalBalance" }).ToList();
        Assert.NotEmpty(invalid);
        Assert.All(invalid, r => Assert.Equal(JsonValueKind.String, loans[r.Record.RowNumber - 1].GetProperty("originalAmount").ValueKind));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0.1)]
    public void GcsXml_MatchesDocumentedShape(bool messy, double errorRate)
    {
        XNamespace ns = "urn:gulfcoastsavings:portfolio:v2";
        var bytes = Data("GCS", messy, errorRate);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", Encoding.UTF8.GetString(bytes));
        var doc = XDocument.Load(new MemoryStream(bytes));

        var root = doc.Root!;
        Assert.Equal(ns + "LoanPortfolio", root.Name);
        Assert.Equal("20261201", root.Attribute("asOf")?.Value);
        var loans = root.Elements().ToList();
        Assert.Equal(Rows, loans.Count);
        Assert.All(loans, l => Assert.Equal(ns + "Loan", l.Name));

        var generated = Generate("GCS", messy, errorRate);
        for (var i = 0; i < Rows; i++)
        {
            var loan = loans[i];
            var record = generated[i].Record;
            Assert.Equal(record.LoanNumber, loan.Attribute("number")?.Value);
            Assert.Equal(record.LoanType, loan.Attribute("type")?.Value);
            Assert.Equal(record.BorrowerName, loan.Element(ns + "Borrower")?.Value);
            var property = loan.Element(ns + "Property")!;
            Assert.Equal(record.PropertyStreet, property.Element(ns + "Street")?.Value);
            Assert.Equal(record.PropertyCity, property.Element(ns + "City")?.Value);
            Assert.Equal(record.PropertyState, property.Element(ns + "State")?.Value);
            Assert.Equal(record.PropertyZip, property.Element(ns + "Zip")?.Value);
            Assert.Equal(record.FloodZone, property.Element(ns + "FloodZone")?.Value ?? "");
            Assert.Equal(record.OriginalBalance, loan.Element(ns + "Balances")?.Attribute("original")?.Value);
            Assert.Equal(record.PrincipalBalance, loan.Element(ns + "Balances")?.Attribute("current")?.Value);
            Assert.Equal(record.OriginationDate, loan.Element(ns + "Dates")?.Attribute("originated")?.Value);
            Assert.Equal(record.MaturityDate, loan.Element(ns + "Dates")?.Attribute("matures")?.Value);

            var coverages = loan.Element(ns + "Coverages")!.Elements().ToList();
            Assert.Equal(record.Policies.Count, coverages.Count);
            Assert.All(coverages, c =>
            {
                Assert.Equal(ns + "Coverage", c.Name);
                Assert.Equal(
                    ["kind", "carrier", "policy", "amount", "effective", "expires", "cancelled"],
                    c.Attributes().Select(a => a.Name.LocalName));
            });

            if (generated[i].Defect is null)
            {
                Assert.Contains(record.LoanType.ToUpperInvariant(), new[] { "C", "F", "V", "U", "H", "J" });
                Assert.Matches(CompactDate(), record.OriginationDate);
                Assert.All(coverages, c =>
                {
                    Assert.Contains(c.Attribute("kind")!.Value.ToUpperInvariant(), new[] { "HZ", "FL", "WN" });
                    Assert.Matches(CompactDate(), c.Attribute("effective")!.Value);
                    Assert.Matches(CompactDate(), c.Attribute("expires")!.Value);
                    Assert.Matches(@"^(\d{8})?$", c.Attribute("cancelled")!.Value);
                });
            }
        }
    }

    /// <summary>Minimal RFC 4180 parser (CRLF records, quoted fields with doubled quotes).</summary>
    private static List<List<string>> ParseCsv(string text)
    {
        var records = new List<List<string>>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                fields.Add(field.ToString());
                field.Clear();
                records.Add(fields);
                fields = [];
                i++;
            }
            else
            {
                field.Append(c);
            }
        }

        Assert.Empty(fields);
        Assert.Equal(0, field.Length);
        return records;
    }
}
