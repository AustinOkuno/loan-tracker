namespace LoanTracker.Infrastructure.Persistence.Configurations;

using LoanTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

internal sealed class ImportBatchConfiguration : IEntityTypeConfiguration<ImportBatch>
{
    public void Configure(EntityTypeBuilder<ImportBatch> builder)
    {
        builder.Property(b => b.FileName).HasMaxLength(ColumnLengths.FileName);
        builder.Property(b => b.Sha256).HasMaxLength(ColumnLengths.Sha256Hex).IsFixedLength();
        builder.Property(b => b.FailureReason).HasMaxLength(ColumnLengths.FailureReason);

        builder.HasOne(b => b.Lender).WithMany().HasForeignKey(b => b.LenderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ImportBatch>().WithMany().HasForeignKey(b => b.DuplicateOfBatchId).OnDelete(DeleteBehavior.SetNull);
        builder.HasMany(b => b.Errors).WithOne(e => e.ImportBatch).HasForeignKey(e => e.ImportBatchId).OnDelete(DeleteBehavior.Cascade);

        // Duplicate detection looks up earlier batches by file hash.
        builder.HasIndex(b => b.Sha256);
        // Import history is listed newest first.
        builder.HasIndex(b => b.ReceivedAt);
    }
}
