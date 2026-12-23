using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>0.29.0: the pop-up after choosing an exercise to add or swap in: chosen sets apply to today only and are
/// remembered per exercise (add) or per replaced → replacement pair (swap).</summary>
public class LiveSetupTests : IDisposable
{
    private const int Planned = 3, Extra = 1, Other = 9, Replacement = 12;
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice, _day;
    private readonly LiveWorkoutService _live;

    public LiveSetupTests()
    {
        _alice = _db.AddUser("alice");
        var today = AppClock.Today;
        var ids = _db.AddSplit(_alice, [(today.DayOfWeek.ToString(), today.DayOfWeek)]);
        _day = ids[0];
        using (var db = _db.CreateDbContext())
        {
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = _day, ExerciseId = Planned, Order = 1, WarmupSets = 1, WorkingSets = 2 });
            db.SaveChanges();
        }
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _live = new LiveWorkoutService(_db, workouts, new SetService(_db, workouts), new StreakService(_db));
    }

    public void Dispose() => _db.Dispose();

    private async Task StartAsync() => Assert.True((await _live.StartAsync(_alice)).Success);

    [Fact] public async Task FirstUse_OffersDefaults_ThenChosenSetsApply_AndAreRemembered()
    {
        await StartAsync();
        var first = await _live.GetSetupAsync(_alice, Extra);
        Assert.Equal((0, WorkoutService.DefaultPickedSets, false), (first.WarmupSets, first.WorkingSets, first.Remembered));

        var info = await _live.AddExercisesAsync(_alice, [Extra], [new LiveSetupChoice(Extra, 2, 5)]);
        var added = info!.Exercises.Single(e => e.ExerciseId == Extra);
        Assert.Equal((2, 5), (added.WarmupSets, added.WorkingSets));

        var again = await _live.GetSetupAsync(_alice, Extra);
        Assert.Equal((2, 5, true), (again.WarmupSets, again.WorkingSets, again.Remembered));
    }

    [Fact] public async Task NoChoice_KeepsThePlannedSets_AndRemembersNothing()
    {
        await StartAsync();
        var info = await _live.AddExercisesAsync(_alice, [Extra]);
        Assert.Equal((0, 3), (info!.Exercises.Single(e => e.ExerciseId == Extra).WarmupSets, info.Exercises.Single(e => e.ExerciseId == Extra).WorkingSets));
        Assert.False((await _live.GetSetupAsync(_alice, Extra)).Remembered);
    }

    [Fact] public async Task Swap_UsesTheChosenSets_AndTheMemoryIsPerPair()
    {
        await StartAsync();
        var offer = await _live.GetSetupAsync(_alice, Replacement, Planned);
        Assert.Equal((1, 2, false), (offer.WarmupSets, offer.WorkingSets, offer.Remembered));   // the slot's sets

        var info = await _live.SwapAsync(_alice, Planned, Replacement, (0, 4));
        var swapped = info!.Exercises.Single();
        Assert.Equal((Replacement, 0, 4), (swapped.ExerciseId, swapped.WarmupSets, swapped.WorkingSets));

        Assert.Equal((0, 4, true), Tuple(await _live.GetSetupAsync(_alice, Replacement, Planned)));
        Assert.False((await _live.GetSetupAsync(_alice, Replacement, Other)).Remembered);   // another pair
        Assert.False((await _live.GetSetupAsync(_alice, Replacement)).Remembered);          // a plain add

        // Swapping back restores the plan's sets, the memory stays
        var back = await _live.SwapAsync(_alice, Replacement, Planned);
        Assert.Equal((Planned, 1, 2), (back!.Exercises.Single().ExerciseId, back.Exercises.Single().WarmupSets, back.Exercises.Single().WorkingSets));
        Assert.True((await _live.GetSetupAsync(_alice, Replacement, Planned)).Remembered);
    }

    [Fact] public async Task ChoosingAgain_ReplacesTheMemory_AndTheNextSessionStartsFromIt()
    {
        await StartAsync();
        await _live.AddExercisesAsync(_alice, [Extra], [new LiveSetupChoice(Extra, 1, 4)]);
        await _live.RemoveAddedAsync(_alice, Extra);
        await _live.AddExercisesAsync(_alice, [Extra], [new LiveSetupChoice(Extra, 0, 6)]);
        Assert.Equal((0, 6, true), Tuple(await _live.GetSetupAsync(_alice, Extra)));
        using var db = _db.CreateDbContext();
        Assert.Single(db.LiveSetupMemories.Where(m => m.ExerciseId == Extra));
    }

    [Fact] public async Task RestDayStart_AppliesTheChosenSets_AndSharesTheAddMemory()
    {
        using (var db = _db.CreateDbContext())
        {
            // The split trains another weekday, so today is a rest day
            var day = db.SplitDays.Single(d => d.Id == _day);
            day.Weekday = AppClock.Today.AddDays(1).DayOfWeek;
            db.SaveChanges();
        }
        var started = await _live.StartAsync(_alice, exerciseIds: [Extra, Other],
            choices: [new LiveSetupChoice(Extra, 2, 5), new LiveSetupChoice(Other, 0, 0), new LiveSetupChoice(Replacement, 1, 1)]);
        Assert.True(started.Success, started.Error);

        Assert.Equal([(Extra, 2, 5), (Other, 0, WorkoutService.DefaultPickedSets)],
            started.Workout!.Exercises.Select(e => (e.ExerciseId, e.WarmupSets, e.WorkingSets)));
        var again = await _live.GetSetupAsync(_alice, Extra);
        Assert.Equal((2, 5, true), (again.WarmupSets, again.WorkingSets, again.Remembered));
        Assert.False((await _live.GetSetupAsync(_alice, Other)).Remembered);
        Assert.False((await _live.GetSetupAsync(_alice, Replacement)).Remembered);
    }

    [Fact] public async Task InvalidSets_AreIgnored()
    {
        await StartAsync();
        var info = await _live.AddExercisesAsync(_alice, [Extra], [new LiveSetupChoice(Extra, -1, 0)]);
        Assert.Equal((0, 3), (info!.Exercises.Single(e => e.ExerciseId == Extra).WarmupSets, info.Exercises.Single(e => e.ExerciseId == Extra).WorkingSets));
        Assert.False((await _live.GetSetupAsync(_alice, Extra)).Remembered);
    }

    [Fact] public async Task RemovedAddedExercise_DropsItsSetsForTheSession()
    {
        await StartAsync();
        await _live.AddExercisesAsync(_alice, [Extra], [new LiveSetupChoice(Extra, 2, 5)]);
        await _live.RemoveAddedAsync(_alice, Extra);
        var again = await _live.AddExercisesAsync(_alice, [Extra]);
        Assert.Equal((0, 3), (again!.Exercises.Single(e => e.ExerciseId == Extra).WarmupSets, again.Exercises.Single(e => e.ExerciseId == Extra).WorkingSets));
    }

    [Fact] public void SetupText_RoundTrips_AndSkipsBadParts()
    {
        var parsed = LiveWorkoutRules.ParseSetup("9:1:4,x:1:1,5:0:0,7:2:3");
        Assert.Equal([9, 7], parsed.Keys);
        Assert.Equal("9:1:4,7:2:3", LiveWorkoutRules.FormatSetup(parsed));
    }

    private static (int, int, bool) Tuple(LiveSetupSuggestion s) => (s.WarmupSets, s.WorkingSets, s.Remembered);
}

