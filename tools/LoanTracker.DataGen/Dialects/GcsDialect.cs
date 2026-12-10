namespace LoanTracker.DataGen.Dialects;

using System.Globalization;
using LoanTracker.DataGen.Writers;
using LoanTracker.Domain.Entities;

/// <summary>Gulf Coast Savings: namespaced XML, yyyyMMdd dates, single-letter codes in attributes.</summary>
internal sealed class GcsDialect : LenderDialect
{
    private static readonly Dictionary<string, LoanType> LoanTypes = CaseInsensitive(
        ("C", LoanType.Conventional), ("F", LoanType.Fha), ("V", LoanType.Va),
        ("U", LoanType.Usda), ("H", LoanType.Heloc), ("J", LoanType.Jumbo));

    private static readonly Dictionary<string, CoverageType> CoverageTypes = CaseInsensitive(
        ("HZ", CoverageType.Hazard), ("FL", CoverageType.Flood), ("WN", CoverageType.Wind));

    public override string Code => "GCS";
    public override string Name => "Gulf Coast Savings";
    public override FileFormat Format => FileFormat.Xml;
    public override IReadOnlyList<string> DateFormats { get; } = ["yyyyMMdd"];
    public override IReadOnlyDictionary<string, LoanType> LoanTypeCodes => LoanTypes;
    public override IReadOnlyDictionary<string, CoverageType> CoverageTypeCodes => CoverageTypes;
    public override bool FixedPolicySlots => false;
    public override IReadOnlyList<CoverageType> SupportedCoverageTypes { get; } = [CoverageType.Hazard, CoverageType.Flood, CoverageType.Wind];
    public override IReadOnlyList<string> UnknownLoanTypeCodes { get; } = ["R", "X", "CV", "A"];
    public override IReadOnlyList<string> UnknownCoverageTypeCodes { get; } = ["EQ", "LB", "HO", "XX"];

    public override string FileName(DateOnly asOf) => $"GCS_PORTFOLIO_{asOf:yyyyMMdd}.xml";

    public override string LoanNumber(int sequence, DateOnly originationDate) => $"GCS-{1_000_000 + sequence}";

    public override string LoanTypeCode(LoanType type) => type switch
    {
        LoanType.Conventional => "C",
        LoanType.Fha => "F",
        LoanType.Va => "V",
        LoanType.Usda => "U",
        LoanType.Heloc => "H",
        LoanType.Jumbo => "J",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    public override string CoverageTypeCode(CoverageType type, double variant) => type switch
    {
        CoverageType.Hazard => "HZ",
        CoverageType.Flood => "FL",
        CoverageType.Wind => "WN",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    public override string FormatDateParts(int year, int month, int day) =>
        string.Create(CultureInfo.InvariantCulture, $"{year:D4}{month:D2}{day:D2}");

    public override ILoanFileWriter CreateWriter(Stream stream, DateOnly asOf) => new GcsXmlWriter(stream, asOf);
}
