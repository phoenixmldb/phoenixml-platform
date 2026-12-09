using System;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Phoenixml.Workbench.Debugging;

namespace Phoenixml.Editor.Views;

/// <summary>Docks debug controls, current-frame details, and output below the editor.</summary>
public sealed partial class DebugPanel : UserControl
{
    public DebugPanel()
    {
        AvaloniaXamlLoader.Load(this);
        this.FindControl<Button>("StartButton")!.Click += async (_, _) => await RaiseAsync(StartRequested);
        this.FindControl<Button>("ContinueButton")!.Click += async (_, _) => await RaiseAsync(ContinueRequested);
        this.FindControl<Button>("NextButton")!.Click += async (_, _) => await RaiseAsync(NextRequested);
        this.FindControl<Button>("StepInButton")!.Click += async (_, _) => await RaiseAsync(StepInRequested);
        this.FindControl<Button>("StepOutButton")!.Click += async (_, _) => await RaiseAsync(StepOutRequested);
        this.FindControl<Button>("StopButton")!.Click += async (_, _) => await RaiseAsync(StopRequested);
        SetState(DebugPanelState.Ready, "No active debug frame");
    }

#pragma warning disable CA1003
    public event Func<Task>? StartRequested;
    public event Func<Task>? ContinueRequested;
    public event Func<Task>? NextRequested;
    public event Func<Task>? StepInRequested;
    public event Func<Task>? StepOutRequested;
    public event Func<Task>? StopRequested;
#pragma warning restore CA1003

    /// <summary>Updates controls for the current debugger state.</summary>
    public void SetState(DebugPanelState state, string frame)
    {
        this.FindControl<TextBlock>("StateText")!.Text = state.ToString();
        this.FindControl<TextBlock>("FrameText")!.Text = frame;
        this.FindControl<Button>("StartButton")!.IsEnabled = state is DebugPanelState.Ready or DebugPanelState.Completed or DebugPanelState.Failed;
        this.FindControl<Button>("ContinueButton")!.IsEnabled = state == DebugPanelState.Paused;
        this.FindControl<Button>("NextButton")!.IsEnabled = state == DebugPanelState.Paused;
        this.FindControl<Button>("StepInButton")!.IsEnabled = state == DebugPanelState.Paused;
        this.FindControl<Button>("StepOutButton")!.IsEnabled = state == DebugPanelState.Paused;
        this.FindControl<Button>("StopButton")!.IsEnabled = state is DebugPanelState.Running or DebugPanelState.Paused;
    }

    /// <summary>Replaces the displayed output/error and scrolls it to the end.</summary>
    public void SetOutput(XsltDebugResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var box = this.FindControl<TextBox>("OutputText")!;
        box.Text = result.Error ?? result.Output ?? string.Empty;
        box.CaretIndex = box.Text?.Length ?? 0;
        this.FindControl<ScrollViewer>("OutputScroll")!.ScrollToEnd();
    }

    /// <summary>Shows variables captured at the paused source location.</summary>
    public void SetVariables(IReadOnlyList<XsltDebugVariable>? variables) =>
        this.FindControl<ItemsControl>("Variables")!.ItemsSource = variables ?? [];

    /// <summary>Clears output for a new run.</summary>
    public void ClearOutput()
    {
        this.FindControl<TextBox>("OutputText")!.Text = string.Empty;
        SetVariables([]);
    }

    private static Task RaiseAsync(Func<Task>? handler) =>
        handler?.Invoke() ?? Task.CompletedTask;
}

/// <summary>Visual debugger lifecycle states.</summary>
public enum DebugPanelState
{
    Ready,
    Running,
    Paused,
    Completed,
    Failed,
}
