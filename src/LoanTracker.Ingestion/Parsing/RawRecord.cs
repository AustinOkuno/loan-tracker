namespace LoanTracker.Ingestion.Parsing;

/// <summary>
/// One record as read from a lender file, before mapping: source path to raw text value. Numbers and
/// strings both arrive as text; blank or absent values may be null. Parsers only fill the source paths
/// the profile references.
/// </summary>
internal sealed class RawRecord
{
    private static readonly IReadOnlyDictionary<string, string?> NoFields = new Dictionary<string, string?>();

    public RawRecord(int rowNumber, IReadOnlyDictionary<string, string?> fields, IReadOnlyList<IReadOnlyDictionary<string, string?>> policies)
    {
        RowNumber = rowNumber;
        Fields = fields;
        Policies = policies;
    }

    /// <summary>1-based data record number (CSV header excluded; JSON array index + 1; Nth XML record element).</summary>
    public int RowNumber { get; }

    /// <summary>Loan-level values keyed by the profile's source paths (or CSV header names).</summary>
    public IReadOnlyDictionary<string, string?> Fields { get; }

    /// <summary>
    /// Nested layouts (JSON/XML): one dictionary per policy node, keyed by the profile's policy paths.
    /// Flat layouts (CSV) leave this empty; their policy column groups live in <see cref="Fields"/>.
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<string, string?>> Policies { get; }

    /// <summary>Set when the record is structurally broken and cannot be mapped (MALFORMED_RECORD).</summary>
    public string? MalformedReason { get; private init; }

    /// <summary>A structurally broken record. <paramref name="fields"/> may still help recover the loan number for the report.</summary>
    public static RawRecord Malformed(int rowNumber, string reason, IReadOnlyDictionary<string, string?>? fields = null) =>
        new(rowNumber, fields ?? NoFields, []) { MalformedReason = reason };
}
