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
        var stop = panel.FindControl<Button>("StopButton")!;

        Assert.True(start.IsEnabled);
        Assert.False(cont.IsEnabled);
        Assert.False(stop.IsEnabled);

        panel.SetState(DebugPanelState.Running, "Running");
        Assert.False(start.IsEnabled);
        Assert.False(cont.IsEnabled);
        Assert.True(stop.IsEnabled);

        panel.SetState(DebugPanelState.Paused, "Line 7: FlworOperator");
        panel.SetVariables([new XsltDebugVariable("$x", "42")]);
        Assert.True(cont.IsEnabled);
        Assert.True(next.IsEnabled);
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
        panel.StopRequested += () => { calls.Add("stop"); return Task.CompletedTask; };
        var window = new Window { Content = panel };
        window.Show();

        panel.SetState(DebugPanelState.Paused, "paused");
        panel.FindControl<Button>("ContinueButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        panel.FindControl<Button>("NextButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        panel.FindControl<Button>("StopButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Task.Yield();

        Assert.Equal(["continue", "next", "stop"], calls);
    }
}
