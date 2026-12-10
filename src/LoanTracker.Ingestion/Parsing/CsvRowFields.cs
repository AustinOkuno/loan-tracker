namespace LoanTracker.Ingestion.Parsing;

using System.Collections;

/// <summary>
/// Read-only view of one CSV row keyed by header name. Shares the header index across rows so a row
/// costs only the string[] CsvHelper already allocates, not a dictionary per row.
/// </summary>
internal sealed class CsvRowFields(IReadOnlyDictionary<string, int> headerIndex, string[] row) : IReadOnlyDictionary<string, string?>
{
    public int Count => headerIndex.Count;

    public IEnumerable<string> Keys => headerIndex.Keys;

    public IEnumerable<string?> Values => headerIndex.Values.Select(i => i < row.Length ? row[i] : null);

    public string? this[string key] => TryGetValue(key, out var value) ? value : throw new KeyNotFoundException(key);

    public bool ContainsKey(string key) => TryGetValue(key, out _);

    public bool TryGetValue(string key, out string? value)
    {
        if (headerIndex.TryGetValue(key, out var index) && index < row.Length)
        {
            value = row[index];
            return true;
        }

        value = null;
        return false;
    }

    public IEnumerator<KeyValuePair<string, string?>> GetEnumerator() =>
        headerIndex.Select(h => new KeyValuePair<string, string?>(h.Key, h.Value < row.Length ? row[h.Value] : null)).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
