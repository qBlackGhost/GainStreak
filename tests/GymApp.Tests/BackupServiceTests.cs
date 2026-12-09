using System.IO.Compression;
using System.Text.Json.Nodes;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Tests;

/// <summary>Backup and restore, part 1: the backup file and the restore that replaces an account's data with it.</summary>
public class BackupServiceTests : IDisposable
{
    private static readonly DateOnly Day1 = new(2026, 11, 10), Day2 = new(2026, 11, 12);
    private readonly TestDb _db = new();
    private readonly int _alex;

    public BackupServiceTests() => _alex = _db.AddUser("alex");

    public void Dispose() => _db.Dispose();

    private BackupService Svc(TestDb? db = null, ISocialSyncHooks? sync = null) => new(db ?? _db, "0.28.0", sync);

    /// <summary>A full history for <paramref name="userId"/>: a custom split with a custom exercise and a built-in one, two
    /// workout days (one of hand-picked exercises), sets, a weigh-in, a food and its log entry, a profile with an OSM home
    /// gym in Timișoara, a custom gym, and a few settings.</summary>
    private (int Split, int CustomExercise, int BuiltIn) Seed(TestDb db, int userId)
    {
        var day = db.AddSplit(userId, ("Push", DayOfWeek.Monday))[0];
        var builtIn = db.AddDayExercises(userId, day, 1)[0];
        using var ctx = db.CreateDbContext();
        var custom = new Exercise { Name = "Cable fly (mine)", MuscleGroup = MuscleGroup.Chest, OwnerUserId = userId };
        ctx.Exercises.Add(custom);
        var city = ctx.Cities.FirstOrDefault(c => c.OsmId == 3398085) ?? new City
        {
            OsmType = OsmElementType.Relation, OsmId = 3398085, Name = "Timișoara", DisplayName = "Timișoara, Timiș",
            CenterLatitude = 45.75, CenterLongitude = 21.22, South = 45.68, West = 21.11, North = 45.83, East = 21.33,
        };
        if (city.Id == 0) ctx.Cities.Add(city);
        ctx.SaveChanges();
        var osmGym = ctx.Gyms.FirstOrDefault(g => g.OsmId == 4734478338) ?? new Gym
            { OsmType = OsmElementType.Node, OsmId = 4734478338, CityId = city.Id, Name = "Gym One 3", Latitude = 45.74, Longitude = 21.24 };
        if (osmGym.Id == 0) ctx.Gyms.Add(osmGym);
        var ownGym = new Gym { CityId = city.Id, Name = "Garage", OwnerUserId = userId };
        ctx.Gyms.Add(ownGym);
        ctx.SaveChanges();

        ctx.UserDayExercises.Add(new UserDayExercise { UserId = userId, SplitDayId = day, ExerciseId = custom.Id, Order = 2 });
        ctx.WorkoutLogs.Add(new WorkoutLog { UserId = userId, Date = Day1, SplitDayId = day, Name = "Push", GymId = osmGym.Id, Verified = true });
        ctx.WorkoutLogs.Add(new WorkoutLog { UserId = userId, Date = Day2, ExerciseIds = $"{builtIn},{custom.Id}", GymId = ownGym.Id });
        foreach (var (date, ex) in new[] { (Day1, builtIn), (Day1, custom.Id), (Day2, custom.Id) })
            ctx.SetLogs.Add(new SetLog { UserId = userId, ExerciseId = ex, Date = date, SetNumber = 1, Kind = SetKind.Working, Reps = 8, WeightKg = 40 });
        ctx.WeightLogs.Add(new WeightLog { UserId = userId, Date = Day1, WeightKg = 81.5 });
        var food = new Food { UserId = userId, Source = FoodSource.Mine, Name = "Oats", ServingGrams = 40 };
        ctx.Foods.Add(food);
        ctx.SaveChanges();
        ctx.FoodEntries.Add(new FoodEntry { UserId = userId, Date = Day1, Meal = Meal.Breakfast, FoodId = food.Id, Grams = 80, Kcal = 300, CreatedAt = new DateTime(2026, 11, 10, 7, 0, 0, DateTimeKind.Utc) });
        ctx.UserProfiles.Add(new UserProfile { UserId = userId, HomeCityId = city.Id, HomeGymId = osmGym.Id });
        var user = ctx.Users.Single(u => u.Id == userId);
        user.DailyCalorieGoal = 2400;
        user.ProteinGoalGrams = 160;
        user.Points = 120;
        user.CurrentStreak = 2;
        ctx.SaveChanges();
        return (user.SelectedSplitId!.Value, custom.Id, builtIn);
    }

