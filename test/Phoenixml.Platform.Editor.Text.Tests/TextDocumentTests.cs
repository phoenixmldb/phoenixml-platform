using System;
using System.IO;
using System.Threading;
using Phoenixml.Platform.Abstractions.Documents;
using Phoenixml.Platform.Editor.Text;
using Xunit;

namespace Phoenixml.Platform.Editor.Text.Tests;

public class TextDocumentTests
{
    [Fact]
    public void ConstructStoresText()
    {
        var doc = new TextDocument(DocumentId.New(), source: null, displayName: "x.xq", DocumentKind.XQuery, "hello");
        Assert.Equal("hello", doc.Text);
        Assert.Equal(1, doc.Version);
        Assert.False(doc.IsDirty);
    }

    [Fact]
    public void ReplaceAllIncrementsVersionAndMarksDirty()
    {
        var doc = new TextDocument(DocumentId.New(), source: null, displayName: "x.xq", DocumentKind.XQuery, "old");
        doc.ReplaceAll("new");
        Assert.Equal("new", doc.Text);
        Assert.Equal(2, doc.Version);
        Assert.True(doc.IsDirty);
    }

    [Fact]
    public void ReplaceAllWithIdenticalTextIsNoOp()
    {
        var doc = new TextDocument(DocumentId.New(), source: null, displayName: "x.xq", DocumentKind.XQuery, "same");
        doc.ReplaceAll("same");
        Assert.Equal(1, doc.Version);
        Assert.False(doc.IsDirty);
    }

    [Fact]
    public void KindFromExtensionMaps()
    {
        Assert.Equal(DocumentKind.XQuery, TextDocument.KindFromExtension("/x/y.xq"));
        Assert.Equal(DocumentKind.XQuery, TextDocument.KindFromExtension("/x/y.xqy"));
        Assert.Equal(DocumentKind.Xslt, TextDocument.KindFromExtension("/x/y.xsl"));
        Assert.Equal(DocumentKind.Xslt, TextDocument.KindFromExtension("/x/y.xslt"));
        Assert.Equal(DocumentKind.Unknown, TextDocument.KindFromExtension("/x/y.unknown"));
    }

    [Fact]
    public async System.Threading.Tasks.Task SaveAsWritesFileAndAdoptsItAsSource()
    {
        var doc = TextDocument.CreateUnsaved("result.xml", DocumentKind.Xml, "<a/>");
        Assert.True(doc.IsDirty);
        Assert.Null(doc.Source);

        var path = Path.Combine(Path.GetTempPath(), $"phx-{Guid.NewGuid():N}.xml");
        try
        {
            await doc.SaveAsAsync(new Uri(path), CancellationToken.None);

            Assert.Equal("<a/>", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
            Assert.False(doc.IsDirty);
            Assert.Equal(new Uri(path), doc.Source);
            Assert.Equal(Path.GetFileName(path), doc.DisplayName);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
