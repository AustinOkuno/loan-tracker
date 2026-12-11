namespace LoanTracker.UnitTests.Ingestion;

using System.Diagnostics;
using System.Globalization;
using System.Text;
using LoanTracker.Ingestion;
using LoanTracker.Ingestion.Parsing;
using Xunit.Abstractions;
using static LoanTracker.UnitTests.Ingestion.IngestionTestData;

/// <summary>
/// Large inputs are generated lazily by <see cref="GeneratedStream"/>, so the test itself never holds
/// the file in memory and any growth would come from the parser. Throughput is logged, not asserted.
/// </summary>
/// <summary>
/// Runs alone: the flat-memory assertion reads the process-wide heap, so tests allocating in parallel
/// classes would be counted as growth (this made CI fail with 18 MB "growth" on a 2-core runner).
/// </summary>
[Collection(MemorySensitive.Name)]
public class StreamingTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Csv_200k_rows_stream_through_the_full_pipeline()
    {
        const int rows = 200_000;
        var header = "LOAN_NO,BORROWER_NAME,PROP_ADDR,PROP_CITY,PROP_ST,PROP_ZIP,LOAN_TYPE,ORIG_AMT,CUR_PRIN_BAL,ORIG_DT,MAT_DT,FLOOD_ZONE," +
                     "HAZ_CARRIER,HAZ_POLICY_NO,HAZ_COV_AMT,HAZ_EFF_DT,HAZ_EXP_DT,HAZ_CXL_DT,FLD_CARRIER,FLD_POLICY_NO,FLD_COV_AMT,FLD_EFF_DT,FLD_EXP_DT,FLD_CXL_DT";
        var lines = Enumerable.Range(1, rows).Select(i => string.Create(CultureInfo.InvariantCulture,
            $"ACB-{i:D7},Borrower {i},{i} Commerce St,San Antonio,TX,78207,CONV,\"$245,000.00\",\"$198,431.22\",03/15/2019,04/01/2049,AE," +
            $"Lone Star Mutual,HO-{i},\"$260,000.00\",03/01/2026,03/01/2027,,Riverbend Flood,FL-{i},\"$200,000.00\",01/01/2026,01/01/2027,"));
        await using var stream = new GeneratedStream(lines.Prepend(header));

        var (valid, total, elapsed) = await CountAsync(stream, "ACB");

        Assert.Equal(rows, total);
        Assert.Equal(rows, valid);
        Log("CSV", rows, stream.BytesProduced, elapsed);
    }

    [Fact]
    public async Task Json_1m_records_parse_in_flat_memory()
    {
        const int records = 1_000_000;
        var lines = Enumerable.Range(1, records).Select(i => string.Create(CultureInfo.InvariantCulture,
            $$"""{{(i == 1 ? "" : ",")}}{"loanId":"HC-{{i}}","borrower":{"firstName":"A","lastName":"B"},"originalAmount":310000.00,"insurance":[{"type":"FLOOD","dwellingCoverage":250000}]}"""));
        await using var stream = new GeneratedStream(lines.Prepend("""{"institution":"HCFCU","loans":[""").Append("]}"));

        var parsed = 0;
        long baseline = 0;
        var stopwatch = Stopwatch.StartNew();
        await foreach (var record in new JsonRecordParser().ParseAsync(stream, Profile("HCFCU"), CancellationToken.None))
        {
            parsed++;
            if (parsed == 10_000)
            {
                baseline = GC.GetTotalMemory(forceFullCollection: true);
            }
        }

        stopwatch.Stop();
        var growth = GC.GetTotalMemory(forceFullCollection: true) - baseline;

        Assert.Equal(records, parsed);
        // Retained memory must not scale with the file (~150 MB here); allow generous slack for runtime noise.
        Assert.True(growth < 16 * 1024 * 1024, $"Heap grew by {growth:N0} bytes while streaming.");
        Log("JSON (parse only)", records, stream.BytesProduced, stopwatch.Elapsed);
        output.WriteLine($"Retained heap growth after 10k records: {growth / 1024.0:N0} KB");
    }

    [Fact]
    public async Task Xml_100k_records_stream_through_the_full_pipeline()
    {
        const int records = 100_000;
        var lines = Enumerable.Range(1, records).Select(i => string.Create(CultureInfo.InvariantCulture, $"""
            <Loan number="GCS-{i}" type="C"><Borrower>Borrower {i}</Borrower>
            <Property><Street>{i} Ocean Dr</Street><City>Corpus Christi</City><State>TX</State><Zip>78401</Zip><FloodZone>VE</FloodZone></Property>
            <Balances original="185000.00" current="161220.75"/><Dates originated="20180702" matures="20480801"/>
            <Coverages><Coverage kind="HZ" carrier="Gulf States" policy="P-{i}" amount="190000" effective="20260702" expires="20270702" cancelled=""/></Coverages></Loan>
            """));
        await using var stream = new GeneratedStream(
            lines.Prepend("""<?xml version="1.0" encoding="utf-8"?><LoanPortfolio xmlns="urn:gulfcoastsavings:portfolio:v2">""").Append("</LoanPortfolio>"));

        var (valid, total, elapsed) = await CountAsync(stream, "GCS");

        Assert.Equal(records, total);
        Assert.Equal(records, valid);
        Log("XML", records, stream.BytesProduced, elapsed);
    }

    private static async Task<(int Valid, int Total, TimeSpan Elapsed)> CountAsync(Stream stream, string lender)
    {
        var profile = Profile(lender);
        var stopwatch = Stopwatch.StartNew();
        int valid = 0, total = 0;
        await foreach (var result in new LoanFileReader().ReadAsync(stream, profile, FileDate))
        {
            total++;
            if (result.IsValid)
            {
                valid++;
            }
        }

        return (valid, total, stopwatch.Elapsed);
    }

    private void Log(string format, int rows, long bytes, TimeSpan elapsed) =>
        output.WriteLine(
            $"{format}: {rows:N0} records, {bytes / 1048576.0:N1} MB in {elapsed.TotalSeconds:N2} s = " +
            $"{rows / elapsed.TotalSeconds:N0} records/s ({bytes / 1048576.0 / elapsed.TotalSeconds:N1} MB/s)");

    /// <summary>A read-only stream that encodes lines on demand (newline-separated, UTF-8).</summary>
    private sealed class GeneratedStream(IEnumerable<string> lines) : Stream
    {
        private readonly IEnumerator<string> _lines = lines.GetEnumerator();
        private byte[] _pending = [];
        private int _offset;

        public long BytesProduced { get; private set; }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => BytesProduced; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var written = 0;
            while (written < buffer.Length)
            {
                if (_offset == _pending.Length)
                {
                    if (!_lines.MoveNext())
                    {
                        break;
                    }

                    _pending = Encoding.UTF8.GetBytes(_lines.Current + "\n");
                    _offset = 0;
                }

                var count = Math.Min(buffer.Length - written, _pending.Length - _offset);
                _pending.AsSpan(_offset, count).CopyTo(buffer[written..]);
                _offset += count;
                written += count;
            }

            BytesProduced += written;
            return written;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Read(buffer.Span));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Task.FromResult(Read(buffer, offset, count));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _lines.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MemorySensitive
{
    public const string Name = "memory-sensitive";
}
