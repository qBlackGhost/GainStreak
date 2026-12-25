using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BruTile;
using BruTile.Predefined;
using BruTile.Web;
using GymApp.Services;
using Mapsui.Tiling.Fetcher;
using Mapsui.Tiling.Layers;

namespace GymApp.App;

/// <summary>The map's tile layer (0.29.0): Mapsui's own keeps tiles only in memory, and its default also asks for three
/// zoom levels nobody is looking at. This one reads through <see cref="MapTileCache"/> and asks only for what is on screen.</summary>
public static class MapTileLayer
{
    public static TileLayer Create(MapTileSettings provider, MapTileCache cache) =>
        new(new CachedTileSource(provider, cache), dataFetchStrategy: new MinimalDataFetchStrategy()) { Name = "Tiles" };

    private sealed class CachedTileSource(MapTileSettings provider, MapTileCache cache) : HttpTileSource(
        new GlobalSphericalMercator(), provider.UrlTemplate, name: "Tiles",
        attribution: new BruTile.Attribution(provider.Attribution, provider.AttributionUrl))
    {
        public override async Task<byte[]?> GetTileAsync(HttpClient httpClient, TileInfo tileInfo,
            CancellationToken? cancellationToken = null) =>
            await cache.GetAsync(provider, tileInfo.Index.Level, tileInfo.Index.Col, tileInfo.Index.Row,
                cancellationToken ?? CancellationToken.None);
    }
}
