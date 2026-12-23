using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using GymApp.Services;
using GymApp.Social;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace GymApp.Tests;

/// <summary>The weekly recap's rules (0.28.0): the muscle map counts exercises per day, the levels, the ring and the wording.</summary>
public class RecapRuleTests
{
    private static readonly DateOnly Mon = new(2026, 11, 23);
    private static DateOnly D(int day) => Mon.AddDays(day);
    private static MuscleSet S(int day, int exercise, Muscle m, SetKind kind = SetKind.Working) => new(D(day), exercise, m, kind);

    [Fact] public void TheMap_CountsEachExerciseOncePerDay_ForItsOneMuscle()
    {
        MuscleSet[] sets =
        [
            S(0, 8, Muscle.Back), S(0, 8, Muscle.Back), S(0, 8, Muscle.Back),   // three sets of one exercise: 1
            S(0, 9, Muscle.Back),                                              // a second back exercise that day: 2
            S(3, 9, Muscle.Back),                                              // the same exercise on another day: 3
            S(1, 1, Muscle.Chest, SetKind.Warmup),                             // warm-ups never count
            S(2, 1, Muscle.Chest, SetKind.Drop),                               // a drop set counts
            S(7, 1, Muscle.Chest),                                             // next week
        ];
        var map = MuscleMap.Count(sets, Mon, D(6));
        Assert.Equal(3, map.Muscles.Single(m => m.Muscle == Muscle.Back).Count);
        Assert.Equal(1, map.Muscles.Single(m => m.Muscle == Muscle.Chest).Count);
        Assert.Equal(4, map.Exercises);
        Assert.Equal(2, map.Trained);
        Assert.Equal(11, map.Total);
        Assert.Equal(Muscle.Back, map.Muscles[0].Muscle);   // most-trained first
    }

    [Fact] public void TheMap_CountsHelperMusclesHalf_ForBuiltInExercisesOnly()
    {
        MuscleSet B(int day, int exercise, Muscle m, string name) => new(D(day), exercise, m, SetKind.Working, name, true);
        var map = MuscleMap.Count(
        [
            B(0, 1, Muscle.Chest, "Bench Press"),            // helpers: Shoulders, Triceps
            B(1, 13, Muscle.Shoulders, "Overhead Press"),    // helper: Triceps
            B(2, 13, Muscle.Shoulders, "Overhead Press"),
            S(3, 1, Muscle.Chest),                           // not built-in (a custom exercise with a clashing id): no helpers
        ], Mon, D(6));
        var triceps = map.Of(Muscle.Triceps)!;
        Assert.Equal(1.5, triceps.Count);                    // three helper days
        Assert.Equal(0, triceps.Primary);
        Assert.All(triceps.Work, w => Assert.True(w.Secondary));
        Assert.Equal(new[] { "Bench Press", "Overhead Press", "Overhead Press" }, triceps.Work.Select(w => w.Name));
        Assert.Equal(2.5, map.Of(Muscle.Shoulders)!.Count);  // two main days and half a bench day
        Assert.Equal(2, map.Of(Muscle.Chest)!.Count);
        Assert.Equal(4, map.Exercises);                      // "exercises done" ignores helpers
        Assert.Equal(MuscleLevel.Half, map.LevelOf(Muscle.Shoulders));
    }

    [Fact] public void HelperMuscles_AreListedOncePerExercise()
    {
        foreach (var id in ExerciseGuide.ById.Keys)
            Assert.Equal(SecondaryMuscles.For(id).Count, SecondaryMuscles.For(id).Distinct().Count());
        Assert.Empty(SecondaryMuscles.For(5));      // Cable Fly: an isolation lift
        Assert.Empty(SecondaryMuscles.For(999));    // custom
    }

    [Theory]
    [InlineData(0, 4, MuscleLevel.None)]
    [InlineData(1, 4, MuscleLevel.UnderHalf)]
    [InlineData(2, 4, MuscleLevel.Half)]
    [InlineData(3, 4, MuscleLevel.Half)]
    [InlineData(4, 4, MuscleLevel.OnTarget)]
    [InlineData(5, 4, MuscleLevel.OnTarget)]
    [InlineData(1, 3, MuscleLevel.UnderHalf)]
    [InlineData(2, 3, MuscleLevel.Half)]
    [InlineData(1, 2, MuscleLevel.Half)]
    public void Levels_FollowTheTarget(int count, int target, MuscleLevel level) => Assert.Equal(level, MuscleMap.LevelOf(count, target));

