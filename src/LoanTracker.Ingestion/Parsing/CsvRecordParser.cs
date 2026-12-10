namespace LoanTracker.Ingestion.Parsing;

using System.Collections.Frozen;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Profiles;

/// <summary>
/// Flat CSV (RFC 4180) with a mandatory header row. Uses CsvHelper's low-level parser: rows are read as
/// string arrays and looked up by header name, with no reflection-based class mapping.
/// </summary>
internal sealed class CsvRecordParser : IRecordParser
{
    private const int ReaderBufferSize = 64 * 1024;

    public FileFormat Format => FileFormat.Csv;

    public async IAsyncEnumerable<RawRecord> ParseAsync(
        Stream stream, LenderProfile profile, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string? badData = null;
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = profile.Csv?.Delimiter ?? ",",
            HasHeaderRecord = true,
            IgnoreBlankLines = true,
            DetectColumnCountChanges = false,
            MissingFieldFound = null,
            // A stray quote inside an unquoted field: keep going and reject just this record.
            BadDataFound = args => badData ??= args.Field,
        };

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, ReaderBufferSize, leaveOpen: true);
        using var parser = new CsvParser(reader, config, leaveOpen: true);

        if (!await ReadAsync(parser).ConfigureAwait(false))
        {
            throw new FileRejectedException("The file is empty; a header row is required.");
        }

        var header = parser.Record ?? [];
        var headerIndex = BuildHeaderIndex(header, profile);
        var rowNumber = 0;

        while (await ReadAsync(parser).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            rowNumber++;
            var row = new CsvRowFields(headerIndex, parser.Record ?? []);

            if (badData is not null)
            {
                yield return RawRecord.Malformed(rowNumber, $"Unescaped quote or bad data near '{Truncate(badData)}'.", row);
                badData = null;
            }
            else if (parser.Count != header.Length)
            {
                yield return RawRecord.Malformed(rowNumber, $"Expected {header.Length} columns but found {parser.Count}.", row);
            }
            else
            {
                yield return new RawRecord(rowNumber, row, []);
            }
        }
    }

    private static async Task<bool> ReadAsync(CsvParser parser)
    {
        try
        {
            return await parser.ReadAsync().ConfigureAwait(false);
        }
        catch (CsvHelperException ex)
        {
            throw new FileRejectedException($"The file is not readable as CSV: {ex.Message}", ex);
        }
    }

    private static FrozenDictionary<string, int> BuildHeaderIndex(string[] header, LenderProfile profile)
    {
        var index = new Dictionary<string, int>(header.Length, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < header.Length; i++)
        {
            index.TryAdd(header[i].Trim(), i);
        }

        var expected = profile.Fields.Values
            .Concat(profile.PolicyGroups.SelectMany(g => g.Fields.Values))
            .SelectMany(sources => sources)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var missing = expected.Where(column => !index.ContainsKey(column)).ToList();
        if (missing.Count > 0)
        {
            throw new FileRejectedException(
                $"The header row is missing column(s) required by lender profile '{profile.Code}': {string.Join(", ", missing)}.");
        }

        return index.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static string Truncate(string value) => value.Length <= 40 ? value : value[..40];
}
