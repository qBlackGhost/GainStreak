using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Services;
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
