using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Phoenixml.Workbench.Debugging;

/// <summary>A paused source-level debugger frame.</summary>
public sealed record XsltDebugFrame(
    int Line,
    string Name,
    string SourceFile,
    IReadOnlyList<XsltDebugVariable>? Variables = null);

/// <summary>One variable or focus value at a paused debugger frame.</summary>
public sealed record XsltDebugVariable(string Name, string Value, bool Editable = false);

/// <summary>The result of an XML query or transform debug run.</summary>
public sealed record XsltDebugResult(string? Output, string? Error);

/// <summary>
/// Starts the language-server executable in its isolated <c>--dap</c> mode and drives one query or transform.
/// </summary>
public sealed class XsltDebugAdapter : IAsyncDisposable
{
    private readonly Process _process;
    private readonly TcpClient _tcp;
    private readonly DapClient _client;
    private readonly string _sourceFile;
    private readonly TaskCompletionSource _initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly StringBuilder _stdout = new();
    private readonly StringBuilder _stderr = new();
    private int _completed;
    private bool _disposed;

    private XsltDebugAdapter(Process process, TcpClient tcp, DapClient client, string sourceFile)
    {
        _process = process;
        _tcp = tcp;
        _client = client;
        _sourceFile = sourceFile;
        _client.EventReceived += OnEvent;
    }

#pragma warning disable CA1003
    /// <summary>Raised when the transform pauses at a breakpoint.</summary>
    public event EventHandler<XsltDebugFrame>? Paused;

    /// <summary>Raised once when the transform completes or fails.</summary>
    public event EventHandler<XsltDebugResult>? Completed;
#pragma warning restore CA1003

    /// <summary>Starts a DAP process, sets breakpoints, and starts the transform.</summary>
    public static async Task<XsltDebugAdapter> StartAsync(
        string executable, string stylesheet, string stylesheetText, string input, IEnumerable<int> breakpoints,
        Action<XsltDebugFrame>? onPaused = null, Action<XsltDebugResult>? onCompleted = null,
        string language = "xslt")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        ArgumentException.ThrowIfNullOrWhiteSpace(stylesheet);
        ArgumentNullException.ThrowIfNull(stylesheetText);
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        ArgumentNullException.ThrowIfNull(breakpoints);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        if (!File.Exists(executable)) throw new FileNotFoundException("Debug server executable not found", executable);

