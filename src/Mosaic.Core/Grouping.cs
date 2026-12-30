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
    public static int[] ByDensity(IReadOnlyList<float[]> vectors, double maxDistance, int minSize)
    {
        var count = vectors.Count;
        var near = new List<int>[count];
        var floor = (float)(1 - maxDistance);   // cosine distance = 1 - cosine similarity
        Parallel.For(0, count, a =>
        {
            var list = new List<int>();
            for (var b = 0; b < count; b++)
                if (a == b || Dot(vectors[a], vectors[b]) >= floor) list.Add(b);
            near[a] = list;
        });

        var group = Enumerable.Repeat(Alone, count).ToArray();
        var seen = new bool[count];
        var groups = 0;
        for (var start = 0; start < count; start++)
        {
            if (seen[start]) continue;
            seen[start] = true;
            if (near[start].Count < minSize) continue;   // not dense here; may still join a group as its edge
            var id = groups++;
            group[start] = id;
            var queue = new Queue<int>(near[start]);
            while (queue.Count > 0)
            {
                var at = queue.Dequeue();
                if (group[at] == Alone) group[at] = id;
                if (seen[at]) continue;
                seen[at] = true;
                if (near[at].Count >= minSize)
                    foreach (var next in near[at]) queue.Enqueue(next);
            }
        }

        // The largest group is number 0, so the numbers mean something to a person.
        var order = group.Where(g => g != Alone).GroupBy(g => g)
            .OrderByDescending(g => g.Count()).ThenBy(g => Array.IndexOf(group, g.Key))
            .Select((g, rank) => (g.Key, rank)).ToDictionary(pair => pair.Key, pair => pair.rank);
        return [.. group.Select(g => g == Alone ? Alone : order[g])];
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
