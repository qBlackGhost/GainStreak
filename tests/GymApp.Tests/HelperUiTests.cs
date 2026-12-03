using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GymApp.Tests;

/// <summary>The Helper sheet (0.28.0, backlog 5d) through the shell: the day page's chip, the three steps, the built list
/// (shuffle, swap, remove, save, start today only), the suggestions and Android's back.</summary>
[Collection(DataDirectoryCollection.Name)]
public sealed class HelperUiTests : IAsyncLifetime
{
    private const int LatPulldown = 8, BarbellRow = 9, SeatedCableRow = 10;
    private readonly TempDataDirectory _data = new();
    private readonly FakePlatform _platform = new() { HasTips = true, HasLiveWorkout = true };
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
        // Push and Pull on the next two days: today is a rest day
        new TestDb(_sp.GetRequiredService<IDbContextFactory<AppDbContext>>())
            .AddSplit(_userId, ("Push", AppClock.Today.AddDays(1).DayOfWeek), ("Pull", AppClock.Today.AddDays(2).DayOfWeek));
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

    private MenuDay Push => _menu.Days.Single(d => d.Name == "Push");
    private MenuDay Pull => _menu.Days.Single(d => d.Name == "Pull");

    private async Task<(DayViewModel Day, HelperSheetViewModel Helper)> OpenHelper(MenuDay day)
    {
        _shell.ShowDay(day, _menu.SplitName);
        var page = Assert.IsType<DayViewModel>(_shell.Current);
        Assert.True(page.HasHelper);
        page.OpenHelperCommand.Execute(null);
        var helper = Assert.IsType<HelperSheetViewModel>(_shell.Popup);
        await Until(() => !helper.IsLoading);
        return (page, helper);
    }

    private static async Task ToResult(HelperSheetViewModel helper)
    {
        await helper.NextCommand.ExecuteAsync(null);
        await helper.NextCommand.ExecuteAsync(null);
        await helper.NextCommand.ExecuteAsync(null);
        Assert.True(helper.IsResult);
    }

    [Fact] public async Task TheChip_IsOnThePhonesOnly()
    {
        _platform.HasTips = false;
        _shell.ShowDay(Push, _menu.SplitName);
        Assert.False(Assert.IsType<DayViewModel>(_shell.Current).HasHelper);
    }

    [Fact] public async Task AnEmptyDay_OpensOnStep1_WithTheDaysFocus_ThenTimeAndReps()
    {
        var (_, helper) = await OpenHelper(Push);
        Assert.True(helper.IsMuscles);
        Assert.Equal(("Step 1 of 3", "Which muscles?"), (helper.Kicker, helper.Title));
        Assert.True(helper.Presets.Single(p => p.Preset == FocusPreset.Push).IsSelected);
        Assert.All(helper.MuscleChips, c => Assert.False(c.IsSelected));

        await helper.NextCommand.ExecuteAsync(null);
        Assert.Equal(("Step 2 of 3", "How long have you got?", true, false), (helper.Kicker, helper.Title, helper.Dot2, helper.Dot3));
        Assert.Equal(45, helper.SelectedTime!.Minutes);
        Assert.Equal("A full session, up to 10 exercises", helper.Times.Last().Line);

        await helper.NextCommand.ExecuteAsync(null);
        Assert.Equal(("Step 3 of 3", "How many reps?", "Build workout"), (helper.Kicker, helper.Title, helper.NextLabel));
        Assert.Equal(RepGoal.Mass, helper.Picker.Selected!.Goal);
    }

    [Fact] public async Task AMuscleChip_ClearsThePreset_AndNextWaitsForAChoice()
    {
        var (_, helper) = await OpenHelper(Push);
        helper.MuscleChips.Single(c => c.Muscle == Muscle.Calves).ToggleCommand.Execute(null);
        Assert.All(helper.Presets, p => Assert.False(p.IsSelected));
        Assert.Equal([Muscle.Calves], helper.Focus!.Muscles);
        helper.MuscleChips.Single(c => c.Muscle == Muscle.Calves).ToggleCommand.Execute(null);
        Assert.Null(helper.Focus);
        Assert.False(helper.NextCommand.CanExecute(null));
        helper.Presets.Single(p => p.Preset == FocusPreset.Legs).ToggleCommand.Execute(null);
        Assert.True(helper.NextCommand.CanExecute(null));
    }

