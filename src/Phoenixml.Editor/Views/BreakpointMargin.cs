using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

namespace Phoenixml.Editor.Views;

/// <summary>Renders and toggles XSLT/XQuery line breakpoints beside AvaloniaEdit's line numbers.</summary>
internal sealed class BreakpointMargin : AbstractMargin
{
    private static readonly IBrush s_breakpoint = new SolidColorBrush(Color.FromRgb(0xD0, 0x40, 0x40));
    private static readonly IBrush s_paused = new SolidColorBrush(Color.FromRgb(0xF0, 0xC0, 0x30));
    private readonly HashSet<int> _breakpoints = [];

    /// <summary>The currently paused one-based line, or zero.</summary>
    public int PausedLine { get; private set; }

#pragma warning disable CA1003
    /// <summary>Raised when a gutter click toggles a one-based line.</summary>
    public event EventHandler<int>? ToggleRequested;
#pragma warning restore CA1003

    public BreakpointMargin()
    {
        Width = 16;
        Cursor = new Cursor(StandardCursorType.Arrow);
    }

    /// <summary>Replaces the lines rendered as breakpoints.</summary>
    public void SetBreakpoints(IEnumerable<int> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        _breakpoints.Clear();
        _breakpoints.UnionWith(lines);
        InvalidateVisual();
    }

    /// <summary>Changes the paused-line marker.</summary>
    public void SetPausedLine(int line)
    {
        PausedLine = line;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(Width, 0);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var view = TextView;
        if (view is null || !view.VisualLinesValid) return;
        var centerX = Width / 2;
        foreach (var line in view.VisualLines)
        {
            var lineNumber = line.FirstDocumentLine.LineNumber;
            var y = line.GetTextLineVisualYPosition(
                line.TextLines[0], VisualYPosition.TextMiddle) - view.VerticalOffset;
            if (lineNumber == PausedLine)
            {
                var points = new[]
                {
                    new Point(centerX - 5, y - 5),
                    new Point(centerX + 5, y),
                    new Point(centerX - 5, y + 5),
                };
                var geometry = new StreamGeometry();
                using (var ctx = geometry.Open())
                {
                    ctx.BeginFigure(points[0], true);
                    ctx.LineTo(points[1]);
                    ctx.LineTo(points[2]);
                    ctx.EndFigure(true);
                }
                context.DrawGeometry(s_paused, null, geometry);
            }
            else if (_breakpoints.Contains(lineNumber))
            {
                context.DrawEllipse(s_breakpoint, null, new Point(centerX, y), 4, 4);
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled || TextView is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        var point = e.GetPosition(TextView);
        var y = point.Y + TextView.VerticalOffset;
        var visual = TextView.GetVisualLineFromVisualTop(y);
        if (visual is null) return;
        ToggleRequested?.Invoke(this, visual.FirstDocumentLine.LineNumber);
        e.Handled = true;
    }
}
