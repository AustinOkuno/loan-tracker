namespace LoanTracker.Ingestion.Profiles;

/// <summary>A lender profile file is unreadable or describes an impossible mapping.</summary>
public sealed class InvalidLenderProfileException : Exception
{
    public InvalidLenderProfileException(string source, IReadOnlyList<string> problems, Exception? inner = null)
        : base(BuildMessage(source, problems), inner)
    {
        Source = source;
        Problems = problems;
    }

    /// <summary>File path or lender code of the offending profile.</summary>
    public new string Source { get; }

    /// <summary>Every problem found, so a profile author can fix them all in one pass.</summary>
    public IReadOnlyList<string> Problems { get; }

    private static string BuildMessage(string source, IReadOnlyList<string> problems) =>
        $"Invalid lender profile '{source}':{Environment.NewLine}  - {string.Join(Environment.NewLine + "  - ", problems)}";
}
