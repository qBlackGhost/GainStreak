using System.Net;
using System.Net.Http.Json;
using GymApp.Contracts;
using GymApp.Core;
using GymApp.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Server.Tests;

/// <summary>0.28.0: the gym override layer (hide, rename, add) on top of the OSM import.</summary>
public class GymOverrideTests : ServerTest
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
    private static readonly GeoBox Romania = new(43.61, 20.24, 48.27, 30.28);
    private const string Timisoara = "south=45.68&west=21.10&north=45.84&east=21.36";

    public GymOverrideTests(PostgresFixture postgres) : base(postgres) => Clock.Fixed = new DateTimeOffset(Now);

    private static FetchedGym Gym(long id, string name, double lat, double lon, string? address = null) =>
        new(OsmElementType.Node, id, name, address, lat, lon);

    // A yoga studio (hidden), a renamed World Class and a gym left as it is
    private static readonly FetchedGym[] TimisoaraGyms =
    [
        Gym(1, "YogaShala", 45.75, 21.22),
        Gym(2, "World Class", 45.77, 21.20, "Calea Torontalului 69"),
        Gym(3, "Gym One 3", 45.74, 21.24),
    ];

    private const string File = """
        // comments are fine
        {
          "hide":   [ { "osm": "n1", "note": "yoga" } ],
          "rename": [ { "osm": "n2", "name": "BeFit VOX" } ],
          "add":    [ { "id": -1, "name": "Gym One 2", "address": "Strada Mureș 116A", "lat": 45.72862, "lon": 21.23306 },
                      { "id": -2, "name": "Far away", "lat": 44.43, "lon": 26.10 } ]
        }
        """;

    private async Task ImportAsync(params FetchedGym[] gyms)
    {
        await using var db = Db();
        await GymImport.ApplyAsync(db, "romania", gyms, Romania, Now.AddDays(-1), Now);
    }

    private async Task<GymOverrideSyncResult> SyncAsync(string json)
    {
        await using var db = Db();
        return await GymOverrides.SyncAsync(db, GymOverrides.Parse(json), Now);
    }

    private static async Task<GymBoxResponse> GetAsync(HttpClient client, string box)
    {
        var response = await client.GetAsync($"/v1/gyms?{box}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<GymBoxResponse>(ApiFormat.Json))!;
    }

    [Fact] public async Task TheBox_HidesRenamesAndAdds()
    {
        await ImportAsync(TimisoaraGyms);
        await SyncAsync(File);
        var me = await SignUpAsync("alice");

        var r = await GetAsync(me.Client, Timisoara);
        Assert.True(r.Covered);
        Assert.Equal(
            [(OsmType.Node, 2L, "BeFit VOX", "Calea Torontalului 69"), (OsmType.Node, 3L, "Gym One 3", null),
             (OsmType.Node, -1L, "Gym One 2", "Strada Mureș 116A")],
            r.Gyms.Select(g => (g.OsmType, g.OsmId, g.Name, g.Address)));
        Assert.Equal((45.72862, 21.23306), (r.Gyms[2].Latitude, r.Gyms[2].Longitude));
    }

    // The app takes any non-empty answer as the city's whole list: added gyms alone, in a box the server has no data for,
    // would turn off every other gym instead of letting the app ask Overpass
    [Fact] public async Task InABoxWithNoData_AddedGymsAreLeftOut_SoTheAppAsksOverpass()
    {
        await SyncAsync(File);   // overrides, but no import at all
        var me = await SignUpAsync("alice");
        var r = await GetAsync(me.Client, Timisoara);
        Assert.False(r.Covered);
        Assert.Empty(r.Gyms);
    }

    [Fact] public async Task TheLayer_SurvivesTheNextImport()
    {
        await ImportAsync(TimisoaraGyms);
        await SyncAsync(File);
        await ImportAsync(TimisoaraGyms);   // the weekly import rewrites the OSM rows
        var me = await SignUpAsync("alice");

        var names = (await GetAsync(me.Client, Timisoara)).Gyms.Select(g => g.Name).ToList();
        Assert.Equal(["BeFit VOX", "Gym One 3", "Gym One 2"], names);
    }

    [Fact] public async Task ARenameWithAnAddress_ReplacesOsmsAddress_AndWithoutOne_KeepsIt()
    {
        await ImportAsync(TimisoaraGyms);
        await SyncAsync("""{ "rename": [ { "osm": "n2", "name": "BeFit VOX", "address": "Calea Torontalului 69A" } ] }""");
        var me = await SignUpAsync("alice");
        Assert.Contains((await GetAsync(me.Client, Timisoara)).Gyms,
            g => g is { OsmId: 2, Name: "BeFit VOX", Address: "Calea Torontalului 69A" });
    }

    [Fact] public async Task Syncing_MakesTheTableMatchTheFile()
    {
        var first = await SyncAsync(File);
        Assert.Equal(new GymOverrideSyncResult(4, 0, 0, 4), first);
        Assert.Equal(new GymOverrideSyncResult(0, 0, 0, 4), await SyncAsync(File));   // nothing changed

        var second = await SyncAsync("""
            { "rename": [ { "osm": "n2", "name": "BeFit Vox" } ],
              "add": [ { "id": -1, "name": "Gym One 2", "address": "Strada Mureș 116A", "lat": 45.72862, "lon": 21.23306 } ] }
            """);
        Assert.Equal(new GymOverrideSyncResult(0, 1, 2, 2), second);   // n2 renamed again; n1 and -2 removed

        await using var db = Db();
        Assert.Equal([(OsmType.Node, -1L, GymOverrideKind.Add), (OsmType.Node, 2L, GymOverrideKind.Rename)],
            (await db.GymOverrides.OrderBy(o => o.OsmId).ToListAsync()).Select(o => (o.OsmType, o.OsmId, o.Kind)));
    }

    [Theory]
    [InlineData("""{ "hide": [ { "osm": "x1" } ] }""", "osm")]
    [InlineData("""{ "hide": [ { "osm": "n-1" } ] }""", "osm")]
    [InlineData("""{ "rename": [ { "osm": "n1" } ] }""", "name")]
    [InlineData("""{ "add": [ { "id": 5, "name": "A", "lat": 45, "lon": 21 } ] }""", "negative")]
    [InlineData("""{ "add": [ { "id": -1, "name": "A", "lat": 95, "lon": 21 } ] }""", "off the map")]
    [InlineData("""{ "add": [ { "id": -1, "name": "A", "lon": 21 } ] }""", "lat")]
    [InlineData("""{ "hide": [ { "osm": "n1" } ], "rename": [ { "osm": "n1", "name": "A" } ] }""", "more than once")]
    [InlineData("""{ "remove": [] }""", "Unknown section")]
    public void ABadFile_IsRefused_NamingTheLine(string json, string says) =>
        Assert.Contains(says, Assert.Throws<FormatException>(() => GymOverrides.Parse(json)).Message);

    [Fact] public async Task ABadFile_ChangesNothing()
    {
        await SyncAsync(File);
        var path = Path.GetTempFileName();
        try
        {
            await System.IO.File.WriteAllTextAsync(path, """{ "hide": [ { "osm": "oops" } ] }""");
            await using var db = Db();
            var (ok, message) = await GymOverridesCommand.ApplyFileAsync(db, path, Clock);
            Assert.False(ok);
            Assert.Contains("nothing was changed", message);
            Assert.Equal(4, await db.GymOverrides.CountAsync());
        }
        finally { System.IO.File.Delete(path); }
    }

    [Fact] public async Task TheReport_NamesLinesOpenStreetMapCaughtUpWith()
    {
        await ImportAsync(
            Gym(2, "BeFit VOX", 45.77, 21.20),              // OSM has the new name now
            Gym(3, "Gym One 3", 45.74, 21.24),
            Gym(4, "Gym One 2", 45.72880, 21.23320));       // about 23 m from the added gym
        await SyncAsync(File);                              // n1 (hidden) isn't in the import: it's gone

        await using var db = Db();
        var stale = await GymOverrides.FindStaleAsync(db);
        Assert.Equal(3, stale.Count);
        Assert.Contains(stale, s => s.StartsWith("hide n1") && s.Contains("gone"));
        Assert.Contains(stale, s => s.StartsWith("rename n2") && s.Contains("has that name"));
        Assert.Contains(stale, s => s.StartsWith("add n-1") && s.Contains("n4") && s.Contains("m away"));

        var report = await GymOverridesCommand.StaleReportAsync(db);
        Assert.Contains("may have caught up", report);
    }

    [Fact] public async Task WithNothingCaughtUp_TheReportSaysSo()
    {
        await ImportAsync(TimisoaraGyms);
        await SyncAsync(File);
        await using var db = Db();
        Assert.Empty(await GymOverrides.FindStaleAsync(db));
        Assert.Equal("No override line is out of date.", await GymOverridesCommand.StaleReportAsync(db));
    }

    [Fact] public void TheCheckedInFile_IsUsable_AndItsAddedIdsAreNegativeAndUnique()
    {
        var path = Path.Combine(AppContext.BaseDirectory, GymOverrides.FileName);
        var lines = GymOverrides.Parse(System.IO.File.ReadAllText(path));
        Assert.NotEmpty(lines);
        var added = lines.Where(l => l.Kind == GymOverrideKind.Add).ToList();
        Assert.All(added, l => Assert.True(l.OsmId < 0));
        Assert.Equal(added.Count, added.Select(l => l.OsmId).Distinct().Count());
        // "Next free id" in the header stays ahead of every id used
        var header = System.IO.File.ReadLines(path).First(l => l.Contains("Next free id"));
        var next = long.Parse(header[(header.LastIndexOf(':') + 1)..].Trim());
        Assert.True(added.All(l => l.OsmId > next), $"Next free id {next} is already used.");
    }
}
