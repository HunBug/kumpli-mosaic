using System.Net;
using System.Net.Http.Json;
using Dapper;
using Mosaic.Contracts;
using Mosaic.TestKit;
using Npgsql;

namespace Mosaic.Server.Tests;

public class ImageAndSampleTests(PostgresFixture postgres)
{
    private static async Task<long> AssetIdAsync(MosaicApp app, string relPath)
    {
        await using var conn = new NpgsqlConnection(app.ConnectionString);
        return await conn.ExecuteScalarAsync<long>("select asset_id from asset_path where rel_path = @relPath", new { relPath });
    }

    private static (int Width, int Height) SizeOf(byte[] jpeg)
    {
        using var image = NetVips.Image.NewFromBuffer(jpeg);
        return (image.Width, image.Height);
    }

    [Fact]
    public async Task Pictures_come_upright_as_jpeg_in_the_asked_size_and_the_archive_stays_untouched()
    {
        var before = Fixtures.Fingerprint(Fixtures.Archive);
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var client = app.CreateClient();

        // Stored 600x400 with "turn me" in the metadata: upright it is 400x600.
        var turned = await AssetIdAsync(app, "trip/turned.jpg");
        var thumb = await client.GetAsync($"/assets/{turned}/image?size=thumb");
        Assert.Equal("image/jpeg", thumb.Content.Headers.ContentType!.MediaType);
        Assert.Equal((213, 320), SizeOf(await thumb.Content.ReadAsByteArrayAsync()));
        // Never larger than the original.
        Assert.Equal((400, 600), SizeOf(await client.GetByteArrayAsync($"/assets/{turned}/image?size=view")));

        // HEIC, as phones write it.
        var heic = await AssetIdAsync(app, "trip/phone.heic");
        Assert.Equal((320, 240), SizeOf(await client.GetByteArrayAsync($"/assets/{heic}/image")));

        // Made once, kept under the content hash in the derived folder.
        var made = Directory.GetFiles(Path.Combine(app.DerivedDir, "images"), "*.jpg", SearchOption.AllDirectories);
        Assert.Equal(3, made.Length);
        Assert.Empty(Directory.GetFiles(app.DerivedDir, "*.tmp*", SearchOption.AllDirectories));

        Assert.Equal(before, Fixtures.Fingerprint(Fixtures.Archive));
    }

    [Fact]
    public async Task Many_requests_for_the_same_picture_at_once_all_get_it()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var id = await AssetIdAsync(app, "faces/night-watch.jpg");

