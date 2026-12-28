using GymApp.Core;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>0.29.0: no reminder comes while a live workout is running.</summary>
public sealed class WorkoutReminderTests : IDisposable
{
    private sealed class Clock(DateTime now) : TimeProvider
    {
        public DateTime Now { get; set; } = now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private static readonly DateOnly Mon = new(2026, 10, 5);
    private readonly TestDb _db = new();
    private readonly Clock _clock = new(Mon.ToDateTime(new TimeOnly(17, 0)));
    private readonly LiveWorkoutService _live;
    private readonly ReminderService _reminders;
    private readonly int _alice;
    private int _changes;

    public WorkoutReminderTests()
    {
        _alice = _db.AddUser("alice");
        var day = _db.AddSplit(_alice, ("Legs", DayOfWeek.Monday))[0];
        _db.AddDayExercises(_alice, day, 4, workingSets: 1);
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        var signal = new WorkoutSessionSignal();
        signal.Changed += () => _changes++;
        _live = new LiveWorkoutService(_db, workouts, new SetService(_db, workouts), new StreakService(_db), _clock, signal);
        _reminders = new ReminderService(_db);
    }

    public void Dispose() => _db.Dispose();

    private Task TurnOn() => _reminders.SaveSettingsAsync(_alice, new ReminderSettings(true, true, new TimeOnly(18, 0), true));

    private async Task<bool> TodaysComes() => (await _reminders.PlanAsync(_alice, _clock.Now))
        .Any(r => r.Kind == ReminderKind.TrainingDay && r.Date == Mon);

    [Fact] public async Task TodaysReminder_IsHeldBackWhileTheWorkoutRuns_AndComesBackWhenItEndsEarly()
    {
        await TurnOn();
        Assert.True(await TodaysComes());

        Assert.True((await _live.StartAsync(_alice)).Success);
        Assert.False(await TodaysComes());
        Assert.Equal(1, _changes);

        Assert.True((await _live.EndAsync(_alice)).Success);
        Assert.True(await TodaysComes());   // nothing logged and 18:00 is still ahead
        Assert.Equal(2, _changes);
    }

    [Fact] public async Task AWorkoutThatStopsByItself_HoldsNothingBackAfterwards()
    {
        await TurnOn();
        _clock.Now = Mon.ToDateTime(new TimeOnly(9, 0));
        Assert.True((await _live.StartAsync(_alice)).Success);
        Assert.True(await TodaysComes());   // it stops at 13:00, long before 18:00

        _clock.Now = Mon.ToDateTime(new TimeOnly(14, 0));
        Assert.Null(await _live.GetOpenAsync(_alice));
        Assert.Equal(2, _changes);
        Assert.True(await TodaysComes());
    }
}
