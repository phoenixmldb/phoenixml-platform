using Phoenixml.Platform.Editor.Xml.XInclude;
using Xunit;

namespace Phoenixml.Platform.Editor.Xml.Tests.XInclude;

public sealed class XIncludeExpanderTests : IDisposable
{
    private const string Xi = "xmlns:xi=\"http://www.w3.org/2001/XInclude\"";
    private readonly string _dir = Directory.CreateTempSubdirectory("xinc").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private Uri Write(string name, string content)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        return new Uri(path);
    }

    [Fact]
    public void IncludesAnXmlFile()
    {
        Write("part.xml", "<part>hi</part>");
        var main = Write("main.xml", $"<doc {Xi}><xi:include href=\"part.xml\"/></doc>");

        var r = XIncludeExpander.Expand(File.ReadAllText(main.LocalPath), main, TestContext.Current.CancellationToken);

        Assert.Null(r.Error);
        Assert.Equal(1, r.IncludeCount);
        Assert.Contains("<part>hi</part>", r.Xml, StringComparison.Ordinal);
        Assert.DoesNotContain("xi:include", r.Xml, StringComparison.Ordinal);
    }

    [Fact]
    public void IncludesTextAsCharacterData()
    {
        Write("n.txt", "a < b");
        var main = Write("main.xml", $"<doc {Xi}><xi:include href=\"n.txt\" parse=\"text\"/></doc>");

        var r = XIncludeExpander.Expand(File.ReadAllText(main.LocalPath), main, TestContext.Current.CancellationToken);

        Assert.Contains("a &lt; b", r.Xml, StringComparison.Ordinal);
    }

    [Fact]
    public void UsesFallbackWhenResourceIsMissing()
    {
        var main = Write("main.xml", $"<doc {Xi}><xi:include href=\"gone.xml\"><xi:fallback><none/></xi:fallback></xi:include></doc>");

        var r = XIncludeExpander.Expand(File.ReadAllText(main.LocalPath), main, TestContext.Current.CancellationToken);

        Assert.Null(r.Error);
        Assert.Contains("<none", r.Xml, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingResourceWithoutFallbackReportsError()
    {
        var main = Write("main.xml", $"<doc {Xi}><xi:include href=\"gone.xml\"/></doc>");

        var r = XIncludeExpander.Expand(File.ReadAllText(main.LocalPath), main, TestContext.Current.CancellationToken);

        Assert.Null(r.Xml);
        Assert.NotNull(r.Error);
    }

    [Fact]
    public void DetectsInclusionLoops()
    {
        Write("a.xml", $"<a {Xi}><xi:include href=\"b.xml\"/></a>");
        Write("b.xml", $"<b {Xi}><xi:include href=\"a.xml\"/></b>");
        var main = Write("main.xml", $"<doc {Xi}><xi:include href=\"a.xml\"/></doc>");

        var r = XIncludeExpander.Expand(File.ReadAllText(main.LocalPath), main, TestContext.Current.CancellationToken);

        Assert.Contains("loop", r.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void XPointerSelectsElementById()
    {
        Write("lib.xml", "<lib><item id=\"x\">one</item><item id=\"y\">two</item></lib>");
        var main = Write("main.xml", $"<doc {Xi}><xi:include href=\"lib.xml\" xpointer=\"y\"/></doc>");

        var r = XIncludeExpander.Expand(File.ReadAllText(main.LocalPath), main, TestContext.Current.CancellationToken);

        Assert.Contains("two", r.Xml, StringComparison.Ordinal);
        Assert.DoesNotContain("one", r.Xml, StringComparison.Ordinal);
    }

    [Fact]
    public void XPointerElementSchemeSelectsByChildSequence()
    {
        Write("lib.xml", "<lib><item>one</item><item>two</item></lib>");
        var main = Write("main.xml", $"<doc {Xi}><xi:include href=\"lib.xml\" xpointer=\"element(/1/2)\"/></doc>");

        var r = XIncludeExpander.Expand(File.ReadAllText(main.LocalPath), main, TestContext.Current.CancellationToken);

        Assert.Contains("two", r.Xml, StringComparison.Ordinal);
        Assert.DoesNotContain("one", r.Xml, StringComparison.Ordinal);
    }

    [Fact]
    public void IncludeFromSubdirectoryAddsXmlBase()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "sub"));
        Write("sub/p.xml", "<p/>");
        var main = Write("main.xml", $"<doc {Xi}><xi:include href=\"sub/p.xml\"/></doc>");

        var r = XIncludeExpander.Expand(File.ReadAllText(main.LocalPath), main, TestContext.Current.CancellationToken);

        Assert.Contains("xml:base=\"sub/p.xml\"", r.Xml, StringComparison.Ordinal);
    }
}
