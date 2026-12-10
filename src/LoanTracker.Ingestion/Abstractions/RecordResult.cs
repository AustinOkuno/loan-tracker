namespace LoanTracker.Ingestion.Abstractions;

/// <summary>A problem found while mapping or validating one record of a lender file.</summary>
/// <param name="RowNumber">1-based data record number in the file (header excluded).</param>
/// <param name="LoanNumber">The loan number if it could be read, for analysts.</param>
/// <param name="Field">Canonical field name, "Policies[i].Field" for policy fields, or null.</param>
/// <param name="Code">One of <see cref="ErrorCodes"/>.</param>
/// <param name="Message">Human-readable explanation.</param>
/// <param name="RawValue">The offending raw value as sent, if any.</param>
public sealed record RecordError(int RowNumber, string? LoanNumber, string? Field, string Code, string Message, string? RawValue = null);

/// <summary>Outcome for one record: either a valid <see cref="Record"/> or a non-empty <see cref="Errors"/> list.</summary>
public sealed record RecordResult(int RowNumber, LoanRecord? Record, IReadOnlyList<RecordError> Errors)
{
    public bool IsValid => Record is not null && Errors.Count == 0;

    public static RecordResult Valid(int rowNumber, LoanRecord record) => new(rowNumber, record, []);

    public static RecordResult Invalid(int rowNumber, IReadOnlyList<RecordError> errors) => new(rowNumber, null, errors);
}

/// <summary>The file as a whole cannot be processed (not CSV/JSON/XML, missing header, wrong root element...).</summary>
public sealed class FileRejectedException(string message, Exception? inner = null) : Exception(message, inner);