        var answers = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => client.GetByteArrayAsync($"/assets/{id}/image?size=view")));

        Assert.All(answers, bytes => Assert.Equal(answers[0].Length, bytes.Length));
        Assert.Single(Directory.GetFiles(Path.Combine(app.DerivedDir, "images"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task What_cannot_be_shown_says_why()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var client = app.CreateClient();

        async Task<(HttpStatusCode, string)> AskAsync(string url)
        {
            var response = await client.GetAsync(url);
            return (response.StatusCode, (await response.Content.ReadFromJsonAsync<ErrorResponse>())!.Error);
        }

        var broken = await AssetIdAsync(app, "trip/broken.jpg");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "The picture cannot be decoded."), await AskAsync($"/assets/{broken}/image"));
        var sound = await AssetIdAsync(app, "sound/voice-note.wav");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await AskAsync($"/assets/{sound}/image")).Item1);
        Assert.Equal(HttpStatusCode.NotFound, (await AskAsync("/assets/999999/image")).Item1);
        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync($"/assets/{broken}/image?size=huge")).Item1);
    }

    [Fact]
    public async Task The_original_is_served_byte_for_byte()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("notes");
        var id = await AssetIdAsync(app, "notes/2011-03-15 napló.txt");

        var bytes = await app.CreateClient().GetByteArrayAsync($"/assets/{id}/original");

        Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(Fixtures.Archive, "notes/2011-03-15 napló.txt")), bytes);
    }

    [Fact]
    public async Task A_file_that_moved_is_still_shown()
    {
        var archive = Fixtures.CopyArchiveToTemp();
        await using var app = await MosaicApp.StartAsync(postgres, archive);
        await app.ScanAsync();
        var id = await AssetIdAsync(app, "faces/mona-lisa.jpg");

        // Gone from the scanned place, and no new scan yet: the picture cannot be made.
        File.Move(Path.Combine(archive, "faces/mona-lisa.jpg"), Path.Combine(archive, "trip/lisa.jpg"));
        var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.GetAsync($"/assets/{id}/image")).StatusCode);

        // After a scan the same asset is found at its new path.
        await app.ScanAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/assets/{id}/image")).StatusCode);
    }

    [Fact]
    public async Task A_sample_from_a_folder_holds_each_asset_once_in_path_order()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var client = app.CreateClient();

        var created = await client.PostAsJsonAsync("/samples", new CreateSampleRequest("all photos", "fixtures", MediaType: "photo"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var sample = (await created.Content.ReadFromJsonAsync<SampleDto>())!;
        // 10 photo files, two of them the same bytes.
        Assert.Equal(9, sample.AssetCount);

        var page = (await client.GetFromJsonAsync<PageDto<AssetDto>>($"/samples/{sample.Id}/assets?offset=0&limit=3"))!;
        Assert.Equal(9, page.Total);
        Assert.Equal(3, page.Items.Count);
        var rest = (await client.GetFromJsonAsync<PageDto<AssetDto>>($"/samples/{sample.Id}/assets?offset=3"))!;
        Assert.Equal(9, page.Items.Concat(rest.Items).Select(a => a.Id).Distinct().Count());
        Assert.All(page.Items.Concat(rest.Items), a => Assert.Equal("photo", a.MediaType));

        var faces = (await (await client.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces")))
            .Content.ReadFromJsonAsync<SampleDto>())!;
        var names = (await client.GetFromJsonAsync<PageDto<AssetDto>>($"/samples/{faces.Id}/assets"))!.Items.Select(a => a.FileName);
        Assert.Equal(["mona-lisa.jpg", "night-watch.jpg", "pearl-earring.jpg"], names);
        Assert.Contains(faces, (await client.GetFromJsonAsync<List<SampleDto>>("/samples"))!);
    }

    [Fact]
    public async Task A_random_pick_takes_that_many_and_a_sample_stays_what_it_was()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var client = app.CreateClient();

        var sample = (await (await client.PostAsJsonAsync("/samples", new CreateSampleRequest("five", "fixtures", RandomCount: 5)))
            .Content.ReadFromJsonAsync<SampleDto>())!;
        Assert.Equal(5, sample.AssetCount);

        var first = (await client.GetFromJsonAsync<PageDto<AssetDto>>($"/samples/{sample.Id}/assets"))!.Items.Select(a => a.Id).ToList();
        var again = (await client.GetFromJsonAsync<PageDto<AssetDto>>($"/samples/{sample.Id}/assets"))!.Items.Select(a => a.Id).ToList();
        Assert.Equal(first, again);
        Assert.Equal(5, first.Distinct().Count());
    }

    [Fact]
    public async Task Bad_sample_requests_are_refused_with_a_reason()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();

        async Task<HttpStatusCode> PostAsync(CreateSampleRequest request) => (await client.PostAsJsonAsync("/samples", request)).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateSampleRequest(" ", "fixtures")));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateSampleRequest("a", "nowhere")));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateSampleRequest("a", "fixtures", MediaType: "hologram")));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateSampleRequest("a", "fixtures", RandomCount: 0)));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateSampleRequest("a", "fixtures", "not scanned")));
        Assert.Equal(HttpStatusCode.Created, await PostAsync(new CreateSampleRequest("a", "fixtures")));
        Assert.Equal(HttpStatusCode.Conflict, await PostAsync(new CreateSampleRequest("a", "fixtures")));
        // A refused sample leaves nothing behind.
        Assert.Single((await client.GetFromJsonAsync<List<SampleDto>>("/samples"))!);

        var id = (await client.GetFromJsonAsync<List<SampleDto>>("/samples"))!.Single().Id;
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/samples/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/samples/{id}/assets")).StatusCode);
    }
}
