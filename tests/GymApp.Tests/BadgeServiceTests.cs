using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Tests;

/// <summary>Phase 25b: storing badges. Real migrations on in-memory SQLite.</summary>
public class BadgeServiceTests : IDisposable
{
    // 2027-03-01 is a Monday
    private static readonly DateOnly Mon = new(2027, 3, 1);
    private static DateOnly D(int n) => Mon.AddDays(n);

    private readonly TestDb _db = new();
    private readonly BadgeService _svc;
    private readonly int _alice;

    public BadgeServiceTests()
    {
        _svc = new BadgeService(_db);
        _alice = _db.AddUser("alice");
    }

    public void Dispose() => _db.Dispose();

    private void Seed(Action<AppDbContext> change)
    {
        using var db = _db.CreateDbContext();
        change(db);
        db.SaveChanges();
    }

    private void Workouts(int from, int count, int? gymId = null) => Seed(db =>
        db.WorkoutLogs.AddRange(Enumerable.Range(from, count).Select(i => new WorkoutLog { UserId = _alice, Date = D(i), GymId = gymId })));

    private List<EarnedBadge> Stored()
    {
        using var db = _db.CreateDbContext();
        return db.EarnedBadges.Where(e => e.UserId == _alice).ToList();
    }

    [Fact] public async Task FirstCheck_StoresTheHistoryQuietly_AndFlagsTheSheetOnce()
    {
        Workouts(0, 10);

        var check = await _svc.CheckAsync(_alice, D(20));

        Assert.True(check.Backfilled);
        Assert.Empty(check.Unlocks);
        var century = Assert.Single(Stored(), e => e.BadgeId == "century");
        Assert.Equal(1, century.Tier);
        Assert.Equal(D(9), century.EarnedOn);
        Assert.All(Stored(), e => Assert.NotNull(e.SeenAt));
        Assert.Empty(await _svc.GetUnseenAsync(_alice));
        var sheet = await _svc.TakeHistorySheetAsync(_alice);
        Assert.Equal((Stored().Count, false), (sheet!.Count, sheet.Recounted));
        Assert.Empty(sheet.Changes);
        Assert.Null(await _svc.TakeHistorySheetAsync(_alice));
    }

    [Fact] public async Task FirstCheck_WithNoHistory_HasNoSheet_AndTheNextBadgeIsAnUnlock()
    {
        await _svc.CheckAsync(_alice, D(0));
        Assert.Null(await _svc.TakeHistorySheetAsync(_alice));

        Workouts(0, 10);
        var check = await _svc.CheckAsync(_alice, D(10));

        Assert.False(check.Backfilled);
        Assert.Contains(check.Unlocks, u => u is { BadgeId: "century", Tier: 1 });
        Assert.Contains(await _svc.GetUnseenAsync(_alice), u => u.BadgeId == "century");
    }

    [Fact] public async Task ATierClimb_IsAnUnlock_UntilSeen()
    {
        Workouts(0, 10);
        await _svc.CheckAsync(_alice, D(100));
        Workouts(10, 40);

        var check = await _svc.CheckAsync(_alice, D(100));

        var unlock = Assert.Single(check.Unlocks, u => u.BadgeId == "century");
        Assert.Equal(2, unlock.Tier);
        Assert.Equal(D(49), unlock.EarnedOn);
        await _svc.MarkSeenAsync(_alice, ["century"]);
        Assert.DoesNotContain(await _svc.GetUnseenAsync(_alice), u => u.BadgeId == "century");
        Assert.DoesNotContain((await _svc.CheckAsync(_alice, D(100))).Unlocks, u => u.BadgeId == "century");   // nothing new
    }

    [Fact] public async Task DeletingTheLogs_KeepsTheBadge()
    {
        Workouts(0, 10);
        await _svc.CheckAsync(_alice, D(20));
        Seed(db => db.WorkoutLogs.RemoveRange(db.WorkoutLogs.Where(w => w.UserId == _alice)));

        await _svc.CheckAsync(_alice, D(20));

        Assert.Equal(1, Assert.Single(Stored(), e => e.BadgeId == "century").Tier);
        var progress = (await _svc.GetProgressAsync(_alice, D(20))).Single(p => p.Id == "century");
        Assert.True(progress.Earned);
        Assert.Equal(1, progress.Tier);
        Assert.Equal(0, progress.Value);
    }

    [Fact] public async Task AOneTimeBadge_IsStoredWithTierZero()
    {
        await _svc.CheckAsync(_alice, new DateOnly(2027, 1, 1));
        Seed(db => db.WorkoutLogs.Add(new WorkoutLog { UserId = _alice, Date = new DateOnly(2027, 1, 1) }));

        var check = await _svc.CheckAsync(_alice, new DateOnly(2027, 1, 2));

        Assert.Contains(check.Unlocks, u => u is { BadgeId: "fresh-start", Tier: 0 });
    }

