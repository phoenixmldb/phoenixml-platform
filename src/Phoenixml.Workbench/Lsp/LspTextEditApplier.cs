using System;
using System.Collections.Generic;
using System.Linq;

namespace Phoenixml.Workbench.Lsp;

/// <summary>Turns LSP text edits into offset edits and applies them to a string.</summary>
public static class LspTextEditApplier
{
    /// <summary>
    /// Converts each edit to an (offset, length, text) replacement in <paramref name="text"/>, last
    /// replacement first, so applying them in order never shifts one still to come.
    /// </summary>
    public static IReadOnlyList<(int Offset, int Length, string NewText)> ToReplacements(string text, IEnumerable<LspTextEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(edits);
        var starts = LineStarts(text);
        return edits
            .Select(e =>
            {
                var from = OffsetOf(text, starts, e.Range.Start);
                var to = Math.Max(from, OffsetOf(text, starts, e.Range.End));
                return (Offset: from, Length: to - from, e.NewText);
            })
            .OrderByDescending(r => r.Offset)
            .ToList();
    }

    /// <summary>Returns <paramref name="text"/> with <paramref name="edits"/> applied.</summary>
    public static string Apply(string text, IEnumerable<LspTextEdit> edits)
    {
        foreach (var (offset, length, newText) in ToReplacements(text, edits))
            text = string.Concat(text.AsSpan(0, offset), newText, text.AsSpan(offset + length));
        return text;
    }

    private static List<int> LineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n') starts.Add(i + 1);
            else if (text[i] == '\r' && !(i + 1 < text.Length && text[i + 1] == '\n')) starts.Add(i + 1);
        }

        return starts;
    }

    private static int OffsetOf(string text, List<int> starts, LspPosition p)
    {
        if (p.Line >= starts.Count) return text.Length;
        return Math.Min(starts[p.Line] + p.Character, text.Length);
    }
}
