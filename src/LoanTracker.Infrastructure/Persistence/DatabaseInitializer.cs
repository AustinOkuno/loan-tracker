namespace LoanTracker.Infrastructure.Persistence;

using LoanTracker.Ingestion.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

/// <summary>
/// Brings the database to the current schema (optional) and upserts lenders from the lender
/// profiles, which are the single source of truth for lender codes and names.
/// </summary>
public sealed partial class DatabaseInitializer(
    LoanTrackerDbContext db,
    ILenderProfileProvider profiles,
    ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeAsync(bool migrate, CancellationToken cancellationToken = default)
    {
        if (migrate)
        {
            await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var profile in profiles.All)
        {
            var code = profile.Code.ToUpperInvariant();
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO lenders (code, name) VALUES ({code}, {profile.Name})
                ON CONFLICT (code) DO UPDATE SET name = EXCLUDED.name
                """,
                cancellationToken).ConfigureAwait(false);
        }

        LogInitialized(logger, migrate, profiles.All.Count);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Database initialized (migrated: {Migrated}, lenders synced: {LenderCount})")]
    private static partial void LogInitialized(ILogger logger, bool migrated, int lenderCount);
}
