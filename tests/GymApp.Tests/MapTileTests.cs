using System.Net;
using System.Net.Http.Headers;
using GymApp.Client;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>0.29.0: the map's tile provider from the server, and the tiles kept on disk.</summary>
public sealed class MapTileTests : IDisposable
{
    private const string Other = "https://tiles.example.com/{z}/{x}/{y}.png?key=abc";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"gymapp-tiles-{Guid.NewGuid():N}");
    private DateTime _now = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static HttpResponseMessage Picture(byte value = 1, TimeSpan? maxAge = null, int length = 100)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Enumerable.Repeat(value, length).ToArray())
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        response.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
        if (maxAge is { } age) response.Headers.CacheControl = new CacheControlHeaderValue { MaxAge = age };
        return response;
    }

    private MapTileCache Cache(FakeHttpHandler http, long maxBytes = MapTileCache.DefaultMaxBytes) =>
        new(_folder, new HttpClient(http), maxBytes, () => _now);

    private static FakeHttpHandler Answers(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new((request, _) => Task.FromResult(respond(request)));

    [Fact] public async Task ATile_IsAskedOnce_AndReadFromDiskByTheNextRun()
    {
        var http = Answers(_ => Picture());
        await Cache(http).GetAsync(MapTileSettings.Default, 14, 1, 2);
        _now += TimeSpan.FromDays(6.9);   // no cache headers: seven days
        var bytes = await Cache(http).GetAsync(MapTileSettings.Default, 14, 1, 2);

        Assert.Equal(100, bytes.Length);
        Assert.Equal("https://tile.openstreetmap.org/14/1/2.png", Assert.Single(http.Requests).RequestUri!.ToString());
    }

    [Fact] public async Task ALongerLifetimeFromTheServer_IsHonoured()
    {
        var http = Answers(_ => Picture(maxAge: TimeSpan.FromDays(30)));
        await Cache(http).GetAsync(MapTileSettings.Default, 14, 1, 2);
        _now += TimeSpan.FromDays(29);
        await Cache(http).GetAsync(MapTileSettings.Default, 14, 1, 2);

        Assert.Single(http.Requests);
    }

    [Fact] public async Task AStaleTile_IsAskedWithItsETag_AndKeptOn304()
    {
        var http = Answers(r => r.Headers.IfNoneMatch.Count == 0 ? Picture(7) : new HttpResponseMessage(HttpStatusCode.NotModified));
        await Cache(http).GetAsync(MapTileSettings.Default, 14, 1, 2);
        _now += TimeSpan.FromDays(8);
        var again = await Cache(http).GetAsync(MapTileSettings.Default, 14, 1, 2);
        await Cache(http).GetAsync(MapTileSettings.Default, 14, 1, 2);   // fresh again

        Assert.Equal(7, again[0]);
        Assert.Equal(2, http.Requests.Count);
        Assert.Equal("\"v1\"", http.Requests[1].Headers.IfNoneMatch.ToString());
    }

    [Fact] public async Task Offline_AStaleTileStillShows_AndAMissingOneFails()
    {
        await Cache(Answers(_ => Picture(7))).GetAsync(MapTileSettings.Default, 14, 1, 2);
        _now += TimeSpan.FromDays(100);
        var offline = Cache(FakeHttpHandler.Throws(new HttpRequestException("offline")));

        Assert.Equal(7, (await offline.GetAsync(MapTileSettings.Default, 14, 1, 2))[0]);
        await Assert.ThrowsAsync<HttpRequestException>(() => offline.GetAsync(MapTileSettings.Default, 14, 1, 3));
    }

    [Fact] public async Task AnotherProvider_NeverGetsTheFirstOnesTiles()
    {
        var http = Answers(r => Picture((byte)(r.RequestUri!.Host == "tiles.example.com" ? 2 : 1)));
        var other = MapTileSettings.From(Other, "© Example", null);
        await Cache(http).GetAsync(MapTileSettings.Default, 14, 1, 2);

        Assert.Equal(2, (await Cache(http).GetAsync(other, 14, 1, 2))[0]);
        Assert.Equal("https://tiles.example.com/14/1/2.png?key=abc", http.Requests[1].RequestUri!.ToString());
    }

    [Fact] public async Task OverTheLimit_TheLeastRecentlyShownTilesGo()
    {
        var http = Answers(_ => Picture(length: 1000));
        var cache = Cache(http, maxBytes: 5000);
        for (var x = 0; x < 4; x++)
        {
            await cache.GetAsync(MapTileSettings.Default, 14, x, 0);
            _now += TimeSpan.FromMinutes(1);
        }
        await cache.GetAsync(MapTileSettings.Default, 14, 0, 0);   // shown again: now the newest but one
        _now += TimeSpan.FromMinutes(1);
        await cache.GetAsync(MapTileSettings.Default, 14, 4, 0);   // five tiles are over the limit

        Assert.True(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) <= 5000);
        http.Requests.Clear();
        await cache.GetAsync(MapTileSettings.Default, 14, 0, 0);
        Assert.Empty(http.Requests);
        await cache.GetAsync(MapTileSettings.Default, 14, 1, 0);
        Assert.Single(http.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://tiles.example.com/{z}/{x}/{y}.png")]
    [InlineData("https://tiles.example.com/{z}/{x}.png")]
    [InlineData("https://{s}.example.com/{z}/{x}/{y}.png")]
    [InlineData("https://{x}.example.com/{z}/{y}.png")]
    [InlineData("https://user:secret@tiles.example.com/{z}/{x}/{y}.png")]
    [InlineData("tiles.example.com/{z}/{x}/{y}.png")]
    public void AnUnusableAddress_KeepsTheBuiltInProvider(string? template) =>
        Assert.Equal(MapTileSettings.Default, MapTileSettings.From(template, "© Someone", "https://example.com"));

    [Fact] public void AUsableAddress_IsTaken_WithItsCredit()
    {
        Assert.Equal(new MapTileSettings(Other, "© Example", "https://example.com/terms"),
            MapTileSettings.From($" {Other} ", " © Example ", "https://example.com/terms"));
        var bare = MapTileSettings.From(Other, null, "http://example.com");
        Assert.Equal(MapTileSettings.Default.Attribution, bare.Attribution);
        Assert.Equal(MapTileSettings.Default.AttributionUrl, bare.AttributionUrl);
    }

    private static RemoteMapTiles Remote(FakeHttpHandler http, TimeSpan? timeout = null) =>
        new(new SocialApiClient(new HttpClient(http) { BaseAddress = new Uri("http://social.test/") }, new MemoryTokenStore()), timeout);

    [Fact] public async Task TheServersProvider_IsAskedOnce()
    {
        var http = FakeHttpHandler.Json($$"""{"urlTemplate":"{{Other}}","attribution":"© Example","attributionUrl":null}""");
        var tiles = Remote(http);

        Assert.Equal(Other, (await tiles.GetAsync()).UrlTemplate);
        Assert.Equal(Other, (await tiles.GetAsync()).UrlTemplate);
        Assert.Equal("/v1/map-tiles", Assert.Single(http.Requests).RequestUri!.AbsolutePath);
    }

    [Theory]
    [InlineData("""{"urlTemplate":null,"attribution":null,"attributionUrl":null}""", HttpStatusCode.OK)]
    [InlineData("not json", HttpStatusCode.OK)]
    [InlineData("", HttpStatusCode.NotFound)]   // a server from before 0.29.0
    public async Task NothingFromTheServer_KeepsTheBuiltInProvider(string body, HttpStatusCode status) =>
        Assert.Equal(MapTileSettings.Default, await Remote(FakeHttpHandler.Json(body, status)).GetAsync());

    [Fact] public async Task AnUnreachableOrSlowServer_KeepsTheBuiltInProvider()
    {
        Assert.Equal(MapTileSettings.Default, await Remote(FakeHttpHandler.Throws(new HttpRequestException("offline"))).GetAsync());
        var slow = new FakeHttpHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage();
        });
        Assert.Equal(MapTileSettings.Default, await Remote(slow, TimeSpan.FromMilliseconds(100)).GetAsync());
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData((HttpStatusCode)418)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task RefusedTiles_AreReportedOnce_OnTheThird(HttpStatusCode status)
    {
        var reports = new List<int>();
        var cache = new MapTileCache(_folder, new HttpClient(Answers(_ => new HttpResponseMessage(status))), refused: reports.Add);
        for (var x = 0; x < 6; x++)
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => cache.GetAsync(MapTileSettings.Default, 14, x, 0));
            Assert.Equal(x < 2 ? 0 : 1, reports.Count);
        }
        Assert.Equal((int)status, reports[0]);
    }

    [Fact] public async Task OtherFailures_AreNoBlock()
    {
        var reports = new List<int>();
        var cache = new MapTileCache(_folder, new HttpClient(Answers(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError))),
            refused: reports.Add);
        for (var x = 0; x < 6; x++)
            await Assert.ThrowsAsync<HttpRequestException>(() => cache.GetAsync(MapTileSettings.Default, 14, x, 0));

        Assert.Empty(reports);
    }

    [Fact] public async Task TheReport_GoesToTheServer_AndAFailureStaysQuiet()
    {
        var http = FakeHttpHandler.Json("", HttpStatusCode.NoContent);
        await Remote(http).ReportBlockedAsync(403);
        await Remote(FakeHttpHandler.Throws(new HttpRequestException("offline"))).ReportBlockedAsync(403);

        Assert.Equal("/v1/map-tiles/blocked", Assert.Single(http.Requests).RequestUri!.AbsolutePath);
    }
}
