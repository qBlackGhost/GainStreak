using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>The live card's declutter (0.29.0, L1, L5, L6, L7): hints for the first 3 workouts, "Set 1", rows without
/// "Done", and the lock line only for Per side.</summary>
public class LiveDeclutterTests : IDisposable
{
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice, _squat, _other;
    private readonly LiveWorkoutService _live;
    private readonly SetService _sets;

    public LiveDeclutterTests()
    {
        _alice = _db.AddUser("alice");
        var day = _db.AddSplit(_alice, (AppClock.Today.DayOfWeek.ToString(), AppClock.Today.DayOfWeek))[0];
        using (var db = _db.CreateDbContext())
        {
            _squat = db.Exercises.Where(e => e.OwnerUserId == null).AsEnumerable().First(e => BarWeight.UsesBar(e.Name)).Id;
            _other = db.Exercises.Where(e => e.OwnerUserId == null && e.Id != _squat).Select(e => e.Id).First();
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = day, ExerciseId = _squat, Order = 1, WorkingSets = 1 });
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = day, ExerciseId = _other, Order = 2, WorkingSets = 2 });
            db.SaveChanges();
        }
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _sets = new SetService(_db, workouts);
        _live = new LiveWorkoutService(_db, workouts, _sets, new StreakService(_db));
    }

    public void Dispose() => _db.Dispose();

    /// <summary>Earlier workouts on this phone, ended on past days.</summary>
    private void AddPastWorkouts(int count)
    {
        using var db = _db.CreateDbContext();
        for (var i = 1; i <= count; i++)
        {
            var at = AppClock.Now.AddDays(-i);
            db.LiveWorkouts.Add(new LiveWorkout
            {
                UserId = _alice, Date = DateOnly.FromDateTime(at), StartedAt = at, LastActiveAt = at, EndedAt = at.AddHours(1),
            });
        }
        db.SaveChanges();
    }

    private async Task<LiveWorkoutCardViewModel> Card()
    {
        var start = await _live.StartAsync(_alice);
        Assert.True(start.Success, start.Error);
        var card = new LiveWorkoutCardViewModel(_live, _sets, GymApp.App.NoLocationProvider.Instance, _alice, start.Workout!,
            _ => { }, _ => Task.CompletedTask, () => { });
        await card.HintsLoaded;
        return card;
    }

    /// <summary>Taps a row in the list; the pick saves in the background.</summary>
    private static async Task Pick(LiveWorkoutCardViewModel card, int row)
    {
        card.Rows[row].PickCommand.Execute(null);
        for (var i = 0; i < 50 && !card.Rows[row].IsCurrent; i++) await Task.Delay(20);
        Assert.True(card.Rows[row].IsCurrent);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void Hints_ShowForTheFirstThreeWorkouts(int workoutNumber, bool shown) =>
        Assert.Equal(shown, LiveWorkoutRules.ShowHints(workoutNumber));

    [Theory]
    [InlineData(2, true)]    // this is the third workout
    [InlineData(3, false)]   // the fourth
    public async Task TheCard_ShowsTheHints_DuringTheFirstThreeWorkouts(int before, bool shown)
    {
        AddPastWorkouts(before);
        var card = await Card();
        Assert.Equal(shown, card.ShowListHint);

        card.WeightText = "60";
        card.RepsText = "5";
        await card.NextCommand.ExecuteAsync(null);   // the squat's only set: on to the next exercise, no sets yet
        Assert.False(card.ShowChipHint);
        card.WeightText = "20";
        card.RepsText = "10";
        await card.NextCommand.ExecuteAsync(null);
        Assert.Equal(shown, card.ShowChipHint);
    }

    [Fact] public async Task TheSetLine_HasNoCount_AndAFinishedRow_HasNoDone()
    {
        AddPastWorkouts(5);
        var card = await Card();
        Assert.Equal("Set 1", card.SetLabel);
        Assert.Equal("Now", card.Rows[0].Status);

        card.WeightText = "60";
        card.RepsText = "5";
        await card.NextCommand.ExecuteAsync(null);
        Assert.Equal(("", false, true), (card.Rows[0].Status, card.Rows[0].HasStatus, card.Rows[0].IsFilled));
        Assert.Equal("Set 1", card.SetLabel);   // the next exercise's first set
    }

    [Fact] public async Task ChangingASet_TheRowSaysChanging_LikeTheCard()
    {
        var card = await Card();
        card.WeightText = "60";
        card.RepsText = "5";
        await card.NextCommand.ExecuteAsync(null);
        await Pick(card, 0);
        Assert.Equal("All sets logged", card.SetLabel);
        Assert.False(card.Rows[0].HasStatus);

        card.Chips[0].TapCommand.Execute(null);
        Assert.StartsWith("Changing", card.SetLabel);
        Assert.Equal("Changing", card.Rows[0].Status);
    }

    [Fact] public async Task TheLockLine_IsHidden_ForTotal()
    {
        await _sets.SaveBarSettingAsync(_alice, _squat, new BarSetting(false, null));
        var card = await Card();
        for (var i = 0; i < 20 && !card.UsesBar; i++) await Task.Delay(20);   // the bar settings load in the background
        Assert.True(card.UsesBar);
        Assert.False(card.IsPerSide);
        // Lock it by logging a set, then come back to the squat
        card.WeightText = "60";
        card.RepsText = "5";
        await card.NextCommand.ExecuteAsync(null);
        await Pick(card, 0);
        Assert.True(card.IsBarLocked);
        Assert.False(card.ShowLockedBar);
    }
}
