using System.Globalization;
using System.Text.Json;
using GymApp.Contracts;
using GymApp.Core;
using GymApp.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Server;

/// <summary>A line of <c>GymOverrides.json</c>, checked and ready to store.</summary>
public sealed record GymOverrideLine(GymOverrideKind Kind, OsmType OsmType, long OsmId, string? Name, string? Address,
    double? Latitude, double? Longitude, string? Note);

/// <summary>What <see cref="GymOverrides.SyncAsync"/> did.</summary>
public sealed record GymOverrideSyncResult(int Added, int Updated, int Removed, int Total);

/// <summary>
/// The gym override layer (0.28.0, backlog section 0b): reviewed corrections to the imported OpenStreetMap gyms. They're
/// written in the checked-in <c>GymOverrides.json</c> (read it to review a change), copied to
/// <see cref="ServerDbContext.GymOverrides"/> by the <c>gym-overrides</c> command, and applied by <c>GET /v1/gyms</c>
/// (<see cref="Apply"/>) on top of the import, so the weekly import never undoes them.
/// <para>The file:</para>
/// <code>
/// { "hide":   [ { "osm": "n13321949057", "note": "..." } ],
///   "rename": [ { "osm": "n6703100298", "name": "BeFit VOX", "address": "...", "note": "..." } ],
///   "add":    [ { "id": -1, "name": "Gym One 2", "address": "...", "lat": 45.72862, "lon": 21.23306, "note": "..." } ] }
/// </code>
/// <para><c>osm</c> is the OSM element as the reviews write it (n, w or r and the id). An added gym's <c>id</c> is negative,
/// unique, and never changes or gets reused once shipped: phones store it as the gym's id (as type Node) and past
/// workouts point to it.</para>
/// </summary>
public static class GymOverrides
{
    /// <summary>The file's name, next to the server's dll.</summary>
    public const string FileName = "GymOverrides.json";

    /// <summary>An added gym this close to an OpenStreetMap gym is reported: OSM has probably caught up.</summary>
    public const double CaughtUpMeters = 50;

    /// <summary>The file's lines, checked. Throws <see cref="FormatException"/> naming the first bad line; a bad file
    /// changes nothing.</summary>
    public static IReadOnlyList<GymOverrideLine> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new FormatException("The file must be one JSON object.");
        foreach (var p in root.EnumerateObject())
            if (p.Name is not ("hide" or "rename" or "add"))
                throw new FormatException($"Unknown section \"{p.Name}\": use hide, rename and add.");

        var lines = new List<GymOverrideLine>();
        foreach (var (i, e) in Items(root, "hide"))
        {
            var (type, id) = Osm(e, $"hide[{i}]");
            lines.Add(new(GymOverrideKind.Hide, type, id, null, null, null, null, Note(e, $"hide[{i}]")));
        }
        foreach (var (i, e) in Items(root, "rename"))
        {
            var at = $"rename[{i}]";
            var (type, id) = Osm(e, at);
            lines.Add(new(GymOverrideKind.Rename, type, id, Name(e, at), Text(e, "address", OsmGym.MaxAddressLength, at),
                null, null, Note(e, at)));
        }
        foreach (var (i, e) in Items(root, "add"))
        {
            var at = $"add[{i}]";
            if (!e.TryGetProperty("id", out var idEl) || !idEl.TryGetInt64(out var id) || id >= 0)
                throw new FormatException($"{at}: \"id\" must be a negative whole number.");
            var lat = Number(e, "lat", at);
            var lon = Number(e, "lon", at);
            if (lat is < -90 or > 90 || lon is < -180 or > 180) throw new FormatException($"{at}: lat or lon is off the map.");
            lines.Add(new(GymOverrideKind.Add, OsmType.Node, id, Name(e, at), Text(e, "address", OsmGym.MaxAddressLength, at),
                lat, lon, Note(e, at)));
        }

