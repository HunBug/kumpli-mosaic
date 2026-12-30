using System.Numerics;

namespace Mosaic.Core;

/// <summary>
/// Puts things that are alike into groups, from their embeddings: faces of one person, mostly. A group is
/// a guess like any finding: a person says who it is.
/// </summary>
public static class Grouping
{
    /// <summary>No group: nothing near enough, or too few of them.</summary>
    public const int Alone = -1;

    /// <summary>
    /// Density grouping (DBSCAN) on the cosine distance. Two vectors are neighbours when their distance is at
    /// most <paramref name="maxDistance"/>; a vector with at least <paramref name="minSize"/> neighbours
    /// (itself counted) starts or grows a group, and its neighbours join. The same method Immich uses for
    /// faces, so its usual settings (0.5 and 3 for ArcFace) are a fair start.
    /// </summary>
    /// <param name="vectors">Of one model, each of length 1 (normalised), as the tools give them.</param>
    /// <returns>For each vector its group, 0 for the largest group, or <see cref="Alone"/>.</returns>
    /// <param name="exactUpTo">Up to this many vectors every pair is compared; above it see <see cref="NeighboursByCells"/>.</param>
    public static int[] ByDensity(IReadOnlyList<float[]> vectors, double maxDistance, int minSize, int exactUpTo = ExactUpTo)
    {
        var count = vectors.Count;
        var near = Neighbours(vectors, maxDistance, exactUpTo);
        var group = Enumerable.Repeat(Alone, count).ToArray();
        var seen = new bool[count];
        var groups = 0;
        for (var start = 0; start < count; start++)
        {
            if (seen[start]) continue;
            seen[start] = true;
            if (near[start].Count + 1 < minSize) continue;   // not dense here; may still join a group as its edge
            var id = groups++;
            group[start] = id;
            var queue = new Queue<int>(near[start].Select(n => n.Other));
            while (queue.Count > 0)
            {
                var at = queue.Dequeue();
                if (group[at] == Alone) group[at] = id;
                if (seen[at]) continue;
                seen[at] = true;
                if (near[at].Count + 1 >= minSize)
                    foreach (var next in near[at]) queue.Enqueue(next.Other);
            }
        }
        return Numbered(group, 1);
    }

    /// <summary>
    /// "Chinese whispers": every face starts as its own group and then, round after round, takes the group
    /// most of its neighbours have, the nearer a neighbour the more its voice counts. Another family than
    /// <see cref="ByDensity"/>: one stray face that is near two people joins the one it is nearer to, where
    /// density grouping would run the two people together. (The method dlib uses for faces.)
    /// </summary>
    /// <param name="minSize">Groups smaller than this are dropped: their faces are <see cref="Alone"/>.</param>
    public static int[] ByWhispers(IReadOnlyList<float[]> vectors, double maxDistance, int minSize, int rounds = 30, int exactUpTo = ExactUpTo)
    {
        var count = vectors.Count;
        var near = Neighbours(vectors, maxDistance, exactUpTo);
        var label = Enumerable.Range(0, count).ToArray();
        // The same order every time, so the same faces give the same groups.
        var random = new Random(20041229);
        var order = Enumerable.Range(0, count).ToArray();
        var votes = new Dictionary<int, float>();
        for (var round = 0; round < rounds; round++)
        {
            random.Shuffle(order);
            var changed = false;
            foreach (var at in order)
            {
                if (near[at].Count == 0) continue;
                votes.Clear();
                foreach (var (other, likeness) in near[at])
                    votes[label[other]] = votes.GetValueOrDefault(label[other]) + likeness;
                var best = votes.OrderByDescending(v => v.Value).ThenBy(v => v.Key).First().Key;
                if (best == label[at]) continue;
                label[at] = best;
                changed = true;
            }
            if (!changed) break;
        }
        return Numbered(label, minSize);
    }

    /// <summary>
    /// For each of some named sets of vectors (the named faces of a person): how many of the open vectors are
    /// within the distance of at least one vector of the set.
    /// </summary>
    /// <param name="sets">For each named vector the set it belongs to, 0 … <paramref name="setCount"/> - 1.</param>
    /// <param name="skip">Tells for an open vector and a set that the pair must not be counted ("not that person").</param>
    public static int[] CountNear(IReadOnlyList<float[]> open, IReadOnlyList<float[]> named, IReadOnlyList<int> sets, int setCount,
        double maxDistance, Func<int, int, bool>? skip = null)
    {
        var floor = (float)(1 - maxDistance);
        var counts = new int[setCount];
        Parallel.For(0, open.Count, () => (Counts: new int[setCount], Near: new bool[setCount]), (o, _, local) =>
        {
            Array.Clear(local.Near);
            for (var n = 0; n < named.Count; n++)
                if (!local.Near[sets[n]] && Dot(open[o], named[n]) >= floor) local.Near[sets[n]] = true;
            for (var s = 0; s < setCount; s++)
                if (local.Near[s] && skip?.Invoke(o, s) != true) local.Counts[s]++;
            return local;
        }, local =>
        {
            lock (counts)
                for (var s = 0; s < setCount; s++) counts[s] += local.Counts[s];
        });
        return counts;
    }

