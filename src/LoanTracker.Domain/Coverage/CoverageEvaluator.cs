namespace LoanTracker.Domain.Coverage;

using LoanTracker.Domain.Entities;

/// <summary>
/// Pure, deterministic rules that decide whether a loan's collateral is properly insured.
/// Kept free of I/O so it can be unit tested exhaustively and reused by the API and batch jobs.
/// </summary>
public static class CoverageEvaluator
{
    /// <summary>FEMA Special Flood Hazard Areas (zones starting with A or V) require flood insurance.</summary>
    public static bool RequiresFlood(string? floodZone)
    {
        if (string.IsNullOrWhiteSpace(floodZone))
        {
            return false;
        }

        var zone = floodZone.Trim().ToUpperInvariant();
        return zone[0] is 'A' or 'V';
    }

    public static IReadOnlyList<CoverageType> RequiredCoverages(Loan loan)
    {
        ArgumentNullException.ThrowIfNull(loan);
        return RequiresFlood(loan.FloodZone)
            ? [CoverageType.Hazard, CoverageType.Flood]
            : [CoverageType.Hazard];
    }

    public static CoverageAssessment Evaluate(Loan loan, DateOnly asOf, CoverageRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(loan);
        rules ??= CoverageRules.Default;

        var findings = RequiredCoverages(loan)
            .Select(type => EvaluateCoverage(loan, type, asOf, rules))
            .ToList();

        var status = findings.Max(f => f.Status);
        var maxDaysLapsed = findings.Max(f => f.DaysLapsed ?? -1);
        var stage = status is CoverageStatus.Lapsed or CoverageStatus.Missing
            ? StageFor(status, maxDaysLapsed, rules)
            : LpiStage.None;

        return new CoverageAssessment(status, stage, findings);
    }

    /// <summary>Evaluates the loan and stores the result on its denormalized coverage fields.</summary>
    public static CoverageAssessment Apply(Loan loan, DateOnly asOf, CoverageRules? rules = null)
    {
        var assessment = Evaluate(loan, asOf, rules);
        var worst = assessment.Findings.OrderByDescending(f => f.Status).First();

        loan.CoverageStatus = assessment.Status;
        loan.LpiStage = assessment.LpiStage;
        loan.CoverageReason = worst.Reason;
        loan.CoverageEvaluatedOn = asOf;
        loan.CoverageEndsOn = assessment.Findings
            .Where(f => f.DaysUntilExpiration is not null)
            .Select(f => f.CoverageEndDate)
            .Min();
        var maxLapsed = assessment.Findings.Max(f => f.DaysLapsed);
        loan.LapsedSince = maxLapsed is { } d ? asOf.AddDays(-d) : null;
        return assessment;
    }

    private static LpiStage StageFor(CoverageStatus status, int daysLapsed, CoverageRules rules)
    {
        // Missing coverage was never evidenced at all, so it goes straight to force-placement review.
        if (status == CoverageStatus.Missing && daysLapsed < 0)
        {
            return LpiStage.ForcePlace;
        }

        if (daysLapsed >= rules.ForcePlaceAfterDays)
        {
            return LpiStage.ForcePlace;
        }

        return daysLapsed >= rules.SecondNoticeAfterDays ? LpiStage.SecondNotice : LpiStage.FirstNotice;
    }

    private static CoverageFinding EvaluateCoverage(Loan loan, CoverageType type, DateOnly asOf, CoverageRules rules)
    {
        var policies = loan.Policies.Where(p => p.CoverageType == type).ToList();

        if (policies.Count == 0)
        {
            return new CoverageFinding(type, CoverageStatus.Missing, $"No {type} policy on file", null, null, null, null);
        }

        // Among in-force policies, the one that runs longest is the one that matters.
        var inForce = policies
            .Where(p => p.IsInForceOn(asOf))
            .OrderByDescending(p => p.EndDate)
            .ThenByDescending(p => p.CoverageAmount)
            .FirstOrDefault();

        if (inForce is null)
        {
            var future = policies.Where(p => p.EffectiveDate > asOf).OrderBy(p => p.EffectiveDate).FirstOrDefault();
            var lastEnded = policies.Where(p => p.EndDate <= asOf).OrderByDescending(p => p.EndDate).FirstOrDefault();

            if (lastEnded is null)
            {
                // Only future-dated policies: the collateral is uninsured today.
                return new CoverageFinding(type, CoverageStatus.Missing,
                    $"{type} policy {future!.PolicyNumber} is not effective until {future.EffectiveDate:yyyy-MM-dd}",
                    future.Id, null, null, null);
            }

            var daysLapsed = asOf.DayNumber - lastEnded.EndDate.DayNumber;
            var why = lastEnded.CancellationDate is { } c && c < lastEnded.ExpirationDate
                ? $"cancelled {c:yyyy-MM-dd}"
                : $"expired {lastEnded.ExpirationDate:yyyy-MM-dd}";
            return new CoverageFinding(type, CoverageStatus.Lapsed,
                $"{type} policy {lastEnded.PolicyNumber} {why} ({daysLapsed} days lapsed)",
                lastEnded.Id, lastEnded.EndDate, null, daysLapsed);
        }

        var daysLeft = inForce.EndDate.DayNumber - asOf.DayNumber;

        // A renewal that starts on or before the current term ends closes the gap.
        var renewed = policies.Any(p => p != inForce && p.EffectiveDate <= inForce.EndDate && p.EndDate > inForce.EndDate);

        var required = decimal.Round(loan.PrincipalBalance * rules.MinimumCoverageRatio, 2);
        if (inForce.CoverageAmount < required)
        {
            return new CoverageFinding(type, CoverageStatus.Underinsured,
                $"{type} coverage ${inForce.CoverageAmount:N0} is below required ${required:N0}",
                inForce.Id, inForce.EndDate, daysLeft, null);
        }

        if (!renewed && daysLeft <= rules.ExpiringSoonDays)
        {
            return new CoverageFinding(type, CoverageStatus.ExpiringSoon,
                $"{type} policy {inForce.PolicyNumber} ends in {daysLeft} days with no renewal on file",
                inForce.Id, inForce.EndDate, daysLeft, null);
        }

        return new CoverageFinding(type, CoverageStatus.Compliant,
            $"{type} policy {inForce.PolicyNumber} in force", inForce.Id, inForce.EndDate, daysLeft, null);
    }
}
