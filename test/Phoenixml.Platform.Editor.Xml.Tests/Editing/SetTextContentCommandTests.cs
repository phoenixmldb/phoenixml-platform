using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PhoenixmlDb.Core;
using PhoenixmlDb.Xdm.Nodes;
using Phoenixml.Platform.Editor.Xml;
using Phoenixml.Platform.Editor.Xml.Editing;
using Xunit;
using PlatformDocumentId = Phoenixml.Platform.Abstractions.Documents.DocumentId;

namespace Phoenixml.Platform.Editor.Xml.Tests.Editing;

/// <summary>
/// Tests for <see cref="SetTextContentCommand"/>.
/// </summary>
public class SetTextContentCommandTests
{
    private const string CatalogXml =
        "<catalog>" +
        "<product id=\"E001\"><name>Laptop Pro</name></product>" +
        "<product id=\"E002\"><name>Gadget</name></product>" +
        "</catalog>";

    private const string ContainerElementXml = "<root><parent><child/></parent></root>";

    /// <summary>
    /// Builds a test document and returns the document plus the NodeId of
    /// the first &lt;name&gt; element (which contains "Laptop Pro").
    /// </summary>
    private static (XmlDocument Doc, NodeId NameElementId) BuildDoc()
    {
        var (result, nsTable) = XmlDocument.ParseXml(CatalogXml);
        var doc = new XmlDocument(
            PlatformDocumentId.New(),
            source: null,
            "catalog.xml",
            result,
            nsTable);

        var rootId = result.Document.DocumentElement!.Value;
        var rootElem = (XdmElement)doc.Resolve(rootId)!;

        // Get the first product element
        var productId = rootElem.Children.First(id => doc.Resolve(id) is XdmElement);
        var productElem = (XdmElement)doc.Resolve(productId)!;

        // Get the <name> element child
        var nameId = productElem.Children.First(id =>
            doc.Resolve(id) is XdmElement e && e.LocalName == "name");

        return (doc, nameId);
    }

    /// <summary>
    /// Gets the single XdmText child of an element, or null if none exists.
    /// </summary>
    private static XdmText? GetTextChild(XmlDocument doc, NodeId elementId)
    {
        var element = (XdmElement)doc.Resolve(elementId)!;
        foreach (var childId in element.Children)
        {
            if (doc.Resolve(childId) is XdmText t)
                return t;
        }
        return null;
    }

    [Fact]
    public void ApplySetsTextValue()
    {
        var (doc, nameId) = BuildDoc();
        var cmd = new SetTextContentCommand(doc, nameId, "Laptop Pro 2");

        doc.Undo.Execute(cmd);

        var textChild = GetTextChild(doc, nameId);
        Assert.NotNull(textChild);
        Assert.Equal("Laptop Pro 2", textChild.Value);
    }

    [Fact]
    public void RevertRestoresOriginalText()
    {
        var (doc, nameId) = BuildDoc();
        var cmd = new SetTextContentCommand(doc, nameId, "Laptop Pro 2");

        doc.Undo.Execute(cmd);
        doc.Undo.Undo();

        var textChild = GetTextChild(doc, nameId);
        Assert.NotNull(textChild);
        Assert.Equal("Laptop Pro", textChild.Value);
    }

    [Fact]
    public void ApplyKeepsElementUnchanged()
    {
        var (doc, nameId) = BuildDoc();

        var before = Assert.IsType<XdmElement>(doc.Resolve(nameId));
        var originalChildren = before.Children.ToList();
        var originalAttributes = before.Attributes.ToList();

        var cmd = new SetTextContentCommand(doc, nameId, "Laptop Pro 2");
        doc.Undo.Execute(cmd);

        var after = Assert.IsType<XdmElement>(doc.Resolve(nameId));
        // Children list must reference the same NodeIds (element not mutated)
        Assert.Equal(originalChildren, after.Children);
        Assert.Equal(originalAttributes, after.Attributes);
    }

