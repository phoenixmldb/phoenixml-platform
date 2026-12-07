using Phoenixml.Editor.Menus;
using Xunit;

namespace Phoenixml.Editor.Tests.Menus;

public class TransformMenuTests
{
    [Theory]
    [InlineData("out/page.html", "page.html")]
    [InlineData("file:///tmp/x/a.xml", "a.xml")]
    [InlineData("chapter1", "chapter1.xml")]
    [InlineData("a/b.html?x=1#f", "b.html")]
    [InlineData("dir/", "result-document.xml")]
    public void SecondaryNameIsTheFileNameWithAnExtension(string href, string expected)
        => Assert.Equal(expected, TransformMenu.SecondaryName(href));
}
