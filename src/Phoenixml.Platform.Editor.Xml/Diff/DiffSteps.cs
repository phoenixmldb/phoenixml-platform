using System;
using System.Collections.Generic;
using PhoenixmlDb.Core;
using Phoenixml.Platform.Editor.Xml.Navigation;

namespace Phoenixml.Platform.Editor.Xml.Diff;

/// <summary>One stop when stepping through differences; either side may be absent.</summary>
public sealed record DiffStep(NodeId? Left, NodeId? Right, DiffKind Kind);

/// <summary>Orders the differences of a comparison into a list to step through.</summary>
public static class DiffSteps
{
    /// <summary>
    /// Removed and changed nodes come in left-document order, each paired with its counterpart on the
    /// right; added nodes follow in right-document order.
    /// </summary>
    public static IReadOnlyList<DiffStep> Build(XmlDocument left, XmlDocument right, DiffIndex leftIndex, DiffIndex rightIndex)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        ArgumentNullException.ThrowIfNull(leftIndex);
        ArgumentNullException.ThrowIfNull(rightIndex);

        var rightByPath = new Dictionary<string, NodeId>(StringComparer.Ordinal);
        foreach (var id in rightIndex.Ordered)
            rightByPath[XPathBuilder.Build(right, id)] = id;

        var steps = new List<DiffStep>();
        var paired = new HashSet<NodeId>();
        foreach (var id in leftIndex.Ordered)
        {
            var kind = leftIndex.GetKind(id)!.Value;
            NodeId? other = null;
            var counterpartPath = kind == DiffKind.Moved
                ? leftIndex.GetCounterpartPath(id)
                : XPathBuilder.Build(left, id);
            if (kind is DiffKind.Changed or DiffKind.Moved
                && counterpartPath is not null
                && rightByPath.TryGetValue(counterpartPath, out var match))
            {
                other = match;
                paired.Add(match);
            }

            steps.Add(new DiffStep(id, other, kind));
        }

        foreach (var id in rightIndex.Ordered)
            if (!paired.Contains(id)) steps.Add(new DiffStep(null, id, rightIndex.GetKind(id)!.Value));
        return steps;
    }
}
