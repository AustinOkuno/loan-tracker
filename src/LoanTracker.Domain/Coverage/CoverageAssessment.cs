namespace LoanTracker.Domain.Coverage;

using LoanTracker.Domain.Entities;

/// <summary>Evaluation of one required coverage type for a loan.</summary>
public sealed record CoverageFinding(
    CoverageType CoverageType,
    CoverageStatus Status,
    string Reason,
    long? PolicyId,
    DateOnly? CoverageEndDate,
    int? DaysUntilExpiration,
    int? DaysLapsed);

/// <summary>Overall insurance assessment of a loan on a given date.</summary>
public sealed record CoverageAssessment(
    CoverageStatus Status,
    LpiStage LpiStage,
    IReadOnlyList<CoverageFinding> Findings)
{
    public bool NeedsAttention => Status != CoverageStatus.Compliant;
}