    [Fact] public async Task TheResult_SavesToTheDay_AndGoesBackToItsPage()
    {
        var (page, helper) = await OpenHelper(Push);
        await ToResult(helper);
        Assert.Equal(("Push · 8–12 reps", "Your workout"), (helper.Kicker, helper.Title));
        Assert.Equal(5, helper.Rows.Count);
        Assert.Equal("≈ 45 min · 15 sets", helper.SummaryText);
        Assert.All(helper.Rows, r => Assert.Equal("3 sets × 8–12 reps", r.RepsText));
        Assert.Equal([1, 2, 3, 4, 5], helper.Rows.Select(r => r.Number));
        Assert.Equal(("Save to Push", false), (helper.SaveLabel, helper.HasExistingList));
        Assert.True(helper.ShowStartToday);   // today is a rest day
        var ids = helper.Rows.Select(r => r.ExerciseId).ToList();

        await helper.SaveCommand.ExecuteAsync(null);
        Assert.Null(_shell.Popup);
        Assert.Same(page, _shell.Current);
        await Until(() => page.Items.Count == 5);
        Assert.Equal(ids, page.Items.Select(i => i.ExerciseId));
        Assert.All(page.Items, i => Assert.Equal(3, i.Sets));
        var sets = _sp.GetRequiredService<SetService>();
        Assert.All(ids, id => Assert.Equal(new RepRange(8, 12), sets.GetRepSettingAsync(_userId, id).Result.Range));
        Assert.Equal(new RepRange(8, 12), (await _sp.GetRequiredService<WorkoutBuilderService>().LoadAsync(_userId, Push.SplitDayId)).LastRange);
    }

    [Fact] public async Task Strength_KeepsIsolationAt8To12_AndIsPreselectedNextTime()
    {
        var (_, helper) = await OpenHelper(Push);
        await helper.NextCommand.ExecuteAsync(null);
        await helper.NextCommand.ExecuteAsync(null);
        helper.Picker.Options[1].SelectCommand.Execute(null);
        await helper.NextCommand.ExecuteAsync(null);
        Assert.Equal("Push · 4–6 reps", helper.Kicker);
        foreach (var row in helper.Rows)
            Assert.Equal(row.Compound == true ? "3 sets × 4–6 reps" : "3 sets × 8–12 reps", row.RepsText);

        helper.CloseCommand.Execute(null);
        var (_, again) = await OpenHelper(Push);
        Assert.Equal(RepGoal.Strength, again.Picker.Selected!.Goal);
    }

    [Fact] public async Task NoLimit_SaysSo()
    {
        var (_, helper) = await OpenHelper(Push);
        await helper.NextCommand.ExecuteAsync(null);
        helper.Times.Last().PickCommand.Execute(null);
        await helper.NextCommand.ExecuteAsync(null);
        await helper.NextCommand.ExecuteAsync(null);
        Assert.Equal(("Push · No limit", true, 7), (helper.Kicker, helper.IsNoLimit, helper.Rows.Count));
    }

    [Fact] public async Task Remove_AndSwap_ChangeTheList_BackClosesThePickerFirst()
    {
        var (_, helper) = await OpenHelper(Push);
        await ToResult(helper);
        helper.Rows[4].RemoveCommand.Execute(null);
        Assert.Equal((4, "≈ 35 min · 12 sets"), (helper.Rows.Count, helper.SummaryText));

        var first = helper.Rows[0];
        await first.SwapCommand.ExecuteAsync(null);
        Assert.True(helper.IsSwapping);
        Assert.Equal(($"Swap {first.Name}", "in the list"), (helper.SwapPicker!.Title, helper.SwapPicker.UnavailableText));
        Assert.True(_shell.GoBack());   // closes the picker only
        Assert.False(helper.IsSwapping);
        Assert.Same(helper, _shell.Popup);

        await first.SwapCommand.ExecuteAsync(null);
        var inList = helper.Rows.Select(r => r.ExerciseId).ToHashSet();
        var pick = helper.SwapPicker!.Groups.SelectMany(g => g.Items).First(i => i.IsAvailable && !inList.Contains(i.ExerciseId));
        Assert.All(helper.SwapPicker.Groups.SelectMany(g => g.Items).Where(i => inList.Contains(i.ExerciseId)), i => Assert.False(i.IsAvailable));
        pick.ToggleCommand.Execute(null);
        await Until(() => !helper.IsSwapping);
        Assert.Equal((pick.ExerciseId, pick.Name, 1, 4), (helper.Rows[0].ExerciseId, helper.Rows[0].Name, helper.Rows[0].Number, helper.Rows.Count));
    }

    [Fact] public async Task Back_StepsBack_ThenClosesTheSheet()
    {
        var (page, helper) = await OpenHelper(Push);
        await helper.NextCommand.ExecuteAsync(null);
        await helper.NextCommand.ExecuteAsync(null);
        Assert.True(_shell.GoBack());
        Assert.True(helper.IsTime);
        helper.BackCommand.Execute(null);   // the sheet's ‹ Back does the same
        Assert.True(helper.IsMuscles);
        Assert.True(_shell.GoBack());
        Assert.Null(_shell.Popup);
        Assert.Same(page, _shell.Current);
    }

