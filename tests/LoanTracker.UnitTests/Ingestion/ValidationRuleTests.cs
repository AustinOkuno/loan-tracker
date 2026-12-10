namespace LoanTracker.UnitTests.Ingestion;

using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Validation;
using static LoanTracker.UnitTests.Ingestion.IngestionTestData;

/// <summary>
/// One minimal failing record per rule in docs/DATA_FORMATS.md. Rules are exercised through the real ACB
/// profile (CSV) so mapping, trimming and value maps are covered too; nested-policy rules use HCFCU (JSON).
/// </summary>
public class ValidationRuleTests
{
    private static readonly string[] Columns =
    [
        "LOAN_NO", "BORROWER_NAME", "PROP_ADDR", "PROP_CITY", "PROP_ST", "PROP_ZIP", "LOAN_TYPE", "ORIG_AMT", "CUR_PRIN_BAL",
        "ORIG_DT", "MAT_DT", "FLOOD_ZONE", "HAZ_CARRIER", "HAZ_POLICY_NO", "HAZ_COV_AMT", "HAZ_EFF_DT", "HAZ_EXP_DT", "HAZ_CXL_DT",
        "FLD_CARRIER", "FLD_POLICY_NO", "FLD_COV_AMT", "FLD_EFF_DT", "FLD_EXP_DT", "FLD_CXL_DT",
    ];

    private static readonly Dictionary<string, string> ValidRow = new()
    {
        ["LOAN_NO"] = "V-1",
        ["BORROWER_NAME"] = "Test Borrower",
        ["PROP_ADDR"] = "1 Main St",
        ["PROP_CITY"] = "Austin",
        ["PROP_ST"] = "TX",
        ["PROP_ZIP"] = "78701",
        ["LOAN_TYPE"] = "CONV",
        ["ORIG_AMT"] = "200000",
        ["CUR_PRIN_BAL"] = "150000",
        ["ORIG_DT"] = "01/15/2020",
        ["MAT_DT"] = "01/15/2050",
        ["FLOOD_ZONE"] = "X",
        ["HAZ_CARRIER"] = "Test Mutual",
        ["HAZ_POLICY_NO"] = "HO-1",
        ["HAZ_COV_AMT"] = "210000",
        ["HAZ_EFF_DT"] = "01/15/2026",
        ["HAZ_EXP_DT"] = "01/15/2027",
    };

    private static readonly (string Column, string Value)[] NoOverrides = [];

    private static string Csv(params (string Column, string Value)[][] rows)
    {
        var lines = new List<string> { string.Join(',', Columns) };
        foreach (var overrides in rows)
        {
            var values = new Dictionary<string, string>(ValidRow);
            foreach (var (column, value) in overrides)
            {
                values[column] = value;
            }

            lines.Add(string.Join(',', Columns.Select(c => Quote(values.GetValueOrDefault(c, string.Empty)))));
        }

        return string.Join('\n', lines) + '\n';
    }

    private static string Quote(string value) =>
        value.AsSpan().ContainsAny(",\"\n") ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : value;

    private static async Task<RecordResult> ReadOneAsync(params (string Column, string Value)[] overrides) =>
        Assert.Single(await ReadAllAsync(Csv(overrides), Profile("ACB")));

    private static (string Column, string Value)[] Parse(string overrides) =>
        [.. overrides.Split(';').Select(o => o.Split('=', 2)).Select(p => (p[0], p[1]))];

