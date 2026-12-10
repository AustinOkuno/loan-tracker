namespace LoanTracker.IntegrationTests.Infrastructure;

using LoanTracker.Ingestion.Abstractions;
using static LoanTracker.IntegrationTests.Infrastructure.TestData;

/// <summary>
/// Eight loans covering every coverage status, evaluated as of <see cref="ApiFactory.DefaultNow"/> (2026-12-01).
/// </summary>
public static class Portfolio
{
    public static readonly RecordResult[] Acb =
    [
        // Compliant; coverage ends in exactly 90 days.
        Valid(1, Loan("ACB-001", "Maria Garza", 100_000m, "X", Hazard(D(2026, 3, 1), D(2027, 3, 1), number: "HO-001"))),
        // ExpiringSoon: ends in 14 days.
        Valid(2, Loan("ACB-002", "James Nguyen", 200_000m, "X", Hazard(D(2025, 12, 15), D(2026, 12, 15), number: "HO-002"))),
        // Lapsed 20 days: FirstNotice.
        Valid(3, Loan("ACB-003", "Ana Trevino", 200_000m, "X", Hazard(D(2025, 11, 11), D(2026, 11, 11), number: "HO-003"))),
        // Lapsed 61 days: ForcePlace.
        Valid(4, Loan("ACB-004", "Robert Smith", 200_000m, "X", Hazard(D(2025, 10, 1), D(2026, 10, 1), number: "HO-004"))),
        // Missing: never had a policy, ForcePlace review.
        Valid(5, Loan("ACB-005", "Linda Lopez", 200_000m, "X")),
        // Underinsured: 100k coverage on 200k principal.
        Valid(6, Loan("ACB-006", "Carlos Ramirez", 200_000m, "X", Hazard(D(2026, 6, 1), D(2027, 6, 1), 100_000m, "HO-006"))),
    ];

    public static readonly RecordResult[] Hcfcu =
    [
        // Flood zone AE, flood lapsed 42 days: SecondNotice.
        Valid(1, Loan("HC-001", "Susan Lee", 200_000m, "AE",
            Hazard(D(2026, 5, 1), D(2027, 5, 1), number: "HCI-001"),
            Flood(D(2025, 10, 20), D(2026, 10, 20), number: "FL-001"))),
        // Compliant; ends in 50 days.
        Valid(2, Loan("HC-002", "Kevin Brown", 300_000m, "X", Hazard(D(2026, 1, 20), D(2027, 1, 20), 350_000m, "HCI-002"))),
    ];

    public static async Task ImportAsync(ApiFactory factory, Func<string, string, string, Task> import)
    {
        factory.Reader.Returns(Acb);
        await import("ACB", "ACB_portfolio_20261201.csv", "acb portfolio");
        factory.Reader.Returns(Hcfcu);
        await import("HCFCU", "HCFCU_loans_2026-12-01.json", "hcfcu portfolio");
    }
}
