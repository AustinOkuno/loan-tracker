namespace LoanTracker.UnitTests.Ingestion;

using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Parsing;
using static LoanTracker.UnitTests.Ingestion.IngestionTestData;

public class CsvParserTests
{
    private const string Header =
        "LOAN_NO,BORROWER_NAME,PROP_ADDR,PROP_CITY,PROP_ST,PROP_ZIP,LOAN_TYPE,ORIG_AMT,CUR_PRIN_BAL,ORIG_DT,MAT_DT,FLOOD_ZONE," +
        "HAZ_CARRIER,HAZ_POLICY_NO,HAZ_COV_AMT,HAZ_EFF_DT,HAZ_EXP_DT,HAZ_CXL_DT,FLD_CARRIER,FLD_POLICY_NO,FLD_COV_AMT,FLD_EFF_DT,FLD_EXP_DT,FLD_CXL_DT";

    private const string Row =
        "A-1,\"Garza, Maria\",1 Main St,Austin,TX,78701,CONV,\"$1,000.00\",500,01/02/2020,01/02/2050,X,,,,,,,,,,,,";

    private static Task<List<RawRecord>> ParseAsync(string content) =>
        ParseAllAsync(new CsvRecordParser(), content, Profile("ACB"));

    [Fact]
    public async Task Reads_rows_by_header_name_with_rfc4180_quoting()
    {
        var record = Assert.Single(await ParseAsync($"{Header}\n{Row}\n"));

        Assert.Equal(1, record.RowNumber);
        Assert.Null(record.MalformedReason);
        Assert.Equal("Garza, Maria", record.Fields["BORROWER_NAME"]);
        Assert.Equal("$1,000.00", record.Fields["ORIG_AMT"]);
        Assert.Equal(string.Empty, record.Fields["HAZ_CARRIER"]);
    }

    [Fact]
    public async Task Header_columns_may_be_reordered_and_differ_in_case()
    {
        var columns = Header.Split(',');
        var values = Row.Replace("\"Garza, Maria\"", "Maria Garza", StringComparison.Ordinal)
            .Replace("\"$1,000.00\"", "1000", StringComparison.Ordinal).Split(',');
        Array.Reverse(columns);
        Array.Reverse(values);

        var record = Assert.Single(await ParseAsync($"{string.Join(',', columns).ToLowerInvariant()}\r\n{string.Join(',', values)}\r\n"));

        Assert.Equal("A-1", record.Fields["LOAN_NO"]);
        Assert.Equal("Maria Garza", record.Fields["BORROWER_NAME"]);
    }

    [Fact]
    public async Task Row_numbers_exclude_the_header_and_skip_blank_lines()
    {
        var records = await ParseAsync($"﻿{Header}\n{Row}\n\n{Row}\n");

        Assert.Equal([1, 2], records.Select(r => r.RowNumber));
    }

    [Theory]
    [InlineData("A-2,Short Row,1 Main St")]
    [InlineData(Row + ",extra")]
    public async Task Wrong_column_count_is_a_malformed_record_and_parsing_continues(string badRow)
    {
        var records = await ParseAsync($"{Header}\n{badRow}\n{Row}\n");

        Assert.Equal(2, records.Count);
        Assert.Contains("columns", records[0].MalformedReason, StringComparison.Ordinal);
        Assert.Null(records[1].MalformedReason);
    }

