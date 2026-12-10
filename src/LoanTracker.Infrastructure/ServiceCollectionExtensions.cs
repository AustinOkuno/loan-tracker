namespace LoanTracker.Infrastructure;

using LoanTracker.Infrastructure.Coverage;
using LoanTracker.Infrastructure.Importing;
using LoanTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

public static class ServiceCollectionExtensions
{
    public const string ConnectionStringName = "LoanTracker";

    /// <summary>
    /// Registers the PostgreSQL data source, <see cref="LoanTrackerDbContext"/>, the import service and
    /// the coverage re-evaluation service. The connection string is resolved lazily from configuration
    /// (<c>ConnectionStrings:LoanTracker</c>) so hosts and tests can override it late.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.TryAddSingleton(sp =>
        {
            var configuration = sp.GetRequiredService<IConfiguration>();
            var connectionString = configuration.GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");
            return new NpgsqlDataSourceBuilder(connectionString).Build();
        });

        services.AddDbContext<LoanTrackerDbContext>((sp, options) =>
            options.UseNpgsql(sp.GetRequiredService<NpgsqlDataSource>()));

        services.AddScoped<DatabaseInitializer>();
        services.AddScoped<ImportService>();
        services.AddScoped<CoverageReevaluationService>();
        return services;
    }
}
