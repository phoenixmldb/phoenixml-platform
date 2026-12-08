using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Phoenixml.Workbench.Lsp;

/// <summary>One decoded semantic token: zero-based line and start column, length and token type name.</summary>
public sealed record LspSemanticToken(int Line, int Start, int Length, string Type);

/// <summary>Reads the semantic-token legend and decodes relative-encoded token data.</summary>
public static class LspSemanticTokens
{
    /// <summary>The standard token types the client understands and declares to the server.</summary>
    public static readonly string[] KnownTypes = ["namespace", "function", "variable", "keyword", "string", "number"];

    /// <summary>The only token encoding LSP defines.</summary>
    public static readonly string[] Formats = ["relative"];

    /// <summary>Extracts <c>capabilities.semanticTokensProvider.legend.tokenTypes</c> from an initialize result.</summary>
    public static string[] ReadLegend(JsonElement initializeResult)
    {
        if (initializeResult.ValueKind != JsonValueKind.Object
            || !initializeResult.TryGetProperty("capabilities", out var caps)
            || caps.ValueKind != JsonValueKind.Object
            || !caps.TryGetProperty("semanticTokensProvider", out var provider)
            || provider.ValueKind != JsonValueKind.Object
            || !provider.TryGetProperty("legend", out var legend)
            || legend.ValueKind != JsonValueKind.Object
            || !legend.TryGetProperty("tokenTypes", out var types)
            || types.ValueKind != JsonValueKind.Array) return [];
        var list = new List<string>();
        foreach (var t in types.EnumerateArray()) list.Add(t.GetString() ?? string.Empty);
        return [.. list];
    }

    /// <summary>Decodes LSP's five-integers-per-token relative encoding.</summary>
    public static IReadOnlyList<LspSemanticToken> Decode(IReadOnlyList<int> data, IReadOnlyList<string> legend)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(legend);
        var tokens = new List<LspSemanticToken>(data.Count / 5);
        int line = 0, start = 0;
        for (var i = 0; i + 4 < data.Count; i += 5)
        {
            line += data[i];
            start = data[i] == 0 ? start + data[i + 1] : data[i + 1];
            var type = data[i + 3];
            if (type >= 0 && type < legend.Count)
                tokens.Add(new LspSemanticToken(line, start, data[i + 2], legend[type]));
        }

        return tokens;
    }
}
