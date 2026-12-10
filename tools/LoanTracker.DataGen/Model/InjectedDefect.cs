namespace LoanTracker.DataGen.Model;

/// <summary>
/// A deliberately broken value. Each defect is built so that, under the rules in
/// docs/DATA_FORMATS.md, its row produces exactly one error: <see cref="Code"/> on <see cref="Field"/>.
/// </summary>
/// <param name="RowNumber">1-based data record number.</param>
/// <param name="LoanNumber">The loan number as written to the file.</param>
/// <param name="Code">Expected error code (see <c>ErrorCodes</c>).</param>
/// <param name="Field">Canonical field, or <c>Policies[i].Field</c> (0-based i).</param>
/// <param name="RawValue">The value as written ("" when blanked).</param>
/// <param name="DuplicateOfRow">For DUPLICATE_LOAN: the earlier, valid row that owns the loan number.</param>
internal sealed record InjectedDefect(
    int RowNumber,
    string LoanNumber,
    string Code,
    string Field,
    string RawValue,
    int? DuplicateOfRow = null);

/// <summary>A generated row: the clean loan, what is written, and the defect injected into it (if any).</summary>
internal sealed record GeneratedRow(GeneratedLoan Loan, RawRecord Record, InjectedDefect? Defect)
{
    public bool ExpectedValid => Defect is null;
}
