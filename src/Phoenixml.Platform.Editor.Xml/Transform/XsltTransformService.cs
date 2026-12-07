using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using System.Threading;
using System.Threading.Tasks;
using PhoenixmlDb.Xslt;
using PhoenixmlDb.Xslt.Engine;

namespace Phoenixml.Platform.Editor.Xml.Transform;

/// <summary>Outcome of running a stylesheet over a source document.</summary>
/// <param name="Output">The serialized principal result; empty on failure.</param>
/// <param name="Extension">File extension suited to the result's output method, with the dot.</param>
/// <param name="Error">The failure message, or <see langword="null"/> on success.</param>
/// <param name="Messages"><c>xsl:message</c> output, in order.</param>
/// <param name="SecondaryDocuments">Serialized <c>xsl:result-document</c> outputs, keyed by their <c>href</c>.</param>
public sealed record XsltTransformResult(
    string Output,
    string Extension,
    string? Error,
    IReadOnlyList<string> Messages,
    IReadOnlyDictionary<string, string>? SecondaryDocuments = null)
{
    /// <summary>The <c>xsl:result-document</c> outputs; empty when the stylesheet produced none.</summary>
    public IReadOnlyDictionary<string, string> Secondary { get; } =
        SecondaryDocuments ?? new Dictionary<string, string>();

    /// <summary>True when the transformation completed.</summary>
    public bool Success => Error is null;
}

/// <summary>Runs an XSLT stylesheet over an XML source with the PhoenixML engine.</summary>
public static class XsltTransformService
{
    /// <summary>Transforms <paramref name="sourceXml"/> with <paramref name="stylesheetText"/>.</summary>
    /// <param name="stylesheetText">The stylesheet's XML text.</param>
    /// <param name="stylesheetUri">Base URI of the stylesheet, for resolving includes and imports.</param>
    /// <param name="sourceXml">The source document's XML text.</param>
    /// <param name="sourceUri">URI of the source document, for relative references in it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result; failures are reported in <see cref="XsltTransformResult.Error"/>.</returns>
    public static async Task<XsltTransformResult> RunAsync(
        string stylesheetText,
        Uri? stylesheetUri,
        string sourceXml,
        Uri? sourceUri,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(stylesheetText);
        ArgumentNullException.ThrowIfNull(sourceXml);

        var messages = new List<string>();
        var transformer = new XsltTransformer
        {
            MessageListener = (text, _) => messages.Add(text),
        };

        try
        {
            await transformer.LoadStylesheetAsync(stylesheetText, stylesheetUri).ConfigureAwait(false);
            if (sourceUri is not null) transformer.SetSourceDocumentUri(sourceUri);
            var output = await transformer.TransformAsync(sourceXml, ct).ConfigureAwait(false);
            return new XsltTransformResult(output, ExtensionFor(stylesheetText), null, messages,
                new Dictionary<string, string>(transformer.SecondaryResultDocuments));
        }
        catch (XsltException ex)
        {
            return Failure(Describe(ex), messages);
        }
        catch (System.Xml.XmlException ex)
        {
            return Failure("XML is not well-formed: " + ex.Message, messages);
        }
    }

    private static XsltTransformResult Failure(string error, List<string> messages)
        => new(string.Empty, ".xml", error, messages);

    private static string Describe(XsltException ex)
        => ex.Location is { } loc
            ? $"{ex.Message} (stylesheet line {loc.Line}, column {loc.Column})"
            : ex.Message;

    // The engine's own output declarations are not exposed by the released package, so read the
    // method from the stylesheet module itself. Declarations in included modules are not seen.
    private static string ExtensionFor(string stylesheetText)
    {
        string? method = null;
        try
        {
            method = XDocument.Parse(stylesheetText).Descendants(XslNamespace + "output")
                .Where(o => o.Attribute("name") is null)
                .Select(o => (string?)o.Attribute("method"))
                .LastOrDefault(m => m is not null);
        }
        catch (System.Xml.XmlException)
        {
            // The engine already accepted this text, so a parse failure here is not worth reporting.
        }

        return method switch
        {
            "html" => ".html",
            "xhtml" => ".xhtml",
            "text" => ".txt",
            "json" => ".json",
            "csv" => ".csv",
            _ => ".xml",
        };
    }

    private static readonly XNamespace XslNamespace = "http://www.w3.org/1999/XSL/Transform";
}
