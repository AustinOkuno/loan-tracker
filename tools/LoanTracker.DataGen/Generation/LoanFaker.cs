namespace LoanTracker.DataGen.Generation;

using Bogus;
using LoanTracker.DataGen.Dialects;
using LoanTracker.DataGen.Model;
using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;

/// <summary>
/// Generates realistic, valid Texas mortgage loans with policies arranged so each loan lands in a
/// chosen <see cref="Scenario"/> on the as-of date. No I/O; deterministic for a given seed.
/// </summary>
internal sealed class LoanFaker
{
    /// <summary>Target scenario mix (relative weights, sum 100).</summary>
    public static IReadOnlyList<(Scenario Scenario, double Weight)> ScenarioMix { get; } =
    [
        (Scenario.Compliant, 78),
        (Scenario.ExpiringSoon, 8),
        (Scenario.Lapsed, 6),
        (Scenario.Underinsured, 3),
        (Scenario.MissingFlood, 3),
        (Scenario.MissingHazard, 2),
    ];

    public const int MaxDaysLapsed = 120;
    private const int NfipMaxBuildingCoverage = 250_000;

    private static readonly DateOnly EarliestOrigination = new(1995, 1, 1);

    private static readonly WeightedPicker<Scenario> Scenarios = new(ScenarioMix);

    private static readonly WeightedPicker<LoanType> LoanTypes = new(
        [(LoanType.Conventional, 55), (LoanType.Fha, 18), (LoanType.Va, 10), (LoanType.Usda, 4), (LoanType.Heloc, 8), (LoanType.Jumbo, 5)]);

    private static readonly WeightedPicker<string> HazardCarriers = new(
        [("Lone Star Mutual", 24), ("Hill Country Insurance", 18), ("Gulf States Indemnity", 14), ("Bluebonnet Casualty", 14),
         ("Pecan Valley Home & Auto", 10), ("Brazos River Assurance", 10), ("Mesquite Mutual Fire", 10)]);

    private static readonly WeightedPicker<string> PrivateFloodCarriers = new(
        [("Bayou Flood Partners", 50), ("Gulf States Indemnity", 30), ("Lone Star Mutual", 20)]);

    private static readonly WeightedPicker<string> WindCarriers = new(
        [("Coastal Windstorm Pool", 70), ("Gulf States Indemnity", 30)]);

    private static readonly Dictionary<string, string> PolicyPrefixes = new()
    {
        ["Lone Star Mutual"] = "LSM-HO-",
        ["Hill Country Insurance"] = "HCI-",
        ["Gulf States Indemnity"] = "GSI-",
        ["Bluebonnet Casualty"] = "BBC-",
        ["Pecan Valley Home & Auto"] = "PVH-",
        ["Brazos River Assurance"] = "BRA-",
        ["Mesquite Mutual Fire"] = "MMF-",
        ["NFIP Direct"] = "FL-",
        ["Bayou Flood Partners"] = "BFP-",
        ["Coastal Windstorm Pool"] = "CWP-",
    };

    private readonly LenderDialect _dialect;
    private readonly DateOnly _asOf;
    private readonly Random _rng;
    private readonly Faker _english;
    private readonly Faker _spanish;
    private readonly Faker _vietnamese;
    private readonly Random _changeRng;
    private readonly double _changeRate;
    private long _nextPolicyId;

    public LoanFaker(LenderDialect dialect, DateOnly asOf, int seed, double changeRate = 0)
    {
        _dialect = dialect;
        _asOf = asOf;
        _rng = SeedStreams.Create(seed, dialect.Code, SeedStreams.Loans);
        _changeRng = SeedStreams.Create(seed, dialect.Code, SeedStreams.Changes);
        _changeRate = changeRate;

        // Never touch Bogus's global Randomizer.Seed: each faker gets its own seeded Randomizer.
        _english = new Faker("en") { Random = new Randomizer(SeedStreams.Derive(seed, dialect.Code, SeedStreams.Names + ".en")) };
        _spanish = new Faker("es_MX") { Random = new Randomizer(SeedStreams.Derive(seed, dialect.Code, SeedStreams.Names + ".es")) };
        _vietnamese = new Faker("vi") { Random = new Randomizer(SeedStreams.Derive(seed, dialect.Code, SeedStreams.Names + ".vi")) };
    }

