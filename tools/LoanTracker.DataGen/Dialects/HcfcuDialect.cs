namespace LoanTracker.DataGen.Dialects;

using System.Globalization;
using LoanTracker.DataGen.Writers;
using LoanTracker.Domain.Entities;

/// <summary>Hill Country Federal Credit Union: nested JSON, ISO dates, split borrower name.</summary>
internal sealed class HcfcuDialect : LenderDialect
{
    private static readonly Dictionary<string, LoanType> LoanTypes = CaseInsensitive(
        ("Conventional", LoanType.Conventional), ("FHA", LoanType.Fha), ("VA", LoanType.Va),
        ("USDA", LoanType.Usda), ("HELOC", LoanType.Heloc), ("Jumbo", LoanType.Jumbo));

    private static readonly Dictionary<string, CoverageType> CoverageTypes = CaseInsensitive(
        ("HOMEOWNERS", CoverageType.Hazard), ("DWELLING_FIRE", CoverageType.Hazard),
        ("FLOOD", CoverageType.Flood), ("WINDSTORM", CoverageType.Wind));

    public override string Code => "HCFCU";
    public override string Name => "Hill Country Federal Credit Union";
    public override FileFormat Format => FileFormat.Json;
    public override IReadOnlyList<string> DateFormats { get; } = ["yyyy-MM-dd"];
    public override IReadOnlyDictionary<string, LoanType> LoanTypeCodes => LoanTypes;
    public override IReadOnlyDictionary<string, CoverageType> CoverageTypeCodes => CoverageTypes;
    public override bool FixedPolicySlots => false;
    public override IReadOnlyList<CoverageType> SupportedCoverageTypes { get; } = [CoverageType.Hazard, CoverageType.Flood, CoverageType.Wind];
    public override IReadOnlyList<string> UnknownLoanTypeCodes { get; } = ["ARM", "Conventional30", "Reverse", "Construction"];
    public override IReadOnlyList<string> UnknownCoverageTypeCodes { get; } = ["EARTHQUAKE", "UMBRELLA", "HO-6", "LIABILITY"];

    public override string FileName(DateOnly asOf) => $"HCFCU_loans_{asOf:yyyy-MM-dd}.json";

    public override string LoanNumber(int sequence, DateOnly originationDate) =>
        string.Create(CultureInfo.InvariantCulture, $"HC-{originationDate.Year}-{sequence:D6}");

    public override string LoanTypeCode(LoanType type) => type switch
    {
        LoanType.Conventional => "Conventional",
        LoanType.Fha => "FHA",
        LoanType.Va => "VA",
        LoanType.Usda => "USDA",
        LoanType.Heloc => "HELOC",
        LoanType.Jumbo => "Jumbo",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    // Older HCFCU policies on rentals/vacant homes are dwelling-fire forms; both mean hazard.
    public override string CoverageTypeCode(CoverageType type, double variant) => type switch
    {
        CoverageType.Hazard => variant < 0.15 ? "DWELLING_FIRE" : "HOMEOWNERS",
        CoverageType.Flood => "FLOOD",
        CoverageType.Wind => "WINDSTORM",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    public override string FormatDateParts(int year, int month, int day) =>
        string.Create(CultureInfo.InvariantCulture, $"{year:D4}-{month:D2}-{day:D2}");

    public override ILoanFileWriter CreateWriter(Stream stream, DateOnly asOf) => new HcfcuJsonWriter(stream, asOf);
}
