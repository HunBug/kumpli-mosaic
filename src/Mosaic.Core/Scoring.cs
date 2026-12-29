namespace Mosaic.Core;

/// <summary>What became of one finding when it was held against the facts.</summary>
public enum Verdict
{
    /// <summary>A person confirmed a face here.</summary>
    Right,
    /// <summary>A person said: this is not a face.</summary>
    Wrong,
    /// <summary>Nobody has looked at this place yet. It counts neither for nor against the tool.</summary>
    NotJudged,
}

public sealed record BoxScore(int Right, int Wrong, int Missed, int NotJudged)
{
    /// <summary>Of what the tool found and a person judged, how much was right. Null when nothing was judged.</summary>
    public double? Precision => Right + Wrong == 0 ? null : (double)Right / (Right + Wrong);

    /// <summary>Of what a person confirmed, how much the tool found. Null when nothing is confirmed.</summary>
    public double? Recall => Right + Missed == 0 ? null : (double)Right / (Right + Missed);

    public static BoxScore operator +(BoxScore a, BoxScore b) =>
        new(a.Right + b.Right, a.Wrong + b.Wrong, a.Missed + b.Missed, a.NotJudged + b.NotJudged);

    public static readonly BoxScore Zero = new(0, 0, 0, 0);
}

/// <summary>The score of one asset, with the verdict per finding and the confirmed boxes no finding matched.</summary>
public sealed record AssetBoxScore(BoxScore Score, IReadOnlyList<Verdict> Verdicts, IReadOnlyList<int> MissedFacts);

/// <summary>
/// Scoring is findings against facts. The one place that decides whether a box a tool found is the box a
/// person confirmed. Used for every tool alike, so their numbers can be compared.
/// </summary>
public static class Scoring
{
    /// <summary>Two boxes are the same thing when they cover each other at least this much. Tools draw face boxes
    /// differently (with or without forehead and chin), so the bar is lower than the 0.5 usual for objects.</summary>
    public const double DefaultOverlap = 0.4;

    /// <param name="found">The boxes a tool found in one asset.</param>
    /// <param name="confirmed">Boxes a person said "yes" to.</param>
    /// <param name="rejected">Boxes a person said "no" to.</param>
    public static AssetBoxScore Boxes(IReadOnlyList<Box> found, IReadOnlyList<Box> confirmed, IReadOnlyList<Box> rejected,
        double minOverlap = DefaultOverlap)
    {
        var verdicts = Enumerable.Repeat(Verdict.NotJudged, found.Count).ToArray();
        var confirmedTaken = new bool[confirmed.Count];

        // Best pairs first, each finding and each confirmed box used once: two findings on one face
        // give one "right" and leave the other to be judged on its own.
        var pairs = from f in Enumerable.Range(0, found.Count)
                    from c in Enumerable.Range(0, confirmed.Count)
                    let overlap = found[f].Overlap(confirmed[c])
                    where overlap >= minOverlap
                    orderby overlap descending, f, c
                    select (f, c);
        foreach (var (f, c) in pairs)
        {
            if (verdicts[f] != Verdict.NotJudged || confirmedTaken[c]) continue;
            verdicts[f] = Verdict.Right;
            confirmedTaken[c] = true;
        }

        // A rejection stands for the place, not for one finding: every finding left on a rejected place is wrong.
        for (var f = 0; f < found.Count; f++)
            if (verdicts[f] == Verdict.NotJudged && rejected.Any(no => found[f].Overlap(no) >= minOverlap))
                verdicts[f] = Verdict.Wrong;

        var missed = Enumerable.Range(0, confirmed.Count).Where(c => !confirmedTaken[c]).ToList();
        var score = new BoxScore(
            verdicts.Count(v => v == Verdict.Right), verdicts.Count(v => v == Verdict.Wrong),
            missed.Count, verdicts.Count(v => v == Verdict.NotJudged));
        return new AssetBoxScore(score, verdicts, missed);
    }
}
