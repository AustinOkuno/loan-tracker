namespace LoanTracker.DataGen.Writers;

using System.Buffers;
using System.Text;
using LoanTracker.DataGen.Model;

/// <summary>ACB layout: RFC 4180 CSV (CRLF, quotes only when needed), UTF-8 without BOM.</summary>
internal sealed class AcbCsvWriter(Stream stream) : ILoanFileWriter
{
    public static IReadOnlyList<string> Header { get; } =
    [
        "LOAN_NO", "BORROWER_NAME", "PROP_ADDR", "PROP_CITY", "PROP_ST", "PROP_ZIP", "LOAN_TYPE", "ORIG_AMT",
        "CUR_PRIN_BAL", "ORIG_DT", "MAT_DT", "FLOOD_ZONE",
        "HAZ_CARRIER", "HAZ_POLICY_NO", "HAZ_COV_AMT", "HAZ_EFF_DT", "HAZ_EXP_DT", "HAZ_CXL_DT",
        "FLD_CARRIER", "FLD_POLICY_NO", "FLD_COV_AMT", "FLD_EFF_DT", "FLD_EXP_DT", "FLD_CXL_DT",
    ];

    private static readonly SearchValues<char> NeedsQuoting = SearchValues.Create(",\"\r\n");

    private readonly StreamWriter _writer = new(stream, new UTF8Encoding(false), bufferSize: 1 << 16, leaveOpen: true) { NewLine = "\r\n" };

    public void WriteStart() => _writer.WriteLine(string.Join(',', Header));

    public void Write(RawRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.Policies.Count != 2)
        {
            throw new ArgumentException("ACB records carry exactly two policy slots (hazard, flood).", nameof(record));
        }

        Field(record.LoanNumber);
        Field(record.BorrowerName);
        Field(record.PropertyStreet);
        Field(record.PropertyCity);
        Field(record.PropertyState);
        Field(record.PropertyZip);
        Field(record.LoanType);
        Field(record.OriginalBalance);
        Field(record.PrincipalBalance);
        Field(record.OriginationDate);
        Field(record.MaturityDate);
        Field(record.FloodZone);
        foreach (var policy in record.Policies)
        {
            Field(policy.Carrier);
            Field(policy.PolicyNumber);
            Field(policy.CoverageAmount);
            Field(policy.EffectiveDate);
            Field(policy.ExpirationDate);
            Field(policy.CancellationDate, last: ReferenceEquals(policy, record.Policies[^1]));
        }

        _writer.WriteLine();
    }

    public void WriteEnd() => _writer.Flush();

    public void Dispose() => _writer.Dispose();

    private void Field(string value, bool last = false)
    {
        if (value.AsSpan().ContainsAny(NeedsQuoting))
        {
            _writer.Write('"');
            _writer.Write(value.Replace("\"", "\"\"", StringComparison.Ordinal));
            _writer.Write('"');
        }
        else
        {
            _writer.Write(value);
        }

        if (!last)
        {
            _writer.Write(',');
        }
    }
}
