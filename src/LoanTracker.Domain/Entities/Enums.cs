namespace LoanTracker.Domain.Entities;

/// <summary>The kind of insurance coverage a lender requires on the collateral.</summary>
public enum CoverageType
{
    Hazard = 1,
    Flood = 2,
    Wind = 3,
}

public enum LoanType
{
    Conventional = 1,
    Fha = 2,
    Va = 3,
    Usda = 4,
    Heloc = 5,
    Jumbo = 6,
}

public enum FileFormat
{
    Csv = 1,
    Json = 2,
    Xml = 3,
}

public enum ImportStatus
{
    Pending = 1,
    Processing = 2,
    Completed = 3,
    CompletedWithErrors = 4,
    Failed = 5,
    Duplicate = 6,
}
