# Phoenixml Goo editor

The Goo/C# Phoenixml editor host. It includes
the activity rail, project explorer, document tabs, source surface, outline and
details panes, query result strip, and status bar.

Run it from the `phoenixml-platform` repository root:

```bash
dotnet run --project src/Phoenixml.Editor.Goo/Phoenixml.Editor.Goo.csproj --framework net10.0
```

The prototype is interactive:

- switch files in the explorer or tab bar;
- switch between Files, Search, Outline, Debug, and Help;
- switch the right pane between Outline, Details, and Problems;
- run a query to populate the result summary;
- validate or clear the active result.
- use the `−` and `+` controls to zoom editor text from 70–160%; select the
  percentage to reset to 100%;
- use the layout control beside zoom to hide the inspector and narrow the
  explorer for smaller screens.

The host now uses the production `EditorState`, `OpenFileCommand`,
`SaveFileCommand`, and `SaveAsFileCommand`. Edits in XQuery/XSLT text documents
flow into `Phoenixml.Platform.Editor.Text.TextDocument`, including dirty-state
tracking and file persistence. XML/XSD files open through the production
`XmlDocument` parser and display read-only until the structured Goo XML editor
slice replaces that view.

The source surface is backed by Goo's `TextEditorController` and
`TextPresentationLayer`, rather than drawn sample text. It supports selection,
editing, clipboard operations, undo/redo, line numbers, IME, and document-aware
syntax styles.

## Dependency boundary

Avalonia-owned controls, shell chrome, and themes now live in
`Phoenixml.Platform.Avalonia`. The Goo executable references
`Phoenixml.Platform` and `Phoenixml.Workbench` without Avalonia at restore,
build, or publish time.

The next UI slices are:

1. extract the Goo shell from the spike into a production host;
2. migrate the structured XML editor and undo integration;
3. connect LSP diagnostics, completion, definitions, and references;
4. migrate debugging gutters and breakpoint state;
5. add accessibility and cross-platform package qualification.
