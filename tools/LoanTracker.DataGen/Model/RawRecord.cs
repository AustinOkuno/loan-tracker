namespace LoanTracker.DataGen.Model;

using LoanTracker.Ingestion.Abstractions;

/// <summary>
/// One loan as the exact strings that will be written to the lender file. Formatting noise and
/// defects are applied at this level, so writers only lay strings out and never decide content.
/// Empty string means "blank / not sent".
/// </summary>
internal sealed class RawRecord
{
    public int RowNumber { get; init; }
    public string LoanNumber { get; set; } = "";
    public string BorrowerFirstName { get; set; } = "";
    public string BorrowerLastName { get; set; } = "";
    public string PropertyStreet { get; set; } = "";
    public string PropertyCity { get; set; } = "";
    public string PropertyState { get; set; } = "";
    public string PropertyZip { get; set; } = "";
    public string LoanType { get; set; } = "";
    public string OriginalBalance { get; set; } = "";
    public string PrincipalBalance { get; set; } = "";
    public string OriginationDate { get; set; } = "";
    public string MaturityDate { get; set; } = "";
    public string FloodZone { get; set; } = "";

    /// <summary>
    /// For fixed-slot layouts (ACB CSV) one entry per slot in slot order, possibly empty.
    /// For nested layouts (JSON/XML) only the policies present, in file order.
    /// </summary>
    public List<RawPolicy> Policies { get; } = [];

    /// <summary>Borrower name as a single-field lender sends it (first and last joined by one space).</summary>
    public string BorrowerName => (BorrowerFirstName.Length, BorrowerLastName.Length) switch
    {
        (0, _) => BorrowerLastName,
        (_, 0) => BorrowerFirstName,
        _ => BorrowerFirstName + " " + BorrowerLastName,
    };

    public string Get(string field) => field switch
    {
        CanonicalField.LoanNumber => LoanNumber,
        CanonicalField.BorrowerName => BorrowerName,
        CanonicalField.PropertyStreet => PropertyStreet,
        CanonicalField.PropertyCity => PropertyCity,
        CanonicalField.PropertyState => PropertyState,
        CanonicalField.PropertyZip => PropertyZip,
        CanonicalField.LoanType => LoanType,
        CanonicalField.OriginalBalance => OriginalBalance,
        CanonicalField.PrincipalBalance => PrincipalBalance,
        CanonicalField.OriginationDate => OriginationDate,
        CanonicalField.MaturityDate => MaturityDate,
        CanonicalField.FloodZone => FloodZone,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Not a canonical loan field."),
    };

    public void Set(string field, string value)
    {
        switch (field)
        {
            case CanonicalField.LoanNumber: LoanNumber = value; break;
            case CanonicalField.BorrowerName: BorrowerFirstName = value; BorrowerLastName = ""; break;
            case CanonicalField.PropertyStreet: PropertyStreet = value; break;
            case CanonicalField.PropertyCity: PropertyCity = value; break;
            case CanonicalField.PropertyState: PropertyState = value; break;
            case CanonicalField.PropertyZip: PropertyZip = value; break;
            case CanonicalField.LoanType: LoanType = value; break;
            case CanonicalField.OriginalBalance: OriginalBalance = value; break;
            case CanonicalField.PrincipalBalance: PrincipalBalance = value; break;
            case CanonicalField.OriginationDate: OriginationDate = value; break;
            case CanonicalField.MaturityDate: MaturityDate = value; break;
            case CanonicalField.FloodZone: FloodZone = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(field), field, "Not a canonical loan field.");
        }
    }
}

/// <summary>One policy as raw strings. All-empty means "no policy" (an empty CSV column group).</summary>
internal sealed class RawPolicy
{
    /// <summary>The lender's coverage type code. Implicit (column group) for fixed-slot layouts.</summary>
    public string CoverageType { get; set; } = "";
    public string Carrier { get; set; } = "";
    public string PolicyNumber { get; set; } = "";
    public string CoverageAmount { get; set; } = "";
    public string EffectiveDate { get; set; } = "";
    public string ExpirationDate { get; set; } = "";
    public string CancellationDate { get; set; } = "";

    public bool IsEmpty =>
        Carrier.Length == 0 && PolicyNumber.Length == 0 && CoverageAmount.Length == 0 &&
        EffectiveDate.Length == 0 && ExpirationDate.Length == 0 && CancellationDate.Length == 0;

    public string Get(string field) => field switch
    {
        CanonicalField.CoverageType => CoverageType,
        CanonicalField.Carrier => Carrier,
        CanonicalField.PolicyNumber => PolicyNumber,
        CanonicalField.CoverageAmount => CoverageAmount,
        CanonicalField.EffectiveDate => EffectiveDate,
        CanonicalField.ExpirationDate => ExpirationDate,
        CanonicalField.CancellationDate => CancellationDate,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Not a canonical policy field."),
    };

    public void Set(string field, string value)
    {
        switch (field)
        {
            case CanonicalField.CoverageType: CoverageType = value; break;
            case CanonicalField.Carrier: Carrier = value; break;
            case CanonicalField.PolicyNumber: PolicyNumber = value; break;
            case CanonicalField.CoverageAmount: CoverageAmount = value; break;
            case CanonicalField.EffectiveDate: EffectiveDate = value; break;
            case CanonicalField.ExpirationDate: ExpirationDate = value; break;
            case CanonicalField.CancellationDate: CancellationDate = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(field), field, "Not a canonical policy field.");
        }
    }
}
