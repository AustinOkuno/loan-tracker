namespace LoanTracker.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

/// <summary>
/// Used only by <c>dotnet ef</c> to build the model for migrations; it never opens a connection.
/// Keeps migration tooling independent of the API host's runtime services.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<LoanTrackerDbContext>
{
    public LoanTrackerDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LoanTrackerDbContext>()
            .UseNpgsql("Host=localhost;Database=loantracker_design")
            .Options;
        return new LoanTrackerDbContext(options);
    }
}
