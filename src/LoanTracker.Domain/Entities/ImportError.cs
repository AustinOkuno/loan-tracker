namespace LoanTracker.Domain.Entities;

/// <summary>A single validation or mapping problem found in an import file row.</summary>
public class ImportError
{
    public long Id { get; set; }

    public long ImportBatchId { get; set; }
    public ImportBatch? ImportBatch { get; set; }

    /// <summary>1-based record number in the source file (data rows, excluding any header).</summary>
    public int RowNumber { get; set; }

    public string? LoanNumber { get; set; }

    /// <summary>Canonical field name (see <c>CanonicalField</c>), or null for row-level problems.</summary>
    public string? Field { get; set; }

    /// <summary>Stable machine-readable code such as "REQUIRED", "INVALID_DATE".</summary>
    public required string Code { get; set; }

    public required string Message { get; set; }

    /// <summary>The offending raw value, truncated, for analysts to see what the bank sent.</summary>
    public string? RawValue { get; set; }
}