    [Fact] public void WeeklyTargets_AreTheAppsGuide()
    {
        foreach (var m in new[] { Muscle.Chest, Muscle.Back, Muscle.Quads, Muscle.Hamstrings, Muscle.Glutes })
            Assert.Equal(4, MuscleMap.WeekTarget(m));
        Assert.Equal(3, MuscleMap.WeekTarget(Muscle.Shoulders));
        foreach (var m in new[] { Muscle.Biceps, Muscle.Triceps, Muscle.Core, Muscle.Calves, Muscle.Forearms })
            Assert.Equal(2, MuscleMap.WeekTarget(m));
    }

    [Fact] public void TheRing_CountsDoneAndMadeUp_VacationLeavesThePlan()
    {
        var ring = WeeklyRecap.Ring([
            new(D(0), DayOutcome.Done), new(D(1), DayOutcome.Graced), new(D(3), DayOutcome.Missed), new(D(4), DayOutcome.Frozen)]);
        Assert.Equal(new WeekRing(2, 3, 1), ring);
        Assert.True(WeeklyRecap.Ring([new(D(0), DayOutcome.Frozen)]).AllVacation);
        Assert.Equal("0", WeeklyRecap.RingText(new WeekRing(0, 0, 4)));
        Assert.Equal("VACATION", WeeklyRecap.RingCaption(new WeekRing(0, 0, 4), false));
        Assert.Equal("SO FAR", WeeklyRecap.RingCaption(new WeekRing(3, 4, 0), true));
        Assert.Equal("DONE", WeeklyRecap.RingCaption(new WeekRing(3, 4, 0), false));
    }

    [Fact] public void Headlines()
    {
        Assert.Equal("Every training day done", WeeklyRecap.Headline(new(4, 4, 0), false, false, false));
        Assert.Equal("On vacation all week", WeeklyRecap.Headline(new(0, 0, 4), false, false, false));
        Assert.Equal("No workouts this week", WeeklyRecap.Headline(new(0, 4, 0), false, false, false));
        Assert.Equal("3 of 4 training days done", WeeklyRecap.Headline(new(3, 4, 0), false, false, false));
        Assert.Equal("3 done, today to go", WeeklyRecap.Headline(new(3, 4, 0), true, true, false));
        Assert.Equal("A strong start", WeeklyRecap.Headline(new(2, 3, 0), true, true, true));
        Assert.Equal("2 of 4 done so far", WeeklyRecap.Headline(new(2, 4, 0), true, false, false));
    }

    [Fact] public void Dates_AndWhen()
    {
        Assert.Equal("23 – 29 Nov 2026", WeeklyRecap.RangeText(Mon));
        Assert.Equal("30 Nov – 6 Dec 2026", WeeklyRecap.RangeText(new DateOnly(2026, 11, 30)));
        Assert.Equal("28 Dec 2026 – 3 Jan 2027", WeeklyRecap.RangeText(new DateOnly(2026, 12, 28)));
        Assert.Equal("23–29 NOV", WeeklyRecap.ShortRangeText(Mon));
        var today = new DateOnly(2026, 12, 4);
        var first = new DateOnly(2026, 9, 7);
        Assert.Equal("This week · so far", WeeklyRecap.WhenText(new DateOnly(2026, 11, 30), today, first));
        Assert.Equal("Last week", WeeklyRecap.WhenText(Mon, today, first));
        Assert.Null(WeeklyRecap.WhenText(Mon.AddDays(-7), today, first));
        Assert.Equal("Your first week · so far", WeeklyRecap.WhenText(new DateOnly(2026, 11, 30), today, new DateOnly(2026, 11, 30)));
        Assert.Equal(new DateOnly(2026, 11, 30), WeeklyRecap.FirstMonday(null, today));
        Assert.Equal(Mon, WeeklyRecap.FirstMonday(D(3), today));
    }

    [Fact] public void HomeLine_HasWorkoutsAndPrs_NoKilograms()
    {
        Assert.Equal("3 of 4 workouts · 2 PRs so far", WeeklyRecap.HomeLine(new(3, 4, 0), 2));
        Assert.Equal("1 of 4 workouts · 1 PR so far", WeeklyRecap.HomeLine(new(1, 4, 0), 1));
        Assert.Equal("0 of 4 workouts so far", WeeklyRecap.HomeLine(new(0, 4, 0), 0));
        Assert.Equal("On vacation", WeeklyRecap.HomeLine(new(0, 0, 4), 0));
    }

