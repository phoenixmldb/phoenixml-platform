using System.IO;
using Phoenixml.Platform.Abstractions.Documents;

namespace Phoenixml.Workbench.Lsp;

/// <summary>
/// Maps a <see cref="DocumentKind"/> to the on-disk path of its LSP server binary.
/// Both XQuery and XSLT are served by the unified <c>&lt;rootDir&gt;/tools/phoenixml-lsp</c>,
/// produced by <c>dotnet publish</c> of the monorepo's <c>PhoenixmlDb.LanguageServer</c> into the
/// editor's <c>AppContext.BaseDirectory/tools</c>.
/// </summary>
public sealed class LspServerRegistry
{
    private readonly string _rootDir;

    /// <summary>Initializes a new registry rooted at <paramref name="rootDir"/>.</summary>
    public LspServerRegistry(string rootDir)
    {
        ArgumentNullException.ThrowIfNull(rootDir);
        _rootDir = rootDir;
    }

    /// <summary>Returns the absolute path for <paramref name="kind"/>'s server binary, or null if unsupported.</summary>
    public string? PathFor(DocumentKind kind) => kind switch
    {
        DocumentKind.XQuery or DocumentKind.Xslt => Path.Combine(_rootDir, "tools", "phoenixml-lsp"),
        _ => null,
    };
}
