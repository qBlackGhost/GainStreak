using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Tests;

/// <summary>One side at a time (0.28.0, backlog 2b): one weight, left and right reps; the better side counts, except for PRs
/// (0.29.0), which compare both sides added up.</summary>
public class PerHandRuleTests
{
    [Theory]
    [InlineData("One-Arm Dumbbell Row", true)]
    [InlineData("One Arm Cable Pushdown", true)]
    [InlineData("Bulgarian Split Squat", true)]
    [InlineData("Preacher Hammer Curl", true)]
    [InlineData("Single-leg press", true)]
    [InlineData("Dumbbell Curl", false)]
    [InlineData("Walking Lunge", false)]
    public void Defaults_ByName(string name, bool oneSided) => Assert.Equal(oneSided, PerHand.IsOneSidedByDefault(name));

    [Fact] public void Text()
    {
        Assert.Equal("20 kg × 12/10", PerHand.Set("20", 12, 12, 10));
        Assert.Equal("20 kg × 8", PerHand.Set("20", 8, null, null));
        Assert.Equal("12/10", PerHand.Reps(12, 12, 10));
    }

    [Theory]
    [InlineData(12, 10, null)]
    [InlineData(0, 10, null)]                       // one side failed
    [InlineData(101, 10, "Reps must be 0 to 100 on each side.")]
    [InlineData(12, null, "Enter the reps for both sides.")]
    public void Sides_AreChecked(int? left, int? right, string? error) =>
        Assert.Equal(error, SetService.SidesError(new SetInput(SetKind.Working, 1, 20, left, right)));

    [Fact] public void ThePr_AHeavierSetWins()
    {
        var d = new DateOnly(2026, 11, 30);
        var h = PrCalculator.Compute([new SetEntry(d, 1, SetKind.Working, 12, 20, 12, 10), new SetEntry(d, 2, SetKind.Working, 8, 22.5, 7, 8)]);
        Assert.Equal((22.5, 8), (h.Current!.WeightKg, h.Current.Reps));
    }

    [Theory]
    [InlineData(10, 10, 10, true)]
    [InlineData(10, 10, 9, false)]                   // the same total
    [InlineData(10, 8, 12, true)]                    // one more in total, though left went down
    [InlineData(10, 9, 9, false)]
    [InlineData(12, 5, 5, true)]                     // heavier
    public void ThePr_ComparesBothSidesAddedUp(double kg, int left, int right, bool pr)
    {
        var d = new DateOnly(2026, 12, 1);
        SetEntry first = new(d, 1, SetKind.Working, 10, 10, 9, 10);
        SetEntry next = new(d.AddDays(1), 1, SetKind.Working, Math.Max(left, right), kg, left, right);
        var h = PrCalculator.Compute([first, next]);

        Assert.Equal(pr ? (left, right) : (9, 10), (h.Current!.Left!.Value, h.Current.Right!.Value));
        Assert.Equal(pr, PrCalculator.IsSessionPr([next], PrCalculator.RecordBefore([first], null, next.Date)));
        Assert.Equal(pr ? 0 : (int?)null, PrPrompts.NewPrRow(
            [new DraftSet(SetKind.Working, kg, next.Reps, left, right)], [first], [], next.Date));
    }

    [Fact] public void ThePr_PicksTheBestSetByTotal_ThenTheMoreEvenOne()
    {
        var d = new DateOnly(2026, 12, 1);
        var h = PrCalculator.Compute([new(d, 1, SetKind.Working, 12, 20, 12, 7), new(d, 2, SetKind.Working, 12, 20, 8, 12),
            new(d, 3, SetKind.Working, 10, 20, 10, 10)]);
        Assert.Equal((10, 10), (h.Current!.Left!.Value, h.Current.Right!.Value));
        Assert.Equal(OneRepMax.Epley(20, 10), h.Current.OneRepMaxKg, 6);
    }

    [Fact] public void ARecordWithoutSides_CountsItsRepsForBoth()
    {
        var best = new PrEntry(new DateOnly(2026, 12, 1), 20, 10, 0, PrEntryKind.Pr);
        Assert.False(PrCalculator.Beats(20, 10, best, 10, 10));
        Assert.True(PrCalculator.Beats(20, 11, best, 10, 11));
    }
}

public class PerHandServiceTests : IDisposable
{
    private const int OneArmRow = 11, DumbbellBench = 3;
    private readonly TestDb _db = new();
    private readonly int _alice;
    private readonly SetService _sets;

