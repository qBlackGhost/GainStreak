using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GymApp.Tests;

/// <summary>The split Helper's rules (0.29.0).</summary>
public class SplitHelperRulesTests
{
    private const int Ppl = 1, UpperLower = 2, PplUpperLower = 3, FullBody = 4, Bro = 5;

    [Theory]
    [InlineData(2, FullBody)]
    [InlineData(3, FullBody)]
    [InlineData(4, UpperLower)]
    [InlineData(5, PplUpperLower)]
    [InlineData(6, Ppl)]
    public void TheSuggestion_HasTheDaysPicked_AlsoForANewLifter(int days, int preset)
    {
        foreach (var time in Enum.GetValues<LiftingTime>())
            Assert.Equal(new SplitPick(preset, days), SplitHelper.Suggest(days, time).Pick);
    }

    [Theory]
    [InlineData(4, SplitFocus.MoreRest, FullBody, 3)]
    [InlineData(5, SplitFocus.OneMuscleADay, Bro, 5)]
    [InlineData(5, SplitFocus.MoreRest, UpperLower, 4)]
    [InlineData(6, SplitFocus.OneMuscleADay, Bro, 5)]
    [InlineData(6, SplitFocus.MoreRest, PplUpperLower, 5)]
    public void TheFocus_ChangesTheSuggestion(int days, SplitFocus focus, int preset, int presetDays) =>
        Assert.Equal(new SplitPick(preset, presetDays), SplitHelper.Suggest(days, LiftingTime.SixMonthsOrMore, focus).Pick);

    [Fact] public void TheFocus_IsAskedOnlyWhenItChangesTheAnswer()
    {
        foreach (var days in Enumerable.Range(SplitHelper.MinDays, 5))
        {
            Assert.Empty(SplitHelper.Focuses(days, LiftingTime.UnderSixMonths));
            var focuses = SplitHelper.Focuses(days, LiftingTime.SixMonthsOrMore);
            Assert.Equal(days >= 4, focuses.Count > 0);
            Assert.Equal(focuses.Count, focuses.Select(f => SplitHelper.Suggest(days, LiftingTime.SixMonthsOrMore, f).Pick).Distinct().Count());
        }
        Assert.DoesNotContain(SplitFocus.OneMuscleADay, SplitHelper.Focuses(4, LiftingTime.SixMonthsOrMore));
    }

    [Fact] public async Task EverySuggestion_IsAPresetTheAppHas_WithReasonsAndAnotherOption()
    {
        using var db = new TestDb();
        var presets = await new SplitService(db, new PointsService(db)).GetPresetsAsync();
        bool Exists(SplitPick p) => presets.Any(s => s.Id == p.PresetId && s.Variants.Any(v => v.Pattern.Count(c => c == 'W') == p.Days));

        foreach (var days in Enumerable.Range(SplitHelper.MinDays, 5))
            foreach (var time in Enum.GetValues<LiftingTime>())
                foreach (var focus in Enum.GetValues<SplitFocus>())
                {
                    var s = SplitHelper.Suggest(days, time, focus);
                    Assert.True(Exists(s.Pick) && Exists(s.Other));
                    Assert.NotEqual(s.Pick, s.Other);
                    Assert.NotEmpty(s.Reasons);
                }
    }
}

/// <summary>The split Helper through the shell: the Splits page's chip, the questions, the suggestion and the split's page.</summary>
[Collection(DataDirectoryCollection.Name)]
public sealed class SplitHelperUiTests : IAsyncLifetime
{
    private readonly TempDataDirectory _data = new();
    private readonly FakePlatform _platform = new() { HasTips = true };
    private ServiceProvider _sp = null!;
    private MainViewModel _shell = null!;

    public async Task InitializeAsync()
    {
        _sp = AppServices.Create(localSocial: true, _platform).BuildServiceProvider();
        Assert.Null(await AppStartup.PrepareAsync(_sp, localSocial: true));
        Assert.True((await _sp.GetRequiredService<IAccountService>().RegisterAsync("alice", "alice@example.com", "correct horse 1")).Success);
        _shell = _sp.GetRequiredService<MainViewModel>();
    }

    public async Task DisposeAsync()
    {
        await _sp.DisposeAsync();
        _data.Dispose();
    }

    private async Task<SplitHelperSheetViewModel> OpenHelper()
    {
        _shell.ShowSplits();
        var page = Assert.IsType<SplitsViewModel>(_shell.Current);
        for (var i = 0; i < 300 && page.Presets.Count < 5; i++) await Task.Delay(10);
        Assert.True(page.HasHelper);
        page.OpenHelperCommand.Execute(null);
        return Assert.IsType<SplitHelperSheetViewModel>(_shell.Popup);
    }

