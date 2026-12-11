# Phoenixml Editor releases

## 0.21.0

The first release-oriented Phoenixml editor build.

- XML tree editing with schema-aware completion, validation, compare, undo/redo, XInclude, and browser preview.
- XSLT and XQuery text editors with diagnostics, hover, completion, definition, references, semantic highlighting, rename, code actions, and formatting.
- Cross-file definition and rename, including atomic writes for unopened files.
- XSLT and XQuery debugging through an isolated DAP process.
- Breakpoints, semantic step-in/step-over/step-out, scalar variable editing, paused expression evaluation, and debugger output controls.
- XSLT formatting plus conservative XQuery formatting.
- Published against PhoenixmlDb Core 2.8.1, XQuery 3.3.0, and XSLT 3.3.0.
- Native AOT editor in Linux tarball and AppImage artifacts, plus a locally installable Windows EXE installer.
- Self-contained managed LSP/DAP sidecar in every package; extension assemblies keep it from Native AOT.

Known limits:

- XSLT stepping stops at mapped `xsl:template` events; the engine exposes no instruction offsets inside a template.
- Compare cannot pair a moved subtree if it changed while moving.
- The fallback XQuery outline during parse errors is lexical and cannot recover an incomplete declaration start.

