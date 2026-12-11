using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Phoenixml.Editor.Tests.Ui;

[assembly: AvaloniaTestApplication(typeof(HeadlessTestApp))]
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace Phoenixml.Editor.Tests.Ui;

internal sealed class HeadlessTestApp : Application
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<HeadlessTestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude((Uri?)null)
        {
            Source = new Uri("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml"),
        });
    }
}

internal static class IsolatedProfile
{
    // The editor persists settings and XPath history under the user profile; keep tests off the real one.
    [ModuleInitializer]
    internal static void Init()
    {
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "phoenixml-tests-" + Environment.ProcessId);
        System.IO.Directory.CreateDirectory(dir);
        Environment.SetEnvironmentVariable("HOME", dir);
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", dir);
    }
}
