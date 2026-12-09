using System.Linq;
using PhoenixmlDb.Xdm.Nodes;
using Phoenixml.Platform.Editor.Xml.Diff;
using Xunit;

namespace Phoenixml.Platform.Editor.Xml.Tests.Diff;

public class XmlDocumentDiffTests
{
    private static XmlDocument Parse(string xml)
    {
        var (result, nsTable) = XmlDocument.ParseXml(xml);
        return new XmlDocument(
            Phoenixml.Platform.Abstractions.Documents.DocumentId.New(),
            source: null,
            displayName: "doc.xml",
            result, nsTable);
    }

    [Fact]
    public void IdenticalDocsHaveNoDifferences()
    {
        var a = Parse("<r><x/></r>");
        var b = Parse("<r><x/></r>");
        var diff = XmlDocumentDiff.Compute(a, b);
        Assert.Empty(diff.Changes);
    }

    [Fact]
    public void AddedElementShowsAsAdded()
    {
        var a = Parse("<r><x/></r>");
        var b = Parse("<r><x/><y/></r>");
        var diff = XmlDocumentDiff.Compute(a, b);
        var change = Assert.Single(diff.Changes);
        Assert.Equal(DiffKind.Added, change.Kind);
        Assert.Equal("/r/y", change.XPath);
    }

    [Fact]
    public void RemovedElementShowsAsRemoved()
    {
        var a = Parse("<r><x/><y/></r>");
        var b = Parse("<r><x/></r>");
        var diff = XmlDocumentDiff.Compute(a, b);
        var change = Assert.Single(diff.Changes);
        Assert.Equal(DiffKind.Removed, change.Kind);
        Assert.Equal("/r/y", change.XPath);
    }

    [Fact]
    public void ChangedAttributeShowsAsChanged()
    {
        var a = Parse("<r><x a=\"1\"/></r>");
        var b = Parse("<r><x a=\"2\"/></r>");
        var diff = XmlDocumentDiff.Compute(a, b);
        var change = Assert.Single(diff.Changes);
        Assert.Equal(DiffKind.Changed, change.Kind);
        Assert.Equal("/r/x/@a", change.XPath);
        Assert.Equal("1", change.LeftValue);
        Assert.Equal("2", change.RightValue);
    }

    [Fact]
    public void ChangedTextShowsAsChanged()
    {
        var a = Parse("<r><x>old</x></r>");
        var b = Parse("<r><x>new</x></r>");
        var diff = XmlDocumentDiff.Compute(a, b);
        var change = Assert.Single(diff.Changes);
        Assert.Equal(DiffKind.Changed, change.Kind);
        Assert.Equal("/r/x", change.XPath);
        Assert.Equal("old", change.LeftValue);
        Assert.Equal("new", change.RightValue);
    }

    [Fact]
    public void DiffSurfacesBothAddedAndRemovedAtSameParent()
    {
        var a = Parse("<r><x/><y/></r>");
        var b = Parse("<r><x/><z/></r>");
        var diff = XmlDocumentDiff.Compute(a, b);
        Assert.Equal(2, diff.Changes.Count);
        Assert.Contains(diff.Changes, c => c.Kind == DiffKind.Removed && c.XPath == "/r/y");
        Assert.Contains(diff.Changes, c => c.Kind == DiffKind.Added && c.XPath == "/r/z");
    }

    [Fact]
    public void ReorderedChildrenReportTheMinimumMoved()
    {
        var a = Parse("<r><a/><b/><c/><d/></r>");
        var b = Parse("<r><b/><c/><d/><a/></r>");
        var change = Assert.Single(XmlDocumentDiff.Compute(a, b).Changes);
        Assert.Equal(DiffKind.Moved, change.Kind);
        Assert.Equal("/r/a", change.XPath);
    }

    [Fact]
    public void AddedAndRemovedChildrenAreNotCountedAsMoved()
    {
        var a = Parse("<r><a/><x/><b/></r>");
        var b = Parse("<r><a/><b/><y/></r>");
        var kinds = XmlDocumentDiff.Compute(a, b).Changes.Select(c => c.Kind).OrderBy(k => k).ToArray();
        Assert.Equal([DiffKind.Added, DiffKind.Removed], kinds);
    }

    [Fact]
    public void MovedElementIsTintedOnBothSides()
    {
        var a = Parse("<r><a/><b/></r>");
        var b = Parse("<r><b/><a/></r>");
        var diff = XmlDocumentDiff.Compute(a, b);
        Assert.Equal(1, DiffIndexBuilder.Build(a, diff, DiffSide.Left).Count);
        Assert.Equal(1, DiffIndexBuilder.Build(b, diff, DiffSide.Right).Count);
    }

    [Fact]
    public void SameNameSiblingsWithStableContentAreReportedAsMoves()
    {
        var a = Parse("<r><item id=\"a\"/><item id=\"b\"/></r>");
        var b = Parse("<r><item id=\"b\"/><item id=\"a\"/></r>");
        var moves = XmlDocumentDiff.Compute(a, b).Changes.Where(c => c.Kind == DiffKind.Moved).ToArray();
        Assert.Equal(2, moves.Length);
        Assert.Contains(moves, c => c.XPath == "/r/item[1]" && c.RightXPath == "/r/item[2]");
        Assert.Contains(moves, c => c.XPath == "/r/item[2]" && c.RightXPath == "/r/item[1]");
        Assert.DoesNotContain(moves.SelectMany(c => XmlDocumentDiffForTest.Paths(c)), p => p.EndsWith("@id", StringComparison.Ordinal));
    }

    [Fact]
    public void IdenticalSubtreeMovedBetweenParentsPairsItsOldAndNewPaths()
    {
        var a = Parse("<r><a><item id=\"x\"/></a><b/></r>");
        var b = Parse("<r><a/><b><item id=\"x\"/></b></r>");
        var diff = XmlDocumentDiff.Compute(a, b);
        var move = Assert.Single(diff.Changes, c => c.Kind == DiffKind.Moved && c.XPath == "/r/a/item");
        Assert.Equal("/r/b/item", move.RightXPath);
        Assert.DoesNotContain(diff.Changes, c => c.Kind is DiffKind.Added or DiffKind.Removed && c.XPath.Contains("item", StringComparison.Ordinal));
    }

    [Fact]
    public void MoveStepPairsDifferentPaths()
    {
        var a = Parse("<r><item id=\"a\"/><item id=\"b\"/></r>");
        var b = Parse("<r><item id=\"b\"/><item id=\"a\"/></r>");
        var diff = XmlDocumentDiff.Compute(a, b);
        var left = DiffIndexBuilder.Build(a, diff, DiffSide.Left);
        var right = DiffIndexBuilder.Build(b, diff, DiffSide.Right);
        var steps = DiffSteps.Build(a, b, left, right);
        Assert.All(steps, step =>
        {
            Assert.NotNull(step.Left);
            Assert.NotNull(step.Right);
        });
    }

    private static class XmlDocumentDiffForTest
    {
        public static IEnumerable<string> Paths(DiffChange change)
        {
            yield return change.XPath;
            if (change.RightXPath is not null) yield return change.RightXPath;
        }
    }
}
