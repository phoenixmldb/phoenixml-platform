using System;
using System.Collections.Generic;
using PhoenixmlDb.Core;
using PhoenixmlDb.Xdm.Nodes;
using Phoenixml.Platform.Editor.Xml.Navigation;

namespace Phoenixml.Platform.Editor.Xml.Diff;

/// <summary>
/// Resolves <see cref="DiffChange"/>s back to <see cref="NodeId"/>s in a specific document
/// so the dual-pane compare view can tint rows by diff kind.
/// </summary>
/// <remarks>
/// The diff is keyed by canonical XPath. This builder walks the document, computes each
/// node's XPath, and stamps the matching diff kind into a <see cref="DiffIndex"/>.
/// Per side: left-side nodes are stamped for Removed and Changed; right-side nodes are
/// stamped for Added and Changed. (A change shows on both sides.)
/// </remarks>
public static class DiffIndexBuilder
{
    /// <summary>Builds the index for one side of a comparison.</summary>
    public static DiffIndex Build(XmlDocument doc, XmlDiffResult diff, DiffSide side)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(diff);

        var wanted = new Dictionary<string, DiffKind>(StringComparer.Ordinal);
        var counterparts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var change in diff.Changes)
        {
            var include = (side, change.Kind) switch
            {
                (DiffSide.Left, DiffKind.Removed) => true,
                (DiffSide.Left, DiffKind.Changed) => true,
                (DiffSide.Right, DiffKind.Added) => true,
                (DiffSide.Right, DiffKind.Changed) => true,
                (_, DiffKind.Moved) => true,
                _ => false,
            };
            if (include)
            {
                if (side == DiffSide.Right && change.RightXPath is { } rightPath)
                {
                    wanted[rightPath] = change.Kind;
                    if (change.Kind == DiffKind.Moved)
                        counterparts[rightPath] = change.XPath;
                }
                else
                {
                    wanted[change.XPath] = change.Kind;
                    if (change.Kind == DiffKind.Moved && change.RightXPath is { } right)
                        counterparts[change.XPath] = right;
                }
            }
        }

        var entries = new OrderedEntries();
        if (wanted.Count > 0)
            Walk(doc, doc.Root.Id, wanted, entries);

        var idx = new DiffIndex();
        idx.Reset(entries);
        foreach (var (path, otherPath) in counterparts)
        {
            foreach (var (id, _) in entries)
                if (string.Equals(XPathBuilder.Build(doc, id), path, StringComparison.Ordinal))
                    idx.SetCounterpart(id, otherPath);
        }
        return idx;
    }

    private static void Walk(
        XmlDocument doc,
        NodeId id,
        IReadOnlyDictionary<string, DiffKind> wanted,
        OrderedEntries entries)
    {
        var node = doc.Resolve(id);
        if (node is null) return;

        if (node is XdmElement el)
        {
            var xpath = XPathBuilder.Build(doc, id);
            if (wanted.TryGetValue(xpath, out var kind))
                entries.Add(id, kind);

            foreach (var attrId in el.Attributes)
            {
                if (doc.Resolve(attrId) is XdmAttribute)
                {
                    var attrXpath = XPathBuilder.Build(doc, attrId);
                    if (wanted.TryGetValue(attrXpath, out var attrKind))
                        entries.Add(attrId, attrKind);
                }
            }

            foreach (var childId in el.Children)
                Walk(doc, childId, wanted, entries);
        }
        else if (node is XdmDocument d)
        {
            foreach (var childId in d.Children)
                Walk(doc, childId, wanted, entries);
        }
    }
}

/// <summary>Collects entries in the order they are added; enumerating a plain dictionary does not promise that.</summary>
internal sealed class OrderedEntries : IReadOnlyDictionary<NodeId, DiffKind>
{
    private readonly List<KeyValuePair<NodeId, DiffKind>> _list = new();
    private readonly Dictionary<NodeId, DiffKind> _map = new();

    public void Add(NodeId id, DiffKind kind)
    {
        if (_map.TryAdd(id, kind)) _list.Add(new(id, kind));
    }

    public DiffKind this[NodeId key] => _map[key];
    public IEnumerable<NodeId> Keys => _map.Keys;
    public IEnumerable<DiffKind> Values => _map.Values;
    public int Count => _list.Count;
    public bool ContainsKey(NodeId key) => _map.ContainsKey(key);
    public bool TryGetValue(NodeId key, out DiffKind value) => _map.TryGetValue(key, out value);
    public IEnumerator<KeyValuePair<NodeId, DiffKind>> GetEnumerator() => _list.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
