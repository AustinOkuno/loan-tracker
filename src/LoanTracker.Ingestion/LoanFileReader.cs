namespace LoanTracker.Ingestion;

using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Parsing;
using LoanTracker.Ingestion.Profiles;
using LoanTracker.Ingestion.Validation;

/// <summary>
/// Parse → map → validate pipeline. Picks the streaming parser for the profile's format and yields one
/// <see cref="RecordResult"/> per record, in file order. Stateless and thread-safe; per-file state
/// (duplicate detection) lives in the enumeration.
/// </summary>
public sealed class LoanFileReader : ILoanFileReader
{
    private readonly FrozenDictionary<FileFormat, IRecordParser> _parsers;

    public LoanFileReader()
        : this([new CsvRecordParser(), new JsonRecordParser(), new XmlRecordParser()])
    {
    }

    internal LoanFileReader(IEnumerable<IRecordParser> parsers)
    {
        _parsers = parsers.ToFrozenDictionary(p => p.Format);
    }

    public async IAsyncEnumerable<RecordResult> ReadAsync(
        Stream file, LenderProfile profile, DateOnly fileDate, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(profile);

        // Profiles from the provider are already valid; this guards hand-built ones (tests, tools) cheaply.
        LenderProfileValidator.Validate(profile);

        if (!_parsers.TryGetValue(profile.Format, out var parser))
        {
            throw new NotSupportedException($"No parser registered for format '{profile.Format}'.");
        }

        var mapper = new LoanRecordMapper(profile, fileDate);
        await foreach (var raw in parser.ParseAsync(file, profile, cancellationToken).ConfigureAwait(false))
        {
            yield return mapper.Map(raw);
        }
    }
}
