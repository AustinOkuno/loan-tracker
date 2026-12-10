namespace LoanTracker.Ingestion.Abstractions;

using LoanTracker.Domain.Entities;

/// <summary>A fully mapped and validated loan from a lender file, ready to persist.</summary>
public sealed record LoanRecord
{
    public required string LoanNumber { get; init; }
    public required string BorrowerName { get; init; }
    public required string PropertyStreet { get; init; }
    public required string PropertyCity { get; init; }
    public required string PropertyState { get; init; }
    public required string PropertyZip { get; init; }
    public required LoanType LoanType { get; init; }
    public required decimal OriginalBalance { get; init; }
    public required decimal PrincipalBalance { get; init; }
    public required DateOnly OriginationDate { get; init; }
    public required DateOnly MaturityDate { get; init; }
    public string? FloodZone { get; init; }
    public IReadOnlyList<PolicyRecord> Policies { get; init; } = [];
}

/// <summary>A validated insurance policy belonging to a <see cref="LoanRecord"/>.</summary>
public sealed record PolicyRecord
{
    public required CoverageType CoverageType { get; init; }
    public required string Carrier { get; init; }
    public required string PolicyNumber { get; init; }
    public required decimal CoverageAmount { get; init; }
    public required DateOnly EffectiveDate { get; init; }
    public required DateOnly ExpirationDate { get; init; }
    public DateOnly? CancellationDate { get; init; }
}
