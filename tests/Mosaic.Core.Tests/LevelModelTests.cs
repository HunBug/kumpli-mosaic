using Mosaic.Core;

namespace Mosaic.Core.Tests;

public class LevelModelTests
{
    /// <summary>Made-up photos: the level shows along one direction of the embedding, with noise in the others.</summary>
    private static (List<float[]> Vectors, List<int> Ranks) Photos(int count, int seed, double noise = 0.25)
    {
        var random = new Random(seed);
        var (vectors, ranks) = (new List<float[]>(), new List<int>());
        for (var i = 0; i < count; i++)
        {
            var rank = i % 10 < 6 ? 0 : i % 10 < 8 ? 1 : i % 10 < 9 ? 2 : 3;      // most photos are plain
            var v = new float[16];
            for (var d = 0; d < v.Length; d++) v[d] = (float)((random.NextDouble() - 0.5) * noise);
            v[0] += 1;                     // what every photo has in common
            v[1] += rank * 0.2f;           // the level
            var length = MathF.Sqrt(v.Sum(x => x * x));
            vectors.Add([.. v.Select(x => x / length)]);
            ranks.Add(rank);
        }
        return (vectors, ranks);
    }

    [Fact]
    public void It_learns_the_levels_from_examples_and_says_them_of_photos_it_has_not_seen()
    {
        var (vectors, ranks) = Photos(400, 1, noise: 0.15);
        var model = LevelModel.Train(vectors, ranks);
        Assert.Equal([true, true, true], model.Learnt);
        var (fresh, truth) = Photos(200, 2, noise: 0.15);
        var said = fresh.Select(v => LevelModel.LevelOf(model.Sure(v))).ToList();
        var right = said.Where((level, i) => Levels.Rank(level) == truth[i]).Count();
        Assert.True(right >= 170, $"{right} of 200 right");
        // The three numbers never rise, and a plain photo gets small ones.
        Assert.All(fresh, v => { var sure = model.Sure(v); Assert.True(sure[0] >= sure[1] && sure[1] >= sure[2]); });
        Assert.True(model.Sure(fresh[0])[0] < 0.5);
    }

    [Fact]
    public void A_question_with_too_few_photos_on_one_side_is_not_learnt()
    {
        var (vectors, ranks) = Photos(40, 3);                          // 4 nude, 4 explicit: "explicit?" has only 4 on its yes side
        var model = LevelModel.Train(vectors, ranks);
        Assert.Equal([true, true, false], model.Learnt);
        Assert.All(vectors, v => Assert.Equal(0, model.Sure(v)[2]));
        Assert.DoesNotContain(vectors, v => LevelModel.LevelOf(model.Sure(v)) == "explicit");
    }

    [Fact]
    public void Honest_answers_come_from_models_that_did_not_see_the_photo()
    {
        var (vectors, ranks) = Photos(300, 4);
        var answers = LevelModel.HonestAnswers(vectors, ranks);
        Assert.All(answers, Assert.NotNull);
        var cases = answers.Select((sure, i) => new LevelCase(Levels.All[ranks[i]], LevelModel.LevelOf(sure), sure[0])).ToList();
        Assert.True(LevelScoring.Score(cases)[0].AveragePrecision > 0.9);
    }

    [Fact]
    public void The_most_useful_photos_come_first_and_look_alikes_wait()
    {
        static float[] At(double angle) => [(float)Math.Cos(angle), (float)Math.Sin(angle)];
        // 0 has its answer. 1 is nearly the same photo; 2 and 3 are nearly the same as each other, far from 0; 4 is alone and worth little.
        float[]?[] vectors = [At(0), At(0.02), At(1.5), At(1.52), At(3), null];
        double[] worth = [0, 0.9, 0.8, 0.8, 0.3, 0.5];
        bool[] answered = [true, false, false, false, false, false];
        // 2 first (worth much, like nothing answered); then not its twin 3 nor 1 (the twin of an answered one), but
        // the one without an embedding (nothing says it looks like another) and the lonely 4; the twins last.
        Assert.Equal([2, 5, 4, 1, 3], UsefulFirst.Order(vectors, worth, answered));
    }
}
