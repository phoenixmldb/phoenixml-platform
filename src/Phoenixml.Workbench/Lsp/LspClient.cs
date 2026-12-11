using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Phoenixml.Workbench.Lsp;

/// <summary>
/// Minimal LSP 3.17 client: sends initialize, document lifecycle messages, and feature requests;
/// receives published diagnostics. Uses an explicit JSON-RPC transport so the editor remains
/// compatible with trimming and Native AOT.
/// </summary>
public sealed class LspClient : IAsyncDisposable
{
    private readonly Stream _sendingStream;
    private readonly Stream _receivingStream;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode?>> _pending = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Task _reader;
    private int _sequence;
    private bool _disposed;

    /// <summary>
    /// Creates a client bound to the given streams. The streams are typically
    /// stdin/stdout of a spawned server process, or in-memory streams for tests.
    /// </summary>
    /// <param name="sendingStream">Stream the client writes JSON-RPC to.</param>
    /// <param name="receivingStream">Stream the client reads JSON-RPC from.</param>
    public LspClient(Stream sendingStream, Stream receivingStream)
    {
        ArgumentNullException.ThrowIfNull(sendingStream);
        ArgumentNullException.ThrowIfNull(receivingStream);
        _sendingStream = sendingStream;
        _receivingStream = receivingStream;
        _reader = Task.Run(ReadLoopAsync);
    }

#pragma warning disable CA1003
    /// <summary>Raised when the server publishes diagnostics for a document.</summary>
    public event EventHandler<LspPublishDiagnosticsParams>? DiagnosticsReceived;
#pragma warning restore CA1003

    /// <summary>Performs the <c>initialize</c> handshake.</summary>
    public async Task<string[]> InitializeAsync()
    {
        var tokenTypes = new JsonArray();
        foreach (var tokenType in LspSemanticTokens.KnownTypes)
            tokenTypes.Add((JsonNode?)JsonValue.Create(tokenType));
        var formats = new JsonArray();
        foreach (var format in LspSemanticTokens.Formats)
            formats.Add((JsonNode?)JsonValue.Create(format));
        var parameters = new JsonObject
        {
            ["processId"] = Environment.ProcessId,
            ["rootUri"] = null,
            ["capabilities"] = new JsonObject
            {
                ["textDocument"] = new JsonObject
                {
                    ["semanticTokens"] = new JsonObject
                    {
                        ["requests"] = new JsonObject { ["full"] = true },
                        ["tokenTypes"] = tokenTypes,
                        ["tokenModifiers"] = new JsonArray(),
                        ["formats"] = formats,
                    },
                },
            },
        };
        var result = await RequestAsync("initialize", parameters).ConfigureAwait(false);
        if (result is null) return [];
        var element = result.Deserialize(LspJsonContext.Default.JsonElement);
        return LspSemanticTokens.ReadLegend(element);
    }

    /// <summary>Requests the semantic tokens of a whole document as raw relative-encoded data.</summary>
    public async Task<int[]?> RequestSemanticTokensAsync(string uri)
    {
        var result = await RequestAsync(
                "textDocument/semanticTokens/full",
                new JsonObject
                {
                    ["textDocument"] = Serialize(
                        new LspTextDocumentIdentifier(uri),
                        LspJsonContext.Default.LspTextDocumentIdentifier),
                })
            .ConfigureAwait(false);
        if (result is not JsonObject value
            || !value.TryGetPropertyValue("data", out var data)
            || data is not JsonArray array)
            return null;
        var tokens = new int[array.Count];
        for (var index = 0; index < array.Count; index++)
            tokens[index] = array[index]?.GetValue<int>() ?? 0;
        return tokens;
    }

    /// <summary>Sends the <c>initialized</c> notification after <see cref="InitializeAsync"/>.</summary>
    public Task NotifyInitializedAsync() => NotifyAsync("initialized", new JsonObject());

