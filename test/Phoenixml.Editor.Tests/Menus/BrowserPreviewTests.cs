using Phoenixml.Editor.Menus;
using Xunit;

namespace Phoenixml.Editor.Tests.Menus;

public sealed class BrowserPreviewTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("preview").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void SavedCleanFileIsOpenedInPlace()
    {
        var file = Path.Combine(_dir, "page.html");
        File.WriteAllText(file, "<p>disk</p>");

        var path = BrowserPreview.Prepare("page.html", "<p>buffer</p>", new Uri(file), isDirty: false, Path.Combine(_dir, "tmp"));

        Assert.Equal(file, path);
    }

    [Fact]
    public void DirtyFileIsWrittenToTempWithCurrentText()
    {
        var file = Path.Combine(_dir, "page.html");
        File.WriteAllText(file, "<p>disk</p>");
        var tmp = Path.Combine(_dir, "tmp");

        var path = BrowserPreview.Prepare("page.html", "<p>buffer</p>", new Uri(file), isDirty: true, tmp);

        Assert.StartsWith(tmp, path, StringComparison.Ordinal);
        Assert.Equal("<p>buffer</p>", File.ReadAllText(path));
    }

    [Theory]
    [InlineData("out-result.html", "out-result.html")]
    [InlineData("data.xml", "data.xml")]
    [InlineData("notes.xq", "notes.xq.html")]
    [InlineData("a/b", "b.html")]
    public void TempNameKeepsBrowserExtensionsAndFixesOthers(string title, string expected)
    {
        var path = BrowserPreview.Prepare(title, "x", source: null, isDirty: true, Path.Combine(_dir, "tmp"));

        Assert.Equal(expected, Path.GetFileName(path));
    }
}
