namespace LoanTracker.DataGen.Writers;

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using LoanTracker.DataGen.Model;

/// <summary>
/// HCFCU layout: one JSON object with a <c>loans</c> array. Amounts that parse are JSON numbers;
/// anything else (an injected INVALID_AMOUNT) is sent as a string, the way a bad file would.
/// Blank values are written as null.
/// </summary>
internal sealed class HcfcuJsonWriter(Stream stream, DateOnly asOf) : ILoanFileWriter
{
    private const int FlushThreshold = 1 << 16;

    // Keep "Treviño" readable instead of "Treviño"; the file is never embedded in HTML.
    private readonly Utf8JsonWriter _json = new(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    public void WriteStart()
    {
        _json.WriteStartObject();
        _json.WriteString("institution", "HCFCU");
        _json.WriteString("generatedAt", $"{asOf:yyyy-MM-dd}T06:00:00Z");
        _json.WriteStartArray("loans");
    }

    public void Write(RawRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        _json.WriteStartObject();
        String("loanId", record.LoanNumber);

        _json.WriteStartObject("borrower");
        String("firstName", record.BorrowerFirstName);
        String("lastName", record.BorrowerLastName);
        _json.WriteEndObject();

        _json.WriteStartObject("collateral");
        _json.WriteStartObject("address");
        String("line1", record.PropertyStreet);
        String("city", record.PropertyCity);
        String("state", record.PropertyState);
        String("postalCode", record.PropertyZip);
        _json.WriteEndObject();
        String("floodZone", record.FloodZone);
        _json.WriteEndObject();

        String("product", record.LoanType);
        Amount("originalAmount", record.OriginalBalance);
        Amount("unpaidPrincipal", record.PrincipalBalance);
        String("originatedOn", record.OriginationDate);
        String("maturesOn", record.MaturityDate);

        _json.WriteStartArray("insurance");
        foreach (var policy in record.Policies)
        {
            _json.WriteStartObject();
            String("type", policy.CoverageType);
            String("carrier", policy.Carrier);
            String("policyNumber", policy.PolicyNumber);
            Amount("dwellingCoverage", policy.CoverageAmount);
            String("termStart", policy.EffectiveDate);
            String("termEnd", policy.ExpirationDate);
            String("cancelledOn", policy.CancellationDate);
            _json.WriteEndObject();
        }

        _json.WriteEndArray();
        _json.WriteEndObject();

        // Utf8JsonWriter buffers until Flush; flush in chunks so memory stays flat.
        if (_json.BytesPending > FlushThreshold)
        {
            _json.Flush();
        }
    }

    public void WriteEnd()
    {
        _json.WriteEndArray();
        _json.WriteEndObject();
        _json.Flush();
    }

    public void Dispose() => _json.Dispose();

    private void String(string name, string value)
    {
        if (value.Length == 0)
        {
            _json.WriteNull(name);
        }
        else
        {
            _json.WriteString(name, value);
        }
    }

    private void Amount(string name, string value)
    {
        if (decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
        {
            _json.WriteNumber(name, number);
        }
        else
        {
            String(name, value);
        }
    }
}
