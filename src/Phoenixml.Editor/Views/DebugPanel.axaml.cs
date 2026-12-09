using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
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
        this.FindControl<Button>("EvaluateButton")!.Click += async (_, _) => await EvaluateAsync();
        SetState(DebugPanelState.Ready, "No active debug frame");
    }

#pragma warning disable CA1003
    public event Func<Task>? StartRequested;
    public event Func<Task>? ContinueRequested;
    public event Func<Task>? NextRequested;
    public event Func<Task>? StepInRequested;
    public event Func<Task>? StepOutRequested;
    public event Func<Task>? StopRequested;
    public event Func<string, Task<string>>? EvaluateRequested;
    /// <summary>Raised when the user applies an edited scalar.</summary>
    public event Func<string, string, Task<bool>>? VariableEditRequested;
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
        this.FindControl<Button>("EvaluateButton")!.IsEnabled = state == DebugPanelState.Paused;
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

    private async void OnEvaluateKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await EvaluateAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Evaluates the current expression through the host and displays the result.</summary>
    public async Task EvaluateAsync()
    {
        if (EvaluateRequested is null) return;
        var expression = this.FindControl<TextBox>("EvaluateText")!.Text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(expression)) return;
        var result = this.FindControl<TextBlock>("EvaluateResult")!;
        try
        {
            result.Text = await EvaluateRequested(expression).ConfigureAwait(true);
            result.Foreground = Brushes.SkyBlue;
        }
        catch (InvalidOperationException ex)
        {
            result.Text = ex.Message;
            result.Foreground = Brushes.IndianRed;
        }
    }

    private async void OnVariableKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: XsltDebugVariable variable } box) return;
        if (e.Key == Key.Enter && variable.Editable)
        {
            e.Handled = true;
            await ApplyVariableAsync(variable, box.Text ?? string.Empty).ConfigureAwait(true);
        }
        else if (e.Key == Key.Escape)
        {
            box.Text = variable.Value;
            e.Handled = true;
        }
    }

    private async void OnVariableLostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: XsltDebugVariable variable } box
            && variable.Editable
            && !string.Equals(box.Text, variable.Value, StringComparison.Ordinal))
            await ApplyVariableAsync(variable, box.Text ?? string.Empty).ConfigureAwait(true);
    }

    private async Task ApplyVariableAsync(XsltDebugVariable variable, string value)
    {
        if (VariableEditRequested is null) return;
        if (!await VariableEditRequested.Invoke(variable.Name, value).ConfigureAwait(true))
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var box = this.FindControl<ItemsControl>("Variables")?
                    .GetVisualDescendants().OfType<TextBox>()
                    .FirstOrDefault(candidate => ReferenceEquals(candidate.DataContext, variable));
                if (box is not null) box.Text = variable.Value;
            });
    }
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
