using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Phoenixml.Platform.Editor.Text;
using Phoenixml.Workbench.Lsp;
using Xunit;

namespace Phoenixml.Editor.Tests.Ui;

public class CrossFileRenameTests
{
    private static LspTextEdit Rename(int start, int length, string text) =>
        new(new LspRange(new LspPosition(0, start), new LspPosition(0, start + length)), text);

    [AvaloniaFact]
    public async Task AppliesToCurrentOpenAndUnopenedFilesAfterConfirmation()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var firstPath = Path.Combine(dir.FullName, "first.xq");
            var secondPath = Path.Combine(dir.FullName, "second.xq");
            var thirdPath = Path.Combine(dir.FullName, "third.xq");
            await File.WriteAllTextAsync(firstPath, "local:old()", TestContext.Current.CancellationToken).ConfigureAwait(true);
            await File.WriteAllTextAsync(secondPath, "local:old()", TestContext.Current.CancellationToken).ConfigureAwait(true);
            await File.WriteAllTextAsync(thirdPath, "local:old()", TestContext.Current.CancellationToken).ConfigureAwait(true);
            var first = await TextDocument.LoadAsync(firstPath, TestContext.Current.CancellationToken).ConfigureAwait(true);
            var second = await TextDocument.LoadAsync(secondPath, TestContext.Current.CancellationToken).ConfigureAwait(true);
            var window = new EditorMainWindow();
            window.Window.Show();
            window.State.OpenDocument(first);
            window.State.OpenDocument(second);
            window.State.ActiveDocument = first;
            Dispatcher.UIThread.RunJobs();
            var confirmations = 0;
            window.ConfirmMultiFileRename = (files, edits) =>
            {
                confirmations++;
                Assert.Equal(2, files);
                Assert.Equal(2, edits);
                return Task.FromResult(true);
            };

            var result = await window.ApplyRenameWorkspaceEditAsync(new LspWorkspaceEdit(
                new Dictionary<string, LspTextEdit[]>
                {
                    [new Uri(firstPath).AbsoluteUri] = [Rename(6, 3, "new")],
                    [new Uri(secondPath).AbsoluteUri] = [Rename(6, 3, "new")],
                    [new Uri(thirdPath).AbsoluteUri] = [Rename(6, 3, "new")],
                })).ConfigureAwait(true);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(1, confirmations);
            Assert.Equal(new RenameApplyResult(3, 3, 0), result);
            Assert.Equal("local:new()", first.Text);
            Assert.Equal("local:new()", second.Text);
            Assert.True(second.IsDirty);
            Assert.Equal("local:old()", await File.ReadAllTextAsync(secondPath, TestContext.Current.CancellationToken).ConfigureAwait(true));
            Assert.Equal("local:new()", await File.ReadAllTextAsync(thirdPath, TestContext.Current.CancellationToken).ConfigureAwait(true));
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [AvaloniaFact]
    public async Task CancellationAppliesNoEdits()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var firstPath = Path.Combine(dir.FullName, "first.xq");
            var secondPath = Path.Combine(dir.FullName, "second.xq");
            await File.WriteAllTextAsync(firstPath, "old", TestContext.Current.CancellationToken).ConfigureAwait(true);
            await File.WriteAllTextAsync(secondPath, "old", TestContext.Current.CancellationToken).ConfigureAwait(true);
            var first = await TextDocument.LoadAsync(firstPath, TestContext.Current.CancellationToken).ConfigureAwait(true);
            var window = new EditorMainWindow();
            window.Window.Show();
            window.State.OpenDocument(first);
            Dispatcher.UIThread.RunJobs();
            window.ConfirmMultiFileRename = (_, _) => Task.FromResult(false);

            var result = await window.ApplyRenameWorkspaceEditAsync(new LspWorkspaceEdit(
                new Dictionary<string, LspTextEdit[]>
                {
                    [new Uri(firstPath).AbsoluteUri] = [Rename(0, 3, "new")],
                    [new Uri(secondPath).AbsoluteUri] = [Rename(0, 3, "new")],
                })).ConfigureAwait(true);

            Assert.Equal(new RenameApplyResult(0, 0, 0), result);
            Assert.Equal("old", first.Text);
            Assert.Equal("old", await File.ReadAllTextAsync(secondPath, TestContext.Current.CancellationToken).ConfigureAwait(true));
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
