using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Phoenixml.Workbench.Settings;

namespace Phoenixml.Editor.Menus;

/// <summary>Modal dialog for the editor's appearance options.</summary>
internal sealed class OptionsDialog : Window
{
    private readonly CheckBox _colorize;
    private readonly NumericUpDown _fontSize;

    private OptionsDialog(EditorSettings current)
    {
        Title = "Options";
        Width = 380;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _colorize = new CheckBox { Content = "Colour tree nodes by kind", IsChecked = current.ColorizeNodes };
        _fontSize = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 32,
            Increment = 1,
            FormatString = "0",
            Value = (decimal)current.TreeFontSize,
            Width = 100,
        };

        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80 };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };
        ok.Click += (_, _) => Close(true);
        cancel.Click += (_, _) => Close(false);

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                _colorize,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock { Text = "Tree font size (0 = default):", VerticalAlignment = VerticalAlignment.Center },
                        _fontSize,
                    },
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { ok, cancel },
                },
            },
        };
    }

    /// <summary>Shows the dialog and applies the chosen options to <paramref name="store"/> on OK.</summary>
    /// <param name="owner">Owner window.</param>
    /// <param name="store">The settings store to update.</param>
    public static async Task ShowAsync(Window owner, EditorSettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(store);

        var dialog = new OptionsDialog(store.Settings);
        var accepted = await dialog.ShowDialog<bool>(owner);
        if (!accepted) return;

        store.SetAppearance(dialog._colorize.IsChecked == true, (double)(dialog._fontSize.Value ?? 0));
    }
}
