namespace LoanTracker.DataGen.Generation;

using System.Globalization;
using LoanTracker.DataGen.Dialects;
using LoanTracker.DataGen.Model;
using LoanTracker.Domain.Entities;

/// <summary>
/// Turns a typed loan into the exact strings a lender would send. With <c>messy</c> on it adds noise
/// that the documented rules must still accept: padded text, lower-case states and codes,
/// "$1,234.50" amounts (CSV), ZIP+4, and unpadded M/d/yyyy dates (ACB).
/// </summary>
internal sealed class RecordFormatter
{
    private readonly LenderDialect _dialect;
    private readonly bool _messy;
    private readonly Random _formatRng;
    private readonly Random _noiseRng;

    public RecordFormatter(LenderDialect dialect, bool messy, int seed)
    {
        _dialect = dialect;
        _messy = messy;
        _formatRng = SeedStreams.Create(seed, dialect.Code, SeedStreams.Format);
        _noiseRng = SeedStreams.Create(seed, dialect.Code, SeedStreams.Noise);
    }

    public RawRecord Format(GeneratedLoan generated)
    {
        var loan = generated.Loan;
        var record = new RawRecord
        {
            RowNumber = generated.RowNumber,
            LoanNumber = loan.LoanNumber,
            BorrowerFirstName = Text(generated.FirstName),
            BorrowerLastName = Text(generated.LastName),
            PropertyStreet = Text(loan.PropertyStreet),
            PropertyCity = Text(loan.PropertyCity),
            PropertyState = State(loan.PropertyState),
            PropertyZip = Zip(loan.PropertyZip),
            LoanType = Code(_dialect.LoanTypeCode(loan.LoanType)),
            OriginalBalance = Amount(loan.OriginalBalance),
            PrincipalBalance = Amount(loan.PrincipalBalance),
            OriginationDate = Date(loan.OriginationDate),
            MaturityDate = Date(loan.MaturityDate),
            FloodZone = loan.FloodZone ?? "",
        };

        if (_dialect.FixedPolicySlots)
        {
            foreach (var slotType in _dialect.SupportedCoverageTypes)
            {
                var policy = loan.Policies.SingleOrDefault(p => p.CoverageType == slotType);
                record.Policies.Add(policy is null
                    ? new RawPolicy { CoverageType = _dialect.CoverageTypeCode(slotType, 0) }
                    : Policy(policy));
            }
        }
        else
        {
            foreach (var policy in loan.Policies.OrderBy(p => p.CoverageType).ThenBy(p => p.EffectiveDate))
            {
                record.Policies.Add(Policy(policy));
            }
        }

        return record;
    }

    private RawPolicy Policy(InsurancePolicy policy) => new()
    {
        CoverageType = Code(_dialect.CoverageTypeCode(policy.CoverageType, _formatRng.NextDouble())),
        Carrier = Text(policy.Carrier),
        PolicyNumber = policy.PolicyNumber,
        CoverageAmount = Amount(policy.CoverageAmount),
        EffectiveDate = Date(policy.EffectiveDate),
        ExpirationDate = Date(policy.ExpirationDate),
        CancellationDate = policy.CancellationDate is { } c ? Date(c) : "",
    };

    private bool Noise(double probability) => _messy && _noiseRng.NextDouble() < probability;

    private string Text(string value)
    {
        if (!Noise(0.12))
        {
            return value;
        }

        return _noiseRng.Next(3) switch
        {
            0 => " " + value,
            1 => value + "  ",
            _ => "  " + value + " ",
        };
    }

    private string State(string value) => Noise(0.3) ? value.ToLowerInvariant() : Noise(0.05) ? " " + value + " " : value;

    private string Zip(string zip) =>
        Noise(0.25) ? zip + "-" + _noiseRng.Next(0, 10_000).ToString("D4", CultureInfo.InvariantCulture) : zip;

    private string Code(string code) => Noise(0.15) ? code.ToLowerInvariant() : code;

    private string Amount(decimal amount)
    {
        var plain = LenderDialect.FormatAmount(amount);
        if (!_dialect.AmountsAreText || !_messy)
        {
            return plain;
        }

        var roll = _noiseRng.NextDouble();
        return roll switch
        {
            < 0.45 => "$" + amount.ToString("#,##0.00", CultureInfo.InvariantCulture),
            < 0.55 => amount.ToString("#,##0.00", CultureInfo.InvariantCulture),
            < 0.62 => " " + plain + " ",
            _ => plain,
        };
    }

    private string Date(DateOnly date) =>
        _dialect.MessyDateFormat is { } alt && Noise(0.3)
            ? date.ToString(alt, CultureInfo.InvariantCulture)
            : _dialect.FormatDate(date);
}
