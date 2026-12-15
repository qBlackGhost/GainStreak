using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GymApp.Tests;

/// <summary>The rep range picker (0.28.0, backlog 5c): recommendations, an own range and the limits.</summary>
public class RepRangePickerTests
{
    [Fact] public void WithNoRange_ItStartsOff_OnTheRecommendedNumbers()
    {
        var picker = new RepRangePickerViewModel(compound: true, range: null);
        Assert.True(picker.IsOff);
        Assert.Null(picker.Range);
        Assert.All(picker.Options, o => Assert.False(o.IsSelected));
        Assert.Equal((8, 12), (picker.From, picker.To));
        Assert.False(picker.IsOwn);
    }

    [Fact] public void ARange_ThatIsARecommendation_SelectsIt()
    {
        var picker = new RepRangePickerViewModel(compound: true, new RepRange(4, 6));
        Assert.Equal(RepGoal.Strength, picker.Selected!.Goal);
        Assert.True(picker.Options[1].IsSelected);
        Assert.Equal(new RepRange(4, 6), picker.Range);
    }

    [Fact] public void ChangingANumber_MakesItAnOwnRange_UntilItMatchesAgain()
    {
        var picker = new RepRangePickerViewModel(compound: true, new RepRange(8, 12));
        picker.Options[2].SelectCommand.Execute(null);
        Assert.Equal((15, 20, RepGoal.Endurance), (picker.From, picker.To, picker.Selected!.Goal));

        picker.MoreToCommand.Execute(null);
        Assert.Equal(new RepRange(15, 21), picker.Range);
        Assert.True(picker.IsOwn);
        Assert.Null(picker.Selected);
        Assert.All(picker.Options, o => Assert.False(o.IsSelected));
        Assert.Equal("1 to 50. Used as set on every exercise.", RepRangePickerViewModel.OwnRangeLine);

        picker.FewerToCommand.Execute(null);
        Assert.Equal(RepGoal.Endurance, picker.Selected!.Goal);
        Assert.False(picker.IsOwn);
    }

    [Fact] public void OnAnIsolationExercise_StrengthStaysAtTheMassRange()
    {
        var picker = new RepRangePickerViewModel(compound: false, null);
        var strength = picker.Options[1];
        Assert.Equal(("8–12", RepRanges.StrengthIsolationLine), (strength.RepsText, strength.Line));
        strength.SelectCommand.Execute(null);
        Assert.Equal((new RepRange(8, 12), RepGoal.Strength), (picker.Range!.Value, picker.Selected!.Goal));
        Assert.Equal("Heavy weight", new RepRangePickerViewModel(compound: true, null).Options[1].Line);
    }

    [Fact] public void FromStaysBelowTo_Within1To50()
    {
        var picker = new RepRangePickerViewModel(compound: null, new RepRange(1, 2));
        Assert.False(picker.FewerFromCommand.CanExecute(null));
        Assert.False(picker.MoreFromCommand.CanExecute(null));
        Assert.False(picker.FewerToCommand.CanExecute(null));
        Assert.True(picker.MoreToCommand.CanExecute(null));

        var top = new RepRangePickerViewModel(compound: null, new RepRange(48, 50));
        Assert.False(top.MoreToCommand.CanExecute(null));
        Assert.True(top.MoreFromCommand.CanExecute(null));
        top.MoreFromCommand.Execute(null);
        Assert.Equal(new RepRange(49, 50), top.Range);
        Assert.False(top.MoreFromCommand.CanExecute(null));
        Assert.False(top.FewerToCommand.CanExecute(null));
    }

    [Fact] public void Off_ThenANumber_TurnsItBackOn()
    {
        var picker = new RepRangePickerViewModel(compound: true, new RepRange(8, 12));
        picker.SelectOff();
        Assert.Null(picker.Range);
        Assert.All(picker.Options, o => Assert.False(o.IsSelected));
        picker.MoreFromCommand.Execute(null);
        Assert.Equal(new RepRange(9, 12), picker.Range);
        Assert.True(picker.IsOwn);
    }
}