    private async Task Use(int days)
    {
        var helper = await OpenHelper();
        helper.PickNewLifterCommand.Execute(null);
        helper.DayOptions.Single(d => d.Days == days).PickCommand.Execute(null);
        helper.NextCommand.Execute(null);
        helper.FinishCommand.Execute(null);
        await Assert.IsType<SplitDetailViewModel>(_shell.Current).UseCommand.ExecuteAsync(null);
    }

    [Fact] public void TheChip_IsOnThePhonesOnly()
    {
        _platform.HasTips = false;
        _shell.ShowSplits();
        Assert.False(Assert.IsType<SplitsViewModel>(_shell.Current).HasHelper);
    }

    [Fact] public async Task TwoDays_OpensFullBodyWithTwoDaysPicked_AndSavesOnlyOnUse()
    {
        var helper = await OpenHelper();
        Assert.True(helper.IsNewLifter);
        helper.DayOptions.Single(d => d.Days == 2).PickCommand.Execute(null);
        Assert.Equal("See my split", helper.NextLabel);
        helper.NextCommand.Execute(null);

        Assert.Equal(("Full Body", "2 days a week", "Set it up"), (helper.Name, helper.DaysText, helper.FinishLabel));
        Assert.Equal(2, helper.Cells.Count(c => c.IsTraining));
        Assert.False(helper.HasListsNote);
        helper.FinishCommand.Execute(null);

        Assert.Null(_shell.Popup);
        var detail = Assert.IsType<SplitDetailViewModel>(_shell.Current);
        Assert.Equal("2", detail.TrainCount);   // the preset's default is 3
        Assert.True(detail.ShowHelperNote);
        Assert.Null(_sp.GetRequiredService<SessionService>().CurrentUser!.SelectedSplitId);

        await detail.UseCommand.ExecuteAsync(null);
        Assert.False(detail.ShowHelperNote);
        Assert.Equal(4, _sp.GetRequiredService<SessionService>().CurrentUser!.SelectedSplitId);
    }

    [Fact] public async Task TheOtherOption_TakesTheCardsPlace_AndBack()
    {
        var helper = await OpenHelper();
        helper.DayOptions.Single(d => d.Days == 6).PickCommand.Execute(null);
        helper.NextCommand.Execute(null);
        Assert.Equal(("Push / Pull / Legs", "Upper / Lower"), (helper.Name, helper.OtherName));

        helper.SwapCommand.Execute(null);
        Assert.Equal(("Upper / Lower", "Push / Pull / Legs"), (helper.Name, helper.OtherName));
        helper.SwapCommand.Execute(null);
        Assert.Equal("Push / Pull / Legs", helper.Name);
    }

    [Fact] public async Task ASplitInUse_FillsTheDays_AndOffersDoneWhenItAlreadyFits()
    {
        await Use(4);
        var helper = await OpenHelper();
        Assert.Equal((4, true), (helper.Days, helper.IsExperienced));
        helper.NextCommand.Execute(null);
        Assert.True(helper.IsFocus);
        helper.NextCommand.Execute(null);

        Assert.Equal(("Your split already fits", "Done"), (helper.Title, helper.FinishLabel));
        helper.SwapCommand.Execute(null);
        Assert.Equal("Set it up", helper.FinishLabel);
        Assert.Contains("Your Upper / Lower lists are kept", helper.ListsNote);
        helper.SwapCommand.Execute(null);
        helper.FinishCommand.Execute(null);
        Assert.Null(_shell.Popup);
        Assert.IsType<SplitsViewModel>(_shell.Current);
    }

    [Fact] public async Task TheSameSplitWithOtherDays_IsAChangeToSave()
    {
        await Use(3);
        var helper = await OpenHelper();
        helper.DayOptions.Single(d => d.Days == 2).PickCommand.Execute(null);
        helper.NextCommand.Execute(null);
        Assert.False(helper.IsInUse);
        Assert.False(helper.HasListsNote);
        helper.FinishCommand.Execute(null);
        var detail = Assert.IsType<SplitDetailViewModel>(_shell.Current);
        Assert.Equal("Save", detail.UseLabel);
        Assert.EndsWith("tap Save.", detail.HelperNote);
    }

    [Fact] public async Task Back_GoesAPageBack_ThenCloses()
    {
        var helper = await OpenHelper();
        helper.PickExperiencedCommand.Execute(null);
        helper.DayOptions.Single(d => d.Days == 5).PickCommand.Execute(null);
        helper.NextCommand.Execute(null);
        helper.FocusOptions.Single(f => f.Focus == SplitFocus.OneMuscleADay).PickCommand.Execute(null);
        helper.NextCommand.Execute(null);
        Assert.Equal("Bro Split", helper.Name);

        Assert.True(_shell.GoBack());
        Assert.True(helper.IsFocus);
        Assert.True(_shell.GoBack());
        Assert.True(helper.IsWeek);
        Assert.True(_shell.GoBack());
        Assert.Null(_shell.Popup);
        Assert.IsType<SplitsViewModel>(_shell.Current);
    }
}
