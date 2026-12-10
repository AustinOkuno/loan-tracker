namespace LoanTracker.Ingestion.Abstractions;

/// <summary>
/// Names of the canonical fields every lender file is mapped onto. Lender profiles map their own
/// column/element names to these. Error rows reference these names in <c>ImportError.Field</c>.
/// </summary>
public static class CanonicalField
{
    public const string LoanNumber = nameof(LoanNumber);
    public const string BorrowerName = nameof(BorrowerName);
    public const string PropertyStreet = nameof(PropertyStreet);
    public const string PropertyCity = nameof(PropertyCity);
    public const string PropertyState = nameof(PropertyState);
    public const string PropertyZip = nameof(PropertyZip);
    public const string LoanType = nameof(LoanType);
    public const string OriginalBalance = nameof(OriginalBalance);
    public const string PrincipalBalance = nameof(PrincipalBalance);
    public const string OriginationDate = nameof(OriginationDate);
    public const string MaturityDate = nameof(MaturityDate);
    public const string FloodZone = nameof(FloodZone);

    // Policy fields. Errors on policies are reported as "Policies[i].Field" (0-based i).
    public const string CoverageType = nameof(CoverageType);
    public const string Carrier = nameof(Carrier);
    public const string PolicyNumber = nameof(PolicyNumber);
    public const string CoverageAmount = nameof(CoverageAmount);
    public const string EffectiveDate = nameof(EffectiveDate);
    public const string ExpirationDate = nameof(ExpirationDate);
    public const string CancellationDate = nameof(CancellationDate);

    public static IReadOnlyList<string> LoanFields { get; } =
    [
        LoanNumber, BorrowerName, PropertyStreet, PropertyCity, PropertyState, PropertyZip,
        LoanType, OriginalBalance, PrincipalBalance, OriginationDate, MaturityDate, FloodZone,
    ];

    public static IReadOnlyList<string> PolicyFields { get; } =
    [
        CoverageType, Carrier, PolicyNumber, CoverageAmount, EffectiveDate, ExpirationDate, CancellationDate,
    ];
}
