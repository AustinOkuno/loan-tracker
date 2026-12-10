namespace LoanTracker.Infrastructure.Persistence.Configurations;

using LoanTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

internal sealed class LoanConfiguration : IEntityTypeConfiguration<Loan>
{
    public const string PolicySetHashProperty = "PolicySetHash";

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

        // Fingerprint of the policy set last imported for this loan (see Importing/PolicySetHash). A
        // persistence detail of the importer, so a shadow property rather than part of the domain entity.
        builder.Property<long?>(PolicySetHashProperty);

        builder.HasOne(l => l.Lender).WithMany(l => l.Loans).HasForeignKey(l => l.LenderId).OnDelete(DeleteBehavior.Restrict);
        // LastImportBatchId is provenance ("which file last changed this loan"), deliberately without a
        // foreign key: the importer only ever writes the id of the batch it is running, and the per-row
        // FK check plus its index cost ~12% of a first import (docs/BENCHMARKS.md). Batches are never deleted.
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

        // Case-insensitive search. Borrower name "contains" (ILIKE '%x%') needs a trigram index. Loan number
        // search is a prefix, served by a btree on upper(loan_number) text_pattern_ops: one entry per loan
        // instead of ~12 trigrams, and it also serves 1-2 character prefixes, which trigrams cannot. EF
        // cannot model expression indexes, so migration ImportChangeDetection creates
        // ix_loans_loan_number_upper with raw SQL; LoanEndpoints queries upper(loan_number) LIKE 'X%'.
        builder.HasIndex(l => l.BorrowerName, "ix_loans_borrower_name_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
    }
}
