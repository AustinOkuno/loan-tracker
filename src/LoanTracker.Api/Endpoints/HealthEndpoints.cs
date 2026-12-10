namespace LoanTracker.Api.Endpoints;

using LoanTracker.Api.Contracts;
using LoanTracker.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

internal static class HealthEndpoints
{
    public static IServiceCollection AddLoanTrackerHealthChecks(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
        return services;
    }

    /// <summary><c>GET /health</c>: 200 <c>{ status: "ok", database: "ok" }</c>, or 503 when the database is unreachable.</summary>
    public static IEndpointRouteBuilder MapHealthEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health", new HealthCheckOptions
        {
            ResponseWriter = (context, report) =>
            {
                var healthy = report.Status == HealthStatus.Healthy;
                var database = report.Entries.TryGetValue("database", out var entry) && entry.Status == HealthStatus.Healthy;
                return context.Response.WriteAsJsonAsync(new HealthDto(healthy ? "ok" : "unhealthy", database ? "ok" : "unreachable"));
            },
        }).WithTags("System");
        return app;
    }

    private sealed class DatabaseHealthCheck(LoanTrackerDbContext db) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
            => await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("Cannot connect to PostgreSQL.");
    }
}
