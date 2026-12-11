namespace LoanTracker.IntegrationTests;

using System.Net;
using LoanTracker.Api.Contracts;
using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;
using LoanTracker.IntegrationTests.Infrastructure;
using static LoanTracker.IntegrationTests.Infrastructure.TestData;

public class LoanEndpointTests(ApiFactory factory) : ApiTestBase(factory)
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await Portfolio.ImportAsync(Factory, (lender, file, content) => ImportAsync(lender, file, content));
    }

    [Fact]
    public async Task List_DefaultSort_IsLongestLapsedFirstThenSoonestEnding()
    {
        var page = await GetAsync<Paged<LoanSummaryDto>>("/api/loans");

        Assert.Equal((1, 25, 8), (page.Page, page.PageSize, page.TotalCount));
        Assert.Equal(
            ["ACB-004", "HC-001", "ACB-003", "ACB-002", "HC-002", "ACB-001", "ACB-006", "ACB-005"],
            page.Items.Select(l => l.LoanNumber));

        var lapsed = page.Items[0];
        Assert.Equal((CoverageStatus.Lapsed, LpiStage.ForcePlace), (lapsed.Status, lapsed.LpiStage));
        Assert.Equal((D(2026, 10, 1), 61), (lapsed.LapsedSince!.Value, lapsed.DaysLapsed!.Value));
        Assert.Null(lapsed.CoverageEndsOn);
        Assert.Equal("ACB", lapsed.LenderCode);
        Assert.Equal("Hazard policy HO-004 expired 2026-10-01 (61 days lapsed)", lapsed.Reason);

        var expiring = page.Items[3];
        Assert.Equal((CoverageStatus.ExpiringSoon, D(2026, 12, 15), 14), (expiring.Status, expiring.CoverageEndsOn!.Value, expiring.DaysUntilExpiration!.Value));
        Assert.Null(expiring.DaysLapsed);
    }

    [Theory]
    [InlineData("status=Lapsed", new[] { "ACB-004", "HC-001", "ACB-003" })]
    [InlineData("status=Missing&status=Underinsured", new[] { "ACB-006", "ACB-005" })]
    [InlineData("lpiStage=ForcePlace", new[] { "ACB-004", "ACB-005" })]
    [InlineData("lender=hcfcu", new[] { "HC-001", "HC-002" })]
    [InlineData("search=acb-00", new[] { "ACB-004", "ACB-003", "ACB-002", "ACB-001", "ACB-006", "ACB-005" })]
    [InlineData("search=GARZA", new[] { "ACB-001" })]
    [InlineData("search=ee", new[] { "HC-001" })]
    [InlineData("search=%25", new string[0])]
    [InlineData("search=CB-00", new string[0])] // loan number search is a prefix, not "contains"
    [InlineData("search=acb-00&lender=ACB&status=Compliant", new[] { "ACB-001" })]
    [InlineData("sort=principalBalance&lender=HCFCU", new[] { "HC-001", "HC-002" })]
    [InlineData("sort=-principalBalance&lender=HCFCU", new[] { "HC-002", "HC-001" })]
    [InlineData("sort=-loanNumber&status=Compliant", new[] { "HC-002", "ACB-001" })]
    [InlineData("sort=coverageEndsOn", new[] { "ACB-002", "HC-002", "ACB-001", "HC-001", "ACB-006", "ACB-003", "ACB-004", "ACB-005" })]
    [InlineData("sort=daysLapsed&status=Lapsed", new[] { "ACB-003", "HC-001", "ACB-004" })]
    public async Task List_FiltersAndSorts(string query, string[] expected)
    {
        var page = await GetAsync<Paged<LoanSummaryDto>>($"/api/loans?{query}&pageSize=200");

        Assert.Equal(expected, page.Items.Select(l => l.LoanNumber));
        Assert.Equal(expected.Length, page.TotalCount);
    }

    [Fact]
    public async Task List_Pages()
    {
        var page = await GetAsync<Paged<LoanSummaryDto>>("/api/loans?sort=loanNumber&page=2&pageSize=3");

        Assert.Equal((2, 3, 8), (page.Page, page.PageSize, page.TotalCount));
        Assert.Equal(["ACB-004", "ACB-005", "ACB-006"], page.Items.Select(l => l.LoanNumber));
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("pageSize=201")]
    [InlineData("sort=borrowerName")]
    [InlineData("status=Bogus")]
    public async Task List_InvalidQuery_Returns400(string query)
    {
        using var response = await Client.GetAsync(new Uri($"/api/loans?{query}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Detail_ReturnsPoliciesAndLiveFindings()
    {
        var id = (await GetAsync<Paged<LoanSummaryDto>>("/api/loans?search=HC-001")).Items.Single().Id;

        var loan = await GetAsync<LoanDetailDto>($"/api/loans/{id}");

        Assert.Equal(("HC-001", "Susan Lee", "HCFCU", "Hill Country Federal Credit Union"), (loan.LoanNumber, loan.BorrowerName, loan.LenderCode, loan.LenderName));
        Assert.Equal(("1420 W Commerce St", "San Antonio", "TX", "78207"), (loan.PropertyStreet, loan.PropertyCity, loan.PropertyState, loan.PropertyZip));
        Assert.Equal((LoanType.Conventional, 250_000m, 200_000m), (loan.LoanType, loan.OriginalBalance, loan.PrincipalBalance));
        Assert.Equal((D(2019, 3, 15), D(2049, 4, 1)), (loan.OriginationDate, loan.MaturityDate));
        Assert.Equal((CoverageStatus.Lapsed, LpiStage.SecondNotice, 42), (loan.Status, loan.LpiStage, loan.DaysLapsed!.Value));
        Assert.Equal("AE", loan.FloodZone);

        Assert.Equal(2, loan.Policies.Count);
        var hazard = loan.Policies.Single(p => p.CoverageType == CoverageType.Hazard);
        Assert.Equal(("HCI-001", "Lone Star Mutual", 250_000m, true), (hazard.PolicyNumber, hazard.Carrier, hazard.CoverageAmount, hazard.InForce));
        Assert.False(loan.Policies.Single(p => p.CoverageType == CoverageType.Flood).InForce);

        Assert.Equal(2, loan.Findings.Count);
        var flood = loan.Findings.Single(f => f.CoverageType == CoverageType.Flood);
        Assert.Equal(new FindingDto(CoverageType.Flood, CoverageStatus.Lapsed, "Flood policy FL-001 expired 2026-10-20 (42 days lapsed)", D(2026, 10, 20), null, 42), flood);
        Assert.Equal(CoverageStatus.Compliant, loan.Findings.Single(f => f.CoverageType == CoverageType.Hazard).Status);
    }

    [Fact]
    public async Task Detail_UnknownId_Returns404Problem()
    {
        using var response = await Client.GetAsync(new Uri("/api/loans/424242", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
