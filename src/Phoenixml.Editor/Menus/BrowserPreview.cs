using System.Diagnostics;
using System.IO;

namespace Phoenixml.Editor.Menus;

/// <summary>
/// Previews the active document in the system browser. A saved, unmodified file is opened in
/// place so relative links and images resolve; anything else is written to a temp file first.
/// </summary>
internal static class BrowserPreview
{
    private static readonly string[] s_browserExtensions = [".html", ".htm", ".xhtml", ".xml", ".svg", ".txt", ".json"];

    /// <summary>Returns the file to hand to the browser, writing a temp copy when needed.</summary>
    /// <param name="displayName">Tab title, used for the extension and temp file name.</param>
    /// <param name="text">Current document text.</param>
    /// <param name="source">The document's file location, if saved.</param>
    /// <param name="isDirty">Whether the text differs from the saved file.</param>
    /// <param name="tempDir">Directory for temp copies.</param>
    public static string Prepare(string displayName, string text, Uri? source, bool isDirty, string tempDir)
    {
        ArgumentNullException.ThrowIfNull(displayName);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrEmpty(tempDir);

        if (source is { IsFile: true } && !isDirty && File.Exists(source.LocalPath))
            return source.LocalPath;

        var name = Path.GetFileName(displayName);
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        if (name.Length == 0) name = "preview";
        var ext = Path.GetExtension(name).ToLowerInvariant();
        if (Array.IndexOf(s_browserExtensions, ext) < 0) name += ".html";

        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(tempDir, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>Opens <paramref name="path"/> with the desktop's default handler.</summary>
    /// <param name="path">File to open.</param>
    public static void Open(string path)
    {
        using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    /// <summary>Temp directory shared by all previews of this session.</summary>
    public static string TempDirectory { get; } =
        Path.Combine(Path.GetTempPath(), "phoenixml-preview-" + Environment.ProcessId);
}
