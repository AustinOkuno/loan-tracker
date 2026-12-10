namespace LoanTracker.Ingestion.Profiles;

using System.Globalization;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Validation;

/// <summary>Checks that a profile describes a complete, internally consistent mapping.</summary>
public static class LenderProfileValidator
{
    private static readonly string[] RequiredLoanFields =
        [.. CanonicalField.LoanFields.Where(f => f != CanonicalField.FloodZone)];

    private static readonly string[] RequiredPolicyFields =
        [.. CanonicalField.PolicyFields.Where(f => f != CanonicalField.CancellationDate)];

    /// <summary>Value maps the mapper knows how to apply, with the check for their target values.</summary>
    private static readonly Dictionary<string, Func<string, bool>> MappableFields = new(StringComparer.Ordinal)
    {
        [CanonicalField.LoanType] = v => IsEnumName<LoanType>(v),
        [CanonicalField.CoverageType] = v => IsEnumName<CoverageType>(v),
        [CanonicalField.FloodZone] = v => ReferenceData.FemaFloodZones.ContainsKey(v),
    };

    /// <exception cref="InvalidLenderProfileException">Lists every problem found.</exception>
    public static void Validate(LenderProfile profile, string? sourceName = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var problems = new List<string>();

        if (string.IsNullOrWhiteSpace(profile.Code))
        {
            problems.Add("'code' is required.");
        }

        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            problems.Add("'name' is required.");
        }

        ValidateDateFormats(profile, problems);
        ValidateFormatOptions(profile, problems);
        ValidateMapping("fields", profile.Fields, CanonicalField.LoanFields, RequiredLoanFields, problems);
        ValidatePolicies(profile, problems);
        ValidateValueMaps(profile, problems);

        if (profile.Format == FileFormat.Xml)
        {
            ValidateXmlPaths(profile, problems);
        }

