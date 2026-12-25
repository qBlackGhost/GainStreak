using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GymApp.Client;
using GymApp.Contracts;

namespace GymApp.Services;

/// <summary>The map's tile provider: an https address with {z}, {x} and {y}, and the credit shown on the map.</summary>
public sealed record MapTileSettings(string UrlTemplate, string Attribution, string AttributionUrl)
{
    public const int MaxUrlLength = 500, MaxAttributionLength = 200;

    public static MapTileSettings Default { get; } = new("https://tile.openstreetmap.org/{z}/{x}/{y}.png",
        "© OpenStreetMap contributors", "https://www.openstreetmap.org/copyright");

    /// <summary>The server's values, checked: <see cref="Default"/> unless the template is usable. A missing or unusable
    /// credit keeps the OpenStreetMap one, whose data nearly every provider draws.</summary>
    public static MapTileSettings From(string? urlTemplate, string? attribution, string? attributionUrl)
    {
        var template = urlTemplate?.Trim();
        if (!IsTemplate(template)) return Default;
        var text = attribution?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > MaxAttributionLength || text.Any(char.IsControl)) text = Default.Attribution;
        var link = attributionUrl?.Trim();
        if (!IsHttps(link)) link = Default.AttributionUrl;
        return new MapTileSettings(template!, text, link!);
    }

    public Uri TileUrl(int z, int x, int y) => new(Fill(UrlTemplate, z, x, y));

    private static string Fill(string template, int z, int x, int y) => template
        .Replace("{z}", z.ToString(System.Globalization.CultureInfo.InvariantCulture))
        .Replace("{x}", x.ToString(System.Globalization.CultureInfo.InvariantCulture))
        .Replace("{y}", y.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static bool IsTemplate(string? template)
    {
        if (template is null || template.Length > MaxUrlLength) return false;
        if (!template.Contains("{z}") || !template.Contains("{x}") || !template.Contains("{y}")) return false;
        var filled = Fill(template, 1, 2, 3);
        if (filled.Contains('{') || filled.Contains('}') || filled.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return false;
        // The placeholders belong in the path or query, never in the host
        return IsHttps(filled) && new Uri(filled).Host == new Uri(Fill(template, 4, 5, 6)).Host;
    }

    private static bool IsHttps(string? text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0
        && uri.UserInfo.Length == 0;
}

/// <summary>Which tile provider the map uses (0.29.0).</summary>
public interface IMapTiles
{
    Task<MapTileSettings> GetAsync(CancellationToken ct = default);

    /// <summary>The tile server refused the app (403, 418 or 429): tell the developer. Never throws.</summary>
    Task ReportBlockedAsync(int status);
}

/// <summary>The local mode has no server: always the built-in address.</summary>
public sealed class LocalMapTiles : IMapTiles
{
    public Task<MapTileSettings> GetAsync(CancellationToken ct = default) => Task.FromResult(MapTileSettings.Default);

    public Task ReportBlockedAsync(int status) => Task.CompletedTask;
}

/// <summary>The server's <c>GET /v1/map-tiles</c>. The built-in address when the server is unreachable, too old to have
/// it or slower than <paramref name="timeout"/>; then the next map asks again. An answer is kept until the app closes.</summary>
public sealed class RemoteMapTiles(SocialApiClient api, TimeSpan? timeout = null, string platform = "other") : IMapTiles
{
    private MapTileSettings? _answer;

    public async Task<MapTileSettings> GetAsync(CancellationToken ct = default)
    {
        if (_answer is { } known) return known;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(timeout ?? TimeSpan.FromSeconds(5));
            var r = await api.GetMapTilesAsync(limit.Token);
            if (!r.IsOk || r.Value is not { } v) return MapTileSettings.Default;
            return _answer = MapTileSettings.From(v.UrlTemplate, v.Attribution, v.AttributionUrl);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return MapTileSettings.Default;   // the map must draw whatever the server does
        }
    }

    public async Task ReportBlockedAsync(int status)
    {
        try { await api.ReportMapTilesBlockedAsync(new MapTilesBlockedRequest(status, platform)); }
        catch (Exception) { }   // only a notice: the map works on without it
    }
}