    [Fact]
    public void ApplyOnContainerElementThrows()
    {
        var (result, nsTable) = XmlDocument.ParseXml(ContainerElementXml);
        var doc = new XmlDocument(
            PlatformDocumentId.New(),
            source: null,
            "container.xml",
            result,
            nsTable);

        var rootId = result.Document.DocumentElement!.Value;
        var rootElem = (XdmElement)doc.Resolve(rootId)!;

        // Find the <parent> element (which has element children)
        var parentId = rootElem.Children.First(id => doc.Resolve(id) is XdmElement);

        var cmd = new SetTextContentCommand(doc, parentId, "some text");

        var ex = Assert.Throws<InvalidOperationException>(() => cmd.Apply(doc));
        Assert.Contains("element children", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TryMergeWithTwoConsecutiveSetsOnSameElementMerge()
    {
        // Execute two text sets on the same element via UndoStack so TryMergeWith is invoked.
        var (doc, nameId) = BuildDoc();

        var first = new SetTextContentCommand(doc, nameId, "Laptop Pro Interim");
        doc.Undo.Execute(first);

        var second = new SetTextContentCommand(doc, nameId, "Laptop Pro 2");
        doc.Undo.Execute(second);

        // After two executes, the undo stack should have ONE merged step.
        // Undoing once should restore "Laptop Pro" (not "Laptop Pro Interim").
        Assert.True(doc.Undo.CanUndo);
        doc.Undo.Undo();

        var textChild = GetTextChild(doc, nameId);
        Assert.NotNull(textChild);
        Assert.Equal("Laptop Pro", textChild.Value);

        // Confirm there is now nothing left to undo (only one merged step was on the stack).
        Assert.False(doc.Undo.CanUndo);
    }

    [Fact]
    public void TryMergeWithDifferentElementsDoNotMerge()
    {
        var (doc, nameId) = BuildDoc();

        // Navigate up to root, then get the second product's <name> element
        var nameElem = (XdmElement)doc.Resolve(nameId)!;
        var productId = nameElem.Parent!.Value;
        var productElem = (XdmElement)doc.Resolve(productId)!;
        var rootId = productElem.Parent!.Value;
        var rootElem = (XdmElement)doc.Resolve(rootId)!;

        var products = rootElem.Children.Where(id => doc.Resolve(id) is XdmElement).ToList();
        var secondProductElem = (XdmElement)doc.Resolve(products[1])!;
        var secondNameId = secondProductElem.Children.First(id =>
            doc.Resolve(id) is XdmElement e && e.LocalName == "name");

        var first = new SetTextContentCommand(doc, nameId, "Laptop Pro 2");
        doc.Undo.Execute(first);

        var second = new SetTextContentCommand(doc, secondNameId, "Gadget 2");
        doc.Undo.Execute(second);

        // Two different elements — should NOT merge; there should be two undo steps.
        Assert.True(doc.Undo.CanUndo);
        doc.Undo.Undo();

        // After one undo, the second element's text is restored but the first is still changed.
        var secondTextChild = GetTextChild(doc, secondNameId);
        Assert.NotNull(secondTextChild);
        Assert.Equal("Gadget", secondTextChild.Value);  // restored

        var firstTextChild = GetTextChild(doc, nameId);
        Assert.NotNull(firstTextChild);
        Assert.Equal("Laptop Pro 2", firstTextChild.Value);  // still changed

        Assert.True(doc.Undo.CanUndo);
        doc.Undo.Undo();

        // After second undo, the first element's text is also restored.
        var firstTextChildRestored = GetTextChild(doc, nameId);
        Assert.NotNull(firstTextChildRestored);
        Assert.Equal("Laptop Pro", firstTextChildRestored.Value);
    }

    [Fact]
    public async Task ApplyThenSerializeProducesNewText()
    {
        var (doc, nameId) = BuildDoc();
        var cmd = new SetTextContentCommand(doc, nameId, "Laptop Pro 2");
        doc.Undo.Execute(cmd);

        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "output.xml");
        try
        {
            await doc.SaveAsAsync(new Uri(path), TestContext.Current.CancellationToken).ConfigureAwait(true);

            var reloaded = await XmlDocument.LoadAsync(path, TestContext.Current.CancellationToken).ConfigureAwait(true);
            var reloadedRootId = reloaded.Root.DocumentElement!.Value;
            var reloadedRoot = Assert.IsType<XdmElement>(reloaded.Resolve(reloadedRootId));

            // Drill to first product element
            var productId = reloadedRoot.Children.First(id => reloaded.Resolve(id) is XdmElement);
            var productElem = Assert.IsType<XdmElement>(reloaded.Resolve(productId));

            // Find the <name> element
            var reloadedNameId = productElem.Children.First(id =>
                reloaded.Resolve(id) is XdmElement e && e.LocalName == "name");

            // Verify text content
            var reloadedTextChild = GetTextChild(reloaded, reloadedNameId);
            Assert.NotNull(reloadedTextChild);
            Assert.Equal("Laptop Pro 2", reloadedTextChild.Value);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task ApplyWithEmptyStringWorks()
    {
        var (doc, nameId) = BuildDoc();
        var cmd = new SetTextContentCommand(doc, nameId, "");

        doc.Undo.Execute(cmd);

        var textChild = GetTextChild(doc, nameId);
        Assert.NotNull(textChild);
        Assert.Equal("", textChild.Value);

        // Verify serialization round-trip produces well-formed XML
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "output.xml");
        try
        {
            await doc.SaveAsAsync(new Uri(path), TestContext.Current.CancellationToken).ConfigureAwait(true);
            // Just verify it serializes without throwing (well-formed XML)
            var reloaded = await XmlDocument.LoadAsync(path, TestContext.Current.CancellationToken).ConfigureAwait(true);
            Assert.NotNull(reloaded);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("One", "Two", "text:New|comment:note")]
    [InlineData("\n  ", "Hello", "comment:note|text:New")]
    [InlineData(" \t\r\n", "\n", "text:New|comment:note")]
    [InlineData("\u00A0", "Hello", "text:New|comment:note")]
    public void ValueEditUsesFirstTextThatIsNotXmlWhitespace(
        string firstText, string secondText, string expected)
    {
        var (doc, rootId) = ParseRoot("<root>A<!--note-->B</root>");
        var original = ((XdmElement)doc.Resolve(rootId)!).Children;
        SetRawText(doc, original[0], firstText);
        SetRawText(doc, original[2], secondText);

        doc.Undo.Execute(new SetTextContentCommand(doc, rootId, "New"));

        Assert.Equal(expected, DescribeChildren(doc, rootId));
    }

    [Theory]
    [InlineData("New", "text:New|pi:keep me")]
    [InlineData("", "text:|pi:keep me")]
    public void ValueEditWithSeveralTextsCanBeUndoneAndRedone(string value, string expected)
    {
        var (doc, rootId) = ParseRoot("<root>One<?keep me?>Two</root>");
        var original = ((XdmElement)doc.Resolve(rootId)!).Children.ToList();

        doc.Undo.Execute(new SetTextContentCommand(doc, rootId, value));
        var edited = ((XdmElement)doc.Resolve(rootId)!).Children.ToList();
        doc.Undo.Undo();

        Assert.Equal("text:One|pi:keep me|text:Two", DescribeChildren(doc, rootId));
        Assert.Equal(original, ((XdmElement)doc.Resolve(rootId)!).Children);

        doc.Undo.Redo();

        Assert.Equal(expected, DescribeChildren(doc, rootId));
        Assert.Equal(edited, ((XdmElement)doc.Resolve(rootId)!).Children);
    }

    [Fact]
    public void ValueEditsWithSeveralTextsMergeIntoOneUndoStep()
    {
        var (doc, rootId) = ParseRoot("<root>A<!--note-->Hello</root>");
        SetRawText(doc, ((XdmElement)doc.Resolve(rootId)!).Children[0], "\n  ");

        doc.Undo.Execute(new SetTextContentCommand(doc, rootId, ""));
        doc.Undo.Execute(new SetTextContentCommand(doc, rootId, "Second"));
        doc.Undo.Undo();

        Assert.Equal("text:\n  |comment:note|text:Hello", DescribeChildren(doc, rootId));
        Assert.False(doc.Undo.CanUndo);

        doc.Undo.Redo();

        Assert.Equal("comment:note|text:Second", DescribeChildren(doc, rootId));
    }

    [Fact]
    public void TextNodeEditChangesOnlyItsNodeInMixedContent()
    {
        var (doc, rootId) = ParseRoot("<root>One<b>Bold</b>Two</root>");
        var secondId = ((XdmElement)doc.Resolve(rootId)!).Children[2];

        doc.Undo.Execute(SetTextContentCommand.ForTextNode(doc, rootId, secondId, "New"));
        Assert.Equal("text:One|element:b|text:New", DescribeChildren(doc, rootId));

        doc.Undo.Undo();
        Assert.Equal("text:One|element:b|text:Two", DescribeChildren(doc, rootId));

        doc.Undo.Redo();
        Assert.Equal("text:One|element:b|text:New", DescribeChildren(doc, rootId));
    }

    [Fact]
    public void TextNodeEditsMergeOnlyForTheSameNode()
    {
        var (doc, rootId) = ParseRoot("<root>One<!--note-->Two</root>");
        var children = ((XdmElement)doc.Resolve(rootId)!).Children;

        doc.Undo.Execute(SetTextContentCommand.ForTextNode(doc, rootId, children[0], "First"));
        doc.Undo.Execute(SetTextContentCommand.ForTextNode(doc, rootId, children[0], "Again"));
        doc.Undo.Execute(SetTextContentCommand.ForTextNode(doc, rootId, children[2], "Last"));

        doc.Undo.Undo();
        Assert.Equal("text:Again|comment:note|text:Two", DescribeChildren(doc, rootId));

        doc.Undo.Undo();
        Assert.Equal("text:One|comment:note|text:Two", DescribeChildren(doc, rootId));
        Assert.False(doc.Undo.CanUndo);
    }

    [Fact]
    public void ValueEditAndTextNodeEditDoNotMerge()
    {
        var (doc, rootId) = ParseRoot("<root>One</root>");
        var textId = ((XdmElement)doc.Resolve(rootId)!).Children[0];

        doc.Undo.Execute(new SetTextContentCommand(doc, rootId, "Value"));
        doc.Undo.Execute(SetTextContentCommand.ForTextNode(doc, rootId, textId, "Node"));
        doc.Undo.Undo();

        Assert.Equal("text:Value", DescribeChildren(doc, rootId));
        Assert.True(doc.Undo.CanUndo);
    }

    [Fact]
    public void TextNodeEditRejectsDetachedNodeWithoutChangingIt()
    {
        var (doc, rootId) = ParseRoot("<root>One<!--note-->Two</root>");
        var textId = ((XdmElement)doc.Resolve(rootId)!).Children[0];
        doc.Undo.Execute(new DeleteNodeCommand(doc, textId));
        var cmd = SetTextContentCommand.ForTextNode(doc, rootId, textId, "New");

        Assert.Throws<InvalidOperationException>(() => cmd.Apply(doc));

        Assert.Equal("One", ((XdmText)doc.Resolve(textId)!).Value);
        Assert.Equal("comment:note|text:Two", DescribeChildren(doc, rootId));
        Assert.Empty(cmd.ReferencedNodeIds);
    }

    [Fact]
    public void ValueEditKeepsNodeMetadata()
    {
        var (doc, rootId) = ParseRoot("<root>One<!--note-->Two</root>");
        var root = (XdmElement)doc.Resolve(rootId)!;
        var text = (XdmText)doc.Resolve(root.Children[0])!;
        root.BaseUri = "urn:test:element";
        root.CopySourceBaseUri = "urn:test:element-source";
        root.TreeOrdinal = 5;
        text.BaseUri = "urn:test:text";
        text.CopySourceBaseUri = "urn:test:text-source";
        text.TreeOrdinal = 5;

        doc.Undo.Execute(new SetTextContentCommand(doc, rootId, "New"));

        var newRoot = (XdmElement)doc.Resolve(rootId)!;
        var newText = (XdmText)doc.Resolve(text.Id)!;
        Assert.NotSame(root, newRoot);
        Assert.NotSame(text, newText);
        Assert.Equal("urn:test:element", newRoot.BaseUri);
        Assert.Equal("urn:test:element-source", newRoot.CopySourceBaseUri);
        Assert.Equal(5UL, newRoot.TreeOrdinal);
        Assert.Equal((1, 2), (newRoot.SourceLine, newRoot.SourceColumn));
        Assert.Equal("urn:test:text", newText.BaseUri);
        Assert.Equal("urn:test:text-source", newText.CopySourceBaseUri);
        Assert.Equal(5UL, newText.TreeOrdinal);
        Assert.Equal((1, 7), (newText.SourceLine, newText.SourceColumn));
    }

    [Fact]
    public void ValueEditKeepsTypeAnnotationAndIdContent()
    {
        var (doc, rootId) = ParseRoot("<root>One<!--note-->Two</root>");
        var original = (XdmElement)doc.Resolve(rootId)!;
        var flagged = SetRawElement(
            doc, original, original.Children, PhoenixmlDb.Xdm.XdmTypeName.XsString, isIdContent: true);

        doc.Undo.Execute(new SetTextContentCommand(doc, rootId, "New"));

        var edited = (XdmElement)doc.Resolve(rootId)!;
        Assert.NotSame(flagged, edited);
        Assert.Equal(PhoenixmlDb.Xdm.XdmTypeName.XsString, edited.TypeAnnotation);
        Assert.True(edited.IsIdContent);
    }

    [Fact]
    public void TextNodeEditRejectsDuplicateLinkWithoutChangingTree()
    {
        var (doc, rootId) = ParseRoot("<root>One</root>");
        var original = (XdmElement)doc.Resolve(rootId)!;
        var textId = original.Children[0];
        var text = doc.Resolve(textId);
        var parent = SetRawElement(
            doc, original, [textId, textId], original.TypeAnnotation, original.IsIdContent);
        var cmd = SetTextContentCommand.ForTextNode(doc, rootId, textId, "New");

        Assert.Throws<InvalidOperationException>(() => cmd.Apply(doc));

        Assert.Same(parent, doc.Resolve(rootId));
        Assert.Same(text, doc.Resolve(textId));
        Assert.Equal("text:One|text:One", DescribeChildren(doc, rootId));
        Assert.Empty(cmd.ReferencedNodeIds);
    }

    [Fact]
    public void ValueEditWithTextsAndElementChildThrowsWithoutChangingTree()
    {
        var (doc, rootId) = ParseRoot("<root>One<b>Bold</b>Two</root>");
        var root = doc.Resolve(rootId);
        var cmd = new SetTextContentCommand(doc, rootId, "New");

        Assert.Throws<InvalidOperationException>(() => cmd.Apply(doc));

        Assert.Same(root, doc.Resolve(rootId));
        Assert.Equal("text:One|element:b|text:Two", DescribeChildren(doc, rootId));
        Assert.Empty(cmd.ReferencedNodeIds);
    }

    [Fact]
    public void RedoOfMergedTextNodeEditsUsesSecondValue()
    {
        var (doc, rootId) = ParseRoot("<root>One<!--note-->Two</root>");
        var textId = ((XdmElement)doc.Resolve(rootId)!).Children[0];

        doc.Undo.Execute(SetTextContentCommand.ForTextNode(doc, rootId, textId, "First"));
        doc.Undo.Execute(SetTextContentCommand.ForTextNode(doc, rootId, textId, "Second"));
        doc.Undo.Undo();

        Assert.Equal("text:One|comment:note|text:Two", DescribeChildren(doc, rootId));
        Assert.False(doc.Undo.CanUndo);

        doc.Undo.Redo();

        Assert.Equal("text:Second|comment:note|text:Two", DescribeChildren(doc, rootId));
    }

    // Sets a value that the parser could remove, such as text that is only whitespace.
    private static void SetRawText(XmlDocument doc, NodeId textId, string value)
    {
        var source = (XdmText)doc.Resolve(textId)!;
        doc.ReplaceNode(textId, new XdmText
        {
            Id = source.Id,
            Document = source.Document,
            Parent = source.Parent,
            Value = value,
        });
    }

    // Sets children and flags that the parser would not create from the test XML.
    private static XdmElement SetRawElement(
        XmlDocument doc,
        XdmElement source,
        IReadOnlyList<NodeId> children,
        PhoenixmlDb.Xdm.XdmTypeName typeAnnotation,
        bool isIdContent)
    {
        var replacement = new XdmElement
        {
            Id = source.Id,
            Document = source.Document,
            Parent = source.Parent,
            Namespace = source.Namespace,
            LocalName = source.LocalName,
            Prefix = source.Prefix,
            Attributes = source.Attributes,
            Children = children,
            NamespaceDeclarations = source.NamespaceDeclarations,
            TypeAnnotation = typeAnnotation,
            IsIdContent = isIdContent,
        };
        doc.ReplaceNode(source.Id, replacement);
        return replacement;
    }

    private static (XmlDocument Doc, NodeId RootId) ParseRoot(string xml)
    {
        var (result, nsTable) = XmlDocument.ParseXml(xml);
        var doc = new XmlDocument(
            PlatformDocumentId.New(), source: null, "test.xml", result, nsTable);
        return (doc, result.Document.DocumentElement!.Value);
    }

    private static string DescribeChildren(XmlDocument doc, NodeId elementId) =>
        string.Join("|", ((XdmElement)doc.Resolve(elementId)!).Children.Select(id =>
            doc.Resolve(id) switch
            {
                XdmText t => $"text:{t.Value}",
                XdmComment c => $"comment:{c.Value}",
                XdmProcessingInstruction pi => $"pi:{pi.Target} {pi.Value}",
                XdmElement e => $"element:{e.LocalName}",
                _ => "missing",
            }));
}
