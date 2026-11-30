using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Phoenixml.Editor.Tests.Theming;

/// <summary>
/// Source check that keeps fixed colors out of the views that use theme tokens. It does not
/// check resource keys, live theme changes, or how the colors look.
/// </summary>
public class FixedColorTests
{
    private static readonly Regex FixedColor = new(
        @"(?<![\w&])#(?:[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{3,4})(?!\w)"
        + @"|\b(?:Color|Brush|SolidColorBrush)\.Parse\b"
        + @"|\bColor\.From\w+"
        + @"|\b(?:Colors|Brushes)\.(?!Transparent\b)\w+"
        + @"|\b(?:Background|Foreground|\w*Brush|Fill|Stroke|Color)=""(?!Transparent""|\{)[^""]+""",
        RegexOptions.CultureInvariant);

    [Theory]
    [InlineData("Find/FindBar.axaml")]
    [InlineData("Find/XPathQueryBar.axaml")]
    [InlineData("Find/XPathQueryBar.axaml.cs")]
    [InlineData("Views/OutlineView.axaml")]
    [InlineData("Views/ReferencesView.axaml")]
    public void ThemedViewHasNoFixedColors(string file)
    {
        // ReadAllText throws when the file is missing, which fails the test.
        var source = File.ReadAllText(
            Path.Combine(FindRepositoryRoot(), "src", "Phoenixml.Editor", file));

        Assert.Empty(FixedColor.Matches(source).Select(match => match.Value));
    }

    [Theory]
    [InlineData("Background=\"#FFF\"")]
    [InlineData("Background=\"#8FFF\"")]
    [InlineData("Background=\"#1E1E1E\"")]
    [InlineData("Background=\"#FF1E1E1E\"")]
    [InlineData("\"#1E1E1E\"")]
    [InlineData("Color.Parse(value)")]
    [InlineData("Color.FromRgb(1, 2, 3)")]
    [InlineData("Colors.Red")]
    [InlineData("Brushes.White")]
    [InlineData("Foreground=\"White\"")]
    public void CheckFindsFixedColor(string sample) => Assert.Matches(FixedColor, sample);

    [Theory]
    [InlineData("Background=\"Transparent\"")]
    [InlineData("Brushes.Transparent")]
    [InlineData("Background=\"{DynamicResource Phoenixml.Color.Surface.Base}\"")]
    public void CheckPermitsTransparentAndThemeResources(string sample) =>
        Assert.DoesNotMatch(FixedColor, sample);

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "phoenixml-platform.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Repository root (phoenixml-platform.slnx) not found.");
    }
}
