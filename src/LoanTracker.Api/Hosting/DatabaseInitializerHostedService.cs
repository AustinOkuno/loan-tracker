namespace LoanTracker.Api.Hosting;

using LoanTracker.Infrastructure.Persistence;

/// <summary>
/// Runs before the server accepts requests: applies migrations when <c>Database:MigrateOnStartup</c> is
/// true and syncs lenders from the lender profiles.
/// </summary>
internal sealed class DatabaseInitializerHostedService(IServiceScopeFactory scopes, IConfiguration configuration) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
        await initializer.InitializeAsync(configuration.GetValue("Database:MigrateOnStartup", false), cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
