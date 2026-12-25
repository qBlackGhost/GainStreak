using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Tests;

/// <summary>The one-time 1.0 badge reset: built, and switched off until the 1.0 update is agreed.</summary>
public class BadgeLaunchResetTests : IDisposable
{
    // 2027-03-01 is a Monday
    private static readonly DateOnly Mon = new(2027, 3, 1);
    private static DateOnly D(int n) => Mon.AddDays(n);

    private readonly TestDb _db = new();
    private readonly BadgeService _off;
    private readonly BadgeService _on;
    private readonly int _alice;

    public BadgeLaunchResetTests()
    {
        _off = new BadgeService(_db);
        _on = new BadgeService(_db, launchReset: true);
        _alice = _db.AddUser("alice");
    }

    public void Dispose() => _db.Dispose();

    private void Seed(Action<AppDbContext> change)
    {
        using var db = _db.CreateDbContext();
        change(db);
        db.SaveChanges();
    }

    private void Workouts(int from, int count) => Seed(db =>
        db.WorkoutLogs.AddRange(Enumerable.Range(from, count).Select(i => new WorkoutLog { UserId = _alice, Date = D(i) })));

    private void Lift(double kg, int day) => Seed(db => db.SetLogs.Add(new SetLog
    {
        UserId = _alice, ExerciseId = db.Exercises.Where(e => e.MuscleGroup == MuscleGroup.Chest).Min(e => e.Id), Date = D(day),
        SetNumber = 1, Kind = SetKind.Working, Reps = 5, WeightKg = kg,
    }));

    private List<EarnedBadge> Stored()
    {
        using var db = _db.CreateDbContext();
        return db.EarnedBadges.Where(e => e.UserId == _alice).ToList();
    }

    private DateOnly CountsFrom()
    {
        using var db = _db.CreateDbContext();
        return db.BadgeEvents.Single(e => e.UserId == _alice && e.Kind == BadgeService.ResetEvent).Date;
    }

    private async Task<BadgeProgress> Progress(string id, int day) =>
        (await _on.GetProgressAsync(_alice, D(day))).Single(p => p.Id == id);

    /// <summary>Badges from ten workouts, then the first start of 1.0 on day 20.</summary>
    private async Task ResetAfterTenWorkouts()
    {
        Workouts(0, 10);
        await _off.CheckAsync(_alice, D(15));
        await _off.TakeHistorySheetAsync(_alice);
        Assert.NotEmpty(Stored());
        await _on.CheckAsync(_alice, D(20));
    }

    /// <summary>Fails on purpose when the version becomes 1.0: decide on the reset then (docs/FUTURE_28_BACKLOG.md).</summary>
    [Fact] public void TheSwitch_IsOffBefore1_0_AndOnFromIt()
    {
        var version = typeof(BadgeService).Assembly.GetName().Version!;
        Assert.True(BadgeService.LaunchResetEnabled == version.Major >= 1,
            $"Version {version.ToString(3)} with the badge reset {(BadgeService.LaunchResetEnabled ? "on" : "off")}: see " +
            "\"Before the 1.0 App Store launch\" in docs/FUTURE_28_BACKLOG.md.");
    }

    [Fact] public async Task SwitchedOff_NothingIsWiped()
    {
        Workouts(0, 10);
        await _off.CheckAsync(_alice, D(15));
        var before = Stored().Count;

        await _off.CheckAsync(_alice, D(20));

        Assert.Equal(before, Stored().Count);
        using var db = _db.CreateDbContext();
        Assert.DoesNotContain(db.BadgeEvents.ToList(), e => e.Kind == BadgeService.ResetEvent);
    }

    [Fact] public async Task WipesOnce_AndTheHistoryNeverComesBack()
    {
        await ResetAfterTenWorkouts();
        Assert.Empty(Stored());
        Assert.Equal(D(20), CountsFrom());

        var next = await _on.CheckAsync(_alice, D(21));

        Assert.False(next.Backfilled);
        Assert.Empty(next.Unlocks);
        Assert.Empty(Stored());
        // Nothing shows as half earned either
        Assert.All(await _on.GetProgressAsync(_alice, D(21)), p => Assert.Equal((p.Id, false, 0d), (p.Id, p.Earned, p.Value)));
        Assert.Empty(await _on.GetReachedAsync(_alice, D(0), D(21)));
    }

    [Fact] public async Task NewWorkouts_EarnAgain_AndAreKept()
    {
        await ResetAfterTenWorkouts();
        Workouts(20, 10);

        var check = await _on.CheckAsync(_alice, D(29));

        Assert.Contains(check.Unlocks, u => u is { BadgeId: "century", Tier: 1 } && u.EarnedOn == D(29));
        Assert.Equal(10, (await Progress("century", 29)).Value);
        await _on.CheckAsync(_alice, D(30));
        Assert.Contains(Stored(), e => e.BadgeId == "century");
    }

