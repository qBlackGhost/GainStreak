using System.Net;
using System.Net.Http.Json;
using GymApp.Contracts;
using GymApp.Server.Alerts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GymApp.Server.Tests;

/// <summary>0.29.0: the server names the map's tile provider; with nothing set, every value is null.</summary>
public class MapTileEndpointTests(PostgresFixture postgres) : ServerTest(postgres)
{
    [Fact] public async Task WithNothingSet_EveryValueIsNull()
    {
        var me = await SignUpAsync("alice");
        var response = await me.Client.GetAsync("/v1/map-tiles");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new MapTilesResponse(null, null, null),
            await response.Content.ReadFromJsonAsync<MapTilesResponse>(ApiFormat.Json));
    }
}

public class MapTileSettingTests(PostgresFixture postgres) : ServerTest(postgres)
{
    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["MapTiles:UrlTemplate"] = "https://tiles.example.com/{z}/{x}/{y}.png",
        ["MapTiles:Attribution"] = "© Example",
    };

    [Fact] public async Task TheSettings_AreSentAsTheyAre_AndNeedSigningIn()
    {
        var me = await SignUpAsync("alice");

        Assert.Equal(new MapTilesResponse("https://tiles.example.com/{z}/{x}/{y}.png", "© Example", null),
            await me.Client.GetFromJsonAsync<MapTilesResponse>("/v1/map-tiles", ApiFormat.Json));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.GetAsync("/v1/map-tiles")).StatusCode);
    }
}

public class MapTileBlockedTests(PostgresFixture postgres) : ServerTest(postgres)
{
    private readonly Recorder _discord = new();

    protected override void ConfigureServices(IServiceCollection services) =>
        services.AddSingleton(sp => new MapTileAlerts(_discord, Clock, NullLogger<MapTileAlerts>.Instance,
            new Uri("https://discord.com/api/webhooks/1/secret")));

    private static async Task<HttpStatusCode> ReportAsync(HttpClient client, int status, string platform = "iOS") =>
        (await client.PostAsJsonAsync("/v1/map-tiles/blocked", new MapTilesBlockedRequest(status, platform), ApiFormat.Json)).StatusCode;

    [Fact] public async Task ABlock_IsPostedOnceADay_WithoutTheAppsOwnText()
    {
        var me = await SignUpAsync("alice");

        Assert.Equal(HttpStatusCode.NoContent, await ReportAsync(me.Client, 403, "@everyone"));
        Assert.Equal(HttpStatusCode.NoContent, await ReportAsync(me.Client, 429));

        var post = Assert.Single(_discord.Posts);
        Assert.Contains("403", post);
        Assert.Contains("OpenStreetMap", post);
        Assert.DoesNotContain("@everyone", post);
        Assert.DoesNotContain("alice", post);

        Clock.Fixed = Clock.GetUtcNow() + MapTileAlerts.Quiet;
        await ReportAsync(me.Client, 429);
        Assert.Equal(2, _discord.Posts.Count);
    }

    [Fact] public async Task AFailedPost_IsTriedAgain_AndOtherRequestsAreRefused()
    {
        var me = await SignUpAsync("alice");
        _discord.Status = HttpStatusCode.InternalServerError;
        await ReportAsync(me.Client, 403);
        await ReportAsync(me.Client, 403);

        Assert.Equal(2, _discord.Posts.Count);
        Assert.Equal(HttpStatusCode.BadRequest, await ReportAsync(me.Client, 500));
        Assert.Equal(HttpStatusCode.Unauthorized, await ReportAsync(Client, 403));
    }

    private sealed class Recorder : HttpMessageHandler, IHttpClientFactory
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.NoContent;
        public List<string> Posts { get; } = new();

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Posts.Add(await request.Content!.ReadAsStringAsync(ct));
            return new HttpResponseMessage(Status);
        }
    }
}

