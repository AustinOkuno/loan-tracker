namespace LoanTracker.Ingestion.Parsing;

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Linq;
using LoanTracker.Domain.Entities;
using LoanTracker.Ingestion.Abstractions;
using LoanTracker.Ingestion.Profiles;

/// <summary>
/// Streams record elements (e.g. <c>&lt;Loan&gt;</c>) with a forward-only <see cref="XmlReader"/>,
/// materializing one record subtree at a time. Namespaces are ignored: elements and attributes match
/// on local name. DTDs are prohibited (no XXE / entity expansion).
/// </summary>
internal sealed class XmlRecordParser : IRecordParser
{
    public FileFormat Format => FileFormat.Xml;

    public async IAsyncEnumerable<RawRecord> ParseAsync(
        Stream stream, LenderProfile profile, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var options = profile.Xml ?? throw new InvalidOperationException($"Lender profile '{profile.Code}' has no 'xml' section.");
        var extractor = new XmlRecordExtractor(profile, options);

        // Async XmlReader + XNode.ReadFromAsync is about 2x slower than the synchronous path. Local files
        // and memory never block on the network, so read those synchronously; anything else (a request
        // body) keeps async I/O, which Kestrel requires.
        var synchronous = stream is FileStream or MemoryStream;
        var settings = new XmlReaderSettings
        {
            Async = !synchronous,
            CloseInput = false,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
        };

        using var reader = XmlReader.Create(stream, settings);
        var rowNumber = 0;
        while ((synchronous
                   ? NextRecord(reader, options.RecordElement, cancellationToken)
                   : await NextRecordAsync(reader, options.RecordElement, cancellationToken).ConfigureAwait(false)) is { } element)
        {
            yield return extractor.Extract(element, ++rowNumber);
        }
    }

    /// <summary>Synchronous twin of <see cref="NextRecordAsync"/> for local streams.</summary>
    private static XElement? NextRecord(XmlReader reader, string recordElement, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == recordElement)
                {
                    // ReadFrom leaves the reader on the node after the record, so don't Read() again.
                    return (XElement)XNode.ReadFrom(reader);
                }

                if (!reader.Read())
                {
                    break;
                }
            }

            return null;
        }
        catch (XmlException ex)
        {
            throw new FileRejectedException($"The file is not well-formed XML: {ex.Message}", ex);
        }
    }

    /// <summary>Advances to the next record element and reads its subtree; null at end of document.</summary>
    private static async Task<XElement?> NextRecordAsync(XmlReader reader, string recordElement, CancellationToken cancellationToken)
    {
        try
        {
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == recordElement)
                {
                    // ReadFromAsync leaves the reader on the node after the record, so don't Read() again.
                    return (XElement)await XNode.ReadFromAsync(reader, cancellationToken).ConfigureAwait(false);
                }

                if (!await reader.ReadAsync().ConfigureAwait(false))
                {
                    break;
                }
            }

            return null;
        }
        catch (XmlException ex)
        {
            throw new FileRejectedException($"The file is not well-formed XML: {ex.Message}", ex);
        }
    }
}

/// <summary>Pulls the profile's source paths ("Property.Street", "Balances.@original") out of one record element.</summary>
internal sealed class XmlRecordExtractor(LenderProfile profile, XmlOptions options)
{
    private readonly SourcePath[] _loanPaths = SourcePath.ForLoan(profile);
    private readonly SourcePath[] _policyPaths = SourcePath.ForPolicy(profile);
    private readonly string[] _policyPath = options.PolicyPath.Split('.');

    public RawRecord Extract(XElement record, int rowNumber)
    {
        var fields = new Dictionary<string, string?>(_loanPaths.Length, StringComparer.Ordinal);
        if (!TryExtract(record, _loanPaths, fields, out var problem))
        {
            return RawRecord.Malformed(rowNumber, problem, fields);
        }

        var policies = new List<IReadOnlyDictionary<string, string?>>();
        foreach (var node in FindAll(record, _policyPath, 0))
        {
            var policy = new Dictionary<string, string?>(_policyPaths.Length, StringComparer.Ordinal);
            if (!TryExtract(node, _policyPaths, policy, out problem))
            {
                return RawRecord.Malformed(rowNumber, $"Policy {policies.Count}: {problem}", fields);
            }

            policies.Add(policy);
        }

        return new RawRecord(rowNumber, fields, policies);
    }

    private static bool TryExtract(XElement node, SourcePath[] paths, Dictionary<string, string?> into, [NotNullWhen(false)] out string? problem)
    {
        foreach (var path in paths)
        {
            var current = node;
            string? value = null;
            var segments = path.Segments;
            for (var i = 0; i < segments.Length && current is not null; i++)
            {
                if (segments[i].StartsWith('@'))
                {
                    value = Attribute(current, segments[i].AsSpan(1));
                    current = null;
                }
                else
                {
                    current = FirstChild(current, segments[i]);
                }
            }

            if (current is not null)
            {
                if (current.HasElements)
                {
                    problem = $"<{current.Name.LocalName}> contains child elements where a value was expected (path '{path.Path}').";
                    return false;
                }

                value = current.Value;
            }

            into[path.Path] = value;
        }

        problem = null;
        return true;
    }

    private static IEnumerable<XElement> FindAll(XElement parent, string[] segments, int depth)
    {
        for (var node = parent.FirstNode; node is not null; node = node.NextNode)
        {
            if (node is not XElement child || child.Name.LocalName != segments[depth])
            {
                continue;
            }

            if (depth == segments.Length - 1)
            {
                yield return child;
            }
            else
            {
                foreach (var match in FindAll(child, segments, depth + 1))
                {
                    yield return match;
                }
            }
        }
    }

    private static XElement? FirstChild(XElement parent, string localName)
    {
        for (var node = parent.FirstNode; node is not null; node = node.NextNode)
        {
            if (node is XElement element && element.Name.LocalName == localName)
            {
                return element;
            }
        }

        return null;
    }

    private static string? Attribute(XElement element, ReadOnlySpan<char> localName)
    {
        for (var attribute = element.FirstAttribute; attribute is not null; attribute = attribute.NextAttribute)
        {
            if (!attribute.IsNamespaceDeclaration && localName.SequenceEqual(attribute.Name.LocalName))
            {
                return attribute.Value;
            }
        }

        return null;
    }
}
