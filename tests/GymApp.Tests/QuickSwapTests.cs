using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Tests;

/// <summary>Quick swap (0.28.0, backlog 2d): another exercise in a planned one's place, for today's live workout only.</summary>
public class QuickSwapRuleTests
{
    [Fact] public void Swaps_RoundTrip_AndIgnoreJunk()
    {
        var swaps = LiveWorkoutRules.ParseSwaps("5:9, 7:12,bad,3:3");
        Assert.Equal(new Dictionary<int, int> { [5] = 9, [7] = 12 }, swaps);
        Assert.Equal("5:9,7:12", LiveWorkoutRules.FormatSwaps(swaps));
        Assert.Empty(LiveWorkoutRules.ParseSwaps(null));
    }
}

public class QuickSwapServiceTests : IDisposable
{
    private const int Planned = 3, Other = 5, Replacement = 1;
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice, _day;
    private readonly LiveWorkoutService _live;
    private readonly SetService _sets;
    private readonly WorkoutService _workouts;

    public QuickSwapServiceTests()
    {
        _alice = _db.AddUser("alice");
        _day = _db.AddSplit(_alice, (AppClock.Today.DayOfWeek.ToString(), AppClock.Today.DayOfWeek))[0];
        using (var db = _db.CreateDbContext())
        {
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = _day, ExerciseId = Planned, Order = 1, WarmupSets = 1, WorkingSets = 2 });
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = _day, ExerciseId = Other, Order = 2, WorkingSets = 2 });
            db.SaveChanges();
        }
        _workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _sets = new SetService(_db, _workouts);
        _live = new LiveWorkoutService(_db, _workouts, _sets, new StreakService(_db));
    }

    public void Dispose() => _db.Dispose();

    private async Task<LiveWorkoutInfo> StartAsync()
    {
        var start = await _live.StartAsync(_alice);
        Assert.True(start.Success, start.Error);
        return start.Workout!;
    }

    private string Name(int id)
    {
        using var db = _db.CreateDbContext();
        return db.Exercises.Single(e => e.Id == id).Name;
    }

    [Fact] public async Task TheReplacement_TakesThePlannedSlotAndSets_ForTodayOnly()
    {
        await StartAsync();
        var info = await _live.SwapAsync(_alice, Planned, Replacement);
        Assert.NotNull(info);
        var slot = info.Exercises[0];
        Assert.Equal((Replacement, Planned, Name(Planned), 1, 2), (slot.ExerciseId, slot.InsteadOfId!.Value, slot.InsteadOf, slot.WarmupSets, slot.WorkingSets));
        Assert.Equal(Replacement, info.Plan[0].ExerciseId);

        using var db = _db.CreateDbContext();   // the split is unchanged
        Assert.Equal([Planned, Other], db.UserDayExercises.Where(x => x.SplitDayId == _day).OrderBy(x => x.Order).Select(x => x.ExerciseId));
    }

    [Fact] public async Task TheReplacementsSets_FillTheSlot()
    {
        await StartAsync();
        await _live.SwapAsync(_alice, Planned, Replacement);
        foreach (var kind in new[] { SetKind.Warmup, SetKind.Working, SetKind.Working })
            Assert.True((await _live.SaveSetAsync(_alice, Replacement, new SetInput(kind, 8, 40))).Success);
        var check = await _workouts.GetCheckInAsync(_alice);
        Assert.Equal(1, check.Status.Filled);   // the replacement counts where the planned exercise was
    }

    [Fact] public async Task SwappingBack_Undoes_AndTheSetsOnTheOriginalStay()
    {
        await StartAsync();
        Assert.True((await _live.SaveSetAsync(_alice, Planned, new SetInput(SetKind.Warmup, 10, 20))).Success);   // it broke mid-exercise
        await _live.SwapAsync(_alice, Planned, Replacement);
        var back = await _live.SwapAsync(_alice, Replacement, Planned);
        Assert.Equal((Planned, (int?)null), (back!.Exercises[0].ExerciseId, back.Exercises[0].InsteadOfId));
        Assert.Single(back.Exercises[0].TodaySets);
    }

    [Fact] public async Task SwappingAgain_KeepsThePlannedSlot()
    {
        await StartAsync();
        await _live.SwapAsync(_alice, Planned, Replacement);
        var again = await _live.SwapAsync(_alice, Replacement, 11);
        Assert.Equal((11, Planned), (again!.Exercises[0].ExerciseId, again.Exercises[0].InsteadOfId!.Value));
    }

    [Fact] public async Task Refused_ForAnExerciseAlreadyInTheWorkout_OrOneNotInIt()
    {
        await StartAsync();
        Assert.Null(await _live.SwapAsync(_alice, Planned, Other));
        Assert.Null(await _live.SwapAsync(_alice, 11, Replacement));
        Assert.Null(await _live.SwapAsync(_alice, Planned, 999_999));
    }

    [Fact] public async Task TheCardsExercise_FollowsTheSwap()
    {
        await StartAsync();
        await _live.PickAsync(_alice, Other);
        var info = await _live.SwapAsync(_alice, Other, Replacement);
        Assert.Equal(Replacement, info!.CurrentExerciseId);
    }

    [Fact] public async Task ANewLiveWorkoutTheSameDay_StartsWithoutTheSwaps()
    {
        await StartAsync();
        await _live.SwapAsync(_alice, Planned, Replacement);
        using (var db = _db.CreateDbContext())
        {
            var l = db.LiveWorkouts.Single();
            l.EndedAt = AppClock.Now;
            db.SaveChanges();
        }
        var second = await StartAsync();
        Assert.Equal(Planned, second.Exercises[0].ExerciseId);
    }
}

