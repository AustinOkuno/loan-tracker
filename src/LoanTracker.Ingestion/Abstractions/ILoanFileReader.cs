namespace LoanTracker.Ingestion.Abstractions;

using LoanTracker.Ingestion.Profiles;

/// <summary>
/// Streams a lender file into validated records. Implementations must stream (never load the whole
/// file in memory) so 1M-row files work, and must yield records in file order.
/// </summary>
public interface ILoanFileReader
{
    /// <exception cref="FileRejectedException">The file cannot be processed at all.</exception>
    IAsyncEnumerable<RecordResult> ReadAsync(Stream file, LenderProfile profile, DateOnly fileDate, CancellationToken cancellationToken = default);
}

/// <summary>Looks up lender mapping profiles (loaded from config/lenders/*.json).</summary>
public interface ILenderProfileProvider
{
    IReadOnlyCollection<LenderProfile> All { get; }

    /// <summary>Case-insensitive lookup by lender code. Returns null for unknown lenders.</summary>
    LenderProfile? Find(string lenderCode);
}
