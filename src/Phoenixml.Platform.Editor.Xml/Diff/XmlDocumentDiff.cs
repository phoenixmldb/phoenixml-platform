using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PhoenixmlDb.Core;
using PhoenixmlDb.Xdm.Nodes;
using Phoenixml.Platform.Editor.Xml.Navigation;

namespace Phoenixml.Platform.Editor.Xml.Diff;

/// <summary>Kind of difference between two documents.</summary>
public enum DiffKind
{
    /// <summary>Node present only in the right (target) document.</summary>
    Added,
    /// <summary>Node present only in the left (source) document.</summary>
    Removed,
    /// <summary>Node value (attribute or shallow text) differs.</summary>
    Changed,
    /// <summary>Element present on both sides but at a different position among its siblings.</summary>
    Moved,
}

/// <summary>
/// A single structural difference between two documents, keyed by canonical XPath.
/// </summary>
public sealed record DiffChange(
    DiffKind Kind,
    string XPath,
    string? LeftValue,
    string? RightValue,
    string? RightXPath = null);

/// <summary>Result of a structural diff between two documents.</summary>
public sealed record XmlDiffResult(IReadOnlyList<DiffChange> Changes);

/// <summary>
/// MVP structural diff. Matches nodes by canonical XPath, reports additions, removals,
/// and attribute / shallow-text value changes. Element renames manifest as Removed+Added
/// at the same parent. Children that exist on both sides but sit in a different relative order
/// are reported as <see cref="DiffKind.Moved"/>; same-name siblings are matched by position, so
/// reordering those shows as value changes instead.
/// </summary>
public static class XmlDocumentDiff
{
    /// <summary>Computes the diff. The result is independent of input documents.</summary>
    public static XmlDiffResult Compute(XmlDocument left, XmlDocument right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        var leftOrder = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var rightOrder = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var leftElements = new List<ElementSnapshot>();
        var rightElements = new List<ElementSnapshot>();
        var leftMap = BuildMap(left, leftOrder, leftElements);
        var rightMap = BuildMap(right, rightOrder, rightElements);

        var changes = new List<DiffChange>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (xpath, leftVal) in leftMap)
        {
            seen.Add(xpath);
            if (rightMap.TryGetValue(xpath, out var rightVal))
            {
                if (!string.Equals(leftVal, rightVal, StringComparison.Ordinal))
                    changes.Add(new DiffChange(DiffKind.Changed, xpath, leftVal, rightVal));
            }
            else
            {
                changes.Add(new DiffChange(DiffKind.Removed, xpath, leftVal, null));
            }
        }

        foreach (var (xpath, rightVal) in rightMap)
        {
            if (seen.Contains(xpath)) continue;
            changes.Add(new DiffChange(DiffKind.Added, xpath, null, rightVal));
        }

