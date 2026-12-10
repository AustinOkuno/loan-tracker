namespace LoanTracker.Ingestion;

using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Profiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the lender profile provider (profiles from <see cref="IngestionOptions.DefaultProfilesPath"/>)
    /// and the <see cref="ILoanFileReader"/>. All services are stateless singletons.
    /// </summary>
    public static IServiceCollection AddLoanIngestion(this IServiceCollection services) =>
        services.AddLoanIngestion(_ => { });

    /// <summary>Same as <see cref="AddLoanIngestion(IServiceCollection)"/>, with options (e.g. a custom <see cref="IngestionOptions.ProfilesPath"/>).</summary>
    public static IServiceCollection AddLoanIngestion(this IServiceCollection services, Action<IngestionOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var options = new IngestionOptions();
        configure(options);

        services.TryAddSingleton(options);
        services.TryAddSingleton<ILenderProfileProvider, FileLenderProfileProvider>();
        services.TryAddSingleton<ILoanFileReader, LoanFileReader>();
        return services;
    }
}
