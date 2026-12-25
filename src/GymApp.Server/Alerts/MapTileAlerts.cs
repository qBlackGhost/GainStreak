using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GymApp.Server.Feedback;

namespace GymApp.Server.Alerts;

/// <summary>
/// Tells the developer on Discord (the feedback webhook) that the map tile server is refusing the app (0.29.0). Nothing
/// is stored: at most one post per <see cref="Quiet"/> for each running server, so a host that restarts may post again
/// sooner. A post that fails is tried again by the next report. Without a webhook the report is only logged.
/// </summary>
public sealed class MapTileAlerts(IHttpClientFactory http, TimeProvider clock, ILogger<MapTileAlerts> log, Uri? webhook)
{
    public static readonly TimeSpan Quiet = TimeSpan.FromDays(1);

    private readonly object _lock = new();
    private DateTimeOffset? _last;

    /// <summary>Never throws. Every value is the server's own or already checked, never text from the app.</summary>
    public async Task ReportAsync(int status, string platform, string version, string provider)
    {
        var now = clock.GetUtcNow();
        lock (_lock)
        {
            if (_last is { } last && now < last + Quiet) return;
            _last = now;
        }
        log.LogWarning("Map tiles refused: {Status} from {Provider}, {Platform} app {Version}.", status, provider, platform, version);
        if (webhook is null) return;
        try
        {
            using var content = BuildMessage(status, platform, version, provider, now);
            using var response = await http.CreateClient(DiscordFeedbackForwarder.HttpClientName).PostAsync(webhook, content);
            if (response.IsSuccessStatusCode) return;
            log.LogWarning("Discord refused the map tile alert: {Status}.", (int)response.StatusCode);
        }
        catch (Exception e)
        {
            log.LogError(e, "Posting the map tile alert to Discord failed.");
        }
        lock (_lock) _last = null;
    }

    public static MultipartFormDataContent BuildMessage(int status, string platform, string version, string provider, DateTimeOffset at)
    {
        var payload = new
        {
            username = "GainStreak alerts",
            allowed_mentions = new { parse = Array.Empty<string>() },
            embeds = new[]
            {
                new
                {
                    title = "Map tiles refused",
                    description = $"The tile server answered {status.ToString(CultureInfo.InvariantCulture)} to the app " +
                        $"({platform}, {version}). The server's provider setting is {provider}. If it goes on, set " +
                        "MapTiles__UrlTemplate to another provider and update the privacy policy and store answers.",
                    color = 0xFF6B5B,
                    timestamp = at.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
                }
            }
        };

        var json = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8);
        json.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return new MultipartFormDataContent { { json, "payload_json" } };
    }
}
