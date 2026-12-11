using System.IO;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Phoenixml.Platform.Abstractions.Editing;
using Phoenixml.Platform.Editing;
using Phoenixml.Workbench.IO;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Phoenixml.Editor.Tests.Ui;

public class EditorWindowSmokeTests
{
    private static async Task<EditorMainWindow> LaunchWithAsync(string xml)
        => (await LaunchFileAsync(xml).ConfigureAwait(true)).Editor;

    private static async Task<(EditorMainWindow Editor, string Path)> LaunchFileAsync(string xml)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xml");
        await File.WriteAllTextAsync(path, xml, TestContext.Current.CancellationToken).ConfigureAwait(true);
        var editor = new EditorMainWindow();
        // Initial validation rebuilds the tree; wait for it before interacting with inline editors.
        var validated = false;
        editor.Validation.DiagnosticsChanged += _ => validated = true;
        editor.Window.Show();
        editor.OpenFileOnLaunch(path);
        for (var i = 0; i < 300 && (editor.State.ActiveDocument is null || !validated); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20, TestContext.Current.CancellationToken).ConfigureAwait(true);
        }

        Dispatcher.UIThread.RunJobs();
        Assert.True(validated, "initial validation should complete before interacting with the document");
        return (editor, path);
    }

    [AvaloniaFact]
    public async Task MenuBarHasFileEditTransform()
    {
        var editor = await LaunchWithAsync("<a><b/></a>").ConfigureAwait(true);
        var menu = editor.Window.GetVisualDescendants().OfType<Menu>().Single();
        var headers = menu.Items.OfType<MenuItem>().Select(m => m.Header?.ToString()).ToArray();
        Assert.Contains("_Transform", headers);
        Assert.Contains("_Edit", headers);
        Assert.NotNull(editor.State.ActiveDocument);
    }

    private static void Click(EditorMainWindow editor, string topHeader, string itemHeader)
    {
        var menu = editor.Window.GetVisualDescendants().OfType<Menu>().Single();
        var top = menu.Items.OfType<MenuItem>().Single(m => m.Header?.ToString() == topHeader);
        var item = top.Items.OfType<MenuItem>().Single(m => m.Header?.ToString() == itemHeader);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }

    [AvaloniaFact]
    public async Task EditDuplicateCopiesTheSelectedElement()
    {
        var editor = await LaunchWithAsync("<a><b/></a>").ConfigureAwait(true);
        var tree = editor.Window.GetVisualDescendants().OfType<NodeListView>().First();
        var docElement = tree.Provider!.GetChildren(tree.Provider.Roots[0]).Single();
        var b = tree.Provider.GetChildren(docElement).Single();
        tree.EnsureVisibleAndSelect(b.Id);
        Dispatcher.UIThread.RunJobs();

        Click(editor, "_Edit", "_Duplicate");
        Dispatcher.UIThread.RunJobs();

        var xml = ((Phoenixml.Platform.Editor.Xml.XmlDocument)editor.State.ActiveDocument!).ToXmlString();
        Assert.True(System.Text.RegularExpressions.Regex.Count(xml, "<b ") == 2, xml);
    }

    private sealed class FixedFileDialog(string? path) : IFileDialog
    {
        public Task<string?> OpenFileAsync(string title, IReadOnlyList<FileFilter> filters, CancellationToken ct)
            => Task.FromResult(path);

        public Task<string?> SaveFileAsync(string title, string defaultExtension, IReadOnlyList<FileFilter> filters, CancellationToken ct)
            => Task.FromResult<string?>(null);

        public Task<string?> OpenFolderAsync(string title, CancellationToken ct)
            => Task.FromResult(path);
    }

    [AvaloniaFact]
    public async Task RunXsltOpensPrimaryAndSecondaryResultTabs()
    {
        var xsl = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xsl");
        await File.WriteAllTextAsync(xsl, """
            <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
              <xsl:template match="/">
                <out/>
                <xsl:result-document href="extra.xml"><extra/></xsl:result-document>
              </xsl:template>
            </xsl:stylesheet>
            """, TestContext.Current.CancellationToken).ConfigureAwait(true);
        var editor = await LaunchWithAsync("<a/>").ConfigureAwait(true);
        editor.FileDialog = new FixedFileDialog(xsl);

        await Phoenixml.Editor.Menus.TransformMenu.RunAsync(editor, reuseLastStylesheet: false).ConfigureAwait(true);
        Dispatcher.UIThread.RunJobs();

        var names = editor.State.Tabs.Select(t => t.Document.DisplayName).ToArray();
        Assert.Equal(3, names.Length);
        Assert.Contains(names, n => n.Contains("-result", StringComparison.Ordinal));
        Assert.Contains("extra.xml", names);
    }

    [AvaloniaFact]
    public async Task TabInRenameBoxCompletesFromSchemaAndShowsCandidateList()
    {
        var dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "s.xsd"), """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
              <xs:element name="root"><xs:complexType><xs:sequence>
                <xs:element name="alpha" type="xs:string"/>
                <xs:element name="alto" type="xs:string"/>
              </xs:sequence></xs:complexType></xs:element>
            </xs:schema>
            """, TestContext.Current.CancellationToken).ConfigureAwait(true);
        var xmlPath = Path.Combine(dir, "d.xml");
        await File.WriteAllTextAsync(xmlPath,
            "<root xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:noNamespaceSchemaLocation=\"s.xsd\"><alpha>x</alpha></root>",
            TestContext.Current.CancellationToken).ConfigureAwait(true);

        var editor = new EditorMainWindow();
        editor.Window.Show();
        editor.OpenFileOnLaunch(xmlPath);
        for (var i = 0; i < 300 && editor.State.ActiveDocument is null; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20, TestContext.Current.CancellationToken).ConfigureAwait(true);
        }

        var tree = editor.Window.GetVisualDescendants().OfType<NodeListView>().First();
        var root = tree.Provider!.GetChildren(tree.Provider.Roots[0]).Single();
        var alpha = tree.Provider.GetChildren(root).Single(n => n.EditableName == "alpha");
        tree.EnsureVisibleAndSelect(alpha.Id);
        Dispatcher.UIThread.RunJobs();
        var popupField = typeof(NodeListView).GetField("_completionPopup", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var popup = (Popup?)popupField.GetValue(tree);
        TextBox? box = null;
        // The schema binds asynchronously and the rows are rebuilt when it does, so re-open the editor and retry Tab until candidates exist.
        for (var i = 0; i < 100 && popup?.IsOpen != true; i++)
        {
            box = tree.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.IsEffectivelyVisible && t.DataContext is NodeRowViewModel { IsEditing: true });
            if (box is null)
            {
                tree.BeginRenameById(alpha.Id);
                Dispatcher.UIThread.RunJobs();
                continue;
            }

            box.Text = "al";
            box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Tab });
            Dispatcher.UIThread.RunJobs();
            popup = (Popup?)popupField.GetValue(tree);
            if (popup?.IsOpen != true) await Task.Delay(50, TestContext.Current.CancellationToken).ConfigureAwait(true);
        }

        Assert.NotNull(box);
        Assert.StartsWith("al", box.Text, StringComparison.Ordinal);
        Assert.True(popup?.IsOpen, "candidate popup should be open");
    }

    [AvaloniaFact]
    public async Task TypingOpensTheCompletionListAndClickingARowFillsTheEditor()
    {
        var editor = await LaunchWithAsync("<root><alpha/></root>").ConfigureAwait(true);
        var tree = editor.Window.GetVisualDescendants().OfType<NodeListView>().First();
        tree.CompletionProvider = (_, _) => ["alpha", "alto", "beta"];
        var root = tree.Provider!.GetChildren(tree.Provider.Roots[0]).Single();
        var alpha = tree.Provider.GetChildren(root).Single();
        tree.EnsureVisibleAndSelect(alpha.Id);
        Dispatcher.UIThread.RunJobs();
        tree.BeginRenameById(alpha.Id);
        Dispatcher.UIThread.RunJobs();

        var box = tree.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.Text == "alpha");
        var popup = (Popup?)typeof(NodeListView).GetField("_completionPopup", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(tree);
        Assert.Null(popup);

        box.Text = "a";
        box.CaretIndex = 1;
        box.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "l" });
        Dispatcher.UIThread.RunJobs();
        popup = (Popup?)typeof(NodeListView).GetField("_completionPopup", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(tree);
        Assert.True(popup?.IsOpen, "typing should open the candidate list");
        var rows = (StackPanel)((ScrollViewer)((Border)popup!.Child!).Child!).Content!;
        Assert.Equal(["alpha", "alto"], rows.Children.Select(r => (string)((Border)r).Tag!));

        void Press(Key key)
        {
            box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });
            Dispatcher.UIThread.RunJobs();
        }

        Press(Key.Down);
        Assert.Equal("alpha", box.Text);
        Press(Key.Down);
        Assert.Equal("alto", box.Text);
        Assert.True(popup.IsOpen, "the list stays open while navigating");
        Press(Key.Up);
        Assert.Equal("alpha", box.Text);

        var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        var alto = rows.Children.Single(r => (string?)((Border)r).Tag == "alto");
        alto.RaiseEvent(new PointerPressedEventArgs(alto, pointer, editor.Window, new Avalonia.Point(1, 1), 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("alto", box.Text);
        Assert.False(popup.IsOpen);

        // Deleting a character re-filters the list.
        box.Text = "alx";
        box.CaretIndex = 3;
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Back, Source = box });
        box.Text = "al";
        Dispatcher.UIThread.RunJobs();
        Assert.True(popup.IsOpen, $"backspace should reopen the list; editing={(box.DataContext as NodeRowViewModel)?.IsEditing} text={box.Text} vis={box.IsEffectivelyVisible}");
        Assert.Equal(["alpha", "alto"], rows.Children.Select(r => (string)((Border)r).Tag!));
    }

    [AvaloniaTheory]
    [InlineData(0.5, "<root><b/><c><a/></c></root>")]
    [InlineData(0.05, "<root><b/><a/><c/></root>")]
    [InlineData(0.95, "<root><b/><c/><a/></root>")]
    public async Task DroppingARowReordersTheElement(double yFraction, string expected)
    {
        var editor = await LaunchWithAsync("<root><a/><b/><c/></root>").ConfigureAwait(true);
        var tree = editor.Window.GetVisualDescendants().OfType<NodeListView>().First();
        var root = tree.Provider!.GetChildren(tree.Provider.Roots[0]).Single();
        var a = tree.Provider.GetChildren(root).Single(n => n.EditableName == "a");
        var c = tree.Provider.GetChildren(root).Single(n => n.EditableName == "c");
        tree.EnsureVisibleAndSelect(a.Id);
        Dispatcher.UIThread.RunJobs();

        var targetRow = tree.GetVisualDescendants().OfType<ListBoxItem>()
            .Single(i => (i.DataContext as NodeRowViewModel)?.Node.Id == c.Id);
        using var data = new DataTransfer();
        data.Add(DataTransferItem.Create(DataFormat.CreateStringApplicationFormat("phoenixml-nodeid"), a.Id));
        var point = new Avalonia.Point(10, targetRow.Bounds.Height * yFraction);
        targetRow.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, data, targetRow, point, KeyModifiers.None));
        Dispatcher.UIThread.RunJobs();

        var xml = ((Phoenixml.Platform.Editor.Xml.XmlDocument)editor.State.ActiveDocument!).ToXmlString();
        Assert.Contains(expected, xml.Replace(" ", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    private static async Task<Window> OpenOptionsAsync(EditorMainWindow editor)
    {
        Click(editor, "_Edit", "_Options...");
        for (var i = 0; i < 50 && editor.Window.OwnedWindows.Count == 0; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20, TestContext.Current.CancellationToken).ConfigureAwait(true);
        }

        return Assert.Single(editor.Window.OwnedWindows);
    }

    private static void PressButton(Window dialog, string text)
        => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == text)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [AvaloniaFact]
    public async Task OptionsDialogOkAppliesChosenAppearance()
    {
        var editor = await LaunchWithAsync("<a/>").ConfigureAwait(true);
        var dialog = await OpenOptionsAsync(editor).ConfigureAwait(true);
        Assert.Equal("Options", dialog.Title);

        dialog.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked = false;
        dialog.GetVisualDescendants().OfType<NumericUpDown>().Single().Value = 18;
        PressButton(dialog, "OK");
        Dispatcher.UIThread.RunJobs();

        Assert.False(editor.Settings.Settings.ColorizeNodes);
        Assert.Equal(18, editor.Settings.Settings.TreeFontSize);
        Assert.Empty(editor.Window.OwnedWindows);
    }

    [AvaloniaFact]
    public async Task OptionsDialogCancelLeavesSettingsUnchanged()
    {
        var editor = await LaunchWithAsync("<a/>").ConfigureAwait(true);
        var before = editor.Settings.Settings;
        var dialog = await OpenOptionsAsync(editor).ConfigureAwait(true);

        dialog.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked = !before.ColorizeNodes;
        dialog.GetVisualDescendants().OfType<NumericUpDown>().Single().Value = 24;
        PressButton(dialog, "Cancel");
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(before.ColorizeNodes, editor.Settings.Settings.ColorizeNodes);
        Assert.Equal(before.TreeFontSize, editor.Settings.Settings.TreeFontSize);
        Assert.Empty(editor.Window.OwnedWindows);
    }

    private static async Task<(EditorMainWindow Editor, Window Dialog, string Path)> CloseDirtyWindowAsync()
    {
        var (editor, path) = await LaunchFileAsync("<a><b/></a>").ConfigureAwait(true);
        var tree = editor.Window.GetVisualDescendants().OfType<NodeListView>().First();
        var docElement = tree.Provider!.GetChildren(tree.Provider.Roots[0]).Single();
        tree.EnsureVisibleAndSelect(tree.Provider.GetChildren(docElement).Single().Id);
        Dispatcher.UIThread.RunJobs();
        Click(editor, "_Edit", "_Duplicate");
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.State.ActiveDocument!.IsDirty);

        editor.Window.Close();
        for (var i = 0; i < 50 && editor.Window.OwnedWindows.Count == 0; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20, TestContext.Current.CancellationToken).ConfigureAwait(true);
        }

        return (editor, Assert.Single(editor.Window.OwnedWindows), path);
    }

    [AvaloniaFact]
    public async Task ClosingWithUnsavedChangesPromptsAndCancelKeepsWindowOpen()
    {
        var (editor, dialog, _) = await CloseDirtyWindowAsync().ConfigureAwait(true);
        Assert.Equal("Unsaved changes", dialog.Title);

        PressButton(dialog, "Cancel");
        Dispatcher.UIThread.RunJobs();

        Assert.True(editor.Window.IsVisible);
        Assert.True(editor.State.ActiveDocument!.IsDirty);
    }

    [AvaloniaFact]
    public async Task DiscardAllClosesTheWindow()
    {
        var (editor, dialog, _) = await CloseDirtyWindowAsync().ConfigureAwait(true);

        PressButton(dialog, "Discard All");
        for (var i = 0; i < 50 && editor.Window.IsVisible; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20, TestContext.Current.CancellationToken).ConfigureAwait(true);
        }

        Assert.False(editor.Window.IsVisible);
    }

    [AvaloniaFact]
    public async Task SaveAllWritesTheFileAndClosesTheWindow()
    {
        var (editor, dialog, path) = await CloseDirtyWindowAsync().ConfigureAwait(true);

        PressButton(dialog, "Save All");
        for (var i = 0; i < 300 && editor.Window.IsVisible; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20, TestContext.Current.CancellationToken).ConfigureAwait(true);
        }

        Assert.False(editor.Window.IsVisible);
        var saved = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken).ConfigureAwait(true);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(saved, "<b"));
    }

    [AvaloniaFact]
    public void CompareWindowReportsDifferencesAndBindsBothPanes()
    {
        var left = Phoenixml.Platform.Editor.Xml.XmlDocument.CreateUnsaved("left.xml", "<a><b/></a>");
        var right = Phoenixml.Platform.Editor.Xml.XmlDocument.CreateUnsaved("right.xml", "<a><b/><c/></a>");
        var window = new Compare.CompareDocsWindow();
        window.Load(left, right);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var header = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "HeaderText");
        Assert.Contains("1 difference(s)", header.Text, StringComparison.Ordinal);
        var panes = window.GetVisualDescendants().OfType<NodeListView>().ToArray();
        Assert.Equal(2, panes.Length);
        Assert.All(panes, p => Assert.NotNull(p.Provider));
    }

    [AvaloniaFact]
    public void CompareWindowStepsThroughDifferencesWithF3()
    {
        var left = Phoenixml.Platform.Editor.Xml.XmlDocument.CreateUnsaved("left.xml", "<a><b/><c/></a>");
        var right = Phoenixml.Platform.Editor.Xml.XmlDocument.CreateUnsaved("right.xml", "<a><d/></a>");
        var window = new Compare.CompareDocsWindow();
        window.Load(left, right);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var position = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "PositionText");
        Assert.Equal("3 to review", position.Text);

        void Press(KeyModifiers mods)
        {
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F3, KeyModifiers = mods });
            Dispatcher.UIThread.RunJobs();
        }

        Press(KeyModifiers.None);
        Assert.Equal("1 of 3", position.Text);
        Press(KeyModifiers.None);
        Assert.Equal("2 of 3", position.Text);
        Press(KeyModifiers.Shift);
        Assert.Equal("1 of 3", position.Text);
        Press(KeyModifiers.Shift);
        Assert.Equal("3 of 3", position.Text);
    }

    [AvaloniaFact]
    public async Task CompareWithOpensTheDiffWindowForThePickedFile()
    {
        var editor = await LaunchWithAsync("<a><b/></a>").ConfigureAwait(true);
        var other = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xml");
        await File.WriteAllTextAsync(other, "<a><b/><c/></a>", TestContext.Current.CancellationToken).ConfigureAwait(true);
        editor.FileDialog = new FixedFileDialog(other);

        await editor.CompareWithFileAsync().ConfigureAwait(true);
        Dispatcher.UIThread.RunJobs();

        var window = Assert.Single(editor.Window.OwnedWindows.OfType<Compare.CompareDocsWindow>());
        var header = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "HeaderText");
        Assert.Contains("1 difference(s)", header.Text, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task CompareWithCancelledPickerOpensNothing()
    {
        var editor = await LaunchWithAsync("<a/>").ConfigureAwait(true);
        editor.FileDialog = new FixedFileDialog(null);

        await editor.CompareWithFileAsync().ConfigureAwait(true);

        Assert.Empty(editor.Window.OwnedWindows);
    }

    [AvaloniaFact]
    public async Task CompareWithMalformedFileReportsFailureInsteadOfOpeningAWindow()
    {
        var editor = await LaunchWithAsync("<a/>").ConfigureAwait(true);
        var bad = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xml");
        await File.WriteAllTextAsync(bad, "<a><b></a>", TestContext.Current.CancellationToken).ConfigureAwait(true);
        editor.FileDialog = new FixedFileDialog(bad);

        await editor.CompareWithFileAsync().ConfigureAwait(true);

        Assert.Empty(editor.Window.OwnedWindows);
    }

    // The editor build publishes the unified server into its own tools/ folder; point the
    // window's registry there since the test host's output doesn't contain it.
    private static string? EditorToolsRoot()
    {
        var tfmDir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        var root = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Phoenixml.Editor", "bin", tfmDir.Parent!.Name, tfmDir.Name));
        return File.Exists(Path.Combine(root, "tools", "phoenixml-lsp")) ? root : null;
    }

    [AvaloniaTheory]
    [InlineData(".xq", "let $x := (1, 2 return $x")]
    [InlineData(".xsl", "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"><xsl:template match=\"/\"><xsl:value-of select=\"1 +\"/></xsl:template></xsl:stylesheet>")]
    public async Task LanguageServerDiagnosticsReachTheProblemsPanel(string extension, string source)
    {
        var root = EditorToolsRoot();
        Assert.SkipWhen(root is null, "phoenixml-lsp has not been published (monorepo not found at build time)");

        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + extension);
        await File.WriteAllTextAsync(path, source, TestContext.Current.CancellationToken).ConfigureAwait(true);
        var editor = new EditorMainWindow();
        typeof(EditorMainWindow).GetField("_lspRegistry", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(editor, new Phoenixml.Workbench.Lsp.LspServerRegistry(root!));
        editor.Window.Show();
        editor.OpenFileOnLaunch(path);

        var problems = editor.Window.GetVisualDescendants().OfType<ProblemsView>().Single();
        var list = problems.GetVisualDescendants().OfType<ListBox>().First();
        for (var i = 0; i < 300 && list.ItemCount == 0; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(50, TestContext.Current.CancellationToken).ConfigureAwait(true);
        }

        var published = list.ItemCount > 0;
        editor.Window.Close();
        Assert.True(published, "expected the language server to publish at least one diagnostic");
    }
}
