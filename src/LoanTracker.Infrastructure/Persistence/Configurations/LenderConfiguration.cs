namespace LoanTracker.Infrastructure.Persistence.Configurations;

using LoanTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

internal sealed class LenderConfiguration : IEntityTypeConfiguration<Lender>
{
    public void Configure(EntityTypeBuilder<Lender> builder)
    {
        builder.Property(l => l.Code).HasMaxLength(ColumnLengths.LenderCode);
        builder.Property(l => l.Name).HasMaxLength(ColumnLengths.LenderName);
        builder.HasIndex(l => l.Code).IsUnique();
    }
}
