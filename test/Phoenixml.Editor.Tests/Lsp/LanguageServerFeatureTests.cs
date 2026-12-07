using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Phoenixml.Platform.Editor.Text;
using Phoenixml.Workbench.Lsp;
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
}