        var movedPairs = FindMovedPairs(leftElements, rightElements);
        var movedRoots = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (leftNode, rightNode) in movedPairs)
        {
            movedRoots.Add(leftNode.XPath);
            movedRoots.Add(rightNode.XPath);
        }
        changes.RemoveAll(change =>
            movedRoots.Any(root => IsAtOrBelow(change.XPath, root)));

        foreach (var (leftNode, rightNode) in movedPairs)
        {
            changes.Add(new DiffChange(
                DiffKind.Moved,
                leftNode.XPath,
                leftNode.ShallowText,
                rightNode.ShallowText,
                rightNode.XPath));
        }

        var reported = new HashSet<string>(changes
            .Where(c => c.Kind != DiffKind.Moved)
            .Select(c => c.XPath), StringComparer.Ordinal);
        var coveredRoots = movedRoots.ToHashSet(StringComparer.Ordinal);
        foreach (var (parent, leftChildren) in leftOrder)
        {
            if (!rightOrder.TryGetValue(parent, out var rightChildren)) continue;
            foreach (var moved in MovedChildren(leftChildren, rightChildren))
                if (reported.Add(moved) && !coveredRoots.Any(root => IsAtOrBelow(moved, root)))
                    changes.Add(new DiffChange(DiffKind.Moved, moved, leftMap[moved], rightMap[moved], moved));
        }

        return new XmlDiffResult(changes);
    }

    // Of the children present on both sides, those outside the longest run that keeps the same relative order.
    private static IEnumerable<string> MovedChildren(List<string> left, List<string> right)
    {
        var rightSet = new HashSet<string>(right, StringComparer.Ordinal);
        var leftSet = new HashSet<string>(left, StringComparer.Ordinal);
        var common = left.Where(rightSet.Contains).ToList();
        var rightPosition = right.Where(leftSet.Contains).Select((p, i) => (p, i)).ToDictionary(x => x.p, x => x.i, StringComparer.Ordinal);
        var positions = common.Select(p => rightPosition[p]).ToList();
        var keep = LongestIncreasingSubsequence(positions);
        for (var i = 0; i < common.Count; i++)
            if (!keep.Contains(i)) yield return common[i];
    }

    private static HashSet<int> LongestIncreasingSubsequence(List<int> values)
    {
        var length = new int[values.Count];
        var previous = new int[values.Count];
        var best = -1;
        for (var i = 0; i < values.Count; i++)
        {
            length[i] = 1;
            previous[i] = -1;
            for (var j = 0; j < i; j++)
                if (values[j] < values[i] && length[j] + 1 > length[i])
                {
                    length[i] = length[j] + 1;
                    previous[i] = j;
                }

            if (best < 0 || length[i] > length[best]) best = i;
        }

        var keep = new HashSet<int>();
        for (var i = best; i >= 0; i = previous[i]) keep.Add(i);
        return keep;
    }

    private static List<(ElementSnapshot Left, ElementSnapshot Right)> FindMovedPairs(
        IReadOnlyList<ElementSnapshot> left,
        IReadOnlyList<ElementSnapshot> right)
    {
        var leftGroups = left
            .GroupBy(node => node.Fingerprint, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        var pairs = new List<(ElementSnapshot, ElementSnapshot)>();
        foreach (var rightGroup in right.GroupBy(node => node.Fingerprint, StringComparer.Ordinal))
        {
            if (!leftGroups.TryGetValue(rightGroup.Key, out var leftGroup)
                || leftGroup.Count != 1
                || rightGroup.Count() != 1)
                continue;
            var l = leftGroup[0];
            var r = rightGroup.Single();
            if (!string.Equals(l.XPath, r.XPath, StringComparison.Ordinal))
                pairs.Add((l, r));
        }
        return pairs;
    }

    private static bool IsAtOrBelow(string path, string root) =>
        path.Equals(root, StringComparison.Ordinal)
        || path.StartsWith(root + "/", StringComparison.Ordinal)
        || path.StartsWith(root + "/@", StringComparison.Ordinal);

    private static Dictionary<string, string?> BuildMap(
        XmlDocument doc,
        Dictionary<string, List<string>> order,
        List<ElementSnapshot> elements)
    {
        var map = new Dictionary<string, string?>(StringComparer.Ordinal);
        Walk(doc, doc.Root.Id, map, order, elements);
        return map;
    }

    private static void Walk(
        XmlDocument doc,
        NodeId id,
        Dictionary<string, string?> map,
        Dictionary<string, List<string>> order,
        List<ElementSnapshot> elements)
    {
        var node = doc.Resolve(id);
        if (node is null) return;

        if (node is XdmElement el)
        {
            var xpath = XPathBuilder.Build(doc, id);
            // Shallow text only — element-as-container changes manifest via descendants.
            var shallow = ShallowText(doc, el);
            map[xpath] = shallow;

            foreach (var attrId in el.Attributes)
            {
                if (doc.Resolve(attrId) is XdmAttribute attr)
                {
                    var attrPath = XPathBuilder.Build(doc, attrId);
                    map[attrPath] = attr.Value;
                }
            }

            var childPaths = new List<string>();
            foreach (var childId in el.Children)
            {
                if (doc.Resolve(childId) is XdmElement) childPaths.Add(XPathBuilder.Build(doc, childId));
                Walk(doc, childId, map, order, elements);
            }

            order[xpath] = childPaths;
            elements.Add(new ElementSnapshot(
                xpath,
                el.LocalName,
                shallow,
                Fingerprint(doc, el)));
        }
        else if (node is XdmDocument d)
        {
            foreach (var childId in d.Children)
                Walk(doc, childId, map, order, elements);
        }
    }

    private static string Fingerprint(XmlDocument doc, XdmElement element)
    {
        var sb = new StringBuilder();
        sb.Append(element.LocalName).Append('[');
        foreach (var attrId in element.Attributes.OrderBy(id => doc.Resolve(id) is XdmAttribute a ? a.LocalName : string.Empty, StringComparer.Ordinal))
        {
            if (doc.Resolve(attrId) is not XdmAttribute attr) continue;
            sb.Append(attr.LocalName).Append('=').Append(attr.Value.Length).Append(':').Append(attr.Value).Append(';');
        }
        sb.Append(']').Append('(').Append(ShallowText(doc, element).Length).Append(':').Append(ShallowText(doc, element));
        foreach (var childId in element.Children)
            if (doc.Resolve(childId) is XdmElement child)
                sb.Append(Fingerprint(doc, child));
        return sb.Append(')').ToString();
    }

    private static string ShallowText(XmlDocument doc, XdmElement el)
    {
        var sb = new StringBuilder();
        foreach (var childId in el.Children)
        {
            if (doc.Resolve(childId) is XdmText t)
                sb.Append(t.Value);
        }
        return sb.ToString();
    }

    private sealed record ElementSnapshot(
        string XPath,
        string Name,
        string ShallowText,
        string Fingerprint);
}