    /// <summary>Up to this many vectors every one is compared with every other (exact). The work grows with the
    /// square of the number: 20,000 take seconds, 100,000 would take many minutes.</summary>
    public const int ExactUpTo = 20_000;

    private static List<(int Other, float Likeness)>[] Neighbours(IReadOnlyList<float[]> vectors, double maxDistance, int exactUpTo) =>
        vectors.Count <= exactUpTo ? NeighboursExact(vectors, maxDistance) : NeighboursByCells(vectors, maxDistance);

    /// <summary>
    /// The neighbours of many vectors, without comparing every pair. The vectors are sorted into cells (about
    /// the square root of their number, found by a few rounds of k-means on a part of them); a vector is then
    /// only compared with the vectors of the few cells nearest to it. Nearly all neighbours are found, not
    /// surely all: two faces near each other but at the border of far-apart cells can be missed. For groups,
    /// which hang together through many neighbours, that changes little.
    /// </summary>
    /// <param name="probes">How many of the nearest cells are looked into. More finds more and takes longer.</param>
    public static List<(int Other, float Likeness)>[] NeighboursByCells(IReadOnlyList<float[]> vectors, double maxDistance, int probes = 12)
    {
        var count = vectors.Count;
        var floor = (float)(1 - maxDistance);
        var cells = Math.Clamp((int)Math.Sqrt(count), 1, 4096);
        probes = Math.Min(probes, cells);
        var dims = count == 0 ? 0 : vectors[0].Length;

        // The centres of the cells: start from vectors spread evenly over the list, then a few rounds of
        // "every vector to its nearest centre, every centre to the middle of its vectors", on a part of the vectors.
        var learnFrom = Enumerable.Range(0, Math.Min(count, cells * 40)).Select(i => (int)((long)i * count / Math.Min(count, cells * 40))).ToArray();
        var centres = Enumerable.Range(0, cells).Select(c => (float[])vectors[learnFrom[(int)((long)c * learnFrom.Length / cells)]].Clone()).ToArray();
        var home = new int[learnFrom.Length];
        for (var round = 0; round < 5; round++)
        {
            Parallel.For(0, learnFrom.Length, i =>
            {
                var (best, bestLikeness) = (0, float.MinValue);
                for (var c = 0; c < cells; c++)
                {
                    var likeness = Dot(vectors[learnFrom[i]], centres[c]);
                    if (likeness > bestLikeness) (best, bestLikeness) = (c, likeness);
                }
                home[i] = best;
            });
            var sums = Enumerable.Range(0, cells).Select(_ => new float[dims]).ToArray();
            for (var i = 0; i < learnFrom.Length; i++)
            {
                var (sum, vector) = (sums[home[i]], vectors[learnFrom[i]]);
                for (var d = 0; d < dims; d++) sum[d] += vector[d];
            }
            for (var c = 0; c < cells; c++)
            {
                var length = MathF.Sqrt(Dot(sums[c], sums[c]));
                if (length <= 0) continue;   // an empty cell keeps its centre
                for (var d = 0; d < dims; d++) centres[c][d] = sums[c][d] / length;
            }
        }

        // Every vector: its nearest cells, the nearest first. It lives in the first.
        var nearest = new int[count][];
        Parallel.For(0, count, a =>
        {
            var likeness = new float[cells];
            for (var c = 0; c < cells; c++) likeness[c] = Dot(vectors[a], centres[c]);
            nearest[a] = [.. Enumerable.Range(0, cells).OrderByDescending(c => likeness[c]).Take(probes)];
        });
        var members = Enumerable.Range(0, cells).Select(_ => new List<int>()).ToArray();
        for (var a = 0; a < count; a++) members[nearest[a][0]].Add(a);

        var found = new List<(int, float)>[count];
        Parallel.For(0, count, a =>
        {
            var list = new List<(int, float)>();
            foreach (var cell in nearest[a])
                foreach (var b in members[cell])
                {
                    if (a == b) continue;
                    var likeness = Dot(vectors[a], vectors[b]);
                    if (likeness >= floor) list.Add((b, likeness));
                }
            found[a] = list;
        });
        // "a is near b" must also mean "b is near a": a may have looked into b's cell and b not into a's.
        var back = Enumerable.Range(0, count).Select(_ => new List<(int, float)>()).ToArray();
        for (var a = 0; a < count; a++)
            foreach (var (b, likeness) in found[a]) back[b].Add((a, likeness));
        Parallel.For(0, count, a =>
        {
            if (back[a].Count == 0) return;
            var have = found[a].Select(n => n.Item1).ToHashSet();
            found[a].AddRange(back[a].Where(n => have.Add(n.Item1)));
        });
        return found;
    }

