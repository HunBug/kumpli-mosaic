using System.Net;
using System.Net.Http.Json;
using Dapper;
using Mosaic.Contracts;
using Mosaic.TestKit;
using Npgsql;

namespace Mosaic.Server.Tests;

public class ScanTests(PostgresFixture postgres)
{
    private static async Task<List<T>> QueryAsync<T>(MosaicApp app, string sql)
    {
        await using var conn = new NpgsqlConnection(app.ConnectionString);
        return [.. await conn.QueryAsync<T>(sql)];
    }

    [Fact]
    public async Task A_scan_records_every_file_once_and_leaves_the_archive_untouched()
    {
        var before = Fixtures.Fingerprint(Fixtures.Archive);
        await using var app = await MosaicApp.StartAsync(postgres);

        var scan = await app.ScanAsync();

        Assert.Equal(ScanState.Done, scan.State);
        var files = before.Count(entry => entry.Value != "folder");
        Assert.Equal(files, scan.FilesSeen);
        Assert.Equal(files, scan.FilesNew);
        Assert.Equal(0, scan.FilesUnchanged);

        // Two files hold the same bytes: one asset, two paths.
        Assert.Equal(files, (await QueryAsync<int>(app, "select count(*)::int from asset_path")).Single());
        Assert.Equal(files - 1, (await QueryAsync<int>(app, "select count(*)::int from asset")).Single());
        var twice = await QueryAsync<string>(app, """
            select rel_path from asset_path where asset_id in
                (select asset_id from asset_path group by asset_id having count(*) > 1) order by rel_path
            """);
        Assert.Equal(["Válogatás 2009/másolat a kirándulásról.jpg", "trip/DSCN0042.JPG"], twice.Order(StringComparer.Ordinal));

        Assert.Equal(before, Fixtures.Fingerprint(Fixtures.Archive));
    }

    [Fact]
    public async Task Media_types_sizes_and_dates_are_recorded_with_their_source()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();

        var rows = await QueryAsync<(string RelPath, string MediaType, int? Width, int? Height)>(app,
            "select p.rel_path, a.media_type, a.width, a.height from asset_path p join asset a on a.id = p.asset_id");
        var byPath = rows.ToDictionary(r => r.RelPath);
        Assert.Equal(("photo", 640, 480), (byPath["trip/IMG_20140718_103000.jpg"].MediaType, byPath["trip/IMG_20140718_103000.jpg"].Width, byPath["trip/IMG_20140718_103000.jpg"].Height));
        Assert.Equal((400, 600), (byPath["trip/turned.jpg"].Width, byPath["trip/turned.jpg"].Height)); // upright
        Assert.Equal((800, 600), (byPath["trip/phone.heic"].Width, byPath["trip/phone.heic"].Height));
        Assert.Equal("video", byPath["trip/VID_20190501_120000.mp4"].MediaType);
        Assert.Equal("audio", byPath["sound/voice-note.wav"].MediaType);
        Assert.Equal("text", byPath["notes/2011-03-15 napló.txt"].MediaType);

        var dates = await QueryAsync<(string RelPath, string Source, DateTime Value)>(app,
            "select p.rel_path, d.source, d.value from asset_date d join asset_path p on p.asset_id = d.asset_id");
        DateTime? Date(string path, string source) =>
            dates.Where(d => d.RelPath == path && d.Source == source).Select(d => (DateTime?)d.Value).SingleOrDefault();

        // Metadata and file name disagree by five seconds: both are kept, neither is "fixed".
        Assert.Equal(new DateTime(2014, 7, 18, 10, 30, 5), Date("trip/IMG_20140718_103000.jpg", "metadata"));
        Assert.Equal(new DateTime(2014, 7, 18, 10, 30, 0), Date("trip/IMG_20140718_103000.jpg", "filename"));
        Assert.Equal(new DateTime(2005, 12, 25, 18, 0, 0), Date("trip/DSCN0042.JPG", "metadata"));
        Assert.Null(Date("trip/DSCN0042.JPG", "filename"));
        Assert.Equal(new DateTime(2011, 3, 15), Date("notes/2011-03-15 napló.txt", "filename"));
        Assert.Null(Date("trip/no-date-anywhere.png", "metadata"));
        Assert.NotNull(Date("trip/no-date-anywhere.png", "filesystem"));

