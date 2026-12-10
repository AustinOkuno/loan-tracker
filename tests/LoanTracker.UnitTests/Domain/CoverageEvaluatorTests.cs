using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;

namespace LoanTracker.UnitTests.Domain;

public class CoverageEvaluatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);
    private static long _nextPolicyId = 1;

    private static Loan NewLoan(string? floodZone = "X", decimal principal = 200_000m) => new()
    {
        LoanNumber = "L-1",
        BorrowerName = "Test Borrower",
        PropertyStreet = "100 Main St",
        PropertyCity = "San Antonio",
        PropertyState = "TX",
        PropertyZip = "78205",
        LoanType = LoanType.Conventional,
        OriginalBalance = principal,
        PrincipalBalance = principal,
        OriginationDate = new DateOnly(2020, 1, 1),
        MaturityDate = new DateOnly(2050, 1, 1),
        FloodZone = floodZone,
    };

    private static InsurancePolicy Policy(
        CoverageType type, DateOnly effective, DateOnly expiration, decimal amount = 250_000m, DateOnly? cancelled = null) => new()
        {
            Id = _nextPolicyId++,
            CoverageType = type,
            Carrier = "Acme Mutual",
            PolicyNumber = $"P-{_nextPolicyId}",
            CoverageAmount = amount,
            EffectiveDate = effective,
            ExpirationDate = expiration,
            CancellationDate = cancelled,
        };

    [Theory]
    [InlineData("A", true)]
    [InlineData("AE", true)]
    [InlineData(" ve ", true)]
    [InlineData("V", true)]
    [InlineData("X", false)]
    [InlineData("B", false)]
    [InlineData("C", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void RequiresFlood_OnlyForSpecialFloodHazardAreas(string? zone, bool expected) =>
        Assert.Equal(expected, CoverageEvaluator.RequiresFlood(zone));

    [Fact]
    public void ActiveHazardPolicy_OutsideFloodZone_IsCompliant()
    {
        var loan = NewLoan();
        loan.Policies.Add(Policy(CoverageType.Hazard, Today.AddDays(-100), Today.AddDays(265)));

        var result = CoverageEvaluator.Evaluate(loan, Today);

        Assert.Equal(CoverageStatus.Compliant, result.Status);
        Assert.Equal(LpiStage.None, result.LpiStage);
        Assert.False(result.NeedsAttention);
        var finding = Assert.Single(result.Findings);
        Assert.Equal(265, finding.DaysUntilExpiration);
    }

    [Fact]
    public void NoPolicies_IsMissing_AndGoesToForcePlaceReview()
    {
        var result = CoverageEvaluator.Evaluate(NewLoan(), Today);

        Assert.Equal(CoverageStatus.Missing, result.Status);
        Assert.Equal(LpiStage.ForcePlace, result.LpiStage);
    }

    [Fact]
    public void FloodZoneLoan_WithoutFloodPolicy_IsMissing()
    {
        var loan = NewLoan(floodZone: "AE");
        loan.Policies.Add(Policy(CoverageType.Hazard, Today.AddDays(-10), Today.AddDays(355)));

        var result = CoverageEvaluator.Evaluate(loan, Today);

        Assert.Equal(CoverageStatus.Missing, result.Status);
        Assert.Equal(2, result.Findings.Count);
        Assert.Contains(result.Findings, f => f.CoverageType == CoverageType.Flood && f.Status == CoverageStatus.Missing);
    }

    [Theory]
    [InlineData(1, LpiStage.FirstNotice)]
    [InlineData(29, LpiStage.FirstNotice)]
    [InlineData(30, LpiStage.SecondNotice)]
    [InlineData(44, LpiStage.SecondNotice)]
    [InlineData(45, LpiStage.ForcePlace)]
    [InlineData(400, LpiStage.ForcePlace)]
    public void ExpiredPolicy_IsLapsed_WithStageByDaysLapsed(int daysLapsed, LpiStage expectedStage)
    {
        var loan = NewLoan();
        var expiration = Today.AddDays(-daysLapsed);
        loan.Policies.Add(Policy(CoverageType.Hazard, expiration.AddYears(-1), expiration));

        var result = CoverageEvaluator.Evaluate(loan, Today);

        Assert.Equal(CoverageStatus.Lapsed, result.Status);
        Assert.Equal(expectedStage, result.LpiStage);
        Assert.Equal(daysLapsed, result.Findings[0].DaysLapsed);
    }

    [Fact]
    public void ExpirationDate_IsExclusive()
    {
        var loan = NewLoan();
        loan.Policies.Add(Policy(CoverageType.Hazard, Today.AddYears(-1), Today));

        var result = CoverageEvaluator.Evaluate(loan, Today);

        Assert.Equal(CoverageStatus.Lapsed, result.Status);
        Assert.Equal(0, result.Findings[0].DaysLapsed);
        Assert.Equal(LpiStage.FirstNotice, result.LpiStage);
    }

    [Fact]
    public void CancelledPolicy_LapsesOnCancellationDate()
    {
        var loan = NewLoan();
        loan.Policies.Add(Policy(CoverageType.Hazard, Today.AddDays(-200), Today.AddDays(165), cancelled: Today.AddDays(-31)));

        var result = CoverageEvaluator.Evaluate(loan, Today);

        Assert.Equal(CoverageStatus.Lapsed, result.Status);
        Assert.Equal(LpiStage.SecondNotice, result.LpiStage);
        Assert.Contains("cancelled", result.Findings[0].Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(30)]
    public void PolicyEndingWithinWindow_WithoutRenewal_IsExpiringSoon(int daysLeft)
    {
        var loan = NewLoan();
        loan.Policies.Add(Policy(CoverageType.Hazard, Today.AddYears(-1), Today.AddDays(daysLeft == 0 ? 1 : daysLeft)));

        var result = CoverageEvaluator.Evaluate(loan, Today);

        Assert.Equal(CoverageStatus.ExpiringSoon, result.Status);
        Assert.Equal(LpiStage.None, result.LpiStage);
    }

    [Fact]
    public void PolicyEndingAfterWindow_IsCompliant()
    {
        var loan = NewLoan();
        loan.Policies.Add(Policy(CoverageType.Hazard, Today.AddYears(-1), Today.AddDays(31)));

        Assert.Equal(CoverageStatus.Compliant, CoverageEvaluator.Evaluate(loan, Today).Status);
    }

    [Fact]
    public void ExpiringPolicy_WithRenewalOnFile_IsCompliant()
    {
        var loan = NewLoan();
        var end = Today.AddDays(10);
        loan.Policies.Add(Policy(CoverageType.Hazard, end.AddYears(-1), end));
        loan.Policies.Add(Policy(CoverageType.Hazard, end, end.AddYears(1)));

        Assert.Equal(CoverageStatus.Compliant, CoverageEvaluator.Evaluate(loan, Today).Status);
    }

    [Fact]
    public void RenewalStartingAfterGap_DoesNotCountAsRenewal()
    {
        var loan = NewLoan();
        var end = Today.AddDays(10);
        loan.Policies.Add(Policy(CoverageType.Hazard, end.AddYears(-1), end));
        loan.Policies.Add(Policy(CoverageType.Hazard, end.AddDays(5), end.AddYears(1)));

        Assert.Equal(CoverageStatus.ExpiringSoon, CoverageEvaluator.Evaluate(loan, Today).Status);
    }

    [Fact]
    public void OnlyFutureDatedPolicy_IsMissingToday()
    {
        var loan = NewLoan();
        loan.Policies.Add(Policy(CoverageType.Hazard, Today.AddDays(3), Today.AddYears(1)));

        var result = CoverageEvaluator.Evaluate(loan, Today);

        Assert.Equal(CoverageStatus.Missing, result.Status);
        Assert.Contains("not effective until", result.Findings[0].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void CoverageBelowPrincipal_IsUnderinsured()
    {
        var loan = NewLoan(principal: 300_000m);
        loan.Policies.Add(Policy(CoverageType.Hazard, Today.AddDays(-1), Today.AddDays(364), amount: 299_999.99m));

        var result = CoverageEvaluator.Evaluate(loan, Today);

        Assert.Equal(CoverageStatus.Underinsured, result.Status);
        Assert.Equal(LpiStage.None, result.LpiStage);
    }

    [Fact]
    public void CoverageRatio_IsConfigurable()
    {
        var loan = NewLoan(principal: 300_000m);
        loan.Policies.Add(Policy(CoverageType.Hazard, Today.AddDays(-1), Today.AddDays(364), amount: 240_000m));

        var rules = CoverageRules.Default with { MinimumCoverageRatio = 0.8m };

        Assert.Equal(CoverageStatus.Compliant, CoverageEvaluator.Evaluate(loan, Today, rules).Status);
    }

    [Fact]
    public void OverallStatus_IsWorstFinding()
    {
        var loan = NewLoan(floodZone: "VE");
        loan.Policies.Add(Policy(CoverageType.Hazard, Today.AddDays(-1), Today.AddDays(10)));
        loan.Policies.Add(Policy(CoverageType.Flood, Today.AddYears(-1).AddDays(-60), Today.AddDays(-60)));

        var result = CoverageEvaluator.Evaluate(loan, Today);

        Assert.Equal(CoverageStatus.Lapsed, result.Status);
        Assert.Equal(LpiStage.ForcePlace, result.LpiStage);
    }

    [Fact]
    public void WindPolicies_DoNotSatisfyHazardRequirement()
    {
        var loan = NewLoan();
        loan.Policies.Add(Policy(CoverageType.Wind, Today.AddDays(-1), Today.AddDays(364)));

        Assert.Equal(CoverageStatus.Missing, CoverageEvaluator.Evaluate(loan, Today).Status);
    }

    [Fact]
    public void Apply_StoresDenormalizedFields()
    {
        var loan = NewLoan(floodZone: "AE");
        loan.Policies.Add(Policy(CoverageType.Hazard, Today.AddDays(-1), Today.AddDays(20)));
        loan.Policies.Add(Policy(CoverageType.Flood, Today.AddYears(-1).AddDays(-12), Today.AddDays(-12)));

        CoverageEvaluator.Apply(loan, Today);

        Assert.Equal(CoverageStatus.Lapsed, loan.CoverageStatus);
        Assert.Equal(LpiStage.FirstNotice, loan.LpiStage);
        Assert.Equal(Today, loan.CoverageEvaluatedOn);
        Assert.Equal(Today.AddDays(20), loan.CoverageEndsOn);
        Assert.Equal(Today.AddDays(-12), loan.LapsedSince);
        Assert.StartsWith("Flood policy", loan.CoverageReason, StringComparison.Ordinal);
    }
}
