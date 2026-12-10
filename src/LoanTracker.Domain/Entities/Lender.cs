namespace LoanTracker.Domain.Entities;

/// <summary>A bank or credit union that sends us loan portfolio files.</summary>
public class Lender
{
    public int Id { get; set; }

    /// <summary>Short stable code used in file names and mapping profiles, e.g. "ACB".</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }

    public ICollection<Loan> Loans { get; } = new List<Loan>();
}
