using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>Add an exercise for today (0.28.0, backlog 2e): it joins the end of the live workout only, and counts.</summary>
public class AddExerciseServiceTests : IDisposable
{
    private const int Planned = 3, OnAnotherDay = 9, Extra = 1;
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice, _day;
    private readonly LiveWorkoutService _live;
    private readonly WorkoutService _workouts;

    public AddExerciseServiceTests()
    {
        _alice = _db.AddUser("alice");
        var today = AppClock.Today;
        // Split days map to the chosen weekdays Monday-first, so list them in that order (on a Sunday, "Other" is Monday and comes first)
        var pair = new[] { (Name: today.DayOfWeek.ToString(), Weekday: today.DayOfWeek), (Name: "Other", Weekday: today.AddDays(1).DayOfWeek) }
            .OrderBy(d => ((int)d.Weekday + 6) % 7).ToArray();
        var ids = _db.AddSplit(_alice, pair);
        var days = new[] { ids[Array.FindIndex(pair, d => d.Name != "Other")], ids[Array.FindIndex(pair, d => d.Name == "Other")] };
        _day = days[0];
        using (var db = _db.CreateDbContext())
        {
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = _day, ExerciseId = Planned, Order = 1, WorkingSets = 1 });
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = days[1], ExerciseId = OnAnotherDay, Order = 1, WarmupSets = 1, WorkingSets = 4 });
            db.SaveChanges();
        }
        _workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        var sets = new SetService(_db, _workouts);
        _live = new LiveWorkoutService(_db, _workouts, sets, new StreakService(_db));
    }

    public void Dispose() => _db.Dispose();

    private async Task StartAsync() => Assert.True((await _live.StartAsync(_alice)).Success);

    [Fact] public async Task Added_JoinTheEnd_WithTheirOwnOrDefaultSets_AndTheSplitIsUnchanged()
    {
        await StartAsync();
        var info = await _live.AddExercisesAsync(_alice, [OnAnotherDay, Extra, Planned, Extra]);
        Assert.NotNull(info);
        Assert.Equal([Planned, OnAnotherDay, Extra], info.Exercises.Select(e => e.ExerciseId));
        Assert.Equal([false, true, true], info.Exercises.Select(e => e.IsAdded));
        Assert.Equal((1, 4), (info.Exercises[1].WarmupSets, info.Exercises[1].WorkingSets));   // its sets on another day
        Assert.Equal((0, WorkoutService.DefaultPickedSets), (info.Exercises[2].WarmupSets, info.Exercises[2].WorkingSets));
        Assert.Equal(3, info.Status.Total);

        using var db = _db.CreateDbContext();
        Assert.Equal([Planned], db.UserDayExercises.Where(x => x.SplitDayId == _day).Select(x => x.ExerciseId));
    }

    [Fact] public async Task AnAddedExercise_LowersTheShareUntilItsDone()
    {
        await StartAsync();
        Assert.True((await _live.SaveSetAsync(_alice, Planned, new SetInput(SetKind.Working, 8, 40))).Success);
        Assert.Equal((1, 1), ((await _live.GetOpenAsync(_alice))!.Status.Filled, (await _live.GetOpenAsync(_alice))!.Status.Total));
        var info = await _live.AddExercisesAsync(_alice, [Extra]);
        Assert.Equal((1, 2), (info!.Status.Filled, info.Status.Total));
    }

    [Fact] public async Task Remove_OnlyUntilTheFirstSet()
    {
        await StartAsync();
        await _live.AddExercisesAsync(_alice, [Extra, OnAnotherDay]);
        var removed = await _live.RemoveAddedAsync(_alice, Extra);
        Assert.Equal([Planned, OnAnotherDay], removed!.Exercises.Select(e => e.ExerciseId));

        Assert.True((await _live.SaveSetAsync(_alice, OnAnotherDay, new SetInput(SetKind.Warmup, 8, 20))).Success);
        Assert.Null(await _live.RemoveAddedAsync(_alice, OnAnotherDay));
        Assert.Null(await _live.RemoveAddedAsync(_alice, Planned));   // a planned exercise isn't removable
    }

    [Fact] public async Task AnAddedExercise_CanBeSwapped_AndRemovedWithItsSwap()
    {
        await StartAsync();
        await _live.AddExercisesAsync(_alice, [Extra]);
        var swapped = await _live.SwapAsync(_alice, Extra, 11);
        Assert.Equal((11, Extra, true), (swapped!.Exercises[1].ExerciseId, swapped.Exercises[1].InsteadOfId!.Value, swapped.Exercises[1].IsAdded));
        var removed = await _live.RemoveAddedAsync(_alice, 11);
        Assert.Equal([Planned], removed!.Exercises.Select(e => e.ExerciseId));
    }

    [Fact] public async Task NothingNew_IsRefused()
    {
        await StartAsync();
        Assert.Null(await _live.AddExercisesAsync(_alice, [Planned, 999_999]));
    }
}

