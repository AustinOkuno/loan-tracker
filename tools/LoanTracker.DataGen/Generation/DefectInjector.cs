namespace LoanTracker.DataGen.Generation;

using System.Globalization;
using LoanTracker.DataGen.Dialects;
using LoanTracker.DataGen.Model;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;

/// <summary>
/// Breaks exactly <c>round(rows × errorRate)</c> rows, one defect each, chosen by streaming selection
/// sampling (no lookahead, exact count). Every mutation is designed to trip exactly one documented rule,
/// so the truth manifest is exact rather than approximate:
/// <list type="bullet">
/// <item>Dependent checks are avoided: an unparseable date cannot also be out of order; a FUTURE_DATE
/// origination moves maturity along with it; NON_POSITIVE_AMOUNT never touches OriginalBalance (that
/// would also make the principal exceed it).</item>
/// <item>DUPLICATE_LOAN copies the loan number of an earlier row that has no defect.</item>
/// <item>Policy defects only target policy i when every earlier policy slot is filled, so
/// <c>Policies[i]</c> means the same thing whether a reader numbers slots or only present policies.</item>
/// </list>
/// </summary>
internal sealed class DefectInjector
{
    /// <summary>Codes the injector produces. MALFORMED_RECORD is structural and out of scope.</summary>
    public static IReadOnlyList<string> SupportedCodes { get; } =
    [
        ErrorCodes.Required, ErrorCodes.InvalidDate, ErrorCodes.InvalidAmount, ErrorCodes.NonPositiveAmount,
        ErrorCodes.InvalidState, ErrorCodes.InvalidZip, ErrorCodes.UnknownCode, ErrorCodes.DateOrder,
        ErrorCodes.BalanceExceedsOriginal, ErrorCodes.DuplicateLoan, ErrorCodes.PolicyIncomplete,
        ErrorCodes.FutureDate, ErrorCodes.TooLong,
    ];

    public const int MaxLoanNumberLength = 30;
    public const int MaxBorrowerNameLength = 200;
    public const int MaxStreetLength = 200;
    public const int MaxCityLength = 100;
    public const int MaxCarrierLength = 100;
    public const int MaxPolicyNumberLength = 50;

    private const int DuplicatePoolSize = 4_096;

    private static readonly string[] RequiredTargets =
    [
        CanonicalField.BorrowerName, CanonicalField.PropertyStreet, CanonicalField.PropertyCity, CanonicalField.PropertyState,
        CanonicalField.PropertyZip, CanonicalField.LoanType, CanonicalField.PrincipalBalance, CanonicalField.MaturityDate,
    ];

    private static readonly string[] InvalidStates = ["TZ", "XX", "TE", "TT", "QQ"];
    private static readonly string[] UnknownFloodZones = ["X500", "A12", "ZZ", "UNK", "AV"];

    private readonly LenderDialect _dialect;
    private readonly DateOnly _asOf;
    private readonly Random _rng;
    private readonly (int Row, string LoanNumber)[] _cleanPool = new (int, string)[DuplicatePoolSize];
    private int _cleanPoolCount;
    private int _rowsLeft;
    private int _defectsLeft;

    public DefectInjector(LenderDialect dialect, DateOnly asOf, int totalRows, double errorRate, int seed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(totalRows);
        if (errorRate is < 0 or > 1 || double.IsNaN(errorRate))
        {
            throw new ArgumentOutOfRangeException(nameof(errorRate), errorRate, "Error rate must be between 0 and 1.");
        }

        _dialect = dialect;
        _asOf = asOf;
        _rng = SeedStreams.Create(seed, dialect.Code, SeedStreams.Defects);
        _rowsLeft = totalRows;
        _defectsLeft = (int)Math.Round(totalRows * errorRate, MidpointRounding.AwayFromZero);
    }

    public static int ExpectedDefects(int rows, double errorRate) => (int)Math.Round(rows * errorRate, MidpointRounding.AwayFromZero);

