using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GymApp.Tests;

/// <summary>The 19 common exercises added in 0.29.0, and users who had already made one of them themselves.</summary>
public class CommonExercisesTests
{
    private const string Before = "20261221204517_LiveSetupSets";
    private static readonly DateOnly Day = new(2026, 12, 14);

    [Fact] public void ThereAre103BuiltIns_TheNewOnesAbove10000()
    {
        using var test = new TestDb();
        using var db = test.CreateDbContext();
        var builtIns = db.Exercises.Where(e => e.OwnerUserId == null).ToList();
        Assert.Equal(103, builtIns.Count);
        Assert.Equal(103, builtIns.Select(e => e.Name.ToLowerInvariant()).Distinct().Count());
        Assert.Equal(Enumerable.Range(1, 84).Concat(Enumerable.Range(10001, 18)).Append(20001), builtIns.Select(e => e.Id).Order());
    }

    [Fact] public async Task Upgrading_MovesASameNamedCustomExercisesDataToTheBuiltIn()
    {
        using var test = new TestDb();
        using (var db = test.CreateDbContext())
        {
            db.GetService<IMigrator>().Migrate(Before);
            // Going back leaves SQLite's counter at 10018; a phone that never had them counts on from 84
            db.Database.ExecuteSqlRaw("UPDATE sqlite_sequence SET seq = 84 WHERE name = 'Exercises'");
        }
        var user = test.AddUser("alex");
        var other = test.AddUser("sam");
        var day = test.AddSplit(user, ("Core", DayOfWeek.Monday))[0];
        int crunch, shrug, mine, theirs;
        using (var db = test.CreateDbContext())
        {
            var a = new Exercise { Name = "machine crunch", MuscleGroup = MuscleGroup.Core, OwnerUserId = user };
            var b = new Exercise { Name = "Barbell Shrug", MuscleGroup = MuscleGroup.Back, OwnerUserId = user };
            var c = new Exercise { Name = "My crunch", MuscleGroup = MuscleGroup.Core, OwnerUserId = user };
            var d = new Exercise { Name = "Machine Crunch", MuscleGroup = MuscleGroup.Core, OwnerUserId = other };
            db.Exercises.AddRange(a, b, c, d);
            db.SaveChanges();
            (crunch, shrug, mine, theirs) = (a.Id, b.Id, c.Id, d.Id);
            Assert.Equal(85, crunch);   // the ids a plain 85, 86… seed would have taken

            db.UserDayExercises.Add(new UserDayExercise { UserId = user, SplitDayId = day, ExerciseId = crunch, Order = 1 });
            foreach (var (u, ex) in new[] { (user, crunch), (user, shrug), (user, mine), (other, theirs) })
                db.SetLogs.Add(new SetLog { UserId = u, ExerciseId = ex, Date = Day, SetNumber = 1, Kind = SetKind.Working, Reps = 10, WeightKg = 30 });
            // In SQL: the model has columns (0.29.0, per-side PRs) that this older database doesn't
            db.Database.ExecuteSql(
                $"INSERT INTO PrAdjustments (UserId, ExerciseId, Date, WeightKg, Reps) VALUES ({user}, {crunch}, {Day}, 0, 0)");
            db.ExerciseBarSettings.Add(new ExerciseBarSetting { UserId = user, ExerciseId = shrug, PerSide = true, BarKg = 20 });
            db.LiveSetupMemories.Add(new LiveSetupMemory { UserId = user, ExerciseId = crunch, ReplacesExerciseId = shrug, WorkingSets = 3 });
            db.WorkoutLogs.Add(new WorkoutLog { UserId = user, Date = Day, ExerciseIds = $"1,{crunch},{mine},{shrug}" });
            db.LiveWorkouts.Add(new LiveWorkout
            {
                UserId = user, Date = Day, ExerciseIds = $"{crunch}", CurrentExerciseId = shrug,
                SkippedExerciseIds = $"{shrug},{mine}", AddedExerciseIds = $"{crunch}",
                SwappedExerciseIds = $"{crunch}:{mine},1:{shrug}", SetupSets = $"{crunch}:1:4,{mine}:0:3,{shrug}:2:3",
            });
            db.SaveChanges();
        }

        using (var db = test.CreateDbContext()) db.Database.Migrate();

        using (var db = test.CreateDbContext())
        {
            const int machineCrunch = 10001, barbellShrug = 10010;
            Assert.Equal([mine], db.Exercises.Where(e => e.OwnerUserId != null).Select(e => e.Id).ToList());
            Assert.Equal(machineCrunch, db.UserDayExercises.Single().ExerciseId);
            Assert.Equal([mine, machineCrunch, barbellShrug],
                db.SetLogs.Where(s => s.UserId == user).Select(s => s.ExerciseId).OrderBy(i => i).ToList());
            Assert.Equal(machineCrunch, db.SetLogs.Single(s => s.UserId == other).ExerciseId);
            Assert.Equal(machineCrunch, db.PrAdjustments.Single().ExerciseId);
            Assert.Equal(barbellShrug, db.ExerciseBarSettings.Single().ExerciseId);
            var memory = db.LiveSetupMemories.Single();
            Assert.Equal((machineCrunch, barbellShrug), (memory.ExerciseId, memory.ReplacesExerciseId!.Value));
            Assert.Equal($"1,{machineCrunch},{mine},{barbellShrug}", db.WorkoutLogs.Single().ExerciseIds);
            var live = db.LiveWorkouts.Single();
            Assert.Equal($"{machineCrunch}", live.ExerciseIds);
            Assert.Equal(barbellShrug, live.CurrentExerciseId);
            Assert.Equal($"{barbellShrug},{mine}", live.SkippedExerciseIds);
            Assert.Equal($"{machineCrunch}", live.AddedExerciseIds);
            Assert.Equal($"{machineCrunch}:{mine},1:{barbellShrug}", live.SwappedExerciseIds);
            Assert.Equal($"{machineCrunch}:1:4,{mine}:0:3,{barbellShrug}:2:3", live.SetupSets);
        }

        var exercises = new ExerciseService(test);
        Assert.Single(await exercises.GetAvailableAsync(user, "machine crunch"));
        var created = await exercises.CreateAsync(user, "Sled push", MuscleGroup.Quads);
        Assert.True(created.Exercise!.Id > 10018);
    }

