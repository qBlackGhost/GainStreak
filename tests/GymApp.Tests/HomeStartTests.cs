using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GymApp.Tests;

/// <summary>Home's Start workout on the phones (0.28.0): undoing today's check-in brings the button back without a
/// restart.</summary>
[Collection(DataDirectoryCollection.Name)]
public sealed class HomeStartTests : IAsyncLifetime
{
    private readonly TempDataDirectory _data = new();
    private ServiceProvider _sp = null!;
    private int _userId;

    public async Task InitializeAsync()
    {
        _sp = AppServices.Create(localSocial: true, new FakePlatform { HasLiveWorkout = true }).BuildServiceProvider();
        Assert.Null(await AppStartup.PrepareAsync(_sp, localSocial: true));
        Assert.True((await _sp.GetRequiredService<IAccountService>().RegisterAsync("alice", "alice@example.com", "correct horse 1")).Success);
        _userId = _sp.GetRequiredService<SessionService>().CurrentUser!.Id;
        var splits = _sp.GetRequiredService<SplitService>();
        var preset = (await splits.GetPresetsAsync())[0];
        Assert.True(await splits.SelectAsync(_userId, preset.Id, preset.Variants.FirstOrDefault()?.Id, AppClock.Today.DayOfWeek));
        var workouts = _sp.GetRequiredService<WorkoutService>();
        var day = (await workouts.GetCheckInAsync(_userId)).PlannedDay;
        Assert.NotNull(day);
        if ((await workouts.GetCheckInAsync(_userId)).Exercises.Count == 0)
            Assert.True((await _sp.GetRequiredService<DayExerciseService>().AddAsync(_userId, day.SplitDayId, 3)).Success);
    }

