namespace LoanTracker.Infrastructure.Persistence;

/// <summary>Column sizes, mirroring the canonical model limits in docs/DATA_FORMATS.md.</summary>
public static class ColumnLengths
{
    public const int LenderCode = 10;
    public const int LenderName = 200;

    public const int LoanNumber = 30;
    public const int BorrowerName = 200;
    public const int PropertyStreet = 200;
    public const int PropertyCity = 100;
    public const int PropertyState = 2;
    public const int PropertyZip = 10;
    public const int FloodZone = 4;
    public const int CoverageReason = 500;

    public const int Carrier = 100;
    public const int PolicyNumber = 50;

    public const int FileName = 260;
    public const int Sha256Hex = 64;
    public const int FailureReason = 2000;

    // Import errors describe *invalid* input, so their columns are wider than the canonical limits
    // (a TOO_LONG loan number must still be storable) and values are truncated on write.
    public const int ErrorLoanNumber = 100;
    public const int ErrorField = 100;
    public const int ErrorCode = 50;
    public const int ErrorMessage = 1000;
    public const int ErrorRawValue = 500;

    /// <summary>numeric(14,2): up to 999,999,999,999.99, plenty for any single loan or policy.</summary>
    public const string Money = "numeric(14,2)";
}
