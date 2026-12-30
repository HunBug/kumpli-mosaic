using System.Globalization;
using System.Text;
using Npgsql;

namespace Mosaic.TestKit;

/// <summary>
/// A big made-up run, to see how the server and the app hold up. People are points on a sphere, a face of a
/// person is that point with some noise, so "looks like" and grouping have work to do. Used only on purpose:
///   MOSAIC_SCALE_FACES=100000 scripts/dev test
/// </summary>
public static class ScaleData
{
    /// <summary>How many faces the scale tests are asked to make. 0: they do nothing.</summary>
    public static int Faces => int.TryParse(Environment.GetEnvironmentVariable("MOSAIC_SCALE_FACES"), CultureInfo.InvariantCulture, out var n) ? n : 0;

    /// <summary>How many numbers a made-up face has: 128 unless MOSAIC_SCALE_DIMS says otherwise (InsightFace has 512).</summary>
    private static readonly int Dims = int.TryParse(Environment.GetEnvironmentVariable("MOSAIC_SCALE_DIMS"), CultureInfo.InvariantCulture, out var d) && d > 1 ? d : 128;
    private static readonly string Model = "scale-" + Dims.ToString(CultureInfo.InvariantCulture);

    /// <summary>Fills a database with a finished run of made-up faces. A part of them is named already.</summary>
    /// <returns>The run, and the person with the most faces.</returns>
    public static async Task<(long Run, long Person)> FillAsync(string connectionString, int faces, int people, double named = 0.02)
    {
        var random = new Random(7);
        float[] Unit()
        {
            var v = new float[Dims];
            double length = 0;
            for (var i = 0; i < Dims; i++)
            {
                v[i] = (float)(random.NextDouble() * 2 - 1);
                length += v[i] * v[i];
            }
            for (var i = 0; i < Dims; i++) v[i] /= (float)Math.Sqrt(length);
            return v;
        }
        var centres = Enumerable.Range(0, people).Select(_ => Unit()).ToArray();

        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        async Task<long> ScalarAsync(string sql)
        {
            await using var cmd = new NpgsqlCommand(sql, conn) { CommandTimeout = 600 };
            return Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        }
        var assets = Math.Max(1, faces / 5);
        // Five faces a photo, side by side.
        await ScalarAsync($"""
            insert into asset (sha256, size, media_type, width, height)
            select md5(n::text) || md5((n + 1)::text), 1000, 'photo', 2000, 1500 from generate_series(1, {assets}) n;
            insert into asset_path (asset_id, root, rel_path, size, mtime)
            select id, 'scale', 'year' || (id % 20) || '/event' || (id % 400) || '/p' || id || '.jpg', 1000, now() from asset;
            select count(*) from asset
            """);
        var sample = await ScalarAsync("insert into sample (name, description) values ('scale', 'made-up faces') returning id");
        await ScalarAsync($"insert into sample_asset (sample_id, asset_id, position) select {sample}, id, id from asset; select 1");
        var run = await ScalarAsync($"insert into run (tool, tool_version, sample_id) values ('made-up', '1', {sample}) returning id");
        await ScalarAsync($"insert into run_item (run_id, asset_id, state, finished_at, duration_ms) select {run}, id, 'done', now(), 50 from asset; select 1");
        var firstAsset = await ScalarAsync("select min(id) from asset");
        var firstFinding = await ScalarAsync($"""
            insert into finding (run_id, asset_id, kind, region, score)
            select {run}, {firstAsset} + (n - 1) / 5, 'face',
                   jsonb_build_object('box', jsonb_build_array(round((0.02 + ((n - 1) % 5) * 0.19)::numeric, 4), 0.3, round((0.02 + (n % 7) * 0.02)::numeric, 4), 0.2)),
                   0.5 + (n % 50) / 100.0
              from generate_series(1, {faces}) n order by n;
            select min(id) from finding where run_id = {run}
            """);

        // Face n belongs to person n mod people, so the first people have the most faces.
        await using (var writer = await conn.BeginTextImportAsync("copy finding_embedding (finding_id, model, dims, embedding) from stdin"))
        {
            var line = new StringBuilder();
            for (var n = 0; n < faces; n++)
            {
                var centre = centres[n % people];
                var face = new double[Dims];
                double length = 0;
                for (var i = 0; i < Dims; i++)
                {
                    face[i] = centre[i] + (random.NextDouble() * 2 - 1) * 0.1 * Math.Sqrt(128.0 / Dims);
                    length += face[i] * face[i];
                }
                length = Math.Sqrt(length);
                line.Clear().Append(firstFinding + n).Append('\t').Append(Model).Append('\t').Append(Dims).Append("\t[");
                for (var i = 0; i < Dims; i++)
                {
                    if (i > 0) line.Append(',');
                    line.Append((face[i] / length).ToString("0.####", CultureInfo.InvariantCulture));
                }
                await writer.WriteLineAsync(line.Append(']'));
            }
        }

        await ScalarAsync($"insert into person (name) select 'person ' || n from generate_series(1, {people}) n; select 1");
        var firstPerson = await ScalarAsync("select min(id) from person");
        // A part of the faces is named: a face fact and a person fact each, as Verify writes them.
        var every = Math.Max(1, (int)Math.Round(1 / named));
        await ScalarAsync($"""
            insert into fact (uid, asset_id, region, kind, answer, source, created_by)
            select gen_random_uuid(), asset_id, region, 'face', 'yes', '{"{}"}', 'scale' from finding
             where run_id = {run} and (id - {firstFinding}) % {every} = 0;
            insert into fact (uid, asset_id, region, kind, answer, person_id, source, created_by)
            select gen_random_uuid(), asset_id, region, 'person', 'yes', {firstPerson} + (id - {firstFinding}) % {people}, '{"{}"}', 'scale' from finding
             where run_id = {run} and (id - {firstFinding}) % {every} = 0;
            analyze;
            select 1
            """);
        return (run, firstPerson);
    }
}