    public async Task DisposeAsync()
    {
        await _sp.DisposeAsync();
        _data.Dispose();
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 300 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    [Fact] public async Task UndoingToday_BringsStartWorkoutBack()
    {
        var workouts = _sp.GetRequiredService<WorkoutService>();
        var exercise = (await workouts.GetCheckInAsync(_userId)).Exercises[0];
        var sets = Enumerable.Repeat(new SetInput(SetKind.Working, 8, 40), Math.Max(1, exercise.WorkingSets)).ToList();
        Assert.True((await _sp.GetRequiredService<SetService>().SaveDayAsync(_userId, exercise.ExerciseId, sets)).Success);
        var log = await workouts.LogTodayAsync(_userId);
        Assert.True(log.Success, log.Error);
        var shell = _sp.GetRequiredService<MainViewModel>();
        shell.ShowHome();
        var home = Assert.IsType<HomeViewModel>(shell.Current);
        await Until(() => home.ShowDoneRow);
        Assert.False(home.CanStart);

        // The pop-up names the points (2: not verified at a gym), the streak before and after, and that the sets stay
        await home.StartUndoCommand.ExecuteAsync(null);
        Assert.True(home.IsConfirmingUndo);
        Assert.Contains(new PopupTag("−2 Workout", true), home.UndoTags);
        Assert.Contains(new PopupTag("Streak 1 → 0", true), home.UndoTags);
        Assert.Equal(new PopupTag("Sets kept", false), home.UndoTags[^1]);

        await home.ConfirmUndoCommand.ExecuteAsync(null);

        Assert.True(home.ShowStartRow);
        Assert.True(home.CanStart);
    }

    [Fact] public async Task StartingAWorkout_TellsTheViewToScrollToTheTop()
    {
        var shell = _sp.GetRequiredService<MainViewModel>();
        shell.ShowHome();
        var home = Assert.IsType<HomeViewModel>(shell.Current);
        await Until(() => home.CanStart);
        var scrolled = 0;
        home.LiveStarted += (_, _) => scrolled++;

        await home.StartWorkoutCommand.ExecuteAsync(null);

        Assert.NotNull(home.Live);
        Assert.Equal(1, scrolled);
    }

    [Fact] public async Task RestDayPicks_GoThroughTheSetUpPopup_AndClosingItKeepsThem()
    {
        // A start weekday that leaves today as a rest day
        var splits = _sp.GetRequiredService<SplitService>();
        var workouts = _sp.GetRequiredService<WorkoutService>();
        var preset = (await splits.GetPresetsAsync())[0];
        for (var offset = 1; offset < 7 && (await workouts.GetCheckInAsync(_userId)).PlannedDay is not null; offset++)
            Assert.True(await splits.SelectAsync(_userId, preset.Id, preset.Variants.FirstOrDefault()?.Id, AppClock.Today.AddDays(offset).DayOfWeek));
        Assert.Null((await workouts.GetCheckInAsync(_userId)).PlannedDay);
        var shell = _sp.GetRequiredService<MainViewModel>();
        shell.ShowHome();
        var home = Assert.IsType<HomeViewModel>(shell.Current);
        await Until(() => home.CanStart);

        await home.StartWorkoutCommand.ExecuteAsync(null);
var picker = Assert.IsType<RestDayPickerViewModel>(home.Picker);
        picker.Groups.SelectMany(g => g.Items).First().ToggleCommand.Execute(null);
        await picker.StartCommand.ExecuteAsync(null);

        var sheet = Assert.IsType<LiveSetupSheetViewModel>(shell.Popup);
        Assert.Null(home.Live);
        sheet.CloseCommand.Execute(null);
        Assert.Null(shell.Popup);
        Assert.Same(picker, home.Picker);
        Assert.Equal(1, picker.PickedCount);

        await picker.StartCommand.ExecuteAsync(null);
        sheet = Assert.IsType<LiveSetupSheetViewModel>(shell.Popup);
        await Until(() => !sheet.IsLoading);
        Assert.Equal(("For today's workout", "Start · 1 exercise"), (sheet.Subtitle, sheet.PrimaryText));
        sheet.MoreWorkingCommand.Execute(null);
        await sheet.NextCommand.ExecuteAsync(null);

        Assert.Null(shell.Popup);
        Assert.Null(home.Picker);
        Assert.Equal(WorkoutService.DefaultPickedSets + 1, Assert.Single(home.Live!.Info.Exercises).WorkingSets);
    }

    [Fact] public async Task CompletingAnExercise_HoldsTheRing_UntilTheViewReleasesIt()
    {
        var shell = _sp.GetRequiredService<MainViewModel>();
        shell.ShowHome();
        var home = Assert.IsType<HomeViewModel>(shell.Current);
        await Until(() => home.CanStart);
        await home.StartWorkoutCommand.ExecuteAsync(null);
        home.RingChanged += (_, _) => { };   // a view is listening: it will release the fill
        var exercise = home.Live!.Info.CurrentExerciseId ?? home.Live.Info.Plan[0].ExerciseId;

        var heldAt = -1.0;
        var shown = 0;
        home.RingChanged += (_, _) => shown++;
        var start = home.ProgressSweep;
        for (var i = 0; i < 12 && !home.HoldingFill; i++)
        {
            var before = home.ProgressSweep;
            home.Live!.WeightText = "40";
            home.Live.RepsText = "8";
            await home.Live.NextCommand.ExecuteAsync(null);
            if (home.HoldingFill) heldAt = before;
            else Assert.Equal(start, home.ProgressSweep);   // a set that doesn't finish the exercise moves nothing
        }
        Assert.Equal(1, shown);   // told once: when the exercise completed

        Assert.True(home.HoldingFill);   // the last set of the first exercise
        Assert.Equal(heldAt, home.ProgressSweep);   // the ring still shows the old fill
        home.ReleaseFill();
        home.ApplyFill();   // the view does this a moment later when the arc first appears
        Assert.False(home.HoldingFill);
        Assert.True(home.ProgressSweep > heldAt);
    }

    [Fact] public async Task TheStreakLine_IsHiddenWhileAWorkoutIsOpen_AndTheCountStays()
    {
        var shell = _sp.GetRequiredService<MainViewModel>();
        shell.ShowHome();
        var home = Assert.IsType<HomeViewModel>(shell.Current);
        await Until(() => home.CanStart);
        Assert.True(home.ShowStreakNote);   // "Log today's workout to keep your streak." before starting

        await home.StartWorkoutCommand.ExecuteAsync(null);

        Assert.False(home.ShowStreakNote);
        Assert.NotEmpty(home.StreakNote);   // the text is still there for when the session ends
        Assert.False(string.IsNullOrEmpty(home.StreakText));
    }

}

/// <summary>Badges earned during a workout (0.28.0): their unlock sheet waits for the workout to end, then shows them one
/// after another with Next.</summary>
[Collection(DataDirectoryCollection.Name)]
public sealed class BadgesAfterWorkoutTests : IAsyncLifetime
{
    private readonly TempDataDirectory _data = new();
    private ServiceProvider _sp = null!;
    private int _userId;

