# Phoenixml.Platform

Foundation library for the [Phoenixml](https://phoenixml.dev) family of XML-aware tools — Editor, Workbench, Studio. Apache-2.0.

## What it is

The shared, vocabulary-agnostic substrate every Phoenixml app builds on:

- **Document model** — `IDocument`, dirty tracking, command-based undo/redo with merge support, multi-document services.
- **Shell-neutral tokens** — semantic color, spacing, typography, status, and chrome contracts.
- **Hosting** — `PhoenixmlAppBuilder`, settings persistence, single-instance coordination, command registry.
- **Account** (interfaces) — license, registration, update channel. Implementations consume the licensing API documented separately.
- **Diagnostics** — structured logging + crash capture + rotating log file.
- **Localization** — `IStringLocalizer` seam from day one; English-only ships in v1, expansion is demand-driven.

Avalonia-specific editor controls, shell chrome, and themes ship separately in
`Phoenixml.Platform.Avalonia`. This keeps `Phoenixml.Platform` and
`Phoenixml.Workbench` free of UI framework dependencies so applications may use
Goo, Avalonia, or another shell.

## Why two packages

The shell-neutral foundation remains one package, while UI controls are isolated
in one framework-specific package. This avoids multiplying core packages while
preserving the licensing and dependency boundary required for alternate shells.

## Quick start

### Document model

```csharp
using Phoenixml.Platform.Abstractions.Documents;
using Phoenixml.Platform.Documents;

// Define a concrete document by deriving from Document.
public sealed class MyDocument : Document
{
    public MyDocument(Uri source)
        : base(DocumentId.New(), source, displayName: "MyDoc", DocumentKind.Xml) { }

    public override ValueTask SaveAsync(CancellationToken ct)
    {
        // …persist…
        MarkClean();
        return default;
    }
}

// Edits happen via commands on the undo stack.
var doc = new MyDocument(new Uri("file:///tmp/foo.xml"));
doc.Undo.Execute(new MyEditCommand(...));
doc.Undo.Undo();
```

### Tree + text dual-view layout (XmlNotepad's signature ergonomic)

```csharp
using Avalonia.Layout;
using Phoenixml.Platform.Editing;
using Phoenixml.Platform.Shell;

// Build a side-by-side tree + text editor inside a SplitView.
var tree = new TreeEditorView();
tree.SetProvider(myTreeProvider);   // ITreeNodeProvider supplied by your vocabulary package

var text = new TextEditorView { Text = currentDocumentText };

var split = new SplitView
{
    Orientation = Orientation.Horizontal,
    Pane1Size = 320,
    Pane1Content = tree,
    Pane2Content = text,
};

mainWindow.SetContent(split);
```

## Vocabulary bindings

The foundation is vocabulary-agnostic — the editor primitives take provider interfaces. Vocabulary-specific NuGet packages supply concrete providers:

- **`Phoenixml.Platform.Editor.Xml`** *(0.1.0)* — XML/XSD binding. `XmlDocument` backed by PhoenixmlDb.Core's XDM; `XmlTreeNodeProvider` adapts the XDM tree to `ITreeNodeProvider`; `XmlSchemaValidator` surfaces XSD validation errors as `IDiagnostic` for the Problems pane.
- *(Future)* `Phoenixml.Platform.Editor.Xslt`, `Phoenixml.Platform.Editor.XQuery` — Workbench's bindings. Live in the Workbench repo, consume `Phoenixml.Platform` from NuGet, prove the boundary works without colocation.

```csharp
using Phoenixml.Platform.Editor.Xml;

var doc = await XmlDocument.LoadAsync("/tmp/orders.xml", ct);
documentService.Add(doc);

treeView.SetProvider(doc.TreeNodes);  // wire the tree view to the document
```

## Used by

- **Phoenixml.Editor** — current Avalonia XML/XSD, XSLT and XQuery authoring app.
- **Phoenixml.Editor.Goo** — Goo-based editor host under incremental migration. It
  already uses the production Workbench commands and document models for
  open/edit/save while diagnostics, structured XML editing, and debugging move over.
- **Phoenixml.Workbench** (forthcoming) — XSLT/XQuery authoring app.

## Editor releases

The editor ships from `editor-v*` tags. The release workflow publishes Native AOT
Linux x64 and Windows x64 editor executables, packaged as a Linux archive, AppImage, and
Windows EXE installer. Every artifact also contains the platform-specific
`tools/phoenixml-lsp` executable as a self-contained managed sidecar. The sidecar stays managed
because its extension system loads user assemblies at runtime, which Native AOT cannot support.
Installing .NET is not required for either executable.

To prepare a release:

1. Update `RELEASES.md` and merge the release branch.
2. Tag the merge commit, for example `editor-v0.21.0`.
3. Push the tag. GitHub Actions builds, verifies, and attaches
   `phoenixml-editor-0.21.0-linux-x64.tar.gz`,
   `PhoenixmlEditor-0.21.0-x86_64.AppImage`,
   `PhoenixmlEditor-0.21.0-x64-Setup.exe`, and `SHA256SUMS`.

The Windows installer is locally installable and creates an uninstaller. It is Authenticode-signed
when `WIN_CERT_PFX_BASE64` and `WIN_CERT_PASSWORD` are configured in GitHub Actions; without those
secrets the release remains usable but Windows SmartScreen may warn about an unsigned publisher.

Local equivalent:

```bash
dotnet publish src/Phoenixml.Editor \
  -c Release -f net10.0 -r linux-x64 --self-contained true \
  -p:Version=0.21.0 \
  -p:PublishAot=true \
  -p:StripSymbols=true \
  -p:RequireLspServer=true \
  -p:PhoenixmlMonorepoDir=/path/to/phoenixml \
  -p:LspPublishArgs="-f net10.0 -r linux-x64 --self-contained true" \
  -o ./release/phoenixml-editor
```

## Contributing

Pull requests welcome. By submitting a contribution you agree it is licensed under Apache-2.0 and that you have the right to do so (DCO: include a `Signed-off-by:` line in commit messages, or use `git commit --signoff`).

## License

Apache-2.0. See [LICENSE](LICENSE) and [NOTICE](NOTICE).
