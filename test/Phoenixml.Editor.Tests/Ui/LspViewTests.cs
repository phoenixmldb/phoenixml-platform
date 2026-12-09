using System.Collections.Concurrent;
using System.IO;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using AvaloniaEdit;
using Phoenixml.Editor.Views;
using Phoenixml.Platform.Editor.Text;
using Phoenixml.Workbench.Debugging;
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
    public async Task FormatDocumentReindentsXQuery()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xq");
        const string Query = "declare function local:f($x) {\nfor $y in (1, 2)\nreturn $y\n};\nlocal:f(1)";
        await File.WriteAllTextAsync(path, Query, ct).ConfigureAwait(true);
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
        var text = view.FindControl<TextEditor>("Editor")!.Document.Text;
        Assert.Equal("declare function local:f($x) {\n  for $y in (1, 2)\n  return $y\n};\nlocal:f(1)", text);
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
    public async Task XsltViewPausesAtF9BreakpointAndCompletes()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xsl");
        var input = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xml");
        const string Xsl = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\">\n"
            + "  <xsl:template match=\"/\">\n    <out><xsl:apply-templates select=\"root/item\"/></out>\n  </xsl:template>\n"
            + "  <xsl:template match=\"item\"><line><xsl:value-of select=\".\"/></line></xsl:template>\n</xsl:stylesheet>";
        await File.WriteAllTextAsync(path, "<stylesheet/>", ct).ConfigureAwait(true);
        await File.WriteAllTextAsync(input, "<root><item>a</item></root>", ct).ConfigureAwait(true);
        var doc = await TextDocument.LoadAsync(path, ct).ConfigureAwait(true);
        doc.ReplaceAll(Xsl);
        using var process = new LspServerProcess(exe!);
        var session = LspSession.FromProcess(doc, process);
        await using var _ = session.ConfigureAwait(true);
        await session.StartAsync().ConfigureAwait(true);

        var view = new TextEditorView();
        var window = new Window { Content = view };
        window.Show();
        view.Bind(doc, session);
        var editor = view.FindControl<TextEditor>("Editor")!;
        editor.CaretOffset = editor.Document.GetOffset(5, 1);
        await view.ToggleBreakpointAsync().ConfigureAwait(true);
        Assert.Contains(5, view.BreakpointLines);
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource<XsltDebugResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        view.RenameCompleted += (_, message) =>
        {
            if (message.StartsWith("Paused at line 5:", StringComparison.Ordinal))
                paused.TrySetResult();
        };
        view.DebugCompleted += (_, result) => completed.TrySetResult(result);

        await view.StartDebuggingAsync(exe!, input).WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        await paused.Task.WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        var margin = editor.TextArea.LeftMargins.OfType<BreakpointMargin>().Single();
        Assert.Equal(5, margin.PausedLine);
        await view.ContinueDebuggingAsync().WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        var result = await completed.Task.WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        Assert.Contains("<line>a</line>", result.Output, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task XQueryViewUsesTheEditorBufferWhileDebugging()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xq");
        var input = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xml");
        const string Query = "for $x in (1, 2, 3)\nreturn $x + 1";
        await File.WriteAllTextAsync(path, "not the editor buffer", ct).ConfigureAwait(true);
        await File.WriteAllTextAsync(input, "<root/>", ct).ConfigureAwait(true);
        var doc = await TextDocument.LoadAsync(path, ct).ConfigureAwait(true);
        doc.ReplaceAll(Query);
        using var process = new LspServerProcess(exe!);
        var session = LspSession.FromProcess(doc, process);
        await using var _ = session.ConfigureAwait(true);
        await session.StartAsync().ConfigureAwait(true);

        var view = new TextEditorView();
        var window = new Window { Content = view };
        window.Show();
        view.Bind(doc, session);
        var editor = view.FindControl<TextEditor>("Editor")!;
        editor.CaretOffset = editor.Document.GetOffset(2, 1);
        await view.ToggleBreakpointAsync().ConfigureAwait(true);
        Assert.Contains(2, view.BreakpointLines);
        var sawPause = false;
        var completed = new TaskCompletionSource<XsltDebugResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        view.RenameCompleted += (_, message) =>
        {
            if (message.StartsWith("Paused at line 2:", StringComparison.Ordinal))
                sawPause = true;
        };
        view.DebugCompleted += (_, result) => completed.TrySetResult(result);

        await view.StartDebuggingAsync(exe!, input).WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!completed.Task.IsCompleted && DateTime.UtcNow < deadline)
        {
            if (sawPause)
            {
                await view.ContinueDebuggingAsync().ConfigureAwait(true);
                sawPause = false;
            }
            await Task.Delay(20, ct).ConfigureAwait(true);
        }

        var result = await completed.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
        Assert.Equal("234", result.Output);
    }

    [AvaloniaFact]
    public async Task F10StepsToTheNextXQuerySourceLine()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xq");
        var input = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xml");
        const string Query = "for $x in (1)\nreturn $x + 1";
        await File.WriteAllTextAsync(path, Query, ct).ConfigureAwait(true);
        await File.WriteAllTextAsync(input, "<root/>", ct).ConfigureAwait(true);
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
        editor.CaretOffset = editor.Document.GetOffset(1, 1);
        await view.ToggleBreakpointAsync().ConfigureAwait(true);
        var pauses = new ConcurrentQueue<int>();
        var stepped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        view.RenameCompleted += (_, message) =>
        {
            if (message.StartsWith("Paused at line ", StringComparison.Ordinal)
                && int.TryParse(message.AsSpan("Paused at line ".Length, 1), out var line))
            {
                pauses.Enqueue(line);
                if (pauses.Count == 2) stepped.TrySetResult();
            }
        };
        view.DebugCompleted += (_, _) => { };

        await view.StartDebuggingAsync(exe!, input).WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (pauses.IsEmpty && DateTime.UtcNow < deadline)
            await Task.Delay(10, ct).ConfigureAwait(true);
        await view.StepDebuggingAsync().WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);
        await stepped.Task.WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        Assert.Equal([1, 2], pauses.ToArray());
        await view.StopDebuggingAsync().ConfigureAwait(true);
    }

    [AvaloniaFact]
    public async Task BreakpointsRenderAndSurviveSwitchingDocuments()
    {
        var firstPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xq");
        var secondPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xsl");
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(firstPath, "1\n2", ct).ConfigureAwait(true);
        await File.WriteAllTextAsync(secondPath, "<a/>", ct).ConfigureAwait(true);
        var first = await TextDocument.LoadAsync(firstPath, ct).ConfigureAwait(true);
        var second = await TextDocument.LoadAsync(secondPath, ct).ConfigureAwait(true);
        var view = new TextEditorView();
        var window = new Window { Content = view };
        window.Show();

        view.Bind(first);
        var editor = view.FindControl<TextEditor>("Editor")!;
        Assert.Single(editor.TextArea.LeftMargins.OfType<BreakpointMargin>());
        editor.CaretOffset = editor.Document.GetOffset(2, 1);
        await view.ToggleBreakpointAsync().ConfigureAwait(true);
        Assert.Contains(2, view.BreakpointLines);

        view.Bind(second);
        Assert.Empty(view.BreakpointLines);
        view.Bind(first);
        Assert.Contains(2, view.BreakpointLines);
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
