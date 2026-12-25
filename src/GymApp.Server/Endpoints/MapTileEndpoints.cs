using GymApp.Contracts;
using GymApp.Server.Alerts;

namespace GymApp.Server.Endpoints;

/// <summary><c>POST /v1/map-tiles/blocked</c> passes a refusal on to <see cref="MapTileAlerts"/>. <c>GET /v1/map-tiles</c> (0.29.0): the tile provider the app's map uses, from the settings
/// <c>MapTiles:UrlTemplate</c>, <c>MapTiles:Attribution</c> and <c>MapTiles:AttributionUrl</c> (env
/// <c>MapTiles__UrlTemplate</c> and so on). Signed in, at the global read limit. The app checks the values itself and
/// keeps OpenStreetMap when the template isn't set or isn't an https address with {z}, {x} and {y}.</summary>
public static class MapTileEndpoints
{
    public static void MapMapTiles(this IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/map-tiles", (IConfiguration config) => Results.Ok(new MapTilesResponse(
            config["MapTiles:UrlTemplate"], config["MapTiles:Attribution"], config["MapTiles:AttributionUrl"])));
        app.MapPost("/v1/map-tiles/blocked", Blocked);
    }

    // Posted inside the request: a host that scales to zero may never run work left for later
    private static async Task<IResult> Blocked(MapTilesBlockedRequest request, HttpContext http, IConfiguration config,
        MapTileAlerts alerts)
    {
        if (request.Status is not (403 or 418 or 429)) return Problems.BadRequest("That isn't a refusal.");
        var platform = request.Platform is "iOS" or "Android" ? request.Platform : "other";
        var version = ClientVersions.Parse(http.Request.Headers[ClientVersions.Header])?.ToString() ?? "unknown version";
        var provider = Uri.TryCreate(config["MapTiles:UrlTemplate"], UriKind.Absolute, out var uri) ? uri.Host : "OpenStreetMap";
        await alerts.ReportAsync(request.Status, platform, version, provider);
        return Results.NoContent();
    }
}
