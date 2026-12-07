namespace Phoenixml.Platform.Abstractions.Editing;

/// <summary>What an inline tree editor is editing, so a host can suggest matching completions.</summary>
public enum CompletionKind
{
    /// <summary>The node's name (rename).</summary>
    Name,

    /// <summary>The node's value.</summary>
    Value,
}
