namespace LoanTracker.Ingestion;

using Microsoft.Extensions.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers parsers, the profile provider and the <see cref="Abstractions.ILoanFileReader"/>.</summary>
    public static IServiceCollection AddLoanIngestion(this IServiceCollection services)
    {
        // Implementations land in the ingestion engine PR (see docs/ROADMAP.md).
        return services;
    }
}