/// <summary>The rep range sheet: nothing saved before Save; "No rep range" clears it; the step's default is kept as null.</summary>
public class RepRangeSheetTests : IDisposable
{
    private const int BenchPress = 1, DumbbellPress = 3;
    private readonly TestDb _db = new();
    private readonly int _alice;
    private readonly SetService _sets;

    public RepRangeSheetTests()
    {
        _alice = _db.AddUser("alice");
        _sets = new SetService(_db, new WorkoutService(_db, new StreakService(_db), new PointsService(_db)));
    }

    public void Dispose() => _db.Dispose();

    private RepRangeSheetViewModel Sheet(int exerciseId, string name, RepSetting current, Action<RepSetting>? saved = null, Action? close = null) =>
        new(_sets, _alice, exerciseId, isBuiltIn: true, name, current, saved ?? (_ => { }), close ?? (() => { }));

    [Fact] public void AFreshSheet_PicksIncreaseMass_AndTheDefaultStep()
    {
        var sheet = Sheet(BenchPress, "Bench Press", RepSetting.None);
        Assert.Equal(("BENCH PRESS", RepGoal.Mass), (sheet.Kicker, sheet.Picker.Selected!.Goal));
        Assert.Equal(("2.5 kg", "", false), (sheet.StepText, sheet.StepSuffix, sheet.IsChangingStep));

        var dumbbells = Sheet(DumbbellPress, "Dumbbell Bench Press", RepSetting.None);
        Assert.Equal(("2 kg", " per dumbbell"), (dumbbells.StepText, dumbbells.StepSuffix));
    }

    [Fact] public async Task Save_StoresTheRange_AndTheDefaultStepAsNull()
    {
        RepSetting? saved = null;
        var closed = 0;
        var sheet = Sheet(BenchPress, "Bench Press", RepSetting.None, s => saved = s, () => closed++);
        Assert.Equal(RepSetting.None, await _sets.GetRepSettingAsync(_alice, BenchPress));   // nothing before Save

        sheet.Picker.Options[1].SelectCommand.Execute(null);
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.Equal(new RepSetting(new RepRange(4, 6), null), saved);
        Assert.Equal(saved, await _sets.GetRepSettingAsync(_alice, BenchPress));
        Assert.Equal(1, closed);
    }

    [Fact] public async Task ChangingTheStep_SavesIt()
    {
        var sheet = Sheet(BenchPress, "Bench Press", RepSetting.None);
        sheet.ChangeStepCommand.Execute(null);
        Assert.True(sheet.IsChangingStep);
        Assert.Equal(2, sheet.StepIndex);
        sheet.PickStepCommand.Execute("3");
        Assert.Equal(("5 kg", true), (sheet.StepText, sheet.IsStep5));
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.Equal(new RepSetting(new RepRange(8, 12), 5), await _sets.GetRepSettingAsync(_alice, BenchPress));

        // Back to the default: stored as null again
        var again = Sheet(BenchPress, "Bench Press", await _sets.GetRepSettingAsync(_alice, BenchPress));
        Assert.Equal(5, again.StepKg);
        again.PickStepCommand.Execute("2");
        await again.SaveCommand.ExecuteAsync(null);
        Assert.Null((await _sets.GetRepSettingAsync(_alice, BenchPress)).StepKg);
    }

    [Fact] public async Task NoRepRange_ClearsTheRange_AndKeepsTheStep()
    {
        Assert.True((await _sets.SaveRepSettingAsync(_alice, BenchPress, new RepSetting(new RepRange(10, 15), 1))).Success);
        var sheet = Sheet(BenchPress, "Bench Press", await _sets.GetRepSettingAsync(_alice, BenchPress));
        Assert.Equal((new RepRange(10, 15), true), (sheet.Picker.Range!.Value, sheet.Picker.IsOwn));

        sheet.NoRangeCommand.Execute(null);
        Assert.True(sheet.Picker.IsOff);
        Assert.All(sheet.Picker.Options, o => Assert.False(o.IsSelected));
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.Equal(new RepSetting(null, 1, Off: true), await _sets.GetRepSettingAsync(_alice, BenchPress));
        Assert.True(Sheet(BenchPress, "Bench Press", await _sets.GetRepSettingAsync(_alice, BenchPress)).IsNoRange);   // opens as saved
    }

