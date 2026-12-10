namespace LoanTracker.Ingestion.Profiles;

using LoanTracker.Domain.Entities;

/// <summary>
/// Describes how one lender's file layout maps onto canonical fields. Profiles are data, not code,
/// so onboarding a new bank is a JSON file plus tests. Schema documented in docs/DATA_FORMATS.md.
/// </summary>
public sealed class LenderProfile
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required FileFormat Format { get; init; }

    /// <summary>Accepted date formats, tried in order (.NET custom format strings, invariant culture).</summary>
    public IReadOnlyList<string> DateFormats { get; init; } = ["yyyy-MM-dd"];

    public CsvOptions? Csv { get; init; }
    public JsonOptions? Json { get; init; }
    public XmlOptions? Xml { get; init; }

    /// <summary>
    /// Canonical loan field to source path(s). Several source paths are joined with a single space
    /// (e.g. first + last name). Paths: CSV header name; JSON dotted path; XML dotted element path
    /// with "@attr" for attributes, relative to the record element.
    /// </summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<string>> Fields { get; init; }

    /// <summary>For flat layouts (CSV): one column group per coverage type. Empty group = no policy.</summary>
    public IReadOnlyList<PolicyGroup> PolicyGroups { get; init; } = [];

    /// <summary>For nested layouts (JSON/XML): canonical policy field to path relative to each policy node.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> PolicyFields { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>Canonical field to (source code to canonical value), e.g. LoanType: { "CONV": "Conventional" }. Case-insensitive.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> ValueMaps { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>();
}

public sealed class PolicyGroup
{
    public required CoverageType CoverageType { get; init; }
    public required IReadOnlyDictionary<string, IReadOnlyList<string>> Fields { get; init; }
}

public sealed class CsvOptions
{
    public string Delimiter { get; init; } = ",";
}

public sealed class JsonOptions
{
    /// <summary>Dotted path to the array of loan records, e.g. "loans".</summary>
    public required string RecordsPath { get; init; }
    /// <summary>Path of the policy array relative to a loan record, e.g. "insurance".</summary>
    public required string PoliciesPath { get; init; }
}

public sealed class XmlOptions
{
    /// <summary>Local name of the repeating loan element, e.g. "Loan". Namespaces are ignored.</summary>
    public required string RecordElement { get; init; }
    /// <summary>Dotted path from the record element to each policy element, e.g. "Coverages.Coverage".</summary>
    public required string PolicyPath { get; init; }
}
