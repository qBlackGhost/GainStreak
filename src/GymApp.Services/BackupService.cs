using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace GymApp.Services;

/// <summary>Why a backup file can't be restored, or <see cref="Ok"/>.</summary>
public enum BackupCheck
{
    Ok,
    /// <summary>Not a GainStreak backup, or damaged.</summary>
    NotABackup,
    /// <summary>Made by a newer GainStreak: its schema isn't one this app knows.</summary>
    Newer,
    /// <summary>From another account, and this one has workouts of its own.</summary>
    OtherAccount,
    /// <summary>A live workout or cardio timer is running: finish it first.</summary>
    WorkoutInProgress,
    /// <summary>A password-protected file, read without a password.</summary>
    PasswordNeeded,
    /// <summary>A password-protected file: the password is wrong, or the file is damaged or cut short.</summary>
    WrongPassword,
}

/// <summary>What the confirm step compares: workouts, sets and weigh-ins.</summary>
public sealed record BackupCounts(int Workouts, int Sets, int WeighIns);

/// <summary>A saved backup: the suggested file name, its size and what's in it.</summary>
public sealed record BackupWritten(string FileName, long Bytes, BackupCounts Counts, DateTime CreatedAtUtc);

/// <summary>A backup file read and checked against the signed-in account, before anything changes.</summary>
public sealed class BackupPreview
{
    public BackupCheck Check { get; init; }
    public string? Username { get; init; }
    public DateTime? CreatedAtUtc { get; init; }
    public string? AppVersion { get; init; }
    public BackupCounts Backup { get; init; } = new(0, 0, 0);
    public BackupCounts Phone { get; init; } = new(0, 0, 0);
    /// <summary>Workout days on the phone that the backup doesn't have: lost by restoring.</summary>
    public int PhoneWorkoutsNotInBackup { get; init; }
    internal JsonObject? Data { get; init; }
}

/// <summary>A finished restore.</summary>
public sealed record RestoreResult(int Workouts, DateTime CreatedAtUtc);

/// <summary>
/// Backup and restore (0.28.0, <c>docs/PHASE_28_BACKUP_RESTORE.md</c>): one account's local data as a
/// <c>.gainstreak</c> file (gzip-compressed JSON), and a restore that replaces the account's data with a file's.
/// <para>Rows are written per table with their columns by name, read from the EF model, so a newer app reads an older
/// backup (a missing column keeps its default). Built-in exercises, splits, split days and variants are seeded by
/// migrations, so their ids are the same everywhere and kept. Rows the account owns get new ids on restore and every
/// reference to them is mapped; cities and OSM gyms are matched by their OSM type and id, and added when missing.</para>
/// </summary>
public sealed class BackupService(IDbContextFactory<AppDbContext> dbFactory, string appVersion, ISocialSyncHooks? sync = null)
{
    public const string Format = "gainstreak-backup";
    public const int FormatVersion = 1;
    public const string Extension = ".gainstreak";

    /// <summary>One backed-up table: the account's rows, in insert order (a table only points to tables before it).</summary>
    internal sealed record Table(Type Type, Func<AppDbContext, int, bool, Task<List<object>>> Load);

    private static Table T<TE>(Func<AppDbContext, int, IQueryable<TE>> query) where TE : class =>
        new(typeof(TE), async (db, u, tracked) =>
            (await (tracked ? query(db, u) : query(db, u).AsNoTracking()).ToListAsync()).Cast<object>().ToList());

