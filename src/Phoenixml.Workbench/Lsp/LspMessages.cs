using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Phoenixml.Workbench.Lsp;

// Minimal LSP subset duplicated client-side. Same shape as the server-side DTOs.
// Plan 26 candidate: factor into a shared PhoenixmlDb.Lsp.Common library.

public sealed record LspPosition(
    [property: JsonPropertyName("line")] int Line,
    [property: JsonPropertyName("character")] int Character);

public sealed record LspRange(
    [property: JsonPropertyName("start")] LspPosition Start,
    [property: JsonPropertyName("end")] LspPosition End);

public sealed record LspDiagnostic(
    [property: JsonPropertyName("range")] LspRange Range,
    [property: JsonPropertyName("severity")] int Severity,
    [property: JsonPropertyName("code")] string? Code,
    [property: JsonPropertyName("source")] string? Source,
    [property: JsonPropertyName("message")] string Message);

public sealed record LspTextDocumentItem(
    [property: JsonPropertyName("uri")] string Uri,
    [property: JsonPropertyName("languageId")] string LanguageId,
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("text")] string Text);

public sealed record LspVersionedTextDocumentIdentifier(
    [property: JsonPropertyName("uri")] string Uri,
    [property: JsonPropertyName("version")] int Version);

public sealed record LspTextDocumentContentChangeEvent(
    [property: JsonPropertyName("text")] string Text);

public sealed record LspDidOpenTextDocumentParams(
    [property: JsonPropertyName("textDocument")] LspTextDocumentItem TextDocument);

public sealed record LspDidChangeTextDocumentParams(
    [property: JsonPropertyName("textDocument")] LspVersionedTextDocumentIdentifier TextDocument,
    [property: JsonPropertyName("contentChanges")] LspTextDocumentContentChangeEvent[] ContentChanges);

public sealed record LspPublishDiagnosticsParams(
    [property: JsonPropertyName("uri")] string Uri,
    [property: JsonPropertyName("diagnostics")] LspDiagnostic[] Diagnostics);

public sealed record LspTextDocumentIdentifier(
    [property: JsonPropertyName("uri")] string Uri);

public sealed record LspTextDocumentPositionParams(
    [property: JsonPropertyName("textDocument")] LspTextDocumentIdentifier TextDocument,
    [property: JsonPropertyName("position")] LspPosition Position);

public sealed record LspCompletionItem(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("kind")] int Kind = 0);

[JsonConverter(typeof(LspCompletionListConverter))]
public sealed record LspCompletionList(
    [property: JsonPropertyName("isIncomplete")] bool IsIncomplete,
    [property: JsonPropertyName("items")] LspCompletionItem[] Items);

public sealed record LspHover(
    [property: JsonPropertyName("contents"), JsonConverter(typeof(LspMarkupTextConverter))] string? Contents);

// Plan 28 additions
public sealed record LspDocumentSymbolParams(
    [property: JsonPropertyName("textDocument")] LspTextDocumentIdentifier TextDocument);

public sealed record LspDocumentSymbol(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("kind")] int Kind,
    [property: JsonPropertyName("range")] LspRange Range,
    [property: JsonPropertyName("selectionRange")] LspRange SelectionRange);

public sealed record LspLocation(
    [property: JsonPropertyName("uri")] string Uri,
    [property: JsonPropertyName("range")] LspRange Range);

public sealed record LspSignatureInformation(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("documentation"), JsonConverter(typeof(LspMarkupTextConverter))] string? Documentation);

public sealed record LspSignatureHelp(
    [property: JsonPropertyName("signatures")] LspSignatureInformation[] Signatures,
    [property: JsonPropertyName("activeSignature")] int ActiveSignature,
    [property: JsonPropertyName("activeParameter")] int ActiveParameter);

public sealed record LspReferenceContext(
    [property: JsonPropertyName("includeDeclaration")] bool IncludeDeclaration);

