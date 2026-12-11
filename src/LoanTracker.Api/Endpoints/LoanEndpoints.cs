namespace LoanTracker.Api.Endpoints;

using LoanTracker.Api.Contracts;
using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;
using LoanTracker.Infrastructure;
using LoanTracker.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

internal static class LoanEndpoints
{
    private static readonly string[] SortKeys = ["daysLapsed", "coverageEndsOn", "principalBalance", "loanNumber"];

    public static RouteGroupBuilder MapLoanEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/loans").WithTags("Loans");
        group.MapGet("/", ListAsync).WithName("ListLoans");
        group.MapGet("/{id:long}", GetAsync).WithName("GetLoan");
        return api;
    }

    internal static async Task<Results<Ok<Paged<LoanSummaryDto>>, ValidationProblem>> ListAsync(
        LoanTrackerDbContext db,
        TimeProvider timeProvider,
        CoverageStatus[]? status,
        LpiStage? lpiStage,
        string? lender,
        string? search,
        string? sort,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken)
    {
        if (!Paging.TryValidate(page, pageSize, out var p, out var size, out var errors))
        {
            return TypedResults.ValidationProblem(errors);
        }

        var sortKey = sort?.TrimStart('-');
        if (sortKey is not null && !SortKeys.Contains(sortKey, StringComparer.Ordinal))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["sort"] = [$"sort must be one of {string.Join(", ", SortKeys)}, optionally prefixed with '-'."],
            });
        }

        var query = db.Loans.AsNoTracking();
        if (status is { Length: > 0 })
        {
            query = query.Where(l => status.Contains(l.CoverageStatus));
        }

        if (lpiStage is { } stage)
        {
            query = query.Where(l => l.LpiStage == stage);
        }

        if (!string.IsNullOrWhiteSpace(lender))
        {
            var code = lender.Trim().ToUpperInvariant();
            query = query.Where(l => l.Lender!.Code == code);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = EscapeLike(search.Trim());
            // Matches the expression index ix_loans_loan_number_upper (see LoanConfiguration).
            var loanNumberPrefix = term.ToUpperInvariant() + "%";
            var nameContains = "%" + term + "%";
            query = query.Where(l =>
                EF.Functions.Like(l.LoanNumber.ToUpper(), loanNumberPrefix, "\\") ||
                EF.Functions.ILike(l.BorrowerName, nameContains, "\\"));
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await ApplySort(query, sort)
            .Skip(Paging.Skip(p, size))
            .Take(size)
            .Select(l => new LoanRow(
                l.Id, l.Lender!.Code, l.LoanNumber, l.BorrowerName, l.PropertyCity, l.PropertyState, l.PrincipalBalance,
                l.FloodZone, l.CoverageStatus, l.LpiStage, l.CoverageReason, l.CoverageEndsOn, l.LapsedSince))
            .ToListAsync(cancellationToken);

        var today = timeProvider.Today();
        var items = rows.Select(r => new LoanSummaryDto
        {
            Id = r.Id,
            LenderCode = r.LenderCode,
            LoanNumber = r.LoanNumber,
            BorrowerName = r.BorrowerName,
            PropertyCity = r.PropertyCity,
            PropertyState = r.PropertyState,
            PrincipalBalance = r.PrincipalBalance,
            FloodZone = r.FloodZone,
            Status = r.Status,
            LpiStage = r.LpiStage,
            Reason = r.Reason,
            CoverageEndsOn = r.CoverageEndsOn,
            DaysUntilExpiration = r.CoverageEndsOn is { } end ? end.DayNumber - today.DayNumber : null,
            LapsedSince = r.LapsedSince,
            DaysLapsed = r.LapsedSince is { } since ? today.DayNumber - since.DayNumber : null,
        }).ToList();

        return TypedResults.Ok(new Paged<LoanSummaryDto>(items, p, size, total));
    }

    internal static async Task<Results<Ok<LoanDetailDto>, ProblemHttpResult>> GetAsync(
        long id, LoanTrackerDbContext db, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var loan = await db.Loans
            .AsNoTracking()
            .Include(l => l.Lender)
            .Include(l => l.Policies)
            .SingleOrDefaultAsync(l => l.Id == id, cancellationToken);

        if (loan is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Loan not found", detail: $"No loan with id {id}.");
        }

        // Evaluate live on the detached entity so the detail view is exact even if the daily job has not run yet.
        var today = timeProvider.Today();
        var assessment = CoverageEvaluator.Apply(loan, today);

        return TypedResults.Ok(new LoanDetailDto
        {
            Id = loan.Id,
            LenderCode = loan.Lender!.Code,
            LoanNumber = loan.LoanNumber,
            BorrowerName = loan.BorrowerName,
            PropertyCity = loan.PropertyCity,
            PropertyState = loan.PropertyState,
            PrincipalBalance = loan.PrincipalBalance,
            FloodZone = loan.FloodZone,
            Status = loan.CoverageStatus,
            LpiStage = loan.LpiStage,
            Reason = loan.CoverageReason,
            CoverageEndsOn = loan.CoverageEndsOn,
            DaysUntilExpiration = loan.CoverageEndsOn is { } end ? end.DayNumber - today.DayNumber : null,
            LapsedSince = loan.LapsedSince,
            DaysLapsed = loan.LapsedSince is { } since ? today.DayNumber - since.DayNumber : null,
            PropertyStreet = loan.PropertyStreet,
            PropertyZip = loan.PropertyZip,
            LoanType = loan.LoanType,
            OriginalBalance = loan.OriginalBalance,
            OriginationDate = loan.OriginationDate,
            MaturityDate = loan.MaturityDate,
            LenderName = loan.Lender.Name,
            UpdatedAt = loan.UpdatedAt,
            LastImportBatchId = loan.LastImportBatchId,
            Policies = loan.Policies
                .OrderBy(p => p.CoverageType).ThenByDescending(p => p.EffectiveDate).ThenBy(p => p.Id)
                .Select(p => new PolicyDto(p.Id, p.CoverageType, p.Carrier, p.PolicyNumber, p.CoverageAmount,
                    p.EffectiveDate, p.ExpirationDate, p.CancellationDate, p.IsInForceOn(today)))
                .ToList(),
            Findings = assessment.Findings
                .Select(f => new FindingDto(f.CoverageType, f.Status, f.Reason, f.CoverageEndDate, f.DaysUntilExpiration, f.DaysLapsed))
                .ToList(),
        });
    }

    /// <summary>Default order: longest lapsed first, then soonest-ending coverage. Nulls always sort last; id breaks ties.</summary>
    private static IOrderedQueryable<Loan> ApplySort(IQueryable<Loan> query, string? sort)
    {
        var descending = sort?.StartsWith('-') ?? true;
        var ordered = sort?.TrimStart('-') switch
        {
            // More days lapsed = earlier lapse date.
            "daysLapsed" or null => descending
                ? query.OrderBy(l => l.LapsedSince == null).ThenBy(l => l.LapsedSince)
                : query.OrderBy(l => l.LapsedSince == null).ThenByDescending(l => l.LapsedSince),
            "coverageEndsOn" => descending
                ? query.OrderBy(l => l.CoverageEndsOn == null).ThenByDescending(l => l.CoverageEndsOn)
                : query.OrderBy(l => l.CoverageEndsOn == null).ThenBy(l => l.CoverageEndsOn),
            "principalBalance" => descending
                ? query.OrderByDescending(l => l.PrincipalBalance)
                : query.OrderBy(l => l.PrincipalBalance),
            "loanNumber" => descending
                ? query.OrderByDescending(l => l.LoanNumber)
                : query.OrderBy(l => l.LoanNumber),
            _ => throw new ArgumentOutOfRangeException(nameof(sort), sort, "Unsupported sort key."),
        };

        if (sort is null)
        {
            ordered = ordered.ThenBy(l => l.CoverageEndsOn == null).ThenBy(l => l.CoverageEndsOn);
        }

        return ordered.ThenBy(l => l.Id);
    }

    private static string EscapeLike(string value)
        => value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    private sealed record LoanRow(
        long Id, string LenderCode, string LoanNumber, string BorrowerName, string PropertyCity, string PropertyState,
        decimal PrincipalBalance, string? FloodZone, CoverageStatus Status, LpiStage LpiStage, string? Reason,
        DateOnly? CoverageEndsOn, DateOnly? LapsedSince);
}
