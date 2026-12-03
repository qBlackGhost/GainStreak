using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GymApp.Tests;

/// <summary>The profile's default rep range (0.28.0, backlog 5) and the exercises' exceptions to it.</summary>
public class DefaultRepRangeTests : IDisposable
{
    private const int BenchPress = 1, LatPulldown = 8, HammerCurl = 20;
    private static readonly RepRange Mass = new(8, 12), Strength = new(4, 6), Endurance = new(15, 20);
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice;
    private readonly SetService _sets;
    private readonly DayExerciseService _days;
    private readonly WorkoutService _workouts;
    private readonly WorkoutBuilderService _builder;

    public DefaultRepRangeTests()
    {
        _alice = _db.AddUser("alice");
        _workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _days = new DayExerciseService(_db);
        _sets = new SetService(_db, _workouts);
        var live = new LiveWorkoutService(_db, _workouts, _sets, new StreakService(_db));
        _builder = new WorkoutBuilderService(_db, _days, _sets, live, _workouts);
    }

    public void Dispose() => _db.Dispose();

    private async Task Default(RepRange? range) => Assert.True((await _sets.SaveDefaultRepRangeAsync(_alice, range)).Success);
    private Task<RepSetting> Setting(int exerciseId) => _sets.GetRepSettingAsync(_alice, exerciseId);
    private async Task Own(int exerciseId, RepRange? range, bool off = false) =>
        Assert.True((await _sets.SaveRepSettingAsync(_alice, exerciseId, new RepSetting(range, null, off))).Success);

    private RepRangeSheetViewModel Sheet(int exerciseId, RepSetting current) =>
        new(_sets, _alice, exerciseId, isBuiltIn: true, "Bench Press", current, _ => { }, () => { });

    [Fact] public void AStrengthDefault_KeepsIsolationAtMass_AndAnOwnDefaultIsUsedAsSet()
    {
        Assert.Equal(Mass, RepRanges.FromDefault(Strength, compound: false));
        Assert.Equal(Strength, RepRanges.FromDefault(Strength, compound: true));
        Assert.Equal(Strength, RepRanges.FromDefault(Strength, compound: null));
        Assert.Equal(Endurance, RepRanges.FromDefault(Endurance, compound: false));
        Assert.Equal(new RepRange(5, 7), RepRanges.FromDefault(new RepRange(5, 7), compound: false));
    }

    [Fact] public async Task ExercisesFollowTheDefault_UnlessTheyHaveTheirOwn_OrNone()
    {
        Assert.Null(await _sets.GetDefaultRepRangeAsync(_alice));
        Assert.Null((await Setting(BenchPress)).InUse);

        await Default(Strength);
        Assert.Equal(Strength, (await Setting(BenchPress)).InUse);
        var curl = await Setting(HammerCurl);
        Assert.Equal((Mass, true), (curl.InUse!.Value, curl.StrengthKeptAtMass));

        await Own(BenchPress, Endurance);
        await Own(HammerCurl, null, off: true);
        Assert.Equal(Endurance, (await Setting(BenchPress)).InUse);
        Assert.Null((await Setting(HammerCurl)).InUse);

        await Default(null);
        Assert.Equal(Endurance, (await Setting(BenchPress)).InUse);
        Assert.Null((await Setting(LatPulldown)).InUse);
        Assert.False((await _sets.SaveDefaultRepRangeAsync(_alice, new RepRange(12, 8))).Success);
    }

    [Fact] public async Task TheExerciseSheet_StartsOnUseMyDefault_AndACardMakesItThisExercisesOwn()
    {
        await Default(Mass);
        var sheet = Sheet(BenchPress, await Setting(BenchPress));
        Assert.Equal((true, true, false, "Use my default · 8–12"), (sheet.HasDefault, sheet.UsesDefault, sheet.IsNoRange, sheet.DefaultLabel));
        Assert.All(sheet.Picker.Options, o => Assert.False(o.IsSelected));

        sheet.PickStepCommand.Execute("3");   // only the step changes: it keeps following
        await sheet.SaveCommand.ExecuteAsync(null);
        var saved = await Setting(BenchPress);
        Assert.Equal((null, 5d, false), (saved.Range, saved.StepKg!.Value, saved.Off));

        sheet = Sheet(BenchPress, saved);
        sheet.Picker.Options[0].SelectCommand.Execute(null);   // even the default's own card pins it here
        Assert.False(sheet.UsesDefault);
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.Equal(Mass, (await Setting(BenchPress)).Range);

        sheet = Sheet(BenchPress, await Setting(BenchPress));
        sheet.UseDefaultCommand.Execute(null);
        Assert.Equal((true, true), (sheet.UsesDefault, sheet.Picker.IsOff));
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.Null((await Setting(BenchPress)).Range);

        sheet = Sheet(BenchPress, await Setting(BenchPress));
        sheet.NoRangeCommand.Execute(null);
        Assert.Equal((false, true), (sheet.UsesDefault, sheet.IsNoRange));
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.True((await Setting(BenchPress)).Off);
    }