    [Fact] public void UpgradingFromTheFirstBatch_MovesAnOwnCaptainsChairToTheBuiltIn()
    {
        using var test = new TestDb();
        using (var db = test.CreateDbContext()) db.GetService<IMigrator>().Migrate("20261224125807_PrAdjustmentSides");
        var user = test.AddUser("alex");
        int own;
        using (var db = test.CreateDbContext())
        {
            var mine = new Exercise { Name = "captain's chair leg raise", MuscleGroup = MuscleGroup.Core, OwnerUserId = user };
            db.Exercises.Add(mine);
            db.SaveChanges();
            own = mine.Id;
            db.SetLogs.Add(new SetLog { UserId = user, ExerciseId = own, Date = Day, SetNumber = 1, Kind = SetKind.Working, Reps = 12 });
            db.WorkoutLogs.Add(new WorkoutLog { UserId = user, Date = Day, ExerciseIds = $"1,{own}" });
            db.SaveChanges();
        }

        using (var db = test.CreateDbContext()) db.Database.Migrate();

        using var after = test.CreateDbContext();
        Assert.False(after.Exercises.Any(e => e.OwnerUserId == user));
        Assert.Equal(20001, after.SetLogs.Single().ExerciseId);
        Assert.Equal("1,20001", after.WorkoutLogs.Single().ExerciseIds);
    }

    [Fact] public async Task RestoringAnOlderBackup_UsesTheBuiltInForASameNamedCustomExercise()
    {
        using var test = new TestDb();
        var user = test.AddUser("alex");
        using (var db = test.CreateDbContext())
        {
            // As a backup from before 0.29.0 holds it; the app no longer lets one be made
            var own = new Exercise { Name = "step-up", MuscleGroup = MuscleGroup.Quads, OwnerUserId = user };
            db.Exercises.Add(own);
            db.SaveChanges();
            db.SetLogs.Add(new SetLog { UserId = user, ExerciseId = own.Id, Date = Day, SetNumber = 1, Kind = SetKind.Working, Reps = 8, WeightKg = 12 });
            db.WorkoutLogs.Add(new WorkoutLog { UserId = user, Date = Day, ExerciseIds = $"{own.Id}" });
            db.SaveChanges();
        }
        var backup = new BackupService(test, "0.29.0");
        var file = new MemoryStream();
        await backup.WriteAsync(user, file);
        file.Position = 0;

        await backup.RestoreAsync(user, await backup.ReadAsync(user, file));

        using var after = test.CreateDbContext();
        Assert.False(after.Exercises.Any(e => e.OwnerUserId == user));
        Assert.Equal(10017, after.SetLogs.Single().ExerciseId);
        Assert.Equal("10017", after.WorkoutLogs.Single().ExerciseIds);
    }

    [Theory]
    [InlineData("EZ-Bar Curl", true)]
    [InlineData("Smith Machine Squat", true)]
    [InlineData("Barbell Shrug", true)]
    [InlineData("Decline Bench Press", true)]
    [InlineData("Machine Row", false)]
    [InlineData("Machine Hip Thrust", false)]
    [InlineData("Dumbbell Shrug", false)]
    public void TheBarToggle_FollowsTheName(string name, bool bar) => Assert.Equal(bar, BarWeight.UsesBar(name));

    [Fact] public void StepUps_StartAsOneSide_SidePlankDoesnt()
    {
        Assert.True(PerHand.IsOneSidedByDefault("Step-Up"));
        Assert.False(PerHand.IsOneSidedByDefault("Side Plank"));
    }
}