        var twice = lines.GroupBy(l => (l.OsmType, l.OsmId)).FirstOrDefault(g => g.Count() > 1);
        if (twice is not null)
            throw new FormatException($"{Key(twice.Key.OsmType, twice.Key.OsmId)} is in the file more than once.");
        return lines;
    }

    /// <summary>Makes the table match the file in one transaction: new lines added, changed ones updated, the rest removed.</summary>
    public static async Task<GymOverrideSyncResult> SyncAsync(ServerDbContext db, IReadOnlyList<GymOverrideLine> lines, DateTime now)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var stored = await db.GymOverrides.ToDictionaryAsync(o => (o.OsmType, o.OsmId));
        int added = 0, updated = 0;
        foreach (var l in lines)
        {
            if (!stored.Remove((l.OsmType, l.OsmId), out var row))
            {
                row = new GymOverride { OsmType = l.OsmType, OsmId = l.OsmId, UpdatedAt = now };
                db.GymOverrides.Add(row);
                added++;
            }
            else if (row.Kind != l.Kind || row.Name != l.Name || row.Address != l.Address || row.Latitude != l.Latitude
                     || row.Longitude != l.Longitude || row.Note != l.Note)
            {
                row.UpdatedAt = now;
                updated++;
            }
            (row.Kind, row.Name, row.Address, row.Latitude, row.Longitude, row.Note) =
                (l.Kind, l.Name, l.Address, l.Latitude, l.Longitude, l.Note);
        }
        db.GymOverrides.RemoveRange(stored.Values);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new(added, updated, stored.Count, lines.Count);
    }

    /// <summary>The gyms the app gets: the imported ones with hidden gyms left out and renames applied, then the added gyms
    /// inside the box when <paramref name="includeAdded"/> (only for a box the server has data for).</summary>
    public static List<ServerGym> Apply(IEnumerable<ServerGym> imported, IReadOnlyList<GymOverride> overrides,
        double south, double west, double north, double east, bool includeAdded = true)
    {
        var byKey = overrides.Where(o => o.Kind != GymOverrideKind.Add).ToDictionary(o => (o.OsmType, o.OsmId));
        var result = new List<ServerGym>();
        foreach (var g in imported)
        {
            if (!byKey.TryGetValue((g.OsmType, g.OsmId), out var o)) result.Add(g);
            else if (o.Kind == GymOverrideKind.Rename)
                result.Add(g with { Name = o.Name ?? g.Name, Address = o.Address ?? g.Address });
        }
        if (!includeAdded) return result;
        result.AddRange(overrides
            .Where(o => o.Kind == GymOverrideKind.Add && o.Latitude is { } lat && o.Longitude is { } lon
                        && lat >= south && lat <= north && lon >= west && lon <= east)
            .OrderByDescending(o => o.OsmId)
            .Select(o => new ServerGym(o.OsmType, o.OsmId, o.Name ?? "", o.Address, o.Latitude!.Value, o.Longitude!.Value)));
        return result;
    }

    /// <summary>Lines that may no longer be needed because OpenStreetMap caught up: a hidden or renamed gym gone from the
    /// data, a rename whose OSM name now matches, an added gym with an OSM gym within <see cref="CaughtUpMeters"/>. For
    /// the developer to drop from the file; nothing is changed.</summary>
    public static async Task<IReadOnlyList<string>> FindStaleAsync(ServerDbContext db)
    {
        var overrides = await db.GymOverrides.AsNoTracking().OrderBy(o => o.Kind).ThenBy(o => o.OsmId).ToListAsync();
        var result = new List<string>();
        foreach (var o in overrides)
        {
            var key = Key(o.OsmType, o.OsmId);
            if (o.Kind == GymOverrideKind.Add)
            {
                if (o.Latitude is not { } lat || o.Longitude is not { } lon) continue;
                const double d = 0.001;   // about 110 m of latitude, a little less of longitude here: wider than 50 m
                var near = await db.OsmGyms.AsNoTracking()
                    .Where(g => g.IsActive && g.Latitude >= lat - d && g.Latitude <= lat + d
                                && g.Longitude >= lon - 2 * d && g.Longitude <= lon + 2 * d)
                    .ToListAsync();
                var closest = near
                    .Select(g => (Gym: g, Meters: GymProximity.DistanceMeters(lat, lon, g.Latitude, g.Longitude)))
                    .Where(x => x.Meters <= CaughtUpMeters)
                    .OrderBy(x => x.Meters)
                    .FirstOrDefault();
                if (closest.Gym is { } g)
                    result.Add($"add {key} \"{o.Name}\": OpenStreetMap has \"{g.Name}\" ({Key(g.OsmType, g.OsmId)}) " +
                               $"{closest.Meters.ToString("0", CultureInfo.InvariantCulture)} m away.");
                continue;
            }

            var gym = await db.OsmGyms.AsNoTracking().FirstOrDefaultAsync(g => g.OsmType == o.OsmType && g.OsmId == o.OsmId);
            var kind = o.Kind == GymOverrideKind.Hide ? "hide" : "rename";
            if (gym is not { IsActive: true })
                result.Add($"{kind} {key}{(o.Name is null ? "" : $" \"{o.Name}\"")}: the gym is gone from OpenStreetMap's data.");
            else if (o.Kind == GymOverrideKind.Rename && string.Equals(gym.Name.Trim(), o.Name?.Trim(), StringComparison.OrdinalIgnoreCase))
                result.Add($"rename {key} \"{o.Name}\": OpenStreetMap has that name now.");
        }
        return result;
    }

    /// <summary>The OSM element as the reviews write it: n123, w123, r123 (an added gym: n-1).</summary>
    public static string Key(OsmType type, long id) => type switch
    {
        OsmType.Way => "w",
        OsmType.Relation => "r",
        _ => "n",
    } + id.ToString(CultureInfo.InvariantCulture);

    private static IEnumerable<(int, JsonElement)> Items(JsonElement root, string section)
    {
        if (!root.TryGetProperty(section, out var arr)) yield break;
        if (arr.ValueKind != JsonValueKind.Array) throw new FormatException($"\"{section}\" must be a list.");
        var i = 0;
        foreach (var e in arr.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) throw new FormatException($"{section}[{i}] must be an object.");
            yield return (i++, e);
        }
    }

    private static (OsmType, long) Osm(JsonElement e, string at)
    {
        var s = e.TryGetProperty("osm", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        OsmType? type = s.Length > 1 ? s[0] switch { 'n' => OsmType.Node, 'w' => OsmType.Way, 'r' => OsmType.Relation, _ => null } : null;
        if (type is null || !long.TryParse(s.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
            throw new FormatException($"{at}: \"osm\" must be an OpenStreetMap element like \"n123\", \"w123\" or \"r123\".");
        return (type.Value, id);
    }

    private static string Name(JsonElement e, string at) =>
        Text(e, "name", OsmGym.MaxNameLength, at) ?? throw new FormatException($"{at}: \"name\" is missing.");

    private static string? Note(JsonElement e, string at) => Text(e, "note", GymOverride.MaxNoteLength, at);

    private static string? Text(JsonElement e, string prop, int max, string at)
    {
        if (!e.TryGetProperty(prop, out var v) || v.ValueKind == JsonValueKind.Null) return null;
        if (v.ValueKind != JsonValueKind.String) throw new FormatException($"{at}: \"{prop}\" must be text.");
        var s = v.GetString()!.Trim();
        if (s.Length > max) throw new FormatException($"{at}: \"{prop}\" is longer than {max} characters.");
        return s.Length == 0 ? null : s;
    }

    private static double Number(JsonElement e, string prop, string at) =>
        e.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.GetDouble() is var d && double.IsFinite(d)
            ? d
            : throw new FormatException($"{at}: \"{prop}\" must be a number.");
}

/// <summary>
/// <c>gym-overrides [--file path] [--check]</c>: makes the server's override table match <c>GymOverrides.json</c> (next to
/// the dll, or <c>--file</c>), then lists the lines OpenStreetMap may have caught up with. <c>--check</c> only lists them.
/// Run it in production only with the developer's go-ahead, after reading the file's diff. Development applies the file
/// on start, after the migrations.
/// </summary>
public static class GymOverridesCommand
{
    public const string Name = "gym-overrides";

    public static bool IsCommand(string[] args) => args is [Name, ..];

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, GymOverrides.FileName);

    public static async Task<(bool Ok, string Message)> RunAsync(string[] args, ServerDbContext db, TimeProvider clock)
    {
        var file = DefaultPath;
        var checkOnly = false;
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i] == "--file" && i + 1 < args.Length) file = args[++i];
            else if (args[i] == "--check") checkOnly = true;
            else return (false, $"Usage: {Name} [--file path] [--check]");
        }

        var message = "";
        if (!checkOnly)
        {
            var (ok, applied) = await ApplyFileAsync(db, file, clock);
            if (!ok) return (false, applied);
            message = applied;
        }
        return (true, (message + "\n" + await StaleReportAsync(db)).Trim());
    }

    /// <summary>Reads, checks and applies the file. A missing or bad file changes nothing.</summary>
    public static async Task<(bool Ok, string Message)> ApplyFileAsync(ServerDbContext db, string file, TimeProvider clock)
    {
        if (!File.Exists(file)) return (false, $"No file at {file}; nothing was changed.");
        try
        {
            var lines = GymOverrides.Parse(await File.ReadAllTextAsync(file));
            var r = await GymOverrides.SyncAsync(db, lines, clock.GetUtcNow().UtcDateTime);
            return (true, $"Gym overrides: {r.Total} lines ({r.Added} added, {r.Updated} changed, {r.Removed} removed).");
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            return (false, $"{file} isn't usable, nothing was changed: {e.Message}");
        }
    }

    /// <summary>The lines OpenStreetMap may have caught up with, as text for the console.</summary>
    public static async Task<string> StaleReportAsync(ServerDbContext db)
    {
        var stale = await GymOverrides.FindStaleAsync(db);
        return stale.Count == 0
            ? "No override line is out of date."
            : $"Override lines OpenStreetMap may have caught up with (check them, then drop them from {GymOverrides.FileName}):\n"
              + string.Join("\n", stale.Select(s => "  - " + s));
    }
}
