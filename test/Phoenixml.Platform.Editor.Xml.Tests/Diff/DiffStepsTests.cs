using System.Linq;
using Phoenixml.Platform.Editor.Xml.Diff;
using Xunit;

namespace Phoenixml.Platform.Editor.Xml.Tests.Diff;

public class DiffStepsTests
{
    private static XmlDocument Parse(string xml) => XmlDocument.CreateUnsaved("doc.xml", xml);

    [Fact]
    public void RemovedAndChangedComeInLeftOrderThenAdditions()
    {
        var left = Parse("<r><a/><b k=\"1\"/><c/></r>");
        var right = Parse("<r><b k=\"2\"/><z/></r>");
        var diff = XmlDocumentDiff.Compute(left, right);
        var li = DiffIndexBuilder.Build(left, diff, DiffSide.Left);
        var ri = DiffIndexBuilder.Build(right, diff, DiffSide.Right);

        var steps = DiffSteps.Build(left, right, li, ri);

        Assert.Equal(
            [DiffKind.Removed, DiffKind.Changed, DiffKind.Removed, DiffKind.Added],
            steps.Select(s => s.Kind));
        Assert.NotNull(steps[1].Right);
        Assert.Null(steps[0].Right);
        Assert.Null(steps[3].Left);
    }

    [Fact]
    public void IdenticalDocumentsHaveNoSteps()
    {
        var a = Parse("<r><x/></r>");
        var b = Parse("<r><x/></r>");
        var diff = XmlDocumentDiff.Compute(a, b);
        Assert.Empty(DiffSteps.Build(a, b, DiffIndexBuilder.Build(a, diff, DiffSide.Left), DiffIndexBuilder.Build(b, diff, DiffSide.Right)));
    }
}
