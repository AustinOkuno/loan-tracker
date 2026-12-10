namespace LoanTracker.IntegrationTests;

using LoanTracker.Api.Contracts;
using LoanTracker.Domain.Entities;
using LoanTracker.IntegrationTests.Infrastructure;
using static LoanTracker.IntegrationTests.Infrastructure.TestData;

public class DashboardEndpointTests(ApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Summary_EmptyDatabase_ReturnsZerosAndAllLenders()
    {
        var summary = await GetAsync<DashboardSummaryDto>("/api/dashboard/summary");

        Assert.Equal(D(2026, 12, 1), summary.AsOf);
        Assert.Equal((0, 0m, 0m), (summary.TotalLoans, summary.TotalPrincipal, summary.PrincipalAtRisk));
        Assert.Equal(["ACB", "GCS", "HCFCU"], summary.ByLender.Select(l => l.LenderCode));
        Assert.Empty(summary.RecentImports);
    }

    [Fact]
    public async Task Summary_Portfolio_ReturnsExpectedNumbers()
    {
        await Portfolio.ImportAsync(Factory, (lender, file, content) => ImportAsync(lender, file, content));

        var summary = await GetAsync<DashboardSummaryDto>("/api/dashboard/summary");

        Assert.Equal(8, summary.TotalLoans);
        Assert.Equal(1_600_000m, summary.TotalPrincipal);
        Assert.Equal(1_200_000m, summary.PrincipalAtRisk);
        Assert.Equal(new StatusCounts(Compliant: 2, ExpiringSoon: 1, Underinsured: 1, Lapsed: 3, Missing: 1), summary.ByStatus);
        Assert.Equal(new LpiStageCounts(FirstNotice: 1, SecondNotice: 1, ForcePlace: 2), summary.ByLpiStage);
        Assert.Equal(new ExpiringCounts(Within30: 1, Within60: 2, Within90: 3), summary.Expiring);

        var acb = summary.ByLender.Single(l => l.LenderCode == "ACB");
        Assert.Equal(new LenderSummaryDto("ACB", "Alamo Community Bank", 6, 5, new StatusCounts(1, 1, 1, 2, 1)), acb);
        var hcfcu = summary.ByLender.Single(l => l.LenderCode == "HCFCU");
        Assert.Equal((2, 1), (hcfcu.TotalLoans, hcfcu.NeedsAttention));
        Assert.Equal(0, summary.ByLender.Single(l => l.LenderCode == "GCS").TotalLoans);

        Assert.Equal(["HCFCU", "ACB"], summary.RecentImports.Select(b => b.LenderCode));
    }

    [Fact]
    public async Task Summary_RecentImports_AreNewestFive()
    {
        for (var i = 1; i <= 7; i++)
        {
            Reader.Returns(Valid(1, Loan("ACB-1")));
            await ImportAsync("ACB", $"ACB_portfolio_{i}.csv", $"file {i}");
            Factory.Clock.Advance(TimeSpan.FromMinutes(5));
        }

        var summary = await GetAsync<DashboardSummaryDto>("/api/dashboard/summary");

        Assert.Equal(
            ["ACB_portfolio_7.csv", "ACB_portfolio_6.csv", "ACB_portfolio_5.csv", "ACB_portfolio_4.csv", "ACB_portfolio_3.csv"],
            summary.RecentImports.Select(b => b.FileName));
    }

    [Fact]
    public async Task Lenders_ListsProfilesWithLoanCounts()
    {
        await Portfolio.ImportAsync(Factory, (lender, file, content) => ImportAsync(lender, file, content));

        var lenders = await GetAsync<List<LenderDto>>("/api/lenders");

        Assert.Equal(
            [
                new LenderDto("ACB", "Alamo Community Bank", FileFormat.Csv, 6),
                new LenderDto("GCS", "Gulf Coast Savings", FileFormat.Xml, 0),
                new LenderDto("HCFCU", "Hill Country Federal Credit Union", FileFormat.Json, 2),
            ],
            lenders);
    }
}