        if (problems.Count > 0)
        {
            throw new InvalidLenderProfileException(sourceName ?? profile.Code ?? "(unnamed)", problems);
        }
    }

    private static void ValidateDateFormats(LenderProfile profile, List<string> problems)
    {
        if (profile.DateFormats is not { Count: > 0 })
        {
            problems.Add("'dateFormats' must list at least one format.");
            return;
        }

        foreach (var format in profile.DateFormats)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(format) || new DateOnly(2001, 2, 3).ToString(format, CultureInfo.InvariantCulture).Length == 0)
                {
                    problems.Add($"Date format '{format}' is empty.");
                }
            }
            catch (FormatException)
            {
                problems.Add($"Date format '{format}' is not a valid .NET date format string.");
            }
        }
    }

    private static void ValidateFormatOptions(LenderProfile profile, List<string> problems)
    {
        switch (profile.Format)
        {
            case FileFormat.Csv:
                RejectOptions(profile.Json, "json", "Csv", problems);
                RejectOptions(profile.Xml, "xml", "Csv", problems);
                if (profile.Csv is { } csv && (string.IsNullOrEmpty(csv.Delimiter) || csv.Delimiter.AsSpan().ContainsAny("\"\r\n")))
                {
                    problems.Add("'csv.delimiter' must be non-empty and must not contain quotes or line breaks.");
                }

                break;
            case FileFormat.Json:
                RejectOptions(profile.Csv, "csv", "Json", problems);
                RejectOptions(profile.Xml, "xml", "Json", problems);
                if (profile.Json is null)
                {
                    problems.Add("Format 'Json' requires a 'json' section with 'recordsPath' and 'policiesPath'.");
                }
                else if (!IsValidPath(profile.Json.RecordsPath) || !IsValidPath(profile.Json.PoliciesPath))
                {
                    problems.Add("'json.recordsPath' and 'json.policiesPath' must be dotted paths without empty segments.");
                }

                break;
            case FileFormat.Xml:
                RejectOptions(profile.Csv, "csv", "Xml", problems);
                RejectOptions(profile.Json, "json", "Xml", problems);
                if (profile.Xml is null)
                {
                    problems.Add("Format 'Xml' requires an 'xml' section with 'recordElement' and 'policyPath'.");
                }
                else if (!IsValidPath(profile.Xml.RecordElement) || profile.Xml.RecordElement.Contains('.', StringComparison.Ordinal) ||
                         !IsValidPath(profile.Xml.PolicyPath) || profile.Xml.PolicyPath.Contains('@', StringComparison.Ordinal))
                {
                    problems.Add("'xml.recordElement' must be one element name and 'xml.policyPath' a dotted element path (no attributes).");
                }

                break;
            default:
                problems.Add($"Unknown format '{profile.Format}'. Expected Csv, Json or Xml.");
                break;
        }
    }

    private static void RejectOptions(object? options, string section, string format, List<string> problems)
    {
        if (options is not null)
        {
            problems.Add($"Section '{section}' does not apply to format '{format}'.");
        }
    }

    private static void ValidatePolicies(LenderProfile profile, List<string> problems)
    {
        if (profile.Format == FileFormat.Csv)
        {
            if (profile.PolicyFields.Count > 0)
            {
                problems.Add("CSV profiles describe policies with 'policyGroups', not 'policyFields'.");
            }

            var groupFields = CanonicalField.PolicyFields.Where(f => f != CanonicalField.CoverageType).ToArray();
            var requiredGroupFields = RequiredPolicyFields.Where(f => f != CanonicalField.CoverageType).ToArray();
            for (var i = 0; i < profile.PolicyGroups.Count; i++)
            {
                var group = profile.PolicyGroups[i];
                if (!Enum.IsDefined(group.CoverageType))
                {
                    problems.Add($"policyGroups[{i}]: unknown coverageType '{group.CoverageType}'.");
                }

                ValidateMapping($"policyGroups[{i}].fields", group.Fields, groupFields, requiredGroupFields, problems);
            }

            return;
        }

        if (profile.PolicyGroups.Count > 0)
        {
            problems.Add($"{profile.Format} profiles describe policies with 'policyFields', not 'policyGroups'.");
        }

        ValidateMapping("policyFields", profile.PolicyFields, CanonicalField.PolicyFields, RequiredPolicyFields, problems);
    }

    private static void ValidateMapping(
        string section,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? mapping,
        IReadOnlyList<string> allowed,
        IReadOnlyList<string> required,
        List<string> problems)
    {
        if (mapping is null)
        {
            problems.Add($"'{section}' is required.");
            return;
        }

        foreach (var (field, sources) in mapping)
        {
            if (!allowed.Contains(field))
            {
                problems.Add($"'{section}' maps unknown canonical field '{field}'. Allowed: {string.Join(", ", allowed)}.");
            }

            if (sources is not { Count: > 0 } || sources.Any(string.IsNullOrWhiteSpace))
            {
                problems.Add($"'{section}.{field}' needs at least one non-blank source.");
            }
        }

        foreach (var field in required)
        {
            if (!mapping.ContainsKey(field))
            {
                problems.Add($"'{section}' is missing required field '{field}'.");
            }
        }
    }

    private static void ValidateValueMaps(LenderProfile profile, List<string> problems)
    {
        foreach (var (field, map) in profile.ValueMaps)
        {
            if (!MappableFields.TryGetValue(field, out var isValidTarget))
            {
                problems.Add($"'valueMaps.{field}' is not supported. Supported: {string.Join(", ", MappableFields.Keys)}.");
                continue;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (code, target) in map)
            {
                if (!seen.Add(code.Trim()))
                {
                    problems.Add($"'valueMaps.{field}' defines '{code}' twice (codes are case-insensitive).");
                }

                if (!isValidTarget(target))
                {
                    problems.Add($"'valueMaps.{field}.{code}' maps to unknown value '{target}'.");
                }
            }
        }
    }

    private static void ValidateXmlPaths(LenderProfile profile, List<string> problems)
    {
        var mappings = profile.Fields.Select(kv => ("fields", kv)).Concat(profile.PolicyFields.Select(kv => ("policyFields", kv)));
        foreach (var (section, (field, sources)) in mappings)
        {
            foreach (var source in sources ?? [])
            {
                var at = source.IndexOf('@', StringComparison.Ordinal);
                if (!IsValidPath(source) || (at >= 0 && (at != source.LastIndexOf('.') + 1 || source.IndexOf('@', at + 1) >= 0)))
                {
                    problems.Add($"'{section}.{field}': '{source}' is not a valid XML path (dotted element names, optional '@attribute' last).");
                }
            }
        }
    }

    private static bool IsValidPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && path.Split('.').All(s => s.Length > 0 && s.Trim().Length == s.Length);

    private static bool IsEnumName<TEnum>(string value)
        where TEnum : struct, Enum =>
        Enum.GetNames<TEnum>().Contains(value, StringComparer.OrdinalIgnoreCase);
}