    [Fact] public void TheLastWeekCard_ShowsOnMondayAndTuesday_UntilClosed()
    {
        var first = new DateOnly(2026, 9, 7);
        var monday = new DateOnly(2026, 11, 30);
        Assert.True(WeeklyRecap.ShowsLastWeekCard(monday, first, null));
        Assert.True(WeeklyRecap.ShowsLastWeekCard(monday.AddDays(1), first, Mon.AddDays(-7)));   // an older week's was closed
        Assert.False(WeeklyRecap.ShowsLastWeekCard(monday.AddDays(2), first, null));             // Wednesday
        Assert.False(WeeklyRecap.ShowsLastWeekCard(monday, first, Mon));                         // closed for last week
        Assert.False(WeeklyRecap.ShowsLastWeekCard(monday, monday, null));                       // started this week
    }

    [Fact] public void Volume_LeavesWarmupsOut()
    {
        var (kg, sets) = WeeklyRecap.Volume([
            new SetEntry(Mon, 1, SetKind.Warmup, 10, 40), new SetEntry(Mon, 2, SetKind.Working, 5, 100), new SetEntry(Mon, 3, SetKind.Drop, 10, 60)]);
        Assert.Equal(1100, kg);
        Assert.Equal(2, sets);
        Assert.Equal("1,100 kg lifted · 2 sets", WeeklyRecap.VolumeText(kg, sets));
        Assert.Null(WeeklyRecap.VolumeText(0, 0));
        Assert.Equal("82.5 kg × 6", WeeklyRecap.SetText(82.5, 6));
        Assert.Equal("BW × 60", WeeklyRecap.SetText(0, 60));
    }

    [Fact] public void DayPreviewWording()
    {
        Assert.Equal("Legs · checked in", RecapDayText.Subtitle(true, "Legs", 0, false));
        Assert.Equal("Workout · 3 exercises you picked · checked in", RecapDayText.Subtitle(true, null, 3, false));
        Assert.Equal("Cardio · checked in", RecapDayText.Subtitle(true, null, 0, true));
        Assert.Equal("Sets logged, not checked in", RecapDayText.Subtitle(false, null, 0, false));
        Assert.Equal("2 sets + 1 drop", RecapDayText.SetsText(2, 1));
        Assert.Equal("4 sets", RecapDayText.SetsText(4, 0));
        Assert.Equal("Volume · 12 sets · 2 warm-ups not counted", RecapDayText.VolumeLine(12, 2));
    }

    [Fact] public void APastWeeksRow_IsJudgedAsOfToday()
    {
        var chips = WeekRow.BuildWeek(Mon, [new(D(0), DayOutcome.Done), new(D(2), DayOutcome.Pending)], new DateOnly(2026, 12, 4));
        Assert.Equal(WeekChipKind.Done, chips[0].Kind);
        Assert.Equal(WeekChipKind.Missed, chips[2].Kind);   // owed, in the past
        Assert.Equal(WeekChipKind.Rest, chips[1].Kind);
        Assert.All(chips, c => Assert.False(c.IsToday));
    }
}

/// <summary>The recap service over a database: a week's numbers, the day preview, Home's card and the saved workout name.</summary>
public class RecapServiceTests : IDisposable
{
    private const int Bench = 1, Pulldown = 8, Row = 9, Rdl = 32;
    private static readonly DateOnly Mon = new(2026, 11, 23);
    private static readonly DateOnly Today = new(2026, 12, 4);
    private static DateOnly D(int day) => Mon.AddDays(day);
    private readonly TestDb _db = new();
    private readonly int _alice;
    private readonly List<int> _days;

