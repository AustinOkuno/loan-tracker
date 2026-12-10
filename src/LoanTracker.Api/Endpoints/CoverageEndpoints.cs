namespace LoanTracker.Api.Endpoints;

using LoanTracker.Api.Contracts;
using LoanTracker.Infrastructure.Coverage;

internal static class CoverageEndpoints
{
    public static RouteGroupBuilder MapCoverageEndpoints(this RouteGroupBuilder api)
    {
        api.MapGroup("/coverage").WithTags("Coverage").MapPost("/reevaluate", ReevaluateAsync).WithName("ReevaluateCoverage");
        return api;
    }

    internal static async Task<ReevaluationResultDto> ReevaluateAsync(
        CoverageReevaluationService service, CancellationToken cancellationToken)
    {
        var result = await service.ReevaluateAllAsync(cancellationToken);
        return new ReevaluationResultDto(result.Evaluated, result.Changed, result.DurationMs);
    }
}
