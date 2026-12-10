namespace LoanTracker.Api.Endpoints;

using LoanTracker.Api.Contracts;
using LoanTracker.Domain.Entities;
using LoanTracker.Infrastructure.Importing;
using LoanTracker.Infrastructure.Persistence;
using LoanTracker.Ingestion.Abstractions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

internal static class ImportEndpoints
{
    /// <summary>Largest accepted lender file (docs/API.md).</summary>
    public const long MaxFileBytes = 200L * 1024 * 1024;

    /// <summary>Request limit: the file plus room for multipart boundaries and the lenderCode field.</summary>
    public const long MaxRequestBytes = MaxFileBytes + (1024 * 1024);

    public static RouteGroupBuilder MapImportEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/imports").WithTags("Imports");

        group.MapPost("/", UploadAsync)
            .WithName("UploadImport")
            // Kestrel's default request limit is 30 MB; raise it for this endpoint only.
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
            .WithMetadata(new RequestFormLimitsAttribute { MultipartBodyLengthLimit = MaxFileBytes })
            // Antiforgery protects cookie-authenticated browser forms; this is a token-less JSON API.
            .DisableAntiforgery();

        group.MapGet("/", ListAsync).WithName("ListImports");
        group.MapGet("/{id:long}", GetAsync).WithName("GetImport");
        group.MapGet("/{id:long}/errors", ListErrorsAsync).WithName("ListImportErrors");
        return api;
    }

    internal static async Task<Results<Created<ImportBatchDto>, Ok<ImportBatchDto>, ValidationProblem>> UploadAsync(
        IFormFile? file,
        [FromForm] string? lenderCode,
        ILenderProfileProvider profiles,
        ImportService importService,
        LoanTrackerDbContext db,
        CancellationToken cancellationToken)
    {
        var profile = string.IsNullOrWhiteSpace(lenderCode) ? null : profiles.Find(lenderCode.Trim());
        if (profile is null)
        {
            return Invalid("lenderCode", string.IsNullOrWhiteSpace(lenderCode) ? "lenderCode is required." : $"Unknown lender '{lenderCode}'.");
        }

        if (file is null || file.Length == 0)
        {
            return Invalid("file", "A non-empty file is required.");
        }

        var expected = ExtensionFor(profile.Format);
        if (!string.Equals(Path.GetExtension(file.FileName), expected, StringComparison.OrdinalIgnoreCase))
        {
            return Invalid("file", $"Lender {profile.Code} sends {profile.Format} files; expected a '{expected}' file but got '{file.FileName}'.");
        }

        ImportResult result;
        await using (var stream = file.OpenReadStream())
        {
            result = await importService.ImportAsync(profile.Code, file.FileName, stream, cancellationToken);
        }

        var dto = (await ImportBatchProjection.FindAsync(db, result.Batch.Id, cancellationToken))!;
        return result.IsDuplicate
            ? TypedResults.Ok(dto)
            : TypedResults.Created($"/api/imports/{dto.Id}", dto);
    }

    internal static async Task<Results<Ok<Paged<ImportBatchDto>>, ValidationProblem>> ListAsync(
        LoanTrackerDbContext db, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        if (!Paging.TryValidate(page, pageSize, out var p, out var size, out var errors))
        {
            return TypedResults.ValidationProblem(errors);
        }

        var total = await db.ImportBatches.CountAsync(cancellationToken);
        var items = await ImportBatchProjection.ToDtosAsync(
            db,
            db.ImportBatches.OrderByDescending(b => b.ReceivedAt).ThenByDescending(b => b.Id).Skip(Paging.Skip(p, size)).Take(size),
            cancellationToken);
        return TypedResults.Ok(new Paged<ImportBatchDto>(items, p, size, total));
    }

    internal static async Task<Results<Ok<ImportBatchDto>, ProblemHttpResult>> GetAsync(
        long id, LoanTrackerDbContext db, CancellationToken cancellationToken)
    {
        var dto = await ImportBatchProjection.FindAsync(db, id, cancellationToken);
        return dto is null ? BatchNotFound(id) : TypedResults.Ok(dto);
    }

    internal static async Task<Results<Ok<Paged<ImportErrorDto>>, ProblemHttpResult, ValidationProblem>> ListErrorsAsync(
        long id, LoanTrackerDbContext db, string? code, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        if (!Paging.TryValidate(page, pageSize, out var p, out var size, out var errors))
        {
            return TypedResults.ValidationProblem(errors);
        }

        if (!await db.ImportBatches.AnyAsync(b => b.Id == id, cancellationToken))
        {
            return BatchNotFound(id);
        }

        var query = db.ImportErrors.AsNoTracking().Where(e => e.ImportBatchId == id);
        if (!string.IsNullOrWhiteSpace(code))
        {
            var c = code.Trim().ToUpperInvariant();
            query = query.Where(e => e.Code == c);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(e => e.RowNumber).ThenBy(e => e.Id)
            .Skip(Paging.Skip(p, size))
            .Take(size)
            .Select(e => new ImportErrorDto(e.RowNumber, e.LoanNumber, e.Field, e.Code, e.Message, e.RawValue))
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new Paged<ImportErrorDto>(items, p, size, total));
    }

    internal static string ExtensionFor(FileFormat format) => format switch
    {
        FileFormat.Csv => ".csv",
        FileFormat.Json => ".json",
        FileFormat.Xml => ".xml",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    private static ValidationProblem Invalid(string field, string message)
        => TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static ProblemHttpResult BatchNotFound(long id)
        => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Import batch not found", detail: $"No import batch with id {id}.");
}
