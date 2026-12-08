using System.Collections.Generic;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;

namespace Phoenixml.Editor.Views;

/// <summary>Highlights source lines carrying a breakpoint or the current paused debugger frame.</summary>
internal sealed class DebugLineColorizer : DocumentColorizingTransformer
{
    private static readonly IBrush s_breakpoint = new SolidColorBrush(Color.FromArgb(0x30, 0xD0, 0x40, 0x40));
    private static readonly IBrush s_paused = new SolidColorBrush(Color.FromArgb(0x50, 0xF0, 0xC0, 0x30));

    private readonly HashSet<int> _breakpoints = [];

    /// <summary>The one-based line at which the transform is paused, or zero.</summary>
    public int PausedLine { get; private set; }

    /// <summary>Replaces the set of breakpoint lines.</summary>
    public void SetBreakpoints(IEnumerable<int> lines)
    {
        _breakpoints.Clear();
        _breakpoints.UnionWith(lines);
    }

    /// <summary>Changes the paused line.</summary>
    public void SetPausedLine(int line) => PausedLine = line;

    protected override void ColorizeLine(DocumentLine line)
    {
        var brush = line.LineNumber == PausedLine ? s_paused
            : _breakpoints.Contains(line.LineNumber) ? s_breakpoint
            : null;
        if (brush is not null && line.Length > 0)
        {
            ChangeLinePart(line.Offset, line.EndOffset, el =>
                el.TextRunProperties.SetBackgroundBrush(brush));
        }
    }
}