    [Fact] public async Task TheExerciseRow_SaysWhereTheRangeComesFrom()
    {
        Assert.Equal("Off", ExerciseViewModel.RepRangeLine(await Setting(BenchPress), true));
        await Default(Strength);
        Assert.Equal("Your default · Increase strength", ExerciseViewModel.RepRangeLine(await Setting(BenchPress), true));
        Assert.Equal("Your default · strength keeps this at mass", ExerciseViewModel.RepRangeLine(await Setting(HammerCurl), false));
        await Own(BenchPress, Endurance);
        Assert.Equal("Only this exercise", ExerciseViewModel.RepRangeLine(await Setting(BenchPress), true));
        await Own(BenchPress, null, off: true);
        Assert.Equal("Off for this exercise", ExerciseViewModel.RepRangeLine(await Setting(BenchPress), true));
        await Default(new RepRange(5, 7));
        Assert.Equal("Your default", ExerciseViewModel.RepRangeLine(await Setting(LatPulldown), true));
    }

    [Fact] public async Task TheDefaultSheet_StartsOff_ExplainsStrength_AndSaves()
    {
        RepRange? saved = null;
        var sheet = new DefaultRepRangeSheetViewModel(_sets, _alice, null, r => saved = r, () => { });
        Assert.True(sheet.Picker.IsOff);
        Assert.False(sheet.ShowStrengthNote);
        sheet.Picker.Options[1].SelectCommand.Execute(null);
        Assert.True(sheet.ShowStrengthNote);
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.Equal(Strength, saved);
        Assert.Equal(Strength, await _sets.GetDefaultRepRangeAsync(_alice));

        sheet = new DefaultRepRangeSheetViewModel(_sets, _alice, saved, r => saved = r, () => { });
        sheet.OffCommand.Execute(null);
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.Null(await _sets.GetDefaultRepRangeAsync(_alice));
    }

    [Fact] public async Task TheHelper_SavesNothingForTheDefault_AndAnotherPickOnlyWhereNothingIsSet()
    {
        await Default(Mass);
        await Own(LatPulldown, Endurance);
        await Own(HammerCurl, null, off: true);

        await _builder.SetRangesAsync(_alice, [BenchPress, LatPulldown, HammerCurl], BuilderReps.Recommended);
        Assert.Null((await Setting(BenchPress)).Range);

        await _builder.SetRangesAsync(_alice, [BenchPress, LatPulldown, HammerCurl], new BuilderReps(null, new RepRange(6, 9)));
        Assert.Equal(new RepRange(6, 9), (await Setting(BenchPress)).Range);
        Assert.Equal(Endurance, (await Setting(LatPulldown)).Range);
        Assert.True((await Setting(HammerCurl)).Off);
        Assert.Equal(Mass, await _sets.GetDefaultRepRangeAsync(_alice));   // the default stays
    }

    [Fact] public async Task TheHelper_StartsOnTheDefault_AndMarksExercisesWithTheirOwnRange()
    {
        var day = _db.AddSplit(_alice, ("Pull", AppClock.Today.DayOfWeek))[0];
        await Default(Strength);
        async Task<HelperSheetViewModel> Build()
        {
            var helper = new HelperSheetViewModel(_builder, _workouts, _alice, day, "Pull", () => Task.CompletedTask, () => { },
                _ => Task.CompletedTask, new Random(1));
            await helper.LoadAsync();
            Assert.Equal(RepGoal.Strength, helper.Picker.Selected!.Goal);
            for (var i = 0; i < 3; i++) await helper.NextCommand.ExecuteAsync(null);
            return helper;
        }

        var first = (await Build()).Rows[0].ExerciseId;
        await Own(first, Endurance);
        var rows = (await Build()).Rows;
        Assert.Equal("3 sets × 15–20 reps · yours", rows.Single(r => r.ExerciseId == first).RepsText);
        Assert.All(rows.Where(r => r.ExerciseId != first), r => Assert.DoesNotContain("yours", r.RepsText));
    }
}

/// <summary>Profile → Settings → Training → Rep range, through the app's shell.</summary>
[Collection(DataDirectoryCollection.Name)]
public class DefaultRepRangeProfileTests : IAsyncLifetime
{
    private readonly TempDataDirectory _data = new();
    private readonly FakePlatform _platform = new() { HasTips = true };
    private ServiceProvider _sp = null!;

    public async Task InitializeAsync()
    {
        _sp = AppServices.Create(localSocial: true, _platform).BuildServiceProvider();
        Assert.Null(await AppStartup.PrepareAsync(_sp, localSocial: true));
        Assert.True((await _sp.GetRequiredService<IAccountService>().RegisterAsync("alice", "alice@example.com", "correct horse 1")).Success);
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

    [Fact] public async Task TheRow_ShowsOff_ThenWhatTheSheetSaved()
    {
        var shell = _sp.GetRequiredService<MainViewModel>();
        var profile = _sp.GetRequiredService<ProfileViewModel>();
        Assert.True(profile.ShowRepRangeRow);
        await Until(() => profile.DefaultRepRangeSummary == "Off");

        profile.OpenDefaultRepRangeCommand.Execute(null);
        var sheet = Assert.IsType<DefaultRepRangeSheetViewModel>(shell.Popup);
        sheet.Picker.Options[0].SelectCommand.Execute(null);
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.Null(shell.Popup);
        Assert.Equal("Increase mass", profile.DefaultRepRangeSummary);

        var again = _sp.GetRequiredService<ProfileViewModel>();
        await Until(() => again.DefaultRepRangeSummary == "Increase mass");
    }
}
