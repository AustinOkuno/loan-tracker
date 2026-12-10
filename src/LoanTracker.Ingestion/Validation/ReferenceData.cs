namespace LoanTracker.Ingestion.Validation;

using System.Collections.Frozen;

/// <summary>Code lists used by validation. Lookups are case-insensitive and return the canonical (upper-case) code.</summary>
internal static class ReferenceData
{
    /// <summary>USPS codes: 50 states, DC, and the inhabited territories / freely associated states.</summary>
    public static FrozenDictionary<string, string> UspsStates { get; } = ToCanonicalLookup(
    [
        "AL", "AK", "AZ", "AR", "CA", "CO", "CT", "DE", "FL", "GA", "HI", "ID", "IL", "IN", "IA", "KS", "KY",
        "LA", "ME", "MD", "MA", "MI", "MN", "MS", "MO", "MT", "NE", "NV", "NH", "NJ", "NM", "NY", "NC", "ND",
        "OH", "OK", "OR", "PA", "RI", "SC", "SD", "TN", "TX", "UT", "VT", "VA", "WA", "WV", "WI", "WY",
        "DC", "PR", "VI", "GU", "AS", "MP", "FM", "MH", "PW",
    ]);

    /// <summary>FEMA flood hazard zones accepted on a loan (docs/DATA_FORMATS.md).</summary>
    public static FrozenDictionary<string, string> FemaFloodZones { get; } = ToCanonicalLookup(
        ["A", "AE", "AH", "AO", "AR", "A99", "V", "VE", "X", "B", "C", "D"]);

    private static FrozenDictionary<string, string> ToCanonicalLookup(string[] codes) =>
        codes.ToFrozenDictionary(c => c, c => c, StringComparer.OrdinalIgnoreCase);
}
