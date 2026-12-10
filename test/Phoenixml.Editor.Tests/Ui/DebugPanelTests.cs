using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Phoenixml.Editor.Views;
using Phoenixml.Workbench.Debugging;
using Xunit;

namespace Phoenixml.Editor.Tests.Ui;

public class DebugPanelTests
{
    [AvaloniaFact]
    public void ControlsFollowTheDebuggerLifecycle()
    {
        var panel = new DebugPanel();
        var window = new Window { Content = panel };
        window.Show();
        var start = panel.FindControl<Button>("StartButton")!;
        var cont = panel.FindControl<Button>("ContinueButton")!;
        var next = panel.FindControl<Button>("NextButton")!;
        var stepIn = panel.FindControl<Button>("StepInButton")!;
        var stepOut = panel.FindControl<Button>("StepOutButton")!;
        var stop = panel.FindControl<Button>("StopButton")!;

        Assert.True(start.IsEnabled);
        Assert.False(cont.IsEnabled);
        Assert.False(stop.IsEnabled);

        panel.SetState(DebugPanelState.Running, "Running");
        Assert.False(start.IsEnabled);
        Assert.False(cont.IsEnabled);
        Assert.True(stop.IsEnabled);

        panel.SetState(DebugPanelState.Paused, "Line 7: FlworOperator");
        panel.SetVariables([new XsltDebugVariable("$x", "42", Editable: true)]);
        Assert.True(cont.IsEnabled);
        Assert.True(next.IsEnabled);
        Assert.True(stepIn.IsEnabled);
        Assert.True(stepOut.IsEnabled);
        Assert.True(stop.IsEnabled);
        var vars = panel.FindControl<ItemsControl>("Variables")!.ItemsSource as IReadOnlyList<XsltDebugVariable>;
        Assert.Single(vars!);
        Assert.Equal("$x", vars![0].Name);

        panel.SetState(DebugPanelState.Completed, "Execution completed");
        panel.SetVariables(null);
        panel.SetOutput(new XsltDebugResult("<out/>", null));
        Assert.True(start.IsEnabled);
        Assert.False(stop.IsEnabled);
        Assert.Equal("<out/>", panel.FindControl<TextBox>("OutputText")!.Text);
    }

    [AvaloniaFact]
    public async Task ControlsInvokeTheirCommands()
    {
        var panel = new DebugPanel();
        var calls = new List<string>();
        panel.StartRequested += () => { calls.Add("start"); return Task.CompletedTask; };
        panel.ContinueRequested += () => { calls.Add("continue"); return Task.CompletedTask; };
        panel.NextRequested += () => { calls.Add("next"); return Task.CompletedTask; };
        panel.StepInRequested += () => { calls.Add("step-in"); return Task.CompletedTask; };
        panel.StepOutRequested += () => { calls.Add("step-out"); return Task.CompletedTask; };
        panel.StopRequested += () => { calls.Add("stop"); return Task.CompletedTask; };
        var window = new Window { Content = panel };
        window.Show();

        panel.SetState(DebugPanelState.Paused, "paused");
        panel.FindControl<Button>("ContinueButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        panel.FindControl<Button>("NextButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        panel.FindControl<Button>("StepInButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        panel.FindControl<Button>("StepOutButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        panel.FindControl<Button>("StopButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Task.Yield();

        Assert.Equal(["continue", "next", "step-in", "step-out", "stop"], calls);
    }

    [AvaloniaFact]
    public async Task EvaluationShowsThePausedExpressionResult()
    {
        var panel = new DebugPanel();
        panel.EvaluateRequested += expression =>
            Task.FromResult(expression == "$x + 1" ? "8" : throw new InvalidOperationException("bad expression"));
        var window = new Window { Content = panel };
        window.Show();
        panel.SetState(DebugPanelState.Paused, "paused");
        panel.FindControl<TextBox>("EvaluateText")!.Text = "$x + 1";
        await panel.EvaluateAsync().ConfigureAwait(true);
        Assert.Equal("8", panel.FindControl<TextBlock>("EvaluateResult")!.Text);
    }
}
