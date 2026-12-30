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
    /// <summary>A person said: leave this out. It counts neither for nor against the tool, and is not asked again.</summary>
    Ignored,
}

public sealed record BoxScore(int Right, int Wrong, int Missed, int NotJudged, int Ignored = 0)
{
    /// <summary>Of what the tool found and a person judged, how much was right. Null when nothing was judged.</summary>
    public double? Precision => Right + Wrong == 0 ? null : (double)Right / (Right + Wrong);

    /// <summary>Of what a person confirmed, how much the tool found. Null when nothing is confirmed.</summary>
    public double? Recall => Right + Missed == 0 ? null : (double)Right / (Right + Missed);

    public static BoxScore operator +(BoxScore a, BoxScore b) =>
        new(a.Right + b.Right, a.Wrong + b.Wrong, a.Missed + b.Missed, a.NotJudged + b.NotJudged, a.Ignored + b.Ignored);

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
    public const double DefaultOverlap = BoxMatching.DefaultOverlap;

    /// <param name="found">The boxes a tool found in one asset.</param>
    /// <param name="confirmed">Boxes a person said "yes" to.</param>
    /// <param name="rejected">Boxes a person said "no" to.</param>
    /// <param name="ignored">Boxes a person said "ignore" to.</param>
    public static AssetBoxScore Boxes(IReadOnlyList<Box> found, IReadOnlyList<Box> confirmed, IReadOnlyList<Box> rejected,
        double minOverlap = DefaultOverlap, IReadOnlyList<Box>? ignored = null)
    {
        var verdicts = Enumerable.Repeat(Verdict.NotJudged, found.Count).ToArray();
        // Each finding and each confirmed box is used once: two findings on one face give one "right" and
        // leave the other to be judged on its own.
        var match = BoxMatching.Match(found, confirmed, minOverlap);
        foreach (var pair in match.Pairs) verdicts[pair.First] = Verdict.Right;

        // A rejection stands for the place, not for one finding: every finding left on a rejected place is wrong.
        for (var f = 0; f < found.Count; f++)
            if (verdicts[f] == Verdict.NotJudged && rejected.Any(no => found[f].Overlap(no) >= minOverlap))
                verdicts[f] = Verdict.Wrong;

        // The same for "ignore": whatever is left on an ignored place is taken out of the count.
        for (var f = 0; f < found.Count; f++)
            if (verdicts[f] == Verdict.NotJudged && ignored is not null && ignored.Any(skip => found[f].Overlap(skip) >= minOverlap))
                verdicts[f] = Verdict.Ignored;

        var missed = match.OnlySecond;
        var score = new BoxScore(
            verdicts.Count(v => v == Verdict.Right), verdicts.Count(v => v == Verdict.Wrong),
            missed.Count, verdicts.Count(v => v == Verdict.NotJudged), verdicts.Count(v => v == Verdict.Ignored));
        return new AssetBoxScore(score, verdicts, missed);
    }
}