    public GeneratedLoan Next(int rowNumber)
    {
        var scenario = Scenarios.Pick(_rng);
        var city = TexasGeography.CityPicker.Pick(_rng);
        var floodZone = scenario == Scenario.MissingFlood
            ? TexasGeography.SpecialFloodHazardZones(city.Exposure).Pick(_rng)
            : TexasGeography.FloodZones(city.Exposure).Pick(_rng);

        // An underinsured HELOC would mean a home insured below a small credit line: implausible.
        var loanType = LoanTypes.Pick(_rng);
        while (scenario == Scenario.Underinsured && loanType == LoanType.Heloc)
        {
            loanType = LoanTypes.Pick(_rng);
        }

        var termYears = loanType == LoanType.Heloc || _rng.NextDouble() < 0.22 ? 15 : 30;
        var origination = PickOriginationDate(termYears);
        var maturity = new DateOnly(origination.Year, origination.Month, 1).AddMonths(1).AddYears(termYears);
        var original = PickOriginalBalance(loanType);
        var principal = PrincipalBalance(loanType, original, origination, termYears);
        var propertyValue = PropertyValue(loanType, original);

        var (firstName, lastName) = PickName();
        var loan = new Loan
        {
            LoanNumber = _dialect.LoanNumber(rowNumber, origination),
            BorrowerName = firstName + " " + lastName,
            PropertyStreet = $"{HouseNumber()} {TexasGeography.StreetNames[_rng.Next(TexasGeography.StreetNames.Count)]}",
            PropertyCity = city.Name,
            PropertyState = "TX",
            PropertyZip = city.Zips[_rng.Next(city.Zips.Count)],
            LoanType = loanType,
            OriginalBalance = original,
            PrincipalBalance = principal,
            OriginationDate = origination,
            MaturityDate = maturity,
            FloodZone = floodZone.Length == 0 ? null : floodZone,
        };

        AddPolicies(loan, scenario, propertyValue, city.Exposure == FloodExposure.Coastal);

        // "Next snapshot" mode: a payment posted, so the principal drops a little. Applied after the
        // policies so their amounts (and the loans RNG) stay identical to the base snapshot.
        if (_changeRate > 0 && _changeRng.NextDouble() < _changeRate && loan.PrincipalBalance > 1m)
        {
            loan.PrincipalBalance = decimal.Round(loan.PrincipalBalance * 0.995m, 2);
        }

        var expected = CoverageEvaluator.Evaluate(loan, _asOf);
        return new GeneratedLoan(rowNumber, loan, firstName, lastName, scenario, termYears, expected);
    }

    private (string First, string Last) PickName()
    {
        var roll = _rng.NextDouble();
        var faker = roll < 0.62 ? _english : roll < 0.95 ? _spanish : _vietnamese;
        return (faker.Name.FirstName(), faker.Name.LastName());
    }

    private int HouseNumber() => _rng.NextDouble() < 0.7 ? _rng.Next(100, 9999) : _rng.Next(10000, 25999);

    private DateOnly PickOriginationDate(int termYears)
    {
        // Loans still on the books: originated after 1995 and not yet matured. Skewed toward recent years.
        var earliest = _asOf.AddYears(-termYears).AddMonths(1);
        if (earliest < EarliestOrigination)
        {
            earliest = EarliestOrigination;
        }

        var span = _asOf.DayNumber - earliest.DayNumber;
        var back = (int)(span * Math.Pow(_rng.NextDouble(), 1.6));
        return _asOf.AddDays(-back);
    }

    private decimal PickOriginalBalance(LoanType type)
    {
        var (min, max, step) = type switch
        {
            LoanType.Fha => (65_000, 420_000, 500),
            LoanType.Va => (110_000, 560_000, 500),
            LoanType.Usda => (60_000, 310_000, 500),
            LoanType.Heloc => (15_000, 175_000, 1_000),
            LoanType.Jumbo => (770_000, 2_600_000, 5_000),
            _ => (80_000, 760_000, 500),
        };

        var amount = min + ((max - min) * Math.Pow(_rng.NextDouble(), 1.4));
        return Math.Round((decimal)amount / step) * step;
    }

