namespace LoanTracker.Ingestion;

/// <summary>Configuration for the ingestion engine, set through <see cref="ServiceCollectionExtensions.AddLoanIngestion(Microsoft.Extensions.DependencyInjection.IServiceCollection, Action{IngestionOptions})"/>.</summary>
public sealed class IngestionOptions
{
    /// <summary>Folder the build copies <c>config/lenders/*.json</c> into, next to the assembly.</summary>
    public static string DefaultProfilesPath { get; } = Path.Combine(AppContext.BaseDirectory, "lenders");

    /// <summary>
    /// Directory holding one <c>&lt;CODE&gt;.json</c> lender profile per lender. A relative path is
    /// resolved against the application base directory, not the working directory, so it behaves the
    /// same under <c>dotnet run</c>, test runners and containers.
    /// </summary>
    public string ProfilesPath { get; set; } = DefaultProfilesPath;

    internal string ResolveProfilesPath() => Path.GetFullPath(ProfilesPath, AppContext.BaseDirectory);
}
