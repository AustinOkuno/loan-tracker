namespace LoanTracker.DataGen.Writers;

using System.Text;
using System.Xml;
using LoanTracker.DataGen.Model;

/// <summary>
/// GCS layout: namespaced XML; loan number/type and all policy values are attributes. Blank elements
/// are written empty; an unknown flood zone is omitted; an uncancelled policy has <c>cancelled=""</c>.
/// </summary>
internal sealed class GcsXmlWriter(Stream stream, DateOnly asOf) : ILoanFileWriter
{
    public const string Namespace = "urn:gulfcoastsavings:portfolio:v2";

    private readonly XmlWriter _xml = XmlWriter.Create(stream, new XmlWriterSettings
    {
        Encoding = new UTF8Encoding(false),
        Indent = true,
        IndentChars = "  ",
        NewLineChars = "\n",
        CloseOutput = false,
    });

    public void WriteStart()
    {
        _xml.WriteStartDocument();
        _xml.WriteStartElement("LoanPortfolio", Namespace);
        _xml.WriteAttributeString("asOf", $"{asOf:yyyyMMdd}");
    }

    public void Write(RawRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        _xml.WriteStartElement("Loan", Namespace);
        _xml.WriteAttributeString("number", record.LoanNumber);
        _xml.WriteAttributeString("type", record.LoanType);
        _xml.WriteElementString("Borrower", Namespace, record.BorrowerName);

        _xml.WriteStartElement("Property", Namespace);
        _xml.WriteElementString("Street", Namespace, record.PropertyStreet);
        _xml.WriteElementString("City", Namespace, record.PropertyCity);
        _xml.WriteElementString("State", Namespace, record.PropertyState);
        _xml.WriteElementString("Zip", Namespace, record.PropertyZip);
        if (record.FloodZone.Length > 0)
        {
            _xml.WriteElementString("FloodZone", Namespace, record.FloodZone);
        }

        _xml.WriteEndElement();

        _xml.WriteStartElement("Balances", Namespace);
        _xml.WriteAttributeString("original", record.OriginalBalance);
        _xml.WriteAttributeString("current", record.PrincipalBalance);
        _xml.WriteEndElement();

        _xml.WriteStartElement("Dates", Namespace);
        _xml.WriteAttributeString("originated", record.OriginationDate);
        _xml.WriteAttributeString("matures", record.MaturityDate);
        _xml.WriteEndElement();

        _xml.WriteStartElement("Coverages", Namespace);
        foreach (var policy in record.Policies)
        {
            _xml.WriteStartElement("Coverage", Namespace);
            _xml.WriteAttributeString("kind", policy.CoverageType);
            _xml.WriteAttributeString("carrier", policy.Carrier);
            _xml.WriteAttributeString("policy", policy.PolicyNumber);
            _xml.WriteAttributeString("amount", policy.CoverageAmount);
            _xml.WriteAttributeString("effective", policy.EffectiveDate);
            _xml.WriteAttributeString("expires", policy.ExpirationDate);
            _xml.WriteAttributeString("cancelled", policy.CancellationDate);
            _xml.WriteEndElement();
        }

        _xml.WriteEndElement();
        _xml.WriteEndElement();
    }

    public void WriteEnd()
    {
        _xml.WriteEndElement();
        _xml.WriteEndDocument();
        _xml.Flush();
    }

    public void Dispose() => _xml.Dispose();
}