    /// <summary>For each vector the others within the distance, with how alike they are (cosine similarity).</summary>
    private static List<(int Other, float Likeness)>[] NeighboursExact(IReadOnlyList<float[]> vectors, double maxDistance)
    {
        var count = vectors.Count;
        var near = new List<(int, float)>[count];
        var floor = (float)(1 - maxDistance);   // cosine distance = 1 - cosine similarity
        Parallel.For(0, count, a =>
        {
            var list = new List<(int, float)>();
            for (var b = 0; b < count; b++)
            {
                if (a == b) continue;
                var likeness = Dot(vectors[a], vectors[b]);
                if (likeness >= floor) list.Add((b, likeness));
            }
            near[a] = list;
        });
        return near;
    }

    /// <summary>Groups numbered by size, the largest 0; groups smaller than <paramref name="minSize"/> become <see cref="Alone"/>.</summary>
    private static int[] Numbered(int[] group, int minSize)
    {
        var order = group.Where(g => g != Alone).GroupBy(g => g).Where(g => g.Count() >= minSize)
            .OrderByDescending(g => g.Count()).ThenBy(g => Array.IndexOf(group, g.Key))
            .Select((g, rank) => (g.Key, rank)).ToDictionary(pair => pair.Key, pair => pair.rank);
        return [.. group.Select(g => order.GetValueOrDefault(g, Alone))];
    }

    /// <summary>
    /// Where two groupings of the same faces disagree. The groups of the two are first paired by how many faces
    /// they share (the most first, each group once); a face is then "the same" when both leave it alone, or when
    /// its two groups are a pair.
    /// </summary>
    /// <returns>For each face: true when the two groupings put it differently.</returns>
    public static bool[] Differs(IReadOnlyList<int> first, IReadOnlyList<int> second)
    {
        var shared = new Dictionary<(int A, int B), int>();
        for (var i = 0; i < first.Count; i++)
            if (first[i] != Alone && second[i] != Alone)
                shared[(first[i], second[i])] = shared.GetValueOrDefault((first[i], second[i])) + 1;
        var partner = new Dictionary<int, int>();
        var taken = new HashSet<int>();
        foreach (var ((a, b), _) in shared.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key.A).ThenBy(pair => pair.Key.B))
        {
            if (partner.ContainsKey(a) || !taken.Add(b)) continue;
            partner[a] = b;
        }
        return [.. first.Select((a, i) => a == Alone ? second[i] != Alone : !partner.TryGetValue(a, out var b) || b != second[i])];
    }

    /// <summary>
    /// A grouping in numbers, from the faces a person has named: every pair of named faces is looked at.
    /// </summary>
    /// <param name="group">The group of each named face (<see cref="Alone"/> for none).</param>
    /// <param name="person">Who a person said each of them is.</param>
    public static GroupScore Score(IReadOnlyList<int> group, IReadOnlyList<long> person)
    {
        int right = 0, joined = 0, split = 0;
        for (var a = 0; a < group.Count; a++)
            for (var b = a + 1; b < group.Count; b++)
            {
                var together = group[a] != Alone && group[a] == group[b];
                if (person[a] == person[b]) _ = together ? right++ : split++;
                else if (together) joined++;
            }
        return new GroupScore(right, joined, split);
    }

    /// <summary>The sum of the products, several numbers at a time where the processor can.</summary>
    private static float Dot(float[] a, float[] b)
    {
        var length = Math.Min(a.Length, b.Length);
        var sum = 0f;
        var at = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var wide = Vector<float>.Zero;
            for (; at <= length - Vector<float>.Count; at += Vector<float>.Count)
                wide += new Vector<float>(a, at) * new Vector<float>(b, at);
            sum = Vector.Sum(wide);
        }
        for (; at < length; at++) sum += a[at] * b[at];
        return sum;
    }
}

/// <summary>How a grouping did on the pairs of faces a person has named.</summary>
/// <param name="Right">Two faces of one person, in one group.</param>
/// <param name="WronglyJoined">Two different persons in one group: the mistake that puts strangers under one name.</param>
/// <param name="WronglySplit">Two faces of one person not in one group: more groups to name, but nothing wrong.</param>
public sealed record GroupScore(int Right, int WronglyJoined, int WronglySplit)
{
    /// <summary>Of the pairs it put together, how many belong together.</summary>
    public double? Precision => Right + WronglyJoined == 0 ? null : (double)Right / (Right + WronglyJoined);

    /// <summary>Of the pairs that belong together, how many it put together.</summary>
    public double? Recall => Right + WronglySplit == 0 ? null : (double)Right / (Right + WronglySplit);
}
