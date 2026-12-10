namespace LoanTracker.Domain.Coverage;

/// <summary>
/// Insurance compliance status of a loan. Declared from least to most severe so the
/// overall status of a loan is simply the maximum over its required coverages.
/// </summary>
public enum CoverageStatus
{
    Compliant = 0,
    ExpiringSoon = 1,
    Underinsured = 2,
    Lapsed = 3,
    Missing = 4,
}

/// <summary>
/// Lender-placed insurance (LPI) workflow stage. Once required coverage lapses, the servicer
/// sends a first notice, then a second notice, and finally force-places a policy.
/// </summary>
public enum LpiStage
{
    None = 0,
    FirstNotice = 1,
    SecondNotice = 2,
    ForcePlace = 3,
}
