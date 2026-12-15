using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Tests;

/// <summary>Drop sets (0.28.0, backlog 2a): a lighter set right after a working set. Volume yes, PRs and the plan no.</summary>
public class DropSetRuleTests
{
    private static readonly DateOnly Day = new(2026, 10, 5);
    private static SetEntry S(int n, SetKind kind, double kg = 80, int reps = 8) => new(Day, n, kind, reps, kg);

    [Theory]
    [InlineData(80, 65)]      // 64 rounds to 65
    [InlineData(100, 80)]
    [InlineData(65, 52.5)]
    [InlineData(2.5, 0)]      // never the same weight again
    [InlineData(0, 0)]
    public void DropWeight_About20PercentLighter_ToTheNearest2Point5(double previous, double expected) =>
        Assert.Equal(expected, LiveWorkoutRules.DropWeight(previous));

    [Fact] public void TheChain_CountsDropsAfterTheLastWorkingSet()
    {
        Assert.Null(LiveWorkoutRules.DropsAfterLastWorking([]));
        Assert.Null(LiveWorkoutRules.DropsAfterLastWorking([S(1, SetKind.Warmup)]));
        Assert.Equal(0, LiveWorkoutRules.DropsAfterLastWorking([S(1, SetKind.Warmup), S(2, SetKind.Working)]));
        Assert.Equal(2, LiveWorkoutRules.DropsAfterLastWorking([S(1, SetKind.Working), S(2, SetKind.Drop), S(3, SetKind.Drop)]));
        Assert.False(LiveWorkoutRules.CanAddDrop([S(1, SetKind.Working), S(2, SetKind.Drop), S(3, SetKind.Drop), S(4, SetKind.Drop)]));
    }

    [Fact] public void Drops_DontFillTheExercise()
    {
        var x = new LiveExercise(1, 0, 2, [S(1, SetKind.Working), S(2, SetKind.Drop), S(3, SetKind.Drop)]);
        Assert.False(x.IsFilled);
        Assert.Equal(new LiveSet(SetKind.Working, 2), LiveWorkoutRules.NextSet(x));
    }

    [Fact] public void Drops_NeverCountForPrs()
    {
        var h = PrCalculator.Compute([S(1, SetKind.Working, 80, 8), S(2, SetKind.Drop, 120, 12)]);
        Assert.Equal((80.0, 8), (h.Current!.WeightKg, h.Current.Reps));
        Assert.Single(h.Entries);
    }

    [Fact] public void Drops_CountForVolumeAndReps_NotTheWeightBadges()
    {
        var inputs = new BadgeInputs
        {
            Sets = [Badges.Working(Badges.D(0), 100, reps: 10), new BadgeSet(Badges.D(0), 1, 2, SetKind.Drop, 10, 50)],
        };
        Assert.Equal(1, Badges.One("heavy-lifter", inputs).Tier);   // 1,000 + 500 = 1,500
        var heavyDrop = new BadgeInputs { Sets = [Badges.Working(Badges.D(0), 60), new BadgeSet(Badges.D(0), 1, 2, SetKind.Drop, 5, 150)] };
        Assert.False(Badges.One("triple-digits", heavyDrop).Earned);
    }

    [Fact] public void SaveDay_ADropMustFollowAWorkingSet_AtMostThree()
    {
        SetInput W(SetKind k) => new(k, 8, 60);
        Assert.Null(SetService.DropError([W(SetKind.Warmup), W(SetKind.Working), W(SetKind.Drop), W(SetKind.Drop), W(SetKind.Working), W(SetKind.Drop)]));
        Assert.NotNull(SetService.DropError([W(SetKind.Drop)]));
        Assert.NotNull(SetService.DropError([W(SetKind.Warmup), W(SetKind.Drop)]));
        Assert.NotNull(SetService.DropError([W(SetKind.Working), W(SetKind.Drop), W(SetKind.Drop), W(SetKind.Drop), W(SetKind.Drop)]));
    }

