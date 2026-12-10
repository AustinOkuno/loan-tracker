namespace LoanTracker.Ingestion.Parsing;

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Profiles;

/// <summary>
/// Streams the records array of a JSON document (e.g. <c>{"loans": [ ... ]}</c>) without parsing the
/// whole document: a <see cref="Utf8JsonReader"/> walks a pooled, refillable buffer until it finds
/// <see cref="JsonOptions.RecordsPath"/>, then materializes one array element at a time. Memory is
/// bounded by the largest single record, not the file.
/// </summary>
internal sealed class JsonRecordParser(int initialBufferSize = 64 * 1024) : IRecordParser
{
    public FileFormat Format => FileFormat.Json;

    public async IAsyncEnumerable<RawRecord> ParseAsync(
        Stream stream, LenderProfile profile, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var options = profile.Json ?? throw new InvalidOperationException($"Lender profile '{profile.Code}' has no 'json' section.");
        var scanner = new RecordArrayScanner(options.RecordsPath);
        var extractor = new JsonRecordExtractor(profile, options);
        var batch = new List<RawRecord>();
        var buffer = ArrayPool<byte>.Shared.Rent(initialBufferSize);
        var buffered = 0;
        var totalRead = 0L;

        try
        {
            while (true)
            {
                if (buffered == buffer.Length)
                {
                    // One record is larger than the buffer: grow it (rare, records are small).
                    var larger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                    buffer.AsSpan(0, buffered).CopyTo(larger);
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = larger;
                }

                var read = await stream.ReadAsync(buffer.AsMemory(buffered), cancellationToken).ConfigureAwait(false);
                buffered += read;
                totalRead += read;
                var isFinalBlock = read == 0;

                if (isFinalBlock && totalRead == 0)
                {
                    throw new FileRejectedException("The file is empty.");
                }

                var consumed = scanner.Scan(buffer.AsSpan(0, buffered), isFinalBlock, extractor, batch);
                foreach (var record in batch)
                {
                    yield return record;
                }

                batch.Clear();
                if (scanner.IsComplete)
                {
                    yield break;
                }

                if (isFinalBlock)
                {
                    throw new FileRejectedException($"The JSON ended before the '{options.RecordsPath}' array was closed.");
                }

                buffer.AsSpan(consumed, buffered - consumed).CopyTo(buffer);
                buffered -= consumed;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Resumable token-level state machine. Each call consumes as many complete tokens/records from the
    /// buffer as possible and reports how many bytes it used; the caller keeps the rest for next time.
    /// </summary>
    private sealed class RecordArrayScanner(string recordsPath)
    {
        private readonly string[] _segments = recordsPath.Split('.');
        private JsonReaderState _state = new(new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        private Phase _phase = Phase.Root;
        private int _matched;
        private int _rowNumber;
        private bool _bomChecked;

        private enum Phase { Root, Seek, ExpectValue, Records, Complete }

        public bool IsComplete => _phase == Phase.Complete;

        public int Scan(ReadOnlySpan<byte> data, bool isFinalBlock, JsonRecordExtractor extractor, List<RawRecord> output)
        {
            var offset = 0;
            if (!_bomChecked)
            {
                if (data.Length < 3 && !isFinalBlock)
                {
                    return 0;
                }

                offset = data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? 3 : 0;
                _bomChecked = true;
            }

            var reader = new Utf8JsonReader(data[offset..], isFinalBlock, _state);
            try
            {
                while (_phase != Phase.Complete)
                {
                    if (_phase == Phase.Records)
                    {
                        if (!TryReadRecord(ref reader, extractor, output))
                        {
                            break;
                        }

                        continue;
                    }

                    if (!reader.Read())
                    {
                        break;
                    }

                    Advance(ref reader);
                }
            }
            catch (JsonException ex)
            {
                throw new FileRejectedException($"The file is not valid JSON: {ex.Message}", ex);
            }

            if (isFinalBlock && _phase is Phase.Root or Phase.Seek)
            {
                throw new FileRejectedException($"The JSON has no '{recordsPath}' array.");
            }

            _state = reader.CurrentState;
            return offset + (int)reader.BytesConsumed;
        }

        private void Advance(ref Utf8JsonReader reader)
        {
            switch (_phase)
            {
                case Phase.Root:
                    if (reader.TokenType != JsonTokenType.StartObject)
                    {
                        throw new FileRejectedException($"Expected a JSON object at the root but found {reader.TokenType}.");
                    }

                    _phase = Phase.Seek;
                    break;

                case Phase.Seek:
                    if (reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == _matched + 1 &&
                        reader.ValueTextEquals(_segments[_matched]))
                    {
                        _phase = Phase.ExpectValue;
                    }
                    else if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == _matched)
                    {
                        throw new FileRejectedException($"The JSON has no '{recordsPath}' array.");
                    }

                    break;

                case Phase.ExpectValue:
                    var isLast = _matched == _segments.Length - 1;
                    var expected = isLast ? JsonTokenType.StartArray : JsonTokenType.StartObject;
                    if (reader.TokenType != expected)
                    {
                        throw new FileRejectedException(
                            $"'{string.Join('.', _segments[..(_matched + 1)])}' must be {(isLast ? "an array" : "an object")} but is {reader.TokenType}.");
                    }

                    _matched++;
                    _phase = isLast ? Phase.Records : Phase.Seek;
                    break;
            }
        }

        /// <returns>false when more data is needed (the reader is rewound to the record start).</returns>
        private bool TryReadRecord(ref Utf8JsonReader reader, JsonRecordExtractor extractor, List<RawRecord> output)
        {
            var checkpoint = reader;
            if (!reader.Read())
            {
                return false;
            }

            if (reader.TokenType == JsonTokenType.EndArray)
            {
                _phase = Phase.Complete;
                return true;
            }

            if (!JsonDocument.TryParseValue(ref reader, out var document))
            {
                reader = checkpoint;
                return false;
            }

            using (document)
            {
                output.Add(extractor.Extract(document.RootElement, ++_rowNumber));
            }

            return true;
        }
    }
}

/// <summary>Pulls the profile's source paths out of one JSON record element.</summary>
internal sealed class JsonRecordExtractor(LenderProfile profile, JsonOptions options)
{
    private readonly SourcePath[] _loanPaths = SourcePath.ForLoan(profile);
    private readonly SourcePath[] _policyPaths = SourcePath.ForPolicy(profile);
    private readonly SourcePath _policiesPath = new(options.PoliciesPath);

    public RawRecord Extract(JsonElement record, int rowNumber)
    {
        if (record.ValueKind != JsonValueKind.Object)
        {
            return RawRecord.Malformed(rowNumber, $"Record is a JSON {record.ValueKind}, expected an object.");
        }

        var fields = new Dictionary<string, string?>(_loanPaths.Length, StringComparer.Ordinal);
        if (!TryExtract(record, _loanPaths, fields, out var problem))
        {
            return RawRecord.Malformed(rowNumber, problem, fields);
        }

        var (policiesNode, _) = Resolve(record, _policiesPath.Segments);
        var policies = new List<IReadOnlyDictionary<string, string?>>();
        switch (policiesNode.ValueKind)
        {
            case JsonValueKind.Undefined or JsonValueKind.Null:
                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var node in policiesNode.EnumerateArray())
                {
                    var policy = new Dictionary<string, string?>(_policyPaths.Length, StringComparer.Ordinal);
                    if (node.ValueKind is not JsonValueKind.Object and not JsonValueKind.Null)
                    {
                        return RawRecord.Malformed(rowNumber, $"'{_policiesPath.Path}[{index}]' is a JSON {node.ValueKind}, expected an object.", fields);
                    }

                    if (node.ValueKind == JsonValueKind.Object && !TryExtract(node, _policyPaths, policy, out problem))
                    {
                        return RawRecord.Malformed(rowNumber, $"'{_policiesPath.Path}[{index}]': {problem}", fields);
                    }

                    // A null entry yields an all-blank policy, which the mapper skips but still counts for Policies[i].
                    policies.Add(policy);
                    index++;
                }

                break;
            default:
                return RawRecord.Malformed(rowNumber, $"'{_policiesPath.Path}' is a JSON {policiesNode.ValueKind}, expected an array.", fields);
        }

        return new RawRecord(rowNumber, fields, policies);
    }

    private static bool TryExtract(JsonElement node, SourcePath[] paths, Dictionary<string, string?> into, [NotNullWhen(false)] out string? problem)
    {
        foreach (var path in paths)
        {
            var (value, error) = Resolve(node, path.Segments);
            if (error is not null)
            {
                problem = $"{error} (path '{path.Path}').";
                return false;
            }

            switch (value.ValueKind)
            {
                case JsonValueKind.String:
                    into[path.Path] = value.GetString();
                    break;
                case JsonValueKind.Number:
                    into[path.Path] = value.GetRawText();
                    break;
                case JsonValueKind.True or JsonValueKind.False:
                    into[path.Path] = value.ValueKind == JsonValueKind.True ? "true" : "false";
                    break;
                case JsonValueKind.Object or JsonValueKind.Array:
                    problem = $"'{path.Path}' is a JSON {value.ValueKind}, expected a value.";
                    return false;
                default:
                    into[path.Path] = null;
                    break;
            }
        }

        problem = null;
        return true;
    }

    /// <summary>Walks a dotted path. Missing or null intermediates mean "absent"; a scalar intermediate is a structural error.</summary>
    private static (JsonElement Value, string? Error) Resolve(JsonElement node, string[] segments)
    {
        var current = node;
        for (var i = 0; i < segments.Length; i++)
        {
            if (current.ValueKind == JsonValueKind.Null)
            {
                return (default, null);
            }

            if (current.ValueKind != JsonValueKind.Object)
            {
                return (default, $"'{segments[i - 1]}' is a JSON {current.ValueKind}, expected an object");
            }

            if (!current.TryGetProperty(segments[i], out current))
            {
                return (default, null);
            }
        }

        return (current, null);
    }
}
