using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Phoenixml.Editor.Views;

internal sealed class CrossFileRenameDialog : Window
{
    private CrossFileRenameDialog(IReadOnlyList<string> fileNames)
    {
        Title = "Rename across files";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;

        var apply = new Button { Content = "Apply", IsDefault = true };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        apply.Click += (_, _) => Close(true);
        cancel.Click += (_, _) => Close(false);
        Content = new StackPanel
        {
            Margin = new Thickness(12),
            Spacing = 10,
            Children =
            {
                new TextBlock
                {
                    Text = $"Apply the rename in {fileNames.Count} other file{(fileNames.Count == 1 ? "" : "s")}? Open files remain dirty and unopened files are written to disk.",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                },
                new ListBox { ItemsSource = fileNames, MaxHeight = 180 },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { cancel, apply },
                },
            },
        };
    }

    public static async Task<bool> ShowAsync(Window owner, IReadOnlyList<string> fileNames)
    {
        var dialog = new CrossFileRenameDialog(fileNames);
        return await dialog.ShowDialog<bool?>(owner).ConfigureAwait(true) == true;
    }
}
