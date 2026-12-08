using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace Phoenixml.Editor.Views;

internal sealed class RenamePromptDialog : Window
{
    private readonly TextBox _box;

    private RenamePromptDialog(string current)
    {
        Title = "Rename symbol";
        Width = 360;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;
        _box = new TextBox { Text = current };
        var ok = new Button { Content = "Rename", IsDefault = true };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        ok.Click += (_, _) => Close(_box.Text);
        cancel.Click += (_, _) => Close(null);
        Content = new StackPanel
        {
            Margin = new Thickness(12),
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "New name:" },
                _box,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { ok, cancel },
                },
            },
        };
        Opened += (_, _) =>
        {
            _box.Focus();
            _box.SelectAll();
        };
    }

    public static async Task<string?> ShowAsync(Window? owner, string current)
    {
        var dlg = new RenamePromptDialog(current);
        return owner is null ? null : await dlg.ShowDialog<string?>(owner).ConfigureAwait(true);
    }
}
