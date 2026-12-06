using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Phoenixml.Platform.Editor.Xml.XInclude;

/// <summary>Outcome of an XInclude expansion.</summary>
/// <param name="Xml">The expanded document text, or <see langword="null"/> when expansion failed.</param>
/// <param name="IncludeCount">How many <c>xi:include</c> elements were processed.</param>
/// <param name="Error">A human-readable failure, or <see langword="null"/> on success.</param>
public sealed record XIncludeResult(string? Xml, int IncludeCount, string? Error);

/// <summary>
/// Expands XInclude 1.0 inclusions (<c>xi:include</c>) in an XML document without touching the
/// source. Supports <c>parse="xml"</c> and <c>parse="text"</c>, <c>xi:fallback</c>, inclusion-loop
/// detection, and <c>xpointer</c> in shorthand (<c>id</c>) and <c>element(...)</c> forms.
/// Included top-level elements gain an <c>xml:base</c> when their location differs from the includer.
/// </summary>
public static class XIncludeExpander
{
    private static readonly XNamespace[] XiNamespaces =
    [
        "http://www.w3.org/2001/XInclude",
        "http://www.w3.org/2003/XInclude",
    ];

    private static readonly XNamespace XmlNs = XNamespace.Xml;

    /// <summary>Returns <see langword="true"/> when <paramref name="xml"/> contains an <c>xi:include</c> element.</summary>
    /// <param name="xml">Document text.</param>
    public static bool ContainsIncludes(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        return xml.Contains("XInclude", StringComparison.Ordinal);
    }

    /// <summary>Expands all inclusions in <paramref name="xml"/>.</summary>
    /// <param name="xml">Document text.</param>
    /// <param name="baseUri">Absolute URI of the document, used to resolve relative <c>href</c> values; may be null.</param>
    /// <param name="ct">Cancellation token.</param>
    public static XIncludeResult Expand(string xml, Uri? baseUri, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(xml);
        try
        {
            var doc = XDocument.Parse(xml, LoadOptions.SetLineInfo);
            var stack = new List<string>();
            if (baseUri is not null) stack.Add(baseUri.AbsoluteUri);
            var count = 0;
            if (doc.Root is not null)
                ExpandChildren(doc.Root, baseUri, stack, ref count, ct);
            return new XIncludeResult(doc.ToString(SaveOptions.None), count, null);
        }
        catch (XmlException ex)
        {
            return new XIncludeResult(null, 0, $"XML error: {ex.Message}");
        }
        catch (XIncludeException ex)
        {
            return new XIncludeResult(null, 0, ex.Message);
        }
    }

    private static void ExpandChildren(
        XElement parent, Uri? baseUri, List<string> stack, ref int count, CancellationToken ct)
    {
        foreach (var child in parent.Elements().ToList())
        {
            ct.ThrowIfCancellationRequested();
            if (IsXi(child, "include"))
            {
                count++;
                var replacement = Resolve(child, baseUri, stack, ref count, ct);
                child.ReplaceWith(replacement);
            }
            else
            {
                ExpandChildren(child, baseUri, stack, ref count, ct);
            }
        }
    }

