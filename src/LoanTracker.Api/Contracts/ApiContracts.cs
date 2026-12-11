namespace LoanTracker.Api.Contracts;

using LoanTracker.Domain.Coverage;
using LoanTracker.Domain.Entities;

// Response shapes of docs/API.md. Serialized camelCase with enums as strings (see Program.cs).

public sealed record Paged<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public sealed record StatusCounts(int Compliant, int ExpiringSoon, int Underinsured, int Lapsed, int Missing)
{
    public static StatusCounts From(IReadOnlyDictionary<CoverageStatus, int> counts) => new(
        counts.GetValueOrDefault(CoverageStatus.Compliant),
        counts.GetValueOrDefault(CoverageStatus.ExpiringSoon),
        counts.GetValueOrDefault(CoverageStatus.Underinsured),
        counts.GetValueOrDefault(CoverageStatus.Lapsed),
        counts.GetValueOrDefault(CoverageStatus.Missing));
}

public sealed record ImportBatchDto(
    long Id,
    string LenderCode,
    string LenderName,
    string FileName,
    FileFormat Format,
    ImportStatus Status,
    DateTimeOffset ReceivedAt,
    DateTimeOffset? CompletedAt,
    int TotalRows,
    int AcceptedRows,
    int RejectedRows,
    int InsertedLoans,
    int UpdatedLoans,
    int UnchangedLoans,
    long DurationMs,
    double RowsPerSecond,
    double ErrorRate,
    IReadOnlyDictionary<string, int> ErrorsByCode,
    string? FailureReason,
    long? DuplicateOfBatchId);

public sealed record ImportErrorDto(int RowNumber, string? LoanNumber, string? Field, string Code, string Message, string? RawValue);

public record LoanSummaryDto
{
    public required long Id { get; init; }
    public required string LenderCode { get; init; }
    public required string LoanNumber { get; init; }
    public required string BorrowerName { get; init; }
    public required string PropertyCity { get; init; }
    public required string PropertyState { get; init; }
    public required decimal PrincipalBalance { get; init; }
    public required string? FloodZone { get; init; }
    public required CoverageStatus Status { get; init; }
    public required LpiStage LpiStage { get; init; }
    public required string? Reason { get; init; }
    public required DateOnly? CoverageEndsOn { get; init; }
    public required int? DaysUntilExpiration { get; init; }
    public required DateOnly? LapsedSince { get; init; }
    public required int? DaysLapsed { get; init; }
}

public sealed record LoanDetailDto : LoanSummaryDto
{
    public required string PropertyStreet { get; init; }
    public required string PropertyZip { get; init; }
    public required LoanType LoanType { get; init; }
    public required decimal OriginalBalance { get; init; }
    public required DateOnly OriginationDate { get; init; }
    public required DateOnly MaturityDate { get; init; }
    public required string LenderName { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }
    public required long? LastImportBatchId { get; init; }
    public required IReadOnlyList<PolicyDto> Policies { get; init; }
    public required IReadOnlyList<FindingDto> Findings { get; init; }
}

public sealed record PolicyDto(
    long Id,
    CoverageType CoverageType,
    string Carrier,
    string PolicyNumber,
    decimal CoverageAmount,
    DateOnly EffectiveDate,
    DateOnly ExpirationDate,
    DateOnly? CancellationDate,
    bool InForce);

public sealed record FindingDto(
    CoverageType CoverageType,
    CoverageStatus Status,
    string Reason,
    DateOnly? CoverageEndDate,
    int? DaysUntilExpiration,
    int? DaysLapsed);

public sealed record LenderDto(string Code, string Name, FileFormat Format, int LoanCount);

public sealed record DashboardSummaryDto(
    DateOnly AsOf,
    int TotalLoans,
    decimal TotalPrincipal,
    decimal PrincipalAtRisk,
    StatusCounts ByStatus,
    LpiStageCounts ByLpiStage,
    ExpiringCounts Expiring,
    IReadOnlyList<LenderSummaryDto> ByLender,
    IReadOnlyList<ImportBatchDto> RecentImports);

public sealed record LpiStageCounts(int FirstNotice, int SecondNotice, int ForcePlace);

public sealed record ExpiringCounts(int Within30, int Within60, int Within90);

public sealed record LenderSummaryDto(string LenderCode, string LenderName, int TotalLoans, int NeedsAttention, StatusCounts ByStatus);

public sealed record ReevaluationResultDto(int Evaluated, int Changed, long DurationMs);

public sealed record HealthDto(string Status, string Database);