    [Fact] public async Task Cancel_SavesNothing()
    {
        var closed = 0;
        var sheet = Sheet(BenchPress, "Bench Press", RepSetting.None, _ => Assert.Fail("saved"), () => closed++);
        sheet.Picker.Options[2].SelectCommand.Execute(null);
        sheet.PickStepCommand.Execute("0");
        sheet.CancelCommand.Execute(null);
        Assert.Equal(1, closed);
        Assert.Equal(RepSetting.None, await _sets.GetRepSettingAsync(_alice, BenchPress));
    }
}

/// <summary>The exercise page's Rep range row and its "Next time try" line, through the shell.</summary>
[Collection(DataDirectoryCollection.Name)]
public sealed class RepRangePageTests : IAsyncLifetime
{
    private const int BenchPress = 1;
    private readonly TempDataDirectory _data = new();
    private readonly FakePlatform _platform = new() { HasTips = true };
    private ServiceProvider _sp = null!;
    private MainViewModel _shell = null!;
    private WorkoutMenu _menu = null!;
    private int _userId;

    public async Task InitializeAsync()
    {
        _sp = AppServices.Create(localSocial: true, _platform).BuildServiceProvider();
        Assert.Null(await AppStartup.PrepareAsync(_sp, localSocial: true));
        Assert.True((await _sp.GetRequiredService<IAccountService>().RegisterAsync("alice", "alice@example.com", "correct horse 1")).Success);
        _userId = _sp.GetRequiredService<SessionService>().CurrentUser!.Id;
        var splits = _sp.GetRequiredService<SplitService>();
        var preset = (await splits.GetPresetsAsync())[0];
        Assert.True(await splits.SelectAsync(_userId, preset.Id, preset.Variants.FirstOrDefault()?.Id, null));
        _menu = (await _sp.GetRequiredService<WorkoutMenuService>().GetAsync(_userId))!;
        _shell = _sp.GetRequiredService<MainViewModel>();
        _shell.ShowWorkouts();
    }

