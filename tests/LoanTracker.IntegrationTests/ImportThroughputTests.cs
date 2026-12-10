namespace LoanTracker.IntegrationTests;

using System.Diagnostics;
using LoanTracker.Api.Contracts;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.IntegrationTests.Infrastructure;
using Xunit.Abstractions;
using static LoanTracker.IntegrationTests.Infrastructure.TestData;

public class ImportThroughputTests(ApiFactory factory, ITestOutputHelper output) : ApiTestBase(factory)
{
    private const int Rows = 50_000;

    [Fact]
    public async Task Import_50kRecords_PersistsAllAndReportsThroughput()
    {
        Reader.Returns(Generate());

        var stopwatch = Stopwatch.StartNew();
        var batch = await ImportAsync("ACB", "ACB_portfolio_big.csv", "big file");
        stopwatch.Stop();

        var rejected = Rows / 50;
        Assert.Equal(ImportStatus.CompletedWithErrors, batch.Status);
        Assert.Equal((Rows, Rows - rejected, rejected, Rows - rejected), (batch.TotalRows, batch.AcceptedRows, batch.RejectedRows, batch.InsertedLoans));
        Assert.Equal(Rows - rejected, (await GetAsync<Paged<LoanSummaryDto>>("/api/loans?pageSize=1")).TotalCount);

        var rowsPerSecond = Rows / stopwatch.Elapsed.TotalSeconds;
        output.WriteLine($"Imported {Rows:N0} records (1-2 policies each, {rejected:N0} rejected) in {stopwatch.ElapsedMilliseconds:N0} ms: {rowsPerSecond:N0} rows/sec end to end");

        // Re-importing the same loans (different file bytes) finds every loan unchanged and rewrites nothing.
        Reader.Returns(Generate());
        stopwatch.Restart();
        var again = await ImportAsync("ACB", "ACB_portfolio_big_2.csv", "big file again");
        stopwatch.Stop();
        Assert.Equal((0, 0, Rows - rejected), (again.InsertedLoans, again.UpdatedLoans, again.UnchangedLoans));
        output.WriteLine($"Re-imported (all unchanged) in {stopwatch.ElapsedMilliseconds:N0} ms: {Rows / stopwatch.Elapsed.TotalSeconds:N0} rows/sec");
    }

    private static IEnumerable<RecordResult> Generate()
    {
        for (var row = 1; row <= Rows; row++)
        {
            if (row % 50 == 0)
            {
                yield return Invalid(row, $"ACB-{row:D7}", (CanonicalField.PropertyZip, ErrorCodes.InvalidZip));
                continue;
            }

            var start = D(2026, 1, 1).AddDays(row % 365);
            PolicyRecord[] policies = row % 3 == 0
                ? [Hazard(start, start.AddYears(1), number: $"HO-{row}"), Flood(start, start.AddYears(1), number: $"FL-{row}")]
                : [Hazard(start, start.AddYears(1), number: $"HO-{row}")];
            yield return Valid(row, Loan($"ACB-{row:D7}", $"Borrower {row}", 150_000m + row, row % 3 == 0 ? "AE" : "X", policies));
        }
    }
}
