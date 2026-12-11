using System.IO;
using Avalonia.Controls;
using Avalonia.Input;
using Phoenixml.Platform.Abstractions.Documents;
using Phoenixml.Platform.Editor.Text;
using Phoenixml.Platform.Editor.Xml;
using Phoenixml.Platform.Editor.Xml.Transform;
using Phoenixml.Workbench.IO;

namespace Phoenixml.Editor.Menus;

/// <summary>
/// Builds the <c>Transform</c> menu and runs XSLT stylesheets over the active document.
/// The result opens in a new unsaved tab.
/// </summary>
internal static class TransformMenu
{
    private static readonly FileFilter[] s_xslFilters =
    [
        new FileFilter("XSLT", ["*.xsl", "*.xslt"]),
        new FileFilter("All files", ["*.*"]),
    ];

    private static readonly FileFilter[] s_xmlFilters =
    [
        new FileFilter("XML files", ["*.xml", "*.xsd", "*.xhtml"]),
        new FileFilter("All files", ["*.*"]),
    ];

    private static string? s_lastStylesheetPath;

    /// <summary>Creates the <c>_Transform</c> menu.</summary>
    /// <param name="window">The editor window.</param>
    /// <returns>The top-level menu item.</returns>
    public static MenuItem Build(EditorMainWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);

        var run = new MenuItem { Header = "_Run XSLT/XQuery..." };
        run.Click += async (_, _) => await RunAsync(window, reuseLastStylesheet: false);

        var again = new MenuItem
        {
            Header = "Run _Last Stylesheet Again",
            InputGesture = new KeyGesture(Key.F5),
        };
        again.Click += async (_, _) => await RunAsync(window, reuseLastStylesheet: true);

        var preview = new MenuItem
        {
            Header = "_Preview in Browser",
            InputGesture = new KeyGesture(Key.F6),
        };
        preview.Click += (_, _) => PreviewInBrowser(window);

        var debug = new MenuItem { Header = "_Debug XSLT/XQuery..." };
        debug.Click += async (_, _) => await window.StartDebuggingAsync();
        var breakpoint = new MenuItem { Header = "Toggle _Breakpoint (F9)" };
        breakpoint.Click += async (_, _) => await window.ToggleBreakpointAsync();
        var debugContinue = new MenuItem { Header = "_Continue Debugging (F5)" };
        debugContinue.Click += async (_, _) => await window.ContinueDebuggingAsync();
        var debugStep = new MenuItem { Header = "Step _Over (F10)" };
        debugStep.Click += async (_, _) => await window.StepDebuggingAsync();
        var debugStepIn = new MenuItem { Header = "Step _Into (F11)" };
        debugStepIn.Click += async (_, _) => await window.StepIntoDebuggingAsync();
        var debugStepOut = new MenuItem { Header = "Step _Out (Shift+F11)" };
        debugStepOut.Click += async (_, _) => await window.StepOutOfDebuggingAsync();
        var debugStop = new MenuItem { Header = "S_top Debugging (Shift+F5)" };
        debugStop.Click += async (_, _) => await window.StopDebuggingAsync();