    public RecapServiceTests()
    {
        _alice = _db.AddUser("alice");
        _days = _db.AddSplit(_alice, ("Push", DayOfWeek.Monday), ("Pull", DayOfWeek.Tuesday), ("Legs", DayOfWeek.Thursday));
        using var db = _db.CreateDbContext();
        db.UserSchedules.Add(new UserSchedule { UserId = _alice, EffectiveFrom = D(-7), WeekPattern = "WWRWRRR" });
        // The week before, all done: a baseline on the bench and the row
        Set(db, -7, Bench, 1, SetKind.Working, 6, 80);
        Set(db, -6, Row, 1, SetKind.Working, 8, 65);
        db.WorkoutLogs.Add(new WorkoutLog { UserId = _alice, Date = D(-7), SplitDayId = _days[0] });
        db.WorkoutLogs.Add(new WorkoutLog { UserId = _alice, Date = D(-6), SplitDayId = _days[1] });
        db.WorkoutLogs.Add(new WorkoutLog { UserId = _alice, Date = D(-4), SplitDayId = _days[2] });
        // The week: Mon bench PR (with a warm-up), Tue two back exercises, Thu missed, Sat sets without a check-in
        db.WorkoutLogs.Add(new WorkoutLog { UserId = _alice, Date = D(0), SplitDayId = _days[0], Name = "Push" });
        Set(db, 0, Bench, 1, SetKind.Warmup, 10, 40);
        Set(db, 0, Bench, 2, SetKind.Working, 6, 82.5);
        Set(db, 0, Bench, 3, SetKind.Drop, 10, 60);
        db.WorkoutLogs.Add(new WorkoutLog { UserId = _alice, Date = D(1), SplitDayId = _days[1] });   // an old log: no name saved
        Set(db, 1, Row, 1, SetKind.Working, 8, 60);
        Set(db, 1, Pulldown, 2, SetKind.Working, 10, 50);
        Set(db, 5, Rdl, 1, SetKind.Working, 8, 100);
        db.PointsEntries.AddRange(
            new PointsEntry { UserId = _alice, Date = D(0), Amount = 20, Reason = PointsReason.Workout, DedupKey = "a" },
            new PointsEntry { UserId = _alice, Date = D(1), Amount = 20, Reason = PointsReason.Workout, DedupKey = "b" },
            new PointsEntry { UserId = _alice, Date = D(7), Amount = 20, Reason = PointsReason.Workout, DedupKey = "c" });
        db.SaveChanges();
    }

    private void Set(AppDbContext db, int day, int exercise, int n, SetKind kind, int reps, double kg) =>
        db.SetLogs.Add(new SetLog { UserId = _alice, ExerciseId = exercise, Date = D(day), SetNumber = n, Kind = kind, Reps = reps, WeightKg = kg });

    public void Dispose() => _db.Dispose();

    private RecapService Service() => new(_db);

    [Fact] public async Task AWeek_HasItsRingMapPrsVolumeAndPoints()
    {
        var week = await Service().GetWeekAsync(_alice, D(3), Today);
        Assert.Equal(Mon, week.Monday);
        Assert.Equal(new WeekRing(2, 3, 0), week.Ring);   // Mon, Tue done; Thu missed
        Assert.False(week.IsCurrent);
        Assert.Equal(D(-7), week.FirstMonday);
        Assert.Equal(4, week.Muscles.Exercises);          // bench, row, pulldown, RDL
        Assert.Equal(2, week.Muscles.Muscles.Single(m => m.Muscle == Muscle.Back).Count);
        Assert.Equal(MuscleLevel.Half, week.Muscles.LevelOf(Muscle.Back));
        Assert.Equal(MuscleLevel.UnderHalf, week.Muscles.LevelOf(Muscle.Chest));
        var pr = Assert.Single(week.Prs);                 // the row went down, the RDL is a first time
        Assert.Equal(("Bench Press", 82.5, 6, 80.0, 6), (pr.ExerciseName, pr.WeightKg, pr.Reps, pr.BeatWeightKg!.Value, pr.BeatReps!.Value));
        Assert.Equal(6 * 82.5 + 10 * 60 + 8 * 60 + 10 * 50 + 8 * 100, week.VolumeKg);
        Assert.Equal(5, week.Sets);
        Assert.Equal(40, week.Points);
        Assert.True(week.Days[0].CanOpen);
        Assert.True(week.Days[5].CanOpen && !week.Days[5].HasWorkout);   // sets, no check-in
        Assert.False(week.Days[3].CanOpen);                              // missed, nothing logged
        Assert.Equal(WeekChipKind.Missed, week.Days[3].Kind);
        Assert.Contains(week.Badges, b => b.Id == "pr-breaker" && b.On == D(0));   // the first PR ever
    }

    [Fact] public async Task TheFirstWeek_ComesFirst_AndAnEmptyWeekMapsNothing()
    {
        var first = await Service().GetWeekAsync(_alice, D(-7), Today);
        Assert.True(first.IsFirstWeek);
        Assert.Empty(first.Prs);   // baselines only
        var empty = await Service().GetWeekAsync(_alice, D(7), Today);
        Assert.True(empty.Muscles.IsEmpty);
        Assert.True(empty.IsCurrent);
    }

