using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using AvaloniaEdit;
using Phoenixml.Workbench.Lsp;
using Phoenixml.Workbench.Debugging;
using Lsp = Phoenixml.Workbench.Lsp;
using Phoenixml.Editor.Views.SyntaxHighlighting;
using Phoenixml.Platform.Abstractions.Documents;
using Phoenixml.Platform.Editor.Text;

namespace Phoenixml.Editor.Views;

/// <summary>
/// AvaloniaEdit-based view that displays a <see cref="TextDocument"/>. Two-way bound:
/// typing fires <see cref="TextDocument.ReplaceAll"/>; external edits replace the
/// editor's buffer. Hosts LSP completion + hover popups (Plan 27).
/// </summary>
public sealed partial class TextEditorView : UserControl
{
    private TextDocument? _document;
    private LspSession? _session;
    private bool _suppress;
    private CancellationTokenSource? _hoverCts;
    private XsltDebugAdapter? _debugAdapter;
    private long _debugGeneration;

#pragma warning disable CA1003
    /// <summary>Raised when debugger state or the current frame changes.</summary>
    public event EventHandler<DebugStateChange>? DebugStateChanged;
#pragma warning restore CA1003

    /// <summary>Loads durable breakpoints for a file path.</summary>
    public Func<string, IReadOnlyCollection<int>?>? LoadBreakpoints { get; set; }

    /// <summary>Persists the current breakpoint set for a file path.</summary>
    public Action<string, IReadOnlyCollection<int>>? SaveBreakpoints { get; set; }
    private readonly HighlightingRegistry _highlighting = new();
    private readonly DebugLineColorizer _debugLines = new();
    private readonly BreakpointMargin _breakpointMargin = new();
    private readonly Dictionary<string, HashSet<int>> _breakpoints = new(StringComparer.Ordinal);
    private string _breakpointKey = string.Empty;
    private bool _debugging;

    /// <summary>Initializes a new <see cref="TextEditorView"/>.</summary>
    public TextEditorView() => InitializeComponent();

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
        var editor = this.FindControl<TextEditor>("Editor")!;
        this.FindControl<Popup>("CompletionPopup")!.PlacementTarget = editor;
        this.FindControl<Popup>("HoverPopup")!.PlacementTarget = editor;
        this.FindControl<Popup>("SignatureHelpPopup")!.PlacementTarget = editor;
        editor.AddHandler(KeyDownEvent, OnEditorKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        editor.TextArea.Caret.PositionChanged += OnCaretMoved;
        _breakpointMargin.ToggleRequested += async (_, line) =>
            await ToggleBreakpointAsync(line).ConfigureAwait(true);
        // Plan 28 #8: enable AvaloniaEdit's built-in search panel (Ctrl+F).
        AvaloniaEdit.Search.SearchPanel.Install(editor);
    }

    /// <summary>Binds the view to <paramref name="document"/>; optional <paramref name="session"/> drives LSP UX.</summary>
    public void Bind(TextDocument document, LspSession? session = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var editor = this.FindControl<TextEditor>("Editor")!;

        if (_debugAdapter is not null) _ = _debugAdapter.DisposeAsync().AsTask();
        _debugAdapter = null;
        _debugging = false;
        Interlocked.Increment(ref _debugGeneration);
        _debugLines.SetPausedLine(0);

        if (_document is not null)
        {
            _document.Changed -= OnDocumentChanged;
            editor.Document.TextChanged -= OnEditorTextChanged;
        }

        _document = document;
        _session = session;
        _breakpointKey = document.Source?.IsFile == true
            ? document.Source.LocalPath
            : $"untitled:{document.Id}";
        LoadPersistedBreakpoints();
        _breakpointMargin.SetPausedLine(0);
        _suppress = true;
        try { editor.Document.Text = document.Text; }
        finally { _suppress = false; }

        editor.SyntaxHighlighting = _highlighting.Resolve(document.Kind);
        editor.TextArea.TextView.LineTransformers.Remove(_semanticColors);
        if (session is not null)
        {
            editor.TextArea.TextView.LineTransformers.Add(_semanticColors);
            _ = RefreshSemanticTokensAsync();
        }
        editor.TextArea.TextView.LineTransformers.Remove(_debugLines);
        editor.TextArea.LeftMargins.Remove(_breakpointMargin);
        if (IsDebuggable(document.Kind))
        {
            editor.TextArea.TextView.LineTransformers.Add(_debugLines);
            editor.TextArea.LeftMargins.Insert(0, _breakpointMargin);
        }

        editor.Document.TextChanged += OnEditorTextChanged;
        document.Changed += OnDocumentChanged;
    }