    [Fact]
    public async Task Missing_required_header_rejects_the_file()
    {
        var ex = await Assert.ThrowsAsync<FileRejectedException>(() =>
            ParseAsync($"{Header.Replace("PROP_ZIP,", string.Empty, StringComparison.Ordinal)}\n{Row}\n"));

        Assert.Contains("PROP_ZIP", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n\n")]
    [InlineData("%PDF-1.7 \u0001\u0002 binary garbage")]
    public async Task Empty_or_garbage_input_rejects_the_file(string content)
    {
        await Assert.ThrowsAsync<FileRejectedException>(() => ParseAsync(content));
    }

    [Fact]
    public async Task Header_only_file_has_no_records()
    {
        Assert.Empty(await ParseAsync(Header + "\n"));
    }
}

public class JsonParserTests
{
    private static Task<List<RawRecord>> ParseAsync(string content, int bufferSize = 64 * 1024) =>
        ParseAllAsync(new JsonRecordParser(bufferSize), content, Profile("HCFCU"));

    private const string Loan = """
        {
          "loanId": "HC-1",
          "borrower": { "firstName": "James", "lastName": "Nguyen" },
          "collateral": { "address": { "line1": "88 River Rd", "state": "TX" }, "floodZone": null },
          "originalAmount": 310000.50,
          "unpaidPrincipal": "$1,000",
          "insurance": [ { "type": "FLOOD", "dwellingCoverage": 250000, "cancelledOn": null }, null ]
        }
        """;

    [Fact]
    public async Task Extracts_nested_paths_and_turns_numbers_into_strings()
    {
        var record = Assert.Single(await ParseAsync($$"""{ "institution": "HCFCU", "loans": [ {{Loan}} ] }"""));

        Assert.Equal(1, record.RowNumber);
        Assert.Equal("HC-1", record.Fields["loanId"]);
        Assert.Equal("James", record.Fields["borrower.firstName"]);
        Assert.Equal("88 River Rd", record.Fields["collateral.address.line1"]);
        Assert.Null(record.Fields["collateral.address.city"]);
        Assert.Null(record.Fields["collateral.floodZone"]);
        Assert.Equal("310000.50", record.Fields["originalAmount"]);
        Assert.Equal("$1,000", record.Fields["unpaidPrincipal"]);
        Assert.Equal(2, record.Policies.Count);
        Assert.Equal("FLOOD", record.Policies[0]["type"]);
        Assert.Equal("250000", record.Policies[0]["dwellingCoverage"]);
        Assert.Empty(record.Policies[1]);
    }

    [Fact]
    public async Task Skips_unrelated_properties_before_and_after_the_records_array()
    {
        var json = $$"""
            { "meta": { "loans": [1, 2], "x": [ { "loans": [] } ] }, "loans": [ {{Loan}}, {{Loan}} ], "trailer": { "count": 2 } }
            """;

        Assert.Equal([1, 2], (await ParseAsync(json)).Select(r => r.RowNumber));
    }

    [Fact]
    public async Task Records_spanning_buffer_boundaries_are_reassembled()
    {
        var json = $$"""{ "loans": [ {{string.Join(",", Enumerable.Repeat(Loan, 50))}} ] }""";

        var records = await ParseAsync(json, bufferSize: 16);

        Assert.Equal(50, records.Count);
        Assert.All(records, r => Assert.Equal("Nguyen", r.Fields["borrower.lastName"]));
        Assert.Equal(Enumerable.Range(1, 50), records.Select(r => r.RowNumber));
    }

    [Fact]
    public async Task Handles_a_utf8_bom()
    {
        Assert.Single(await ParseAsync($$"""{{"﻿"}}{ "loans": [ {{Loan}} ] }"""));
    }

    [Theory]
    [InlineData("[ 42 ]", "expected an object")]
    [InlineData("{ \"loans\": [ { \"loanId\": \"X\", \"insurance\": 5 } ] }", "expected an array")]
    [InlineData("{ \"loans\": [ { \"loanId\": \"X\", \"borrower\": \"Ann\" } ] }", "expected an object")]
    [InlineData("{ \"loans\": [ { \"loanId\": { \"id\": 1 } } ] }", "expected a value")]
    public async Task Structurally_wrong_record_is_malformed(string json, string expected)
    {
        var content = json.StartsWith('[') ? $$"""{ "loans": {{json}} }""" : json;

        var record = Assert.Single(await ParseAsync(content));

        Assert.Contains(expected, record.MalformedReason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json at all")]
    [InlineData("[ ]")]
    [InlineData("{ \"institution\": \"HCFCU\" }")]
    [InlineData("{ \"loans\": { } }")]
    [InlineData("{ \"loans\": [ { \"loanId\": \"A\" }, ")]
    [InlineData("{ \"loans\": [ { \"loanId\": \"A\" ] }")]
    public async Task Empty_garbage_or_truncated_input_rejects_the_file(string content)
    {
        await Assert.ThrowsAsync<FileRejectedException>(() => ParseAsync(content));
    }

    [Fact]
    public async Task Empty_records_array_yields_nothing()
    {
        Assert.Empty(await ParseAsync("""{ "loans": [] }"""));
    }
}

public class XmlParserTests
{
    private static Task<List<RawRecord>> ParseAsync(string content) =>
        ParseAllAsync(new XmlRecordParser(), content, Profile("GCS"));

    private const string Loan = """
        <Loan number="GCS-1" type="F">
          <Borrower>Ana Treviño</Borrower>
          <Property><Street>402 Ocean Dr</Street><State>TX</State><FloodZone/></Property>
          <Balances original="185000.00" current="161220.75"/>
          <Coverages>
            <Coverage kind="HZ" amount="190000" cancelled=""/>
            <Coverage kind="FL"/>
          </Coverages>
        </Loan>
        """;

    [Fact]
    public async Task Extracts_attributes_and_dotted_element_paths_ignoring_namespaces()
    {
        var xml = $"""
            <?xml version="1.0" encoding="utf-8"?>
            <!-- header comment -->
            <p:LoanPortfolio xmlns:p="urn:gulfcoastsavings:portfolio:v2" xmlns="urn:other" asOf="20261201">{Loan}</p:LoanPortfolio>
            """;

        var record = Assert.Single(await ParseAsync(xml));

        Assert.Equal(1, record.RowNumber);
        Assert.Equal("GCS-1", record.Fields["@number"]);
        Assert.Equal("Ana Treviño", record.Fields["Borrower"]);
        Assert.Equal("402 Ocean Dr", record.Fields["Property.Street"]);
        Assert.Equal(string.Empty, record.Fields["Property.FloodZone"]);
        Assert.Null(record.Fields["Property.City"]);
        Assert.Equal("161220.75", record.Fields["Balances.@current"]);
        Assert.Null(record.Fields["Dates.@originated"]);
        Assert.Equal(2, record.Policies.Count);
        Assert.Equal("190000", record.Policies[0]["@amount"]);
        Assert.Equal(string.Empty, record.Policies[0]["@cancelled"]);
        Assert.Null(record.Policies[1]["@amount"]);
    }

    [Fact]
    public async Task Counts_record_elements_in_order()
    {
        var xml = $"<LoanPortfolio xmlns=\"urn:gulfcoastsavings:portfolio:v2\">{Loan}{Loan}\n{Loan}</LoanPortfolio>";

        Assert.Equal([1, 2, 3], (await ParseAsync(xml)).Select(r => r.RowNumber));
    }

    [Fact]
    public async Task Element_with_children_where_a_value_is_expected_is_malformed()
    {
        var xml = $"<LoanPortfolio>{Loan.Replace("<Borrower>Ana Treviño</Borrower>", "<Borrower><First>Ana</First></Borrower>", StringComparison.Ordinal)}</LoanPortfolio>";

        var record = Assert.Single(await ParseAsync(xml));

        Assert.Contains("<Borrower>", record.MalformedReason, StringComparison.Ordinal);
        Assert.Equal("GCS-1", record.Fields["@number"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("loan,borrower\n1,2")]
    [InlineData("<LoanPortfolio><Loan number=\"1\"></LoanPortfolio>")]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE x [ <!ENTITY e \"boom\"> ]><LoanPortfolio>&e;</LoanPortfolio>")]
    public async Task Empty_garbage_or_unsafe_input_rejects_the_file(string content)
    {
        await Assert.ThrowsAsync<FileRejectedException>(() => ParseAsync(content));
    }

    [Fact]
    public async Task Document_without_records_yields_nothing()
    {
        Assert.Empty(await ParseAsync("<LoanPortfolio asOf=\"20261201\"/>"));
    }
}
