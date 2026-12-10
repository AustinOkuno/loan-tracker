namespace LoanTracker.Domain.Entities;

/// <summary>A borrower-purchased policy that protects a loan's collateral.</summary>
public class InsurancePolicy
{
    public long Id { get; set; }

    public long LoanId { get; set; }
    public Loan? Loan { get; set; }

    public CoverageType CoverageType { get; set; }
    public required string Carrier { get; set; }
    public required string PolicyNumber { get; set; }
    public decimal CoverageAmount { get; set; }

    /// <summary>First day of coverage (inclusive).</summary>
    public DateOnly EffectiveDate { get; set; }

    /// <summary>Coverage ends at the start of this day (exclusive), matching how carriers print term dates.</summary>
    public DateOnly ExpirationDate { get; set; }

    /// <summary>Set when the carrier cancelled the policy before its expiration date.</summary>
    public DateOnly? CancellationDate { get; set; }

    /// <summary>The last day before the policy stops protecting the collateral (exclusive end).</summary>
    public DateOnly EndDate => CancellationDate is { } c && c < ExpirationDate ? c : ExpirationDate;

    public bool IsInForceOn(DateOnly date) => EffectiveDate <= date && date < EndDate;
}
