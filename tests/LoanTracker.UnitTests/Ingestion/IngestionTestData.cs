namespace LoanTracker.UnitTests.Ingestion;

using System.Text;
using LoanTracker.Ingestion;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Parsing;
using LoanTracker.Ingestion.Profiles;

internal static class IngestionTestData
{
    /// <summary>The as-of date of every sample file.</summary>
    public static readonly DateOnly FileDate = new(2026, 12, 1);

    private static readonly Lazy<string> RepoRoot = new(() =>
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "LoanTracker.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Could not find the repository root (LoanTracker.sln).");
    });

    public static string SamplesDirectory => Path.Combine(RepoRoot.Value, "samples");

    /// <summary>The shipped profile, loaded from the build output exactly as the app loads it.</summary>
    public static LenderProfile Profile(string code) =>
        LenderProfileLoader.LoadFile(Path.Combine(IngestionOptions.DefaultProfilesPath, code + ".json"));

    public static MemoryStream Utf8(string content) => new(Encoding.UTF8.GetBytes(content));

    public static async Task<List<RecordResult>> ReadAllAsync(Stream stream, LenderProfile profile, DateOnly? fileDate = null)
    {
        var results = new List<RecordResult>();
        await foreach (var result in new LoanFileReader().ReadAsync(stream, profile, fileDate ?? FileDate))
        {
            results.Add(result);
        }

        return results;
    }

    public static Task<List<RecordResult>> ReadAllAsync(string content, LenderProfile profile, DateOnly? fileDate = null) =>
        ReadAllAsync(Utf8(content), profile, fileDate);

    internal static async Task<List<RawRecord>> ParseAllAsync(IRecordParser parser, string content, LenderProfile profile)
    {
        var records = new List<RawRecord>();
        await foreach (var record in parser.ParseAsync(Utf8(content), profile, CancellationToken.None))
        {
            records.Add(record);
        }

        return records;
    }

    /// <summary>Compact, comparable view of an error set: "row|field|code".</summary>
    public static string[] Keys(IEnumerable<RecordResult> results) =>
        [.. results.SelectMany(r => r.Errors).Select(e => $"{e.RowNumber}|{e.Field}|{e.Code}").Order(StringComparer.Ordinal)];
}
