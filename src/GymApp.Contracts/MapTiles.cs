namespace GymApp.Contracts;

/// <summary>Where the app's map gets its tiles (<c>GET /v1/map-tiles</c>, 0.29.0), so the provider can change without an
/// app update. All null when the server has nothing set: the app keeps its built-in OpenStreetMap address.</summary>
public sealed record MapTilesResponse(string? UrlTemplate, string? Attribution, string? AttributionUrl);

/// <summary>The tile server refused the app's map tiles (<c>POST /v1/map-tiles/blocked</c>, 0.29.0): its answer (403, 418
/// or 429) and "iOS" or "Android". The version comes in the usual header.</summary>
public sealed record MapTilesBlockedRequest(int Status, string Platform);