/// <summary>The card's Swap under Skip, the "Instead of" tag with Undo, and the picker in one-pick mode.</summary>
public class QuickSwapCardTests : IDisposable
{
    private const int Planned = 3, Replacement = 1;
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice;
    private readonly LiveWorkoutService _live;
    private readonly SetService _sets;

    public QuickSwapCardTests()
    {
        _alice = _db.AddUser("alice");
        var day = _db.AddSplit(_alice, (AppClock.Today.DayOfWeek.ToString(), AppClock.Today.DayOfWeek))[0];
        using (var db = _db.CreateDbContext())
        {
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = day, ExerciseId = Planned, Order = 1, WorkingSets = 2 });
            db.SaveChanges();
        }
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _sets = new SetService(_db, workouts);
        _live = new LiveWorkoutService(_db, workouts, _sets, new StreakService(_db));
    }

    public void Dispose() => _db.Dispose();

    [Fact] public async Task Swap_ShowsInsteadOf_WithUndoUntilTheFirstSet()
    {
        var start = await _live.StartAsync(_alice);
        (int id, string name)? asked = null;
        var card = new LiveWorkoutCardViewModel(_live, _sets, GymApp.App.NoLocationProvider.Instance, _alice, start.Workout!,
            _ => { }, _ => Task.CompletedTask, () => { }, (id, name) => asked = (id, name));
        var planned = card.ExerciseName;
        Assert.True(card.CanSwap);
        card.SwapCommand.Execute(null);
        Assert.Equal((Planned, planned), asked);

        await card.SwapToAsync(Planned, Replacement);
        Assert.NotEqual(planned, card.ExerciseName);
        Assert.Equal(($"Instead of {planned}", true), (card.InsteadOfText, card.CanUndoSwap));
        Assert.Equal($"instead of {planned}", card.Rows[0].InsteadOfText);

        card.WeightText = "40";
        card.RepsText = "8";
        await card.NextCommand.ExecuteAsync(null);
        Assert.False(card.CanUndoSwap);   // a set is logged: swap again instead

        await card.SwapToAsync(Replacement, Planned);
        Assert.Equal((planned, false), (card.ExerciseName, card.IsSwapped));
    }

    [Fact] public void ThePicker_OpensOnTheGroup_AndPicksOne()
    {
        PickableExercise[] choices =
        [
            new(1, "Bench Press", "Chest", null, null), new(2, "Pec Deck", "Chest", null, null),
            new(3, "Squat", "Quads", null, null),
        ];
        int? picked = null;
        var picker = RestDayPickerViewModel.ForSwap(choices, "Cable Fly", "Chest", new HashSet<int> { 1 },
            id => { picked = id; return Task.CompletedTask; }, () => { });
        Assert.Equal(("Swap Cable Fly", true), (picker.Title, picker.IsSinglePick));
        var chest = Assert.Single(picker.Groups);
        Assert.Equal("Chest", chest.Name);

        chest.Items[0].ToggleCommand.Execute(null);   // Bench Press is in the workout already
        Assert.Null(picked);
        chest.Items[1].ToggleCommand.Execute(null);
        Assert.Equal(2, picked);
    }
}
