namespace LoanTracker.Infrastructure.Persistence;

using LoanTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;

public sealed class LoanTrackerDbContext(DbContextOptions<LoanTrackerDbContext> options) : DbContext(options)
{
    public DbSet<Lender> Lenders => Set<Lender>();
    public DbSet<Loan> Loans => Set<Loan>();
    public DbSet<InsurancePolicy> InsurancePolicies => Set<InsurancePolicy>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<ImportError> ImportErrors => Set<ImportError>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Trigram indexes make the dashboard's case-insensitive "contains" search index-assisted.
        modelBuilder.HasPostgresExtension("pg_trgm");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LoanTrackerDbContext).Assembly);
        modelBuilder.UseSnakeCaseNames();
    }
}
