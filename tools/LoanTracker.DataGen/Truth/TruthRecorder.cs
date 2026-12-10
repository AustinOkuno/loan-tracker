namespace LoanTracker.DataGen.Truth;

using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using LoanTracker.DataGen.Dialects;
using LoanTracker.DataGen.Generation;
using LoanTracker.DataGen.Model;
using LoanTracker.Domain.Coverage;

/// <summary>
/// Records the ground truth for one generated file:
/// <list type="bullet">
/// <item><c>&lt;file&gt;.truth.json</c>: run parameters, summary counts and every injected defect
/// (defects are ~error-rate × rows, so they are buffered and written at the end).</item>
/// <item><c>&lt;file&gt;.truth-loans.csv</c>: one line per row, streamed: whether it should be accepted and
/// the coverage status / LPI stage the domain evaluator assigns on the as-of date.</item>
/// </list>
/// </summary>
internal sealed class TruthRecorder : IDisposable
{
    public const string ManifestSuffix = ".truth.json";
    public const string LoansSuffix = ".truth-loans.csv";
    public const string LoansHeader = "rowNumber,loanNumber,accepted,status,lpiStage,lapsedSince";

    private readonly LenderDialect _dialect;
    private readonly GeneratorOptions _options;
    private readonly StreamWriter _loans;
    private readonly List<InjectedDefect> _defects = [];
    private readonly Dictionary<string, int> _defectsByCode;
    private readonly Dictionary<CoverageStatus, int> _statusCounts = Enum.GetValues<CoverageStatus>().ToDictionary(s => s, _ => 0);
    private readonly Dictionary<LpiStage, int> _stageCounts = Enum.GetValues<LpiStage>().ToDictionary(s => s, _ => 0);
    private int _rows;

    public TruthRecorder(LenderDialect dialect, GeneratorOptions options, Stream loansCsv)
    {
        _dialect = dialect;
        _options = options;
        _defectsByCode = DefectInjector.SupportedCodes.ToDictionary(c => c, _ => 0, StringComparer.Ordinal);
        _loans = new StreamWriter(loansCsv, new UTF8Encoding(false), 1 << 16, leaveOpen: true) { NewLine = "\n" };
        _loans.WriteLine(LoansHeader);
    }

    public IReadOnlyList<InjectedDefect> Defects => _defects;

    public void Add(GeneratedRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _rows++;
        var expected = row.Loan.Expected;
        if (row.Defect is { } defect)
        {
            _defects.Add(defect);
            _defectsByCode[defect.Code]++;
        }
        else
        {
            _statusCounts[expected.Status]++;
            _stageCounts[expected.LpiStage]++;
        }

        var daysLapsed = expected.Findings.Max(f => f.DaysLapsed);
        var lapsedSince = daysLapsed is { } d ? _options.AsOf.AddDays(-d).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
        _loans.Write(row.Record.RowNumber.ToString(CultureInfo.InvariantCulture));
        _loans.Write(',');
        _loans.Write(row.Record.LoanNumber);
        _loans.Write(row.ExpectedValid ? ",true," : ",false,");
        _loans.Write(StatusName(expected.Status));
        _loans.Write(',');
        _loans.Write(StageName(expected.LpiStage));
        _loans.Write(',');
        _loans.WriteLine(lapsedSince);
    }

    public void WriteManifest(Stream stream)
    {
        _loans.Flush();
        var fileName = _dialect.FileName(_options.AsOf);
        using var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        json.WriteStartObject();
        json.WriteString("generator", "LoanTracker.DataGen");
        json.WriteString("lender", _dialect.Code);
        json.WriteString("lenderName", _dialect.Name);
        json.WriteString("format", _dialect.Format.ToString());
        json.WriteString("file", fileName);
        json.WriteString("loansFile", fileName + LoansSuffix);
        json.WriteNumber("seed", _options.Seed);
        json.WriteString("asOf", _options.AsOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        json.WriteNumber("rows", _rows);
        json.WriteNumber("errorRate", _options.ErrorRate);
        json.WriteBoolean("messy", _options.Messy);
        json.WriteString("matching",
            "Each defect row must be rejected with exactly one error with the same rowNumber and code; field is the " +
            "canonical field (Policies[i] is 0-based). Every other row must be accepted. Statuses are for accepted " +
            "rows, evaluated on asOf by CoverageEvaluator.");

        json.WriteStartObject("summary");
        json.WriteNumber("acceptedRows", _rows - _defects.Count);
        json.WriteNumber("rejectedRows", _defects.Count);
        json.WriteStartObject("defectsByCode");
        foreach (var (code, count) in _defectsByCode)
        {
            json.WriteNumber(code, count);
        }

        json.WriteEndObject();
        json.WriteStartObject("statusCounts");
        foreach (var (status, count) in _statusCounts)
        {
            json.WriteNumber(StatusName(status), count);
        }

        json.WriteEndObject();
        json.WriteStartObject("lpiStageCounts");
        foreach (var (stage, count) in _stageCounts)
        {
            json.WriteNumber(StageName(stage), count);
        }

        json.WriteEndObject();
        json.WriteEndObject();

        json.WriteStartArray("defects");
        foreach (var defect in _defects)
        {
            json.WriteStartObject();
            json.WriteNumber("rowNumber", defect.RowNumber);
            json.WriteString("loanNumber", defect.LoanNumber);
            json.WriteString("code", defect.Code);
            json.WriteString("field", defect.Field);
            json.WriteString("rawValue", defect.RawValue);
            if (defect.DuplicateOfRow is { } original)
            {
                json.WriteNumber("duplicateOfRow", original);
            }

            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
        json.Flush();
    }

    public void Dispose() => _loans.Dispose();

    // Enum names are stable API vocabulary (docs/API.md uses the same names); avoid ToString() allocation per row.
    private static readonly string[] StatusNames = Enum.GetNames<CoverageStatus>();
    private static readonly string[] StageNames = Enum.GetNames<LpiStage>();

    private static string StatusName(CoverageStatus status) => StatusNames[(int)status];

    private static string StageName(LpiStage stage) => StageNames[(int)stage];
}
