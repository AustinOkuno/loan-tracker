namespace LoanTracker.DataGen.Dialects;

using System.Globalization;
using LoanTracker.DataGen.Writers;
using LoanTracker.Domain.Entities;

/// <summary>Alamo Community Bank: flat CSV, MM/dd/yyyy, hazard and flood column groups.</summary>
internal sealed class AcbDialect : LenderDialect
{
    private static readonly Dictionary<string, LoanType> LoanTypes = CaseInsensitive(
        ("CONV", LoanType.Conventional), ("FHA", LoanType.Fha), ("VA", LoanType.Va),
        ("USDA", LoanType.Usda), ("HELOC", LoanType.Heloc), ("JUMBO", LoanType.Jumbo));

    private static readonly Dictionary<string, CoverageType> CoverageTypes = CaseInsensitive(
        ("HAZ", CoverageType.Hazard), ("FLD", CoverageType.Flood));

    public override string Code => "ACB";
    public override string Name => "Alamo Community Bank";
    public override FileFormat Format => FileFormat.Csv;
    public override IReadOnlyList<string> DateFormats { get; } = ["MM/dd/yyyy", "M/d/yyyy"];
    public override IReadOnlyDictionary<string, LoanType> LoanTypeCodes => LoanTypes;
    public override IReadOnlyDictionary<string, CoverageType> CoverageTypeCodes => CoverageTypes;
    public override bool FixedPolicySlots => true;
    public override IReadOnlyList<CoverageType> SupportedCoverageTypes { get; } = [CoverageType.Hazard, CoverageType.Flood];
    public override bool AmountsAreText => true;
    public override string? MessyDateFormat => "M/d/yyyy";
    public override IReadOnlyList<string> UnknownLoanTypeCodes { get; } = ["ARM", "CONV30", "CNV", "REVERSE"];
    public override IReadOnlyList<string> UnknownCoverageTypeCodes { get; } = [];

    public override string FileName(DateOnly asOf) => $"ACB_portfolio_{asOf:yyyyMMdd}.csv";

    public override string LoanNumber(int sequence, DateOnly originationDate) => $"ACB-{sequence:D7}";

    public override string LoanTypeCode(LoanType type) => type switch
    {
        LoanType.Conventional => "CONV",
        LoanType.Fha => "FHA",
        LoanType.Va => "VA",
        LoanType.Usda => "USDA",
        LoanType.Heloc => "HELOC",
        LoanType.Jumbo => "JUMBO",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    public override string CoverageTypeCode(CoverageType type, double variant) => type switch
    {
        CoverageType.Hazard => "HAZ",
        CoverageType.Flood => "FLD",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "ACB files carry hazard and flood only."),
    };

    public override string FormatDateParts(int year, int month, int day) =>
        string.Create(CultureInfo.InvariantCulture, $"{month:D2}/{day:D2}/{year:D4}");

    public override ILoanFileWriter CreateWriter(Stream stream, DateOnly asOf) => new AcbCsvWriter(stream);
}