    public PerHandServiceTests()
    {
        _alice = _db.AddUser("alice");
        _sets = new SetService(_db);
    }

    public void Dispose() => _db.Dispose();

    [Fact] public async Task ASetWithSides_StoresTheBetterSideAsItsReps()
    {
        Assert.True((await _sets.SaveDayAsync(_alice, OneArmRow, [new SetInput(SetKind.Working, 0, 20, 12, 10)])).Success);
        var set = Assert.Single(await _sets.GetDayAsync(_alice, OneArmRow));
        Assert.Equal((12, 12, 10), (set.Reps, set.Left, set.Right));
    }

    [Fact] public async Task AnEditedPr_KeepsBothSides_AndRecentPrsShowThem()
    {
        var day = new DateOnly(2026, 12, 1);
        Assert.True((await _sets.SetPrAsync(_alice, OneArmRow, 20, 0, null, day, left: 9, right: 10)).Success);
        await _sets.SaveDayAsync(_alice, OneArmRow, [new SetInput(SetKind.Working, 0, 20, 10, 10)], day.AddDays(1));

        var history = await _sets.GetHistoryAsync(_alice, OneArmRow);
        Assert.Equal((10, 9, 10), (history.Pr.Entries[0].Reps, history.Pr.Entries[0].Left!.Value, history.Pr.Entries[0].Right!.Value));
        var recent = Assert.Single(await _sets.GetRecentPrsAsync(_alice));
        Assert.Equal((10, 10, 9, 10), (recent.Left!.Value, recent.Right!.Value, recent.PrevLeft!.Value, recent.PrevRight!.Value));
        Assert.Equal("20 kg × 10/10", new RecentPrViewModel(recent).Value);
        Assert.Equal("20 kg, left 10, right 10", new RecentPrViewModel(recent).SpokenValue);

        var image = PrShareImage.From("Row", recent.Date, recent.WeightKg, recent.Reps, recent.PrevWeightKg, recent.PrevReps,
            recent.PrevDate, recent.Date, UnitSystem.Metric, recent.Left, recent.Right, recent.PrevLeft, recent.PrevRight);
        Assert.Equal(("× 10/10 · today", "+1 rep"), (image.NowSub, image.GainText));
    }

    [Fact] public async Task AnEditedPr_WithOneSideOnly_IsRefused() =>
        Assert.False((await _sets.SetPrAsync(_alice, OneArmRow, 20, 10, left: 10)).Success);

    [Fact] public async Task BothSidesAtZero_IsRefused() =>
        Assert.False((await _sets.SaveDayAsync(_alice, OneArmRow, [new SetInput(SetKind.Working, 0, 20, 0, 0)])).Success);

    [Fact] public async Task TheSwitch_DefaultsByName_ThenFollowsTheUser()
    {
        Assert.Equal([OneArmRow], await _sets.GetOneSidedAsync(_alice, [OneArmRow, DumbbellBench]));
        await _sets.SaveOneSidedAsync(_alice, OneArmRow, false);
        await _sets.SaveOneSidedAsync(_alice, DumbbellBench, true);
        Assert.Equal([DumbbellBench], await _sets.GetOneSidedAsync(_alice, [OneArmRow, DumbbellBench]));

        var bob = _db.AddUser("bob");   // only for alice
        Assert.True(await _sets.IsOneSidedAsync(bob, OneArmRow));
    }

    [Fact] public async Task TheBarSetting_LeavesTheSwitchAlone()
    {
        await _sets.SaveOneSidedAsync(_alice, OneArmRow, false);
        await _sets.SaveBarSettingAsync(_alice, OneArmRow, new BarSetting(true, 20));
        Assert.False(await _sets.IsOneSidedAsync(_alice, OneArmRow));
    }
}

/// <summary>The live card and the exercise page on a one-sided exercise.</summary>
public class PerHandScreenTests : IDisposable
{
    private const int OneArmRow = 11, PplPush = 1;
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice;
    private readonly LiveWorkoutService _live;
    private readonly SetService _sets;

