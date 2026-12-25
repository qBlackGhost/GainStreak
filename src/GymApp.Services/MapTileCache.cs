using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GymApp.Services;

/// <summary>
/// Map tiles kept on disk, as the OpenStreetMap tile policy asks: a tile is used again for as long as the server's cache
/// headers say and at least <see cref="MinFreshness"/>, then asked again with its ETag; a stale one still shows when the
/// server can't be reached. Each provider (URL template) has its own folder, so a new one never shows the old one's
/// tiles. The least recently shown tiles go when the folders pass the size limit. Only tiles the map asks for are fetched.
/// The folder is a cache: the system may empty it at any time.
/// </summary>
public sealed class MapTileCache(string directory, HttpClient http, long maxBytes = MapTileCache.DefaultMaxBytes,
    Func<DateTime>? utcNow = null, Action<int>? refused = null)
{
    public const long DefaultMaxBytes = 50 * 1024 * 1024;
    public static readonly TimeSpan MinFreshness = TimeSpan.FromDays(7);
    private const string Extension = ".tile";

    private readonly Func<DateTime> _now = utcNow ?? DefaultClock;
    private static DateTime DefaultClock() => DateTime.UtcNow;   // real time: tile ages are not the app's day
    private readonly object _sizeLock = new();
    private long _size = -1;   // -1: not counted yet
    private int _refusals;

    /// <summary>This many refused tiles in one run of the app count as a block: one screen of map asks for more, and a
    /// single "slow down" doesn't.</summary>
    public const int RefusalsToReport = 3;

    public async Task<byte[]> GetAsync(MapTileSettings provider, int z, int x, int y, CancellationToken ct = default)
    {
        var path = PathOf(provider, z, x, y);
        var cached = Read(path);
        if (cached is not null && cached.FreshUntil > _now())
        {
            Touch(path);
            return cached.Bytes;
        }
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, provider.TileUrl(z, x, y));
            if (cached?.ETag is { } tag && EntityTagHeaderValue.TryParse(tag, out var parsed)) request.Headers.IfNoneMatch.Add(parsed);
            if (cached?.LastModified is { } modified) request.Headers.IfModifiedSince = modified;
            using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotModified && cached is not null)
            {
                Write(path, cached with { FreshUntil = FreshUntil(response) });
                return cached.Bytes;
            }
            // 403 and 418 are how a tile server blocks an app, 429 how it limits one. Reported once, on the third
            if ((int)response.StatusCode is 403 or 418 or 429 && Interlocked.Increment(ref _refusals) == RefusalsToReport)
                refused?.Invoke((int)response.StatusCode);
            response.EnsureSuccessStatusCode();
            var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            if (bytes.Length == 0 || response.Content.Headers.ContentType?.MediaType?.StartsWith("text/", StringComparison.Ordinal) == true)
                throw new HttpRequestException("The tile server didn't send a picture.");
            Write(path, new Tile(FreshUntil(response), response.Headers.ETag?.ToString(), response.Content.Headers.LastModified, bytes));
            return bytes;
        }
        catch (Exception e) when (cached is not null && e is HttpRequestException or IOException or OperationCanceledException or WebException
            && !ct.IsCancellationRequested)
        {
            return cached.Bytes;
        }
    }

    private DateTime FreshUntil(HttpResponseMessage response)
    {
        var lifetime = response.Headers.CacheControl?.MaxAge
            ?? (response.Content.Headers.Expires is { } expires ? expires - (response.Headers.Date ?? _now()) : TimeSpan.Zero);
        if (lifetime < MinFreshness) lifetime = MinFreshness;
        if (lifetime > TimeSpan.FromDays(365)) lifetime = TimeSpan.FromDays(365);
        return _now() + lifetime;
    }

    private string PathOf(MapTileSettings provider, int z, int x, int y)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(provider.UrlTemplate)))[..16];
        return Path.Combine(directory, key, z.ToString(CultureInfo.InvariantCulture), x.ToString(CultureInfo.InvariantCulture),
            y.ToString(CultureInfo.InvariantCulture) + Extension);
    }

    private sealed record Tile(DateTime FreshUntil, string? ETag, DateTimeOffset? LastModified, byte[] Bytes);

    // A file is three text lines (fresh until, ETag, Last-Modified) and then the picture
    private static Tile? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var data = File.ReadAllBytes(path);
            var lines = new string[3];
            var start = 0;
            for (var i = 0; i < lines.Length; i++)
            {
                var end = Array.IndexOf(data, (byte)'\n', start);
                if (end < 0) return null;
                lines[i] = Encoding.UTF8.GetString(data, start, end - start);
                start = end + 1;
            }
            if (!long.TryParse(lines[0], CultureInfo.InvariantCulture, out var ticks) || start == data.Length) return null;
            DateTimeOffset? modified = DateTimeOffset.TryParse(lines[2], CultureInfo.InvariantCulture, DateTimeStyles.None, out var m) ? m : null;
            return new Tile(new DateTime(ticks, DateTimeKind.Utc), lines[1].Length > 0 ? lines[1] : null, modified, data[start..]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    private void Write(string path, Tile tile)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var header = Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture,
                $"{tile.FreshUntil.Ticks}\n{tile.ETag}\n{tile.LastModified?.ToString("R", CultureInfo.InvariantCulture)}\n"));
            var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            using (var file = File.Create(temporary))
            {
                file.Write(header);
                file.Write(tile.Bytes);
            }
            lock (_sizeLock)
            {
                var old = File.Exists(path) ? new FileInfo(path).Length : 0;
                File.Move(temporary, path, overwrite: true);
                File.SetLastWriteTimeUtc(path, _now());
                if (_size < 0) _size = Files().Sum(f => f.Length);
                else _size += header.Length + tile.Bytes.Length - old;
                if (_size > maxBytes) Trim();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // the map works without the cache
    }

    // The last write time is when the tile was last shown: what Trim goes by
    private void Touch(string path)
    {
        try { File.SetLastWriteTimeUtc(path, _now()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private FileInfo[] Files() => new DirectoryInfo(directory).GetFiles("*", SearchOption.AllDirectories);

    // Down to 80% of the limit, so it isn't counted again for every new tile. Called under the lock
    private void Trim()
    {
        var files = Files().OrderBy(f => f.LastWriteTimeUtc).ToList();
        _size = files.Sum(f => f.Length);
        foreach (var file in files)
        {
            if (_size <= maxBytes / 5 * 4) break;
            var length = file.Length;
            file.Delete();
            _size -= length;
        }
    }
}
