namespace LoanTracker.UnitTests.Ingestion;

using System.Text;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Profiles;
using Microsoft.Extensions.DependencyInjection;

public sealed class LenderProfileTests : IDisposable
{
    private const string MinimalJsonProfile = """
        {
          "code": "TST",
          "name": "Test Lender",
          "format": "Json",
          "json": { "recordsPath": "loans", "policiesPath": "policies" },
          "fields": {
            "LoanNumber": "id", "BorrowerName": ["first", "last"], "PropertyStreet": "street",
            "PropertyCity": "city", "PropertyState": "state", "PropertyZip": "zip", "LoanType": "type",
            "OriginalBalance": "orig", "PrincipalBalance": "bal", "OriginationDate": "start", "MaturityDate": "end"
          },
          "policyFields": {
            "CoverageType": "kind", "Carrier": "carrier", "PolicyNumber": "no", "CoverageAmount": "amount",
            "EffectiveDate": "eff", "ExpirationDate": "exp"
          }
        }
        """;

    private readonly string _tempDir = Directory.CreateTempSubdirectory("lender-profiles-").FullName;

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private static LenderProfile Load(string json) =>
        LenderProfileLoader.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)), "test.json");

    private static InvalidLenderProfileException LoadInvalid(string json) =>
        Assert.Throws<InvalidLenderProfileException>(() => Load(json));

    [Fact]
    public void Shipped_profiles_load_from_the_default_directory()
    {
        var provider = new FileLenderProfileProvider(new IngestionOptions());

        Assert.Equal(["ACB", "GCS", "HCFCU"], provider.All.Select(p => p.Code).Order());
        Assert.Equal(FileFormat.Csv, provider.Find("ACB")!.Format);
        Assert.Equal(FileFormat.Json, provider.Find("hcfcu")!.Format);
        Assert.Equal(FileFormat.Xml, provider.Find("Gcs")!.Format);
        Assert.Null(provider.Find("NOPE"));
    }

    [Fact]
    public void Shipped_acb_profile_has_hazard_and_flood_column_groups()
    {
        var acb = IngestionTestData.Profile("ACB");

        Assert.Equal(["MM/dd/yyyy", "M/d/yyyy"], acb.DateFormats);
        Assert.Equal([CoverageType.Hazard, CoverageType.Flood], acb.PolicyGroups.Select(g => g.CoverageType));
        Assert.Equal("Conventional", acb.ValueMaps[CanonicalField.LoanType]["CONV"]);
    }

    [Fact]
    public void Field_source_can_be_a_string_or_an_array()
    {
        var profile = Load(MinimalJsonProfile);

        Assert.Equal(["id"], profile.Fields[CanonicalField.LoanNumber]);
        Assert.Equal(["first", "last"], profile.Fields[CanonicalField.BorrowerName]);
        Assert.Equal(["yyyy-MM-dd"], profile.DateFormats);
    }

    [Fact]
    public void Malformed_json_is_rejected_with_the_source_name()
    {
        var ex = LoadInvalid("{ \"code\": ");

        Assert.Equal("test.json", ex.Source);
        Assert.Contains("test.json", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Misspelled_property_is_rejected()
    {
        var ex = LoadInvalid(MinimalJsonProfile.Replace("\"policyFields\"", "\"polcyFields\"", StringComparison.Ordinal));

        Assert.Contains("polcyFields", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Field_source_of_wrong_json_type_is_rejected()
    {
        LoadInvalid(MinimalJsonProfile.Replace("\"LoanNumber\": \"id\"", "\"LoanNumber\": 42", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("\"LoanNumber\": \"id\",", "", "missing required field 'LoanNumber'")]
    [InlineData("\"LoanNumber\": \"id\"", "\"LoanNumber\": \"id\", \"Colour\": \"c\"", "unknown canonical field 'Colour'")]
    [InlineData("\"LoanNumber\": \"id\"", "\"LoanNumber\": \" \"", "'fields.LoanNumber' needs at least one non-blank source")]
    [InlineData("\"ExpirationDate\": \"exp\"", "\"ExpirationDate\": []", "'policyFields.ExpirationDate' needs at least one non-blank source")]
    [InlineData("\"recordsPath\": \"loans\"", "\"recordsPath\": \"loans..x\"", "'json.recordsPath'")]
    [InlineData("\"format\": \"Json\",", "\"format\": \"Json\", \"dateFormats\": [],", "'dateFormats' must list at least one format")]
    [InlineData("\"format\": \"Json\",", "\"format\": \"Json\", \"csv\": { \"delimiter\": \";\" },", "Section 'csv' does not apply")]
    [InlineData("\"code\": \"TST\"", "\"code\": \"\"", "'code' is required")]
    public void Invalid_mapping_is_rejected_with_a_clear_problem(string find, string replace, string expectedProblem)
    {
        var ex = LoadInvalid(MinimalJsonProfile.Replace(find, replace, StringComparison.Ordinal));

        Assert.Contains(ex.Problems, p => p.Contains(expectedProblem, StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_json_section_is_rejected()
    {
        var ex = LoadInvalid(MinimalJsonProfile.Replace(
            "\"json\": { \"recordsPath\": \"loans\", \"policiesPath\": \"policies\" },", "", StringComparison.Ordinal));

        Assert.Contains(ex.Problems, p => p.Contains("requires a 'json' section", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_problem_is_reported_at_once()
    {
        var json = MinimalJsonProfile
            .Replace("\"LoanNumber\": \"id\",", "", StringComparison.Ordinal)
            .Replace("\"code\": \"TST\"", "\"code\": \"\"", StringComparison.Ordinal);

        Assert.Equal(2, LoadInvalid(json).Problems.Count);
    }

    [Theory]
    [InlineData("\"LoanType\": { \"C\": \"Balloon\" }", "maps to unknown value 'Balloon'")]
    [InlineData("\"CoverageType\": { \"EQ\": \"Earthquake\" }", "maps to unknown value 'Earthquake'")]
    [InlineData("\"FloodZone\": { \"ZZ\": \"Q\" }", "maps to unknown value 'Q'")]
    [InlineData("\"PropertyState\": { \"Texas\": \"TX\" }", "'valueMaps.PropertyState' is not supported")]
    [InlineData("\"LoanType\": { \"conv\": \"Conventional\", \"CONV\": \"Conventional\" }", "defines 'CONV' twice")]
    public void Invalid_value_map_is_rejected(string valueMaps, string expectedProblem)
    {
        var json = MinimalJsonProfile.Replace("\"policyFields\"", $"\"valueMaps\": {{ {valueMaps} }}, \"policyFields\"", StringComparison.Ordinal);

        Assert.Contains(LoadInvalid(json).Problems, p => p.Contains(expectedProblem, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Balances.@original")]
    [InlineData("@number")]
    [InlineData("Property.Street")]
    public void Valid_xml_paths_are_accepted(string path)
    {
        var json = XmlProfileWithLoanNumberPath(path);

        Assert.Equal(path, Load(json).Fields[CanonicalField.LoanNumber][0]);
    }

    [Theory]
    [InlineData("@Balances.original")]
    [InlineData("Balances.@a@b")]
    [InlineData("Balances..x")]
    public void Invalid_xml_paths_are_rejected(string path)
    {
        var ex = LoadInvalid(XmlProfileWithLoanNumberPath(path));

        Assert.Contains(ex.Problems, p => p.Contains("is not a valid XML path", StringComparison.Ordinal));
    }

    [Fact]
    public void Csv_profile_with_policy_fields_is_rejected()
    {
        var json = File.ReadAllText(Path.Combine(IngestionOptions.DefaultProfilesPath, "ACB.json"))
            .Replace("\"policyGroups\"", "\"policyFields\": { \"Carrier\": \"X\" }, \"policyGroups\"", StringComparison.Ordinal);

        Assert.Contains(LoadInvalid(json).Problems, p => p.Contains("'policyGroups', not 'policyFields'", StringComparison.Ordinal));
    }

    [Fact]
    public void Directory_must_exist_and_contain_profiles()
    {
        Assert.Throws<InvalidLenderProfileException>(() => LenderProfileLoader.LoadDirectory(Path.Combine(_tempDir, "missing")));
        var ex = Assert.Throws<InvalidLenderProfileException>(() => LenderProfileLoader.LoadDirectory(_tempDir));
        Assert.Contains("No *.json", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Duplicate_lender_codes_in_a_directory_are_rejected()
    {
        File.WriteAllText(Path.Combine(_tempDir, "a.json"), MinimalJsonProfile);
        File.WriteAllText(Path.Combine(_tempDir, "b.json"), MinimalJsonProfile.Replace("\"TST\"", "\"tst\"", StringComparison.Ordinal));

        var ex = Assert.Throws<InvalidLenderProfileException>(() => LenderProfileLoader.LoadDirectory(_tempDir));
        Assert.Contains("already defined", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Add_loan_ingestion_registers_singletons_with_a_custom_profiles_path()
    {
        File.WriteAllText(Path.Combine(_tempDir, "TST.json"), MinimalJsonProfile);
        var services = new ServiceCollection().AddLoanIngestion(o => o.ProfilesPath = _tempDir);

        Assert.All(services, d => Assert.Equal(ServiceLifetime.Singleton, d.Lifetime));
        Assert.Contains(services, d => d.ServiceType == typeof(ILoanFileReader) && d.ImplementationType == typeof(LoanFileReader));
        Assert.Contains(services, d => d.ServiceType == typeof(ILenderProfileProvider) && d.ImplementationType == typeof(FileLenderProfileProvider));

        var options = (IngestionOptions)services.Single(d => d.ServiceType == typeof(IngestionOptions)).ImplementationInstance!;
        var provider = new FileLenderProfileProvider(options);
        Assert.Equal("TST", Assert.Single(provider.All).Code);
    }

    [Fact]
    public void Relative_profiles_path_resolves_against_the_application_directory()
    {
        var provider = new FileLenderProfileProvider(new IngestionOptions { ProfilesPath = "lenders" });

        Assert.Equal(3, provider.All.Count);
    }

    private static string XmlProfileWithLoanNumberPath(string path) => $$"""
        {
          "code": "XT", "name": "Xml Test", "format": "Xml", "dateFormats": ["yyyyMMdd"],
          "xml": { "recordElement": "Loan", "policyPath": "Coverages.Coverage" },
          "fields": {
            "LoanNumber": "{{path}}", "BorrowerName": "Borrower", "PropertyStreet": "S", "PropertyCity": "C",
            "PropertyState": "St", "PropertyZip": "Z", "LoanType": "@type", "OriginalBalance": "B.@o",
            "PrincipalBalance": "B.@c", "OriginationDate": "D.@o", "MaturityDate": "D.@m"
          },
          "policyFields": {
            "CoverageType": "@kind", "Carrier": "@carrier", "PolicyNumber": "@policy", "CoverageAmount": "@amount",
            "EffectiveDate": "@effective", "ExpirationDate": "@expires"
          }
        }
        """;
}
