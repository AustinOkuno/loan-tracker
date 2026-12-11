namespace LoanTracker.IntegrationTests;

using System.Net;
using System.Net.Http.Json;
using LoanTracker.Api.Contracts;
using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using static LoanTracker.IntegrationTests.Infrastructure.TestData;

public class ImportEndpointTests(ApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Upload_MixedFile_StoresLoansPoliciesAndErrors()
    {
        Reader.Returns(
            Valid(1, Loan("ACB-1", policies: Hazard(D(2026, 3, 1), D(2027, 3, 1)))),
            Invalid(2, "ACB-2", (CanonicalField.PropertyZip, ErrorCodes.InvalidZip), (CanonicalField.OriginationDate, ErrorCodes.InvalidDate)),
            Valid(3, Loan("ACB-3", floodZone: "AE", policies: [Hazard(D(2026, 3, 1), D(2027, 3, 1)), Flood(D(2025, 12, 20), D(2026, 12, 20))])),
            Invalid(4, null, (CanonicalField.LoanNumber, ErrorCodes.Required)),
            Valid(5, Loan("ACB-5")));

        using var response = await UploadAsync("ACB", "ACB_portfolio_20261201.csv", "file one");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var batch = (await response.Content.ReadFromJsonAsync<ImportBatchDto>(Json))!;
        Assert.Equal($"/api/imports/{batch.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(ImportStatus.CompletedWithErrors, batch.Status);
        Assert.Equal(("ACB", "Alamo Community Bank", FileFormat.Csv), (batch.LenderCode, batch.LenderName, batch.Format));
        Assert.Equal("ACB_portfolio_20261201.csv", batch.FileName);
        Assert.Equal((5, 3, 2, 3, 0), (batch.TotalRows, batch.AcceptedRows, batch.RejectedRows, batch.InsertedLoans, batch.UpdatedLoans));
        Assert.Equal(0.4, batch.ErrorRate);
        Assert.Equal(new Dictionary<string, int> { ["INVALID_ZIP"] = 1, ["INVALID_DATE"] = 1, ["REQUIRED"] = 1 }, batch.ErrorsByCode);
        Assert.Equal(ApiFactory.DefaultNow, batch.ReceivedAt);
        Assert.NotNull(batch.CompletedAt);
        Assert.Null(batch.FailureReason);
        Assert.Equal(Factory.Today, Reader.LastFileDate);

        var loans = await GetAsync<Paged<LoanSummaryDto>>("/api/loans?sort=loanNumber");
        Assert.Equal(["ACB-1", "ACB-3", "ACB-5"], loans.Items.Select(l => l.LoanNumber));
        Assert.Equal(CoverageStatus.Missing, loans.Items[2].Status);

        var detail = await GetAsync<LoanDetailDto>($"/api/loans/{loans.Items[1].Id}");
        Assert.Equal(2, detail.Policies.Count);
        Assert.Equal(batch.Id, detail.LastImportBatchId);
        Assert.Equal(CoverageStatus.ExpiringSoon, detail.Status);
        Assert.Equal(D(2026, 12, 20), detail.CoverageEndsOn);
        Assert.Equal(19, detail.DaysUntilExpiration);
    }

    [Fact]
    public async Task Upload_SameLoansAgain_UpdatesLoansAndReplacesPolicies()
    {
        Reader.Returns(
            Valid(1, Loan("ACB-1", principal: 200_000m, policies: [Hazard(D(2026, 3, 1), D(2027, 3, 1), number: "OLD-1"), Hazard(D(2025, 3, 1), D(2026, 3, 1), number: "OLD-0")])),
            Valid(2, Loan("ACB-2")));
        var first = await ImportAsync("ACB", "ACB_portfolio_20261201.csv", "day one");

        Factory.Clock.Advance(TimeSpan.FromDays(1));
        Reader.Returns(
            Valid(1, Loan("ACB-1", principal: 150_000m, policies: Hazard(D(2026, 6, 1), D(2027, 6, 1), number: "NEW-1"))),
            Valid(2, Loan("ACB-2")),
            Valid(3, Loan("ACB-3")));
        var second = await ImportAsync("ACB", "ACB_portfolio_20261202.csv", "day two");

        Assert.Equal((2, 0), (first.InsertedLoans, first.UpdatedLoans));
        Assert.Equal(ImportStatus.Completed, second.Status);
        Assert.Equal((3, 1, 1, 1), (second.AcceptedRows, second.InsertedLoans, second.UpdatedLoans, second.UnchangedLoans));

        var loans = await GetAsync<Paged<LoanSummaryDto>>("/api/loans?search=ACB-1");
        var loan = Assert.Single(loans.Items);
        var detail = await GetAsync<LoanDetailDto>($"/api/loans/{loan.Id}");
        Assert.Equal(150_000m, detail.PrincipalBalance);
        Assert.Equal(second.Id, detail.LastImportBatchId);
        Assert.Equal(Factory.Clock.GetUtcNow(), detail.UpdatedAt);
        var policy = Assert.Single(detail.Policies);
        Assert.Equal("NEW-1", policy.PolicyNumber);
        Assert.Equal(CoverageStatus.Compliant, detail.Status);
    }

    [Fact]
    public async Task Upload_SameBytesTwice_ReturnsDuplicateWithoutReapplying()
    {
        Reader.Returns(Valid(1, Loan("ACB-1")));
        var original = await ImportAsync("ACB", "ACB_portfolio_20261201.csv", "identical bytes");

        Reader.Returns(Valid(1, Loan("ACB-1")), Valid(2, Loan("ACB-2")));
        var duplicate = await ImportAsync("ACB", "ACB_portfolio_20261201_resend.csv", "identical bytes", HttpStatusCode.OK);

        Assert.Equal(ImportStatus.Duplicate, duplicate.Status);
        Assert.Equal(original.Id, duplicate.DuplicateOfBatchId);
        Assert.NotEqual(original.Id, duplicate.Id);
        Assert.Equal(0, duplicate.TotalRows);
        Assert.Equal(1, (await GetAsync<Paged<LoanSummaryDto>>("/api/loans")).TotalCount);

        // Different bytes are processed normally.
        var other = await ImportAsync("ACB", "ACB_portfolio_20261202.csv", "different bytes");
        Assert.Equal((1, 0, 1), (other.InsertedLoans, other.UpdatedLoans, other.UnchangedLoans));

        var history = await GetAsync<Paged<ImportBatchDto>>("/api/imports");
        Assert.Equal(3, history.TotalCount);
    }

    [Fact]
    public async Task Upload_UnreadableFile_ReturnsFailedBatch()
    {
        Reader.Rejects("CSV header row is missing required column LOAN_NO");

        var batch = await ImportAsync("ACB", "ACB_portfolio_20261201.csv", "garbage");

        Assert.Equal(ImportStatus.Failed, batch.Status);
        Assert.Equal("CSV header row is missing required column LOAN_NO", batch.FailureReason);
        Assert.Equal(0, batch.TotalRows);
        Assert.NotNull(batch.CompletedAt);
    }

    [Fact]
    public async Task Upload_FileBreaksMidway_KeepsEarlierRowsAndAllowsResend()
    {
        Reader.Rejects("Unexpected end of XML at line 40", Valid(1, Loan("GCS-1")), Valid(2, Loan("GCS-2")));

        var failed = await ImportAsync("GCS", "GCS_PORTFOLIO_20261201.xml", "<truncated");

        Assert.Equal(ImportStatus.Failed, failed.Status);
        Assert.Equal((2, 2, 2), (failed.TotalRows, failed.AcceptedRows, failed.InsertedLoans));
        Assert.Equal(2, (await GetAsync<Paged<LoanSummaryDto>>("/api/loans?lender=gcs")).TotalCount);

        // A failed batch does not count as "already imported": the same bytes are processed again.
        Reader.Returns(Valid(1, Loan("GCS-1")), Valid(2, Loan("GCS-2")), Valid(3, Loan("GCS-3")));
        var resent = await ImportAsync("GCS", "GCS_PORTFOLIO_20261201.xml", "<truncated");
        Assert.Equal(ImportStatus.Completed, resent.Status);
        Assert.Equal((1, 0, 2), (resent.InsertedLoans, resent.UpdatedLoans, resent.UnchangedLoans));
    }

    [Theory]
    [InlineData("NOPE", "file.csv", "x", "lenderCode")]
    [InlineData("", "file.csv", "x", "lenderCode")]
    [InlineData("ACB", "ACB_portfolio.json", "x", "file")]
    [InlineData("hcfcu", "HCFCU_loans.csv", "x", "file")]
    [InlineData("ACB", "ACB_portfolio.csv", "", "file")]
    public async Task Upload_InvalidRequest_Returns400(string lenderCode, string fileName, string content, string errorKey)
    {
        using var response = await UploadAsync(lenderCode, fileName, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Json);
        Assert.Contains(errorKey, problem!.Errors.Keys);
        Assert.Equal(0, (await GetAsync<Paged<ImportBatchDto>>("/api/imports")).TotalCount);
    }

    [Fact]
    public async Task Upload_LenderCodeIsCaseInsensitive()
    {
        Reader.Returns(Valid(1, Loan("HC-1")));

        var batch = await ImportAsync("hcfcu", "HCFCU_loans_2026-12-01.JSON", "{}");

        Assert.Equal("HCFCU", batch.LenderCode);
        Assert.Equal(FileFormat.Json, batch.Format);
    }

    [Fact]
    public async Task ImportErrors_ArePagedInRowOrderAndFilterableByCode()
    {
        Reader.Returns(
            Invalid(5, "L5", (CanonicalField.PropertyState, ErrorCodes.InvalidState)),
            Invalid(1, "L1", (CanonicalField.PropertyZip, ErrorCodes.InvalidZip)),
            Invalid(3, "L3", (CanonicalField.PropertyZip, ErrorCodes.InvalidZip)),
            Invalid(2, "L2", (CanonicalField.LoanNumber, ErrorCodes.DuplicateLoan)),
            Invalid(4, "L4", (CanonicalField.PropertyZip, ErrorCodes.InvalidZip)));
        var batch = await ImportAsync("ACB", "ACB_portfolio_20261201.csv", "errors");
        Assert.Equal((5, 0, 5), (batch.TotalRows, batch.AcceptedRows, batch.RejectedRows));

        var page2 = await GetAsync<Paged<ImportErrorDto>>($"/api/imports/{batch.Id}/errors?page=2&pageSize=2");
        Assert.Equal((2, 2, 5), (page2.Page, page2.PageSize, page2.TotalCount));
        Assert.Equal([3, 4], page2.Items.Select(e => e.RowNumber));
        Assert.Equal(new ImportErrorDto(3, "L3", "PropertyZip", "INVALID_ZIP", "PropertyZip is invalid (INVALID_ZIP)", "bad"), page2.Items[0]);

        var zips = await GetAsync<Paged<ImportErrorDto>>($"/api/imports/{batch.Id}/errors?code=invalid_zip");
        Assert.Equal(3, zips.TotalCount);
        Assert.All(zips.Items, e => Assert.Equal("INVALID_ZIP", e.Code));
    }

    [Fact]
    public async Task ImportsList_IsNewestFirstAndPaged()
    {
        for (var i = 1; i <= 3; i++)
        {
            Reader.Returns(Valid(1, Loan($"ACB-{i}")));
            await ImportAsync("ACB", $"ACB_portfolio_2026120{i}.csv", $"file {i}");
            Factory.Clock.Advance(TimeSpan.FromHours(1));
        }

        var page = await GetAsync<Paged<ImportBatchDto>>("/api/imports?page=1&pageSize=2");

        Assert.Equal(3, page.TotalCount);
        Assert.Equal(["ACB_portfolio_20261203.csv", "ACB_portfolio_20261202.csv"], page.Items.Select(b => b.FileName));
        var single = await GetAsync<ImportBatchDto>($"/api/imports/{page.Items[0].Id}");
        Assert.Equal(page.Items[0], single with { ErrorsByCode = page.Items[0].ErrorsByCode });
    }

    [Theory]
    [InlineData("/api/imports/999")]
    [InlineData("/api/imports/999/errors")]
    public async Task UnknownBatch_Returns404Problem(string url)
    {
        using var response = await Client.GetAsync(new Uri(url, UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ImportsList_InvalidPageSize_Returns400()
    {
        using var response = await Client.GetAsync(new Uri("/api/imports?pageSize=500", UriKind.Relative));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
