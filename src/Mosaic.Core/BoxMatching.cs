namespace Mosaic.Core;

/// <summary>One box of the first list and one of the second that are the same thing, with how much they cover each other.</summary>
public readonly record struct BoxPair(int First, int Second, double Overlap);

/// <summary>What two lists of boxes in one picture have in common.</summary>
/// <param name="Pairs">Boxes both lists have, best overlap first.</param>
/// <param name="OnlyFirst">Positions in the first list that nothing in the second matches.</param>
/// <param name="OnlySecond">Positions in the second list that nothing in the first matches.</param>
public sealed record BoxMatch(IReadOnlyList<BoxPair> Pairs, IReadOnlyList<int> OnlyFirst, IReadOnlyList<int> OnlySecond);

/// <summary>
/// The one place that decides which box of one list is which box of another. Used for scoring (findings
/// against facts) and for comparing two runs, so "the same face" means the same everywhere.
/// </summary>
public static class BoxMatching
{
    /// <summary>Two boxes are the same thing when they cover each other at least this much (intersection over
    /// union). Tools draw face boxes differently (with or without forehead and chin), so the bar is lower than
    /// the 0.5 usual for objects.</summary>
    public const double DefaultOverlap = 0.4;

    /// <summary>Best pairs first; each box is used once. Two boxes on one face give one pair and leave the other alone.</summary>
    public static BoxMatch Match(IReadOnlyList<Box> first, IReadOnlyList<Box> second, double minOverlap = DefaultOverlap)
    {
        var firstTaken = new bool[first.Count];
        var secondTaken = new bool[second.Count];
        var pairs = new List<BoxPair>();
        var candidates = from a in Enumerable.Range(0, first.Count)
                         from b in Enumerable.Range(0, second.Count)
                         let overlap = first[a].Overlap(second[b])
                         where overlap >= minOverlap
                         orderby overlap descending, a, b
                         select new BoxPair(a, b, overlap);
        foreach (var pair in candidates)
        {
            if (firstTaken[pair.First] || secondTaken[pair.Second]) continue;
            firstTaken[pair.First] = secondTaken[pair.Second] = true;
            pairs.Add(pair);
        }
        return new BoxMatch(pairs,
            [.. Enumerable.Range(0, first.Count).Where(a => !firstTaken[a])],
            [.. Enumerable.Range(0, second.Count).Where(b => !secondTaken[b])]);
    }
}