    /// <summary>The account's own rows, in insert order. Cities and OSM gyms that these point to travel with them
    /// (<see cref="ReferenceTypes"/>).</summary>
    internal static readonly Table[] Tables =
    [
        T((db, u) => db.Gyms.Where(g => g.OwnerUserId == u)),
        T((db, u) => db.Exercises.Where(e => e.OwnerUserId == u)),
        T((db, u) => db.WorkoutSplits.Where(s => s.OwnerUserId == u)),
        T((db, u) => db.SplitDays.Where(d => d.Split.OwnerUserId == u)),
        T((db, u) => db.SplitVariants.Where(v => v.Split.OwnerUserId == u)),
        T((db, u) => db.Foods.Where(f => f.UserId == u)),
        T((db, u) => db.WorkoutLogs.Where(x => x.UserId == u)),
        T((db, u) => db.CalorieLogs.Where(x => x.UserId == u)),
        T((db, u) => db.FoodEntries.Where(x => x.UserId == u)),
        T((db, u) => db.UserSchedules.Where(x => x.UserId == u)),
        T((db, u) => db.UserDayExercises.Where(x => x.UserId == u)),
        T((db, u) => db.SetLogs.Where(x => x.UserId == u)),
        T((db, u) => db.PrAdjustments.Where(x => x.UserId == u)),
        T((db, u) => db.ExerciseBarSettings.Where(x => x.UserId == u)),
        T((db, u) => db.LiveSetupMemories.Where(x => x.UserId == u)),
        T((db, u) => db.UserProfiles.Where(x => x.UserId == u)),
        T((db, u) => db.WeightLogs.Where(x => x.UserId == u)),
        T((db, u) => db.PointsEntries.Where(x => x.UserId == u)),
        T((db, u) => db.MissedDayChoices.Where(x => x.UserId == u)),
        T((db, u) => db.Vacations.Where(x => x.UserId == u)),
        T((db, u) => db.CardioSessions.Where(x => x.UserId == u && x.EndedAt != null)),
        T((db, u) => db.EarnedBadges.Where(x => x.UserId == u)),
        T((db, u) => db.BadgeEvents.Where(x => x.UserId == u)),
    ];

    /// <summary>Shared rows the account's rows point to: they travel with the backup and are matched on restore.</summary>
    internal static readonly Type[] ReferenceTypes = [typeof(City), typeof(Gym)];

    /// <summary>Seeded by migrations: the same ids on every install, so references to them are kept as they are.</summary>
    internal static readonly Type[] BuiltInTypes = [typeof(Exercise), typeof(WorkoutSplit), typeof(SplitDay), typeof(SplitVariant)];

    /// <summary>Left out on purpose: the server owns these or the app downloads them again, and a live workout is the
    /// phone's working state. The account's live workouts are cleared by a restore.</summary>
    internal static readonly Type[] LeftOut =
        [typeof(LiveWorkout), typeof(SocialCache), typeof(SyncState), typeof(Friendship), typeof(UserBlock), typeof(FriendInvite)];

    /// <summary>The account's columns that a restore never takes from a file: who the account is and how it signs in.</summary>
    internal static readonly string[] UserIdentity =
        [nameof(User.Id), nameof(User.Username), nameof(User.Email), nameof(User.PasswordHash), nameof(User.CreatedAt),
         nameof(User.RememberTokenHash), nameof(User.ServerUserId)];

    /// <summary>The suggested file name, with the time: <c>GainStreak-alex-2026-11-29-1503.gainstreak</c>. Two backups
    /// never share a name, so the save screen never asks to replace a file: on iOS, its "Keep Both" answer left the
    /// older file empty in the Simulator (0.28.0 checks).</summary>
    public static string FileName(string username, DateTime nowLocal)
    {
        var safe = new string(username.Select(c => char.IsLetterOrDigit(c) || c is '_' or '.' or '-' ? c : '_').ToArray());
        return $"GainStreak-{safe}-{nowLocal:yyyy-MM-dd-HHmm}{Extension}";
    }

    /// <summary>The name for "Back up this phone first": <c>GainStreak-alex-2026-11-29-1505-before-restore.gainstreak</c>,
    /// never the name of the file being restored.</summary>
    public static string BeforeRestoreFileName(string fileName) => fileName[..^Extension.Length] + $"-before-restore{Extension}";