    [Fact] public async Task Sets_WeighIns_AndLegs_ReachTheRules()
    {
        int legs = 0, chest = 0;
        Seed(db =>
        {
            legs = db.Exercises.First(e => e.MuscleGroup == MuscleGroup.Quads).Id;
            chest = db.Exercises.First(e => e.MuscleGroup == MuscleGroup.Chest).Id;
            db.WeightLogs.Add(new WeightLog { UserId = _alice, Date = D(0), WeightKg = 80 });
            db.SetLogs.Add(new SetLog { UserId = _alice, ExerciseId = chest, Date = D(1), SetNumber = 1, Kind = SetKind.Working, Reps = 5, WeightKg = 100 });
            foreach (var week in new[] { 0, 7, 14, 21 })
                db.SetLogs.Add(new SetLog { UserId = _alice, ExerciseId = legs, Date = D(week + 2), SetNumber = 1, Kind = SetKind.Working, Reps = 5, WeightKg = 60 });
        });

        var progress = (await _svc.GetProgressAsync(_alice, D(30))).ToDictionary(p => p.Id);

        Assert.Equal(1, progress["bodyweight-club"].Tier);        // 100 kg at 80 kg body weight
        Assert.True(progress["triple-digits"].Earned);
        Assert.Equal(1, progress["never-skip-leg-day"].Tier);     // four weeks in a row
    }

    // --- the 0.28.0 recount ---

    /// <summary>A phone that stored badges before 0.28.0: backfilled, no rules marker.</summary>
    private void OldPhone(params (string Id, int Tier)[] badges) => Seed(db =>
    {
        db.Users.Single(u => u.Id == _alice).BadgesBackfilled = true;
        db.EarnedBadges.AddRange(badges.Select(b => new EarnedBadge
            { UserId = _alice, BadgeId = b.Id, Tier = b.Tier, EarnedOn = D(1), SeenAt = b.Id == "century" ? null : DateTime.UtcNow }));
    });

    private void Lift(int exercise, double kg, int reps, int day) => Seed(db => db.SetLogs.Add(new SetLog
        { UserId = _alice, ExerciseId = exercise, Date = D(day), SetNumber = 1, Kind = SetKind.Working, Reps = reps, WeightKg = kg }));

    private int Exercise(MuscleGroup group)
    {
        using var db = _db.CreateDbContext();
        return db.Exercises.Where(e => e.MuscleGroup == group && e.Id != BadgeSet.DeadliftExerciseId).Min(e => e.Id);
    }

    [Fact] public async Task TheRecount_ReplaysOnlyTheChangedBadges_AndSaysWhatMoved()
    {
        // Heavy Lifter was an Elephant thanks to a leg press, which also gave Triple Digits
        OldPhone(("heavy-lifter", 2), ("triple-digits", 0), ("century", 1), ("completion", 0));
        Lift(Exercise(MuscleGroup.Quads), 210, 40, 2);               // 8,400 kg on legs
        Lift(Exercise(MuscleGroup.Chest), 80, 20, 3);                // 1,600 kg upper

        var check = await _svc.CheckAsync(_alice, D(20));

        Assert.True(check.Backfilled);
        Assert.Empty(check.Unlocks);
        var stored = Stored().ToDictionary(e => e.BadgeId);
        Assert.Equal(1, stored["heavy-lifter"].Tier);
        Assert.Equal(1, stored["leg-heavy-lifter"].Tier);
        Assert.True(stored.ContainsKey("leg-triple-digits"));
        Assert.False(stored.ContainsKey("triple-digits"));
        Assert.Equal(1, stored["century"].Tier);                     // no logs left for it: kept
        Assert.True(stored.ContainsKey("completion"));
        Assert.Empty(await _svc.GetUnseenAsync(_alice));             // no unlock sheets, the pending one included

        var sheet = (await _svc.TakeHistorySheetAsync(_alice))!;
        Assert.True(sheet.Recounted);
        Assert.Equal(stored.Count, sheet.Count);
        Assert.Contains(new BadgeChange("leg-heavy-lifter", null, 1), sheet.Changes);
        Assert.Contains(new BadgeChange("heavy-lifter", 2, 1), sheet.Changes);
        Assert.Equal(new BadgeChange("triple-digits", 0, null), sheet.Changes[^1]);
        Assert.Null(sheet.Changes[0].OldTier);                       // new ones first
        Assert.DoesNotContain(sheet.Changes, c => c.BadgeId is "century" or "completion");
        Assert.Null(await _svc.TakeHistorySheetAsync(_alice));
    }

    [Fact] public async Task TheRecount_RunsOnce_AndTheSameTierKeepsItsDate()
    {
        OldPhone(("heavy-lifter", 1));
        Lift(Exercise(MuscleGroup.Chest), 80, 20, 5);

        await _svc.CheckAsync(_alice, D(20));
        Assert.Equal(D(1), Assert.Single(Stored(), e => e.BadgeId == "heavy-lifter").EarnedOn);
        await _svc.TakeHistorySheetAsync(_alice);
        Seed(db => db.SetLogs.RemoveRange(db.SetLogs.Where(s => s.UserId == _alice)));

        var again = await _svc.CheckAsync(_alice, D(20));

        Assert.False(again.Backfilled);
        Assert.Single(Stored(), e => e.BadgeId == "heavy-lifter");   // earned badges are kept again
        Assert.Null(await _svc.TakeHistorySheetAsync(_alice));
    }

