namespace LoanTracker.Domain.Coverage;

/// <summary>Tunable thresholds for coverage evaluation. Defaults mirror common servicing practice.</summary>
public sealed record CoverageRules
{
    public static CoverageRules Default { get; } = new();

    /// <summary>A policy ending within this many days is flagged as expiring soon.</summary>
    public int ExpiringSoonDays { get; init; } = 30;

    /// <summary>Days after a lapse when the second notice is sent.</summary>
    public int SecondNoticeAfterDays { get; init; } = 30;

    /// <summary>Days after a lapse when coverage is force-placed.</summary>
    public int ForcePlaceAfterDays { get; init; } = 45;

    /// <summary>
    /// Required coverage as a fraction of principal balance. 1.0 means coverage must be
    /// at least the unpaid principal balance.
    /// </summary>
    public decimal MinimumCoverageRatio { get; init; } = 1.0m;
}