    /// <summary>The account as stored now, for the session after a restore.</summary>
    public async Task<User> LoadUserAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
    }

    // ---------------------------------------------------------------------------------------------- writing

    /// <summary>Writes the account's backup to <paramref name="output"/>.</summary>
    /// <param name="password">When set (at least <see cref="BackupCrypto.MinPasswordLength"/> characters), the file is
    /// password-protected (<see cref="BackupCrypto"/>); never stored.</param>
    public async Task<BackupWritten> WriteAsync(int userId, Stream output, string? password = null)
    {
        if (password is not null && !BackupCrypto.IsAcceptable(password))
            throw new ArgumentException($"The password needs at least {BackupCrypto.MinPasswordLength} characters.", nameof(password));
        await using var db = await dbFactory.CreateDbContextAsync();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        var migration = (await db.Database.GetAppliedMigrationsAsync()).LastOrDefault() ?? "";
        var createdAt = AppClock.Now.ToUniversalTime();

        var tables = new JsonObject();
        var refIds = ReferenceTypes.ToDictionary(t => t, _ => new HashSet<int>());
        foreach (var table in Tables)
        {
            var entityType = db.Model.FindEntityType(table.Type)!;
            var rows = await table.Load(db, userId, false);
            tables[Name(table.Type)] = new JsonArray(rows.Select(r => (JsonNode)Row(entityType, r)).ToArray());
            foreach (var row in rows) CollectReferences(entityType, row, refIds);
        }
        CollectReferences(db.Model.FindEntityType(typeof(User))!, user, refIds);

        // OSM gyms first (they point to cities), then the cities of every gym in the file
        var gymIds = refIds[typeof(Gym)];
        var refGyms = await db.Gyms.AsNoTracking().Where(g => gymIds.Contains(g.Id) && g.OwnerUserId == null).ToListAsync();
        var cityIds = refIds[typeof(City)].Concat(refGyms.Select(g => g.CityId)).ToHashSet();
        var cities = await db.Cities.AsNoTracking().Where(c => cityIds.Contains(c.Id)).ToListAsync();
        var refs = new JsonObject
        {
            [Name(typeof(City))] = new JsonArray(cities.Select(c => (JsonNode)Row(db.Model.FindEntityType(typeof(City))!, c)).ToArray()),
            [Name(typeof(Gym))] = new JsonArray(refGyms.Select(g => (JsonNode)Row(db.Model.FindEntityType(typeof(Gym))!, g)).ToArray()),
        };

        var counts = CountsOf(tables);
        var root = new JsonObject
        {
            ["format"] = Format,
            ["formatVersion"] = FormatVersion,
            ["appVersion"] = appVersion,
            ["migration"] = migration,
            ["createdAt"] = createdAt.ToString("O", CultureInfo.InvariantCulture),
            ["account"] = new JsonObject
            {
                ["username"] = user.Username, ["serverUserId"] = user.ServerUserId,
                ["createdAt"] = DateTime.SpecifyKind(user.CreatedAt, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture),
            },
            ["counts"] = new JsonObject { ["workouts"] = counts.Workouts, ["sets"] = counts.Sets, ["weighIns"] = counts.WeighIns },
            ["user"] = Row(db.Model.FindEntityType(typeof(User))!, user, UserIdentity),
            ["references"] = refs,
            ["tables"] = tables,
        };

        var counting = new CountingStream(output);
        if (password is null)
        {
            await using var gzip = new GZipStream(counting, CompressionLevel.Optimal, leaveOpen: true);
            await using var writer = new Utf8JsonWriter(gzip);
            root.WriteTo(writer);
        }
        else
        {
            using var plain = new MemoryStream();
            await using (var gzip = new GZipStream(plain, CompressionLevel.Optimal, leaveOpen: true))
            await using (var writer = new Utf8JsonWriter(gzip))
                root.WriteTo(writer);
            var sealedBytes = await Task.Run(() => BackupCrypto.Encrypt(plain.GetBuffer().AsSpan(0, (int)plain.Length), password));
            await counting.WriteAsync(sealedBytes);
        }
        await output.FlushAsync();
        return new BackupWritten(FileName(user.Username, AppClock.Now), counting.Written, counts, createdAt);
    }

    private static void CollectReferences(IEntityType entityType, object row, Dictionary<Type, HashSet<int>> refIds)
    {
        foreach (var fk in entityType.GetForeignKeys())
        {
            if (!refIds.TryGetValue(fk.PrincipalEntityType.ClrType, out var ids) || fk.Properties.Count != 1) continue;
            if (Get(fk.Properties[0], row) is int id) ids.Add(id);
        }
    }

    /// <summary>A column's value on an entity, through its CLR property (no change tracking needed).</summary>
    private static object? Get(IProperty p, object entity) =>
        (p.PropertyInfo ?? throw new NotSupportedException($"{p.DeclaringType.ClrType.Name}.{p.Name} has no CLR property."))
        .GetValue(entity);

    private static void Set(IProperty p, object entity, object? value) =>
        (p.PropertyInfo ?? throw new NotSupportedException($"{p.DeclaringType.ClrType.Name}.{p.Name} has no CLR property."))
        .SetValue(entity, value);

    private static BackupCounts CountsOf(JsonObject tables) => new(
        tables[Name(typeof(WorkoutLog))]?.AsArray().Count ?? 0,
        tables[Name(typeof(SetLog))]?.AsArray().Count ?? 0,
        tables[Name(typeof(WeightLog))]?.AsArray().Count ?? 0);

    private static string Name(Type t) => t.Name;

    private static JsonObject Row(IEntityType entityType, object entity, string[]? skip = null)
    {
        var o = new JsonObject();
        foreach (var p in entityType.GetProperties())
        {
            if (skip is not null && skip.Contains(p.Name)) continue;
            o[p.Name] = ToJson(Get(p, entity));
        }
        return o;
    }

    // ---------------------------------------------------------------------------------------------- reading

    /// <summary>Reads <paramref name="input"/> and checks it against the account. Nothing changes.</summary>
    /// <param name="password">For a password-protected file; without it such a file gives <see cref="BackupCheck.PasswordNeeded"/>.</param>
    public async Task<BackupPreview> ReadAsync(int userId, Stream input, string? password = null)
    {
        JsonObject? root;
        try
        {
            using var raw = new MemoryStream();
            await input.CopyToAsync(raw);
            if (BackupCrypto.IsEncrypted(raw.GetBuffer().AsSpan(0, (int)raw.Length)))
            {
                if (password is null) return new BackupPreview { Check = BackupCheck.PasswordNeeded };
                var bytes = raw.ToArray();
                var opened = await Task.Run(() => BackupCrypto.TryDecrypt(bytes, password));
                if (opened is null) return new BackupPreview { Check = BackupCheck.WrongPassword };
                raw.SetLength(0);
                raw.Write(opened);
            }
            raw.Position = 0;
            await using var gzip = new GZipStream(raw, CompressionMode.Decompress, leaveOpen: true);
            root = (await JsonNode.ParseAsync(gzip)) as JsonObject;
        }
        catch (Exception e) when (e is InvalidDataException or JsonException or IOException or NotSupportedException)
        {
            return new BackupPreview { Check = BackupCheck.NotABackup };
        }
        if (root is null || Str(root, "format") != Format || root["tables"] is not JsonObject tables
            || root["user"] is not JsonObject || root["references"] is not JsonObject)
            return new BackupPreview { Check = BackupCheck.NotABackup };

        var username = Str(root["account"], "username");
        var serverUserId = Int(root["account"], "serverUserId");
        var createdAt = UtcDate(Str(root, "createdAt"));
        var preview = (BackupCheck check, BackupCounts phone, int notInBackup) => new BackupPreview
        {
            Check = check, Username = username, CreatedAtUtc = createdAt, AppVersion = Str(root, "appVersion"),
            Backup = CountsOf(tables), Phone = phone, PhoneWorkoutsNotInBackup = notInBackup,
            Data = check == BackupCheck.Ok ? root : null,
        };

        await using var db = await dbFactory.CreateDbContextAsync();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        var phoneDates = await db.WorkoutLogs.Where(w => w.UserId == userId).Select(w => w.Date).ToListAsync();
        var phone = new BackupCounts(phoneDates.Count,
            await db.SetLogs.CountAsync(s => s.UserId == userId), await db.WeightLogs.CountAsync(w => w.UserId == userId));
        var backupDates = tables[Name(typeof(WorkoutLog))]?.AsArray()
            .Select(r => Str(r, nameof(WorkoutLog.Date))).ToHashSet() ?? [];
        var notIn = phoneDates.Count(d => !backupDates.Contains(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

        var known = db.Database.GetMigrations().ToHashSet();
        var migration = Str(root, "migration") ?? "";
        if ((Int(root, "formatVersion") ?? 0) > FormatVersion || (migration.Length > 0 && !known.Contains(migration)))
            return preview(BackupCheck.Newer, phone, notIn);

        var sameAccount = serverUserId is { } sid ? user.ServerUserId == sid
            : user.ServerUserId is null && string.Equals(username, user.Username, StringComparison.OrdinalIgnoreCase);
        if (!sameAccount && phoneDates.Count > 0) return preview(BackupCheck.OtherAccount, phone, notIn);

        if (await db.LiveWorkouts.AnyAsync(l => l.UserId == userId && l.EndedAt == null)
            || await db.CardioSessions.AnyAsync(s => s.UserId == userId && s.EndedAt == null))
            return preview(BackupCheck.WorkoutInProgress, phone, notIn);

        return preview(BackupCheck.Ok, phone, notIn);
    }

    // ---------------------------------------------------------------------------------------------- restoring

    /// <summary>Replaces the account's data with the backup's, in one transaction. Throws
    /// <see cref="InvalidDataException"/> (nothing changed) when the file's rows don't fit this database.</summary>
    public async Task<RestoreResult> RestoreAsync(int userId, BackupPreview preview)
    {
        if (preview.Check != BackupCheck.Ok || preview.Data is not { } root)
            throw new InvalidOperationException("Only a checked backup can be restored.");
        var tables = (JsonObject)root["tables"]!;
        var references = (JsonObject)root["references"]!;

        await using var db = await dbFactory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        // 1. The account's rows go (and its live workouts, left out of backups), then are saved before any insert,
        //    since most tables have a unique index per account and day
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        user.SelectedSplitId = null;
        user.SelectedVariantId = null;
        await db.SaveChangesAsync();
        db.LiveWorkouts.RemoveRange(await db.LiveWorkouts.Where(l => l.UserId == userId).ToListAsync());
        foreach (var table in Tables.Reverse())
            db.RemoveRange(await table.Load(db, userId, true));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // 2. Shared rows: cities and OSM gyms matched by their OSM keys, added when missing
        var maps = new Dictionary<Type, Dictionary<long, int>>();
        foreach (var t in Tables.Select(t => t.Type).Concat(ReferenceTypes).Distinct()) maps[t] = [];
        var builtIn = new Dictionary<Type, HashSet<int>>
        {
            [typeof(Exercise)] = (await db.Exercises.Where(e => e.OwnerUserId == null).Select(e => e.Id).ToListAsync()).ToHashSet(),
            [typeof(WorkoutSplit)] = (await db.WorkoutSplits.Where(s => s.OwnerUserId == null).Select(s => s.Id).ToListAsync()).ToHashSet(),
            [typeof(SplitDay)] = (await db.SplitDays.Where(d => d.Split.OwnerUserId == null).Select(d => d.Id).ToListAsync()).ToHashSet(),
            [typeof(SplitVariant)] = (await db.SplitVariants.Where(v => v.Split.OwnerUserId == null).Select(v => v.Id).ToListAsync()).ToHashSet(),
        };

        foreach (var row in Rows(references, typeof(City)))
        {
            var (type, osmId) = (Enum.Parse<OsmElementType>(Str(row, nameof(City.OsmType))!), Long(row, nameof(City.OsmId)));
            var city = await db.Cities.FirstOrDefaultAsync(c => c.OsmType == type && c.OsmId == osmId);
            if (city is null)
            {
                city = (City)Build(db.Model, typeof(City), row, userId, maps, builtIn);
                db.Cities.Add(city);
                await db.SaveChangesAsync();
            }
            maps[typeof(City)][Long(row, "Id")] = city.Id;
        }
        foreach (var row in Rows(references, typeof(Gym)))
        {
            var built = (Gym)Build(db.Model, typeof(Gym), row, userId, maps, builtIn);
            var gym = await db.Gyms.FirstOrDefaultAsync(g => g.OwnerUserId == null && g.CityId == built.CityId
                                                             && g.OsmType == built.OsmType && g.OsmId == built.OsmId);
            if (gym is null)
            {
                db.Gyms.Add(gym = built);
                await db.SaveChangesAsync();
            }
            maps[typeof(Gym)][Long(row, "Id")] = gym.Id;
        }

        // A backup from before a built-in existed can hold the user's own exercise of that name: it becomes the built-in,
        // as the upgrade does, so the list never shows the name twice
        var builtInNames = (await db.Exercises.AsNoTracking().Where(e => e.OwnerUserId == null).ToListAsync())
            .ToDictionary(e => e.Name, e => e.Id, StringComparer.OrdinalIgnoreCase);

        // 3. The account's rows, table by table, so each table's new ids are known before the next points to them
        foreach (var table in Tables)
        {
            var added = new List<(long OldId, object Entity)>();
            foreach (var row in Rows(tables, table.Type))
            {
                var entity = Build(db.Model, table.Type, row, userId, maps, builtIn);
                if (entity is Exercise own && builtInNames.TryGetValue(own.Name.Trim(), out var same))
                {
                    maps[table.Type][Long(row, "Id")] = same;
                    continue;
                }
                db.Add(entity);
                added.Add((Long(row, "Id"), entity));
            }
            await db.SaveChangesAsync();
            var key = db.Model.FindEntityType(table.Type)!.FindPrimaryKey()!.Properties[0];
            foreach (var (oldId, entity) in added) maps[table.Type][oldId] = (int)Get(key, entity)!;
            db.ChangeTracker.Clear();
        }

        // 4. The account's settings, with its selected split mapped
        user = await db.Users.SingleAsync(u => u.Id == userId);
        Fill(user, db.Model.FindEntityType(typeof(User))!, (JsonObject)root["user"]!, userId, maps, builtIn, UserIdentity);
        // The one identity date a restore does take, and only to move it back: the backup's start of using the app
        if (UtcDate(Str(root["account"], "createdAt")) is { } started && started < user.CreatedAt) user.CreatedAt = started;
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        // Points, streak and check-ins changed: the server gets them again
        sync?.MarkStatsDirty(userId);
        sync?.MarkCheckInsDirty(userId);
        return new RestoreResult(preview.Backup.Workouts, preview.CreatedAtUtc ?? AppClock.Now.ToUniversalTime());
    }

    private static DateTime? UtcDate(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out var date) ? date : null;

    private static IEnumerable<JsonObject> Rows(JsonObject tables, Type type) =>
        tables[Name(type)] is JsonArray a ? a.OfType<JsonObject>() : [];

    /// <summary>A new entity from a row: every column the file has, the key left for the database, references mapped.</summary>
    private static object Build(IModel model, Type type, JsonObject row, int userId,
        Dictionary<Type, Dictionary<long, int>> maps, Dictionary<Type, HashSet<int>> builtIn)
    {
        var entity = Activator.CreateInstance(type)
                     ?? throw new InvalidDataException($"Can't make a {type.Name}.");
        var entityType = model.FindEntityType(type)!;
        var key = entityType.FindPrimaryKey()!.Properties.Select(p => p.Name).ToArray();
        Fill(entity, entityType, row, userId, maps, builtIn, key);
        return entity;
    }

    private static void Fill(object entity, IEntityType entityType,
        JsonObject row, int userId, Dictionary<Type, Dictionary<long, int>> maps, Dictionary<Type, HashSet<int>> builtIn, string[] skip)
    {
        var fks = entityType.GetForeignKeys().Where(fk => fk.Properties.Count == 1)
            .ToDictionary(fk => fk.Properties[0].Name, fk => fk.PrincipalEntityType.ClrType);
        foreach (var p in entityType.GetProperties())
        {
            if (skip.Contains(p.Name) || !row.TryGetPropertyValue(p.Name, out var node)) continue;
            object? value;
            try { value = FromJson(node, p.ClrType); }
            catch (Exception e) when (e is FormatException or InvalidOperationException or ArgumentException or OverflowException)
            {
                throw new InvalidDataException($"{entityType.ClrType.Name}.{p.Name} isn't readable.", e);
            }
            if (value is not null && fks.TryGetValue(p.Name, out var principal))
                value = MapId(principal, Convert.ToInt64(value, CultureInfo.InvariantCulture), userId, maps, builtIn,
                    p.IsNullable, $"{entityType.ClrType.Name}.{p.Name}");
            if (entityType.ClrType == typeof(WorkoutLog) && p.Name == nameof(WorkoutLog.ExerciseIds) && value is string ids)
                value = MapIdList(ids, userId, maps, builtIn);
            Set(p, entity, value);
        }
    }

    private static object? MapId(Type principal, long oldId, int userId, Dictionary<Type, Dictionary<long, int>> maps,
        Dictionary<Type, HashSet<int>> builtIn, bool nullable, string what)
    {
        if (principal == typeof(User)) return userId;
        if (maps.TryGetValue(principal, out var map) && map.TryGetValue(oldId, out var mapped)) return mapped;
        if (builtIn.TryGetValue(principal, out var ids) && ids.Contains((int)oldId)) return (int)oldId;
        if (nullable && LeftOut.Contains(principal)) return null;
        throw new InvalidDataException($"{what} points to a {principal.Name} that isn't in the backup or the app.");
    }

    private static string MapIdList(string ids, int userId, Dictionary<Type, Dictionary<long, int>> maps, Dictionary<Type, HashSet<int>> builtIn) =>
        string.Join(",", ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                ? MapId(typeof(Exercise), id, userId, maps, builtIn, false, "WorkoutLog.ExerciseIds")!.ToString()!
                : throw new InvalidDataException("WorkoutLog.ExerciseIds isn't a list of ids.")));

    // ---------------------------------------------------------------------------------------------- values

    /// <summary>A column's value as JSON: numbers and booleans as they are, everything else as invariant text.</summary>
    internal static JsonNode? ToJson(object? v) => v switch
    {
        null => null,
        string s => JsonValue.Create(s),
        bool b => JsonValue.Create(b),
        int i => JsonValue.Create(i),
        long l => JsonValue.Create(l),
        short s => JsonValue.Create(s),
        byte b => JsonValue.Create(b),
        double d => JsonValue.Create(d),
        float f => JsonValue.Create(f),
        decimal m => JsonValue.Create(m),
        DateTime t => JsonValue.Create(t.ToString("O", CultureInfo.InvariantCulture)),
        DateOnly d => JsonValue.Create(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        TimeOnly t => JsonValue.Create(t.ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture)),
        TimeSpan t => JsonValue.Create(t.ToString("c", CultureInfo.InvariantCulture)),
        Guid g => JsonValue.Create(g.ToString()),
        byte[] bytes => JsonValue.Create(Convert.ToBase64String(bytes)),
        Enum e => JsonValue.Create(e.ToString()),
        _ => throw new NotSupportedException($"A {v.GetType().Name} column can't be backed up."),
    };

    /// <summary>The reverse of <see cref="ToJson"/> for a column of <paramref name="type"/>.</summary>
    internal static object? FromJson(JsonNode? node, Type type)
    {
        if (node is null) return null;
        var t = Nullable.GetUnderlyingType(type) ?? type;
        var v = node.AsValue();
        if (t == typeof(string)) return v.GetValue<string>();
        if (t == typeof(bool)) return v.GetValue<bool>();
        if (t == typeof(int)) return v.GetValue<int>();
        if (t == typeof(long)) return v.GetValue<long>();
        if (t == typeof(short)) return v.GetValue<short>();
        if (t == typeof(byte)) return v.GetValue<byte>();
        if (t == typeof(double)) return v.GetValue<double>();
        if (t == typeof(float)) return v.GetValue<float>();
        if (t == typeof(decimal)) return v.GetValue<decimal>();
        var s = v.GetValue<string>();
        if (t == typeof(DateTime))
            return DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        if (t == typeof(DateOnly)) return DateOnly.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (t == typeof(TimeOnly)) return TimeOnly.Parse(s, CultureInfo.InvariantCulture);
        if (t == typeof(TimeSpan)) return TimeSpan.ParseExact(s, "c", CultureInfo.InvariantCulture);
        if (t == typeof(Guid)) return Guid.Parse(s);
        if (t == typeof(byte[])) return Convert.FromBase64String(s);
        if (t.IsEnum) return Enum.Parse(t, s);
        throw new NotSupportedException($"A {t.Name} column can't be restored.");
    }

    private static string? Str(JsonNode? o, string prop) =>
        o is JsonObject obj && obj[prop] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static int? Int(JsonNode? o, string prop) =>
        o is JsonObject obj && obj[prop] is JsonValue v && v.TryGetValue<int>(out var i) ? i : null;

    private static long Long(JsonObject o, string prop) =>
        o[prop] is JsonValue v && v.TryGetValue<long>(out var l) ? l
            : throw new InvalidDataException($"A row has no readable {prop}.");

    /// <summary>Counts the bytes written through it (the file's size, for the saved state).</summary>
    private sealed class CountingStream(Stream inner) : Stream
    {
        public long Written { get; private set; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => Written; set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(System.Threading.CancellationToken ct) => inner.FlushAsync(ct);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) { inner.Write(buffer, offset, count); Written += count; }
        public override void Write(ReadOnlySpan<byte> buffer) { inner.Write(buffer); Written += buffer.Length; }
        public override async System.Threading.Tasks.ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, System.Threading.CancellationToken ct = default)
        {
            await inner.WriteAsync(buffer, ct);
            Written += buffer.Length;
        }
    }
}