public sealed record LspReferenceParams(
    [property: JsonPropertyName("textDocument")] LspTextDocumentIdentifier TextDocument,
    [property: JsonPropertyName("position")] LspPosition Position,
    [property: JsonPropertyName("context")] LspReferenceContext Context);

public sealed record LspCodeActionParams(
    [property: JsonPropertyName("textDocument")] LspTextDocumentIdentifier TextDocument,
    [property: JsonPropertyName("range")] LspRange Range,
    [property: JsonPropertyName("context")] LspCodeActionContext Context);

public sealed record LspCodeActionContext(
    [property: JsonPropertyName("diagnostics")] LspDiagnostic[] Diagnostics);

/// <summary>A code action; <c>Edit</c> is null for command-only actions, which the editor cannot run.</summary>
public sealed record LspCodeAction(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("kind")] string? Kind,
    [property: JsonPropertyName("edit")] LspWorkspaceEdit? Edit);

public sealed record LspFormattingParams(
    [property: JsonPropertyName("textDocument")] LspTextDocumentIdentifier TextDocument,
    [property: JsonPropertyName("options")] LspFormattingOptions Options);

public sealed record LspFormattingOptions(
    [property: JsonPropertyName("tabSize")] int TabSize,
    [property: JsonPropertyName("insertSpaces")] bool InsertSpaces);

public sealed record LspRenameParams(
    [property: JsonPropertyName("textDocument")] LspTextDocumentIdentifier TextDocument,
    [property: JsonPropertyName("position")] LspPosition Position,
    [property: JsonPropertyName("newName")] string NewName);

public sealed record LspTextEdit(
    [property: JsonPropertyName("range")] LspRange Range,
    [property: JsonPropertyName("newText")] string NewText);

/// <summary>The <c>changes</c> form of a workspace edit: document URI to its edits.</summary>
public sealed record LspWorkspaceEdit(
    [property: JsonPropertyName("changes")] System.Collections.Generic.Dictionary<string, LspTextEdit[]>? Changes);

/// <summary>
/// Reads LSP's "string | MarkedString | MarkupContent | array of those" text shape into plain text.
/// </summary>
public sealed class LspMarkupTextConverter : JsonConverter<string?>
{
    /// <inheritdoc/>
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        return Flatten(doc.RootElement);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value);
    }

    private static string? Flatten(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Object when e.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.String => v.GetString(),
        JsonValueKind.Array => string.Join("\n\n", e.EnumerateArray().Select(Flatten).Where(t => !string.IsNullOrEmpty(t))),
        _ => null,
    };
}

/// <summary>Accepts both <c>CompletionList</c> and a bare <c>CompletionItem[]</c> result.</summary>
public sealed class LspCompletionListConverter : JsonConverter<LspCompletionList>
{
    /// <inheritdoc/>
    public override LspCompletionList? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;
        var incomplete = false;
        var itemsElement = root;
        if (root.ValueKind == JsonValueKind.Object)
        {
            incomplete = root.TryGetProperty("isIncomplete", out var inc) && inc.ValueKind == JsonValueKind.True;
            if (!root.TryGetProperty("items", out itemsElement)) return new LspCompletionList(incomplete, []);
        }
        if (itemsElement.ValueKind != JsonValueKind.Array) return new LspCompletionList(incomplete, []);
        var items = itemsElement.EnumerateArray()
            .Where(i => i.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String)
            .Select(i => new LspCompletionItem(
                i.GetProperty("label").GetString()!,
                i.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.Number ? k.GetInt32() : 0))
            .ToArray();
        return new LspCompletionList(incomplete, items);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, LspCompletionList value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStartObject();
        writer.WriteBoolean("isIncomplete", value.IsIncomplete);
        writer.WriteStartArray("items");
        foreach (var i in value.Items)
        {
            writer.WriteStartObject();
            writer.WriteString("label", i.Label);
            writer.WriteNumber("kind", i.Kind);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