    /// <summary>Decides whether this row gets a defect and, if so, mutates <paramref name="record"/>.</summary>
    public InjectedDefect? Process(GeneratedLoan loan, RawRecord record)
    {
        if (_rowsLeft <= 0)
        {
            throw new InvalidOperationException("More rows processed than the injector was sized for.");
        }

        // Selection sampling (Knuth, Algorithm S): exact count, uniform, single pass.
        var inject = _rng.NextDouble() * _rowsLeft < _defectsLeft;
        _rowsLeft--;
        if (!inject)
        {
            RememberClean(record);
            return null;
        }

        _defectsLeft--;
        return Inject(loan, record);
    }

    private void RememberClean(RawRecord record)
    {
        var slot = _cleanPoolCount < DuplicatePoolSize ? _cleanPoolCount : _rng.Next(DuplicatePoolSize);
        _cleanPool[slot] = (record.RowNumber, record.LoanNumber);
        _cleanPoolCount++;
    }

    private InjectedDefect Inject(GeneratedLoan loan, RawRecord record)
    {
        var policyTargets = PolicyTargets(record);
        var codes = SupportedCodes.Where(code => code switch
        {
            ErrorCodes.DuplicateLoan => _cleanPoolCount > 0,
            ErrorCodes.BalanceExceedsOriginal => loan.Loan.LoanType != LoanType.Heloc,
            ErrorCodes.PolicyIncomplete => policyTargets.Count > 0,
            _ => true,
        }).ToList();

        var code = codes[_rng.Next(codes.Count)];
        var (field, value, duplicateOf) = code switch
        {
            ErrorCodes.Required => Required(loan, record),
            ErrorCodes.InvalidDate => InvalidDate(loan, record, policyTargets),
            ErrorCodes.InvalidAmount => InvalidAmount(loan, record, policyTargets),
            ErrorCodes.NonPositiveAmount => NonPositiveAmount(loan, record, policyTargets),
            ErrorCodes.InvalidState => SetLoan(record, CanonicalField.PropertyState, Pick(InvalidStates)),
            ErrorCodes.InvalidZip => SetLoan(record, CanonicalField.PropertyZip, InvalidZip(loan.Loan.PropertyZip)),
            ErrorCodes.UnknownCode => UnknownCode(loan, record, policyTargets),
            ErrorCodes.DateOrder => DateOrder(loan, record, policyTargets),
            ErrorCodes.BalanceExceedsOriginal => SetLoan(record, CanonicalField.PrincipalBalance,
                LenderDialect.FormatAmount(Math.Round(loan.Loan.OriginalBalance * (decimal)(1.01 + (_rng.NextDouble() * 0.24)), 2))),
            ErrorCodes.DuplicateLoan => Duplicate(record),
            ErrorCodes.PolicyIncomplete => SetPolicy(record, Pick(policyTargets),
                _rng.Next(2) == 0 ? CanonicalField.Carrier : CanonicalField.PolicyNumber, ""),
            ErrorCodes.FutureDate => FutureDate(loan, record),
            ErrorCodes.TooLong => TooLong(record, policyTargets),
            _ => throw new InvalidOperationException($"No injector for {code}."),
        };

        return new InjectedDefect(record.RowNumber, record.LoanNumber, code, field, value, duplicateOf);
    }

    private static List<int> PolicyTargets(RawRecord record)
    {
        var targets = new List<int>();
        for (var i = 0; i < record.Policies.Count && !record.Policies[i].IsEmpty; i++)
        {
            targets.Add(i);
        }

        return targets;
    }

    private T Pick<T>(IReadOnlyList<T> items) => items[_rng.Next(items.Count)];

    private static (string Field, string Value, int? DuplicateOf) SetLoan(RawRecord record, string field, string value)
    {
        record.Set(field, value);
        return (field, value, null);
    }

    private static (string Field, string Value, int? DuplicateOf) SetPolicy(RawRecord record, int index, string field, string value)
    {
        record.Policies[index].Set(field, value);
        return ($"Policies[{index}].{field}", value, null);
    }

    /// <summary>
    /// Without a recognizable loan type a reader cannot apply the HELOC exemption, so a HELOC drawn above
    /// its original line would also fail BALANCE_EXCEEDS_ORIGINAL. Such rows keep their loan type.
    /// </summary>
    private static bool CanBreakLoanType(GeneratedLoan loan) => loan.Loan.PrincipalBalance <= loan.Loan.OriginalBalance;

