namespace LoanTracker.Ingestion.Profiles;

using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>Reads and validates lender profiles (<c>config/lenders/&lt;CODE&gt;.json</c>).</summary>
public static class LenderProfileLoader
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        // A typo such as "feilds" must fail loudly rather than silently produce an empty mapping.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false), new StringOrArrayConverter() },
    };

    /// <summary>Parses and validates one profile.</summary>
    /// <param name="json">UTF-8 JSON profile document.</param>
    /// <param name="sourceName">File name or other label used in error messages.</param>
    /// <exception cref="InvalidLenderProfileException">Malformed JSON or an invalid mapping.</exception>
    public static LenderProfile Load(Stream json, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(json);
        LenderProfile? profile;
        try
        {
            profile = JsonSerializer.Deserialize<LenderProfile>(json, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidLenderProfileException(sourceName, [ex.Message], ex);
        }

        if (profile is null)
        {
            throw new InvalidLenderProfileException(sourceName, ["The document is the JSON literal null."]);
        }

        LenderProfileValidator.Validate(profile, sourceName);
        return profile;
    }

    /// <inheritdoc cref="Load(Stream, string)"/>
    public static LenderProfile LoadFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Load(stream, path);
    }

    /// <summary>Loads every <c>*.json</c> profile in <paramref name="directory"/>; lender codes must be unique.</summary>
    /// <exception cref="InvalidLenderProfileException">The directory is missing or empty, or a profile is invalid.</exception>
    public static IReadOnlyList<LenderProfile> LoadDirectory(string directory)
    {
        if (!Directory.Exists(directory))
        {
            throw new InvalidLenderProfileException(directory, ["Lender profile directory does not exist."]);
        }

        var files = Directory.GetFiles(directory, "*.json");
        if (files.Length == 0)
        {
            throw new InvalidLenderProfileException(directory, ["No *.json lender profiles found."]);
        }

        Array.Sort(files, StringComparer.Ordinal);
        var profiles = new List<LenderProfile>(files.Length);
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            var profile = LoadFile(file);
            if (seen.TryGetValue(profile.Code, out var other))
            {
                throw new InvalidLenderProfileException(file, [$"Lender code '{profile.Code}' is already defined in '{other}'."]);
            }

            seen.Add(profile.Code, file);
            profiles.Add(profile);
        }

        return profiles;
    }
}
