using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Phoenixml.Platform.Editor.Text;
using Phoenixml.Workbench.Lsp;
using Phoenixml.Workbench.Debugging;
using Xunit;

namespace Phoenixml.Editor.Tests.Lsp;

public class LanguageServerFeatureTests
{
    private static string? ServerPath()
    {
        var tfmDir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        var root = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Phoenixml.Editor", "bin", tfmDir.Parent!.Name, tfmDir.Name));
        var exe = Path.Combine(root, "tools", "phoenixml-lsp");
        return File.Exists(exe) ? exe : null;
    }

    [Fact]
    public async Task XQueryFeaturesRoundTripThroughTheRealServer()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xq");
        await File.WriteAllTextAsync(path, "declare function local:inc($a as xs:integer) as xs:integer { $a + 1 };\nlocal:inc(2)", ct).ConfigureAwait(true);
        var doc = await TextDocument.LoadAsync(path, ct).ConfigureAwait(true);
        using var process = new LspServerProcess(exe!);
        await using var session = LspSession.FromProcess(doc, process);
        await session.StartAsync().ConfigureAwait(true);
        var symbols = await session.RequestDocumentSymbolsAsync().WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        var hover = await session.RequestHoverAsync(0, 26).WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        var completion = await session.RequestCompletionAsync(1, 6).WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        var def = await session.RequestDefinitionAsync(1, 8).WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        var sig = await session.RequestSignatureHelpAsync(1, 10).WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        var refs = await session.RequestReferencesAsync(0, 26).WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        Assert.Contains("inc", symbols.Select(x => x.Name));
        Assert.Contains("local:inc", hover, StringComparison.Ordinal);
        Assert.Contains("inc", completion);
        Assert.NotNull(def);
        Assert.Equal(0, def.Range.Start.Line);
        Assert.NotNull(sig);
        Assert.Equal(2, refs.Length);
    }

    [Fact]
    public async Task XsltFeaturesRoundTripThroughTheRealServer()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xsl");
        const string Xsl = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\">\n<xsl:template name=\"greet\"><xsl:value-of select=\"upper-case('a')\"/></xsl:template>\n<xsl:template match=\"/\"><xsl:call-template name=\"greet\"/></xsl:template>\n</xsl:stylesheet>";
        await File.WriteAllTextAsync(path, Xsl, ct).ConfigureAwait(true);
        var doc = await TextDocument.LoadAsync(path, ct).ConfigureAwait(true);
        using var process = new LspServerProcess(exe!);
        await using var session = LspSession.FromProcess(doc, process);
        await session.StartAsync().ConfigureAwait(true);
        var symbols = await session.RequestDocumentSymbolsAsync().WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        var hover = await session.RequestHoverAsync(1, 40).WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        var completion = await session.RequestCompletionAsync(1, 5).WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        var def = await session.RequestDefinitionAsync(2, 51).WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        Assert.Contains("greet", symbols.Select(x => x.Name));
        Assert.Contains("xsl:value-of", hover, StringComparison.Ordinal);
        Assert.Contains("xsl:if", completion);
        Assert.NotNull(def);
        Assert.Equal(1, def.Range.Start.Line);
    }

    [Fact]
    public async Task XQueryRenameEditsEveryReferenceThroughTheRealServer()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xq");
        const string Src = "declare function local:inc($a as xs:integer) as xs:integer { $a + 1 };\nlocal:inc(2)";
        await File.WriteAllTextAsync(path, Src, ct).ConfigureAwait(true);
        var doc = await TextDocument.LoadAsync(path, ct).ConfigureAwait(true);
        using var process = new LspServerProcess(exe!);
        await using var session = LspSession.FromProcess(doc, process);
        await session.StartAsync().ConfigureAwait(true);
        var edit = await session.RequestRenameAsync(0, 26, "bump").WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        Assert.NotNull(edit?.Changes);
        var result = LspTextEditApplier.Apply(Src, edit.Changes.Values.Single());
        Assert.Equal(Src.Replace("local:inc", "local:bump", StringComparison.Ordinal), result);
    }

    [Fact]
    public async Task XsltCodeActionsOfferInlineVariableThroughTheRealServer()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xsl");
        const string Xsl = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\">\n<xsl:template match=\"/\"><xsl:variable name=\"v\" select=\"1\"/><xsl:value-of select=\"$v\"/></xsl:template>\n</xsl:stylesheet>";
        await File.WriteAllTextAsync(path, Xsl, ct).ConfigureAwait(true);
        var doc = await TextDocument.LoadAsync(path, ct).ConfigureAwait(true);
        using var process = new LspServerProcess(exe!);
        await using var session = LspSession.FromProcess(doc, process);
        await session.StartAsync().ConfigureAwait(true);
        var at = new LspPosition(1, 40);
        var actions = await session.RequestCodeActionsAsync(new LspRange(at, at)).WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        var inline = Assert.Single(actions, a => a.Kind == "refactor.inline");
        var result = LspTextEditApplier.Apply(Xsl, inline.Edit!.Changes!.Values.Single());
        Assert.DoesNotContain("$v", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task XQuerySemanticTokensClassifyTheDocumentThroughTheRealServer()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xq");
        await File.WriteAllTextAsync(path, "declare variable $x := 1;\nlocal:inc($x)", ct).ConfigureAwait(true);
        var doc = await TextDocument.LoadAsync(path, ct).ConfigureAwait(true);
        using var process = new LspServerProcess(exe!);
        await using var session = LspSession.FromProcess(doc, process);
        await session.StartAsync().ConfigureAwait(true);
        var tokens = await session.RequestSemanticTokensAsync().WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        Assert.Contains(tokens, t => t.Type == "variable" && t.Line == 0);
        Assert.Contains(tokens, t => t.Type == "keyword");
    }

    [Fact]
    public async Task XsltFormattingReindentsThroughTheRealServer()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xsl");
        const string Xsl = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\">\n<xsl:template match=\"/\">\n<out/></xsl:template>\n</xsl:stylesheet>";
        await File.WriteAllTextAsync(path, Xsl, ct).ConfigureAwait(true);
        var doc = await TextDocument.LoadAsync(path, ct).ConfigureAwait(true);
        using var process = new LspServerProcess(exe!);
        await using var session = LspSession.FromProcess(doc, process);
        await session.StartAsync().ConfigureAwait(true);
        var edits = await session.RequestFormattingAsync().WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        var result = LspTextEditApplier.Apply(Xsl, edits);
        Assert.Contains("\n  <xsl:template match=\"/\">\n    <out/>\n  </xsl:template>\n", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task XQueryFormattingReindentsThroughTheRealServer()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xq");
        const string Query = "declare function local:f($x) {\nfor $y in (1, 2)\nreturn {\n$y\n}\n};\nlocal:f(1)";
        await File.WriteAllTextAsync(path, Query, ct).ConfigureAwait(true);
        var doc = await TextDocument.LoadAsync(path, ct).ConfigureAwait(true);
        using var process = new LspServerProcess(exe!);
        await using var session = LspSession.FromProcess(doc, process);
        await session.StartAsync().ConfigureAwait(true);
        var edits = await session.RequestFormattingAsync().WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
        var result = LspTextEditApplier.Apply(Query, edits);
        Assert.Equal("declare function local:f($x) {\n  for $y in (1, 2)\n  return {\n    $y\n  }\n};\nlocal:f(1)", result);
    }

    [Fact]
    public async Task XsltDebugAdapterPausesAndRunsToOutput()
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
        var paused = new TaskCompletionSource<XsltDebugFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource<XsltDebugResult>(TaskCreationOptions.RunContinuationsAsynchronously);

        var adapter = await XsltDebugAdapter.StartAsync(
            exe!, path, Xsl, input, [5],
            frame => paused.TrySetResult(frame),
            result => completed.TrySetResult(result)).WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        await using var _ = adapter.ConfigureAwait(true);
        var frame = await paused.Task.WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        Assert.Equal(5, frame.Line);
        await adapter.ContinueAsync().WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        var result = await completed.Task.WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        Assert.Contains("<line>a</line>", result.Output, StringComparison.Ordinal);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task XQueryDebugAdapterPausesAndRunsToOutput()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xq");
        var input = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xml");
        const string Query = "for $x in (1, 2, 3)\nreturn $x + 1";
        await File.WriteAllTextAsync(path, "not the editor buffer", ct).ConfigureAwait(true);
        await File.WriteAllTextAsync(input, "<root/>", ct).ConfigureAwait(true);
        var paused = new TaskCompletionSource<XsltDebugFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource<XsltDebugResult>(TaskCreationOptions.RunContinuationsAsynchronously);

        var adapter = await XsltDebugAdapter.StartAsync(
            exe!, path, Query, input, [2],
            frame => paused.TrySetResult(frame),
            result => completed.TrySetResult(result),
            language: "xquery").WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        await using var _ = adapter.ConfigureAwait(true);
        var frame = await paused.Task.WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        Assert.Equal(2, frame.Line);
        Assert.Contains(frame.Variables!, variable =>
            variable.Name == "$x" && variable.Value == "1" && variable.Editable);
        Assert.Equal("7", await adapter.SetVariableAsync("$x", "7").ConfigureAwait(true));
        Assert.Equal("14", await adapter.EvaluateAsync("$x + 7").ConfigureAwait(true));

        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!completed.Task.IsCompleted && DateTime.UtcNow < deadline)
        {
            await adapter.ContinueAsync().WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
            await Task.Delay(20, ct).ConfigureAwait(true);
        }

        var result = await completed.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
        Assert.Equal("834", result.Output);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task XQueryDebugAdapterNextStopsOnTheNextLine()
    {
        var exe = ServerPath();
        Assert.SkipWhen(exe is null, "phoenixml-lsp has not been published");
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xq");
        var input = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xml");
        const string Query = "for $x in (1)\nreturn $x + 1";
        await File.WriteAllTextAsync(path, Query, ct).ConfigureAwait(true);
        await File.WriteAllTextAsync(input, "<root/>", ct).ConfigureAwait(true);
        var pauses = new System.Collections.Concurrent.ConcurrentQueue<XsltDebugFrame>();
        var secondPause = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource<XsltDebugResult>(TaskCreationOptions.RunContinuationsAsynchronously);

        var adapter = await XsltDebugAdapter.StartAsync(
            exe!, path, Query, input, [1],
            frame =>
            {
                pauses.Enqueue(frame);
                if (pauses.Count == 2) secondPause.TrySetResult();
            },
            result => completed.TrySetResult(result),
            language: "xquery").WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        await using var _ = adapter.ConfigureAwait(true);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (pauses.IsEmpty && DateTime.UtcNow < deadline)
            await Task.Delay(10, ct).ConfigureAwait(true);
        Assert.Equal(1, pauses.First().Line);

        await adapter.NextAsync().WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);
        await secondPause.Task.WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        Assert.Equal(2, pauses.Last().Line);
        await adapter.ContinueAsync().WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);
        var result = await completed.Task.WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(true);
        Assert.Equal("2", result.Output);
    }
}
