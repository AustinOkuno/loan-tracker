namespace LoanTracker.DataGen.Model;

/// <summary>The insurance situation a generated loan is built to be in on the as-of date.</summary>
internal enum Scenario
{
    Compliant,
    ExpiringSoon,
    Lapsed,
    Underinsured,
    MissingFlood,
    MissingHazard,
}
