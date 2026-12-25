using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>The Helper's service (0.28.0, backlog 5d): saving to a day (add or replace, the 20 limit, 3 working sets),
/// rep ranges only where none, the remembered range and the rest day's one-off start.</summary>
public class WorkoutBuilderServiceTests : IDisposable
{
    private const int BenchPress = 1, LatPulldown = 8, BarbellRow = 9, FacePull = 17, BarbellCurl = 18, HammerCurl = 20;
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice;
    private readonly WorkoutBuilderService _builder;
    private readonly DayExerciseService _days;
    private readonly SetService _sets;
    private readonly LiveWorkoutService _live;

    public WorkoutBuilderServiceTests()
    {
        _alice = _db.AddUser("alice");
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _days = new DayExerciseService(_db);
        _sets = new SetService(_db, workouts);
        _live = new LiveWorkoutService(_db, workouts, _sets, new StreakService(_db));
        _builder = new WorkoutBuilderService(_db, _days, _sets, _live, workouts);
    }

    public void Dispose() => _db.Dispose();

    /// <summary>A split whose one day is on another weekday: today is a rest day.</summary>
    private int RestDaySplit() => _db.AddSplit(_alice, ("Pull", AppClock.Today.AddDays(1).DayOfWeek))[0];
    private int TrainingDaySplit() => _db.AddSplit(_alice, ("Pull", AppClock.Today.DayOfWeek))[0];

    private async Task<List<(int Id, int Warmups, int Working)>> List(int day) =>
        (await _days.GetListAsync(_alice, day)).Select(x => (x.ExerciseId, x.WarmupSets, x.WorkingSets)).ToList();

    [Fact] public async Task Load_GathersTheBuiltIns_RecentWork_Pace_AndTheDay()
    {
        var day = RestDaySplit();
        Assert.True((await _days.AddAsync(_alice, day, BenchPress, 1, 4)).Success);
        using (var db = _db.CreateDbContext())
        {
            db.SetLogs.Add(new SetLog { UserId = _alice, ExerciseId = LatPulldown, Date = AppClock.Today.AddDays(-3), SetNumber = 1,
                Kind = SetKind.Working, Reps = 10, WeightKg = 50 });
            db.SetLogs.Add(new SetLog { UserId = _alice, ExerciseId = BarbellRow, Date = AppClock.Today.AddDays(-10), SetNumber = 1,
                Kind = SetKind.Working, Reps = 10, WeightKg = 50 });
            db.SaveChanges();
        }

        var data = await _builder.LoadAsync(_alice, day);
        Assert.Equal(103, data.Candidates.Count);
        Assert.Contains(LatPulldown, data.Recent);
        Assert.DoesNotContain(BarbellRow, data.Recent);   // over 7 days ago
        Assert.Equal(TimeLeftRules.DefaultMinutesPerSet, data.MinutesPerSet);
        Assert.Equal([new DayItem(BenchPress, Muscle.Chest, true, "flat-press", 4)], data.Day);
        Assert.Null(data.LastRange);
        Assert.True(data.CanStartToday);
    }

    [Fact] public async Task Save_OnAnEmptyDay_Writes3WorkingSetsEach_InOrder()
    {
        var day = RestDaySplit();
        var r = await _builder.SaveAsync(_alice, day, [LatPulldown, BarbellRow, FacePull], CopyMode.Replace, BuilderReps.Recommended);
        Assert.True(r.Success, r.Error);
        Assert.Equal([(LatPulldown, 0, 3), (BarbellRow, 0, 3), (FacePull, 0, 3)], await List(day));
    }

    [Fact] public async Task Add_KeepsTheList_AndSkipsWhatsThere_Replace_SwapsIt()
    {
        var day = RestDaySplit();
        Assert.True((await _days.AddAsync(_alice, day, LatPulldown, 2, 5)).Success);
        var r = await _builder.SaveAsync(_alice, day, [BarbellRow, LatPulldown, BarbellCurl], CopyMode.Append, BuilderReps.Recommended);
        Assert.True(r.Success, r.Error);
        Assert.Equal((2, 1), (r.Added, r.Skipped));
        Assert.Equal([(LatPulldown, 2, 5), (BarbellRow, 0, 3), (BarbellCurl, 0, 3)], await List(day));

        Assert.True((await _builder.SaveAsync(_alice, day, [HammerCurl, FacePull], CopyMode.Replace, BuilderReps.Recommended)).Success);
        Assert.Equal([(HammerCurl, 0, 3), (FacePull, 0, 3)], await List(day));
    }

    [Fact] public async Task TheDayLimit_Of20_RefusesTheWholeSave()
    {
        var day = RestDaySplit();
        var have = _db.AddDayExercises(_alice, day, 18);
        var extra = Enumerable.Range(60, 3).ToList();   // forearm and calf exercises, not in the first 18
        Assert.DoesNotContain(extra, have.Contains);
        var r = await _builder.SaveAsync(_alice, day, extra, CopyMode.Append, BuilderReps.Recommended);
        Assert.False(r.Success);
        Assert.Equal("That would make more than 20 exercises on this day.", r.Error);
        Assert.Equal(18, (await List(day)).Count);
        Assert.True((await _builder.SaveAsync(_alice, day, extra, CopyMode.Replace, BuilderReps.Recommended)).Success);
        Assert.Equal(3, (await List(day)).Count);
    }

