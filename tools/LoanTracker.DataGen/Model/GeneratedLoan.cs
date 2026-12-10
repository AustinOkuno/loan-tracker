namespace LoanTracker.DataGen.Model;

using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;

/// <summary>
/// A clean, typed loan before formatting. <see cref="Expected"/> is what the domain
/// <see cref="CoverageEvaluator"/> says about it on the as-of date, so the truth file can never
/// disagree with the real rules.
/// </summary>
internal sealed record GeneratedLoan(
    int RowNumber,
    Loan Loan,
    string FirstName,
    string LastName,
    Scenario Scenario,
    int TermYears,
    CoverageAssessment Expected);
