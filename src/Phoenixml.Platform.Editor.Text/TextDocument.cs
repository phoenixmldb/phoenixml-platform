using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Phoenixml.Platform.Abstractions.Documents;
using Phoenixml.Platform.Documents;

namespace Phoenixml.Platform.Editor.Text;

/// <summary>
/// Plain-text document model used for files the editor doesn't parse natively
/// (currently <c>.xq</c> / <c>.xsl</c>). Maintains the source as a single string +
/// a monotonically increasing version number suitable for LSP <c>textDocument/didChange</c>.
/// </summary>
public sealed class TextDocument : Document
{
    private string _text;
    private int _version;

    /// <summary>Initializes a new <see cref="TextDocument"/>.</summary>
    public TextDocument(DocumentId id, Uri? source, string displayName, DocumentKind kind, string text)
        : base(id, source, displayName, kind)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text = text;
        _version = 1;
    }

    /// <summary>Current buffer text.</summary>
    public string Text => _text;

    /// <summary>Monotonic version, incremented on every edit. Used for LSP didChange.</summary>
    public int Version => _version;

    /// <summary>
    /// Replaces the entire buffer with <paramref name="newText"/>. Increments
    /// <see cref="Version"/> and marks the document dirty. Raises <see cref="Document.Changed"/>.
    /// </summary>
    public void ReplaceAll(string newText)
    {
        ArgumentNullException.ThrowIfNull(newText);
        if (string.Equals(_text, newText, StringComparison.Ordinal)) return;
        _text = newText;
        _version++;
        RaiseChange("text edit", DocumentChangeKind.Edit);
    }

    /// <inheritdoc/>
    public override async ValueTask SaveAsync(CancellationToken ct)
    {
        if (Source is null)
            throw new InvalidOperationException("Cannot save a document with no Source URI; use SaveAsAsync.");
        var path = Source.LocalPath;
        var tempPath = path + ".tmp";
        // Resume on the caller's context: MarkClean raises Changed, and UI subscribers must not run on a pool thread.
        await File.WriteAllTextAsync(tempPath, _text, ct).ConfigureAwait(true);
        File.Move(tempPath, path, overwrite: true);
        MarkClean();
    }

    /// <summary>Saves the buffer to <paramref name="target"/> and makes that the document's source.</summary>
    /// <param name="target">Target file URI.</param>
    /// <param name="ct">Cancellation token.</param>
    public async ValueTask SaveAsAsync(Uri target, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        var path = target.LocalPath;
        var tempPath = path + ".tmp";
        // Resume on the caller's context: MarkClean raises Changed, and UI subscribers must not run on a pool thread.
        await File.WriteAllTextAsync(tempPath, _text, ct).ConfigureAwait(true);
        File.Move(tempPath, path, overwrite: true);
        Source = target;
        DisplayName = Path.GetFileName(path);
        MarkClean();
    }

    /// <summary>Creates a document that has no file yet and counts as unsaved, such as a transform result.</summary>
    /// <param name="displayName">Tab title.</param>
    /// <param name="kind">Document kind.</param>
    /// <param name="text">Initial buffer text.</param>
    /// <returns>A dirty document with no <see cref="Document.Source"/>.</returns>
    public static TextDocument CreateUnsaved(string displayName, DocumentKind kind, string text)
    {
        var doc = new TextDocument(DocumentId.New(), source: null, displayName, kind, text);
        doc.IsDirty = true;
        return doc;
    }

    /// <summary>Loads a <see cref="TextDocument"/> from a file path.</summary>
    public static async ValueTask<TextDocument> LoadAsync(string path, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(path);
        var text = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
        var displayName = Path.GetFileName(path);
        var kind = KindFromExtension(path);
        return new TextDocument(DocumentId.New(), new Uri(path), displayName, kind, text);
    }

    /// <summary>Picks <see cref="DocumentKind"/> from the file extension.</summary>
    public static DocumentKind KindFromExtension(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".xq", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".xqy", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".xquery", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".xqm", StringComparison.OrdinalIgnoreCase)
            ? DocumentKind.XQuery
            : ext.Equals(".xsl", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".xslt", StringComparison.OrdinalIgnoreCase)
                ? DocumentKind.Xslt
                : DocumentKind.Unknown;
    }
}