    [Fact]
    public async Task Baseline_row_is_valid()
    {
        var result = await ReadOneAsync();

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(e => e.Message)));
        var policy = Assert.Single(result.Record!.Policies);
        Assert.Equal(CoverageType.Hazard, policy.CoverageType);
    }

    [Theory]
    // REQUIRED
    [InlineData("LOAN_NO=", "LoanNumber", ErrorCodes.Required)]
    [InlineData("BORROWER_NAME=   ", "BorrowerName", ErrorCodes.Required)]
    [InlineData("PROP_ADDR=", "PropertyStreet", ErrorCodes.Required)]
    [InlineData("PROP_CITY=", "PropertyCity", ErrorCodes.Required)]
    [InlineData("PROP_ST=", "PropertyState", ErrorCodes.Required)]
    [InlineData("PROP_ZIP=", "PropertyZip", ErrorCodes.Required)]
    [InlineData("LOAN_TYPE=", "LoanType", ErrorCodes.Required)]
    [InlineData("ORIG_AMT=", "OriginalBalance", ErrorCodes.Required)]
    [InlineData("CUR_PRIN_BAL=", "PrincipalBalance", ErrorCodes.Required)]
    [InlineData("ORIG_DT=", "OriginationDate", ErrorCodes.Required)]
    [InlineData("MAT_DT=", "MaturityDate", ErrorCodes.Required)]
    // INVALID_DATE
    [InlineData("ORIG_DT=2020-01-15", "OriginationDate", ErrorCodes.InvalidDate)]
    [InlineData("ORIG_DT=02/30/2020", "OriginationDate", ErrorCodes.InvalidDate)]
    [InlineData("MAT_DT=13/01/2050", "MaturityDate", ErrorCodes.InvalidDate)]
    [InlineData("HAZ_EFF_DT=soon", "Policies[0].EffectiveDate", ErrorCodes.InvalidDate)]
    [InlineData("HAZ_CXL_DT=00/00/0000", "Policies[0].CancellationDate", ErrorCodes.InvalidDate)]
    // INVALID_AMOUNT
    [InlineData("ORIG_AMT=abc", "OriginalBalance", ErrorCodes.InvalidAmount)]
    [InlineData("ORIG_AMT=1.2.3", "OriginalBalance", ErrorCodes.InvalidAmount)]
    [InlineData("ORIG_AMT=$ 5", "OriginalBalance", ErrorCodes.InvalidAmount)]
    [InlineData("ORIG_AMT=5 USD", "OriginalBalance", ErrorCodes.InvalidAmount)]
    [InlineData("ORIG_AMT=(500)", "OriginalBalance", ErrorCodes.InvalidAmount)]
    [InlineData("HAZ_COV_AMT=lots", "Policies[0].CoverageAmount", ErrorCodes.InvalidAmount)]
    // NON_POSITIVE_AMOUNT
    [InlineData("ORIG_AMT=0", "OriginalBalance", ErrorCodes.NonPositiveAmount)]
    [InlineData("ORIG_AMT=-$5.00", "OriginalBalance", ErrorCodes.NonPositiveAmount)]
    [InlineData("CUR_PRIN_BAL=-0.01", "PrincipalBalance", ErrorCodes.NonPositiveAmount)]
    [InlineData("HAZ_COV_AMT=0.00", "Policies[0].CoverageAmount", ErrorCodes.NonPositiveAmount)]
    // INVALID_STATE
    [InlineData("PROP_ST=ZZ", "PropertyState", ErrorCodes.InvalidState)]
    [InlineData("PROP_ST=Texas", "PropertyState", ErrorCodes.InvalidState)]
    [InlineData("PROP_ST=T", "PropertyState", ErrorCodes.InvalidState)]
    // INVALID_ZIP
    [InlineData("PROP_ZIP=7870", "PropertyZip", ErrorCodes.InvalidZip)]
    [InlineData("PROP_ZIP=787011", "PropertyZip", ErrorCodes.InvalidZip)]
    [InlineData("PROP_ZIP=78701-12", "PropertyZip", ErrorCodes.InvalidZip)]
    [InlineData("PROP_ZIP=787011234", "PropertyZip", ErrorCodes.InvalidZip)]
    [InlineData("PROP_ZIP=7870A", "PropertyZip", ErrorCodes.InvalidZip)]
    [InlineData("PROP_ZIP=78701 1234", "PropertyZip", ErrorCodes.InvalidZip)]
    // UNKNOWN_CODE
    [InlineData("LOAN_TYPE=ARM", "LoanType", ErrorCodes.UnknownCode)]
    [InlineData("LOAN_TYPE=Conventional", "LoanType", ErrorCodes.UnknownCode)]
    [InlineData("FLOOD_ZONE=Q", "FloodZone", ErrorCodes.UnknownCode)]
    [InlineData("FLOOD_ZONE=A1", "FloodZone", ErrorCodes.UnknownCode)]
    // DATE_ORDER
    [InlineData("MAT_DT=01/15/2020", "MaturityDate", ErrorCodes.DateOrder)]
    [InlineData("MAT_DT=01/14/2020", "MaturityDate", ErrorCodes.DateOrder)]
    [InlineData("HAZ_EXP_DT=01/15/2026", "Policies[0].ExpirationDate", ErrorCodes.DateOrder)]
    [InlineData("HAZ_CXL_DT=01/14/2026", "Policies[0].CancellationDate", ErrorCodes.DateOrder)]
    // BALANCE_EXCEEDS_ORIGINAL
    [InlineData("CUR_PRIN_BAL=200000.01", "PrincipalBalance", ErrorCodes.BalanceExceedsOriginal)]
    [InlineData("LOAN_TYPE=JUMBO;CUR_PRIN_BAL=$250,000", "PrincipalBalance", ErrorCodes.BalanceExceedsOriginal)]
    // FUTURE_DATE (file date 2026-12-01)
    [InlineData("ORIG_DT=12/02/2026", "OriginationDate", ErrorCodes.FutureDate)]
    // TOO_LONG
    [InlineData("LOAN_NO=0123456789012345678901234567890", "LoanNumber", ErrorCodes.TooLong)]
    [InlineData("FLOOD_ZONE=AEAEA", "FloodZone", ErrorCodes.TooLong)]
    public async Task Single_defect_is_reported_with_field_and_code(string overrides, string field, string code)
    {
        var result = await ReadOneAsync(Parse(overrides));

        Assert.False(result.IsValid);
        Assert.Null(result.Record);
        var error = Assert.Single(result.Errors);
        Assert.Equal((1, field, code), (error.RowNumber, error.Field, error.Code));
        if (field != "LoanNumber")
        {
            Assert.Equal("V-1", error.LoanNumber);
        }
        Assert.StartsWith(field, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("BORROWER_NAME", 200, "PROP_ADDR", 200, "PROP_CITY", 100)]
    public async Task Text_at_the_limit_passes_and_one_more_character_is_too_long(
        string nameColumn, int nameLimit, string streetColumn, int streetLimit, string cityColumn, int cityLimit)
    {
        var atLimit = await ReadOneAsync(
            (nameColumn, new string('n', nameLimit)), (streetColumn, new string('s', streetLimit)), (cityColumn, new string('c', cityLimit)));
        var overLimit = await ReadOneAsync(
            (nameColumn, new string('n', nameLimit + 1)), (streetColumn, new string('s', streetLimit + 1)), (cityColumn, new string('c', cityLimit + 1)),
            ("HAZ_CARRIER", new string('x', FieldLimits.Carrier + 1)), ("HAZ_POLICY_NO", new string('p', FieldLimits.PolicyNumber + 1)));

        Assert.True(atLimit.IsValid);
        Assert.Equal(
            ["BorrowerName", "Policies[0].Carrier", "Policies[0].PolicyNumber", "PropertyCity", "PropertyStreet"],
            overLimit.Errors.Select(e => e.Field).Order(StringComparer.Ordinal));
        Assert.All(overLimit.Errors, e => Assert.Equal(ErrorCodes.TooLong, e.Code));
        Assert.All(overLimit.Errors, e => Assert.InRange(e.RawValue!.Length, 1, FieldLimits.RawValue));
    }

    [Theory]
    [InlineData("ORIG_AMT=$1,234.50;CUR_PRIN_BAL=1000")]
    [InlineData("ORIG_AMT=  $200,000.00  ")]
    [InlineData("CUR_PRIN_BAL=0")]
    [InlineData("PROP_ST=tx")]
    [InlineData("PROP_ST=dc")]
    [InlineData("PROP_ST=PR")]
    [InlineData("PROP_ST=GU")]
    [InlineData("PROP_ST=VI")]
    [InlineData("PROP_ZIP=78701-1234")]
    [InlineData("LOAN_TYPE=conv")]
    [InlineData("LOAN_TYPE= Heloc ;CUR_PRIN_BAL=250000")]
    [InlineData("FLOOD_ZONE=a99")]
    [InlineData("FLOOD_ZONE=")]
    [InlineData("ORIG_DT=1/5/2020")]
    [InlineData("ORIG_DT=12/01/2026")]
    [InlineData("HAZ_CXL_DT=01/15/2026")]
    [InlineData("MAT_DT=01/16/2020")]
    public async Task Edge_values_are_accepted(string overrides)
    {
        var result = await ReadOneAsync(Parse(overrides));

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(e => e.Message)));
    }

    [Fact]
    public async Task Values_are_trimmed_and_normalized()
    {
        var record = (await ReadOneAsync(
            ("BORROWER_NAME", "  Maria Garza "), ("PROP_ST", " tx "), ("FLOOD_ZONE", "ae"), ("LOAN_TYPE", "heloc"),
            ("ORIG_AMT", "$1,234.50"), ("CUR_PRIN_BAL", "1,500"), ("HAZ_CXL_DT", "3/1/2026"))).Record!;

        Assert.Equal("Maria Garza", record.BorrowerName);
        Assert.Equal("TX", record.PropertyState);
        Assert.Equal("AE", record.FloodZone);
        Assert.Equal(LoanType.Heloc, record.LoanType);
        Assert.Equal(1234.50m, record.OriginalBalance);
        Assert.Equal(1500m, record.PrincipalBalance);
        Assert.Equal(new DateOnly(2026, 3, 1), record.Policies[0].CancellationDate);
    }

    [Fact]
    public async Task All_blank_policy_group_is_skipped()
    {
        var record = (await ReadOneAsync(
            ("HAZ_CARRIER", " "), ("HAZ_POLICY_NO", ""), ("HAZ_COV_AMT", ""), ("HAZ_EFF_DT", ""), ("HAZ_EXP_DT", ""))).Record!;

        Assert.Empty(record.Policies);
    }

    [Fact]
    public async Task Partial_policy_group_is_incomplete_for_each_missing_required_field()
    {
        var result = await ReadOneAsync(
            ("FLD_CARRIER", "Flood Co"), ("FLD_CXL_DT", "01/01/2026"));

        Assert.Equal(
            ["Policies[1].CoverageAmount", "Policies[1].EffectiveDate", "Policies[1].ExpirationDate", "Policies[1].PolicyNumber"],
            result.Errors.Select(e => e.Field).Order(StringComparer.Ordinal));
        Assert.All(result.Errors, e => Assert.Equal(ErrorCodes.PolicyIncomplete, e.Code));
    }

    [Fact]
    public async Task Only_a_cancellation_date_is_still_an_incomplete_policy()
    {
        var result = await ReadOneAsync(("FLD_CXL_DT", "01/01/2026"));

        Assert.Equal(5, result.Errors.Count);
        Assert.All(result.Errors, e => Assert.Equal(ErrorCodes.PolicyIncomplete, e.Code));
    }

    [Fact]
    public async Task Every_error_of_a_record_is_collected()
    {
        var result = await ReadOneAsync(Parse(
            "LOAN_NO=;PROP_ST=ZZ;PROP_ZIP=1;LOAN_TYPE=ARM;ORIG_AMT=x;CUR_PRIN_BAL=-1;ORIG_DT=12/25/2026;MAT_DT=01/01/2000;FLOOD_ZONE=Q;HAZ_COV_AMT=0;HAZ_EXP_DT=01/01/2026"));

        Assert.Equal(
            new[]
            {
                "FloodZone|UNKNOWN_CODE", "LoanNumber|REQUIRED", "LoanType|UNKNOWN_CODE", "MaturityDate|DATE_ORDER",
                "OriginalBalance|INVALID_AMOUNT", "OriginationDate|FUTURE_DATE", "Policies[0].CoverageAmount|NON_POSITIVE_AMOUNT",
                "Policies[0].ExpirationDate|DATE_ORDER", "PrincipalBalance|NON_POSITIVE_AMOUNT", "PropertyState|INVALID_STATE",
                "PropertyZip|INVALID_ZIP",
            },
            result.Errors.Select(e => $"{e.Field}|{e.Code}").Order(StringComparer.Ordinal));
        Assert.All(result.Errors, e => Assert.Null(e.LoanNumber));
    }

    [Fact]
    public async Task Errors_carry_the_loan_number_and_raw_value()
    {
        var error = Assert.Single((await ReadOneAsync(("PROP_ZIP", " 7870 "))).Errors);

        Assert.Equal("V-1", error.LoanNumber);
        Assert.Equal("7870", error.RawValue);
        Assert.Contains("7870", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Duplicate_loan_number_rejects_later_occurrences_only()
    {
        var results = await ReadAllAsync(
            Csv([], [("LOAN_NO", "V-2")], [("LOAN_NO", " V-1 ")], [("LOAN_NO", "v-1")], [("LOAN_NO", "V-2"), ("PROP_ZIP", "x")]),
            Profile("ACB"));

        Assert.Equal([true, true, false, true, false], results.Select(r => r.IsValid));
        Assert.Equal(
            ["3|LoanNumber|DUPLICATE_LOAN", "5|LoanNumber|DUPLICATE_LOAN", "5|PropertyZip|INVALID_ZIP"],
            Keys(results));
    }

    [Fact]
    public async Task Duplicate_of_an_invalid_first_occurrence_is_still_a_duplicate()
    {
        var results = await ReadAllAsync(Csv([("PROP_ZIP", "x")], []), Profile("ACB"));

        Assert.Equal(["1|PropertyZip|INVALID_ZIP", "2|LoanNumber|DUPLICATE_LOAN"], Keys(results));
    }

    [Fact]
    public async Task Duplicate_detection_is_per_file()
    {
        var profile = Profile("ACB");

        Assert.True(Assert.Single(await ReadAllAsync(Csv(NoOverrides), profile)).IsValid);
        Assert.True(Assert.Single(await ReadAllAsync(Csv(NoOverrides), profile)).IsValid);
    }

    [Fact]
    public async Task Malformed_record_reports_one_record_level_error_with_the_loan_number()
    {
        var csv = Csv(NoOverrides) + "V-9,Short Row\n";

        var results = await ReadAllAsync(csv, Profile("ACB"));

        var error = Assert.Single(results[1].Errors);
        Assert.Equal((2, null, ErrorCodes.MalformedRecord, "V-9"), (error.RowNumber, error.Field, error.Code, error.LoanNumber));
    }

    [Fact]
    public async Task Future_date_is_relative_to_the_file_date()
    {
        var csv = Csv([("ORIG_DT", "06/01/2026")]);

        Assert.True(Assert.Single(await ReadAllAsync(csv, Profile("ACB"), new DateOnly(2026, 6, 1))).IsValid);
        Assert.Equal(["1|OriginationDate|FUTURE_DATE"], Keys(await ReadAllAsync(csv, Profile("ACB"), new DateOnly(2026, 5, 31))));
    }
}

/// <summary>Rules that only exist for nested (JSON/XML) policy layouts.</summary>
public class NestedPolicyRuleTests
{
    private static string Hcfcu(string policies, string borrower = """{ "firstName": "Ann", "lastName": "Lee" }""") => $$"""
        { "loans": [ {
          "loanId": "HC-1", "borrower": {{borrower}},
          "collateral": { "address": { "line1": "1 Main St", "city": "Kerrville", "state": "TX", "postalCode": "78028" } },
          "product": "fha", "originalAmount": 100000, "unpaidPrincipal": 90000.5,
          "originatedOn": "2020-01-01", "maturesOn": "2050-01-01",
          "insurance": {{policies}}
        } ] }
        """;

    private const string Hazard = """
        { "type": "homeowners", "carrier": "Hill Mutual", "policyNumber": "P-1", "dwellingCoverage": 100000,
          "termStart": "2026-01-01", "termEnd": "2027-01-01", "cancelledOn": null }
        """;

    private static async Task<RecordResult> ReadAsync(string json) =>
        Assert.Single(await ReadAllAsync(json, Profile("HCFCU")));

    [Fact]
    public async Task Coverage_type_is_mapped_case_insensitively()
    {
        var record = (await ReadAsync(Hcfcu($"[ {Hazard}, null, {{ }} ]"))).Record!;

        Assert.Equal(LoanType.Fha, record.LoanType);
        Assert.Equal(90000.5m, record.PrincipalBalance);
        Assert.Null(record.FloodZone);
        Assert.Equal(CoverageType.Hazard, Assert.Single(record.Policies).CoverageType);
    }

    [Fact]
    public async Task Unknown_coverage_type_is_unknown_code()
    {
        var result = await ReadAsync(Hcfcu($"[ {Hazard}, {Hazard.Replace("homeowners", "EARTHQUAKE", StringComparison.Ordinal)} ]"));

        Assert.Equal(["1|Policies[1].CoverageType|UNKNOWN_CODE"], Keys([result]));
    }

    [Fact]
    public async Task Missing_coverage_type_is_policy_incomplete()
    {
        var result = await ReadAsync(Hcfcu($"[ {Hazard.Replace("\"homeowners\"", "\"  \"", StringComparison.Ordinal)} ]"));

        Assert.Equal(["1|Policies[0].CoverageType|POLICY_INCOMPLETE"], Keys([result]));
    }

    [Fact]
    public async Task Borrower_name_joins_present_parts()
    {
        Assert.Equal("Lee", (await ReadAsync(Hcfcu("[]", """{ "firstName": null, "lastName": " Lee " }"""))).Record!.BorrowerName);
        Assert.Equal(["1|BorrowerName|REQUIRED"], Keys([await ReadAsync(Hcfcu("[]", "null"))]));
    }

    [Fact]
    public async Task String_amounts_and_missing_policies_array_are_accepted()
    {
        var json = Hcfcu("null").Replace("100000,", "\"$100,000.00\",", StringComparison.Ordinal);

        var record = (await ReadAsync(json)).Record!;

        Assert.Equal(100_000m, record.OriginalBalance);
        Assert.Empty(record.Policies);
    }
}