    [Fact] public async Task TheDayPreview_HasTheSavedNameOrTheSplitDays()
    {
        var push = (await Service().GetDayAsync(_alice, D(0)))!;
        Assert.Equal("Push · checked in", push.Subtitle);
        var bench = Assert.Single(push.Exercises);
        Assert.Equal((1, 1, 82.5, 6), (bench.WorkingSets, bench.DropSets, bench.BestKg, bench.BestReps));
        Assert.Equal(1, push.Warmups);
        Assert.Equal(2, push.Sets);
        Assert.Single(push.Prs);

        Assert.Equal("Pull · checked in", (await Service().GetDayAsync(_alice, D(1)))!.Subtitle);   // no name saved: the day's
        Assert.Equal("Sets logged, not checked in", (await Service().GetDayAsync(_alice, D(5)))!.Subtitle);
        Assert.Null(await Service().GetDayAsync(_alice, D(3)));
    }

    [Fact] public async Task ClosingTheCard_IsKept()
    {
        Assert.Null(await Service().GetCardClosedWeekAsync(_alice));
        await Service().CloseCardAsync(_alice, Mon);
        Assert.Equal(Mon, await Service().GetCardClosedWeekAsync(_alice));
    }

    [Fact] public async Task ACheckIn_SavesTheSplitDaysName()
    {
        var bob = _db.AddUser("bob");
        var today = AppClock.Today;
        _db.ReadyToCheckIn(bob, today);
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        Assert.True((await workouts.LogTodayAsync(bob, today: today)).Success);
        using var db = _db.CreateDbContext();
        Assert.Equal("Full body", db.WorkoutLogs.Single(w => w.UserId == bob).Name);
    }
}

/// <summary>The RecapWorkoutName migration names old split-day logs after their split day, and backups carry the name.</summary>
public class RecapMigrationTests
{
    [Fact] public void OldLogs_TakeTheirSplitDaysName()
    {
        using var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        using (var db = new AppDbContext(options))
        {
            db.Database.Migrate();
            var user = new User { Username = "old", PasswordHash = "x" };
            db.Users.Add(user);
            db.SaveChanges();
            var split = new WorkoutSplit { Name = "Mine", OwnerUserId = user.Id };
            split.Days.Add(new SplitDay { Name = "Legs", Order = 1 });
            db.WorkoutSplits.Add(split);
            db.SaveChanges();
            db.WorkoutLogs.AddRange(
                new WorkoutLog { UserId = user.Id, Date = new DateOnly(2026, 11, 2), SplitDayId = split.Days.First().Id },
                new WorkoutLog { UserId = user.Id, Date = new DateOnly(2026, 11, 3), ExerciseIds = "1,2" });
            db.SaveChanges();
            // Back to the version before, then forward again: the migration's Up runs on the old rows
            var migrator = db.GetService<IMigrator>();
            migrator.Migrate("20261203211523_DefaultRepRange");
            migrator.Migrate();
        }
        using (var db = new AppDbContext(options))
        {
            var logs = db.WorkoutLogs.OrderBy(w => w.Date).ToList();
            Assert.Equal("Legs", logs[0].Name);
            Assert.Null(logs[1].Name);   // a rest day's picks have no name
        }
    }
}

/// <summary>The recap's view models: the page in each state, the compare sheet's masking and the day preview.</summary>
[Collection(DataDirectoryCollection.Name)]
public class RecapViewModelTests
{
    private static readonly DateOnly Mon = new(2026, 11, 23);
    private static readonly DateOnly Today = new(2026, 12, 4);

    private static RecapWeek Week(DateOnly monday, WeekRing ring, MuscleSummary? muscles = null, int streak = 29, int gain = 4,
        IReadOnlyList<RecapPr>? prs = null, IReadOnlyList<ReachedBadge>? badges = null, int points = 72, DateOnly? first = null) =>
        new(monday, Today, first ?? new DateOnly(2026, 9, 7),
            Enumerable.Range(0, 7).Select(i => new RecapDay(monday.AddDays(i), WeekChipKind.Done, false, i < 4, false)).ToList(),
            ring, streak, gain, null, muscles ?? MuscleMap.Count([], monday, monday.AddDays(6)), prs ?? [], 26680, 69, points, badges ?? []);

    private static RecapViewModel Page(out ServiceProvider sp)
    {
        sp = AppServices.Create(localSocial: true, new FakePlatform { HasRecap = true, HasBadges = true }).BuildServiceProvider();
        return sp.GetRequiredService<RecapViewModel>();
    }

