namespace LoanTracker.IntegrationTests.Infrastructure;

using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;

/// <summary>Builders for fictional records the fake reader yields.</summary>
public static class TestData
{
    public static DateOnly D(int year, int month, int day) => new(year, month, day);

    public static RecordResult Valid(int row, LoanRecord record) => RecordResult.Valid(row, record);

    public static RecordResult Invalid(int row, string? loanNumber, params (string Field, string Code)[] errors)
        => RecordResult.Invalid(row, errors
            .Select(e => new RecordError(row, loanNumber, e.Field, e.Code, $"{e.Field} is invalid ({e.Code})", "bad"))
            .ToList());

    public static LoanRecord Loan(
        string loanNumber,
        string borrower = "Maria Garza",
        decimal principal = 200_000m,
        string? floodZone = "X",
        params PolicyRecord[] policies) => new()
        {
            LoanNumber = loanNumber,
            BorrowerName = borrower,
            PropertyStreet = "1420 W Commerce St",
            PropertyCity = "San Antonio",
            PropertyState = "TX",
            PropertyZip = "78207",
            LoanType = LoanType.Conventional,
            OriginalBalance = principal + 50_000m,
            PrincipalBalance = principal,
            OriginationDate = D(2019, 3, 15),
            MaturityDate = D(2049, 4, 1),
            FloodZone = floodZone,
            Policies = policies,
        };

    public static PolicyRecord Hazard(DateOnly effective, DateOnly expiration, decimal amount = 250_000m, string number = "HO-1", DateOnly? cancelled = null)
        => Policy(CoverageType.Hazard, effective, expiration, amount, number, cancelled);

    public static PolicyRecord Flood(DateOnly effective, DateOnly expiration, decimal amount = 250_000m, string number = "FL-1", DateOnly? cancelled = null)
        => Policy(CoverageType.Flood, effective, expiration, amount, number, cancelled);

    private static PolicyRecord Policy(CoverageType type, DateOnly effective, DateOnly expiration, decimal amount, string number, DateOnly? cancelled) => new()
    {
        CoverageType = type,
        Carrier = "Lone Star Mutual",
        PolicyNumber = number,
        CoverageAmount = amount,
        EffectiveDate = effective,
        ExpirationDate = expiration,
        CancellationDate = cancelled,
    };
}