public class ValueParserTests
{
    [Theory]
    [InlineData("1234.50", 1234.50)]
    [InlineData("$1,234.50", 1234.50)]
    [InlineData("  $1,234.50  ", 1234.50)]
    [InlineData("-$12", -12)]
    [InlineData("$-12", -12)]
    [InlineData(".5", 0.5)]
    [InlineData("310000", 310000)]
    [InlineData("3.1E5", 310000)]
    public void Parses_money_amounts(string text, double expected)
    {
        Assert.True(ValueParsers.TryParseAmount(text, out var amount));
        Assert.Equal((decimal)expected, amount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("$")]
    [InlineData("abc")]
    [InlineData("$ 5")]
    [InlineData("--5")]
    [InlineData("$$5")]
    [InlineData("5$")]
    [InlineData("1.2.3")]
    [InlineData("1 000")]
    [InlineData("€5")]
    [InlineData("+5")]
    public void Rejects_anything_else(string text)
    {
        Assert.False(ValueParsers.TryParseAmount(text, out _));
    }

    [Theory]
    [InlineData("12345", true)]
    [InlineData("12345-6789", true)]
    [InlineData("1234", false)]
    [InlineData("12345-678", false)]
    [InlineData("12345_6789", false)]
    [InlineData("١٢٣٤٥", false)]
    public void Validates_zip_codes(string zip, bool expected)
    {
        Assert.Equal(expected, ValueParsers.IsValidZip(zip));
    }
}