    [Fact] public async Task TheStoredLongestStreak_DoesNotCount()
    {
        Seed(db => db.Users.First(u => u.Id == _alice).LongestStreak = 200);
        await ResetAfterTenWorkouts();

        await _on.CheckAsync(_alice, D(21));

        Assert.DoesNotContain(Stored(), e => e.BadgeId == "streak");
    }

    [Fact] public async Task APr_StillHasToBeatTheOldBest()
    {
        Lift(80, 0);
        Lift(90, 2);
        await _on.CheckAsync(_alice, D(20));
        Lift(85, 21);
        Assert.Equal(0, (await Progress("pr-breaker", 21)).Value);

        Lift(95, 22);

        Assert.Equal(1, (await Progress("pr-breaker", 22)).Value);
    }

    [Fact] public async Task AWorkoutBeforeTheUpdateThatDay_IsHistory()
    {
        Workouts(0, 21);                                                          // the last one on day 20

        await _on.CheckAsync(_alice, D(20));

        Assert.Equal(D(21), CountsFrom());
        Assert.Equal(0, (await Progress("century", 20)).Value);
    }

    [Fact] public async Task ANewAccount_KeepsItsFirstWorkout_AndSeesNoSheet()
    {
        Seed(db => db.Users.First(u => u.Id == _alice).CreatedAt = D(20).ToDateTime(new TimeOnly(12, 0), DateTimeKind.Local).ToUniversalTime());
        Workouts(20, 1);

        await _on.CheckAsync(_alice, D(20));

        Assert.Null(await _on.TakeHistorySheetAsync(_alice));
        Assert.Equal(1, (await Progress("century", 20)).Value);
    }

    [Fact] public async Task TheSheet_ComesOnce_ForSomeoneWhoHadBadges()
    {
        await ResetAfterTenWorkouts();

        var sheet = await _on.TakeHistorySheetAsync(_alice);

        Assert.Equal((0, false, true), (sheet!.Count, sheet.Recounted, sheet.Reset));
        Assert.Empty(sheet.Changes);
        Assert.Null(await _on.TakeHistorySheetAsync(_alice));
        await _on.CheckAsync(_alice, D(21));
        Assert.Null(await _on.TakeHistorySheetAsync(_alice));
    }

    [Fact] public async Task OnlyInvitesAfterTheReset_CountForRecruiter()
    {
        await _off.RecordAcceptedInvitesAsync(_alice, 2, D(5));
        await _on.CheckAsync(_alice, D(20));
        await _on.RecordAcceptedInvitesAsync(_alice, 2, D(21));
        await _on.CheckAsync(_alice, D(21));
        Assert.DoesNotContain(Stored(), e => e.BadgeId == "recruiter");

        await _on.RecordAcceptedInvitesAsync(_alice, 3, D(22));
        await _on.CheckAsync(_alice, D(22));

        Assert.Contains(Stored(), e => e.BadgeId == "recruiter");
    }

    [Fact] public async Task LeaderboardWeeks_FinishedBefore_DoNotCount()
    {
        await _off.RecordWeekResultAsync(_alice, D(7), first: true);              // ended on day 13
        await _on.CheckAsync(_alice, D(20));
        Assert.Equal(0, (await Progress("top-of-the-board", 30)).Value);

        await _on.RecordWeekResultAsync(_alice, D(21), first: true);

        Assert.Equal(1, (await Progress("top-of-the-board", 30)).Value);
    }

    [Theory]
    [InlineData("century", null)]
    [InlineData(BadgeService.NoFeatured, BadgeService.NoFeatured)]
    public async Task AFeaturedBadge_IsCleared_ButNoneStays(string before, string? after)
    {
        await _off.SetFeaturedAsync(_alice, before);

        await ResetAfterTenWorkouts();

        using var db = _db.CreateDbContext();
        Assert.Equal(after, db.UserProfiles.Single(p => p.UserId == _alice).FeaturedBadge);
    }

    [Fact] public async Task ABackupFromBefore1_0_IsWipedAgain()
    {
        await ResetAfterTenWorkouts();
        Seed(db =>                                                                // what restoring an old backup leaves
        {
            db.BadgeEvents.RemoveRange(db.BadgeEvents.Where(e => e.UserId == _alice));
            db.EarnedBadges.Add(new EarnedBadge { UserId = _alice, BadgeId = "century", Tier = 1, EarnedOn = D(9) });
        });

        await _on.CheckAsync(_alice, D(40));

        Assert.Empty(Stored());
        Assert.Equal(D(40), CountsFrom());
    }
}
