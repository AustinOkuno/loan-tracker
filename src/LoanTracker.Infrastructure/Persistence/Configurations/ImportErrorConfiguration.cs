namespace LoanTracker.Infrastructure.Persistence.Configurations;

using LoanTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

internal sealed class ImportErrorConfiguration : IEntityTypeConfiguration<ImportError>
{
    public void Configure(EntityTypeBuilder<ImportError> builder)
    {
        builder.Property(e => e.LoanNumber).HasMaxLength(ColumnLengths.ErrorLoanNumber);
        builder.Property(e => e.Field).HasMaxLength(ColumnLengths.ErrorField);
        builder.Property(e => e.Code).HasMaxLength(ColumnLengths.ErrorCode);
        builder.Property(e => e.Message).HasMaxLength(ColumnLengths.ErrorMessage);
        builder.Property(e => e.RawValue).HasMaxLength(ColumnLengths.ErrorRawValue);

        // Error report pages are read per batch in row order, optionally filtered by code.
        builder.HasIndex(e => new { e.ImportBatchId, e.RowNumber });
        builder.HasIndex(e => new { e.ImportBatchId, e.Code });
    }
}