        var process = StartProcess(executable);
        TcpClient? tcp = null;
        DapClient? client = null;
        try
        {
            var port = await ReadPortAsync(process).ConfigureAwait(false);
            tcp = new TcpClient();
            await tcp.ConnectAsync("127.0.0.1", port).ConfigureAwait(false);
            client = new DapClient(tcp.GetStream());
            var adapter = new XsltDebugAdapter(process, tcp, client, stylesheet);
            if (onPaused is not null) adapter.Paused += (_, frame) => onPaused(frame);
            if (onCompleted is not null) adapter.Completed += (_, result) => onCompleted(result);
            await client.RequestAsync("initialize").ConfigureAwait(false);
            var launch = new JsonObject { ["input"] = input, ["language"] = language };
            if (language.Equals("xquery", StringComparison.OrdinalIgnoreCase))
            {
                launch["source"] = stylesheet;
                launch["sourceText"] = stylesheetText;
            }
            else
            {
                launch["stylesheet"] = stylesheet;
                launch["stylesheetText"] = stylesheetText;
            }
            await client.RequestAsync("launch", launch).ConfigureAwait(false);
            await adapter._initialized.Task.WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            await adapter.SetBreakpointsAsync(breakpoints).ConfigureAwait(false);
            await client.RequestAsync("configurationDone").ConfigureAwait(false);
            return adapter;
        }
        catch
        {
            if (client is not null) await client.DisposeAsync().ConfigureAwait(false);
            tcp?.Dispose();
            Kill(process);
            throw;
        }
    }

    /// <summary>Replaces the active stylesheet's breakpoint lines.</summary>
    public async Task SetBreakpointsAsync(IEnumerable<int> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var points = new JsonArray();
        foreach (var line in lines) points.Add((JsonNode)new JsonObject { ["line"] = line });
        await _client.RequestAsync("setBreakpoints", new JsonObject
        {
            ["source"] = new JsonObject { ["path"] = _sourceFile },
            ["breakpoints"] = points,
        }).ConfigureAwait(false);
    }

    /// <summary>Resumes a paused transform.</summary>
    public Task ContinueAsync() =>
        _client.RequestAsync("continue", new JsonObject { ["threadId"] = 1 });

    /// <summary>Resumes until the next source-level execution point.</summary>
    public Task NextAsync() =>
        _client.RequestAsync("next", new JsonObject { ["threadId"] = 1 });

    /// <summary>Steps into a call at the current source location.</summary>
    public Task StepInAsync() =>
        _client.RequestAsync("stepIn", new JsonObject { ["threadId"] = 1 });

    /// <summary>Steps out to the caller's source location.</summary>
    public Task StepOutAsync() =>
        _client.RequestAsync("stepOut", new JsonObject { ["threadId"] = 1 });

    private void OnEvent(object? sender, DapEventArgs e)
    {
        if (e.Name == "initialized")
            _initialized.TrySetResult();
        else if (e.Name == "stopped")
            _ = ReportPauseAsync();
        else if (e.Name == "output")
        {
            var output = e.Body["output"]?.GetValue<string>() ?? string.Empty;
            if (e.Body["category"]?.GetValue<string>() == "stderr") _stderr.Append(output);
            else _stdout.Append(output);
        }
        else if (e.Name == "terminated" && Interlocked.Exchange(ref _completed, 1) == 0)
            Completed?.Invoke(this, new XsltDebugResult(_stdout.ToString().TrimEnd('\n'), _stderr.Length == 0 ? null : _stderr.ToString().TrimEnd('\n')));
    }

    private async Task ReportPauseAsync()
    {
        try
        {
            var body = await _client.RequestAsync(
                "stackTrace", new JsonObject { ["threadId"] = 1 }).ConfigureAwait(false);
            if (body["stackFrames"] is not JsonArray { Count: > 0 } frames
                || frames[0] is not JsonObject frame) return;
            var variables = await _client.RequestAsync(
                "variables", new JsonObject { ["variablesReference"] = 1 }).ConfigureAwait(false);
            var values = new List<XsltDebugVariable>();
            if (variables["variables"] is JsonArray items)
            {
                foreach (var item in items)
                {
                    if (item is JsonObject variable)
                        values.Add(new XsltDebugVariable(
                            variable["name"]?.GetValue<string>() ?? string.Empty,
                            variable["value"]?.GetValue<string>() ?? string.Empty,
                            variable["evaluateName"] is not null));
                }
            }

            Paused?.Invoke(this, new XsltDebugFrame(
                frame["line"]?.GetValue<int>() ?? 0,
                frame["name"]?.GetValue<string>() ?? "XSLT",
                frame["source"]?["path"]?.GetValue<string>() ?? _sourceFile,
                values));
        }
        catch (InvalidOperationException) { }
    }

    /// <summary>Changes a paused scalar variable and returns its rendered replacement.</summary>
    public async Task<string> SetVariableAsync(string name, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);
        var body = await _client.RequestAsync("setVariable", new JsonObject
        {
            ["variablesReference"] = 1,
            ["name"] = name,
            ["value"] = value,
        }).ConfigureAwait(false);
        return body["value"]?.GetValue<string>() ?? value;
    }

    /// <summary>Evaluates an expression in the paused XQuery context.</summary>
    public async Task<string> EvaluateAsync(string expression)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        var body = await _client.RequestAsync("evaluate", new JsonObject
        {
            ["expression"] = expression,
            ["context"] = "watch",
        }).ConfigureAwait(false);
        return body["result"]?.GetValue<string>() ?? string.Empty;
    }

    private static Process StartProcess(string executable)
    {
        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = executable,
                ArgumentList = { "--dap" },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };
        process.Start();
        process.ErrorDataReceived += static (_, _) => { };
        process.BeginErrorReadLine();
        return process;
    }

    private static async Task<int> ReadPortAsync(Process process)
    {
        const string Prefix = "PHOENIXML_DAP_PORT=";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (true)
        {
            var line = await process.StandardOutput.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            if (line is null) throw new InvalidOperationException($"Debug server exited with code {process.ExitCode}");
            if (line.StartsWith(Prefix, StringComparison.Ordinal))
                return int.Parse(line[Prefix.Length..], CultureInfo.InvariantCulture);
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            process.Dispose();
        }
        catch (InvalidOperationException) { process.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { process.Dispose(); }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await _client.RequestAsync("disconnect", cancellationToken: timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException or ObjectDisposedException or IOException) { }
        await _client.DisposeAsync().ConfigureAwait(false);
        _tcp.Dispose();
        Kill(_process);
    }
}
