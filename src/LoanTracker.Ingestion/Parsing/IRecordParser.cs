namespace LoanTracker.Ingestion.Parsing;

using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Profiles;

/// <summary>Streams raw records out of one file format. Implementations are stateless and thread-safe.</summary>
internal interface IRecordParser
{
    FileFormat Format { get; }

    /// <summary>Yields records in file order without buffering the file. Leaves <paramref name="stream"/> open.</summary>
    /// <exception cref="FileRejectedException">The file is unreadable as this format.</exception>
    IAsyncEnumerable<RawRecord> ParseAsync(Stream stream, LenderProfile profile, CancellationToken cancellationToken);
}
