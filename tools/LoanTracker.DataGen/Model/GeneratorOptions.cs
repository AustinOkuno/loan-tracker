namespace LoanTracker.DataGen.Model;

/// <summary>Everything that determines the generated output. Same options → byte-identical files.</summary>
internal sealed record GeneratorOptions
{
    public const int DefaultSeed = 42;

    /// <summary>Lender codes to generate (ACB, HCFCU, GCS).</summary>
    public IReadOnlyList<string> Lenders { get; init; } = ["ACB", "HCFCU", "GCS"];

    public int Rows { get; init; } = 1_000;

    /// <summary>Fraction of rows that get exactly one injected defect (0..1).</summary>
    public double ErrorRate { get; init; } = 0.03;

    public int Seed { get; init; } = DefaultSeed;

    /// <summary>The file/snapshot date. Coverage statuses and FUTURE_DATE are relative to it.</summary>
    public required DateOnly AsOf { get; init; }

    public string OutputDirectory { get; init; } = Path.Combine("artifacts", "data");

    /// <summary>Adds formatting noise that must still validate (whitespace, case, "$1,234.00", ZIP+4).</summary>
    public bool Messy { get; init; }

    /// <summary>
    /// Fraction of loans (0..1) whose principal balance shows one more payment than the base snapshot,
    /// as in the next day's file. Uses its own seed stream, so 0 (the default) leaves output byte-identical
    /// and any other value changes only the principal of the chosen loans. Used by the benchmark.
    /// </summary>
    public double ChangeRate { get; init; }
}
