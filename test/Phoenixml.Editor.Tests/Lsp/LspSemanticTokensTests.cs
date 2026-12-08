using System.Text.Json;
using Phoenixml.Workbench.Lsp;
using Xunit;

namespace Phoenixml.Editor.Tests.Lsp;

public class LspSemanticTokensTests
{
    [Fact]
    public void DecodesRelativeLinesAndColumns()
    {
        // (0,2,3,type0) then same line +4 (type1) then next line col 1 (type0)
        var tokens = LspSemanticTokens.Decode([0, 2, 3, 0, 0, 0, 4, 2, 1, 0, 1, 1, 5, 0, 0], ["keyword", "variable"]);
        Assert.Equal([new LspSemanticToken(0, 2, 3, "keyword"), new LspSemanticToken(0, 6, 2, "variable"), new LspSemanticToken(1, 1, 5, "keyword")], tokens);
    }

    [Fact]
    public void ReadsTheLegendAndToleratesItsAbsence()
    {
        using var with = JsonDocument.Parse("""{"capabilities":{"semanticTokensProvider":{"legend":{"tokenTypes":["a","b"]}}}}""");
        using var without = JsonDocument.Parse("""{"capabilities":{}}""");
        Assert.Equal(["a", "b"], LspSemanticTokens.ReadLegend(with.RootElement));
        Assert.Empty(LspSemanticTokens.ReadLegend(without.RootElement));
    }
}
