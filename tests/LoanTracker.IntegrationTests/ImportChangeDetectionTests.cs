namespace LoanTracker.IntegrationTests;

using System.Net;
using LoanTracker.Api.Contracts;
using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;
using LoanTracker.Infrastructure.Importing;
using LoanTracker.Infrastructure.Persistence;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static LoanTracker.IntegrationTests.Infrastructure.TestData;

/// <summary>
/// Re-imports skip loans whose content is identical (no new row version), replace policies only for
/// new or changed loans, and stay correct across chunk boundaries.
/// </summary>
public class ImportChangeDetectionTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static readonly PolicyRecord Ho1 = Hazard(D(2026, 6, 1), D(2027, 6, 1), number: "HO-1");
    private static readonly PolicyRecord Fl1 = Flood(D(2026, 6, 1), D(2027, 6, 1), number: "FL-1");

    [Fact]
    public async Task Reimport_IdenticalContent_CountsUnchangedAndDoesNotRewriteRows()
    {
        Reader.Returns(Valid(1, Loan("ACB-1", floodZone: "AE", policies: [Ho1, Fl1])), Valid(2, Loan("ACB-2", policies: Ho1)));
        var first = await ImportAsync("ACB", "day1.csv", "day one");
        var before = await RowVersionsAsync();
        var policiesBefore = await PolicyIdsAsync();

        // Same content in different bytes; the policies even arrive in another order.
        Reader.Returns(Valid(1, Loan("ACB-1", floodZone: "AE", policies: [Fl1, Ho1])), Valid(2, Loan("ACB-2", policies: Ho1)));
        var second = await ImportAsync("ACB", "day2.csv", "day two");

        Assert.Equal((2, 0, 0), (first.InsertedLoans, first.UpdatedLoans, first.UnchangedLoans));
        Assert.Equal((0, 0, 2), (second.InsertedLoans, second.UpdatedLoans, second.UnchangedLoans));
        Assert.Equal(before, await RowVersionsAsync());
        Assert.Equal(policiesBefore, await PolicyIdsAsync());

        // Untouched loans keep pointing at the batch that last changed them.
        var detail = await DetailAsync("ACB-1");
        Assert.Equal(first.Id, detail.LastImportBatchId);
    }

    [Fact]
    public async Task Reimport_OnlyPolicySetChanged_UpdatesLoanAndReplacesPolicies()
    {
        Reader.Returns(Valid(1, Loan("ACB-1", policies: Ho1)), Valid(2, Loan("ACB-2", policies: Ho1)));
        await ImportAsync("ACB", "day1.csv", "day one");

        var renewed = Hazard(D(2026, 6, 1), D(2027, 6, 1), number: "HO-1-RENEWED");
        Reader.Returns(Valid(1, Loan("ACB-1", policies: [renewed])), Valid(2, Loan("ACB-2", policies: Ho1)));
        var second = await ImportAsync("ACB", "day2.csv", "day two");

        Assert.Equal((0, 1, 1), (second.InsertedLoans, second.UpdatedLoans, second.UnchangedLoans));
        var policy = Assert.Single((await DetailAsync("ACB-1")).Policies);
        Assert.Equal("HO-1-RENEWED", policy.PolicyNumber);
        Assert.Equal("HO-1", Assert.Single((await DetailAsync("ACB-2")).Policies).PolicyNumber);
    }

    [Fact]
    public async Task Reimport_PolicyAddedOrRemoved_ReplacesTheWholeSet()
    {
        Reader.Returns(Valid(1, Loan("ACB-1", floodZone: "AE", policies: [Ho1, Fl1])), Valid(2, Loan("ACB-2", policies: Ho1)));
        await ImportAsync("ACB", "day1.csv", "day one");

        var extra = Hazard(D(2027, 6, 1), D(2028, 6, 1), number: "HO-2");
        Reader.Returns(Valid(1, Loan("ACB-1", floodZone: "AE", policies: [Ho1])), Valid(2, Loan("ACB-2", policies: [Ho1, extra])));
        var second = await ImportAsync("ACB", "day2.csv", "day two");

        Assert.Equal((0, 2, 0), (second.InsertedLoans, second.UpdatedLoans, second.UnchangedLoans));
        Assert.Equal(["HO-1"], (await DetailAsync("ACB-1")).Policies.Select(p => p.PolicyNumber));
        Assert.Equal(["HO-1", "HO-2"], (await DetailAsync("ACB-2")).Policies.Select(p => p.PolicyNumber).Order());
        Assert.Equal(CoverageStatus.Missing, (await DetailAsync("ACB-1")).Status);
    }

    [Fact]
    public async Task Reimport_OnlyLoanFieldChanged_UpdatesLoanAndKeepsItsPolicies()
    {
        Reader.Returns(Valid(1, Loan("ACB-1", principal: 200_000m, floodZone: "AE", policies: [Ho1, Fl1])));
        var first = await ImportAsync("ACB", "day1.csv", "day one");

        Factory.Clock.Advance(TimeSpan.FromHours(1));
        Reader.Returns(Valid(1, Loan("ACB-1", principal: 199_000m, floodZone: "AE", policies: [Ho1, Fl1])));
        var second = await ImportAsync("ACB", "day2.csv", "day two");

        Assert.Equal((0, 1, 0), (second.InsertedLoans, second.UpdatedLoans, second.UnchangedLoans));
        var detail = await DetailAsync("ACB-1");
        Assert.Equal(199_000m, detail.PrincipalBalance);
        Assert.Equal(second.Id, detail.LastImportBatchId);
        Assert.NotEqual(first.Id, detail.LastImportBatchId);
        Assert.Equal(["FL-1", "HO-1"], detail.Policies.Select(p => p.PolicyNumber).Order());
    }

    [Fact]
    public async Task Reimport_SameContentLater_IsUnchangedUnlessTheCoverageOutcomeChanged()
    {
        // Ends 2027-01-15: Compliant ("in force") on 12-01 and 12-02, ExpiringSoon from 12-16 (30 days).
        var policy = Hazard(D(2026, 1, 15), D(2027, 1, 15), number: "HO-JAN");
        Reader.Returns(Valid(1, Loan("ACB-1", policies: policy)));
        await ImportAsync("ACB", "day1.csv", "day one");

        Factory.Clock.Advance(TimeSpan.FromDays(1));
        Reader.Returns(Valid(1, Loan("ACB-1", policies: policy)));
        var nextDay = await ImportAsync("ACB", "day2.csv", "day two");
        Assert.Equal((0, 0, 1), (nextDay.InsertedLoans, nextDay.UpdatedLoans, nextDay.UnchangedLoans));

        Factory.Clock.Advance(TimeSpan.FromDays(20));
        Reader.Returns(Valid(1, Loan("ACB-1", policies: policy)));
        var later = await ImportAsync("ACB", "day3.csv", "day three");
        Assert.Equal((0, 1, 0), (later.InsertedLoans, later.UpdatedLoans, later.UnchangedLoans));
        Assert.Equal(CoverageStatus.ExpiringSoon, (await DetailAsync("ACB-1")).Status);
    }

    [Fact]
    public async Task Reimport_NextDay_CountsDateRelativeReasonsAsChanged()
    {
        // The stored reason says "ends in N days", so an expiring loan's outcome changes every day.
        var expiring = Hazard(D(2025, 12, 20), D(2026, 12, 20), number: "HO-EXP");
        Reader.Returns(Valid(1, Loan("ACB-1", policies: expiring)));
        await ImportAsync("ACB", "day1.csv", "day one");

        Factory.Clock.Advance(TimeSpan.FromDays(1));
        Reader.Returns(Valid(1, Loan("ACB-1", policies: expiring)));
        var nextDay = await ImportAsync("ACB", "day2.csv", "day two");

        Assert.Equal((0, 1, 0), (nextDay.InsertedLoans, nextDay.UpdatedLoans, nextDay.UnchangedLoans));
        Assert.Equal("Hazard policy HO-EXP ends in 18 days with no renewal on file", (await DetailAsync("ACB-1")).Reason);
    }

    [Fact]
    public async Task Import_SpanningSeveralChunks_CountsAndPersistsEveryRow_AndRejectsDuplicatesAcrossChunks()
    {
        const int Rows = (ImportService.ChunkSize * 2) + 7;
        var duplicateRow = ImportService.ChunkSize + 3; // in the second chunk, duplicates row 5 of the first

        IEnumerable<RecordResult> File(decimal principalBump)
        {
            for (var row = 1; row <= Rows; row++)
            {
                var number = row == duplicateRow ? "ACB-0000005" : $"ACB-{row:D7}";
                var principal = 100_000m + (row % 10 == 0 ? principalBump : 0);
                yield return Valid(row, Loan(number, principal: principal, policies: Hazard(D(2026, 6, 1), D(2027, 6, 1), number: $"HO-{row}")));
            }
        }

        Reader.Returns(File(0));
        var first = await ImportAsync("ACB", "big1.csv", "big one");

        Assert.Equal((Rows, Rows - 1, 1), (first.TotalRows, first.AcceptedRows, first.RejectedRows));
        Assert.Equal((Rows - 1, 0, 0), (first.InsertedLoans, first.UpdatedLoans, first.UnchangedLoans));
        Assert.Equal(new Dictionary<string, int> { [ErrorCodes.DuplicateLoan] = 1 }, first.ErrorsByCode);
        var errors = await GetAsync<Paged<ImportErrorDto>>($"/api/imports/{first.Id}/errors");
        Assert.Equal(duplicateRow, Assert.Single(errors.Items).RowNumber);
        Assert.Equal(Rows - 1, (await GetAsync<Paged<LoanSummaryDto>>("/api/loans?pageSize=1")).TotalCount);
        Assert.Equal(Rows - 1, await CountPoliciesAsync());
        Assert.Equal("HO-5", Assert.Single((await DetailAsync("ACB-0000005")).Policies).PolicyNumber);

        // Every 10th loan changes; the rest are unchanged, in every chunk.
        Reader.Returns(File(-1_000m));
        var second = await ImportAsync("ACB", "big2.csv", "big two");
        var changed = Enumerable.Range(1, Rows).Count(r => r % 10 == 0 && r != duplicateRow);
        Assert.Equal((0, changed, Rows - 1 - changed), (second.InsertedLoans, second.UpdatedLoans, second.UnchangedLoans));
        Assert.Equal(Rows - 1, await CountPoliciesAsync());
        Assert.Equal(99_000m, (await DetailAsync($"ACB-{ImportService.ChunkSize * 2:D7}")).PrincipalBalance);
    }

    [Fact]
    public async Task Import_DatabaseFailsMidFile_MarksBatchFailedWithoutHanging()
    {
        // A borrower name longer than the column makes one chunk's COPY fail while the reader still has
        // chunks to produce; the import must stop instead of waiting on a full channel. Chunks other
        // writers already committed stay applied (transaction per chunk), and the counters match them.
        IEnumerable<RecordResult> File()
        {
            for (var row = 1; row <= ImportService.ChunkSize * 8; row++)
            {
                yield return Valid(row, Loan($"ACB-{row:D7}", borrower: row == 1 ? new string('x', ColumnLengths.BorrowerName + 1) : "Ana Ruiz"));
            }
        }

        Reader.Returns(File());
        using var response = await UploadAsync("ACB", "broken.csv", "broken").WaitAsync(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

        var history = await GetAsync<Paged<ImportBatchDto>>("/api/imports");
        var batch = Assert.Single(history.Items);
        Assert.Equal(ImportStatus.Failed, batch.Status);
        Assert.Equal("Unexpected error while importing (PostgresException).", batch.FailureReason);

        var stored = (await GetAsync<Paged<LoanSummaryDto>>("/api/loans?pageSize=1")).TotalCount;
        Assert.Equal(batch.InsertedLoans, stored);
        Assert.True(stored < ImportService.ChunkSize * 8, $"{stored} loans stored");
        Assert.DoesNotContain((await GetAsync<Paged<LoanSummaryDto>>("/api/loans?search=ACB-0000001&pageSize=200")).Items, l => l.LoanNumber == "ACB-0000001");
    }

    private async Task<LoanDetailDto> DetailAsync(string loanNumber)
    {
        var loans = await GetAsync<Paged<LoanSummaryDto>>($"/api/loans?search={loanNumber}");
        var loan = Assert.Single(loans.Items, l => l.LoanNumber == loanNumber);
        return await GetAsync<LoanDetailDto>($"/api/loans/{loan.Id}");
    }

    /// <summary>(id, xmin) per loan: xmin changes whenever PostgreSQL writes a new row version.</summary>
    private async Task<List<string>> RowVersionsAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LoanTrackerDbContext>();
        return await db.Database.SqlQueryRaw<string>("SELECT id::text || ':' || xmin::text AS \"Value\" FROM loans ORDER BY id").ToListAsync();
    }

    private async Task<List<long>> PolicyIdsAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LoanTrackerDbContext>();
        return await db.InsurancePolicies.OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();
    }

    private async Task<int> CountPoliciesAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LoanTrackerDbContext>();
        return await db.InsurancePolicies.CountAsync();
    }
}
