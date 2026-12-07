namespace Phoenixml.Platform.Editing;

/// <summary>Picks the next completion for repeated Tab presses in an inline editor.</summary>
public static class CompletionCycler
{
    /// <summary>The distinct candidates starting with <paramref name="seed"/> (case-insensitive), in order.</summary>
    /// <param name="candidates">All suggestions.</param>
    /// <param name="seed">What the user typed before pressing Tab.</param>
    /// <returns>The matching candidates; empty when none match.</returns>
    public static IReadOnlyList<string> Ring(IReadOnlyList<string> candidates, string seed)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(seed);
        return candidates
            .Where(c => c.StartsWith(seed, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Returns the candidate to show next: the candidates starting with <paramref name="seed"/>
    /// (case-insensitive) form a ring, and each call advances from <paramref name="current"/>.
    /// </summary>
    /// <param name="candidates">All suggestions.</param>
    /// <param name="seed">What the user typed before pressing Tab; stays fixed while cycling.</param>
    /// <param name="current">The text currently in the editor.</param>
    /// <param name="backwards">Cycle in reverse (Shift+Tab).</param>
    /// <returns>The next suggestion, or <see langword="null"/> when nothing matches the seed.</returns>
    public static string? Next(IReadOnlyList<string> candidates, string seed, string current, bool backwards)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(seed);
        ArgumentNullException.ThrowIfNull(current);

        var ring = Ring(candidates, seed);
        if (ring.Count == 0) return null;

        var at = IndexOf(ring, current);
        if (at < 0) return backwards ? ring[^1] : ring[0];
        var next = (at + (backwards ? -1 : 1) + ring.Count) % ring.Count;
        return ring[next];
    }

    private static int IndexOf(IReadOnlyList<string> ring, string value)
    {
        for (var i = 0; i < ring.Count; i++)
            if (string.Equals(ring[i], value, StringComparison.Ordinal)) return i;
        return -1;
    }
}
