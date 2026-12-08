using System.IO;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using AvaloniaEdit;
using Phoenixml.Editor.Views;
using Phoenixml.Platform.Editor.Text;
using Phoenixml.Workbench.Lsp;
using Xunit;

namespace Phoenixml.Editor.Tests.Ui;

public class LspViewTests
{
    private static string? ServerPath()
    {
        var tfmDir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        var root = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Phoenixml.Editor", "bin", tfmDir.Parent!.Name, tfmDir.Name));
        var exe = Path.Combine(root, "tools", "phoenixml-lsp");
        return File.Exists(exe) ? exe : null;
    }

    [AvaloniaFact]
    public async Task ChosenCodeActionEditsTheBuffer()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xsl");
        const string Xsl = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\">\n<xsl:template match=\"/\"><xsl:variable name=\"v\" select=\"1\"/><xsl:value-of select=\"$v\"/></xsl:template>\n</xsl:stylesheet>";
        await File.WriteAllTextAsync(path, Xsl, ct).ConfigureAwait(true);
        var doc = await TextDocument.LoadAsync(path, ct).ConfigureAwait(true);
        using var process = new LspServerProcess(exe!);
        var session = LspSession.FromProcess(doc, process);
        await using var _ = session.ConfigureAwait(true);
        await session.StartAsync().ConfigureAwait(true);

        var view = new TextEditorView();
        var window = new Window { Content = view };
        window.Show();
        view.Bind(doc, session);
        var editor = view.FindControl<TextEditor>("Editor")!;
        editor.CaretOffset = Xsl.IndexOf("name=\"v\"", StringComparison.Ordinal);
        IReadOnlyList<string>? offered = null;
        string? status = null;
        view.PickAction = titles =>
        {
            offered = titles;
            return Task.FromResult<int?>(0);
        };
        view.RenameCompleted += (_, m) => status = m;

        await view.ShowCodeActionsAsync().WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(offered);
        Assert.DoesNotContain("$v", editor.Document.Text, StringComparison.Ordinal);
        Assert.Contains("2 edits", status, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task ViewPaintsSemanticTokensFromTheServer()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xq");
        await File.WriteAllTextAsync(path, "declare variable $x := 1;\nlocal:inc($x)", ct).ConfigureAwait(true);
        var doc = await TextDocument.LoadAsync(path, ct).ConfigureAwait(true);
        using var process = new LspServerProcess(exe!);
        var session = LspSession.FromProcess(doc, process);
        await using var _ = session.ConfigureAwait(true);
        await session.StartAsync().ConfigureAwait(true);

        var view = new TextEditorView();
        var window = new Window { Content = view };
        window.Show();
        view.Bind(doc, session);
        await view.RefreshSemanticTokensAsync().WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);

        Assert.True(view.SemanticTokenCount > 0);
    }

    [AvaloniaFact]
    public async Task FormatDocumentReindentsTheBuffer()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xsl");
        const string Xsl = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\">\n<xsl:template match=\"/\">\n<out/></xsl:template>\n</xsl:stylesheet>";
        await File.WriteAllTextAsync(path, Xsl, ct).ConfigureAwait(true);
        var doc = await TextDocument.LoadAsync(path, ct).ConfigureAwait(true);
        using var process = new LspServerProcess(exe!);
        var session = LspSession.FromProcess(doc, process);
        await using var _ = session.ConfigureAwait(true);
        await session.StartAsync().ConfigureAwait(true);

        var view = new TextEditorView();
        var window = new Window { Content = view };
        window.Show();
        view.Bind(doc, session);
        await view.FormatDocumentAsync().WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        Dispatcher.UIThread.RunJobs();

        var text = view.FindControl<TextEditor>("Editor")!.Document.Text;
        Assert.Contains("\n    <out/>\n", text, StringComparison.Ordinal);
    }
}