/// <summary>0.29.0: the pop-up's view model: one exercise at a time, Keep for a remembered one, settings written only when changed.</summary>
public class LiveSetupSheetTests : IDisposable
{
    private const int Planned = 3, A = 1, B = 9;
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice;
    private readonly LiveWorkoutService _live;
    private readonly SetService _sets;

    public LiveSetupSheetTests()
    {
        _alice = _db.AddUser("alice");
        var today = AppClock.Today;
        var ids = _db.AddSplit(_alice, [(today.DayOfWeek.ToString(), today.DayOfWeek)]);
        using (var db = _db.CreateDbContext())
        {
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = ids[0], ExerciseId = Planned, Order = 1, WorkingSets = 2 });
            db.SaveChanges();
        }
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _sets = new SetService(_db, workouts);
        _live = new LiveWorkoutService(_db, workouts, _sets, new StreakService(_db));
    }

    public void Dispose() => _db.Dispose();

    private LiveSetupSheetViewModel Sheet(IReadOnlyList<LiveSetupTarget> targets, Func<IReadOnlyList<LiveSetupChoice>, Task> done, int? replaces = null) =>
        new(_live, _sets, _alice, targets, replaces, replaces is null ? null : "Old", done, () => { });

    private static async Task Settle(LiveSetupSheetViewModel vm)
    {
        for (var i = 0; i < 200 && vm.IsLoading; i++) await Task.Delay(10);
        Assert.False(vm.IsLoading);
    }

    [Fact] public async Task Several_GoOneByOne_NextThenAddAll_WithTheirSets()
    {
        Assert.True((await _live.StartAsync(_alice)).Success);
        IReadOnlyList<LiveSetupChoice>? got = null;
        var vm = Sheet([new(A, "Cable fly", true), new(B, "Face pull", true)], c => { got = c; return Task.CompletedTask; });
        await Settle(vm);
        Assert.Equal(("1 of 2", "Next", true), (vm.ProgressText, vm.PrimaryText, vm.ShowForm));
        vm.MoreWarmupCommand.Execute(null);
        await vm.NextCommand.ExecuteAsync(null);
        await Settle(vm);
        Assert.Equal(("2 of 2", "Add 2 exercises", true), (vm.ProgressText, vm.PrimaryText, vm.CanGoBack));
        vm.MoreWorkingCommand.Execute(null);
        await vm.BackCommand.ExecuteAsync(null);   // the first one's choice survives going back
        await Settle(vm);
        Assert.Equal(1, vm.WarmupSets);
        await vm.NextCommand.ExecuteAsync(null);
        await Settle(vm);
        await vm.NextCommand.ExecuteAsync(null);
        Assert.Equal([(A, 1, 3), (B, 0, 4)], got!.Select(c => (c.ExerciseId, c.WarmupSets, c.WorkingSets)));
    }

    [Fact] public async Task Remembered_ShowsTheCard_AndKeepAddsWithoutChanges()
    {
        Assert.True((await _live.StartAsync(_alice)).Success);
        await _live.AddExercisesAsync(_alice, [A], [new LiveSetupChoice(A, 1, 4)]);
        await _live.RemoveAddedAsync(_alice, A);
        IReadOnlyList<LiveSetupChoice>? got = null;
        var vm = Sheet([new(A, "Cable fly", true)], c => { got = c; return Task.CompletedTask; });
        await Settle(vm);
        Assert.Equal((true, false, "Keep these", "1 warm-up · 4 working"), (vm.IsRemembered, vm.ShowForm, vm.PrimaryText, vm.SetsSummary));
        await vm.NextCommand.ExecuteAsync(null);
        Assert.Equal((1, 4), (got!.Single().WarmupSets, got.Single().WorkingSets));
    }

    [Fact] public async Task Change_OpensTheControls_AndTheOneSidedSwitchIsSavedForTheExercise()
    {
        Assert.True((await _live.StartAsync(_alice)).Success);
        await _live.AddExercisesAsync(_alice, [A], [new LiveSetupChoice(A, 0, 3)]);
        await _live.RemoveAddedAsync(_alice, A);
        var vm = Sheet([new(A, "Cable fly", true)], _ => Task.CompletedTask);
        await Settle(vm);
        vm.ChangeCommand.Execute(null);
        Assert.True(vm.ShowForm);
        vm.IsOneSided = !vm.IsOneSided;
        var before = await _sets.IsOneSidedAsync(_alice, A);
        await vm.NextCommand.ExecuteAsync(null);
        Assert.NotEqual(before, await _sets.IsOneSidedAsync(_alice, A));
    }

    [Fact] public async Task Swap_ShowsTheSlotsSets_AndCloseAddsNothing()
    {
        Assert.True((await _live.StartAsync(_alice)).Success);
        var closed = false;
        var vm = new LiveSetupSheetViewModel(_live, _sets, _alice, [new(A, "Cable fly", true)], Planned, "Old",
            _ => { Assert.Fail("not added"); return Task.CompletedTask; }, () => closed = true);
        await Settle(vm);
        Assert.Equal((2, "Swap exercise", "Instead of Old"), (vm.WorkingSets, vm.PrimaryText, vm.Subtitle));
        vm.CloseCommand.Execute(null);
        Assert.True(closed);
        Assert.Single((await _live.GetOpenAsync(_alice))!.Exercises);
    }
}
