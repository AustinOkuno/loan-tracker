namespace LoanTracker.DataGen.Generation;

/// <summary>
/// Derives independent, stable seeds per lender and per purpose from the user's --seed, so that for
/// example changing --error-rate or --messy never changes the underlying loans.
/// (string.GetHashCode is randomized per process, so a fixed FNV-1a hash is used instead.)
/// </summary>
internal static class SeedStreams
{
    public const string Loans = "loans";
    public const string Names = "names";
    public const string Format = "format";
    public const string Noise = "noise";
    public const string Defects = "defects";
    public const string Changes = "changes";

    public static int Derive(int seed, string lenderCode, string purpose)
    {
        unchecked
        {
            var hash = 2166136261u;
            foreach (var ch in $"{seed}|{lenderCode}|{purpose}")
            {
                hash = (hash ^ ch) * 16777619u;
            }

            return (int)(hash & 0x7FFFFFFF);
        }
    }

    public static Random Create(int seed, string lenderCode, string purpose) => new(Derive(seed, lenderCode, purpose));
}