    /// <summary>Notifies the server that a document has been opened.</summary>
    public Task NotifyDidOpenAsync(string uri, string languageId, int version, string text) =>
        NotifyAsync(
            "textDocument/didOpen",
            Serialize(
                new LspDidOpenTextDocumentParams(new LspTextDocumentItem(uri, languageId, version, text)),
                LspJsonContext.Default.LspDidOpenTextDocumentParams));

    /// <summary>Notifies the server that a document's text has been replaced.</summary>
    public Task NotifyDidChangeAsync(string uri, int version, string text) =>
        NotifyAsync(
            "textDocument/didChange",
            Serialize(
                new LspDidChangeTextDocumentParams(
                    new LspVersionedTextDocumentIdentifier(uri, version),
                    [new LspTextDocumentContentChangeEvent(text)]),
                LspJsonContext.Default.LspDidChangeTextDocumentParams));

    /// <summary>Requests completion items at <paramref name="line"/>/<paramref name="character"/>.</summary>
    public Task<LspCompletionList?> RequestCompletionAsync(string uri, int line, int character) =>
        RequestAsync(
            "textDocument/completion",
            PositionParams(uri, line, character),
            LspJsonContext.Default.LspCompletionList);

    /// <summary>Requests hover info at <paramref name="line"/>/<paramref name="character"/>.</summary>
    public Task<LspHover?> RequestHoverAsync(string uri, int line, int character) =>
        RequestAsync(
            "textDocument/hover",
            PositionParams(uri, line, character),
            LspJsonContext.Default.LspHover);

    /// <summary>Requests the document's symbol list.</summary>
    public Task<LspDocumentSymbol[]?> RequestDocumentSymbolsAsync(string uri) =>
        RequestAsync(
            "textDocument/documentSymbol",
            Serialize(
                new LspDocumentSymbolParams(new LspTextDocumentIdentifier(uri)),
                LspJsonContext.Default.LspDocumentSymbolParams),
            LspJsonContext.Default.LspDocumentSymbolArray);

    /// <summary>Requests signature info at the given position.</summary>
    public Task<LspSignatureHelp?> RequestSignatureHelpAsync(string uri, int line, int character) =>
        RequestAsync(
            "textDocument/signatureHelp",
            PositionParams(uri, line, character),
            LspJsonContext.Default.LspSignatureHelp);

    /// <summary>Requests the definition location for the symbol at the given position.</summary>
    public Task<LspLocation?> RequestDefinitionAsync(string uri, int line, int character) =>
        RequestAsync(
            "textDocument/definition",
            PositionParams(uri, line, character),
            LspJsonContext.Default.LspLocation);

    /// <summary>Requests all reference locations for the symbol at the given position.</summary>
    public Task<LspLocation[]?> RequestReferencesAsync(string uri, int line, int character) =>
        RequestAsync(
            "textDocument/references",
            Serialize(
                new LspReferenceParams(
                    new LspTextDocumentIdentifier(uri),
                    new LspPosition(line, character),
                    new LspReferenceContext(IncludeDeclaration: true)),
                LspJsonContext.Default.LspReferenceParams),
            LspJsonContext.Default.LspLocationArray);

    /// <summary>Requests the edits that rename the symbol at the given position.</summary>
    public Task<LspWorkspaceEdit?> RequestRenameAsync(string uri, int line, int character, string newName) =>
        RequestAsync(
            "textDocument/rename",
            Serialize(
                new LspRenameParams(
                    new LspTextDocumentIdentifier(uri),
                    new LspPosition(line, character),
                    newName),
                LspJsonContext.Default.LspRenameParams),
            LspJsonContext.Default.LspWorkspaceEdit);

    /// <summary>Requests the code actions available for a range.</summary>
    public Task<LspCodeAction[]?> RequestCodeActionsAsync(string uri, LspRange range) =>
        RequestAsync(
            "textDocument/codeAction",
            Serialize(
                new LspCodeActionParams(new LspTextDocumentIdentifier(uri), range, new LspCodeActionContext([])),
                LspJsonContext.Default.LspCodeActionParams),
            LspJsonContext.Default.LspCodeActionArray);