    private (string, string, int?) Required(GeneratedLoan loan, RawRecord record)
    {
        var field = Pick(RequiredTargets);
        while (field == CanonicalField.LoanType && !CanBreakLoanType(loan))
        {
            field = Pick(RequiredTargets);
        }

        return SetLoan(record, field, "");
    }

    private string InvalidDateValue(DateOnly basis)
    {
        // Impossible calendar dates in the lender's own layout, or placeholder text. Never a merely
        // "different" format, which a lenient parser might accept.
        return _rng.Next(5) switch
        {
            0 => _dialect.FormatDateParts(basis.Year, 2, 30),
            1 => _dialect.FormatDateParts(basis.Year, 13, basis.Day),
            2 => _dialect.FormatDateParts(basis.Year, 4, 31),
            3 => _dialect.FormatDateParts(0, 0, 0),
            _ => Pick(["TBD", "N/A", "UNKNOWN", "PENDING"]),
        };
    }

    private (string, string, int?) InvalidDate(GeneratedLoan loan, RawRecord record, List<int> policyTargets)
    {
        if (policyTargets.Count == 0 || _rng.Next(2) == 0)
        {
            return _rng.Next(2) == 0
                ? SetLoan(record, CanonicalField.OriginationDate, InvalidDateValue(loan.Loan.OriginationDate))
                : SetLoan(record, CanonicalField.MaturityDate, InvalidDateValue(loan.Loan.MaturityDate));
        }

        var field = _rng.Next(2) == 0 ? CanonicalField.EffectiveDate : CanonicalField.ExpirationDate;
        return SetPolicy(record, Pick(policyTargets), field, InvalidDateValue(loan.Loan.OriginationDate));
    }

    private string InvalidAmountValue(decimal basis)
    {
        var plain = LenderDialect.FormatAmount(basis);
        return _rng.Next(4) switch
        {
            0 => plain[..1] + "O" + plain[2..], // letter O typed for a zero/digit
            1 => plain.Replace(".", "..", StringComparison.Ordinal),
            2 => plain + " USD",
            _ => Pick(["N/A", "TBD", "see file", "#VALUE!"]),
        };
    }

    private (string, string, int?) InvalidAmount(GeneratedLoan loan, RawRecord record, List<int> policyTargets)
    {
        var roll = _rng.Next(3);
        if (roll == 2 && policyTargets.Count > 0)
        {
            return SetPolicy(record, Pick(policyTargets), CanonicalField.CoverageAmount, InvalidAmountValue(loan.Loan.OriginalBalance));
        }

        return roll == 0
            ? SetLoan(record, CanonicalField.OriginalBalance, InvalidAmountValue(loan.Loan.OriginalBalance))
            : SetLoan(record, CanonicalField.PrincipalBalance, InvalidAmountValue(loan.Loan.OriginalBalance));
    }

    private (string, string, int?) NonPositiveAmount(GeneratedLoan loan, RawRecord record, List<int> policyTargets)
    {
        // Principal may be zero (paid off) but not negative; coverage must be strictly positive.
        if (policyTargets.Count == 0 || _rng.Next(2) == 0)
        {
            var negative = Math.Max(0.01m, Math.Round(loan.Loan.PrincipalBalance * 0.01m, 2));
            return SetLoan(record, CanonicalField.PrincipalBalance, "-" + LenderDialect.FormatAmount(negative));
        }

        var value = _rng.Next(2) == 0 ? "0.00" : "-" + LenderDialect.FormatAmount(_rng.Next(1, 500) * 100m);
        return SetPolicy(record, Pick(policyTargets), CanonicalField.CoverageAmount, value);
    }

    private string InvalidZip(string zip) => _rng.Next(4) switch
    {
        0 => zip[..4],
        1 => zip + "0",
        2 => zip[..2] + "A" + zip[3..],
        _ => zip + "-12",
    };