    private static async Task<MemoryStream> BackupAsync(BackupService svc, int userId)
    {
        var file = new MemoryStream();
        await svc.WriteAsync(userId, file);
        file.Position = 0;
        return file;
    }

    private static MemoryStream Gzip(string json)
    {
        var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        using (var w = new StreamWriter(gz)) w.Write(json);
        ms.Position = 0;
        return ms;
    }

    private static JsonObject Open(MemoryStream file)
    {
        using var gz = new GZipStream(new MemoryStream(file.ToArray()), CompressionMode.Decompress);
        return (JsonObject)JsonNode.Parse(gz)!;
    }

    // ------------------------------------------------------------------ writing

    [Fact] public async Task ABackup_HoldsTheAccountsRows_AndNoSecrets()
    {
        Seed(_db, _alex);
        var file = await BackupAsync(Svc(), _alex);
        var root = Open(file);

        Assert.Equal("gainstreak-backup", (string)root["format"]!);
        Assert.Equal("0.28.0", (string)root["appVersion"]!);
        Assert.Equal("alex", (string)root["account"]!["username"]!);
        Assert.Equal((2, 3, 1), ((int)root["counts"]!["workouts"]!, (int)root["counts"]!["sets"]!, (int)root["counts"]!["weighIns"]!));
        var user = root["user"]!.AsObject();
        Assert.False(user.ContainsKey("PasswordHash"));
        Assert.False(user.ContainsKey("Email"));
        Assert.False(user.ContainsKey("RememberTokenHash"));
        Assert.Equal(2400, (int)user["DailyCalorieGoal"]!);
        Assert.Single(root["references"]!["City"]!.AsArray());
        Assert.Single(root["references"]!["Gym"]!.AsArray());           // the OSM one; the custom gym is the account's own
        Assert.Single(root["tables"]!["Gym"]!.AsArray());
    }

    [Fact] public async Task TheFileName_IsSafe() =>
        Assert.Equal(("GainStreak-al_x-2026-11-29-0905.gainstreak", "GainStreak-al_x-2026-11-29-0905-before-restore.gainstreak"),
            (BackupService.FileName("al/x", new DateTime(2026, 11, 29, 9, 5, 0)),
             BackupService.BeforeRestoreFileName(BackupService.FileName("al/x", new DateTime(2026, 11, 29, 9, 5, 0)))));

    [Fact] public async Task WritingReports_TheSizeAndCounts()
    {
        Seed(_db, _alex);
        var file = new MemoryStream();
        var r = await Svc().WriteAsync(_alex, file);
        Assert.Equal(file.Length, r.Bytes);
        Assert.Equal(new BackupCounts(2, 3, 1), r.Counts);
        Assert.StartsWith("GainStreak-alex-", r.FileName);
    }

    // ------------------------------------------------------------------ password-protected files

    private const string Pw = "correct horse";

    private static async Task<byte[]> ProtectedAsync(BackupService svc, int userId, string password = Pw)
    {
        var file = new MemoryStream();
        await svc.WriteAsync(userId, file, password);
        return file.ToArray();
    }

    [Fact] public async Task AProtectedBackup_RoundTrips()
    {
        Seed(_db, _alex);
        var bytes = await ProtectedAsync(Svc(), _alex);
        Assert.True(BackupCrypto.IsEncrypted(bytes));

        using var phone = new TestDb();
        var alex = phone.AddUser("alex");
        var svc = Svc(phone);
        Assert.Equal(BackupCheck.PasswordNeeded, (await svc.ReadAsync(alex, new MemoryStream(bytes))).Check);
        var preview = await svc.ReadAsync(alex, new MemoryStream(bytes), Pw);
        Assert.Equal(BackupCheck.Ok, preview.Check);
        Assert.Equal(new BackupCounts(2, 3, 1), preview.Backup);
        await svc.RestoreAsync(alex, preview);
        using var read = phone.CreateDbContext();
        Assert.Equal(3, read.SetLogs.Count(x => x.UserId == alex));
    }

    [Fact] public async Task AProtectedBackup_ReportsItsRealSize()
    {
        Seed(_db, _alex);
        var file = new MemoryStream();
        var r = await Svc().WriteAsync(_alex, file, Pw);
        Assert.Equal(file.Length, r.Bytes);
    }

