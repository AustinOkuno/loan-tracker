namespace LoanTracker.Api.Endpoints;

using LoanTracker.Api.Contracts;
using LoanTracker.Infrastructure.Persistence;
using LoanTracker.Ingestion.Abstractions;
using Microsoft.EntityFrameworkCore;

internal static class LenderEndpoints
{
    public static RouteGroupBuilder MapLenderEndpoints(this RouteGroupBuilder api)
    {
        api.MapGroup("/lenders").WithTags("Lenders").MapGet("/", ListAsync).WithName("ListLenders");
        return api;
    }

    internal static async Task<List<LenderDto>> ListAsync(
        LoanTrackerDbContext db, ILenderProfileProvider profiles, CancellationToken cancellationToken)
    {
        var counts = await db.Lenders
            .Select(l => new { l.Code, LoanCount = l.Loans.Count })
            .ToDictionaryAsync(l => l.Code, l => l.LoanCount, StringComparer.OrdinalIgnoreCase, cancellationToken);

        // Profiles are the source of truth for which lenders exist and what format they send.
        return profiles.All
            .Select(p => new LenderDto(p.Code.ToUpperInvariant(), p.Name, p.Format, counts.GetValueOrDefault(p.Code)))
            .OrderBy(l => l.Code, StringComparer.Ordinal)
            .ToList();
    }
}
