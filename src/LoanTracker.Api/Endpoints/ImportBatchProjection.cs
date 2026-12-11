namespace LoanTracker.Api.Endpoints;

using LoanTracker.Api.Contracts;
using LoanTracker.Domain.Entities;
using LoanTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

/// <summary>Loads <see cref="ImportBatchDto"/>s, including lender names and error counts per code.</summary>
internal static class ImportBatchProjection
{
    public static async Task<List<ImportBatchDto>> ToDtosAsync(
        LoanTrackerDbContext db, IQueryable<ImportBatch> batches, CancellationToken cancellationToken)
    {
        var rows = await batches
            .AsNoTracking()
            .Select(b => new { Batch = b, b.Lender!.Code, b.Lender.Name })
            .ToListAsync(cancellationToken);

        var ids = rows.Select(r => r.Batch.Id).ToList();
        var errorCounts = await db.ImportErrors
            .Where(e => ids.Contains(e.ImportBatchId))
            .GroupBy(e => new { e.ImportBatchId, e.Code })
            .Select(g => new { g.Key.ImportBatchId, g.Key.Code, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var byBatch = errorCounts
            .GroupBy(e => e.ImportBatchId)
            .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<string, int>)g.ToDictionary(e => e.Code, e => e.Count));

        return rows
            .Select(r => ToDto(r.Batch, r.Code, r.Name, byBatch.GetValueOrDefault(r.Batch.Id) ?? new Dictionary<string, int>()))
            .ToList();
    }

    public static async Task<ImportBatchDto?> FindAsync(LoanTrackerDbContext db, long id, CancellationToken cancellationToken)
        => (await ToDtosAsync(db, db.ImportBatches.Where(b => b.Id == id), cancellationToken)).SingleOrDefault();

    private static ImportBatchDto ToDto(ImportBatch b, string lenderCode, string lenderName, IReadOnlyDictionary<string, int> errorsByCode) => new(
        b.Id,
        lenderCode,
        lenderName,
        b.FileName,
        b.Format,
        b.Status,
        b.ReceivedAt,
        b.CompletedAt,
        b.TotalRows,
        b.AcceptedRows,
        b.RejectedRows,
        b.InsertedLoans,
        b.UpdatedLoans,
        b.UnchangedLoans,
        b.DurationMs,
        RowsPerSecond: b.DurationMs == 0 ? 0 : Math.Round(b.TotalRows / (b.DurationMs / 1000d), 1),
        ErrorRate: b.TotalRows == 0 ? 0 : Math.Round((double)b.RejectedRows / b.TotalRows, 4),
        errorsByCode,
        b.FailureReason,
        b.DuplicateOfBatchId);
}
