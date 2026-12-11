using System.Text;
using PhoenixmlDb.XQuery;
using PhoenixmlDb.XQuery.Execution;
using PhoenixmlDb.Xdm.Nodes;

namespace Phoenixml.Editor.Transform;

internal sealed record XQueryExecutionResult(bool Success, string Output, string? Error, int InputCount);

internal static class XQueryExecutionService
{
    public static async Task<XQueryExecutionResult> RunAsync(
        string query,
        string inputPath,
        bool directory,
        Uri? queryUri,
        CancellationToken ct)
    {
        try
        {
            var store = new PhoenixmlDb.XQuery.XdmDocumentStore();
            var items = new List<object?>();
            XdmDocument? context = null;
            if (directory)
            {
                foreach (var path in Directory.EnumerateFiles(inputPath, "*.xml", SearchOption.AllDirectories)
                             .Order(StringComparer.Ordinal))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var document = store.LoadFile(path);
                        context ??= document;
                        items.Add(document);
                    }
                    catch (System.Xml.XmlException)
                    {
                        // collection() on-error=warning semantics for an interactive directory run.
                    }
                }
                store.RegisterCollection("", items);
            }
            else
            {
                context = store.LoadFile(inputPath);
            }

            var engine = new QueryEngine(nodeProvider: store, documentResolver: store);
            var compilation = engine.Compile(query, new CompilationOptions
            {
                BaseUri = queryUri?.AbsoluteUri
                    ?? new Uri(Path.GetFullPath(inputPath).TrimEnd(Path.DirectorySeparatorChar)
                        + Path.DirectorySeparatorChar).AbsoluteUri,
            }, ct);
            if (!compilation.Success)
                return new(false, string.Empty, string.Join("; ", compilation.Errors.Select(e => e.Message)), items.Count);

            using var execution = engine.CreateContext(
                initialContextItem: context,
                staticBaseUri: compilation.BaseUri,
                cancellationToken: ct);
            if (context is not null) execution.SetExternalVariable("input", context);
            var output = new StringBuilder();
            var options = XQueryFacade.DetectSerializationOptions(query);
            await foreach (var item in compilation.ExecutionPlan!.ExecuteAsync(execution)
                .WithCancellation(ct).ConfigureAwait(true))
                output.Append(XQueryResultSerializer.Serialize(item, store, options));
            return new(true, output.ToString(), null, directory ? items.Count : (context is null ? 0 : 1));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException
                                    or PhoenixmlDb.XQuery.Execution.XQueryRuntimeException)
        {
            return new(false, string.Empty, ex.Message, 0);
        }
    }
}
