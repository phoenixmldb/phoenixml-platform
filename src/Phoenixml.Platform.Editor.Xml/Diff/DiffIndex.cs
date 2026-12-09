using System.Collections.Generic;
using PhoenixmlDb.Core;

namespace Phoenixml.Platform.Editor.Xml.Diff;

/// <summary>Which side of a comparison this index represents.</summary>
public enum DiffSide
{
    /// <summary>The "before" / source document.</summary>
    Left,
    /// <summary>The "after" / target document.</summary>
    Right,
}

/// <summary>
/// Runtime lookup for diff-tinting in <c>NodeListView</c>. Parallel to <c>MatchIndex</c>
/// from Plan 15. Maps <see cref="NodeId"/> → <see cref="DiffKind"/> so the tree provider
/// can paint added/removed/changed rows with distinct background colors.
/// </summary>
public sealed class DiffIndex
{
    private readonly Dictionary<NodeId, DiffKind> _byId = new();

    private readonly List<NodeId> _ordered = new();
    private readonly Dictionary<NodeId, string> _counterparts = new();

    /// <summary>The tinted nodes in document order.</summary>
    public IReadOnlyList<NodeId> Ordered => _ordered;

    /// <summary>Number of tinted nodes.</summary>
    public int Count => _byId.Count;

    /// <summary>Returns the diff kind for <paramref name="id"/>, or <see langword="null"/>.</summary>
    public DiffKind? GetKind(NodeId id) =>
        _byId.TryGetValue(id, out var k) ? k : null;

    /// <summary>The corresponding path on the opposite side for a moved node, if known.</summary>
    public string? GetCounterpartPath(NodeId id) =>
        _counterparts.TryGetValue(id, out var path) ? path : null;

    /// <summary>Replaces the index contents.</summary>
    public void Reset(IReadOnlyDictionary<NodeId, DiffKind> entries)
    {
        System.ArgumentNullException.ThrowIfNull(entries);
        _byId.Clear();
        _ordered.Clear();
        _counterparts.Clear();
        foreach (var (id, kind) in entries)
        {
            _byId[id] = kind;
            _ordered.Add(id);
        }
    }

    /// <summary>Records the opposite path for a moved node after <see cref="Reset"/>.</summary>
    public void SetCounterpart(NodeId id, string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        _counterparts[id] = path;
    }
}
