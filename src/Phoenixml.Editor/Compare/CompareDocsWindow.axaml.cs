using System;
using System.Collections.Generic;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Phoenixml.Platform.Editing;
using Phoenixml.Platform.Editor.Xml;
using Phoenixml.Platform.Editor.Xml.Diff;
using Phoenixml.Platform.Editor.Xml.Tree;

namespace Phoenixml.Editor.Compare;

/// <summary>
/// Modal-style window showing two documents side-by-side with diff-tinted rows.
/// Scrolling either pane scrolls the other to the same vertical offset.
/// Read-only — find / XPath / edit interactions on each pane are intentionally not wired here.
/// </summary>
public sealed partial class CompareDocsWindow : Window
{
    /// <summary>Initializes a new <see cref="CompareDocsWindow"/>. Call <see cref="Load"/> before Show.</summary>
    public CompareDocsWindow() => InitializeComponent();

    private IReadOnlyList<DiffStep> _steps = [];
    private int _current = -1;

    /// <summary>Selects the next difference in both panes, wrapping at the end.</summary>
    public void GoToNextDifference() => Step(1);

    /// <summary>Selects the previous difference in both panes, wrapping at the start.</summary>
    public void GoToPreviousDifference() => Step(-1);

    private void Step(int direction)
    {
        if (_steps.Count == 0) return;
        _current = _current < 0
            ? (direction > 0 ? 0 : _steps.Count - 1)
            : (_current + direction + _steps.Count) % _steps.Count;
        var step = _steps[_current];
        if (step.Left is { } l) this.FindControl<NodeListView>("LeftPane")!.EnsureVisibleAndSelect(l.ToString());
        if (step.Right is { } r) this.FindControl<NodeListView>("RightPane")!.EnsureVisibleAndSelect(r.ToString());
        UpdatePosition();
    }

    private void UpdatePosition()
    {
        var text = this.FindControl<TextBlock>("PositionText");
        if (text is not null)
            text.Text = _steps.Count == 0 ? string.Empty : _current < 0 ? $"{_steps.Count} to review" : $"{_current + 1} of {_steps.Count}";
        foreach (var name in new[] { "PreviousButton", "NextButton" })
            if (this.FindControl<Button>(name) is { } b) b.IsEnabled = _steps.Count > 0;
    }

    private void Next_Click(object? sender, RoutedEventArgs e) => GoToNextDifference();

    private void Previous_Click(object? sender, RoutedEventArgs e) => GoToPreviousDifference();

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.F3) return;
        Step(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);
        e.Handled = true;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Loads two documents, computes their diff, builds per-side <see cref="DiffIndex"/>es,
    /// and binds the panes. Synced scrolling is wired after the visual tree attaches.
    /// </summary>
    public void Load(XmlDocument left, XmlDocument right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        var diff = XmlDocumentDiff.Compute(left, right);
        var header = this.FindControl<TextBlock>("HeaderText");
        if (header is not null)
            header.Text = $"{left.DisplayName} ↔ {right.DisplayName} — {diff.Changes.Count} difference(s)";

        var leftIdx = DiffIndexBuilder.Build(left, diff, DiffSide.Left);
        var rightIdx = DiffIndexBuilder.Build(right, diff, DiffSide.Right);

        var leftProvider = (XmlTreeNodeProvider)left.TreeNodes;
        var rightProvider = (XmlTreeNodeProvider)right.TreeNodes;
        leftProvider.DiffIndex = leftIdx;
        rightProvider.DiffIndex = rightIdx;

        var leftPane = this.FindControl<NodeListView>("LeftPane")!;
        var rightPane = this.FindControl<NodeListView>("RightPane")!;
        leftPane.SetProvider(leftProvider);
        rightPane.SetProvider(rightProvider);

        _steps = DiffSteps.Build(left, right, leftIdx, rightIdx);
        _current = -1;
        UpdatePosition();

        // Wire scroll sync after the window is shown — ListBox inner Scroll is null
        // until the template is applied.
        Opened += (_, _) => WireSyncedScroll(leftPane, rightPane);
    }

    private static void WireSyncedScroll(NodeListView a, NodeListView b)
    {
        var aHost = a.FindControl<ListBox>("RowsHost");
        var bHost = b.FindControl<ListBox>("RowsHost");
        if (aHost is null || bHost is null) return;
        if (aHost.Scroll is null || bHost.Scroll is null) return;

        var aScroll = aHost.Scroll;
        var bScroll = bHost.Scroll;
        var muting = false;

        aHost.AddHandler(ScrollViewer.ScrollChangedEvent, (_, _) =>
        {
            if (muting) return;
            muting = true;
            try { bScroll.Offset = bScroll.Offset.WithY(aScroll.Offset.Y); }
            finally { muting = false; }
        });
        bHost.AddHandler(ScrollViewer.ScrollChangedEvent, (_, _) =>
        {
            if (muting) return;
            muting = true;
            try { aScroll.Offset = aScroll.Offset.WithY(bScroll.Offset.Y); }
            finally { muting = false; }
        });
    }
}