    private (string, string, int?) UnknownCode(GeneratedLoan loan, RawRecord record, List<int> policyTargets)
    {
        var options = _dialect.HasCoverageTypeField && policyTargets.Count > 0 ? 3 : 2;
        var roll = _rng.Next(options);
        if (roll == 0 && !CanBreakLoanType(loan))
        {
            roll = 1;
        }

        return roll switch
        {
            0 => SetLoan(record, CanonicalField.LoanType, Pick(_dialect.UnknownLoanTypeCodes)),
            1 => SetLoan(record, CanonicalField.FloodZone, Pick(UnknownFloodZones)),
            _ => SetPolicy(record, Pick(policyTargets), CanonicalField.CoverageType, Pick(_dialect.UnknownCoverageTypeCodes)),
        };
    }

    private (string, string, int?) DateOrder(GeneratedLoan loan, RawRecord record, List<int> policyTargets)
    {
        if (policyTargets.Count == 0 || _rng.Next(2) == 0)
        {
            // Maturity on or before origination (a keyed-in year typo, e.g. 2019 instead of 2049).
            var maturity = loan.Loan.OriginationDate.AddDays(-_rng.Next(0, 3_650));
            return SetLoan(record, CanonicalField.MaturityDate, _dialect.FormatDate(maturity));
        }

        var index = Pick(policyTargets);
        var effective = ParsePolicyDate(record.Policies[index].EffectiveDate);
        var expiration = effective.AddDays(-_rng.Next(0, 366));
        return SetPolicy(record, index, CanonicalField.ExpirationDate, _dialect.FormatDate(expiration));
    }

    private DateOnly ParsePolicyDate(string value) =>
        DateOnly.ParseExact(value.Trim(), [.. _dialect.DateFormats], CultureInfo.InvariantCulture, DateTimeStyles.None);

    private (string, string, int?) Duplicate(RawRecord record)
    {
        var (row, loanNumber) = _cleanPool[_rng.Next(Math.Min(_cleanPoolCount, DuplicatePoolSize))];
        record.LoanNumber = loanNumber;
        return (CanonicalField.LoanNumber, loanNumber, row);
    }

    private (string, string, int?) FutureDate(GeneratedLoan loan, RawRecord record)
    {
        // Origination after the file date; maturity moves too so DATE_ORDER cannot also fire.
        var origination = _asOf.AddDays(_rng.Next(1, 366));
        var maturity = new DateOnly(origination.Year, origination.Month, 1).AddMonths(1).AddYears(loan.TermYears);
        record.MaturityDate = _dialect.FormatDate(maturity);
        return SetLoan(record, CanonicalField.OriginationDate, _dialect.FormatDate(origination));
    }

    private (string, string, int?) TooLong(RawRecord record, List<int> policyTargets)
    {
        var roll = _rng.Next(policyTargets.Count > 0 ? 4 : 2);
        var index = policyTargets.Count > 0 ? Pick(policyTargets) : -1;
        return roll switch
        {
            0 => SetLoan(record, CanonicalField.PropertyStreet,
                Overflow(record.PropertyStreet.Trim(), " Bldg 4 Ste 210 Attn Escrow Dept Lot 17 Blk 3 Unit B", MaxStreetLength)),
            1 => SetLoan(record, CanonicalField.PropertyCity,
                Overflow(record.PropertyCity.Trim(), " Extraterritorial Jurisdiction", MaxCityLength)),
            2 => SetPolicy(record, index, CanonicalField.Carrier,
                Overflow(record.Policies[index].Carrier.Trim(), " Insurance Company of Texas c/o Regional Claims Office", MaxCarrierLength)),
            _ => SetPolicy(record, index, CanonicalField.PolicyNumber,
                Overflow(record.Policies[index].PolicyNumber, "-ENDORSEMENT-0001", MaxPolicyNumberLength)),
        };
    }

    /// <summary>Repeats a realistic suffix until the value is 1..30 characters over the limit; no edge whitespace.</summary>
    private string Overflow(string value, string suffix, int maxLength)
    {
        var target = maxLength + _rng.Next(1, 31);
        var builder = new System.Text.StringBuilder(value);
        while (builder.Length < target)
        {
            builder.Append(suffix);
        }

        builder.Length = target;
        if (builder[^1] == ' ')
        {
            builder[^1] = 'X';
        }

        return builder.ToString();
    }
}