    [Fact] public async Task Saving_SetsTheRange_OnlyWhereThereIsNone()
    {
        var day = RestDaySplit();
        Assert.True((await _sets.SaveRepSettingAsync(_alice, LatPulldown, new RepSetting(new RepRange(10, 15), null))).Success);
        Assert.True((await _sets.SaveRepSettingAsync(_alice, BarbellRow, new RepSetting(null, 5))).Success);   // a step, no range
        var strength = new BuilderReps(RepRanges.All[1], new RepRange(4, 6));

        Assert.True((await _builder.SaveAsync(_alice, day, [LatPulldown, BarbellRow, BarbellCurl], CopyMode.Replace, strength)).Success);
        Assert.Equal(new RepSetting(new RepRange(10, 15), null), await _sets.GetRepSettingAsync(_alice, LatPulldown));   // kept
        Assert.Equal(new RepSetting(new RepRange(4, 6), 5), await _sets.GetRepSettingAsync(_alice, BarbellRow));   // the step stays
        Assert.Equal(new RepRange(8, 12), (await _sets.GetRepSettingAsync(_alice, BarbellCurl)).Range);   // isolation: mass range
    }

    [Fact] public async Task AnOwnRange_IsUsedAsTyped_OnEveryExercise_IncludingACustomOne()
    {
        var day = RestDaySplit();
        var custom = await new ExerciseService(_db).CreateAsync(_alice, "My curl", MuscleGroup.Biceps);
        Assert.True(custom.Success);
        var own = new BuilderReps(null, new RepRange(6, 9));
        Assert.True((await _builder.SaveAsync(_alice, day, [BenchPress, BarbellCurl, custom.Exercise!.Id], CopyMode.Replace, own)).Success);
        foreach (var id in new[] { BenchPress, BarbellCurl, custom.Exercise.Id })
            Assert.Equal(new RepRange(6, 9), (await _sets.GetRepSettingAsync(_alice, id)).Range);
    }

    [Fact] public async Task TheRange_IsRemembered_ForNextTime()
    {
        var day = RestDaySplit();
        await _builder.RememberAsync(_alice, new RepRange(4, 6));
        Assert.Equal(new RepRange(4, 6), (await _builder.LoadAsync(_alice, day)).LastRange);
        await _builder.RememberAsync(_alice, new RepRange(9, 9));   // not a range: ignored
        Assert.Equal(new RepRange(4, 6), (await _builder.LoadAsync(_alice, day)).LastRange);
    }

    [Fact] public async Task AddingASuggestion_Appends3WorkingSets()
    {
        var day = RestDaySplit();
        Assert.True((await _days.AddAsync(_alice, day, LatPulldown, 1, 4)).Success);
        Assert.True((await _builder.AddAsync(_alice, day, BarbellCurl)).Success);
        Assert.Equal([(LatPulldown, 1, 4), (BarbellCurl, 0, 3)], await List(day));
    }

    [Fact] public async Task StartTodayOnly_OnARestDay_SetsTheRanges_AndTheOneOffWorkoutStarts()
    {
        RestDaySplit();
        Assert.True(await _builder.CanStartTodayAsync(_alice));
        int[] ids = [LatPulldown, BarbellCurl];
        Assert.Null(await _builder.PrepareStartTodayAsync(_alice, ids, BuilderReps.Recommended));
        Assert.Equal(new RepRange(8, 12), (await _sets.GetRepSettingAsync(_alice, LatPulldown)).Range);

        var start = await _live.StartAsync(_alice, exerciseIds: ids);
        Assert.True(start.Success, start.Error);
        Assert.Null(start.Workout!.SplitDayId);
        Assert.Equal(ids, start.Workout.Plan.Select(e => e.ExerciseId));
        Assert.False(await _builder.CanStartTodayAsync(_alice));   // one is open now
    }

    [Fact] public async Task StartTodayOnly_IsNotOffered_OnATrainingDay_NorPastThePickedLimit()
    {
        TrainingDaySplit();
        Assert.False(await _builder.CanStartTodayAsync(_alice));
        Assert.Equal("Today isn't a rest day any more.", await _builder.PrepareStartTodayAsync(_alice, [LatPulldown], BuilderReps.Recommended));
        Assert.Equal(RepSetting.None, await _sets.GetRepSettingAsync(_alice, LatPulldown));   // nothing set
        Assert.Equal("Pick up to 12 exercises.",
            await _builder.PrepareStartTodayAsync(_alice, Enumerable.Range(1, 13).ToList(), BuilderReps.Recommended));
    }
}