    /// <summary>Bridges Ctrl+Z to AvaloniaEdit's undo (Plan 27 #7).</summary>
    public bool CanUndo => this.FindControl<TextEditor>("Editor")?.CanUndo ?? false;
    /// <summary>True when AvaloniaEdit's redo stack has entries.</summary>
    public bool CanRedo => this.FindControl<TextEditor>("Editor")?.CanRedo ?? false;
    /// <summary>Routes Ctrl+Z to the embedded editor's undo stack.</summary>
    public void Undo() => this.FindControl<TextEditor>("Editor")?.Undo();
    /// <summary>Routes Ctrl+Y to the embedded editor's redo stack.</summary>
    public void Redo() => this.FindControl<TextEditor>("Editor")?.Redo();

    /// <summary>Moves the caret to (line, column) (0-based) and scrolls into view.</summary>
    public void MoveCaretTo(int line, int column)
    {
        var editor = this.FindControl<TextEditor>("Editor");
        if (editor is null) return;
        var lineNumber = Math.Max(1, line + 1);
        if (lineNumber > editor.Document.LineCount) lineNumber = editor.Document.LineCount;
        var docLine = editor.Document.GetLineByNumber(lineNumber);
        var offset = docLine.Offset + Math.Min(column, docLine.Length);
        editor.CaretOffset = offset;
        editor.TextArea.Caret.BringCaretToView();
        editor.Focus();
    }

    private readonly SemanticTokenColorizer _semanticColors = new();
    private CancellationTokenSource? _tokenDebounce;

    /// <summary>Number of semantic tokens currently painted.</summary>
    public int SemanticTokenCount => _semanticColors.TokenCount;

    /// <summary>Asks the server for fresh semantic tokens and repaints.</summary>
    public async Task RefreshSemanticTokensAsync()
    {
        if (_session is null) return;
        var tokens = await _session.RequestSemanticTokensAsync().ConfigureAwait(true);
        _semanticColors.SetTokens(tokens);
        this.FindControl<TextEditor>("Editor")?.TextArea.TextView.Redraw();
    }

    private async void ScheduleSemanticRefresh()
    {
        if (_session is null) return;
        _tokenDebounce?.Cancel();
        var cts = _tokenDebounce = new CancellationTokenSource();
        try
        {
            await Task.Delay(300, cts.Token).ConfigureAwait(true);
            await RefreshSemanticTokensAsync().ConfigureAwait(true);
        }
        catch (OperationCanceledException) { }
    }

    private void OnEditorTextChanged(object? sender, EventArgs e)
    {
        if (_suppress || _document is null) return;
        ScheduleSemanticRefresh();
        var editor = this.FindControl<TextEditor>("Editor")!;
        _document.ReplaceAll(editor.Document.Text);
    }

    private void OnDocumentChanged(DocumentChange change)
    {
        _ = change;
        if (_document is null) return;
        var editor = this.FindControl<TextEditor>("Editor")!;
        if (editor.Document.Text == _document.Text) return;
        _suppress = true;
        try { editor.Document.Text = _document.Text; }
        finally { _suppress = false; }
    }

    // -------------------------------------------------------------------------
    // Completion popup (Plan 27 #4)
    // -------------------------------------------------------------------------

    private async void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        var popup = this.FindControl<Popup>("CompletionPopup")!;
        var list = this.FindControl<ListBox>("CompletionList")!;