    [Fact] public void LastWeek_ReadsAsTheMockup()
    {
        var vm = Page(out var sp);
        using var _ = sp;
        var muscles = MuscleMap.Count([
            new(Mon, 9, Muscle.Back, SetKind.Working), new(Mon, 8, Muscle.Back, SetKind.Working), new(Mon.AddDays(1), 1, Muscle.Chest, SetKind.Working)],
            Mon, Mon.AddDays(6));
        vm.Apply(Week(Mon, new WeekRing(4, 4, 0), muscles, prs: [new RecapPr(1, "Bench Press", Mon, 82.5, 6)],
            badges: [new ReachedBadge("pr-week", 1, Mon.AddDays(3))]));
        Assert.Equal("23 – 29 Nov 2026", vm.RangeText);
        Assert.Equal("Last week", vm.WhenText);
        Assert.True(vm.CanGoOlder);
        Assert.True(vm.CanGoNewer);
        Assert.True(vm.HasMap);
        Assert.Equal("3", vm.ExercisesText);
        Assert.Equal("2", vm.TrainedText);
        Assert.Equal("of 11 muscles", vm.MusclesOfText);
        Assert.Equal("All muscles · 0 on target", vm.AllMusclesTitle);
        Assert.Equal(11, vm.MuscleRows.Count);
        Assert.Equal(("Back", "2", "/4"), (vm.MuscleRows[0].Name, vm.MuscleRows[0].Count, vm.MuscleRows[0].Target));
        Assert.True(vm.MuscleRows[0].IsLevel2);
        Assert.False(vm.IsAllMusclesOpen);
        vm.ToggleAllMusclesCommand.Execute(null);
        Assert.True(vm.IsAllMusclesOpen);
        Assert.Equal(("4/4", "DONE", "Every training day done"), (vm.RingText, vm.RingCaption, vm.Headline));
        Assert.Equal(("29", "+4"), (vm.StreakText, vm.StreakExtra));
        Assert.Equal(("1", "new PR"), (vm.PrCountText, vm.PrLabel));
        Assert.Equal("26,680 kg lifted · 69 sets", vm.VolumeText);
        Assert.Equal("82.5 kg × 6", Assert.Single(vm.Prs).Value);
        Assert.Equal("PR Week", Assert.Single(vm.OwnBadges).Name);
        Assert.Equal("Thu 26", vm.OwnBadges[0].DateText);
        Assert.True(vm.ShowFriendsCard);
        Assert.Equal("last week", vm.FriendsWhen);
        Assert.Equal(4, vm.Days.Count(d => d.CanOpen));
    }

    [Theory]
    [InlineData(1, 1, 0)]
    [InlineData(4, 4, 0)]
    [InlineData(5, 3, 2)]
    [InlineData(8, 3, 5)]
    public void ManyPrs_KeepTheRestBehindShowMore(int count, int shown, int hidden)
    {
        var vm = Page(out var sp);
        using var _ = sp;
        vm.Apply(Week(Mon, new WeekRing(4, 4, 0),
            prs: Enumerable.Range(1, count).Select(i => new RecapPr(i, $"Exercise {i}", Mon, 50, 5)).ToArray()));
        Assert.Equal((shown, hidden, hidden > 0), (vm.TopPrs.Count, vm.MorePrs.Count, vm.HasMorePrs));
        Assert.False(vm.IsMorePrsOpen);
        vm.ToggleMorePrsCommand.Execute(null);
        Assert.Equal("Show less", vm.MorePrsTitle);
        vm.ToggleMorePrsCommand.Execute(null);
        Assert.Equal($"Show more ({hidden})", vm.MorePrsTitle);
    }

    [Fact] public void TheTopThreeGetMedals_OnceThereArePoints()
    {
        static RecapFriendRowViewModel Row(int rank, int points) =>
            new(new LeaderboardRow(rank, rank, "maria.k", points, LevelCalculator.For(0), 0, false), "", null, null);
        Assert.True(Row(1, 30).IsGold);
        Assert.True(Row(2, 20).IsSilver);
        Assert.True(Row(3, 10).IsBronze);
        var fourth = Row(4, 5);
        var nobody = Row(1, 0);
        Assert.False(fourth.IsGold || fourth.IsSilver || fourth.IsBronze || nobody.IsGold);
    }

