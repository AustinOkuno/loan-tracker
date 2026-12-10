namespace LoanTracker.Ingestion.Parsing;

using LoanTracker.Ingestion.Profiles;

/// <summary>A profile source path split on '.', computed once per file instead of once per record.</summary>
internal sealed class SourcePath(string path)
{
    public string Path { get; } = path;

    public string[] Segments { get; } = path.Split('.');

    /// <summary>Distinct paths referenced by <paramref name="mapping"/>.</summary>
    public static SourcePath[] From(IReadOnlyDictionary<string, IReadOnlyList<string>> mapping) =>
        [.. mapping.Values.SelectMany(s => s).Distinct(StringComparer.Ordinal).Select(p => new SourcePath(p))];

    /// <summary>Loan-level paths of a nested (JSON/XML) profile.</summary>
    public static SourcePath[] ForLoan(LenderProfile profile) => From(profile.Fields);

    /// <summary>Policy paths of a nested (JSON/XML) profile, relative to each policy node.</summary>
    public static SourcePath[] ForPolicy(LenderProfile profile) => From(profile.PolicyFields);
}