        if (popup.IsOpen)
        {
            if (e.Key == Key.Tab || e.Key == Key.Enter)
            {
                AcceptCompletion(list);
                popup.IsOpen = false;
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape)
            {
                popup.IsOpen = false;
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Up && list.SelectedIndex > 0)
            {
                list.SelectedIndex--;
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Down)
            {
                var count = (list.ItemsSource as System.Collections.ICollection)?.Count ?? 0;
                if (list.SelectedIndex < count - 1)
                {
                    list.SelectedIndex++;
                    e.Handled = true;
                    return;
                }
            }
        }

        if (e.Key == Key.Space && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            await ShowCompletionAsync();
            e.Handled = true;
            return;
        }

        // Plan 28 #5: signatureHelp on `(`. Let the `(` insert first, then ask the server.
        if (e.KeySymbol == "(")
        {
            await Task.Yield();
            await ShowSignatureHelpAsync();
            return;
        }

        // Plan 28 #6: F12 → go to definition.
        if (e.Key == Key.F12 && (e.KeyModifiers & KeyModifiers.Shift) == 0)
        {
            await GoToDefinitionAsync();
            e.Handled = true;
            return;
        }

        // Plan 29: Shift+F12 → find references.
        if (e.Key == Key.F12 && (e.KeyModifiers & KeyModifiers.Shift) == KeyModifiers.Shift)
        {
            await FindReferencesAsync();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.OemPeriod && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            await ShowCodeActionsAsync();
            return;
        }

        if (e.Key == Key.F && e.KeyModifiers == (KeyModifiers.Shift | KeyModifiers.Alt))
        {
            e.Handled = true;
            await FormatDocumentAsync();
            return;
        }

        if (e.Key == Key.F9 && e.KeyModifiers == KeyModifiers.None && IsDebuggable(_document?.Kind))
        {
            e.Handled = true;
            await ToggleBreakpointAsync();
            return;
        }

        if (e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.None && IsDebuggable(_document?.Kind))
        {
            e.Handled = true;
            if (_debugging) await ContinueDebuggingAsync();
            else DebugLaunchRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.Shift && _debugging)
        {
            e.Handled = true;
            await StopDebuggingAsync();
            return;
        }

        if (e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.None && _debugging)
        {
            e.Handled = true;
            await StepDebuggingAsync();
            return;
        }

        if (e.Key == Key.F11 && e.KeyModifiers == KeyModifiers.None && _debugging)
        {
            e.Handled = true;
            await StepIntoDebuggingAsync();
            return;
        }

        if (e.Key == Key.F11 && e.KeyModifiers == KeyModifiers.Shift && _debugging)
        {
            e.Handled = true;
            await StepOutOfDebuggingAsync();
            return;
        }

        if (e.Key == Key.F2 && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            await RenameSymbolAsync();
        }
    }

    /// <summary>Asks the user for a new symbol name; null cancels. Replaceable so tests need no dialog.</summary>
    public Func<string, Task<string?>>? PromptForName { get; set; }

    /// <summary>Optional host-owned workspace-edit applier for cross-file operations.</summary>
    public Func<LspWorkspaceEdit, Task<RenameApplyResult>>? WorkspaceEditApplier { get; set; }

#pragma warning disable CA1003
    /// <summary>Raised after a rename or code action with a one-line summary for the status bar.</summary>
    public event EventHandler<string>? RenameCompleted;

    /// <summary>Raised when the user presses F5 on a debuggable document and no debug session is active.</summary>
    public event EventHandler? DebugLaunchRequested;

    /// <summary>Raised when the running query or transform produces output or an error.</summary>
    public event EventHandler<XsltDebugResult>? DebugCompleted;
