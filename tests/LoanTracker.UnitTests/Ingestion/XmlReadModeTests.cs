namespace LoanTracker.UnitTests.Ingestion;

using LoanTracker.Ingestion.Abstractions;
using static LoanTracker.UnitTests.Ingestion.IngestionTestData;

/// <summary>
/// The XML parser reads local streams (FileStream/MemoryStream) synchronously and anything else
/// asynchronously. Both paths must produce identical results, including for broken files.
/// </summary>
public class XmlReadModeTests
{
    [Fact]
    public async Task GoldenSample_SameResultsSyncAndAsync()
    {
        var bytes = await File.ReadAllBytesAsync(Path.Combine(SamplesDirectory, "GCS_PORTFOLIO_20261201.xml"));
        var profile = Profile("GCS");

        var sync = await ReadAllAsync(new MemoryStream(bytes), profile);
        var async = await ReadAllAsync(new NonSeekableStream(bytes), profile);

        Assert.NotEmpty(sync);
        Assert.Equal(Describe(sync), Describe(async));
    }

    [Fact]
    public async Task TruncatedFile_IsRejectedOnBothPaths()
    {
        var xml = """<LoanPortfolio><Loan number="GCS-1"><Borrower>Ana</Borrower></Loan><Loan number="GCS-2"><Borr""";
        var bytes = System.Text.Encoding.UTF8.GetBytes(xml);
        var profile = Profile("GCS");

        var sync = await Assert.ThrowsAsync<FileRejectedException>(() => ReadAllAsync(new MemoryStream(bytes), profile));
        var async = await Assert.ThrowsAsync<FileRejectedException>(() => ReadAllAsync(new NonSeekableStream(bytes), profile));

        Assert.StartsWith("The file is not well-formed XML", sync.Message, StringComparison.Ordinal);
        Assert.Equal(sync.Message, async.Message);
    }

    private static string[] Describe(IEnumerable<RecordResult> results) =>
        [.. results.Select(r => $"{r.RowNumber}|{r.Record?.LoanNumber}|{r.Record?.PrincipalBalance}|{r.Record?.Policies.Count}|" +
            string.Join(",", r.Errors.Select(e => $"{e.Field}:{e.Code}")))];

    /// <summary>Stands in for a request body: forward-only, so the parser takes the async path.</summary>
    private sealed class NonSeekableStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new InvalidOperationException("Synchronous reads are not allowed on this stream.");

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            _inner.ReadAsync(buffer, cancellationToken);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            _inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
