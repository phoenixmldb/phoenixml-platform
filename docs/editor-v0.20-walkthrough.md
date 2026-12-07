# Phoenixml Editor v0.20 walkthrough

Closes the main XMLNotepad gaps: XSLT transforms, browser preview, XInclude
expansion, duplicate, node colouring, an options dialog and Tab completion in
the tree's inline editors.

## Dependency update

- `PhoenixmlDb.Core` 2.8.0, `PhoenixmlDb.XQuery` 3.2.0, `PhoenixmlDb.Xslt` 3.2.0
- Avalonia 11.3.23, Microsoft.NET.Test.Sdk 18.12

Held back: xunit.v3 and runner 4.x (CI uses VSTest), Avalonia 12 / AvaloniaEdit 12
(needs a migration: compiled bindings by default, `ExtendClientAreaChromeHints`
removed, `Avalonia.Diagnostics` discontinued, drag API change), Material.Icons 3
and Microsoft.Extensions 11.x.

## What's new

### Transform menu

- **Transform > Run XSLT...** picks a stylesheet and runs it over the active
  document. The result opens as a new unsaved document.
- **Transform > Run Last Stylesheet Again** (**F5**) reuses the previous stylesheet.
- **Transform > Preview in Browser** (**F6**) opens the active document in the
  system browser. A saved, clean file opens in place; otherwise a temporary copy
  is written under `/tmp/phoenixml-preview-<pid>`.

An embedded WebView was evaluated and rejected: `WebView.Avalonia` needs
webkit2gtk 4.0 (Arch ships 4.1) and the official control needs a paid licence.

### File > Expand XIncludes

Resolves `xi:include` into a new unsaved document. Supports `parse="xml"` and
`parse="text"`, `xi:fallback`, include-loop detection, `xpointer` by id and
`element()` scheme, and `xml:base` fix-up. Failures raise `XIncludeException`.

### Edit menu

- **Duplicate** (**Ctrl+D**) inserts a copy of the selected element after it.
- **Options...** opens the appearance dialog: node colouring on/off and tree
  font size (0 = default, or 8-32). Settings persist in `EditorSettings`.

### Node colouring

Tree labels are coloured by node kind (element, attribute, ...), with dark and
light palettes. Comments and processing instructions have colours defined but are
not shown because the tree only lists elements and attributes.

### Find

A new search starts at the first match at or after the selected node instead of
the top of the document.

### Tab completion in inline editors

While editing a node name or value, **Tab** cycles through schema candidates:
element/attribute names from the active schema, and enumeration or boolean
values. Candidates are shown as the tooltip on the editor box.

## Known gaps

- No popup list for tree-editor completion (the text editors have one).
- `xsl:result-document` secondary outputs are not surfaced after a transform.
- The Editor still launches separate XQuery and XSLT language servers rather
  than the monorepo's unified one.
