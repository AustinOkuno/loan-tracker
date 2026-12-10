namespace LoanTracker.Ingestion.Profiles;

using System.Collections.Frozen;
using LoanTracker.Ingestion.Abstractions;

/// <summary>
/// Loads every profile from <see cref="IngestionOptions.ProfilesPath"/> once, at construction, so a
/// broken profile fails application startup instead of the first upload.
/// </summary>
public sealed class FileLenderProfileProvider : ILenderProfileProvider
{
    private readonly FrozenDictionary<string, LenderProfile> _byCode;

    public FileLenderProfileProvider(IngestionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var profiles = LenderProfileLoader.LoadDirectory(options.ResolveProfilesPath());
        _byCode = profiles.ToFrozenDictionary(p => p.Code, StringComparer.OrdinalIgnoreCase);
        All = profiles;
    }

    public IReadOnlyCollection<LenderProfile> All { get; }

    public LenderProfile? Find(string lenderCode) =>
        lenderCode is not null && _byCode.TryGetValue(lenderCode, out var profile) ? profile : null;
}
