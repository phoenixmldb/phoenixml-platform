using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Phoenixml.Platform.Editing;

/// <summary>
/// Per-node-kind label colours for the tree view. Shared by every <see cref="NodeListView"/>;
/// flipping <see cref="Enabled"/> repaints open views via <see cref="Changed"/>.
/// </summary>
public static class NodeColorPalette
{
    private static bool s_enabled = true;

    private static readonly Dictionary<string, (Color Light, Color Dark)> s_colors = new(StringComparer.Ordinal)
    {
        ["element"] = (Color.Parse("#1F5FA8"), Color.Parse("#6CB6FF")),
        ["attribute"] = (Color.Parse("#9A5B00"), Color.Parse("#E5A94D")),
        ["comment"] = (Color.Parse("#2E7D32"), Color.Parse("#7FBF7A")),
        ["pi"] = (Color.Parse("#7B3FA0"), Color.Parse("#C792EA")),
    };

    /// <summary>Whether node labels are coloured by kind. Defaults to <see langword="true"/>.</summary>
    public static bool Enabled
    {
        get => s_enabled;
        set
        {
            if (s_enabled == value) return;
            s_enabled = value;
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }

    private static double s_fontSize;

    /// <summary>Tree view font size in points; 0 keeps the theme default.</summary>
    public static double FontSize
    {
        get => s_fontSize;
        set
        {
            if (Math.Abs(s_fontSize - value) < 0.01) return;
            s_fontSize = value;
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }

    /// <summary>Raised when <see cref="Enabled"/> or <see cref="FontSize"/> changes.</summary>
    public static event EventHandler? Changed;

    /// <summary>
    /// Returns the colour for a node kind, or <see langword="null"/> when colouring is off or the
    /// kind has none (callers then use the normal text colour).
    /// </summary>
    /// <param name="colorKey">The node's <c>NodeColorKey</c>.</param>
    /// <param name="dark">Whether the active theme is dark.</param>
    public static IBrush? Resolve(string? colorKey, bool dark)
    {
        if (!s_enabled || colorKey is null || !s_colors.TryGetValue(colorKey, out var c)) return null;
        return new SolidColorBrush(dark ? c.Dark : c.Light);
    }

    /// <summary>Whether the running application is using a dark theme.</summary>
    public static bool IsDarkTheme() =>
        Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
}
