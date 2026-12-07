using System;
using System.Threading;
using System.Threading.Tasks;
using Phoenixml.Platform.Editor.Xml.Transform;
using Xunit;

namespace Phoenixml.Platform.Editor.Xml.Tests.Transform;

public class XsltTransformServiceTests
{
    private const string Source = "<list><item>a</item><item>b</item></list>";

    private static Task<XsltTransformResult> Run(string xsl, string source = Source)
        => XsltTransformService.RunAsync(xsl, null, source, null, TestContext.Current.CancellationToken);

    [Fact]
    public async Task TransformsXmlToXml()
    {
        var r = await Run(
            """
            <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
              <xsl:template match="/"><n><xsl:value-of select="count(//item)"/></n></xsl:template>
            </xsl:stylesheet>
            """);

        Assert.True(r.Success, r.Error);
        Assert.Contains("<n>2</n>", r.Output, StringComparison.Ordinal);
        Assert.Equal(".xml", r.Extension);
    }

    [Theory]
    [InlineData("text", ".txt")]
    [InlineData("html", ".html")]
    public async Task ExtensionFollowsTheDeclaredOutputMethod(string method, string extension)
    {
        var r = await Run(
            $$"""
            <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
              <xsl:output method="{{method}}"/>
              <xsl:template match="/">x</xsl:template>
            </xsl:stylesheet>
            """);

        Assert.True(r.Success, r.Error);
        Assert.Equal(extension, r.Extension);
    }

    [Fact]
    public async Task CollectsXslMessageOutput()
    {
        var r = await Run(
            """
            <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
              <xsl:template match="/"><xsl:message>hello</xsl:message><out/></xsl:template>
            </xsl:stylesheet>
            """);

        Assert.True(r.Success, r.Error);
        Assert.Contains(r.Messages, m => m.Contains("hello", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReportsAStylesheetErrorInsteadOfThrowing()
    {
        var r = await Run("<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"><xsl:bogus/></xsl:stylesheet>");

        Assert.False(r.Success);
        Assert.False(string.IsNullOrWhiteSpace(r.Error));
        Assert.Equal(string.Empty, r.Output);
    }

    [Fact]
    public async Task ReportsMalformedSource()
    {
        var r = await Run(
            "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"><xsl:template match=\"/\"><o/></xsl:template></xsl:stylesheet>",
            "<unclosed>");

        Assert.False(r.Success);
        Assert.NotNull(r.Error);
    }

    [Fact]
    public async Task ResultDocumentsAreReturnedByHref()
    {
        var r = await Run(
            """
            <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
              <xsl:template match="/">
                <main/>
                <xsl:result-document href="extra.xml"><extra/></xsl:result-document>
              </xsl:template>
            </xsl:stylesheet>
            """);

        Assert.True(r.Success, r.Error);
        Assert.Contains("<main", r.Output, StringComparison.Ordinal);
        var extra = Assert.Single(r.Secondary);
        Assert.Equal("extra.xml", extra.Key);
        Assert.Contains("<extra", extra.Value, StringComparison.Ordinal);
    }
}