    [Fact] public async Task AFirstCheck_NeverRecountsLater()
    {
        Lift(Exercise(MuscleGroup.Chest), 80, 20, 0);
        await _svc.CheckAsync(_alice, D(1));
        Seed(db => db.SetLogs.RemoveRange(db.SetLogs.Where(s => s.UserId == _alice)));

        Assert.False((await _svc.CheckAsync(_alice, D(2))).Backfilled);
        Assert.Single(Stored(), e => e.BadgeId == "heavy-lifter");
    }

    [Fact] public async Task AnAwardedBadge_IsNotRecountedAway()
    {
        await _svc.AwardAsync(_alice, "heavy-lifter", 3);
        await _svc.CheckAsync(_alice, D(1));
        Assert.Equal(3, Assert.Single(Stored(), e => e.BadgeId == "heavy-lifter").Tier);
    }

    [Fact] public async Task HealthWeighIns_CountFromTheDayTheAccountStarted()
    {
        Seed(db =>
        {
            db.Users.Single(u => u.Id == _alice).CreatedAt = D(14).ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
            db.WeightLogs.AddRange(Enumerable.Range(0, 5)
                .Select(w => new WeightLog { UserId = _alice, Date = D(w * 7), WeightKg = 80, FromHealth = true }));
        });

        var habit = (await _svc.GetProgressAsync(_alice, D(40))).Single(p => p.Id == "weigh-in-habit");

        Assert.Equal(3, habit.Value);                                 // weeks 3 to 5; the imported past adds nothing
    }

    private (int Mine, int Custom) Gyms()
    {
        int mine = 0, custom = 0;
        Seed(db =>
        {
            var city = new City { OsmType = OsmElementType.Relation, OsmId = 1, Name = "Timișoara" };
            var osm = new Gym { City = city, Name = "Iron", OsmType = OsmElementType.Node, OsmId = 42 };
            var own = new Gym { City = city, Name = "Garage", OwnerUserId = _alice };
            db.Gyms.AddRange(osm, own);
            db.SaveChanges();
            (mine, custom) = (osm.Id, own.Id);
        });
        return (mine, custom);
    }

    private static FriendCheckIn FriendAt(int gymId, DateOnly date, bool custom = false) =>
        new(7, "mara", gymId, "Iron", null, null, null, null, null, custom, date);

    [Fact] public async Task WeGoJim_FriendDaysAreKept_AfterTheCheckInsAreGone()
    {
        var (gym, custom) = Gyms();
        Workouts(0, 2, gym);
        Workouts(2, 1, custom);

        await _svc.CheckAsync(_alice, D(5), [FriendAt(gym, D(0)), FriendAt(gym, D(1)), FriendAt(gym, D(4)), FriendAt(custom, D(2), custom: true)]);
        var later = await _svc.GetProgressAsync(_alice, D(60));       // no check-ins passed any more

        var weGoJim = later.Single(p => p.Id == "we-go-jim");
        Assert.Equal(2, weGoJim.Value);
        Assert.Equal(1, weGoJim.Tier);
    }

    [Fact] public async Task WeekResults_AreStoredOncePerWeek()
    {
        await _svc.RecordWeekResultAsync(_alice, D(0), first: true);
        await _svc.RecordWeekResultAsync(_alice, D(0), first: false);   // the same week again: ignored
        await _svc.RecordWeekResultAsync(_alice, D(7), first: false);

        Assert.True(await _svc.HasWeekResultAsync(_alice, D(7)));
        Assert.False(await _svc.HasWeekResultAsync(_alice, D(14)));
        var top = (await _svc.GetProgressAsync(_alice, D(30))).Single(p => p.Id == "top-of-the-board");
        Assert.Equal(1, top.Value);
    }

    [Fact] public async Task AnotherUsersData_DoesNotCount()
    {
        var bob = _db.AddUser("bob");
        Seed(db => db.WorkoutLogs.AddRange(Enumerable.Range(0, 10).Select(i => new WorkoutLog { UserId = bob, Date = D(i) })));

        await _svc.CheckAsync(_alice, D(20));

        Assert.DoesNotContain(Stored(), e => e.BadgeId == "century");
    }

    [Fact] public async Task ShareBadges_DefaultsToOn()
    {
        Seed(db => db.UserProfiles.Add(new UserProfile { UserId = _alice }));
        using var db = _db.CreateDbContext();
        var profile = await db.UserProfiles.SingleAsync(p => p.UserId == _alice);
        Assert.True(profile.ShareBadges);
        Assert.Null(profile.FeaturedBadge);
    }
}
