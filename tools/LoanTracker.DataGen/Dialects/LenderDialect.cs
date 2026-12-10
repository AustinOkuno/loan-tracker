namespace LoanTracker.DataGen.Dialects;

using System.Globalization;
using LoanTracker.DataGen.Writers;
using LoanTracker.Domain.Entities;

/// <summary>
/// How one lender spells things: file name, loan number shape, date format, code vocabularies and
/// what its layout can carry. Pure data plus a writer factory; documented in docs/DATA_FORMATS.md.
/// </summary>
internal abstract class LenderDialect
{
    public static IReadOnlyList<LenderDialect> All { get; } = [new AcbDialect(), new HcfcuDialect(), new GcsDialect()];

    public abstract string Code { get; }
    public abstract string Name { get; }
    public abstract FileFormat Format { get; }

    /// <summary>Accepted date formats; the first one is what clean rows use.</summary>
    public abstract IReadOnlyList<string> DateFormats { get; }

    /// <summary>Lender code → canonical loan type. Lookups are case-insensitive.</summary>
    public abstract IReadOnlyDictionary<string, LoanType> LoanTypeCodes { get; }

    /// <summary>Lender code → canonical coverage type. Case-insensitive.</summary>
    public abstract IReadOnlyDictionary<string, CoverageType> CoverageTypeCodes { get; }

    /// <summary>
    /// True when policies live in fixed column groups (one per coverage type, CSV). Such layouts cannot
    /// carry two policies of the same type (no renewals or history) and have no coverage type field.
    /// </summary>
    public abstract bool FixedPolicySlots { get; }

    /// <summary>Coverage types in slot order for fixed-slot layouts, or the types the layout can carry.</summary>
    public abstract IReadOnlyList<CoverageType> SupportedCoverageTypes { get; }

    /// <summary>Whether amounts are free text (CSV) and may be sent as "$1,234.50" when messy.</summary>
    public virtual bool AmountsAreText => false;

    /// <summary>Alternate date format a messy file may use (still accepted).</summary>
    public virtual string? MessyDateFormat => null;

    /// <summary>Loan type codes that are plausible typos/unsupported products for this lender.</summary>
    public abstract IReadOnlyList<string> UnknownLoanTypeCodes { get; }

    /// <summary>Unsupported coverage type codes (empty when the layout has no coverage type field).</summary>
    public abstract IReadOnlyList<string> UnknownCoverageTypeCodes { get; }

    public bool HasCoverageTypeField => !FixedPolicySlots;

    public abstract string FileName(DateOnly asOf);

    public abstract string LoanNumber(int sequence, DateOnly originationDate);

    public abstract string LoanTypeCode(LoanType type);

    /// <summary>The code for a coverage type; <paramref name="variant"/> in [0,1) picks among synonyms.</summary>
    public abstract string CoverageTypeCode(CoverageType type, double variant);

    public string FormatDate(DateOnly date) => date.ToString(DateFormats[0], CultureInfo.InvariantCulture);

    /// <summary>Lays out raw year/month/day numbers in this lender's date shape, valid or not.</summary>
    public abstract string FormatDateParts(int year, int month, int day);

    public static string FormatAmount(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    public abstract ILoanFileWriter CreateWriter(Stream stream, DateOnly asOf);

    public static LenderDialect For(string code) =>
        All.FirstOrDefault(d => string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"Unknown lender '{code}'. Expected one of: {string.Join(", ", All.Select(d => d.Code))}.", nameof(code));

    protected static Dictionary<string, TValue> CaseInsensitive<TValue>(params (string Key, TValue Value)[] pairs) =>
        pairs.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
}
