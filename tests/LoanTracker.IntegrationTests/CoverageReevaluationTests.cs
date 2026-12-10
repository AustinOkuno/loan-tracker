namespace LoanTracker.IntegrationTests;

using System.Net;
using System.Net.Http.Json;
using LoanTracker.Api.Contracts;
using LoanTracker.Domain.Coverage;
using LoanTracker.IntegrationTests.Infrastructure;
using static LoanTracker.IntegrationTests.Infrastructure.TestData;

public class CoverageReevaluationTests(ApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Reevaluate_AfterTimePasses_UpdatesOnlyChangedLoans()
    {
        Reader.Returns(
            Valid(1, Loan("ACB-1", policies: Hazard(D(2026, 3, 1), D(2027, 3, 1)))),
            Valid(2, Loan("ACB-2", policies: Hazard(D(2025, 12, 15), D(2026, 12, 15)))));
        await ImportAsync("ACB", "ACB_portfolio_20261201.csv", "portfolio");

        var sameDay = await ReevaluateAsync();
        Assert.Equal(new ReevaluationResultDto(2, 0, sameDay.DurationMs), sameDay);

        // The hazard policy of ACB-2 ends at the start of 2026-12-15; a day later it has lapsed.
        Factory.Clock.Advance(TimeSpan.FromDays(15));
        var nextDay = await ReevaluateAsync();
        Assert.Equal((2, 1), (nextDay.Evaluated, nextDay.Changed));

        var lapsed = (await GetAsync<Paged<LoanSummaryDto>>("/api/loans?status=Lapsed")).Items.Single();
        Assert.Equal(("ACB-2", LpiStage.FirstNotice, D(2026, 12, 15), 1), (lapsed.LoanNumber, lapsed.LpiStage, lapsed.LapsedSince!.Value, lapsed.DaysLapsed!.Value));

        var summary = await GetAsync<DashboardSummaryDto>("/api/dashboard/summary");
        Assert.Equal(D(2026, 12, 16), summary.AsOf);
        Assert.Equal(1, summary.ByStatus.Lapsed);

        // 30 days after the lapse the stage moves to SecondNotice.
        Factory.Clock.Advance(TimeSpan.FromDays(30));
        Assert.Equal(1, (await ReevaluateAsync()).Changed);
        var second = (await GetAsync<Paged<LoanSummaryDto>>("/api/loans?lpiStage=SecondNotice")).Items.Single();
        Assert.Equal("ACB-2", second.LoanNumber);
    }

    private async Task<ReevaluationResultDto> ReevaluateAsync()
    {
        using var response = await Client.PostAsync(new Uri("/api/coverage/reevaluate", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReevaluationResultDto>(Json))!;
    }
}