        return new MenuItem
        {
            Header = "_Transform",
            ItemsSource = new object[] { run, again, new Separator(), debug, breakpoint, debugContinue, debugStep, debugStepIn, debugStepOut, debugStop, new Separator(), preview },
        };
    }

    /// <summary>Opens the active document in the system browser.</summary>
    internal static void PreviewInBrowser(EditorMainWindow window)
    {
        var (text, source) = window.State.ActiveDocument switch
        {
            TextDocument t => (t.Text, t.Source),
            XmlDocument x => (x.ToXmlString(), x.Source),
            _ => (null, null),
        };
        if (text is null)
        {
            window.NotifyAction("Preview: open a document first");
            return;
        }

        var doc = window.State.ActiveDocument!;
        try
        {
            var path = BrowserPreview.Prepare(doc.DisplayName, text, source, doc.IsDirty, BrowserPreview.TempDirectory);
            BrowserPreview.Open(path);
            window.NotifyAction($"Opened {Path.GetFileName(path)} in the browser");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            window.NotifyAction($"Preview failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Runs a stylesheet over the active document. With an XML document active, the stylesheet is
    /// picked from disk; with a stylesheet active, its current text is applied to a picked XML file.
    /// </summary>
    internal static async Task RunAsync(EditorMainWindow window, bool reuseLastStylesheet)
    {
        var active = window.State.ActiveDocument;
        string stylesheetText;
        Uri? stylesheetUri;
        string sourceXml;
        Uri? sourceUri;
        string label;

        if (active is TextDocument { Kind: DocumentKind.XQuery } xq)
        {
            var input = await Views.XQueryInputDialog.ShowAsync(window.Window, window.FileDialog);
            if (input is null) return;
            window.NotifyAction("Running XQuery...");
            var xqueryResult = await Task.Run(() => Transform.XQueryExecutionService.RunAsync(
                xq.Text,
                input.Path,
                input.Kind == Views.XQueryInputKind.Directory,
                xq.Source,
                CancellationToken.None)).ConfigureAwait(true);
            if (!xqueryResult.Success)
            {
                window.State.OpenDocument(TextDocument.CreateUnsaved(
                    "xquery-errors.txt", DocumentKind.Unknown, xqueryResult.Error ?? "XQuery failed"));
                window.NotifyAction("XQuery failed — details opened in a new tab");
                return;
            }
            var resultLabel = input.Kind == Views.XQueryInputKind.Directory
                ? Path.GetFileName(Path.TrimEndingDirectorySeparator(input.Path))
                : Path.GetFileNameWithoutExtension(input.Path);
            var resultKind = xqueryResult.Output.TrimStart().StartsWith('<')
                ? DocumentKind.Xml
                : DocumentKind.Unknown;
            window.State.OpenDocument(TextDocument.CreateUnsaved(
                $"{resultLabel}-xquery-result" + (resultKind == DocumentKind.Xml ? ".xml" : ".txt"),
                resultKind,
                xqueryResult.Output));
            window.NotifyAction($"XQuery complete — {xqueryResult.InputCount} input document{(xqueryResult.InputCount == 1 ? "" : "s")}");
            return;
        }
        else if (active is TextDocument { Kind: DocumentKind.Xslt } xsl)
        {
            var sourcePath = await window.FileDialog.OpenFileAsync("Choose the XML to transform", s_xmlFilters, CancellationToken.None);
            if (sourcePath is null) return;
            try
            {
                sourceXml = await File.ReadAllTextAsync(sourcePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                window.NotifyAction($"Transform: cannot read {Path.GetFileName(sourcePath)}: {ex.Message}");
                return;
            }

            stylesheetText = xsl.Text;
            stylesheetUri = xsl.Source;
            sourceUri = new Uri(sourcePath);
            label = Path.GetFileNameWithoutExtension(sourcePath);
        }
        else if (active is XmlDocument xml)
        {
            var path = reuseLastStylesheet ? s_lastStylesheetPath : null;
            if (path is null)
            {
                if (reuseLastStylesheet)
                {
                    window.NotifyAction("Transform: no stylesheet has been run yet");
                    return;
                }

                path = await window.FileDialog.OpenFileAsync("Choose a stylesheet", s_xslFilters, CancellationToken.None);
                if (path is null) return;
            }

            try
            {
                stylesheetText = await File.ReadAllTextAsync(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                window.NotifyAction($"Transform: cannot read {Path.GetFileName(path)}: {ex.Message}");
                return;
            }

            s_lastStylesheetPath = path;
            stylesheetUri = new Uri(path);
            sourceXml = xml.ToXmlString();
            sourceUri = xml.Source;
            label = Path.GetFileNameWithoutExtension(xml.DisplayName);
        }
        else
        {
            window.NotifyAction("Transform: open an XML document or an XSLT stylesheet first");
            return;
        }

        window.NotifyAction("Transforming...");
        var result = await Task.Run(() => XsltTransformService.RunAsync(
            stylesheetText, stylesheetUri, sourceXml, sourceUri, CancellationToken.None));

        if (!result.Success)
        {
            var report = result.Error + (result.Messages.Count > 0
                ? Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, result.Messages)
                : string.Empty);
            window.State.OpenDocument(TextDocument.CreateUnsaved("transform-errors.txt", DocumentKind.Unknown, report));
            window.NotifyAction("Transform failed - details opened in a new tab");
            return;
        }

        var kind = result.Extension is ".xml" or ".xhtml" ? DocumentKind.Xml : DocumentKind.Unknown;
        window.State.OpenDocument(TextDocument.CreateUnsaved($"{label}-result{result.Extension}", kind, result.Output));
        foreach (var (href, content) in result.Secondary)
        {
            var name = SecondaryName(href);
            var secondaryKind = Path.GetExtension(name) is ".xml" or ".xhtml" ? DocumentKind.Xml : DocumentKind.Unknown;
            window.State.OpenDocument(TextDocument.CreateUnsaved(name, secondaryKind, content));
        }

        var extra = result.Secondary.Count == 0 ? string.Empty : $" - {result.Secondary.Count} extra document(s) opened";
        window.NotifyAction(result.Messages.Count == 0
            ? "Transform complete" + extra
            : $"Transform complete{extra} - {result.Messages.Count} message(s): {result.Messages[0]}");
    }

    /// <summary>A tab name for an <c>xsl:result-document</c> href: its file name, defaulting to .xml.</summary>
    internal static string SecondaryName(string href)
    {
        var name = href;
        var cut = name.IndexOfAny(['?', '#']);
        if (cut >= 0) name = name[..cut];
        name = name.Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..];
        if (name.Length == 0) name = "result-document";
        return Path.HasExtension(name) ? name : name + ".xml";
    }
}
