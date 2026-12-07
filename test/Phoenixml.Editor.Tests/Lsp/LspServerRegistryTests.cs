using System.IO;
using Phoenixml.Workbench.Lsp;
using Phoenixml.Platform.Abstractions.Documents;
using Xunit;

namespace Phoenixml.Editor.Tests.Lsp;

public class LspServerRegistryTests
{
    [Theory]
    [InlineData(DocumentKind.XQuery)]
    [InlineData(DocumentKind.Xslt)]
    public void XQueryAndXsltShareTheUnifiedServer(DocumentKind kind)
    {
        var reg = new LspServerRegistry(rootDir: Path.Combine("opt", "phoenixml"));
        var path = reg.PathFor(kind);
        Assert.NotNull(path);
        Assert.EndsWith(Path.Combine("tools", "phoenixml-lsp"), path, System.StringComparison.Ordinal);
    }

    [Fact]
    public void ReturnsNullForUnsupportedKind()
    {
        var reg = new LspServerRegistry(rootDir: Path.Combine("opt", "phoenixml"));
        Assert.Null(reg.PathFor(DocumentKind.Xml));
        Assert.Null(reg.PathFor(DocumentKind.Xsd));
        Assert.Null(reg.PathFor(DocumentKind.Unknown));
    }
}
