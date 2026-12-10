namespace LoanTracker.Infrastructure.Coverage;

using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;
using LoanTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

/// <summary>Result of a full coverage re-evaluation run.</summary>
public sealed record ReevaluationResult(int Evaluated, int Changed, long DurationMs);

/// <summary>
/// Coverage status depends on the date (expiring today is lapsed tomorrow), so the denormalized
/// coverage columns are refreshed for every loan daily. Walks the table with keyset pagination and
/// only writes loans whose outcome changed, which keeps the daily job cheap on a large portfolio.
/// </summary>
public sealed partial class CoverageReevaluationService(
    LoanTrackerDbContext db,
    TimeProvider timeProvider,
    ILogger<CoverageReevaluationService> logger)
{
    public const int PageSize = 1_000;

    public async Task<ReevaluationResult> ReevaluateAllAsync(CancellationToken cancellationToken = default)
    {
        var started = timeProvider.GetTimestamp();
        var today = timeProvider.Today();
        var evaluated = 0;
        var changed = 0;
        var lastId = 0L;

        while (true)
        {
            // Tracked on purpose: EF only issues UPDATEs for loans whose values actually changed.
            var page = await db.Loans
                .Include(l => l.Policies)
                .Where(l => l.Id > lastId)
                .OrderBy(l => l.Id)
                .Take(PageSize)
                .AsSplitQuery()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            if (page.Count == 0)
            {
                break;
            }

            foreach (var loan in page)
            {
                if (Reevaluate(loan, today))
                {
                    changed++;
                }
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            db.ChangeTracker.Clear();

            evaluated += page.Count;
            lastId = page[^1].Id;
        }

        var durationMs = (long)timeProvider.GetElapsedTime(started).TotalMilliseconds;
        LogCompleted(logger, today, evaluated, changed, durationMs);
        return new ReevaluationResult(evaluated, changed, durationMs);
    }

    /// <summary>Applies today's assessment; returns false (and leaves the entity unmodified) if nothing changed.</summary>
    internal static bool Reevaluate(Loan loan, DateOnly today)
    {
        var before = Snapshot.Of(loan);
        var evaluatedOn = loan.CoverageEvaluatedOn;
        CoverageEvaluator.Apply(loan, today);

        if (Snapshot.Of(loan) == before)
        {
            // Unchanged outcome: keep the row untouched. CoverageEvaluatedOn therefore records when the
            // stored outcome was last computed with a different result, not the date of the last run.
            loan.CoverageEvaluatedOn = evaluatedOn;
            return false;
        }

        return true;
    }

    private readonly record struct Snapshot(
        CoverageStatus Status, LpiStage Stage, string? Reason, DateOnly? EndsOn, DateOnly? LapsedSince)
    {
        public static Snapshot Of(Loan l) => new(l.CoverageStatus, l.LpiStage, l.CoverageReason, l.CoverageEndsOn, l.LapsedSince);
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Coverage re-evaluated as of {AsOf}: {Evaluated} loans, {Changed} changed in {DurationMs} ms")]
    private static partial void LogCompleted(ILogger logger, DateOnly asOf, int evaluated, int changed, long durationMs);
}
