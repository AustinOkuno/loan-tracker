namespace LoanTracker.Ingestion.Validation;

/// <summary>
/// Maximum text lengths of canonical fields (docs/DATA_FORMATS.md). Longer values are rejected with
/// <c>TOO_LONG</c>; persistence should size its columns from these constants.
/// </summary>
public static class FieldLimits
{
    public const int LoanNumber = 30;
    public const int BorrowerName = 200;
    public const int PropertyStreet = 200;
    public const int PropertyCity = 100;
    public const int FloodZone = 4;
    public const int Carrier = 100;
    public const int PolicyNumber = 50;

    /// <summary>Raw values echoed in error reports are cut to this length.</summary>
    public const int RawValue = 200;
}