#pragma warning restore CA1003

    /// <summary>Breakpoint lines for the currently bound document.</summary>
    public IReadOnlyCollection<int> BreakpointLines => CurrentBreakpoints;

    private HashSet<int> CurrentBreakpoints
    {
        get
        {
            if (!_breakpoints.TryGetValue(_breakpointKey, out var lines))
                _breakpoints[_breakpointKey] = lines = [];
            return lines;
        }
    }

    /// <summary>Reloads durable breakpoints after settings finish loading.</summary>
    public void LoadPersistedBreakpoints()
    {
        if (_document?.Source?.IsFile == true
            && LoadBreakpoints?.Invoke(_breakpointKey) is { } persisted)
            _breakpoints[_breakpointKey] = [.. persisted.Where(line => line > 0)];
        _debugLines.SetBreakpoints(CurrentBreakpoints);
        _breakpointMargin.SetBreakpoints(CurrentBreakpoints);
    }

    /// <summary>Adds or removes a breakpoint at the caret line.</summary>
    public Task ToggleBreakpointAsync() =>
        ToggleBreakpointAsync(this.FindControl<TextEditor>("Editor")!.TextArea.Caret.Line);

    private async Task ToggleBreakpointAsync(int line)
    {
        if (!IsDebuggable(_document?.Kind)) return;
        var lines = CurrentBreakpoints;
        if (!lines.Add(line)) lines.Remove(line);
        _debugLines.SetBreakpoints(lines);
        _breakpointMargin.SetBreakpoints(lines);
        this.FindControl<TextEditor>("Editor")!.TextArea.TextView.Redraw();
        if (_debugAdapter is not null)
            await _debugAdapter.SetBreakpointsAsync(lines).ConfigureAwait(true);
        if (_document?.Source?.IsFile == true)
            SaveBreakpoints?.Invoke(_breakpointKey, lines.ToArray());
        RenameCompleted?.Invoke(this, lines.Contains(line)
            ? $"Breakpoint added on line {line}"
            : $"Breakpoint removed from line {line}");
    }

    /// <summary>Launches the bound XSLT stylesheet or XQuery with an input XML file.</summary>
    public async Task StartDebuggingAsync(string serverPath, string inputPath)
    {
        var document = _document;
        if (!IsDebuggable(document?.Kind)) return;
        var source = document!.Source?.IsFile == true ? document.Source.LocalPath : string.Empty;
        if (string.IsNullOrWhiteSpace(source))
        {
            RenameCompleted?.Invoke(this, "Debug: save the source before starting");
            return;
        }

        await StopDebuggingAsync(notify: false).ConfigureAwait(true);
        var generation = Interlocked.Increment(ref _debugGeneration);
        try
        {
            _debugAdapter = await XsltDebugAdapter.StartAsync(
                serverPath, source, document.Text, inputPath, CurrentBreakpoints,
                frame => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (generation != Interlocked.Read(ref _debugGeneration)) return;
                    SetPausedLine(frame.Line);
                    if (frame.Line > 0) MoveCaretTo(frame.Line - 1, 0);
                    DebugStateChanged?.Invoke(this, new(
                        DebugPanelState.Paused,
                        $"Line {frame.Line}: {frame.Name}",
                        null,
                        frame.Variables));
                    RenameCompleted?.Invoke(this, $"Paused at line {frame.Line}: {frame.Name}");
                }),
                result => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (generation != Interlocked.Read(ref _debugGeneration)) return;
                    _debugging = false;
                    SetPausedLine(0);
                    var adapter = _debugAdapter;
                    _debugAdapter = null;
                    if (adapter is not null) _ = adapter.DisposeAsync().AsTask();
                    DebugStateChanged?.Invoke(this, new(
                        result.Error is null ? DebugPanelState.Completed : DebugPanelState.Failed,
                        result.Error is null ? "Execution completed" : "Execution failed",
                        result,
                        null));
                    DebugCompleted?.Invoke(this, result);
                }), language: document.Kind == DocumentKind.XQuery ? "xquery" : "xslt").ConfigureAwait(true);
            _debugging = true;
            DebugStateChanged?.Invoke(this, new(
                DebugPanelState.Running, "Running — waiting for output or a breakpoint", null, null));
            RenameCompleted?.Invoke(this, "Debugging started — F5 continues, Shift+F5 stops");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException)
        {
            RenameCompleted?.Invoke(this, $"Debug failed: {ex.Message}");
            DebugStateChanged?.Invoke(this, new(
                DebugPanelState.Failed,
                ex.Message,
                new XsltDebugResult(null, ex.Message),
                null));
        }
    }

    /// <summary>Continues a paused transform.</summary>
    public async Task ContinueDebuggingAsync()
    {
        if (_debugAdapter is null || !_debugging) return;
        await _debugAdapter.ContinueAsync().ConfigureAwait(true);
        SetPausedLine(0);
        DebugStateChanged?.Invoke(this, new(
            DebugPanelState.Running, "Running after continue", null, null));
        RenameCompleted?.Invoke(this, "Debugging continued");
    }

    /// <summary>Advances to the next source-level XQuery operator location.</summary>
    public async Task StepDebuggingAsync()
    {
        if (_debugAdapter is null || !_debugging) return;
        await _debugAdapter.NextAsync().ConfigureAwait(true);
        SetPausedLine(0);
        DebugStateChanged?.Invoke(this, new(
            DebugPanelState.Running, "Running after next", null, null));
        RenameCompleted?.Invoke(this, "Stepped over next source location");
    }

    /// <summary>Steps into a call made by the paused source location.</summary>
    public async Task StepIntoDebuggingAsync()
    {
        if (_debugAdapter is null || !_debugging) return;
        await _debugAdapter.StepInAsync().ConfigureAwait(true);
        SetPausedLine(0);
        DebugStateChanged?.Invoke(this, new(
            DebugPanelState.Running, "Stepping into call", null, null));
        RenameCompleted?.Invoke(this, "Stepping into call");
    }

    /// <summary>Steps out of the current XQuery function call.</summary>
    public async Task StepOutOfDebuggingAsync()
    {
        if (_debugAdapter is null || !_debugging) return;
        await _debugAdapter.StepOutAsync().ConfigureAwait(true);
        SetPausedLine(0);
        DebugStateChanged?.Invoke(this, new(
            DebugPanelState.Running, "Stepping out of call", null, null));
        RenameCompleted?.Invoke(this, "Stepping out of call");
    }

    /// <summary>Changes a paused scalar variable and refreshes the displayed snapshot.</summary>
    public async Task<bool> SetDebugVariableAsync(string name, string value)
    {
        if (_debugAdapter is null || !_debugging) return false;
        try
        {
            var actual = await _debugAdapter.SetVariableAsync(name, value).ConfigureAwait(true);
            RenameCompleted?.Invoke(this, $"Set {name} = {actual}");
            return true;
        }
        catch (InvalidOperationException ex)
        {
            RenameCompleted?.Invoke(this, $"Cannot set {name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Evaluates an expression in the paused XQuery context.</summary>
    public async Task<string> EvaluateDebugExpressionAsync(string expression)
    {
        if (_debugAdapter is null || !_debugging)
            throw new InvalidOperationException("Execution is not paused");
        return await _debugAdapter.EvaluateAsync(expression).ConfigureAwait(true);
    }

    /// <summary>Stops the transform and clears its paused line.</summary>
    public async Task StopDebuggingAsync(bool notify = true)
    {
        Interlocked.Increment(ref _debugGeneration);
        if (_debugAdapter is not null)
            await _debugAdapter.DisposeAsync().ConfigureAwait(true);
        _debugAdapter = null;
        _debugging = false;
        SetPausedLine(0);
        if (notify) RenameCompleted?.Invoke(this, "Debugging stopped");
        DebugStateChanged?.Invoke(this, new(
            DebugPanelState.Ready, "Debugging stopped", null, null));
    }

    private void SetPausedLine(int line)
    {
        _debugLines.SetPausedLine(line);
        _breakpointMargin.SetPausedLine(line);
        this.FindControl<TextEditor>("Editor")?.TextArea.TextView.Redraw();
    }

    private static bool IsDebuggable(DocumentKind? kind) =>
        kind is DocumentKind.Xslt or DocumentKind.XQuery;

    /// <summary>F2: renames the symbol at the caret through the language server.</summary>
    public async Task RenameSymbolAsync()
    {
        if (_session is null) return;
        var editor = this.FindControl<TextEditor>("Editor")!;
        var caret = editor.TextArea.Caret;
        var current = WordAt(editor.Document.Text, editor.CaretOffset);
        var prompt = PromptForName ?? (async name => await RenamePromptDialog.ShowAsync(TopLevel.GetTopLevel(this) as Window, name).ConfigureAwait(true));
        var newName = await prompt(current).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(newName) || newName == current) return;

        var edit = await _session.RequestRenameAsync(caret.Line - 1, caret.Column - 1, newName).ConfigureAwait(true);
        if (edit?.Changes is null || edit.Changes.Count == 0)
        {
            RenameCompleted?.Invoke(this, "Nothing to rename at the caret");
            return;
        }

        if (WorkspaceEditApplier is not null)
        {
            var result = await WorkspaceEditApplier(edit).ConfigureAwait(true);
            var msg = $"Renamed '{current}' to '{newName}' ({result.Edits} edit{(result.Edits == 1 ? "" : "s")} in {result.Files} file{(result.Files == 1 ? "" : "s")})";
            if (result.FailedFiles > 0)
                msg += $"; {result.FailedFiles} file{(result.FailedFiles == 1 ? "" : "s")} failed";
            RenameCompleted?.Invoke(this, msg);
            return;
        }

        var (applied, _) = ApplyWorkspaceEdit(editor, edit);
        var localMsg = $"Renamed '{current}' to '{newName}' ({applied} edit{(applied == 1 ? "" : "s")})";
        RenameCompleted?.Invoke(this, localMsg);
    }

    /// <summary>Shift+Alt+F: formats the document through the language server as one undoable edit.</summary>
    public async Task FormatDocumentAsync()
    {
        if (_session is null) return;
        var editor = this.FindControl<TextEditor>("Editor")!;
        var edits = await _session.RequestFormattingAsync().ConfigureAwait(true);
        if (edits.Length == 0)
        {
            RenameCompleted?.Invoke(this, "Nothing to format");
            return;
        }

        var caret = editor.CaretOffset;
        var doc = editor.Document;
        doc.BeginUpdate();
        try
        {
            foreach (var (offset, length, text) in LspTextEditApplier.ToReplacements(doc.Text, edits))
                doc.Replace(offset, length, text);
        }
        finally { doc.EndUpdate(); }
        editor.CaretOffset = Math.Min(caret, doc.TextLength);
        RenameCompleted?.Invoke(this, "Formatted document");
    }

    private (int Applied, int OtherFiles) ApplyWorkspaceEdit(TextEditor editor, LspWorkspaceEdit edit)
    {
        var applied = 0;
        var otherFiles = 0;
        foreach (var (uri, edits) in edit.Changes ?? [])
        {
            if (!string.Equals(uri, _session!.DocumentUri, StringComparison.OrdinalIgnoreCase))
            {
                otherFiles++;
                continue;
            }

            var doc = editor.Document;
            doc.BeginUpdate();
            try
            {
                foreach (var (offset, length, text) in LspTextEditApplier.ToReplacements(doc.Text, edits))
                    doc.Replace(offset, length, text);
            }
            finally { doc.EndUpdate(); }
            applied += edits.Length;
        }

        return (applied, otherFiles);
    }

    /// <summary>Applies edits addressed to the currently bound document in one undo group.</summary>
    internal int ApplyTextEditsToCurrentDocument(IReadOnlyList<LspTextEdit> edits)
    {
        var editor = this.FindControl<TextEditor>("Editor")!;
        var doc = editor.Document;
        doc.BeginUpdate();
        try
        {
            foreach (var (offset, length, text) in LspTextEditApplier.ToReplacements(doc.Text, edits))
                doc.Replace(offset, length, text);
        }
        finally { doc.EndUpdate(); }
        return edits.Count;
    }

    /// <summary>Lets the user pick one of the offered actions by title; null cancels. Replaceable so tests need no dialog.</summary>
    public Func<IReadOnlyList<string>, Task<int?>>? PickAction { get; set; }

    /// <summary>Ctrl+.: offers the server's code actions for the selection (or caret) and applies the chosen one.</summary>
    public async Task ShowCodeActionsAsync()
    {
        if (_session is null) return;
        var editor = this.FindControl<TextEditor>("Editor")!;
        var area = editor.TextArea;
        var start = editor.Document.GetLocation(editor.SelectionStart);
        var end = editor.Document.GetLocation(editor.SelectionStart + editor.SelectionLength);
        var range = new LspRange(new LspPosition(start.Line - 1, start.Column - 1), new LspPosition(end.Line - 1, end.Column - 1));
        var actions = await _session.RequestCodeActionsAsync(range).ConfigureAwait(true);
        if (actions.Length == 0)
        {
            RenameCompleted?.Invoke(this, "No code actions available here");
            return;
        }

        var titles = actions.Select(a => a.Title).ToList();
        var pick = PickAction ?? (async t => await ActionPickerDialog.ShowAsync(TopLevel.GetTopLevel(this) as Window, t).ConfigureAwait(true));
        if (await pick(titles).ConfigureAwait(true) is not { } index || index < 0 || index >= actions.Length) return;

        var chosen = actions[index];
        var (applied, otherFiles) = ApplyWorkspaceEdit(editor, chosen.Edit!);
        var msg = $"{chosen.Title} ({applied} edit{(applied == 1 ? "" : "s")})";
        if (otherFiles > 0) msg += $"; {otherFiles} other file{(otherFiles == 1 ? "" : "s")} not changed";
        RenameCompleted?.Invoke(this, msg);
        area.Focus();
    }

    private static string WordAt(string text, int offset)
    {
        static bool IsName(char c) => char.IsLetterOrDigit(c) || c is '_' or '-' or '.' or ':' or '$';
        var start = Math.Min(offset, text.Length);
        var end = start;
        while (start > 0 && IsName(text[start - 1])) start--;
        while (end < text.Length && IsName(text[end])) end++;
        return text[start..end].TrimStart('$');
    }

    private async Task FindReferencesAsync()
    {
        if (_session is null) return;
        var editor = this.FindControl<TextEditor>("Editor")!;
        var caret = editor.TextArea.Caret;
        var refs = await _session.RequestReferencesAsync(caret.Line - 1, caret.Column - 1);
        ReferencesRequested?.Invoke(this, refs);
    }

#pragma warning disable CA1003
    /// <summary>Raised when the user invokes Find References (Shift+F12).</summary>
    public event EventHandler<Lsp.LspLocation[]>? ReferencesRequested;

    /// <summary>Raised when definition requests a host-level file/tab navigation.</summary>
    public event EventHandler<Lsp.LspLocation>? DefinitionRequested;
#pragma warning restore CA1003

    private async Task ShowSignatureHelpAsync()
    {
        if (_session is null) return;
        var editor = this.FindControl<TextEditor>("Editor")!;
        var caret = editor.TextArea.Caret;
        var help = await _session.RequestSignatureHelpAsync(caret.Line - 1, caret.Column - 1);
        var popup = this.FindControl<Popup>("SignatureHelpPopup")!;
        var text = this.FindControl<TextBlock>("SignatureText")!;
        if (help is null || help.Signatures.Length == 0)
        {
            popup.IsOpen = false;
            return;
        }
        text.Text = help.Signatures[help.ActiveSignature].Label;
        AnchorPopupAtCaret(popup);
        popup.IsOpen = true;
    }

    private async Task GoToDefinitionAsync()
    {
        if (_session is null) return;
        var editor = this.FindControl<TextEditor>("Editor")!;
        var caret = editor.TextArea.Caret;
        var loc = await _session.RequestDefinitionAsync(caret.Line - 1, caret.Column - 1);
        if (loc is null) return;
        if (DefinitionRequested is not null)
            DefinitionRequested.Invoke(this, loc);
        else
            MoveCaretTo(loc.Range.Start.Line, loc.Range.Start.Character);
    }

    private async Task ShowCompletionAsync()
    {
        if (_session is null) return;
        var editor = this.FindControl<TextEditor>("Editor")!;
        var caret = editor.TextArea.Caret;
        var labels = await _session.RequestCompletionAsync(caret.Line - 1, caret.Column - 1);
        if (labels.Count == 0) return;

        var popup = this.FindControl<Popup>("CompletionPopup")!;
        var list = this.FindControl<ListBox>("CompletionList")!;
        list.ItemsSource = labels;
        list.SelectedIndex = 0;
        AnchorPopupAtCaret(popup);
        popup.IsOpen = true;
    }

    private void AcceptCompletion(ListBox list)
    {
        if (list.SelectedItem is not string label) return;
        var editor = this.FindControl<TextEditor>("Editor")!;
        var caret = editor.TextArea.Caret;
        var line = editor.Document.GetLineByNumber(caret.Line);
        var lineText = editor.Document.GetText(line);
        var offsetInLine = caret.Column - 1;
        int start = offsetInLine;
        while (start > 0 && IsWordChar(lineText[start - 1])) start--;
        var replaceFrom = line.Offset + start;
        var replaceLength = offsetInLine - start;
        editor.Document.Replace(replaceFrom, replaceLength, label);
    }

    private static bool IsWordChar(char c) =>
        char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == ':' || c == '$';

    /// <summary>
    /// Anchors a popup at the caret's pixel position within the editor (Plan 29 #7).
    /// On failure (AvaloniaEdit API drift, no visual yet), falls back to Pointer placement
    /// so popups never crash the UI.
    /// </summary>
    private void AnchorPopupAtCaret(Popup popup)
    {
        var editor = this.FindControl<TextEditor>("Editor")!;
        try
        {
            var caret = editor.TextArea.Caret;
            var textView = editor.TextArea.TextView;
            var visual = textView.GetVisualPosition(
                new AvaloniaEdit.TextViewPosition(caret.Line, caret.Column),
                AvaloniaEdit.Rendering.VisualYPosition.LineBottom);
            var docPoint = visual - textView.ScrollOffset;
            popup.PlacementRect = new Avalonia.Rect(docPoint.X, docPoint.Y, 1, 1);
            popup.HorizontalOffset = 0;
            popup.VerticalOffset = 0;
        }
        catch (InvalidOperationException) { popup.Placement = PlacementMode.Pointer; }
        catch (ArgumentException) { popup.Placement = PlacementMode.Pointer; }
        catch (NullReferenceException) { popup.Placement = PlacementMode.Pointer; }
    }

    // -------------------------------------------------------------------------
    // Hover popup (Plan 27 #5)
    // -------------------------------------------------------------------------

    private void OnCaretMoved(object? sender, EventArgs e)
    {
        _hoverCts?.Cancel();
        _hoverCts = new CancellationTokenSource();
        var ct = _hoverCts.Token;
        _ = ShowHoverAfterDelayAsync(ct);
    }

    private async Task ShowHoverAfterDelayAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(500, ct).ConfigureAwait(true);
            ct.ThrowIfCancellationRequested();
            if (_session is null) return;
            var editor = this.FindControl<TextEditor>("Editor")!;
            var caret = editor.TextArea.Caret;
            var content = await _session.RequestHoverAsync(caret.Line - 1, caret.Column - 1);
            ct.ThrowIfCancellationRequested();

            var popup = this.FindControl<Popup>("HoverPopup")!;
            var text = this.FindControl<TextBlock>("HoverText")!;
            if (string.IsNullOrEmpty(content))
            {
                popup.IsOpen = false;
                return;
            }
            text.Text = content;
            AnchorPopupAtCaret(popup);
            popup.IsOpen = true;
        }
        catch (OperationCanceledException) { }
    }
}

/// <summary>One debugger state transition and its optional terminal output.</summary>
public sealed record DebugStateChange(
    DebugPanelState State,
    string Frame,
    XsltDebugResult? Result,
    IReadOnlyList<XsltDebugVariable>? Variables);
