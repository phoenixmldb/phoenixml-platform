using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Phoenixml.Workbench.Debugging;

/// <summary>Small Content-Length-framed Debug Adapter Protocol client.</summary>
internal sealed class DapClient : IAsyncDisposable
{
    private readonly NetworkStream _stream;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode>> _pending = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Task _reader;
    private int _sequence;
    private bool _disposed;

    public DapClient(NetworkStream stream)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        _reader = Task.Run(ReadLoopAsync);
    }

#pragma warning disable CA1003
    public event EventHandler<DapEventArgs>? EventReceived;
#pragma warning restore CA1003

    public async Task<JsonObject> RequestAsync(string command, JsonObject? arguments = null, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var sequence = Interlocked.Increment(ref _sequence);
        var completion = new TaskCompletionSource<JsonNode>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[sequence] = completion;
        try
        {
            var request = new JsonObject
            {
                ["seq"] = sequence,
                ["type"] = "request",
                ["command"] = command,
                ["arguments"] = arguments ?? new JsonObject(),
            };
            await WriteAsync(request, cancellationToken).ConfigureAwait(false);
            var response = await completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            if (response["success"]?.GetValue<bool>() == false)
                throw new InvalidOperationException(response["message"]?.GetValue<string>() ?? $"{command} failed");
            return response["body"] as JsonObject ?? new JsonObject();
        }
        finally
        {
            _pending.TryRemove(sequence, out _);
        }
    }

    private async Task ReadLoopAsync()
    {
        try
        {
            while (!_lifetime.IsCancellationRequested)
            {
                var message = await ReadAsync(_lifetime.Token).ConfigureAwait(false);
                if (message is null) break;
                var type = message["type"]?.GetValue<string>();
                if (type == "response")
                {
                    var id = message["request_seq"]?.GetValue<int>() ?? 0;
                    if (_pending.TryGetValue(id, out var completion))
                        completion.TrySetResult(message);
                }
                else if (type == "event")
                {
                    EventReceived?.Invoke(this, new DapEventArgs(
                        message["event"]?.GetValue<string>() ?? string.Empty,
                        message["body"] as JsonObject ?? new JsonObject()));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
            foreach (var pending in _pending.Values)
                pending.TrySetException(ex);
        }
    }

    private async Task WriteAsync(JsonObject message, CancellationToken cancellationToken)
    {
        var payload = Encoding.UTF8.GetBytes(message.ToJsonString());
        var header = Encoding.ASCII.GetBytes($"Content-Length: {payload.Length}\r\n\r\n");
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
            await _stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
            await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task<JsonNode?> ReadAsync(CancellationToken cancellationToken)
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

        if (length < 0) return null;
        var buffer = new byte[length];
        var read = 0;
        while (read < length)
        {
            var count = await _stream.ReadAsync(
                buffer.AsMemory(read, length - read), cancellationToken).ConfigureAwait(false);
            if (count == 0) return null;
            read += count;
        }

        return JsonNode.Parse(buffer);
    }

    private async Task<string?> ReadHeaderLineAsync(CancellationToken cancellationToken)
    {
        var bytes = new MemoryStream();
        var one = new byte[1];
        while (true)
        {
            if (await _stream.ReadAsync(one, cancellationToken).ConfigureAwait(false) == 0)
                return bytes.Length == 0 ? null : Encoding.ASCII.GetString(bytes.ToArray());
            if (one[0] == '\n')
                return Encoding.ASCII.GetString(bytes.ToArray()).TrimEnd('\r');
            await bytes.WriteAsync(one, cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _lifetime.CancelAsync().ConfigureAwait(false);
        try { await _reader.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        _writeLock.Dispose();
        _lifetime.Dispose();
        _stream.Dispose();
    }
}

/// <summary>An event emitted by the debug adapter.</summary>
internal sealed class DapEventArgs(string name, JsonObject body) : EventArgs
{
    public string Name { get; } = name;
    public JsonObject Body { get; } = body;
}
