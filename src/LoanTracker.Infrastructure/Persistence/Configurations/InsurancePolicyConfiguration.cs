namespace LoanTracker.Infrastructure.Persistence.Configurations;

using LoanTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

internal sealed class InsurancePolicyConfiguration : IEntityTypeConfiguration<InsurancePolicy>
{
    public void Configure(EntityTypeBuilder<InsurancePolicy> builder)
    {
        builder.Property(p => p.Carrier).HasMaxLength(ColumnLengths.Carrier);
        builder.Property(p => p.PolicyNumber).HasMaxLength(ColumnLengths.PolicyNumber);
        builder.Property(p => p.CoverageAmount).HasColumnType(ColumnLengths.Money);
        builder.Ignore(p => p.EndDate);
    }
}