        // The API picks the most trusted date and says where it came from.
        var id = (await QueryAsync<long>(app, "select asset_id from asset_path where rel_path = 'trip/IMG_20140718_103000.jpg'")).Single();
        var detail = await app.CreateClient().GetFromJsonAsync<AssetDetailDto>($"/assets/{id}");
        Assert.Equal("metadata", detail!.Asset.BestDateSource);
        Assert.Equal(new DateTime(2014, 7, 18, 10, 30, 5), detail.Asset.BestDate);
        Assert.Equal("IMG_20140718_103000.jpg", detail.Asset.FileName);
        Assert.Equal(3, detail.Dates.Count);
    }

    [Fact]
    public async Task A_broken_picture_is_reported_and_the_scan_goes_on()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        var scan = await app.ScanAsync();

        Assert.Equal(ScanState.Done, scan.State);
        Assert.Equal(1, scan.FilesFailed);
        var failures = await app.CreateClient().GetFromJsonAsync<List<ScanFailureDto>>($"/scans/{scan.Id}/failures");
        var failure = Assert.Single(failures!);
        Assert.Equal("trip/broken.jpg", failure.RelPath);
        Assert.Contains("cannot be decoded", failure.Reason);
    }

    [Fact]
    public async Task A_second_scan_does_no_work_for_unchanged_files()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        var first = await app.ScanAsync();
        var second = await app.ScanAsync();

        Assert.Equal(first.FilesSeen, second.FilesSeen);
        Assert.Equal(0, second.FilesNew);
        Assert.Equal(first.FilesSeen, second.FilesUnchanged);
        Assert.Equal(0, second.FilesFailed);
        Assert.Equal(0, second.PathsMissing);
    }

    [Fact]
    public async Task Moved_copied_changed_and_deleted_files_are_understood()
    {
        var archive = Fixtures.CopyArchiveToTemp();
        await using var app = await MosaicApp.StartAsync(postgres, archive);
        await app.ScanAsync();
        var assetsBefore = (await QueryAsync<int>(app, "select count(*)::int from asset")).Single();
        var movedAsset = (await QueryAsync<long>(app, "select asset_id from asset_path where rel_path = 'trip/turned.jpg'")).Single();

        Directory.CreateDirectory(Path.Combine(archive, "moved here"));
        File.Move(Path.Combine(archive, "trip/turned.jpg"), Path.Combine(archive, "moved here/turned.jpg"));       // moved
        File.Copy(Path.Combine(archive, "faces/mona-lisa.jpg"), Path.Combine(archive, "moved here/copy.jpg"));     // copied
        File.AppendAllText(Path.Combine(archive, "notes/2011-03-15 napló.txt"), "one more line\n");               // changed
        File.Delete(Path.Combine(archive, "sound/voice-note.wav"));                                               // deleted

        var scan = await app.ScanAsync();

        Assert.Equal(3, scan.FilesNew);       // the moved, the copied and the changed file had to be read again
        Assert.Equal(2, scan.PathsMissing);   // the old place of the moved file, and the deleted file
        // Only the changed text is a new asset: a moved or copied file is the same asset at another path.
        Assert.Equal(assetsBefore + 1, (await QueryAsync<int>(app, "select count(*)::int from asset")).Single());
        var places = await QueryAsync<(string RelPath, bool Missing)>(app,
            $"select rel_path, missing_since is not null from asset_path where asset_id = {movedAsset} order by rel_path");
        Assert.Equal([("moved here/turned.jpg", false), ("trip/turned.jpg", true)], places);

        // A file that comes back is no longer missing.
        File.Move(Path.Combine(archive, "moved here/turned.jpg"), Path.Combine(archive, "trip/turned.jpg"));
        await app.ScanAsync();
        places = await QueryAsync<(string RelPath, bool Missing)>(app,
            $"select rel_path, missing_since is not null from asset_path where asset_id = {movedAsset} order by rel_path");
        Assert.Equal([("moved here/turned.jpg", true), ("trip/turned.jpg", false)], places);
    }

    [Fact]
    public async Task Unreadable_files_and_dead_links_are_failures_not_stops()
    {
        var archive = Fixtures.CopyArchiveToTemp();
        var locked = Path.Combine(archive, "trip/locked.jpg");
        File.Copy(Path.Combine(archive, "trip/turned.jpg"), locked);
        File.SetUnixFileMode(locked, UnixFileMode.None);
        File.CreateSymbolicLink(Path.Combine(archive, "trip/dead-link.jpg"), Path.Combine(archive, "does-not-exist.jpg"));
        Directory.CreateSymbolicLink(Path.Combine(archive, "loop"), archive);   // must not be followed
        try
        {
            await using var app = await MosaicApp.StartAsync(postgres, archive);
            var scan = await app.ScanAsync();

            Assert.Equal(ScanState.Done, scan.State);
            var failures = await app.CreateClient().GetFromJsonAsync<List<ScanFailureDto>>($"/scans/{scan.Id}/failures");
            Assert.Equal(["trip/broken.jpg", "trip/dead-link.jpg", "trip/locked.jpg"], failures!.Select(f => f.RelPath).Order(StringComparer.Ordinal));
            Assert.Equal(0, (await QueryAsync<int>(app, "select count(*)::int from asset_path where rel_path like 'loop/%'")).Single());
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public async Task A_scan_of_one_folder_leaves_the_others_alone()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var faces = await app.ScanAsync("faces");

        Assert.Equal(3, faces.FilesSeen);
        Assert.Equal(3, faces.FilesUnchanged);
        Assert.Equal(0, faces.PathsMissing);   // files outside "faces" were not seen, and are not missing
    }

    [Fact]
    public async Task A_path_that_leaves_the_root_is_refused()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/scans", new StartScanRequest("fixtures", "../.."))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/scans", new StartScanRequest("nowhere"))).StatusCode);
    }
}