    private static List<object> Resolve(
        XElement include, Uri? baseUri, List<string> stack, ref int count, CancellationToken ct)
    {
        try
        {
            return Include(include, baseUri, stack, ref count, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or UriFormatException or XIncludeException)
        {
            var fallback = include.Elements().FirstOrDefault(e => IsXi(e, "fallback"));
            if (fallback is null)
                throw new XIncludeException($"{Where(include)}: {ex.Message}");

            var content = fallback.Nodes().Select(n => (object)CloneNode(n)).ToList();
            var holder = new XElement("holder", content);
            ExpandChildren(holder, baseUri, stack, ref count, ct);
            return holder.Nodes().Cast<object>().ToList();
        }
    }

    private static List<object> Include(
        XElement include, Uri? baseUri, List<string> stack, ref int count, CancellationToken ct)
    {
        var href = (string?)include.Attribute("href") ?? string.Empty;
        var parse = (string?)include.Attribute("parse") ?? "xml";
        var xpointer = (string?)include.Attribute("xpointer");

        if (href.Length == 0 && xpointer is null)
            throw new XIncludeException($"{Where(include)}: xi:include needs an href or xpointer.");

        Uri? target = null;
        if (href.Length > 0)
        {
            target = baseUri is not null && Uri.TryCreate(baseUri, href, out var combined)
                ? combined
                : new Uri(href, UriKind.RelativeOrAbsolute);
            if (!target.IsAbsoluteUri)
                throw new IOException($"cannot resolve relative href '{href}' without a saved document location");
            if (!target.IsFile)
                throw new IOException($"only file: locations are supported (got '{target.Scheme}')");
        }

        if (parse == "text")
        {
            if (target is null) throw new XIncludeException($"{Where(include)}: parse=\"text\" requires an href.");
            var encoding = (string?)include.Attribute("encoding");
            var text = encoding is null
                ? File.ReadAllText(target.LocalPath)
                : File.ReadAllText(target.LocalPath, System.Text.Encoding.GetEncoding(encoding));
            return [new XText(text)];
        }

        if (parse != "xml")
            throw new XIncludeException($"{Where(include)}: unsupported parse value '{parse}'.");

        var resourceUri = target ?? baseUri!;
        var key = resourceUri.AbsoluteUri + "#" + xpointer;
        if (stack.Contains(key) || (xpointer is null && stack.Contains(resourceUri.AbsoluteUri)))
            throw new XIncludeException($"{Where(include)}: inclusion loop through {resourceUri.LocalPath}.");

        XDocument included;
        if (target is null)
        {
            // Same-document reference: the includer is being expanded in place, so re-read it.
            included = XDocument.Load(resourceUri.LocalPath);
        }
        else
        {
            ct.ThrowIfCancellationRequested();
            included = XDocument.Load(target.LocalPath, LoadOptions.SetLineInfo);
        }

        var nodes = new List<XNode>();
        if (xpointer is null)
        {
            nodes.AddRange(included.Nodes().Where(n => n is not XDocumentType));
        }
        else
        {
            nodes.Add(SelectPointer(included, xpointer, include));
        }

        stack.Add(key);
        try
        {
            var holder = new XElement("holder", nodes.Select(CloneNode));
            ExpandChildren(holder, resourceUri, stack, ref count, ct);
            var result = new List<object>();
            var differentBase = baseUri is null || !SameDirectory(baseUri, resourceUri);
            foreach (var n in holder.Nodes().ToList())
            {
                if (n is XElement e && differentBase && e.Attribute(XmlNs + "base") is null)
                    e.SetAttributeValue(XmlNs + "base", RelativeBase(baseUri, resourceUri));
                result.Add(n);
            }
            return result;
        }
        finally
        {
            stack.RemoveAt(stack.Count - 1);
        }
    }

    private static XElement SelectPointer(XDocument doc, string xpointer, XElement include)
    {
        var pointer = xpointer.Trim();
        XElement? found = null;

        if (pointer.StartsWith("element(", StringComparison.Ordinal) && pointer.EndsWith(')'))
        {
            var body = pointer["element(".Length..^1];
            var steps = body.Split('/', StringSplitOptions.None);
            XElement? current = null;
            foreach (var step in steps)
            {
                if (step.Length == 0)
                {
                    current = null;
                    continue;
                }

                if (int.TryParse(step, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 1)
                {
                    current = current is null
                        ? (n == 1 ? doc.Root : null)
                        : current.Elements().Skip(n - 1).FirstOrDefault();
                }
                else if (current is null)
                {
                    current = doc.Descendants().FirstOrDefault(e => IdOf(e) == step);
                }
                else
                {
                    current = null;
                }

                if (current is null) break;
            }

            found = current;
        }
        else
        {
            found = doc.Descendants().FirstOrDefault(e => IdOf(e) == pointer);
        }

        return found ?? throw new XIncludeException($"{Where(include)}: xpointer '{xpointer}' selected nothing.");
    }

    private static string? IdOf(XElement e) =>
        (string?)e.Attribute(XmlNs + "id") ?? (string?)e.Attribute("id");

    private static XNode CloneNode(XNode n) => n switch
    {
        XElement e => new XElement(e),
        XCData d => new XCData(d),
        XText t => new XText(t),
        XComment c => new XComment(c),
        XProcessingInstruction p => new XProcessingInstruction(p),
        _ => n,
    };

    private static bool IsXi(XElement e, string local) =>
        e.Name.LocalName == local && Array.Exists(XiNamespaces, ns => e.Name.Namespace == ns);

    private static bool SameDirectory(Uri a, Uri b) =>
        string.Equals(
            Path.GetDirectoryName(a.LocalPath), Path.GetDirectoryName(b.LocalPath), StringComparison.Ordinal);

    private static string RelativeBase(Uri? from, Uri to) =>
        from is null ? to.AbsoluteUri : from.MakeRelativeUri(to).ToString();

    private static string Where(XElement e) =>
        e is IXmlLineInfo li && li.HasLineInfo() ? $"line {li.LineNumber}" : "xi:include";

}

/// <summary>An XInclude inclusion that could not be resolved.</summary>
public sealed class XIncludeException : Exception
{
    /// <summary>Initializes a new instance.</summary>
    public XIncludeException() { }

    /// <summary>Initializes a new instance with a message.</summary>
    /// <param name="message">What went wrong.</param>
    public XIncludeException(string message) : base(message) { }

    /// <summary>Initializes a new instance with a message and cause.</summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">The underlying failure.</param>
    public XIncludeException(string message, Exception innerException) : base(message, innerException) { }
}