    [Fact] public async Task AWrongPassword_IsRefused_AndChangesNothing()
    {
        Seed(_db, _alex);
        var bytes = await ProtectedAsync(Svc(), _alex);
        var svc = Svc();
        Assert.Equal(BackupCheck.WrongPassword, (await svc.ReadAsync(_alex, new MemoryStream(bytes), "not the password")).Check);
        Assert.Equal(BackupCheck.WrongPassword, (await svc.ReadAsync(_alex, new MemoryStream(bytes), "")).Check);
        using var read = _db.CreateDbContext();
        Assert.Equal(3, read.SetLogs.Count(x => x.UserId == _alex));
    }

    [Fact] public async Task ATruncatedOrDamagedProtectedFile_IsRefused()
    {
        Seed(_db, _alex);
        var bytes = await ProtectedAsync(Svc(), _alex);
        var svc = Svc();
        foreach (var cut in new[] { 3, 10, 40, bytes.Length / 2, bytes.Length - 1 })
        {
            var check = (await svc.ReadAsync(_alex, new MemoryStream(bytes[..cut]), Pw)).Check;
            Assert.Contains(check, new[] { BackupCheck.NotABackup, BackupCheck.WrongPassword, BackupCheck.PasswordNeeded });
        }
        foreach (var at in new[] { 6, 12, 30, bytes.Length / 2, bytes.Length - 1 })   // iterations, salt, nonce, body, tag
        {
            var flipped = (byte[])bytes.Clone();
            flipped[at] ^= 0x01;
            Assert.NotEqual(BackupCheck.Ok, (await svc.ReadAsync(_alex, new MemoryStream(flipped), Pw)).Check);
        }
    }

    [Fact] public async Task AnOldPlainBackup_StillRestores_EvenWithAPasswordGiven()
    {
        Seed(_db, _alex);
        var plain = await BackupAsync(Svc(), _alex);
        Assert.False(BackupCrypto.IsEncrypted(plain.ToArray()));
        Assert.Equal(BackupCheck.Ok, (await Svc().ReadAsync(_alex, plain)).Check);
        plain.Position = 0;
        Assert.Equal(BackupCheck.Ok, (await Svc().ReadAsync(_alex, plain, "ignored")).Check);
    }

    [Fact] public async Task TwoProtectedBackups_DifferEvenWithTheSamePassword()
    {
        Seed(_db, _alex);
        var a = await ProtectedAsync(Svc(), _alex);
        var b = await ProtectedAsync(Svc(), _alex);
        Assert.NotEqual(a, b);   // random salt and nonce
    }

    [Fact] public async Task AShortPassword_IsRefusedBeforeAnythingIsWritten()
    {
        var file = new MemoryStream();
        await Assert.ThrowsAsync<ArgumentException>(() => Svc().WriteAsync(_alex, file, "short"));
        Assert.Equal(0, file.Length);
    }

