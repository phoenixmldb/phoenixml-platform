using Phoenixml.Workbench.Lsp;
using Xunit;

namespace Phoenixml.Editor.Tests.Lsp;

public class LspTextEditApplierTests
{
    private static LspTextEdit Edit(int l1, int c1, int l2, int c2, string text) =>
        new(new LspRange(new LspPosition(l1, c1), new LspPosition(l2, c2)), text);

    [Fact]
    public void AppliesSeveralEditsOnOneLineRegardlessOfOrder()
    {
        var result = LspTextEditApplier.Apply("aa bb aa", [Edit(0, 0, 0, 2, "xxx"), Edit(0, 6, 0, 8, "y")]);
        Assert.Equal("xxx bb y", result);
    }

    [Fact]
    public void ResolvesLinesAcrossCrLfAndClampsPastTheEnd()
    {
        var result = LspTextEditApplier.Apply("a\r\nbc\r\nd", [Edit(1, 1, 1, 2, "Z"), Edit(9, 0, 9, 0, "!")]);
        Assert.Equal("a\r\nbZ\r\nd!", result);
    }
}