    public PerHandScreenTests()
    {
        _alice = _db.AddUser("alice");
        var day = _db.AddSplit(_alice, (AppClock.Today.DayOfWeek.ToString(), AppClock.Today.DayOfWeek))[0];
        using (var db = _db.CreateDbContext())
        {
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = day, ExerciseId = OneArmRow, Order = 1, WorkingSets = 2 });
            db.SaveChanges();
        }
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _sets = new SetService(_db, workouts);
        _live = new LiveWorkoutService(_db, workouts, _sets, new StreakService(_db));
    }

    public void Dispose() => _db.Dispose();

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    private async Task<LiveWorkoutCardViewModel> Card()
    {
        var start = await _live.StartAsync(_alice);
        Assert.True(start.Success, start.Error);
        var card = new LiveWorkoutCardViewModel(_live, _sets, GymApp.App.NoLocationProvider.Instance, _alice, start.Workout!,
            _ => { }, _ => Task.CompletedTask, () => { });
        await Until(() => card.IsOneSided);
        return card;
    }

    [Fact] public async Task Card_LogsLeftAndRight_AndKeepsThemAcrossSets()
    {
        var card = await Card();
        Assert.Equal("Right", card.RepsLabel);
        card.WeightText = "20";
        card.RepsText = "10";
        Assert.False(card.CanNext);   // the left side is missing
        card.LeftRepsText = "12";
        await card.NextCommand.ExecuteAsync(null);
        Assert.Null(card.Error);

        Assert.Equal("1: 20×12/10", card.Chips[0].Text);
        card.LeftRepsText = "11";
        card.RepsText = "11";
        await card.NextCommand.ExecuteAsync(null);

        var sets = await _sets.GetDayAsync(_alice, OneArmRow);
        Assert.Equal([(12, 12, 10), (11, 11, 11)], sets.Select(s => (s.Reps, s.Left!.Value, s.Right!.Value)));
    }

    [Fact] public async Task Card_ChangingASet_EditsBothSides()
    {
        var card = await Card();
        card.WeightText = "20";
        card.LeftRepsText = "12";
        card.RepsText = "10";
        await card.NextCommand.ExecuteAsync(null);

        card.Chips[0].TapCommand.Execute(null);
        Assert.Equal(("12", "10"), (card.LeftRepsText, card.RepsText));
        Assert.True(card.EditUnchanged);
        card.RepsText = "11";
        await card.SaveEditCommand.ExecuteAsync(null);
        var set = Assert.Single(await _sets.GetDayAsync(_alice, OneArmRow));
        Assert.Equal((12, 12, 11), (set.Reps, set.Left, set.Right));
    }

    [Fact] public async Task ExercisePage_TheSwitchShowsLeftAndRight_AndSavesThem()
    {
        var session = new SessionService();
        using (var db = _db.CreateDbContext()) session.SignIn(db.Users.Single(u => u.Id == _alice));
        var days = new DayExerciseService(_db);
        Assert.True((await days.AddAsync(_alice, PplPush, 3)).Success);   // Dumbbell Bench Press: two-sided by default
        var vm = new ExerciseViewModel(_sets, days, session, () => null!);
        vm.Load(new MenuDay(PplPush, "Push", "", 1, true, []), "PPL", 3);
        await Until(() => vm.Rows.Count > 0);
        Assert.False(vm.IsOneSided);

        vm.Rows[0].WeightText = "30";
        vm.Rows[0].RepsText = "8";
        vm.IsOneSided = true;   // what's typed becomes both sides
        Assert.Equal(("8", "8"), (vm.Rows[0].LeftRepsText, vm.Rows[0].RepsText));
        Assert.Equal("LEFT", vm.RepsHeader);
        vm.Rows[0].RepsText = "6";
        await vm.SaveCommand.ExecuteAsync(null);
        var set = Assert.Single(await _sets.GetDayAsync(_alice, 3));
        Assert.Equal((8, 8, 6), (set.Reps, set.Left, set.Right));
        Assert.True(await _sets.IsOneSidedAsync(_alice, 3));

        vm.IsOneSided = false;   // the better side stays as the reps
        Assert.Equal("8", vm.Rows[0].RepsText);

        // ＋ Warm-up and ＋ Set took over from the counters: the warm-up goes first, the line counts the rows
        var working = vm.WorkingSets;
        vm.MoreWarmupCommand.Execute(null);
        Assert.True(vm.Rows[0].IsWarmup);
        Assert.Equal("1 warm-up · " + (working == 1 ? "1 working set" : $"{working} working sets"), vm.PlanSummary);
        vm.IsOneSided = true;   // the boxes are labelled inside, so an empty one has no placeholder
        Assert.Equal(("", ""), (vm.Rows[0].LeftRepsPlaceholder, vm.Rows[0].RepsPlaceholder));
    }
}
