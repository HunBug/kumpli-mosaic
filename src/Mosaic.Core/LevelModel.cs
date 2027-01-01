namespace Mosaic.Core;

/// <summary>
/// A small model of our own that gives a photo its level from the photo's embedding, learnt from the levels a
/// person gave. Three yes/no questions, one per level above none: "mild or more?", "nude or more?",
/// "explicit?"; each a weighted sum of the embedding (logistic regression). Small enough to train in seconds
/// on a few hundred photos, and it learns our photos and our meaning of the levels.
/// </summary>
public sealed class LevelModel
{
    /// <summary>A question is only learnt with at least this many photos on each side of it.</summary>
    public const int MinEach = 8;

    private readonly float[] _mean;
    private readonly float[]?[] _weights;   // per question; null: not learnt (too few photos)
    private readonly double[] _bias;

    private LevelModel(float[] mean, float[]?[] weights, double[] bias) => (_mean, _weights, _bias) = (mean, weights, bias);

    /// <summary>Which of the three questions could be learnt.</summary>
    public IReadOnlyList<bool> Learnt => [.. _weights.Select(w => w is not null)];

    /// <param name="vectors">The embeddings of the photos a person gave a level, all of one length.</param>
    /// <param name="ranks">Their levels as numbers: 0 none … 3 explicit.</param>
    public static LevelModel Train(IReadOnlyList<float[]> vectors, IReadOnlyList<int> ranks, int steps = 400, double rate = 2, double keepSmall = 1e-3)
    {
        var dims = vectors.Count == 0 ? 0 : vectors[0].Length;
        var mean = new float[dims];
        foreach (var vector in vectors)
            for (var d = 0; d < dims; d++) mean[d] += vector[d] / vectors.Count;
        var centred = vectors.Select(vector => Centre(vector, mean)).ToArray();

        var weights = new float[]?[Levels.All.Count - 1];
        var bias = new double[weights.Length];
        Parallel.For(0, weights.Length, cut =>
        {
            var yes = ranks.Select(rank => rank > cut).ToArray();
            var (are, not) = (yes.Count(y => y), yes.Count(y => !y));
            if (are < MinEach || not < MinEach) return;
            // Both sides weigh the same in sum, however few photos one of them has.
            var (weighYes, weighNo) = (0.5 / are, 0.5 / not);
            var w = new double[dims];
            var b = 0.0;
            var slope = new double[dims];
            for (var step = 0; step < steps; step++)
            {
                Array.Clear(slope);
                var slopeB = 0.0;
                for (var i = 0; i < centred.Length; i++)
                {
                    var x = centred[i];
                    var sum = b;
                    for (var d = 0; d < dims; d++) sum += w[d] * x[d];
                    var off = (1 / (1 + Math.Exp(-sum)) - (yes[i] ? 1 : 0)) * (yes[i] ? weighYes : weighNo);
                    for (var d = 0; d < dims; d++) slope[d] += off * x[d];
                    slopeB += off;
                }
                for (var d = 0; d < dims; d++) w[d] -= rate * (slope[d] + keepSmall * w[d]);
                b -= rate * slopeB;
            }
            (weights[cut], bias[cut]) = ([.. w.Select(value => (float)value)], b);
        });
        return new LevelModel(mean, weights, bias);
    }

    private static float[] Centre(float[] vector, float[] mean)
    {
        var centred = new float[vector.Length];
        for (var d = 0; d < vector.Length; d++) centred[d] = vector[d] - mean[d];
        return centred;
    }

    /// <summary>How sure the model is of "mild or more", "nude or more", "explicit": three numbers 0 … 1, never rising
    /// (a photo cannot be more surely explicit than nude). 0 for a question that was not learnt.</summary>
    public double[] Sure(float[] vector)
    {
        var sure = new double[_weights.Length];
        var ceiling = 1.0;
        for (var cut = 0; cut < sure.Length; cut++)
        {
            if (_weights[cut] is not { } w)
            {
                sure[cut] = 0;
                ceiling = 0;
                continue;
            }
            var sum = _bias[cut];
            for (var d = 0; d < w.Length; d++) sum += w[d] * (vector[d] - _mean[d]);
            sure[cut] = ceiling = Math.Min(ceiling, 1 / (1 + Math.Exp(-sum)));
        }
        return sure;
    }

