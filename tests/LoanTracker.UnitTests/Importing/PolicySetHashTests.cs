namespace LoanTracker.UnitTests.Importing;

using LoanTracker.Domain.Entities;
using LoanTracker.Infrastructure.Importing;

public class PolicySetHashTests
{
    private static InsurancePolicy Policy(
        CoverageType type = CoverageType.Hazard,
        string carrier = "Lone Star Mutual",
        string number = "HO-1",
        decimal amount = 250_000m,
        DateOnly? effective = null,
        DateOnly? expiration = null,
        DateOnly? cancelled = null) => new()
        {
            CoverageType = type,
            Carrier = carrier,
            PolicyNumber = number,
            CoverageAmount = amount,
            EffectiveDate = effective ?? new DateOnly(2026, 6, 1),
            ExpirationDate = expiration ?? new DateOnly(2027, 6, 1),
            CancellationDate = cancelled,
        };

    private static long Hash(params InsurancePolicy[] policies) => PolicySetHash.Compute(policies);

    [Fact]
    public void SameSet_InAnyOrder_HashesTheSame()
    {
        var hazard = Policy();
        var flood = Policy(CoverageType.Flood, number: "FL-1");
        var renewal = Policy(effective: new DateOnly(2027, 6, 1), expiration: new DateOnly(2028, 6, 1), number: "HO-2");

        Assert.Equal(Hash(hazard, flood, renewal), Hash(renewal, hazard, flood));
        Assert.Equal(Hash(hazard), Hash(Policy()));
    }

    [Fact]
    public void AmountScale_DoesNotMatter()
        => Assert.Equal(Hash(Policy(amount: 100.5m)), Hash(Policy(amount: 100.50m)));

    public static TheoryData<string, InsurancePolicy> SingleFieldChanges() => new()
    {
        { "type", Policy(CoverageType.Wind) },
        { "carrier", Policy(carrier: "Bluebonnet Casualty") },
        { "number", Policy(number: "HO-9") },
        { "amount", Policy(amount: 250_000.01m) },
        { "effective", Policy(effective: new DateOnly(2026, 6, 2)) },
        { "expiration", Policy(expiration: new DateOnly(2027, 6, 2)) },
        { "cancellation", Policy(cancelled: new DateOnly(2026, 9, 1)) },
    };

    [Theory]
    [MemberData(nameof(SingleFieldChanges))]
    public void AnyFieldChange_ChangesTheHash(string field, InsurancePolicy changed)
        => Assert.True(Hash(Policy()) != Hash(changed), $"changing {field} kept the hash");

    [Fact]
    public void AddingRemovingOrDuplicatingPolicies_ChangesTheHash()
    {
        var hazard = Policy();
        var flood = Policy(CoverageType.Flood, number: "FL-1");

        Assert.NotEqual(Hash(hazard), Hash(hazard, flood));
        Assert.NotEqual(Hash(hazard), Hash(hazard, Policy()));
        Assert.NotEqual(Hash(), Hash(hazard));
    }

    [Fact]
    public void FieldBoundaries_AreUnambiguous()
        => Assert.NotEqual(Hash(Policy(carrier: "AB", number: "C")), Hash(Policy(carrier: "A", number: "BC")));
}
