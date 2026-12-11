namespace LoanTracker.Domain.Entities;

/// <summary>One lender file received by the system and the outcome of processing it.</summary>
public class ImportBatch
{
    public long Id { get; set; }

    public int LenderId { get; set; }
    public Lender? Lender { get; set; }

    public required string FileName { get; set; }
    public FileFormat Format { get; set; }

    /// <summary>Hex SHA-256 of the file bytes, used to reject exact re-sends.</summary>
    public required string Sha256 { get; set; }

    public ImportStatus Status { get; set; } = ImportStatus.Pending;

    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    public int TotalRows { get; set; }
    public int AcceptedRows { get; set; }
    public int RejectedRows { get; set; }
    /// <summary>Accepted loans that did not exist yet.</summary>
    public int InsertedLoans { get; set; }

    /// <summary>Accepted loans that existed and whose data (or coverage outcome) changed.</summary>
    public int UpdatedLoans { get; set; }

    /// <summary>Accepted loans identical to what was stored; left untouched.</summary>
    public int UnchangedLoans { get; set; }

    /// <summary>Wall-clock processing time (parse + validate + persist).</summary>
    public long DurationMs { get; set; }

    /// <summary>Set when the whole file could not be processed (unreadable, unknown format, ...).</summary>
    public string? FailureReason { get; set; }

    /// <summary>For <see cref="ImportStatus.Duplicate"/> batches: the earlier batch with the same bytes.</summary>
    public long? DuplicateOfBatchId { get; set; }

    public ICollection<ImportError> Errors { get; } = new List<ImportError>();
}