    public async Task DisposeAsync()
    {
        await _sp.DisposeAsync();
        _data.Dispose();
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    private async Task<ExerciseViewModel> OpenExercise(int exerciseId)
    {
        var day = _menu.Days[0];
        await _sp.GetRequiredService<DayExerciseService>().AddAsync(_userId, day.SplitDayId, exerciseId);   // may be planned already
        _shell.ShowExercise(day, _menu.SplitName, exerciseId);
        var vm = Assert.IsType<ExerciseViewModel>(_shell.Current);
        await Until(() => vm.Title != "" && vm.Rows.Count > 0);
        return vm;
    }

    private static async Task SaveWorkingSet(ExerciseViewModel vm, string kg, string reps)
    {
        foreach (var r in vm.Rows) { r.WeightText = ""; r.RepsText = ""; }
        var row = vm.Rows.First(r => r.IsWorking);
        row.WeightText = kg;
        row.RepsText = reps;
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
    }

    [Fact] public async Task TheRow_OpensTheSheet_AndShowsWhatWasSaved()
    {
        var vm = await OpenExercise(BenchPress);
        Assert.True(vm.HasRepRange);
        Assert.Equal(("Off", ""), (vm.RepRangeName, vm.RepRangeText));

        await vm.OpenRepRangeCommand.ExecuteAsync(null);
        var sheet = Assert.IsType<RepRangeSheetViewModel>(_shell.Popup);
        Assert.Equal(vm.Title, sheet.ExerciseName);
        Assert.True(_shell.GoBack());   // Android's back closes it, saving nothing
        Assert.Null(_shell.Popup);
        Assert.Same(vm, _shell.Current);

        await vm.OpenRepRangeCommand.ExecuteAsync(null);
        await ((RepRangeSheetViewModel)_shell.Popup!).SaveCommand.ExecuteAsync(null);
        Assert.Null(_shell.Popup);
        Assert.Equal(("Increase mass", "8–12"), (vm.RepRangeName, vm.RepRangeText));
    }

    [Fact] public async Task NextTimeTry_FollowsTodaysSavedSets_AndTheRange()
    {
        var sets = _sp.GetRequiredService<SetService>();
        Assert.True((await sets.SaveRepSettingAsync(_userId, BenchPress, new RepSetting(new RepRange(8, 12), null))).Success);
        var vm = await OpenExercise(BenchPress);
        Assert.Null(vm.NextTimeText);   // nothing logged yet

        await SaveWorkingSet(vm, "60", "12");
        Assert.Equal("↑ Next time try 62.5 kg", vm.NextTimeText);
        Assert.True(vm.HasNextTime);

        await SaveWorkingSet(vm, "60", "6");
        Assert.Equal("↓ Next time try 57.5 kg", vm.NextTimeText);

        await SaveWorkingSet(vm, "60", "10");
        Assert.Null(vm.NextTimeText);   // inside the range

        // A new range from the sheet changes it at once
        await vm.OpenRepRangeCommand.ExecuteAsync(null);
        var sheet = (RepRangeSheetViewModel)_shell.Popup!;
        sheet.Picker.Options[1].SelectCommand.Execute(null);   // 4–6
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.Equal(("Increase strength", "↑ Next time try 62.5 kg"), (vm.RepRangeName, vm.NextTimeText));

        await vm.OpenRepRangeCommand.ExecuteAsync(null);
        sheet = (RepRangeSheetViewModel)_shell.Popup!;
        sheet.NoRangeCommand.Execute(null);
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.Equal(("Off", "", (string?)null), (vm.RepRangeName, vm.RepRangeText, vm.NextTimeText));
    }

    [Fact] public async Task ACustomExercise_HasTheRowAndTheLine_InPerDumbbellKilos()
    {
        var created = await _sp.GetRequiredService<ExerciseService>().CreateAsync(_userId, "My dumbbell press", MuscleGroup.Chest);
        Assert.True(created.Success, created.Error);
        var id = created.Exercise!.Id;
        Assert.True((await _sp.GetRequiredService<SetService>().SaveRepSettingAsync(_userId, id, new RepSetting(new RepRange(10, 14), null))).Success);
        var vm = await OpenExercise(id);
        Assert.True(vm.HasRepRange);
        Assert.Equal((RepRanges.Custom, "10–14"), (vm.RepRangeName, vm.RepRangeText));

        await SaveWorkingSet(vm, "20", "14");
        Assert.Equal("↑ Next time try 22 kg per dumbbell", vm.NextTimeText);
    }
}

/// <summary>The live card's weight hint and the range after the set's name.</summary>
public class RepRangeCardTests : IDisposable
{
    private const int BenchPress = 1, DumbbellPress = 3;
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice, _day;
    private readonly LiveWorkoutService _live;
    private readonly SetService _sets;

    public RepRangeCardTests()
    {
        _alice = _db.AddUser("alice");
        _day = _db.AddSplit(_alice, (AppClock.Today.DayOfWeek.ToString(), AppClock.Today.DayOfWeek))[0];
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _sets = new SetService(_db, workouts);
        _live = new LiveWorkoutService(_db, workouts, _sets, new StreakService(_db));
    }

    public void Dispose() => _db.Dispose();

