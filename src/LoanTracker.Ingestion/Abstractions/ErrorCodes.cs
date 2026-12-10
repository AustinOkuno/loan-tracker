namespace LoanTracker.Ingestion.Abstractions;

/// <summary>Stable, machine-readable validation error codes. Documented in docs/DATA_FORMATS.md.</summary>
public static class ErrorCodes
{
    /// <summary>A required field is missing or blank.</summary>
    public const string Required = "REQUIRED";
    /// <summary>A date could not be parsed with any of the lender's date formats.</summary>
    public const string InvalidDate = "INVALID_DATE";
    /// <summary>A money amount could not be parsed.</summary>
    public const string InvalidAmount = "INVALID_AMOUNT";
    /// <summary>A money amount is negative (or zero where a positive amount is required).</summary>
    public const string NonPositiveAmount = "NON_POSITIVE_AMOUNT";
    /// <summary>Not a two-letter USPS state/territory code.</summary>
    public const string InvalidState = "INVALID_STATE";
    /// <summary>Not a 5-digit ZIP or ZIP+4.</summary>
    public const string InvalidZip = "INVALID_ZIP";
    /// <summary>A coded value (loan type, coverage type, flood zone) is not recognized.</summary>
    public const string UnknownCode = "UNKNOWN_CODE";
    /// <summary>Dates are out of order (maturity before origination, expiration before effective, ...).</summary>
    public const string DateOrder = "DATE_ORDER";
    /// <summary>Principal balance exceeds the original balance on a non-revolving loan.</summary>
    public const string BalanceExceedsOriginal = "BALANCE_EXCEEDS_ORIGINAL";
    /// <summary>The same loan number appears more than once in one file; later occurrences are rejected.</summary>
    public const string DuplicateLoan = "DUPLICATE_LOAN";
    /// <summary>Some but not all required fields of a policy were provided.</summary>
    public const string PolicyIncomplete = "POLICY_INCOMPLETE";
    /// <summary>A date lies implausibly far in the future (e.g. origination after the file date).</summary>
    public const string FutureDate = "FUTURE_DATE";
    /// <summary>The record itself is structurally broken (wrong column count, malformed element).</summary>
    public const string MalformedRecord = "MALFORMED_RECORD";
    /// <summary>A text value is longer than the database column allows.</summary>
    public const string TooLong = "TOO_LONG";
}
