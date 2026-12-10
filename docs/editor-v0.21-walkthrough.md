# Phoenixml Editor v0.21 walkthrough

Moves the editor to Avalonia 12 and the monorepo's unified language server, fixes
the LSP client so the server actually works, and adds headless UI test coverage.
It also closes two gaps listed in the v0.20 walkthrough.

## Dependency update

- Avalonia 12.2.1, AvaloniaEdit 12, Material.Icons 3.0.2.
- The test projects multi-target `net10.0` and `net11.0` (`-f net10.0` runs one).

## What's new

### Gaps from v0.20 that are now closed

- **Tab completion in the tree editors shows the candidate list** while you cycle.
- **`xsl:result-document` outputs open as extra tabs** after a transform.
- **The completion list opens as you type** in a name or value editor, narrows as
  you type or delete, moves with **Up**/**Down**, and a click on a row fills the editor.
- A first Tab with no candidates no longer caches the empty list, so completion
  works once the schema or provider is ready.

### Unified language server

The editor launches `phoenixml-lsp` (from the monorepo's
`devtools/src/PhoenixmlDb.LanguageServer`) for both `.xq` and `.xsl`, replacing the
separate per-engine servers. The build publishes it under `tools/phoenixml-lsp`;
override the monorepo location with `-p:PhoenixmlMonorepoDir`.

### Rename symbol (F2)

In an XQuery or XSLT text view, F2 asks for a new name for the variable, function or template at the
caret and applies the server's edits to the buffer as one undoable change. Edits the server returns for
other files are not written; the status bar says how many were skipped.

### Code actions (Ctrl+.)

Ctrl+. lists the server's code actions for the selection or caret and applies the one you pick. The
server offers them for XSLT only: extract template (with a selection) and inline variable (caret on a
local variable). Edits for other files are skipped and reported, as with rename.

### Semantic highlighting

XQuery and XSLT text views colour namespaces, functions, variables, keywords, strings and numbers from the
language server's semantic tokens, layered over the lexical highlighting. Colours refresh 300 ms after you
stop typing. They are fixed, not theme-aware.

### Format document (Shift+Alt+F)

In an XSLT or XQuery text view, Shift+Alt+F re-indents the document through the language server as one undoable
edit. Only whitespace between tags changes: start tags, comments and text content are kept as written,
and `xsl:text` and `xml:space="preserve"` elements are left alone. XQuery formatting conservatively
re-indents delimiter nesting while preserving inline spacing, strings, comments, direct XML and line endings.
Needs the server's XSLT and XQuery formatting handlers.

### Debug XSLT / XQuery

On a saved XSLT or XQuery document, **F9** toggles a line breakpoint and the Transform menu's
**Debug XSLT/XQuery...** command prompts for input XML. **F5** continues a paused execution and
**Shift+F5** stops it. Breakpoint lines are tinted red, the paused line is tinted yellow, and the
query output (or error) opens in a new tab. The debugger runs `phoenixml-lsp --dap` as a
separate process so a failed or blocked execution cannot take down the editor's language server.
The left gutter shows red breakpoint dots and a yellow marker for the current stop; clicking the
gutter toggles the corresponding line. Breakpoints are saved per absolute source path.
Starting a debug run opens a docked Debug panel with state-aware Start, Continue, Next and Stop
buttons, the current frame, and terminal output. The completed result still opens in a document
tab so it can be saved and inspected independently.
XQuery supports semantic stepping: **F10** steps over a call, **F11** steps into it, and
**Shift+F11** steps out to the caller.
These shortcuts also work in XSLT, where stepping follows template depth and stops at mapped
template entries rather than instructions inside a template body.
At an XQuery pause, the panel lists in-scope variables plus the context item, position and size.
Values are snapshot strings bounded to 240 characters so large values cannot flood the UI.
Primitive scalar variables can be edited in place; press Enter or leave the field to apply.
Invalid values are rejected without changing the running query. Nodes, maps, arrays, sequences
and the context item remain read-only.
The evaluate box runs XQuery expressions in an isolated context seeded from the paused variables
and focus. Update expressions are rejected; results appear inline without resuming execution.

XSLT breakpoints resolve at `xsl:template match="..."` entries. XQuery breakpoints resolve at
physical-operator source locations such as function calls and FLWOR expressions; one physical
operator stops once per run. Neither language supports expression evaluation yet.

### LSP client fixes

The client had never worked against this server. Fixed:

- Requests use named (object) JSON-RPC parameters. The server ignores positional
  ones, so `initialize` hung.
- Requests and `didChange` wait for the `initialize` handshake. An early request
  gets an id-less `-32002` reply that makes StreamJsonRpc close the connection.
- Hover `contents` and signature `documentation` accept both MarkupContent and
  MarkedString. Completion accepts a bare array as well as a list, and item
  `kind` is optional.
- The server's stderr is drained, diagnostics are marshalled to the UI thread,
  and sessions are disposed when the window closes.

### File > Compare With

Uses the injectable `IFileDialog` like the other file commands, so it can be tested.

The compare window steps through differences: **F3** goes to the next, **Shift+F3** to
the previous (or use the buttons), wrapping at the ends, and the header shows
`n of N`. Removed and changed nodes come in left-document order, with a changed node
selected in both panes; added nodes follow.

Elements that exist on both sides but sit at a different position are tinted blue on both sides
and stepped like changes. Identical subtrees are matched globally, so same-name sibling swaps and
moves between parents are paired even when their positional XPath changes. For other reorderings,
only the minimum set of differently named children is marked.

## Tests

Headless Avalonia tests now drive the real editor window:

- Window smoke tests, the Options and unsaved-changes dialogs, Save All, Compare.
- Drag-drop row reordering (before, after, as last child).
- Language server end to end: diagnostics reach the Problems panel; for XQuery,
  symbols, hover, completion, definition, signature help and references; for XSLT,
  the same feature set, plus formatting and template-level debugging.
- DAP debugging end to end for XSLT and XQuery, including pausing, continuing,
  output, and XQuery execution from unsaved editor text.

The LSP tests skip when the server isn't published into
`src/Phoenixml.Editor/bin/<tfm>/tools/phoenixml-lsp`.

## Known gaps

- Cross-file definition now opens or switches to the target file and moves the
  caret to the returned line and column. Rename now confirms and applies
  cross-file edits: open documents remain dirty for normal undo/save, while
  unopened files are updated atomically on disk.
- XSLT breakpoints remain template-level. Stepping follows template-event depth, so a step can
advance only to the next mapped `xsl:template`, not inside a template body.
- Compare view cannot infer identity for modified subtrees that move: the subtree must still be
  structurally identical to be paired across parents or same-name positions.
- The tolerant XQuery outline is lexical during parse errors; it may omit declarations whose
  starts are themselves incomplete.