    private decimal PrincipalBalance(LoanType type, decimal original, DateOnly origination, int termYears)
    {
        if (type == LoanType.Heloc)
        {
            // Revolving line: the drawn balance can sit above the original line (allowed for HELOCs).
            return Cents(original * (decimal)(0.05 + (_rng.NextDouble() * 1.07)));
        }

        // Standard amortization at a fixed rate, plus some borrowers paying ahead.
        var monthlyRate = (0.03 + (_rng.NextDouble() * 0.045)) / 12;
        var n = termYears * 12;
        var k = Math.Max(0, ((_asOf.Year - origination.Year) * 12) + _asOf.Month - origination.Month);
        if (k == 0)
        {
            return original;
        }

        var growthN = Math.Pow(1 + monthlyRate, n);
        var remaining = (growthN - Math.Pow(1 + monthlyRate, k)) / (growthN - 1);
        var prepay = 0.9 + (_rng.NextDouble() * 0.1);
        return Cents(original * (decimal)Math.Max(remaining * prepay, 0.002));
    }

    private decimal PropertyValue(LoanType type, decimal original)
    {
        var loanToValue = type == LoanType.Heloc ? 0.12 + (_rng.NextDouble() * 0.25) : 0.72 + (_rng.NextDouble() * 0.25);
        return original / (decimal)loanToValue;
    }

    private void AddPolicies(Loan loan, Scenario scenario, decimal propertyValue, bool coastal)
    {
        var floodRequired = CoverageEvaluator.RequiresFlood(loan.FloodZone);
        var multi = !_dialect.FixedPolicySlots;

        // The coverage the scenario is about. Flood is the problem in ~40% of flood-zone cases.
        var target = scenario == Scenario.MissingFlood || (floodRequired && scenario != Scenario.MissingHazard && _rng.NextDouble() < 0.4)
            ? CoverageType.Flood
            : CoverageType.Hazard;

        foreach (var type in (ReadOnlySpan<CoverageType>)[CoverageType.Hazard, CoverageType.Flood])
        {
            if (type == CoverageType.Flood && !floodRequired)
            {
                continue;
            }

            var effectiveScenario = type == target ? scenario : Scenario.Compliant;
            AddCoverage(loan, type, effectiveScenario, propertyValue, multi);
        }

        if (multi && coastal && _rng.NextDouble() < 0.5)
        {
            // Wind is not required by the rules but coastal borrowers carry it; it must not affect status.
            var amount = CompliantAmount(CoverageType.Wind, loan.PrincipalBalance, propertyValue);
            AddInForce(loan, CoverageType.Wind, _rng.Next(31, 366), amount);
        }
    }

    private void AddCoverage(Loan loan, CoverageType type, Scenario scenario, decimal propertyValue, bool multi)
    {
        var principal = loan.PrincipalBalance;
        switch (scenario)
        {
            case Scenario.Compliant:
                AddCompliant(loan, type, propertyValue, multi);
                break;

            case Scenario.ExpiringSoon:
                if (_rng.NextDouble() < 0.75)
                {
                    AddInForce(loan, type, _rng.Next(1, 31), CompliantAmount(type, principal, propertyValue));
                }
                else
                {
                    // Carrier sent a notice of cancellation effective within 30 days.
                    var policy = AddInForce(loan, type, _rng.Next(60, 300), CompliantAmount(type, principal, propertyValue));
                    policy.CancellationDate = _asOf.AddDays(_rng.Next(1, 31));
                }

                break;

            case Scenario.Lapsed:
                AddLapsed(loan, type, principal, propertyValue, multi);
                break;

            case Scenario.Underinsured:
                var ratio = 0.55 + (_rng.NextDouble() * 0.4);
                var low = Math.Max(100m, Math.Floor(principal * (decimal)ratio / 100m) * 100m);
                AddInForce(loan, type, _rng.Next(31, 366), Math.Min(low, Math.Floor(principal) - 1));
                break;

            case Scenario.MissingFlood:
                break; // In a flood zone with no flood policy on file.

            case Scenario.MissingHazard:
                if (_rng.NextDouble() < 0.4)
                {
                    // Only a future-dated policy: nothing protects the collateral today.
                    var effective = _asOf.AddDays(_rng.Next(1, 61));
                    AddPolicy(loan, type, effective, effective.AddYears(1), CompliantAmount(type, principal, propertyValue));
                }

                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
        }
    }

