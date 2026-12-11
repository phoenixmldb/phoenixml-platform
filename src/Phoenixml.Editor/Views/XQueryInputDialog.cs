using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Phoenixml.Workbench.IO;

namespace Phoenixml.Editor.Views;

internal enum XQueryInputKind { File, Directory }

internal sealed record XQueryInput(XQueryInputKind Kind, string Path);

internal sealed class XQueryInputDialog : Window
{
    private readonly IFileDialog _dialogs;

    private XQueryInputDialog(IFileDialog dialogs)
    {
        _dialogs = dialogs;
        Title = "Choose XQuery input";
        Width = 430;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;
        var file = new Button { Content = "One XML file...", IsDefault = true };
        var directory = new Button { Content = "Directory of XML files..." };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        file.Click += async (_, _) =>
        {
            var path = await _dialogs.OpenFileAsync(
                "Choose the context XML file",
                [new FileFilter("XML files", ["*.xml"]), new FileFilter("All files", ["*.*"])],
                CancellationToken.None);
            if (path is not null) Close(new XQueryInput(XQueryInputKind.File, path));
        };
        directory.Click += async (_, _) =>
        {
            var path = await _dialogs.OpenFolderAsync("Choose XML collection folder", CancellationToken.None);
            if (path is not null) Close(new XQueryInput(XQueryInputKind.Directory, path));
        };
        cancel.Click += (_, _) => Close(null);
        Content = new StackPanel
        {
            Margin = new Thickness(14),
            Spacing = 10,
            Children =
            {
                new TextBlock
                {
                    Text = "Run with one XML context file, or populate collection() with every XML file in a folder (including subfolders).",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                },
                new StackPanel { Spacing = 8, Children = { file, directory } },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { cancel },
                },
            },
        };
    }

    public static async Task<XQueryInput?> ShowAsync(Window owner, IFileDialog dialogs)
    {
        var dialog = new XQueryInputDialog(dialogs);
        return await dialog.ShowDialog<XQueryInput?>(owner).ConfigureAwait(true);
    }
}