    /// <summary>Requests the edits that format the whole document.</summary>
    public Task<LspTextEdit[]?> RequestFormattingAsync(string uri, int tabSize, bool insertSpaces) =>
        RequestAsync(
            "textDocument/formatting",
            Serialize(
                new LspFormattingParams(
                    new LspTextDocumentIdentifier(uri),
                    new LspFormattingOptions(tabSize, insertSpaces)),
                LspJsonContext.Default.LspFormattingParams),
            LspJsonContext.Default.LspTextEditArray);

    private static JsonNode PositionParams(string uri, int line, int character) =>
        Serialize(
            new LspTextDocumentPositionParams(
                new LspTextDocumentIdentifier(uri),
                new LspPosition(line, character)),
            LspJsonContext.Default.LspTextDocumentPositionParams);

    private async Task<T?> RequestAsync<T>(string method, JsonNode parameters, JsonTypeInfo<T> typeInfo)
    {
        var result = await RequestAsync(method, parameters).ConfigureAwait(false);
        return result is null ? default : result.Deserialize(typeInfo);
    }

    private async Task<JsonNode?> RequestAsync(string method, JsonNode parameters)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var id = Interlocked.Increment(ref _sequence);
        var completion = new TaskCompletionSource<JsonNode?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_pending.TryAdd(id, completion))
            throw new InvalidOperationException($"JSON-RPC request id {id} is already in use.");
        try
        {
            await WriteAsync(new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["method"] = method,
                ["params"] = parameters,
            }).ConfigureAwait(false);
            return await completion.Task.ConfigureAwait(false);
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    private Task NotifyAsync(string method, JsonNode parameters) =>
        WriteAsync(new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["method"] = method,
            ["params"] = parameters,
        });

    private static JsonNode Serialize<T>(T value, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.SerializeToNode(value, typeInfo)
        ?? throw new JsonException($"Could not serialize an LSP {typeof(T).Name} payload.");

    private async Task ReadLoopAsync()
    {
        try
        {
            while (!_lifetime.IsCancellationRequested)
            {
                var message = await ReadMessageAsync(_lifetime.Token).ConfigureAwait(false);
                if (message is null) break;
                if (message.TryGetPropertyValue("id", out var idNode) && idNode is not null)
                {
                    var id = idNode.GetValue<int>();
                    if (_pending.TryGetValue(id, out var completion))
                    {
                        if (message["error"] is JsonObject error)
                        {
                            completion.TrySetException(new LspRemoteRpcException(
                                error["code"]?.GetValue<int>() ?? -1,
                                error["message"]?.GetValue<string>() ?? "The language server returned an error."));
                        }
                        else
                        {
                            completion.TrySetResult(message["result"]?.DeepClone());
                        }
                    }
                    continue;
                }

                if (message["method"]?.GetValue<string>() == "textDocument/publishDiagnostics"
                    && message["params"] is not null)
                {
                    var diagnostics = message["params"]!.Deserialize(
                        LspJsonContext.Default.LspPublishDiagnosticsParams);
                    if (diagnostics is not null)
                        DiagnosticsReceived?.Invoke(this, diagnostics);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or JsonException)
        {
            FailPending(ex);
        }
    }

    private void FailPending(Exception ex)
    {
        foreach (var pending in _pending.Values)
            pending.TrySetException(ex);
    }

    private async Task WriteAsync(JsonObject message)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var payload = Encoding.UTF8.GetBytes(message.ToJsonString());
        var header = Encoding.ASCII.GetBytes($"Content-Length: {payload.Length}\r\n\r\n");
        await _writeLock.WaitAsync(_lifetime.Token).ConfigureAwait(false);
        try
        {
            await _sendingStream.WriteAsync(header, _lifetime.Token).ConfigureAwait(false);
            await _sendingStream.WriteAsync(payload, _lifetime.Token).ConfigureAwait(false);
            await _sendingStream.FlushAsync(_lifetime.Token).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task<JsonObject?> ReadMessageAsync(CancellationToken cancellationToken)
    {
        var length = -1;
        while (true)
        {
            var line = await ReadHeaderLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null) return null;
            if (line.Length == 0) break;
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                length = int.Parse(line["Content-Length:".Length..].Trim(), CultureInfo.InvariantCulture);
        }

        if (length < 0)
            throw new JsonException("The LSP message is missing Content-Length.");
        var buffer = new byte[length];
        var read = 0;
        while (read < length)
        {
            var count = await _receivingStream.ReadAsync(
                buffer.AsMemory(read, length - read),
                cancellationToken).ConfigureAwait(false);
            if (count == 0)
                throw new IOException("The LSP stream ended before the JSON-RPC message completed.");
            read += count;
        }

        return JsonNode.Parse(buffer) as JsonObject
            ?? throw new JsonException("The LSP JSON-RPC payload is not an object.");
    }

    private async Task<string?> ReadHeaderLineAsync(CancellationToken cancellationToken)
    {
        var bytes = new MemoryStream();
        var one = new byte[1];
        while (true)
        {
            if (await _receivingStream.ReadAsync(one, cancellationToken).ConfigureAwait(false) == 0)
                return bytes.Length == 0 ? null : Encoding.ASCII.GetString(bytes.ToArray());
            if (one[0] == '\n')
                return Encoding.ASCII.GetString(bytes.ToArray()).TrimEnd('\r');
            await bytes.WriteAsync(one, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        FailPending(new ObjectDisposedException(nameof(LspClient)));
        await _lifetime.CancelAsync().ConfigureAwait(false);
        _sendingStream.Dispose();
        _receivingStream.Dispose();
        try { await _reader.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        _writeLock.Dispose();
        _lifetime.Dispose();
        GC.SuppressFinalize(this);
    }
}

/// <summary>A JSON-RPC error returned by the language server.</summary>
public sealed class LspRemoteRpcException : Exception
{
    /// <summary>Initializes an empty exception.</summary>
    public LspRemoteRpcException() { }

    /// <summary>Initializes an exception with a message.</summary>
    public LspRemoteRpcException(string message) : base(message) { }

    /// <summary>Initializes an exception with a message and inner exception.</summary>
    public LspRemoteRpcException(string message, Exception innerException) : base(message, innerException) { }

    /// <summary>Initializes an exception with a JSON-RPC error code and message.</summary>
    public LspRemoteRpcException(int code, string message) : base(message) => Code = code;

    /// <summary>Gets the JSON-RPC error code.</summary>
    public int Code { get; }
}

[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(LspTextDocumentIdentifier))]
[JsonSerializable(typeof(LspDidOpenTextDocumentParams))]
[JsonSerializable(typeof(LspDidChangeTextDocumentParams))]
[JsonSerializable(typeof(LspTextDocumentPositionParams))]
[JsonSerializable(typeof(LspCompletionList))]
[JsonSerializable(typeof(LspHover))]
[JsonSerializable(typeof(LspDocumentSymbolParams))]
[JsonSerializable(typeof(LspDocumentSymbol[]))]
[JsonSerializable(typeof(LspSignatureHelp))]
[JsonSerializable(typeof(LspLocation))]
[JsonSerializable(typeof(LspLocation[]))]
[JsonSerializable(typeof(LspReferenceParams))]
[JsonSerializable(typeof(LspRenameParams))]
[JsonSerializable(typeof(LspWorkspaceEdit))]
[JsonSerializable(typeof(LspCodeActionParams))]
[JsonSerializable(typeof(LspCodeAction[]))]
[JsonSerializable(typeof(LspFormattingParams))]
[JsonSerializable(typeof(LspTextEdit[]))]
[JsonSerializable(typeof(LspPublishDiagnosticsParams))]
internal sealed partial class LspJsonContext : JsonSerializerContext;
