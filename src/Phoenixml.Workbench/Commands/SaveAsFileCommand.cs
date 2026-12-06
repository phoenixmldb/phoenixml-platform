using System;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using Phoenixml.Platform.Editor.Text;
using Phoenixml.Platform.Editor.Xml;
using Phoenixml.Workbench.IO;
using Phoenixml.Workbench.Settings;
using Phoenixml.Workbench.ViewModels;

namespace Phoenixml.Workbench.Commands;

/// <summary>
/// Show the Save As picker and write the active document to the chosen path.
/// Handles XML documents and text documents (XSLT, XQuery, transform results).
/// </summary>
public static class SaveAsFileCommand
{
    private static readonly FileFilter[] s_xmlFilters =
    [
        new FileFilter("XML files", ["*.xml"]),
    ];

    public static async Task ExecuteAsync(
        IFileDialog dialog,
        EditorState state,
        EditorSettingsStore settings,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(settings);

        switch (state.ActiveDocument)
        {
            case XmlDocument xml:
            {
                var path = await dialog.SaveFileAsync("Save XML file", ".xml", s_xmlFilters, ct).ConfigureAwait(true);
                if (path is null) return;
                await xml.SaveAsAsync(new Uri(path), ct).ConfigureAwait(true);
                settings.RecordRecentFile(path);
                break;
            }

            case TextDocument text:
            {
                var ext = Path.GetExtension(text.DisplayName);
                if (string.IsNullOrEmpty(ext)) ext = ".txt";
                var filters = new[] { new FileFilter("Files", ["*" + ext]), new FileFilter("All files", ["*.*"]) };
                var path = await dialog.SaveFileAsync("Save file", ext, filters, ct).ConfigureAwait(true);
                if (path is null) return;
                await text.SaveAsAsync(new Uri(path), ct).ConfigureAwait(true);
                settings.RecordRecentFile(path);
                break;
            }
        }
    }
}
