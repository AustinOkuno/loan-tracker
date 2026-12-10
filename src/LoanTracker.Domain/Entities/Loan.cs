namespace LoanTracker.Domain.Entities;

using LoanTracker.Domain.Coverage;

/// <summary>A mortgage loan whose collateral must stay insured. Unique per (LenderId, LoanNumber).</summary>
public class Loan
{
    public long Id { get; set; }

    public int LenderId { get; set; }
    public Lender? Lender { get; set; }

    public required string LoanNumber { get; set; }
    public required string BorrowerName { get; set; }

    public required string PropertyStreet { get; set; }
    public required string PropertyCity { get; set; }
    /// <summary>Two-letter USPS state code.</summary>
    public required string PropertyState { get; set; }
    /// <summary>5-digit ZIP or ZIP+4 ("78205" or "78205-1234").</summary>
    public required string PropertyZip { get; set; }

    public LoanType LoanType { get; set; }
    public decimal OriginalBalance { get; set; }
    public decimal PrincipalBalance { get; set; }
    public DateOnly OriginationDate { get; set; }
    public DateOnly MaturityDate { get; set; }

    /// <summary>FEMA flood zone (e.g. "X", "AE", "VE"). Null when unknown.</summary>
    public string? FloodZone { get; set; }

    public ICollection<InsurancePolicy> Policies { get; } = new List<InsurancePolicy>();

    // Denormalized result of CoverageEvaluator so the dashboard can filter and sort 100k+ loans in SQL.
    // Refreshed on every import of the loan and by the daily re-evaluation job (status changes with time).

    public CoverageStatus CoverageStatus { get; set; }
    public LpiStage LpiStage { get; set; }
    /// <summary>Human-readable reason for the worst finding, e.g. "Flood policy F-12 expired 2026-11-01".</summary>
    public string? CoverageReason { get; set; }
    /// <summary>Date the stored coverage fields were computed for.</summary>
    public DateOnly CoverageEvaluatedOn { get; set; }
    /// <summary>Earliest end date among in-force required policies, if any are in force.</summary>
    public DateOnly? CoverageEndsOn { get; set; }
    /// <summary>When required coverage lapsed (earliest lapse among required coverages), if lapsed.</summary>
    public DateOnly? LapsedSince { get; set; }

    public long? LastImportBatchId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