    [Fact] public async Task StartTodayOnly_GoesHome_AndStartsTheOneOffWorkout()
    {
        var (_, helper) = await OpenHelper(Push);
        await ToResult(helper);
        var ids = helper.Rows.Select(r => r.ExerciseId).ToList();
        await helper.StartTodayCommand.ExecuteAsync(null);
        Assert.Null(_shell.Popup);
        var home = Assert.IsType<HomeViewModel>(_shell.Current);
        await Until(() => home.Live is not null);
        Assert.Null(home.Live!.Info.SplitDayId);
        Assert.Equal(ids, home.Live.Info.Plan.Select(e => e.ExerciseId));
        Assert.Empty(await _sp.GetRequiredService<DayExerciseService>().GetListAsync(_userId, Push.SplitDayId));   // not saved
    }

    [Fact] public async Task ADayWithExercises_ShowsSuggestions_AddOne_ThenANewList()
    {
        var days = _sp.GetRequiredService<DayExerciseService>();
        foreach (var id in new[] { LatPulldown, BarbellRow, SeatedCableRow })
            Assert.True((await days.AddAsync(_userId, Pull.SplitDayId, id)).Success);
        var (page, helper) = await OpenHelper(Pull);
        Assert.True(helper.IsSuggestions);
        Assert.Equal(("Pull", "Helper"), (helper.Kicker, helper.Title));
        Assert.Equal(["Back 3", "Biceps 0", "Shoulders 0"], helper.Counts.Select(c => c.Text));
        Assert.Equal([false, true, true], helper.Counts.Select(c => c.IsZero));
        Assert.Equal(3, helper.Suggestions.Count);
        Assert.False(helper.IsComplete);

        var curl = helper.Suggestions[0];
        Assert.Equal("No biceps exercise yet", curl.Reason);
        await curl.AddCommand.ExecuteAsync(null);
        Assert.True(curl.IsAdded);
        Assert.Equal("Added to Pull", curl.Reason);
        Assert.Equal(["Back 3", "Biceps 1", "Shoulders 0"], helper.Counts.Select(c => c.Text));
        Assert.Same(helper, _shell.Popup);   // stays open
        await Until(() => page.Items.Count == 4);
        Assert.Equal((curl.Suggestion.Exercise.Id, 3), (page.Items[3].ExerciseId, page.Items[3].Sets));

        helper.BuildNewCommand.Execute(null);
        Assert.True(helper.IsMuscles);
        Assert.True(_shell.GoBack());   // back to the suggestions it came from
        Assert.True(helper.IsSuggestions);

        helper.BuildNewCommand.Execute(null);
        await ToResult(helper);
        Assert.Equal((true, "Pull already has 4", "Add to Pull", 0), (helper.HasExistingList, helper.ModeQuestion, helper.SaveLabel, helper.ModeIndex));
        helper.ReplaceModeCommand.Execute(null);
        Assert.Equal(("Save to Pull", 1), (helper.SaveLabel, helper.ModeIndex));
        var ids = helper.Rows.Select(r => r.ExerciseId).ToList();
        await helper.SaveCommand.ExecuteAsync(null);
        Assert.Null(_shell.Popup);
        Assert.Equal(ids, (await days.GetListAsync(_userId, Pull.SplitDayId)).Select(x => x.ExerciseId));
    }

    [Fact] public async Task ACompleteDay_SaysSo()
    {
        var days = _sp.GetRequiredService<DayExerciseService>();
        foreach (var id in new[] { 8, 9, 10, 18, 20, 17, 11, 76 })
            Assert.True((await days.AddAsync(_userId, Pull.SplitDayId, id)).Success);
        var (_, helper) = await OpenHelper(Pull);
        Assert.True(helper.IsComplete);
        Assert.Equal(("Pull looks complete", "8 exercises · 24 sets · ≈ 70 min. Nothing to add."), (helper.CompleteTitle, helper.CompleteLine));
        helper.CloseCommand.Execute(null);
        Assert.Null(_shell.Popup);
    }

    [Fact] public async Task TheSameSeed_BuildsTheSameList_AndShuffleDrawsAgain()
    {
        HelperSheetViewModel Sheet(int seed) => new(_sp.GetRequiredService<WorkoutBuilderService>(), _sp.GetRequiredService<WorkoutService>(),
            _userId, Pull.SplitDayId, "Pull", () => Task.CompletedTask, () => { }, _ => Task.CompletedTask, new Random(seed));
        var a = Sheet(3);
        var b = Sheet(3);
        await a.LoadAsync();
        await b.LoadAsync();
        await ToResult(a);
        await ToResult(b);
        Assert.Equal(a.Rows.Select(r => r.ExerciseId), b.Rows.Select(r => r.ExerciseId));

        var seen = new HashSet<string> { string.Join(",", a.Rows.Select(r => r.ExerciseId)) };
        for (var i = 0; i < 10; i++)
        {
            a.ShuffleCommand.Execute(null);
            seen.Add(string.Join(",", a.Rows.Select(r => r.ExerciseId)));
        }
        Assert.True(seen.Count > 1);
    }
}
