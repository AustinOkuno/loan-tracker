namespace LoanTracker.Infrastructure.Persistence.Configurations;

using LoanTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

internal sealed class LoanConfiguration : IEntityTypeConfiguration<Loan>
{
    public void Configure(EntityTypeBuilder<Loan> builder)
    {
        builder.Property(l => l.LoanNumber).HasMaxLength(ColumnLengths.LoanNumber);
        builder.Property(l => l.BorrowerName).HasMaxLength(ColumnLengths.BorrowerName);
        builder.Property(l => l.PropertyStreet).HasMaxLength(ColumnLengths.PropertyStreet);
        builder.Property(l => l.PropertyCity).HasMaxLength(ColumnLengths.PropertyCity);
        builder.Property(l => l.PropertyState).HasMaxLength(ColumnLengths.PropertyState).IsFixedLength();
        builder.Property(l => l.PropertyZip).HasMaxLength(ColumnLengths.PropertyZip);
        builder.Property(l => l.FloodZone).HasMaxLength(ColumnLengths.FloodZone);
        builder.Property(l => l.CoverageReason).HasMaxLength(ColumnLengths.CoverageReason);
        builder.Property(l => l.OriginalBalance).HasColumnType(ColumnLengths.Money);
        builder.Property(l => l.PrincipalBalance).HasColumnType(ColumnLengths.Money);

        builder.HasOne(l => l.Lender).WithMany(l => l.Loans).HasForeignKey(l => l.LenderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ImportBatch>().WithMany().HasForeignKey(l => l.LastImportBatchId).OnDelete(DeleteBehavior.SetNull);
        builder.HasMany(l => l.Policies).WithOne(p => p.Loan).HasForeignKey(p => p.LoanId).OnDelete(DeleteBehavior.Cascade);

        // Upsert key for imports. Its leading column also serves "filter by lender" queries,
        // so no separate lender_id index is needed.
        builder.HasIndex(l => new { l.LenderId, l.LoanNumber }).IsUnique();

        // Dashboard filters and sorts.
        builder.HasIndex(l => l.CoverageStatus);
        builder.HasIndex(l => l.LpiStage);
        builder.HasIndex(l => l.CoverageEndsOn);
        builder.HasIndex(l => l.LapsedSince);
        builder.HasIndex(l => new { l.LenderId, l.CoverageStatus });

        // Case-insensitive search: loan number prefix and borrower name contains (ILIKE).
        builder.HasIndex(l => l.LoanNumber, "ix_loans_loan_number_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(l => l.BorrowerName, "ix_loans_borrower_name_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
    }
}
