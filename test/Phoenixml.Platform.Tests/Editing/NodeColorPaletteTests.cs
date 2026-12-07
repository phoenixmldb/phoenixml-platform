using Avalonia.Media;
using Phoenixml.Platform.Editing;
using Xunit;

namespace Phoenixml.Platform.Tests.Editing;

[Collection("NodeColorPalette")]
public sealed class NodeColorPaletteTests
{
    [Fact]
    public void KindsGetDifferentColoursAndThemesDiffer()
    {
        var el = Assert.IsType<SolidColorBrush>(NodeColorPalette.Resolve("element", dark: false));
        var attr = Assert.IsType<SolidColorBrush>(NodeColorPalette.Resolve("attribute", dark: false));
        var elDark = Assert.IsType<SolidColorBrush>(NodeColorPalette.Resolve("element", dark: true));

        Assert.NotEqual(el.Color, attr.Color);
        Assert.NotEqual(el.Color, elDark.Color);
        Assert.Null(NodeColorPalette.Resolve(null, dark: false));
        Assert.Null(NodeColorPalette.Resolve("text", dark: false));
    }

    [Fact]
    public void DisablingRemovesColoursAndRaisesChanged()
    {
        var raised = 0;
        void Handler(object? s, EventArgs e) => raised++;
        NodeColorPalette.Changed += Handler;
        try
        {
            NodeColorPalette.Enabled = false;
            Assert.Null(NodeColorPalette.Resolve("element", dark: false));
            NodeColorPalette.Enabled = false;
            Assert.Equal(1, raised);
        }
        finally
        {
            NodeColorPalette.Changed -= Handler;
            NodeColorPalette.Enabled = true;
        }
    }
}