    /// <summary>One exercise planned today, done a week ago as <paramref name="last"/>.</summary>
    private void Plan(int exerciseId, int warmups, params (double Kg, int Reps)[] last)
    {
        using var db = _db.CreateDbContext();
        db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = _day, ExerciseId = exerciseId, Order = 1,
            WarmupSets = warmups, WorkingSets = 3 });
        var date = AppClock.Today.AddDays(-7);
        if (last.Length > 0) db.WorkoutLogs.Add(new WorkoutLog { UserId = _alice, Date = date, SplitDayId = _day });
        for (var i = 0; i < last.Length; i++)
            db.SetLogs.Add(new SetLog { UserId = _alice, ExerciseId = exerciseId, Date = date, SetNumber = i + 1, Kind = SetKind.Working,
                WeightKg = last[i].Kg, Reps = last[i].Reps });
        db.SaveChanges();
    }

    private async Task Range(int exerciseId, int min, int max, double? step = null) =>
        Assert.True((await _sets.SaveRepSettingAsync(_alice, exerciseId, new RepSetting(new RepRange(min, max), step))).Success);

    private async Task<LiveWorkoutCardViewModel> Card()
    {
        var start = await _live.StartAsync(_alice);
        Assert.True(start.Success, start.Error);
        return new LiveWorkoutCardViewModel(_live, _sets, NoLocationProvider.Instance, _alice, start.Workout!,
            _ => { }, _ => Task.CompletedTask, () => { });
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    private static async Task Log(LiveWorkoutCardViewModel card, string kg, string reps)
    {
        card.WeightText = kg;
        card.RepsText = reps;
        await card.NextCommand.ExecuteAsync(null);
        Assert.Null(card.Error);
    }

    [Fact] public async Task TheFirstSet_LooksAtLastTimesFirstWorkingSet()
    {
        Plan(BenchPress, 0, (60, 12), (60, 10));
        await Range(BenchPress, 8, 12);
        var card = await Card();
        await Until(() => card.SetRangeText != "");
        Assert.Equal(("Set 1", " · 8–12 reps"), (card.SetLabel, card.SetRangeText));
        Assert.Equal(("↑ Try 62.5 kg", true, true), (card.WeightHintText, card.ShowWeightHint, card.CanUseWeightHint));
    }

    [Fact] public async Task UpAtTheTop_DownBelowTheBottom_NothingInside()
    {
        Plan(BenchPress, 0);
        await Range(BenchPress, 8, 12);
        var card = await Card();
        await Until(() => card.SetRangeText != "");
        Assert.False(card.ShowWeightHint);   // nothing to look at yet

        await Log(card, "60", "12");
        Assert.Equal(("Set 2", "↑ Try 62.5 kg", true), (card.SetLabel, card.WeightHintText, card.ShowWeightHint));
        await Log(card, "60", "6");
        Assert.Equal(("↓ Try 57.5 kg", true), (card.WeightHintText, card.ShowWeightHint));
        await Log(card, "57.5", "10");   // a 4th set after 10 reps: inside
        Assert.False(card.ShowWeightHint);
        Assert.Null(card.WeightHintText);
    }

    [Fact] public async Task TheHint_NeverContradictsTheBox_LastWeeksSecondSetIsHeavier()
    {
        // Range 5-9; today set 1 = 55 x 10; last week's set 1 was weaker, set 2 = 60 x 10. Set 2's box holds 60, so
        // "↑ Try 57.5" (before the fix) disagreed with it: the hint stays away
        Plan(BenchPress, 0, (50, 10), (60, 10));
        await Range(BenchPress, 5, 9);
        var card = await Card();
        await Until(() => card.SetRangeText != "");
        await Log(card, "55", "10");
        Assert.Equal(("Set 2", "60"), (card.SetLabel, card.WeightText));
        Assert.False(card.ShowWeightHint);
        Assert.Null(card.WeightHintText);
    }

    [Fact] public async Task TheHint_StaysWhenTheBoxIsBelowIt()
    {
        // Last week's set 2 was lighter (50): the box holds 50 and "↑ Try 57.5" is still a step up from today's 55 x 10
        Plan(BenchPress, 0, (50, 10), (50, 10));
        await Range(BenchPress, 5, 9);
        var card = await Card();
        await Until(() => card.SetRangeText != "");
        await Log(card, "55", "10");
        Assert.Equal(("50", "↑ Try 57.5 kg", true), (card.WeightText, card.WeightHintText, card.ShowWeightHint));
    }

    [Fact] public void AgreesWithBox_UpNeedsMoreThanTheBox_DownNeedsLess()
    {
        Assert.False(WeightHint.AgreesWithBox(new(true, 57.5), 60));
        Assert.False(WeightHint.AgreesWithBox(new(true, 60), 60));
        Assert.True(WeightHint.AgreesWithBox(new(true, 62.5), 60));
        Assert.True(WeightHint.AgreesWithBox(new(false, 57.5), 60));
        Assert.False(WeightHint.AgreesWithBox(new(false, 57.5), 55));
        Assert.True(WeightHint.AgreesWithBox(new(true, null), 60));
        Assert.True(WeightHint.AgreesWithBox(new(true, 57.5), null));
    }

    [Fact] public async Task Use_FillsTheBox_AndTheLineGoes_UntilTheBoxChanges()
    {
        Plan(BenchPress, 0, (60, 12));
        await Range(BenchPress, 8, 12);
        var card = await Card();
        await Until(() => card.ShowWeightHint);
        Assert.Equal("60", card.WeightText);

        card.UseWeightHintCommand.Execute(null);
        Assert.Equal("62.5", card.WeightText);
        Assert.False(card.ShowWeightHint);
        Assert.Equal(RepSetting.None with { Range = new RepRange(8, 12) }, await _sets.GetRepSettingAsync(_alice, BenchPress));
        Assert.Empty((await _sets.GetDayAsync(_alice, BenchPress)));   // nothing saved

        card.WeightText = "60";
        Assert.True(card.ShowWeightHint);
    }

    [Fact] public async Task Use_InPerSideMode_FillsWhatGoesOnEachSide()
    {
        Plan(BenchPress, 0, (60, 12));
        await Range(BenchPress, 8, 12);
        Assert.True((await _sets.SaveBarSettingAsync(_alice, BenchPress, new BarSetting(true, 20))).Success);
        var card = await Card();
        await Until(() => card.IsPerSide && card.ShowWeightHint);
        Assert.Equal("↑ Try 62.5 kg", card.WeightHintText);   // the total
        card.UseWeightHintCommand.Execute(null);
        Assert.Equal("21.25", card.WeightText);
        Assert.False(card.ShowWeightHint);
    }

    [Fact] public async Task Dumbbells_SayPerDumbbell_AndStep2Kg()
    {
        Plan(DumbbellPress, 0, (20, 12));
        await Range(DumbbellPress, 8, 12);
        var card = await Card();
        await Until(() => card.ShowWeightHint);
        Assert.Equal("↑ Try 22 kg per dumbbell", card.WeightHintText);
    }

    [Fact] public async Task NoWeight_IsWordsOnly_WithoutUse()
    {
        Plan(BenchPress, 0, (0, 25));
        await Range(BenchPress, 15, 20, step: 5);
        var card = await Card();
        await Until(() => card.WeightHintText is not null);
        Assert.Equal(("↑ Try a harder version", true, false), (card.WeightHintText, card.ShowWeightHint, card.CanUseWeightHint));
    }

    [Fact] public async Task NoHint_OnAWarmUp_ADrop_OrASetBeingChanged()
    {
        Plan(BenchPress, 1, (60, 12));
        await Range(BenchPress, 8, 12);
        var card = await Card();
        await Until(() => card.SetLabel == "Warm-up");
        await Task.Delay(100);   // the settings have loaded
        Assert.Equal(("", false), (card.SetRangeText, card.ShowWeightHint));

        await Log(card, "40", "10");
        await Until(() => card.ShowWeightHint);
        Assert.Equal(" · 8–12 reps", card.SetRangeText);

        card.WeightText = "60";
        card.RepsText = "12";
        await card.LogAndDropCommand.ExecuteAsync(null);
        Assert.True(card.IsDropping);
        Assert.Equal(("", false), (card.SetRangeText, card.ShowWeightHint));
        await card.EndDropCommand.ExecuteAsync(null);
        Assert.Equal(("↑ Try 62.5 kg", true), (card.WeightHintText, card.ShowWeightHint));

        card.Chips[1].TapCommand.Execute(null);   // changing set 1
        Assert.True(card.IsEditing);
        Assert.Equal(("", false), (card.SetRangeText, card.ShowWeightHint));
        card.CancelEditCommand.Execute(null);
        Assert.True(card.ShowWeightHint);
    }

    [Fact] public async Task NoRange_NoHint_AndARangeSetLater_ShowsAfterARefresh()
    {
        Plan(BenchPress, 0, (60, 12));
        var card = await Card();
        await Task.Delay(100);
        Assert.Equal(("", false, (string?)null), (card.SetRangeText, card.ShowWeightHint, card.WeightHintText));

        await Range(BenchPress, 8, 12);   // on the exercise page
        card.Refresh(card.Info);
        await Until(() => card.ShowWeightHint);
        Assert.Equal(" · 8–12 reps", card.SetRangeText);
    }
}