    /// <summary>The level those three numbers mean: the highest question answered "rather yes".</summary>
    public static string LevelOf(IReadOnlyList<double> sure) => Levels.All[sure.TakeWhile(p => p >= 0.5).Count()];

    /// <summary>
    /// What the model would say of each photo had it not seen that photo's level: the photos are split into
    /// <paramref name="parts"/>, and each part is answered by a model trained on the others. Only this is an
    /// honest test; a model asked about the photos it learnt from knows the answers.
    /// </summary>
    public static double[][] HonestAnswers(IReadOnlyList<float[]> vectors, IReadOnlyList<int> ranks, int parts = 5)
    {
        // Each level is dealt out evenly over the parts.
        var part = new int[vectors.Count];
        var dealt = 0;
        foreach (var i in Enumerable.Range(0, vectors.Count).OrderBy(i => ranks[i])) part[i] = dealt++ % parts;
        var answers = new double[vectors.Count][];
        Parallel.For(0, parts, p =>
        {
            var others = Enumerable.Range(0, vectors.Count).Where(i => part[i] != p).ToList();
            var model = Train([.. others.Select(i => vectors[i])], [.. others.Select(i => ranks[i])]);
            foreach (var i in Enumerable.Range(0, vectors.Count).Where(i => part[i] == p)) answers[i] = model.Sure(vectors[i]);
        });
        return answers;
    }
}

/// <summary>Which photos are worth a person's answer most, for training a model: see <see cref="Order"/>.</summary>
public static class UsefulFirst
{
    /// <summary>Closer than this (cosine distance of the photos' embeddings) a photo says little that its neighbour has not said.</summary>
    public const double Near = 0.25;

    /// <summary>
    /// The photos without an answer, the most useful first. A photo is worth more the less sure the tools are
    /// of it and the more likely it is one of the rare kind (<paramref name="worth"/>, 0 … 1), and worth less
    /// the more it looks like a photo that has its answer already or was picked before it: of ten shots of one
    /// moment one is enough. Only the first <paramref name="spread"/> are picked this carefully; the rest follow by worth.
    /// </summary>
    /// <param name="vectors">Each photo's embedding (length 1), or null when it has none.</param>
    /// <param name="answered">True for the photos that have an answer already.</param>
    /// <returns>Indexes of the photos without an answer.</returns>
    public static IReadOnlyList<int> Order(IReadOnlyList<float[]?> vectors, IReadOnlyList<double> worth, IReadOnlyList<bool> answered, int spread = 300, double near = Near)
    {
        var open = Enumerable.Range(0, vectors.Count).Where(i => !answered[i]).ToList();
        var known = Enumerable.Range(0, vectors.Count).Where(i => answered[i] && vectors[i] is not null).Select(i => vectors[i]!).ToList();
        static double Apart(float[] a, float[] b)
        {
            double dot = 0;
            for (var d = 0; d < a.Length; d++) dot += a[d] * b[d];
            return 1 - dot;
        }

        // How far each open photo is from the nearest one that has its answer.
        var far = new double[vectors.Count];
        Parallel.ForEach(open, i =>
        {
            var nearest = 2.0;
            if (vectors[i] is { } mine)
                foreach (var other in known) nearest = Math.Min(nearest, Apart(mine, other));
            far[i] = nearest;
        });
        double Value(int i) => worth[i] * Math.Min(1, far[i] / near);

        var order = new List<int>();
        var left = open.ToHashSet();
        while (left.Count > 0 && order.Count < spread)
        {
            var best = left.MaxBy(i => (Value(i), -i));
            order.Add(best);
            left.Remove(best);
            if (vectors[best] is not { } picked) continue;
            Parallel.ForEach(left, i =>
            {
                if (vectors[i] is { } mine) far[i] = Math.Min(far[i], Apart(mine, picked));
            });
        }
        order.AddRange(left.OrderByDescending(i => Value(i)).ThenBy(i => i));
        return order;
    }
}