    [Fact] public void AHostileIterationCount_IsRefused_NotRun()
    {
        var bytes = BackupCrypto.Encrypt("hello"u8, Pw, 1000);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(5, 4), int.MaxValue);
        Assert.Null(BackupCrypto.TryDecrypt(bytes, Pw));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(5, 4), 0);
        Assert.Null(BackupCrypto.TryDecrypt(bytes, Pw));
    }

    [Fact] public void ThePassword_IsNormalised_SoTheSameTextOpensItOnEveryPhone()
    {
        var bytes = BackupCrypto.Encrypt("data"u8, "caf\u00e9 pass!", 1000);               // é as one character
        Assert.Equal("data"u8.ToArray(), BackupCrypto.TryDecrypt(bytes, "cafe\u0301 pass!")); // e + combining accent
    }

    // ------------------------------------------------------------------ restoring

    [Fact] public async Task ANewPhone_GetsEverythingBack_WithItsOwnIds()
    {
        var (split, customEx, builtIn) = Seed(_db, _alex);
        var file = await BackupAsync(Svc(), _alex);

        using var phone = new TestDb();
        phone.AddUser("someone else first");      // so ids differ on the new phone
        using (var ctx = phone.CreateDbContext())
        {
            ctx.Exercises.Add(new Exercise { Name = "Other's exercise", OwnerUserId = 1 });
            ctx.SaveChanges();
        }
        var alex = phone.AddUser("alex");
        var svc = Svc(phone);
        var preview = await svc.ReadAsync(alex, file);
        Assert.Equal(BackupCheck.Ok, preview.Check);
        Assert.Equal(new BackupCounts(2, 3, 1), preview.Backup);
        Assert.Equal(new BackupCounts(0, 0, 0), preview.Phone);

        var result = await svc.RestoreAsync(alex, preview);
        Assert.Equal(2, result.Workouts);

        using var read = phone.CreateDbContext();
        var user = read.Users.Single(u => u.Id == alex);
        Assert.Equal((2400, 160, 120, 2), (user.DailyCalorieGoal!.Value, user.ProteinGoalGrams!.Value, user.Points, user.CurrentStreak));
        Assert.Equal("alex", user.Username);

        var newSplit = read.WorkoutSplits.Include(s => s.Days).Single(s => s.OwnerUserId == alex);
        Assert.Equal(newSplit.Id, user.SelectedSplitId);
        var newCustom = read.Exercises.Single(e => e.OwnerUserId == alex);
        Assert.Equal("Cable fly (mine)", newCustom.Name);
        Assert.NotEqual(customEx, newCustom.Id);

        var dayId = newSplit.Days.Single().Id;
        Assert.Equal([(builtIn, 1), (newCustom.Id, 2)],
            read.UserDayExercises.Where(x => x.UserId == alex && x.SplitDayId == dayId).OrderBy(x => x.Order).Select(x => ValueTuple.Create(x.ExerciseId, x.Order)));
        var logs = read.WorkoutLogs.Where(w => w.UserId == alex).OrderBy(w => w.Date).ToList();
        Assert.Equal(dayId, logs[0].SplitDayId);
        Assert.Equal("Push", logs[0].Name);   // the workout's saved name (0.28.0 recap)
        Assert.Equal($"{builtIn},{newCustom.Id}", logs[1].ExerciseIds);
        Assert.Equal(3, read.SetLogs.Count(s => s.UserId == alex));
        Assert.Equal(2, read.SetLogs.Count(s => s.UserId == alex && s.ExerciseId == newCustom.Id));

        // The city and OSM gym were added on the new phone; the custom gym is alex's again
        var gym = read.Gyms.Single(g => g.Id == logs[0].GymId);
        Assert.Equal((4734478338L, "Gym One 3"), (gym.OsmId!.Value, gym.Name));
        Assert.Equal(3398085, read.Cities.Single(c => c.Id == gym.CityId).OsmId);
        Assert.Equal(alex, read.Gyms.Single(g => g.Id == logs[1].GymId).OwnerUserId);
        var profile = read.UserProfiles.Single(p => p.UserId == alex);
        Assert.Equal((gym.Id, gym.CityId), (profile.HomeGymId!.Value, profile.HomeCityId!.Value));

        var entry = read.FoodEntries.Single(e => e.UserId == alex);
        Assert.Equal("Oats", read.Foods.Single(f => f.Id == entry.FoodId).Name);
        Assert.Equal(81.5, read.WeightLogs.Single(w => w.UserId == alex).WeightKg);
    }

    [Fact] public async Task RepRanges_WeightSteps_AndTheHelpersRange_RoundTrip()
    {
        var (_, customEx, builtIn) = Seed(_db, _alex);
        using (var ctx = _db.CreateDbContext())
        {
            ctx.ExerciseBarSettings.Add(new ExerciseBarSetting { UserId = _alex, ExerciseId = builtIn, RepRangeMin = 4, RepRangeMax = 6 });
            ctx.ExerciseBarSettings.Add(new ExerciseBarSetting { UserId = _alex, ExerciseId = customEx, RepRangeMin = 10, RepRangeMax = 14, WeightStepKg = 1 });
            var user = ctx.Users.Single(u => u.Id == _alex);
            user.BuilderRepMin = 15;
            user.BuilderRepMax = 20;
            user.DefaultRepMin = 4;
            user.DefaultRepMax = 6;
            ctx.ExerciseBarSettings.Add(new ExerciseBarSetting { UserId = _alex, ExerciseId = builtIn + 1, NoRepRange = true });
            ctx.SaveChanges();
        }
        var file = await BackupAsync(Svc(), _alex);

        using var phone = new TestDb();
        phone.AddUser("someone else first");
        var alex = phone.AddUser("alex");
        var svc = Svc(phone);
        await svc.RestoreAsync(alex, await svc.ReadAsync(alex, file));

        using var read = phone.CreateDbContext();
        var newCustom = read.Exercises.Single(e => e.OwnerUserId == alex).Id;
        var settings = read.ExerciseBarSettings.Where(x => x.UserId == alex).ToDictionary(x => x.ExerciseId);
        Assert.Equal((4, 6, (double?)null), (settings[builtIn].RepRangeMin!.Value, settings[builtIn].RepRangeMax!.Value, settings[builtIn].WeightStepKg));
        Assert.Equal((10, 14, (double?)1), (settings[newCustom].RepRangeMin!.Value, settings[newCustom].RepRangeMax!.Value, settings[newCustom].WeightStepKg));
        var restored = read.Users.Single(u => u.Id == alex);
        Assert.Equal((15, 20), (restored.BuilderRepMin!.Value, restored.BuilderRepMax!.Value));
        Assert.Equal((4, 6), (restored.DefaultRepMin!.Value, restored.DefaultRepMax!.Value));
        Assert.True(settings[builtIn + 1].NoRepRange);
    }

    [Fact] public async Task OnTheSamePhone_KnownCitiesAndGymsAreReused()
    {
        Seed(_db, _alex);
        var file = await BackupAsync(Svc(), _alex);
        var fresh = _db.AddUser("alex2");   // an empty account on the same phone
        var preview = await Svc().ReadAsync(fresh, file);
        Assert.Equal(BackupCheck.Ok, preview.Check);          // an empty account may take any backup
        await Svc().RestoreAsync(fresh, preview);

        using var read = _db.CreateDbContext();
        Assert.Single(read.Cities);
        Assert.Single(read.Gyms.Where(g => g.OwnerUserId == null));
        Assert.Equal(2, read.Gyms.Count(g => g.OwnerUserId != null));   // alex's and alex2's own "Garage"
    }

    [Fact] public async Task RestoringIntoTheSameAccount_ReplacesItsData_AndLeavesOthersAlone()
    {
        Seed(_db, _alex);
        var sam = _db.AddUser("sam");
        Seed(_db, sam);
        var file = await BackupAsync(Svc(), _alex);

        // After the backup alex logs more, and changes a setting
        using (var ctx = _db.CreateDbContext())
        {
            ctx.WorkoutLogs.Add(new WorkoutLog { UserId = _alex, Date = new DateOnly(2026, 11, 20) });
            ctx.WeightLogs.Add(new WeightLog { UserId = _alex, Date = new DateOnly(2026, 11, 20), WeightKg = 80 });
            ctx.Users.Single(u => u.Id == _alex).DailyCalorieGoal = 2000;
            ctx.SaveChanges();
        }
        var preview = await Svc().ReadAsync(_alex, file);
        Assert.Equal(BackupCheck.Ok, preview.Check);
        Assert.Equal(new BackupCounts(3, 3, 2), preview.Phone);
        Assert.Equal(1, preview.PhoneWorkoutsNotInBackup);

        await Svc().RestoreAsync(_alex, preview);

        using var read = _db.CreateDbContext();
        Assert.Equal([Day1, Day2], read.WorkoutLogs.Where(w => w.UserId == _alex).OrderBy(w => w.Date).Select(w => w.Date));
        Assert.Single(read.WeightLogs.Where(w => w.UserId == _alex));
        Assert.Equal(2400, read.Users.Single(u => u.Id == _alex).DailyCalorieGoal);
        Assert.Single(read.WorkoutSplits.Where(s => s.OwnerUserId == _alex));
        Assert.Single(read.Exercises.Where(e => e.OwnerUserId == _alex));
        // sam's data is exactly as it was
        Assert.Equal(2, read.WorkoutLogs.Count(w => w.UserId == sam));
        Assert.Equal(3, read.SetLogs.Count(s => s.UserId == sam));
        Assert.Single(read.Exercises.Where(e => e.OwnerUserId == sam));
    }

    [Fact] public async Task ARestore_MarksStatsAndCheckInsForUpload()
    {
        Seed(_db, _alex);
        var file = await BackupAsync(Svc(), _alex);
        var sync = new RecordingSync();
        await Svc(sync: sync).RestoreAsync(_alex, await Svc().ReadAsync(_alex, file));
        Assert.Equal([("stats", _alex), ("checkins", _alex)], sync.Marks);
    }

    [Fact] public async Task ARestore_ClearsTheAccountsFinishedLiveWorkouts()
    {
        Seed(_db, _alex);
        var file = await BackupAsync(Svc(), _alex);
        using (var ctx = _db.CreateDbContext())
        {
            ctx.LiveWorkouts.Add(new LiveWorkout { UserId = _alex, Date = Day2, StartedAt = new DateTime(2026, 11, 12, 18, 0, 0), EndedAt = new DateTime(2026, 11, 12, 19, 0, 0) });
            ctx.SaveChanges();
        }
        await Svc().RestoreAsync(_alex, await Svc().ReadAsync(_alex, file));
        using var read = _db.CreateDbContext();
        Assert.Empty(read.LiveWorkouts.Where(l => l.UserId == _alex));
    }

    // ------------------------------------------------------------------ refusals

    [Fact] public async Task AnotherAccountsBackup_IsRefused_WhenThisOneHasWorkouts()
    {
        Seed(_db, _alex);
        var file = await BackupAsync(Svc(), _alex);
        var sam = _db.AddUser("sam");
        using (var ctx = _db.CreateDbContext())
        {
            ctx.WorkoutLogs.Add(new WorkoutLog { UserId = sam, Date = Day1 });
            ctx.SaveChanges();
        }
        var preview = await Svc().ReadAsync(sam, file);
        Assert.Equal(BackupCheck.OtherAccount, preview.Check);
        Assert.Equal("alex", preview.Username);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Svc().RestoreAsync(sam, preview));
    }

    [Fact] public async Task TheSameServerAccount_Matches_EvenUnderANewName()
    {
        using (var ctx = _db.CreateDbContext())
        {
            ctx.Users.Single(u => u.Id == _alex).ServerUserId = 42;
            ctx.SaveChanges();
        }
        Seed(_db, _alex);
        var file = await BackupAsync(Svc(), _alex);
        using (var ctx = _db.CreateDbContext())
        {
            ctx.Users.Single(u => u.Id == _alex).Username = "alexandra";   // renamed since (Phase 28)
            ctx.SaveChanges();
        }
        Assert.Equal(BackupCheck.Ok, (await Svc().ReadAsync(_alex, file)).Check);

        var other = _db.AddUser("other");
        using (var ctx = _db.CreateDbContext())
        {
            ctx.Users.Single(u => u.Id == other).ServerUserId = 43;
            ctx.WorkoutLogs.Add(new WorkoutLog { UserId = other, Date = Day1 });
            ctx.SaveChanges();
        }
        file.Position = 0;
        Assert.Equal(BackupCheck.OtherAccount, (await Svc().ReadAsync(other, file)).Check);
    }

    [Fact] public async Task ABackupFromANewerApp_IsRefused()
    {
        Seed(_db, _alex);
        var root = Open(await BackupAsync(Svc(), _alex));
        root["migration"] = "20990101000000_FromTheFuture";
        Assert.Equal(BackupCheck.Newer, (await Svc().ReadAsync(_alex, Gzip(root.ToJsonString()))).Check);

        root = Open(await BackupAsync(Svc(), _alex));
        root["formatVersion"] = 2;
        Assert.Equal(BackupCheck.Newer, (await Svc().ReadAsync(_alex, Gzip(root.ToJsonString()))).Check);
    }

    [Theory]
    [InlineData("not gzip at all")]
    [InlineData("gz:{\"hello\":1}")]
    [InlineData("gz:[1,2]")]
    [InlineData("gz:{\"format\":\"gainstreak-backup\"")]
    public async Task SomethingElse_IsNotABackup(string content)
    {
        var stream = content.StartsWith("gz:") ? Gzip(content[3..]) : new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));
        Assert.Equal(BackupCheck.NotABackup, (await Svc().ReadAsync(_alex, stream)).Check);
    }

    [Fact] public async Task DuringALiveWorkout_ARestoreWaits()
    {
        Seed(_db, _alex);
        var file = await BackupAsync(Svc(), _alex);
        using (var ctx = _db.CreateDbContext())
        {
            ctx.LiveWorkouts.Add(new LiveWorkout { UserId = _alex, Date = Day2, StartedAt = new DateTime(2026, 11, 12, 18, 0, 0) });
            ctx.SaveChanges();
        }
        Assert.Equal(BackupCheck.WorkoutInProgress, (await Svc().ReadAsync(_alex, file)).Check);
    }

    [Fact] public async Task ABrokenRow_ChangesNothing()
    {
        Seed(_db, _alex);
        var root = Open(await BackupAsync(Svc(), _alex));
        root["tables"]!["SetLog"]!.AsArray()[0]!["ExerciseId"] = 999_999;   // an exercise nobody has
        using (var ctx = _db.CreateDbContext())
        {
            ctx.Users.Single(u => u.Id == _alex).DailyCalorieGoal = 1800;
            ctx.SaveChanges();
        }
        var preview = await Svc().ReadAsync(_alex, Gzip(root.ToJsonString()));
        Assert.Equal(BackupCheck.Ok, preview.Check);

        await Assert.ThrowsAsync<InvalidDataException>(() => Svc().RestoreAsync(_alex, preview));
        using var read = _db.CreateDbContext();
        Assert.Equal(2, read.WorkoutLogs.Count(w => w.UserId == _alex));
        Assert.Equal(3, read.SetLogs.Count(s => s.UserId == _alex));
        Assert.Equal(1800, read.Users.Single(u => u.Id == _alex).DailyCalorieGoal);
        Assert.NotNull(read.Users.Single(u => u.Id == _alex).SelectedSplitId);
    }

    [Theory]
    [InlineData(2025, 2027, 2025)]                                     // a new phone: the backup's start comes back
    [InlineData(2027, 2025, 2025)]                                     // never later than what the phone knows
    public async Task Restore_KeepsTheEarlierStartOfUsingTheApp(int inBackup, int onPhone, int kept)
    {
        void Started(int year)
        {
            using var ctx = _db.CreateDbContext();
            ctx.Users.Single(u => u.Id == _alex).CreatedAt = new DateTime(year, 3, 1, 9, 0, 0, DateTimeKind.Utc);
            ctx.SaveChanges();
        }
        Seed(_db, _alex);
        Started(inBackup);
        var file = await BackupAsync(Svc(), _alex);
        Started(onPhone);

        await Svc().RestoreAsync(_alex, await Svc().ReadAsync(_alex, file));

        using var read = _db.CreateDbContext();
        Assert.Equal(kept, read.Users.Single(u => u.Id == _alex).CreatedAt.Year);
    }

    [Fact] public async Task AnOlderBackup_WithoutANewerColumn_KeepsItsDefault()
    {
        Seed(_db, _alex);
        var root = Open(await BackupAsync(Svc(), _alex));
        foreach (var row in root["tables"]!["WeightLog"]!.AsArray()) row!.AsObject().Remove("FromHealth");
        root["user"]!.AsObject().Remove("CarbsGoalGrams");
        await Svc().RestoreAsync(_alex, await Svc().ReadAsync(_alex, Gzip(root.ToJsonString())));
        using var read = _db.CreateDbContext();
        Assert.False(read.WeightLogs.Single(w => w.UserId == _alex).FromHealth);
    }

    /// <summary>Three years of heavy training on a database file, as on a phone: everything comes back, and the backup
    /// stays small.</summary>
    [Fact] public async Task ALargeHistory_RoundTrips_AndStaysSmall()
    {
        using var phone = TestDb.OnDisk();
        var alex = phone.AddUser("alex");
        using (var ctx = phone.CreateDbContext())
        {
            var exercises = ctx.Exercises.Where(e => e.OwnerUserId == null).OrderBy(e => e.Id).Select(e => e.Id).Take(6).ToList();
            var day0 = new DateOnly(2023, 12, 1);
            for (var d = 0; d < 1095; d++)
            {
                var date = day0.AddDays(d);
                ctx.WeightLogs.Add(new WeightLog { UserId = alex, Date = date, WeightKg = 80 + d % 7 * 0.1 });
                for (var m = 0; m < 3; m++)
                    ctx.FoodEntries.Add(new FoodEntry { UserId = alex, Date = date, Meal = (Meal)m, Label = "Meal", Kcal = 700,
                        CreatedAt = date.ToDateTime(new TimeOnly(8 + m * 5, 0), DateTimeKind.Utc) });
                if (d % 3 == 2) continue;   // two days in three
                ctx.WorkoutLogs.Add(new WorkoutLog { UserId = alex, Date = date });
                foreach (var ex in exercises.Take(5))
                    for (var set = 1; set <= 4; set++)
                        ctx.SetLogs.Add(new SetLog { UserId = alex, ExerciseId = ex, Date = date, SetNumber = set,
                            Kind = SetKind.Working, Reps = 8, WeightKg = 60 + d / 30 });
            }
            ctx.SaveChanges();
        }
        var svc = new BackupService(phone, "0.28.0");

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var file = new MemoryStream();
        var written = await svc.WriteAsync(alex, file);
        var writeTime = watch.Elapsed;
        file.Position = 0;
        watch.Restart();
        var preview = await svc.ReadAsync(alex, file);
        var readTime = watch.Elapsed;
        watch.Restart();
        await svc.RestoreAsync(alex, preview);
        var restoreTime = watch.Elapsed;

        Assert.Equal(new BackupCounts(730, 14_600, 1095), written.Counts);
        using var read = phone.CreateDbContext();
        Assert.Equal(14_600, read.SetLogs.Count(x => x.UserId == alex));
        Assert.Equal(3285, read.FoodEntries.Count(x => x.UserId == alex));
        // The times are printed, not checked: they swing with the machine's load (the server tests run beside these).
        // A quiet Mac: about 0.3 s to write, 0.1 s to read, 2.6 s to restore; a phone is slower (docs/REAL_PHONE_CHECKS.md)
        Console.WriteLine($"Backup {written.Bytes / 1024} KB; write {writeTime.TotalMilliseconds:0} ms, read {readTime.TotalMilliseconds:0} ms, restore {restoreTime.TotalMilliseconds:0} ms");
        Assert.True(written.Bytes < 2 * 1024 * 1024, $"The backup is {written.Bytes / 1024} KB.");
    }

    // ------------------------------------------------------------------ coverage of the data model

    [Fact] public void EveryTableThatPointsToAnAccount_IsBackedUpOrLeftOutOnPurpose()
    {
        using var db = _db.CreateDbContext();
        var covered = BackupService.Tables.Select(t => t.Type).Concat(BackupService.LeftOut).Append(typeof(User)).ToHashSet();
        var missing = db.Model.GetEntityTypes()
            .Where(t => t.GetForeignKeys().Any(fk => fk.PrincipalEntityType.ClrType == typeof(User)))
            .Select(t => t.ClrType).Where(t => !covered.Contains(t)).Select(t => t.Name).ToList();
        Assert.True(missing.Count == 0, $"Back these up or list them in BackupService.LeftOut: {string.Join(", ", missing)}");
    }

    [Fact] public void TablesComeAfterTheTablesTheyPointTo_AndHaveAnIntId()
    {
        using var db = _db.CreateDbContext();
        var order = BackupService.Tables.Select(t => t.Type).ToList();
        foreach (var type in order)
        {
            var entityType = db.Model.FindEntityType(type)!;
            var key = entityType.FindPrimaryKey()!.Properties;
            Assert.True(key.Count == 1 && key[0].Name == "Id" && key[0].ClrType == typeof(int), $"{type.Name} needs an int Id key.");
            foreach (var fk in entityType.GetForeignKeys())
            {
                var p = fk.PrincipalEntityType.ClrType;
                var i = order.IndexOf(p);
                Assert.True(i < order.IndexOf(type) || p == typeof(User) || BackupService.ReferenceTypes.Contains(p)
                            || BackupService.BuiltInTypes.Contains(p) || BackupService.LeftOut.Contains(p),
                    $"{type.Name} points to {p.Name}, which comes later or isn't backed up.");
                if (BackupService.LeftOut.Contains(p))
                    Assert.True(fk.Properties[0].IsNullable, $"{type.Name}.{fk.Properties[0].Name} points to a left-out table.");
            }
        }
    }

    /// <summary>An id kept in a plain column, not a foreign key, would keep its old value on restore. Each one must be
    /// handled (or not an id of a local row) and listed here.</summary>
    [Fact] public void IdColumnsThatAreNotForeignKeys_AreKnown()
    {
        string[] known = ["User.ServerUserId", "Gym.OsmId", "Food.SourceKey", "PointsEntry.DedupKey", "EarnedBadge.BadgeId"];
        using var db = _db.CreateDbContext();
        var unknown = BackupService.Tables.Select(t => t.Type).Append(typeof(User))
            .SelectMany(t => db.Model.FindEntityType(t)!.GetProperties()
                .Where(p => (p.Name.EndsWith("Id") || p.Name.EndsWith("Key")) && !p.IsPrimaryKey() && !p.IsForeignKey())
                .Select(p => $"{t.Name}.{p.Name}"))
            .Where(n => !known.Contains(n))
            .ToList();
        Assert.True(unknown.Count == 0, $"Map these on restore, or add them to the list if they aren't local ids: {string.Join(", ", unknown)}");
    }

    // ------------------------------------------------------------------ last backup date

    [Fact] public void TheLastBackupDate_IsKeptPerAccount()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"gymapp-backups-{Guid.NewGuid():N}");
        try
        {
            var history = new BackupHistory(dir);
            Assert.Null(history.LastBackup(1));
            history.Record(1, new DateTime(2026, 11, 12, 9, 0, 0, DateTimeKind.Utc));
            history.Record(2, new DateTime(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc));
            Assert.Equal(new DateTime(2026, 11, 12, 9, 0, 0, DateTimeKind.Utc), new BackupHistory(dir).LastBackup(1));
            File.WriteAllText(Path.Combine(dir, "backups.json"), "{ broken");
            Assert.Null(new BackupHistory(dir).LastBackup(1));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    private sealed class RecordingSync : ISocialSyncHooks
    {
        public List<(string, int)> Marks { get; } = [];
        public void MarkStatsDirty(int userId) => Marks.Add(("stats", userId));
        public void MarkCheckInsDirty(int userId) => Marks.Add(("checkins", userId));
        public void MarkSharingDirty(int userId) => Marks.Add(("sharing", userId));
        public void MarkAvatarDirty(int userId) => Marks.Add(("avatar", userId));
    }
}
