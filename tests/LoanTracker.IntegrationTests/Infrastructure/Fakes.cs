namespace LoanTracker.IntegrationTests.Infrastructure;

using System.Runtime.CompilerServices;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Profiles;

/// <summary>Stands in for the real parsers: yields whatever the current test scripted, ignoring file content.</summary>
public sealed class FakeLoanFileReader : ILoanFileReader
{
    private Func<IAsyncEnumerable<RecordResult>> _script = Empty;

    public DateOnly? LastFileDate { get; private set; }

    public void Returns(params RecordResult[] results) => _script = () => ToAsync(results);

    public void Returns(IEnumerable<RecordResult> results) => _script = () => ToAsync(results);

    /// <summary>Yields <paramref name="before"/> and then fails the whole file.</summary>
    public void Rejects(string reason, params RecordResult[] before) => _script = () => ThenThrow(before, reason);

    public void Reset() => _script = Empty;

    public async IAsyncEnumerable<RecordResult> ReadAsync(
        Stream file, LenderProfile profile, DateOnly fileDate, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        LastFileDate = fileDate;
        // Drain the stream like a real parser would, to exercise the hashing/seek path.
        await file.CopyToAsync(Stream.Null, cancellationToken);
        await foreach (var result in _script().WithCancellation(cancellationToken))
        {
            yield return result;
        }
    }

    private static async IAsyncEnumerable<RecordResult> Empty()
    {
        await Task.CompletedTask;
        yield break;
    }

    private static async IAsyncEnumerable<RecordResult> ToAsync(IEnumerable<RecordResult> results)
    {
        await Task.CompletedTask;
        foreach (var result in results)
        {
            yield return result;
        }
    }

    private static async IAsyncEnumerable<RecordResult> ThenThrow(IEnumerable<RecordResult> results, string reason)
    {
        await foreach (var result in ToAsync(results))
        {
            yield return result;
        }

        throw new FileRejectedException(reason);
    }
}

public sealed class FakeLenderProfileProvider : ILenderProfileProvider
{
    private static readonly Dictionary<string, IReadOnlyList<string>> NoFields = [];

    public IReadOnlyCollection<LenderProfile> All { get; } =
    [
        new LenderProfile { Code = "ACB", Name = "Alamo Community Bank", Format = FileFormat.Csv, Fields = NoFields },
        new LenderProfile { Code = "HCFCU", Name = "Hill Country Federal Credit Union", Format = FileFormat.Json, Fields = NoFields },
        new LenderProfile { Code = "GCS", Name = "Gulf Coast Savings", Format = FileFormat.Xml, Fields = NoFields },
    ];

    public LenderProfile? Find(string lenderCode)
        => All.FirstOrDefault(p => string.Equals(p.Code, lenderCode, StringComparison.OrdinalIgnoreCase));
}
