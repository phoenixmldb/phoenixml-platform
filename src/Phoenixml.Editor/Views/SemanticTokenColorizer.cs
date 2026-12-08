using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Phoenixml.Workbench.Lsp;

namespace Phoenixml.Editor.Views;

/// <summary>Paints the server's semantic tokens over the text, on top of the lexical highlighting.</summary>
internal sealed class SemanticTokenColorizer : DocumentColorizingTransformer
{
    private static readonly Dictionary<string, IBrush> Brushes = new(StringComparer.Ordinal)
    {
        ["namespace"] = new SolidColorBrush(Color.FromRgb(0x2A, 0x9D, 0x8F)),
        ["function"] = new SolidColorBrush(Color.FromRgb(0xC0, 0x8A, 0x1E)),
        ["variable"] = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xD6)),
        ["keyword"] = new SolidColorBrush(Color.FromRgb(0xA8, 0x5C, 0xD0)),
        ["string"] = new SolidColorBrush(Color.FromRgb(0xD9, 0x7B, 0x3F)),
        ["number"] = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50)),
    };

    private ILookup<int, LspSemanticToken> _byLine = Array.Empty<LspSemanticToken>().ToLookup(t => t.Line);

    public int TokenCount { get; private set; }

    public void SetTokens(IReadOnlyList<LspSemanticToken> tokens)
    {
        _byLine = tokens.ToLookup(t => t.Line);
        TokenCount = tokens.Count;
    }

    protected override void ColorizeLine(DocumentLine line)
    {
        foreach (var t in _byLine[line.LineNumber - 1])
        {
            if (!Brushes.TryGetValue(t.Type, out var brush)) continue;
            var start = Math.Min(line.Length, t.Start);
            var end = Math.Min(line.Length, t.Start + t.Length);
            if (end <= start) continue;
            ChangeLinePart(line.Offset + start, line.Offset + end, el => el.TextRunProperties.SetForegroundBrush(brush));
        }
    }
}
