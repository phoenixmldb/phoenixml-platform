using Avalonia;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using Phoenixml.Platform.Tests;

[assembly: AvaloniaTestApplication(typeof(HeadlessTestApp))]

// The headless session owns Avalonia's UI thread; tests that touch controls on other threads
// in parallel race it for that ownership.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace Phoenixml.Platform.Tests;

/// <summary>Application hosting [AvaloniaFact] tests that need a UI thread and theme.</summary>
internal sealed class HeadlessTestApp : Application
{
    /// <summary>Builds the headless app used by Avalonia tests.</summary>
    /// <returns>The configured builder.</returns>
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<HeadlessTestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    /// <inheritdoc />
    public override void Initialize() => Styles.Add(new FluentTheme());
}
