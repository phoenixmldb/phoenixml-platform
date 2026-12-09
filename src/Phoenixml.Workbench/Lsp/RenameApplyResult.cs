namespace Phoenixml.Workbench.Lsp;

/// <summary>Outcome of applying a rename workspace edit in the editor host.</summary>
public sealed record RenameApplyResult(int Files, int Edits, int FailedFiles);