    [Fact] public void LastTime_ShowsDropsAfterTheirSet() =>
        Assert.Equal("Last time (5 Oct): warm-up 40×10 | 80×8 · ↓65×10 · 80×7",
            new CheckInExerciseViewModel(null!, new CheckInExerciseInfo(1, "Chest press", 1, 2, [],
                [S(1, SetKind.Warmup, 40, 10), S(2, SetKind.Working), S(3, SetKind.Drop, 65, 10), S(4, SetKind.Working, 80, 7)])).LastSessionText);
}

/// <summary>Drops through the live workout's service and card.</summary>
public class DropSetLiveTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly int _alice;
    private readonly List<int> _ex;
    private readonly LiveWorkoutService _live;
    private readonly SetService _sets;

    public DropSetLiveTests()
    {
        _alice = _db.AddUser("alice");
        var day = _db.AddSplit(_alice, (AppClock.Today.DayOfWeek.ToString(), AppClock.Today.DayOfWeek))[0];
        _ex = _db.AddDayExercises(_alice, day, 2, warmupSets: 0, workingSets: 2);
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _sets = new SetService(_db, workouts);
        _live = new LiveWorkoutService(_db, workouts, _sets, new StreakService(_db));
    }

    public void Dispose() => _db.Dispose();

    private List<SetLog> Sets(int exerciseId)
    {
        using var db = _db.CreateDbContext();
        return db.SetLogs.AsNoTracking().Where(s => s.UserId == _alice && s.ExerciseId == exerciseId).OrderBy(s => s.SetNumber).ToList();
    }

    private async Task<LiveWorkoutCardViewModel> Card()
    {
        var start = await _live.StartAsync(_alice);
        Assert.True(start.Success, start.Error);
        return new LiveWorkoutCardViewModel(_live, _sets, GymApp.App.NoLocationProvider.Instance, _alice, start.Workout!,
            _ => { }, _ => Task.CompletedTask, () => { });
    }

    private static async Task Log(LiveWorkoutCardViewModel card, string kg, string reps, bool drop = false)
    {
        card.WeightText = kg;
        card.RepsText = reps;
        if (drop) await card.LogDropCommand.ExecuteAsync(null);
        else await card.NextCommand.ExecuteAsync(null);
        Assert.Null(card.Error);
    }

    /// <summary>"↓ Drop" beside Next: logs the working set and opens drop mode on its exercise.</summary>
    private static async Task LogAndDrop(LiveWorkoutCardViewModel card, string kg, string reps)
    {
        card.WeightText = kg;
        card.RepsText = reps;
        await card.LogAndDropCommand.ExecuteAsync(null);
        Assert.Null(card.Error);
    }

    [Fact] public async Task Service_ADropFollowsItsSet_AndRefusesOtherwise()
    {
        await _live.StartAsync(_alice);
        var drop = new SetInput(SetKind.Drop, 10, 50);
        Assert.False((await _live.SaveSetAsync(_alice, _ex[0], drop)).Success);   // nothing to follow
        await _live.SaveSetAsync(_alice, _ex[0], new SetInput(SetKind.Working, 8, 60));
        for (var i = 0; i < LiveWorkoutRules.MaxDropsPerSet; i++)
            Assert.True((await _live.SaveSetAsync(_alice, _ex[0], drop)).Success);
        Assert.False((await _live.SaveSetAsync(_alice, _ex[0], drop)).Success);
        Assert.Equal([SetKind.Working, SetKind.Drop, SetKind.Drop, SetKind.Drop], Sets(_ex[0]).Select(s => s.Kind));
    }

    [Fact] public async Task Card_DropAfterASet_ChainsLighter_ThenDoneGoesBackToTheNextSet()
    {
        var card = await Card();
        Assert.True(card.ShowDropBeside);
        await LogAndDrop(card, "80", "8");
        Assert.True(card.IsDropping);
        Assert.False(card.ShowNext);
        Assert.Equal("Drop after set 1", card.SetLabel);
        Assert.Equal(("65", "8", "Cancel"), (card.WeightText, card.RepsPlaceholder, card.DropBackLabel));
        Assert.Equal(["1: 80×8", "↓ —×—", "2: —×—"], card.Chips.Select(c => c.Text));

        await Log(card, "65", "10", drop: true);
        Assert.True(card.IsDropping);   // stays on drops
        Assert.Equal(("Drop 2 after set 1", "52.5", "Done"), (card.SetLabel, card.WeightText, card.DropBackLabel));

        await card.EndDropCommand.ExecuteAsync(null);
        Assert.False(card.IsDropping);
        Assert.Equal("Set 2 of 2", card.SetLabel);
        Assert.Equal(["1: 80×8", "↓ 65×10", "2: —×—"], card.Chips.Select(c => c.Text));
        Assert.False(card.Info.Plan[0].IsFilled);   // a drop isn't a planned set
    }

    [Fact] public async Task Card_CancelBeforeTheFirstDrop_SavesNothing()
    {
        var card = await Card();
        await LogAndDrop(card, "80", "8");
        await card.EndDropCommand.ExecuteAsync(null);
        Assert.Single(Sets(_ex[0]));
        Assert.Equal("Set 2 of 2", card.SetLabel);
    }

    [Fact] public async Task Card_DropOnTheLastSet_StaysOnTheExercise_AndDoneMovesOn()
    {
        var card = await Card();
        await Log(card, "80", "8");
        await LogAndDrop(card, "80", "8");   // the last set: Drop keeps the card on this exercise

        var first = card.Info.Exercises.First(e => e.ExerciseId == _ex[0]).Name;
        Assert.Equal(first, card.ExerciseName);
        Assert.Equal("Drop after set 2", card.SetLabel);
        await Log(card, "65", "10", drop: true);
        Assert.Equal(first, card.ExerciseName);   // a drop never moves the card on

        await card.EndDropCommand.ExecuteAsync(null);   // Done: on to the next exercise
        Assert.NotEqual(first, card.ExerciseName);
        Assert.Equal([SetKind.Working, SetKind.Working, SetKind.Drop], Sets(_ex[0]).Select(s => s.Kind));
    }

    [Fact] public async Task Card_AfterNext_TheDropIsAddedWhileChangingTheLastWorkingSet()
    {
        var card = await Card();
        await Log(card, "80", "8");
        card.Chips[0].TapCommand.Execute(null);   // back to set 1, logged with Next
        Assert.True(card.ShowDropInEdit);
        card.RepsText = "9";
        await card.EditAndDropCommand.ExecuteAsync(null);   // saves the change, then the drop
        Assert.True(card.IsDropping);
        Assert.False(card.ShowDropInEdit);
        Assert.Equal("Drop after set 1", card.SetLabel);
        Assert.Equal(9, Sets(_ex[0])[0].Reps);
        await Log(card, "65", "10", drop: true);
        Assert.Equal([SetKind.Working, SetKind.Drop], Sets(_ex[0]).Select(s => s.Kind));

        // Not on an earlier working set
        await card.EndDropCommand.ExecuteAsync(null);
        await Log(card, "80", "8");
        card.Chips[0].TapCommand.Execute(null);
        Assert.False(card.ShowDropInEdit);
    }

    [Fact] public async Task Card_TheRingWaitsForTheDrops_WhenTheSetBeforeThemCompletesTheExercise()
    {
        var card = await Card();
        var logged = 0; var completing = 0;
        card.SetLogged += (_, _) => logged++;
        card.ExerciseCompleting += (_, _) => completing++;
        await Log(card, "80", "8");
        Assert.Equal((1, 0), (logged, completing));   // an ordinary set: nothing for the ring

        await LogAndDrop(card, "80", "8");   // completes the exercise, drops follow
        Assert.Equal((1, 1), (logged, completing));   // held, but the ring has not been released
        await Log(card, "65", "10", drop: true);
        Assert.Equal(1, logged);   // still waiting after the first drop
        await card.EndDropCommand.ExecuteAsync(null);
        Assert.Equal(2, logged);   // Done: now the ring moves
    }

    [Fact] public async Task Card_TheRingMovesWhenTheDropIsCancelled_AndAfterTheThirdDrop()
    {
        var card = await Card();
        var logged = 0;
        card.SetLogged += (_, _) => logged++;
        await Log(card, "80", "8");
        await LogAndDrop(card, "80", "8");
        Assert.Equal(1, logged);
        await card.EndDropCommand.ExecuteAsync(null);   // Cancel with no drop
        Assert.Equal(2, logged);

        var third = await Card();
        var loggedThird = 0;
        third.SetLogged += (_, _) => loggedThird++;
        await Log(third, "80", "8");
        await LogAndDrop(third, "80", "8");
        for (var i = 0; i < LiveWorkoutRules.MaxDropsPerSet; i++) await Log(third, "60", "8", drop: true);
        Assert.Equal(2, loggedThird);   // the second set's save is held; the third drop releases the ring once
    }

    [Fact] public async Task Card_TheThirdDrop_EndsTheChain()
    {
        var card = await Card();
        await LogAndDrop(card, "80", "8");
        await Log(card, "65", "8", drop: true);
        await Log(card, "52.5", "8", drop: true);
        await Log(card, "40", "8", drop: true);
        Assert.False(card.IsDropping);
        Assert.Equal("Set 2 of 2", card.SetLabel);
    }

    [Fact] public async Task AWatcherRefresh_KeepsDropModeAndTyping()
    {
        var card = await Card();
        await LogAndDrop(card, "80", "8");
        card.RepsText = "9";
        card.Refresh((await _live.GetOpenAsync(_alice))!);   // Home's refresh from the watcher
        Assert.True(card.IsDropping);
        Assert.Equal(("Drop after set 1", "65", "9"), (card.SetLabel, card.WeightText, card.RepsText));
    }

    [Fact] public async Task Card_ChangingADrop_KeepsItADrop()
    {
        var card = await Card();
        await LogAndDrop(card, "80", "8");
        await Log(card, "65", "8", drop: true);
        await card.EndDropCommand.ExecuteAsync(null);

        card.Chips[1].TapCommand.Execute(null);
        Assert.Equal("Changing drop after set 1", card.SetLabel);
        card.RepsText = "11";
        await card.SaveEditCommand.ExecuteAsync(null);
        Assert.Equal((SetKind.Drop, 11), (Sets(_ex[0])[1].Kind, Sets(_ex[0])[1].Reps));
    }

    [Fact] public async Task CheckInSheet_KeepsDropsUnderTheirSet()
    {
        await _live.StartAsync(_alice);
        await _live.SaveSetAsync(_alice, _ex[0], new SetInput(SetKind.Working, 8, 80));
        await _live.SaveSetAsync(_alice, _ex[0], new SetInput(SetKind.Drop, 10, 65));
        var info = (await _live.GetOpenAsync(_alice))!.Exercises.First(e => e.ExerciseId == _ex[0]);
        var sheet = new CheckInViewModel(new WorkoutService(_db, new StreakService(_db), new PointsService(_db)), _sets,
            new WorkoutMenuService(_db), () => null!, _alice, _ => { }, () => { });
        var vm = new CheckInExerciseViewModel(sheet, info);
        Assert.Equal(["1", "↓", "2"], vm.Rows.Select(r => r.Tag));
        Assert.Equal("Drop after set 1", vm.Rows[1].Label);
        Assert.Equal(SetKind.Drop, vm.Rows[1].ToInput()!.Kind);
    }
}