    [Fact] public void AVacationWeek_HasAOneRowMap_AndAnOlderWeekNoFriends()
    {
        var vm = Page(out var sp);
        using var _ = sp;
        vm.Apply(Week(Mon.AddDays(-14), new WeekRing(0, 0, 4), streak: 21, gain: 0, points: 0));
        Assert.False(vm.HasMap);
        Assert.Equal("On vacation: nothing to map this week.", vm.MapEmptyText);
        Assert.Equal(("0", "VACATION", "On vacation all week", "frozen"), (vm.RingText, vm.RingCaption, vm.Headline, vm.StreakExtra));
        Assert.Null(vm.WhenText);
        Assert.False(vm.ShowFriendsCard);   // no badges, and friends are compared for this week and last week only
        Assert.False(vm.IsFriendsLoading);
    }

    [Fact] public async Task ANewAccount_SeesThisWeekSoFar_WithNoFriends()
    {
        using var data = new TempDataDirectory();
        var vm = Page(out var sp);
        await using var _ = sp;
        Assert.Null(await AppStartup.PrepareAsync(sp, localSocial: true));
        Assert.True((await sp.GetRequiredService<IAccountService>().RegisterAsync("alice", "alice@example.com", "correct horse 1")).Success);
        await vm.LoadAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal("Your first week · so far", vm.WhenText);
        Assert.False(vm.CanGoOlder);
        Assert.False(vm.CanGoNewer);
        Assert.False(vm.HasMap);
        Assert.Equal("No exercises logged this week.", vm.MapEmptyText);
        Assert.True(vm.HasNoFriends);
        Assert.Equal("Your badges", vm.FriendsTitle);
        Assert.False(vm.IsFriendsLoading);
    }

    [Fact] public void OneExercise_IsSingular()
    {
        var vm = Page(out var sp);
        using var _ = sp;
        vm.Apply(Week(Mon, new WeekRing(1, 4, 0), MuscleMap.Count([new(Mon, 1, Muscle.Chest, SetKind.Working)], Mon, Mon.AddDays(6))));
        Assert.Equal(("1", " exercise done · "), (vm.ExercisesText, vm.ExercisesDoneText));
        vm.Apply(Week(Mon, new WeekRing(1, 4, 0), MuscleMap.Count([
            new(Mon, 1, Muscle.Chest, SetKind.Working), new(Mon, 2, Muscle.Back, SetKind.Working)], Mon, Mon.AddDays(6))));
        Assert.Equal(("2", " exercises done · "), (vm.ExercisesText, vm.ExercisesDoneText));
    }

    [Fact] public async Task TheTapHint_ShowsUntilTheFirstTap_AndStaysGone()
    {
        using var data = new TempDataDirectory();
        var vm = Page(out var sp);
        await using var _ = sp;
        Assert.Null(await AppStartup.PrepareAsync(sp, localSocial: true));
        Assert.True((await sp.GetRequiredService<IAccountService>().RegisterAsync("alice", "alice@example.com", "correct horse 1")).Success);
        await vm.LoadAsync(null);
        Assert.True(vm.ShowsTapHint);
        vm.SelectMuscleCommand.Execute(Muscle.Chest);
        Assert.False(vm.ShowsTapHint);
        vm.CloseMuscleCommand.Execute(null);
        Assert.False(vm.ShowsTapHint);

        var again = sp.GetRequiredService<RecapViewModel>();
        for (var i = 0; i < 50 && !again.HasTappedMuscle; i++)
        {
            await Task.Delay(20);
            await again.LoadAsync(null);
        }
        Assert.False(again.ShowsTapHint);
    }