    public async Task InitializeAsync()
    {
        _sp = AppServices.Create(localSocial: true, new FakePlatform { HasLiveWorkout = true, HasBadges = true }).BuildServiceProvider();
        Assert.Null(await AppStartup.PrepareAsync(_sp, localSocial: true));
        Assert.True((await _sp.GetRequiredService<IAccountService>().RegisterAsync("alice", "alice@example.com", "correct horse 1")).Success);
        _userId = _sp.GetRequiredService<SessionService>().CurrentUser!.Id;
        var splits = _sp.GetRequiredService<SplitService>();
        var preset = (await splits.GetPresetsAsync())[0];
        Assert.True(await splits.SelectAsync(_userId, preset.Id, preset.Variants.FirstOrDefault()?.Id, AppClock.Today.DayOfWeek));
        var workouts = _sp.GetRequiredService<WorkoutService>();
        var day = (await workouts.GetCheckInAsync(_userId)).PlannedDay;
        Assert.NotNull(day);
        if ((await workouts.GetCheckInAsync(_userId)).Exercises.Count == 0)
            Assert.True((await _sp.GetRequiredService<DayExerciseService>().AddAsync(_userId, day.SplitDayId, 3)).Success);
    }

    public async Task DisposeAsync()
    {
        await _sp.DisposeAsync();
        _data.Dispose();
    }

    private void TwoUnseenBadges()
    {
        using var db = _sp.GetRequiredService<IDbContextFactory<GymApp.Data.AppDbContext>>().CreateDbContext();
        db.EarnedBadges.Add(new GymApp.Data.Models.EarnedBadge { UserId = _userId, BadgeId = "streak", Tier = 1, EarnedOn = AppClock.Today });
        db.EarnedBadges.Add(new GymApp.Data.Models.EarnedBadge { UserId = _userId, BadgeId = "pr-breaker", Tier = 1, EarnedOn = AppClock.Today });
        db.SaveChanges();
    }

    /// <summary>The 1.0 reset's sheet: it comes up with no badges at all.</summary>
    [Fact] public async Task TheResetSheet_SaysTheBadgesStartOver()
    {
        var shell = _sp.GetRequiredService<MainViewModel>();
        shell.ShowHome();
        using (var db = _sp.GetRequiredService<IDbContextFactory<GymApp.Data.AppDbContext>>().CreateDbContext())
        {
            db.BadgeEvents.Add(new GymApp.Data.Models.BadgeEvent { UserId = _userId, Kind = "reset-sheet", Date = AppClock.Today, Value = 1 });
            db.Users.First(u => u.Id == _userId).BadgeHistorySheetPending = true;
            db.SaveChanges();
        }

        await shell.PresentBadgeNewsAsync();

        var sheet = Assert.IsType<BadgeUnlockViewModel>(shell.Popup);
        Assert.Equal("Your badges start from zero", sheet.Headline);
        Assert.Equal(BadgeUnlockViewModel.ResetLine, sheet.Line);
        Assert.False(sheet.ShowsPreview || sheet.HasChanges || sheet.CanShare);
    }

    [Fact] public async Task TheSheetWaits_WhileAWorkoutIsOpen_ThenShowsEveryBadgeWithNext()
    {
        var shell = _sp.GetRequiredService<MainViewModel>();
        shell.ShowHome();
        var home = Assert.IsType<HomeViewModel>(shell.Current);
        for (var i = 0; i < 300 && !home.CanStart; i++) await Task.Delay(10);
        await home.StartWorkoutCommand.ExecuteAsync(null);
        TwoUnseenBadges();

        await shell.PresentBadgeNewsAsync();
        Assert.Null(shell.Popup);   // held: the workout is still open

        Assert.True((await _sp.GetRequiredService<LiveWorkoutService>().EndAsync(_userId)).Success);
        await shell.PresentBadgeNewsAfterSessionAsync();

        var sheet = Assert.IsType<BadgeUnlockViewModel>(shell.Popup);
        Assert.StartsWith("1 of ", sheet.CountText);   // the two we added, plus any the workout's own log earned
        Assert.Equal("Next", sheet.NextLabel);
        var seen = new List<string> { sheet.Current!.Id };
        while (sheet.HasMore)
        {
            sheet.NextCommand.Execute(null);
            seen.Add(sheet.Current!.Id);
        }
        Assert.Equal("Done", sheet.NextLabel);
        Assert.Contains("streak", seen);
        Assert.Contains("pr-breaker", seen);
    }
}
