using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Phoenixml.Platform.Editor.Text;
using Phoenixml.Workbench.Lsp;
using Xunit;

namespace Phoenixml.Editor.Tests.Ui;

public class CrossFileNavigationTests
{
    [AvaloniaFact]
    public async Task OpensAndActivatesAFileBackedDefinition()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var source = Path.Combine(dir.FullName, "source.xq");
            var target = Path.Combine(dir.FullName, "target.xq");
            await File.WriteAllTextAsync(source, "local:f()", TestContext.Current.CancellationToken).ConfigureAwait(true);
            await File.WriteAllTextAsync(target, "declare function local:f() { 1 };\n2", TestContext.Current.CancellationToken).ConfigureAwait(true);
            var sourceDoc = await TextDocument.LoadAsync(source, TestContext.Current.CancellationToken).ConfigureAwait(true);
            var window = new EditorMainWindow();
            window.Window.Show();
            window.State.OpenDocument(sourceDoc);
            Dispatcher.UIThread.RunJobs();

            await window.NavigateToLocationAsync(new LspLocation(
                new Uri(target).AbsoluteUri,
                new LspRange(new LspPosition(1, 0), new LspPosition(1, 1)))).ConfigureAwait(true);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(2, window.State.Tabs.Count);
            Assert.Equal(new Uri(target).AbsoluteUri, window.State.ActiveDocument!.Source!.AbsoluteUri);
            var editor = window.Window.GetVisualDescendants()
                .OfType<AvaloniaEdit.TextEditor>().Single();
            Assert.Equal(2, editor.TextArea.Caret.Line);
            Assert.Equal(1, editor.TextArea.Caret.Column);
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [AvaloniaFact]
    public async Task SwitchesToAnAlreadyOpenTargetWithoutReloading()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var one = Path.Combine(dir.FullName, "one.xq");
            var two = Path.Combine(dir.FullName, "two.xq");
            await File.WriteAllTextAsync(one, "1", TestContext.Current.CancellationToken).ConfigureAwait(true);
            await File.WriteAllTextAsync(two, "1\n2", TestContext.Current.CancellationToken).ConfigureAwait(true);
            var oneDoc = await TextDocument.LoadAsync(one, TestContext.Current.CancellationToken).ConfigureAwait(true);
            var twoDoc = await TextDocument.LoadAsync(two, TestContext.Current.CancellationToken).ConfigureAwait(true);
            var window = new EditorMainWindow();
            window.Window.Show();
            window.State.OpenDocument(oneDoc);
            window.State.OpenDocument(twoDoc);
            window.State.ActiveDocument = oneDoc;
            Dispatcher.UIThread.RunJobs();

            await window.NavigateToLocationAsync(new LspLocation(
                new Uri(two).AbsoluteUri,
                new LspRange(new LspPosition(1, 1), new LspPosition(1, 1)))).ConfigureAwait(true);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(twoDoc, window.State.ActiveDocument);
            Assert.Equal(2, window.State.Tabs.Count);
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