public class AddExerciseScreenTests : IDisposable
{
    private const int Planned = 3, Extra = 1;
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice;
    private readonly LiveWorkoutService _live;
    private readonly SetService _sets;

    public AddExerciseScreenTests()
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

    [Fact] public async Task TheCard_AddsAtTheEnd_AndTheRowComesOffAgain()
    {
        var start = await _live.StartAsync(_alice);
        var asked = 0;
        var card = new LiveWorkoutCardViewModel(_live, _sets, GymApp.App.NoLocationProvider.Instance, _alice, start.Workout!,
            _ => { }, _ => Task.CompletedTask, () => { }, null, () => asked++);
        Assert.True(card.CanAdd);
        card.AddExerciseCommand.Execute(null);
        Assert.Equal(1, asked);

        await card.AddExercisesAsync([Extra]);
        Assert.Equal(2, card.Rows.Count);
        var row = card.Rows[1];
        Assert.Equal(("added today", true), (row.InsteadOfText, row.CanRemove));
        Assert.False(card.Rows[0].CanRemove);

        row.RemoveCommand.Execute(null);
        for (var i = 0; i < 100 && card.Rows.Count > 1; i++) await Task.Delay(10);
        Assert.Single(card.Rows);
    }

    [Fact] public void ThePicker_AddsSeveral_ButNotOnesInTheWorkout()
    {
        PickableExercise[] choices = [new(1, "Bench Press", "Chest", null, null), new(2, "Pec Deck", "Chest", null, null), new(3, "Squat", "Quads", null, null)];
        IReadOnlyList<int>? added = null;
        var picker = RestDayPickerViewModel.ForAdd(choices, new HashSet<int> { 1 }, ids => { added = ids; return Task.CompletedTask; }, () => { });
        Assert.Equal(("Add to today", false, false), (picker.Title, picker.HasNote, picker.ShowStreakLine));
        Assert.Equal("Today's muscles", picker.Filters[0].Label);   // it opens there
        picker.SelectFilterCommand.Execute(picker.Filters.First(f => f.Label == "All"));
        var items = picker.Groups.SelectMany(g => g.Items).ToList();
        foreach (var item in items) item.ToggleCommand.Execute(null);
        Assert.Equal("Add · 2 exercises", picker.StartLabel);
        picker.StartCommand.Execute(null);
        Assert.Equal([2, 3], added!.Order());
    }

    [Fact] public void ThePicker_OpensOnTodaysMuscles_ThenMusclesNotTrainedThisWeek()
    {
        var today = GymApp.Core.AppClock.Today;
        PickableExercise[] choices =
        [
            new(1, "Bench Press", "Chest", today, "80 kg × 8"), new(2, "Pec Deck", "Chest", today.AddDays(-3), "40 kg × 12"),
            new(3, "Squat", "Quads", today.AddDays(-2), "100 kg × 5"),      // trained this week: not offered
            new(4, "Barbell Row", "Back", today.AddDays(-12), "60 kg × 8"),  // not trained this week
            new(5, "Curl", "Biceps", null, null),                            // never done: not offered
        ];
        var picker = RestDayPickerViewModel.ForAdd(choices, new HashSet<int> { 1 }, _ => Task.CompletedTask, () => { });
        Assert.True(picker.Filters[0].IsSelected);
        Assert.True(picker.ShowTodayHint);
        Assert.Equal("Chest", picker.TodayMuscles);
        Assert.Equal(["Today's muscles", "Not trained this week"], picker.Groups.Select(g => g.Name));
        Assert.Equal([false, true], picker.Groups.Select(g => g.ShowTitle));   // the chip says "Today's muscles" already (L9)
        Assert.Equal(["Bench Press", "Pec Deck"], picker.Groups[0].Items.Select(i => i.Name).Order());
        Assert.Equal(["Barbell Row"], picker.Groups[1].Items.Select(i => i.Name));
        Assert.False(picker.Groups[0].Items.First(i => i.Name == "Bench Press").IsAvailable);   // already in the workout

        var item = picker.Groups[0].Items.First(i => i.Name == "Pec Deck");
        item.ToggleCommand.Execute(null);
        Assert.Equal(["Pec Deck"], picker.PickedItems.Select(i => i.Name));
        Assert.False(picker.ShowTray);   // chips instead of the text tray
    }
}