    [Fact] public void TheCompareSheet_SplitsBothOnlyYouOnlyThem_AndMasksHiddenBadges()
    {
        var hidden = BadgeCatalog.All.First(b => b.Hidden);
        var friend = new LeaderboardRow(1, 42, "maria.k", 85, LevelCalculator.For(500), 10, false);
        var sheet = new RecapCompareViewModel(friend, Mon,
            [new ReachedBadge("perfect-week", 1, Mon.AddDays(4)), new ReachedBadge("pr-week", 1, Mon.AddDays(3))],
            [new SharedBadge("perfect-week", 2, Mon.AddDays(4)), new SharedBadge("streak", 3, Mon.AddDays(2)), new SharedBadge(hidden.Id, 0, Mon.AddDays(1))],
            new HashSet<string> { "perfect-week", "pr-week" }, false, () => { }, () => { });
        Assert.Equal("You and maria.k", sheet.Title);
        Assert.Equal("Badges reached 23 – 29 Nov", sheet.Subtitle);
        Assert.Equal(("2", "3"), (sheet.YouCount, sheet.ThemCount));
        Assert.Equal("You: Steel · maria.k: Lime", Assert.Single(sheet.Both).Detail);
        Assert.Equal("PR Week", Assert.Single(sheet.OnlyYou).Name);
        Assert.Equal(2, sheet.OnlyThem.Count);
        var masked = sheet.OnlyThem.Single(b => b.Id == hidden.Id);
        Assert.Equal(("Hidden badge", "Earn it to see what it is"), (masked.Name, masked.Detail));
        Assert.Equal("ONLY MARIA.K", sheet.OnlyThemTitle);
        Assert.Equal("maria.k's badges ›", sheet.AllLabel);

        // A hidden badge you have earned shows as itself
        var known = new RecapCompareViewModel(friend, Mon, [], [new SharedBadge(hidden.Id, 0, Mon)],
            new HashSet<string> { hidden.Id }, false, () => { }, () => { });
        Assert.Equal(hidden.Name, Assert.Single(known.OnlyThem).Name);

        var notShown = new RecapCompareViewModel(friend, Mon, [], null, new HashSet<string>(), false, () => { }, () => { });
        Assert.True(notShown.IsEmpty);
        Assert.Contains("aren't shown", notShown.EmptyText);
    }

    [Fact] public void TheDayPreview_ListsPrsFirst_ThenEachExercise()
    {
        var closed = false;
        var day = new RecapDayDetail(new DateOnly(2026, 11, 26), true, "Legs", 0, false, null,
            [new RecapPr(32, "Romanian Deadlift", new DateOnly(2026, 11, 26), 100, 8, 97.5, 8)],
            [new RecapDayExercise(30, "Squat", 4, 0, 115, 5), new RecapDayExercise(31, "Leg Press", 2, 1, 145, 10)], 12, 2, 9150);
        var vm = new RecapDayPreviewViewModel(day, () => closed = true);
        Assert.Equal(("Thu 26 Nov", "Legs · checked in"), (vm.Title, vm.Subtitle));
        Assert.Equal(("beat 97.5 kg × 8", "100 kg × 8"), (vm.Prs[0].Beat, vm.Prs[0].Value));
        Assert.Equal(("2 sets + 1 drop", "145 kg × 10"), (vm.Exercises[1].Sets, vm.Exercises[1].Best));
        Assert.Equal(("Volume · 12 sets · 2 warm-ups not counted", "9,150 kg"), (vm.VolumeLine, vm.VolumeKg));
        vm.CloseCommand.Execute(null);
        Assert.True(closed);
    }

    [Fact] public async Task Home_ShowsTheRecapLine_OnlyWithTheRecap()
    {
        foreach (var hasRecap in new[] { true, false })
        {
            using var data = new TempDataDirectory();
            await using var sp = AppServices.Create(localSocial: true, new FakePlatform { HasLiveWorkout = true, HasRecap = hasRecap })
                .BuildServiceProvider();
            Assert.Null(await AppStartup.PrepareAsync(sp, localSocial: true));
            Assert.True((await sp.GetRequiredService<IAccountService>().RegisterAsync("alice", "alice@example.com", "correct horse 1")).Success);
            var home = sp.GetRequiredService<HomeViewModel>();
            for (var i = 0; i < 300 && home.Week.Chips.Count == 0; i++) await Task.Delay(10);
            await Task.Delay(50);
            Assert.Equal(hasRecap, home.Week.HasRecap);
            Assert.Equal(hasRecap, home.Week.HasRecapLine);
            if (hasRecap) Assert.EndsWith("so far", home.Week.RecapLine);
            Assert.False(home.HasRecapCard);   // a new account has no last week
        }
    }

    [Fact] public void TheHomeCard_ReadsLastWeek()
    {
        var opened = false;
        var card = new RecapHomeCardViewModel(Week(Mon, new WeekRing(4, 4, 0), prs: [new RecapPr(1, "Bench Press", Mon, 82.5, 6)]),
            () => opened = true, () => Task.CompletedTask);
        Assert.Equal(("LAST WEEK · 23–29 NOV", "Every training day done", "4/4", "1", "PR", "29"),
            (card.Kicker, card.Headline, card.Workouts, card.PrsText, card.PrsLabel, card.StreakText));
        card.OpenCommand.Execute(null);
        Assert.True(opened);
    }
}
