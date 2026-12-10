namespace LoanTracker.Api.Endpoints;

using LoanTracker.Api.Contracts;
using LoanTracker.Domain.Coverage;
using LoanTracker.Infrastructure;
using LoanTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

internal static class DashboardEndpoints
{
    public static RouteGroupBuilder MapDashboardEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/dashboard").WithTags("Dashboard");
        group.MapGet("/summary", GetSummaryAsync).WithName("GetDashboardSummary");
        return api;
    }

    internal static async Task<DashboardSummaryDto> GetSummaryAsync(
        LoanTrackerDbContext db, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var today = timeProvider.Today();

        // One grouped scan gives totals, status counts and the per-lender breakdown.
        var groups = await db.Loans
            .GroupBy(l => new { l.LenderId, l.CoverageStatus })
            .Select(g => new { g.Key.LenderId, g.Key.CoverageStatus, Count = g.Count(), Principal = g.Sum(l => l.PrincipalBalance) })
            .ToListAsync(cancellationToken);

        var stages = await db.Loans
            .Where(l => l.LpiStage != LpiStage.None)
            .GroupBy(l => l.LpiStage)
            .Select(g => new { Stage = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Stage, g => g.Count, cancellationToken);

        // CoverageEndsOn is the earliest end among in-force required policies; buckets are cumulative.
        var inForce = db.Loans.Where(l => l.CoverageEndsOn != null && l.CoverageEndsOn > today);
        var within30 = await inForce.CountAsync(l => l.CoverageEndsOn <= today.AddDays(30), cancellationToken);
        var within60 = await inForce.CountAsync(l => l.CoverageEndsOn <= today.AddDays(60), cancellationToken);
        var within90 = await inForce.CountAsync(l => l.CoverageEndsOn <= today.AddDays(90), cancellationToken);

        var lenders = await db.Lenders.AsNoTracking().OrderBy(l => l.Code).ToListAsync(cancellationToken);
        var byLender = lenders.Select(lender =>
        {
            var mine = groups.Where(g => g.LenderId == lender.Id).ToDictionary(g => g.CoverageStatus, g => g.Count);
            var total = mine.Values.Sum();
            return new LenderSummaryDto(
                lender.Code,
                lender.Name,
                total,
                total - mine.GetValueOrDefault(CoverageStatus.Compliant),
                StatusCounts.From(mine));
        }).ToList();

        var byStatus = groups
            .GroupBy(g => g.CoverageStatus)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Count));

        var recentImports = await ImportBatchProjection.ToDtosAsync(
            db,
            db.ImportBatches.OrderByDescending(b => b.ReceivedAt).ThenByDescending(b => b.Id).Take(5),
            cancellationToken);

        return new DashboardSummaryDto(
            today,
            groups.Sum(g => g.Count),
            groups.Sum(g => g.Principal),
            groups.Where(g => g.CoverageStatus != CoverageStatus.Compliant).Sum(g => g.Principal),
            StatusCounts.From(byStatus),
            new LpiStageCounts(
                stages.GetValueOrDefault(LpiStage.FirstNotice),
                stages.GetValueOrDefault(LpiStage.SecondNotice),
                stages.GetValueOrDefault(LpiStage.ForcePlace)),
            new ExpiringCounts(within30, within60, within90),
            byLender,
            recentImports);
    }
}