    private void AddCompliant(Loan loan, CoverageType type, decimal propertyValue, bool multi)
    {
        var principal = loan.PrincipalBalance;
        var roll = _rng.NextDouble();
        if (multi && roll < 0.12)
        {
            // Current term ends soon but the renewal is already on file: compliant, not expiring.
            var current = AddInForce(loan, type, _rng.Next(1, 31), CompliantAmount(type, principal, propertyValue));
            AddPolicy(loan, type, current.ExpirationDate, current.ExpirationDate.AddYears(1), CompliantAmount(type, principal, propertyValue));
            return;
        }

        if (multi && roll < 0.18)
        {
            // Borrower switched carriers: old policy cancelled the day the new one started.
            var replacement = AddInForce(loan, type, _rng.Next(31, 335), CompliantAmount(type, principal, propertyValue));
            var oldEffective = replacement.EffectiveDate.AddDays(-_rng.Next(30, 300));
            var old = AddPolicy(loan, type, oldEffective, oldEffective.AddYears(1), CompliantAmount(type, principal, propertyValue));
            old.CancellationDate = replacement.EffectiveDate;
            return;
        }

        var policy = AddInForce(loan, type, _rng.Next(31, 366), CompliantAmount(type, principal, propertyValue));
        if (multi && roll < 0.28)
        {
            // Last year's term still on file as history.
            AddPolicy(loan, type, policy.EffectiveDate.AddYears(-1), policy.EffectiveDate, policy.CoverageAmount, policy.Carrier);
        }
    }

    private void AddLapsed(Loan loan, CoverageType type, decimal principal, decimal propertyValue, bool multi)
    {
        var daysLapsed = _rng.Next(1, MaxDaysLapsed + 1);
        var lapsedOn = _asOf.AddDays(-daysLapsed);
        if (_rng.NextDouble() < 0.7)
        {
            // Expired without renewal.
            AddPolicy(loan, type, lapsedOn.AddYears(-1), lapsedOn, CompliantAmount(type, principal, propertyValue));
        }
        else
        {
            // Cancelled mid-term (non-payment, carrier non-renewal of a coastal risk, ...).
            var effective = lapsedOn.AddDays(-_rng.Next(10, 200));
            var policy = AddPolicy(loan, type, effective, effective.AddYears(1), CompliantAmount(type, principal, propertyValue));
            policy.CancellationDate = lapsedOn;
        }

        if (multi && _rng.NextDouble() < 0.15)
        {
            // A replacement was bound but does not start yet: there is still a gap today.
            var start = _asOf.AddDays(_rng.Next(1, 31));
            AddPolicy(loan, type, start, start.AddYears(1), CompliantAmount(type, principal, propertyValue));
        }
    }

    private InsurancePolicy AddInForce(Loan loan, CoverageType type, int daysLeft, decimal amount)
    {
        var expiration = _asOf.AddDays(daysLeft);
        return AddPolicy(loan, type, expiration.AddYears(-1), expiration, amount);
    }

    private InsurancePolicy AddPolicy(Loan loan, CoverageType type, DateOnly effective, DateOnly expiration, decimal amount, string? carrier = null)
    {
        carrier ??= type switch
        {
            CoverageType.Flood => amount <= NfipMaxBuildingCoverage && _rng.NextDouble() < 0.8 ? "NFIP Direct" : PrivateFloodCarriers.Pick(_rng),
            CoverageType.Wind => WindCarriers.Pick(_rng),
            _ => HazardCarriers.Pick(_rng),
        };

        var policy = new InsurancePolicy
        {
            Id = ++_nextPolicyId,
            CoverageType = type,
            Carrier = carrier,
            PolicyNumber = PolicyPrefixes[carrier] + _rng.Next(100_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture),
            CoverageAmount = amount,
            EffectiveDate = effective,
            ExpirationDate = expiration,
        };
        loan.Policies.Add(policy);
        return policy;
    }

    /// <summary>A coverage amount at or above the principal balance, rounded up to $1,000.</summary>
    private decimal CompliantAmount(CoverageType type, decimal principal, decimal propertyValue)
    {
        var basis = type == CoverageType.Hazard
            ? propertyValue * (decimal)(0.85 + (_rng.NextDouble() * 0.3))
            : principal * (decimal)(1.0 + (_rng.NextDouble() * 0.12));
        var amount = Math.Max(basis, principal);
        return Math.Max(10_000m, Math.Ceiling(amount / 1_000m) * 1_000m);
    }

    private static decimal Cents(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
