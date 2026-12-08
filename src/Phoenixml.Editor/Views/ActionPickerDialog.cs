using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Phoenixml.Editor.Views;

internal sealed class ActionPickerDialog : Window
{
    private readonly ListBox _list;

    private ActionPickerDialog(IReadOnlyList<string> titles)
    {
        Title = "Code actions";
        Width = 380;
        Height = 240;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _list = new ListBox { ItemsSource = titles, SelectedIndex = 0, Margin = new Thickness(8) };
        _list.DoubleTapped += (_, _) => Choose();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Choose(); e.Handled = true; }
            else if (e.Key == Key.Escape) { Close(null); e.Handled = true; }
        };
        Content = _list;
        Opened += (_, _) => _list.Focus();
    }

    private void Choose() => Close(_list.SelectedIndex >= 0 ? _list.SelectedIndex : null);

    public static async Task<int?> ShowAsync(Window? owner, IReadOnlyList<string> titles)
    {
        var dlg = new ActionPickerDialog(titles);
        return owner is null ? null : await dlg.ShowDialog<int?>(owner).ConfigureAwait(true);
    }
}
