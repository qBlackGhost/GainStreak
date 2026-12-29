using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Tests;

/// <summary>Phase 18b: the nudge, the return popup and the sessions that stop by themselves.</summary>
public sealed class LiveWorkoutWatcherTests : IDisposable
{
    private sealed class Clock(DateTime now) : TimeProvider
    {
        public DateTime Now { get; set; } = now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    /// <summary>Records what the watcher asks of the phone, and whether reminders were replaced.</summary>
    private sealed class RecordingScheduler : INotificationScheduler
    {
        public List<string> Calls { get; } = [];
        public (DateTimeOffset At, string Title, string Body)? Nudge { get; private set; }
        public bool IsSupported => true;
        public Task<bool> RequestPermissionAsync() => Task.FromResult(true);
        public void Replace(IReadOnlyList<PlannedReminder> reminders) => Calls.Add("replace");
        public void ScheduleWorkoutNudge(DateTimeOffset at, string title, string body)
        {
            Calls.Add("nudge");
            Nudge = (at, title, body);
        }
        public void CancelWorkoutNudge()
        {
            Calls.Add("cancel");
            Nudge = null;
        }
    }

    private static readonly DateOnly Mon = new(2026, 10, 5);
    private readonly TestDb _db = new();
    private readonly string _logDir = Directory.CreateTempSubdirectory("gymapp-watcher-").FullName;
    private readonly Clock _clock = new(new DateTime(2026, 10, 5, 18, 0, 0));
    private readonly RecordingScheduler _scheduler = new();

    /// <summary>The last state shown, and every call (0.20.0).</summary>
    private sealed class RecordingActivity : ILiveActivity
    {
        public List<string> Calls { get; } = [];
        public LiveActivityState? Shown { get; private set; }
        public void Show(LiveActivityState state) { Calls.Add("show"); Shown = state; }
        public void ShowCardio(CardioActivityState state) { Calls.Add("cardio"); }
        public void End() { Calls.Add("end"); Shown = null; }
    }

    private readonly RecordingActivity _activity = new();
    private readonly LiveWorkoutService _live;
    private readonly int _alice;
    private readonly List<int> _ex;
    private int _heard;

    public LiveWorkoutWatcherTests()
    {
        _alice = _db.AddUser("alice");
        var day = _db.AddSplit(_alice, ("Legs", DayOfWeek.Monday))[0];
        _ex = _db.AddDayExercises(_alice, day, 4, workingSets: 1);
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _live = new LiveWorkoutService(_db, workouts, new SetService(_db, workouts), new StreakService(_db), _clock);
    }

    public void Dispose()
    {
        _db.Dispose();
        Directory.Delete(_logDir, recursive: true);
    }

    private LiveWorkoutWatcher Watcher(bool phone = true)
    {
        var session = new SessionService();
        using (var db = _db.CreateDbContext()) session.SignIn(db.Users.Single(u => u.Id == _alice));
        var w = new LiveWorkoutWatcher(_live, _scheduler, session, new FakePlatform { HasLiveWorkout = phone }, new ErrorLog(_logDir),
            _activity);
        w.Listen(() => _heard++);
        return w;
    }

    [Fact]
    public void TheCardioActivityStaysWhenNoWorkoutIsOpen_AndEndsWithTheSession()
    {
        var w = Watcher();
        var state = new CardioActivityState(60, null, 0, false, DateTime.Today.AddDays(1));
        w.ShowCardioActivity(state);
        w.ShowActivity(null);   // coming back to the front with no workout must not take the cardio activity down
        Assert.Equal(["cardio"], _activity.Calls);
        w.ShowCardioActivity(null);
        Assert.Equal(["cardio", "end"], _activity.Calls);
    }

    private async Task Start() => Assert.True((await _live.StartAsync(_alice)).Success);

    private Task Set(int exercise) => _live.SaveSetAsync(_alice, exercise, new SetInput(SetKind.Working, 8, 60));

    private static readonly string NextName = "Next: ";

    [Fact] public async Task Background_WithASet_SchedulesTheNudge_For12MinutesLater()
    {
        var w = Watcher();
        await Start();
        await Set(_ex[0]);
        var before = DateTimeOffset.Now;
        await w.WentToBackgroundAsync();

        var nudge = Assert.NotNull(_scheduler.Nudge);
        Assert.Equal("Continue your workout?", nudge.Title);
        Assert.StartsWith(NextName, nudge.Body);
        Assert.InRange(nudge.At - before, TimeSpan.FromMinutes(11.9), TimeSpan.FromMinutes(12.1));
    }

    [Fact] public async Task Background_WithEveryExerciseDone_AsksToFinish()
    {
        var w = Watcher();
        await Start();
        foreach (var ex in _ex) await Set(ex);
        await w.WentToBackgroundAsync();

        var nudge = Assert.NotNull(_scheduler.Nudge);
        Assert.Equal("Finish your workout?", nudge.Title);
        Assert.Equal("Every exercise is done.", nudge.Body);
    }

    // ===== What stopping now means, on the finish, end and return sheets (0.29.0). 4 exercises: 2 count, 3 earn full points =====

    private async Task<LiveWorkoutCardViewModel> Card(int done, bool verified)
    {
        await Start();
        foreach (var ex in _ex.Take(done)) await Set(ex);
        var info = (await _live.GetOpenAsync(_alice))!;
        var sets = new SetService(_db, new WorkoutService(_db, new StreakService(_db), new PointsService(_db)));
        return new LiveWorkoutCardViewModel(_live, sets, NoLocationProvider.Instance, _alice,
            verified ? info with { VerifiedGymId = 1 } : info, _ => { }, _ => Task.CompletedTask, () => { });
    }

    [Fact] public async Task Sheets_BelowHalf_SayItWontCount_AndTheStreakOnlyWhenAtRisk()
    {
        var card = await Card(done: 1, verified: true);
        Assert.True(card.WouldNotCount);
        Assert.Null(card.MoreText);
        Assert.Equal([true, false, false, false], card.Marks.Select(m => m.IsDone));
        Assert.Equal([null, "+2 pts", "+5 pts", null], card.Marks.Select(m => m.Label));
        Assert.StartsWith("1 of 4 done · next: ", card.DoneText);
        Assert.Equal("0 pts · sets kept", card.EndResultText);
        card.StreakAtRisk = true;
        Assert.Equal("0 pts · streak at risk · sets kept", card.EndResultText);
    }

    [Fact] public async Task Sheets_BetweenHalfAndFull_NameBothPoints()
    {
        var card = await Card(done: 2, verified: true);
        Assert.True(card.WouldCount);
        Assert.Equal("+2 pts", card.PointsNowText);
        Assert.Equal("1 more for +5 pts", card.MoreText);
        await card.OpenFinishCommand.ExecuteAsync(null);
        Assert.Equal("Finish early?", card.FinishTitle);
        Assert.Equal("Finish now", card.FinishButtonText);
        Assert.Null(card.FinishText);
        Assert.True(card.ShowFinishPoints);
    }

    [Fact] public async Task Sheets_Unverified_NeverPromiseFivePoints()
    {
        var card = await Card(done: 2, verified: false);
        Assert.Null(card.MoreText);
        Assert.Equal("+2 pts", card.PointsNowText);
        Assert.All(card.Marks, m => Assert.Null(m.Label));   // the only mark is reached
        await card.OpenFinishCommand.ExecuteAsync(null);
        Assert.Equal("2 exercises left", card.FinishText);
        Assert.False(card.ShowFinishPoints);
    }

    [Fact] public async Task Sheets_FromFullPoints_OnlySayWhatIsLeft()
    {
        var card = await Card(done: 3, verified: true);
        Assert.Null(card.MoreText);
        Assert.Equal("+5 pts", card.PointsNowText);
        await card.OpenFinishCommand.ExecuteAsync(null);
        Assert.Equal("1 exercise left", card.FinishText);
        card.CloseSheetCommand.Execute(null);

        card.OpenStartCardioCommand.Execute(null);
        Assert.Equal("Finish Legs, then cardio?", card.FinishTitle);
        Assert.Equal("Finish + cardio", card.FinishButtonText);
        Assert.True(card.ShowFinishPoints);
    }

    [Fact] public async Task Background_WithoutASet_OrWithoutAWorkout_DoesNothing()
    {
        var w = Watcher();
        await w.WentToBackgroundAsync();
        await Start();
        await w.WentToBackgroundAsync();
        Assert.Empty(_scheduler.Calls);
    }

    [Fact] public async Task Foreground_CancelsTheNudge()
    {
        var w = Watcher();
        await Start();
        await Set(_ex[0]);
        await w.WentToBackgroundAsync();
        await w.CameToForegroundAsync();
        Assert.Null(_scheduler.Nudge);
        Assert.Equal(["nudge", "cancel"], _scheduler.Calls);   // and never replaces the reminders
    }

    [Fact] public async Task ThePopup_ComesOnlyAfter12MinutesAway()
    {
        var w = Watcher();
        await Start();
        await Set(_ex[0]);
        await w.WentToBackgroundAsync();

        _clock.Now = _clock.Now.AddMinutes(11);
        await w.CameToForegroundAsync();
        Assert.False(w.ReturnPending);
        Assert.Equal(0, _heard);

        _clock.Now = _clock.Now.AddMinutes(1);
        await w.CameToForegroundAsync();
        Assert.True(w.ReturnPending);
        Assert.Equal(1, _heard);
    }

    [Fact] public async Task AfterAKill_TheColdStartStillAsks()
    {
        await Start();
        await Set(_ex[0]);
        _clock.Now = _clock.Now.AddMinutes(30);   // killed: no background event, the last set's time counts
        var w = Watcher();
        await w.CameToForegroundAsync();
        Assert.True(w.ReturnPending);
    }

    [Fact] public async Task Continue_RestartsTheClock()
    {
        var w = Watcher();
        await Start();
        await Set(_ex[0]);
        _clock.Now = _clock.Now.AddMinutes(20);
        await w.CameToForegroundAsync();
        await w.ContinueAsync();
        Assert.False(w.ReturnPending);
        Assert.Equal(TimeSpan.Zero, await _live.AwayForAsync(_alice));
    }

    [Fact] public async Task TheDesktop_IsLeftAlone()
    {
        var w = Watcher(phone: false);
        await Start();
        await Set(_ex[0]);
        await w.WentToBackgroundAsync();
        _clock.Now = _clock.Now.AddMinutes(30);
        await w.CameToForegroundAsync();
        Assert.Equal(["cancel"], _scheduler.Calls);
        Assert.False(w.ReturnPending);
    }

    [Fact] public async Task AfterFourHours_TheSessionStops_AndTheNoteSaysItCounted()
    {
        var w = Watcher();
        await Start();
        foreach (var e in _ex.Take(3)) await Set(e);   // 3 of 4: full points
        _clock.Now = _clock.Now.AddHours(4);
        await w.TickAsync();
        Assert.Equal(1, _heard);
        Assert.Null(await _live.GetOpenAsync(_alice));

        var note = Assert.IsType<LiveStopNote>(await _live.GetStopNoteAsync(_alice));
        // Not verified, so 2 even at 70%
        Assert.Equal((false, 3, 4, true, PointsCalculator.ReducedWorkoutPoints), (note.AtMidnight, note.Filled, note.Total, note.Counted, note.WorkoutPoints));

        await _live.MarkStopNoteSeenAsync(_alice, note.Id);
        Assert.Null(await _live.GetStopNoteAsync(_alice));
    }

    [Fact] public async Task ALateSession_StopsAfterFourHours_AndTheNoteSaysItDidntCount()
    {
        _clock.Now = new DateTime(2026, 10, 5, 23, 30, 0);
        var w = Watcher();
        await Start();
        await Set(_ex[0]);
        _clock.Now = new DateTime(2026, 10, 6, 7, 0, 0);
        await w.CameToForegroundAsync();
        Assert.False(w.ReturnPending);

        var note = Assert.IsType<LiveStopNote>(await _live.GetStopNoteAsync(_alice));
        Assert.False(note.AtMidnight);
        Assert.False(note.Counted);
        using var db = _db.CreateDbContext();
        Assert.Equal(new DateTime(2026, 10, 6, 3, 30, 0), db.LiveWorkouts.Single().EndedAt);
    }

    [Fact] public async Task EndingItYourself_LeavesNoNote()
    {
        await Start();
        await _live.EndAsync(_alice);
        Assert.Null(await _live.GetStopNoteAsync(_alice));
    }

    [Fact] public async Task NotificationPermission_IsAskedOnlyAtTheFirstStart()
    {
        Assert.True(await _live.FirstStartAsync(_alice));
        Assert.False(await _live.FirstStartAsync(_alice));
    }

    // ===== The Live Activity (0.20.0) =====

    [Fact] public async Task Activity_ShowsThePercentOfWorkingSets_AndTheNextExercise()
    {
        var w = Watcher();
        await Start();
        await Set(_ex[0]);
        await w.WentToBackgroundAsync();

        var shown = _activity.Shown;
        Assert.NotNull(shown);
        Assert.Equal((25, 1, 4), (shown.Percent, shown.DoneSets, shown.PlannedSets));   // 1 of 4 single-set exercises
        Assert.NotNull(shown.NextExercise);
        Assert.Equal(_clock.Now.AddHours(4), shown.EndsAt);
    }

    [Fact] public async Task Activity_Ends_WhenTheSessionStopsByItself()
    {
        var w = Watcher();
        await Start();
        await w.CameToForegroundAsync();
        Assert.NotNull(_activity.Shown);

        _clock.Now = _clock.Now.AddHours(4);
        await w.TickAsync();
        Assert.Null(_activity.Shown);
        Assert.Equal("end", _activity.Calls[^1]);
    }

    [Fact] public async Task Activity_Ends_WithNoOpenWorkout_AndNeverShowsOnTheDesktop()
    {
        await Start();
        await Watcher(phone: false).CameToForegroundAsync();
        Assert.DoesNotContain("show", _activity.Calls);

        var w = Watcher();
        w.ShowActivity(null);
        Assert.Equal("end", _activity.Calls[^1]);
    }

    // ===== The first sets of a workout (0.27.1: the Lock Screen's count looked wrong at the start) =====

    /// <summary>Bob's Monday: 3 exercises, each 1 warm-up and 3 working sets.</summary>
    private async Task<(LiveWorkoutWatcher W, int Bob, List<int> Ex)> StartBob()
    {
        var bob = _db.AddUser("bob");
        var day = _db.AddSplit(bob, ("Push", DayOfWeek.Monday))[0];
        var ex = _db.AddDayExercises(bob, day, 3, warmupSets: 1, workingSets: 3);
        var session = new SessionService();
        using (var db = _db.CreateDbContext()) session.SignIn(db.Users.Single(u => u.Id == bob));
        var w = new LiveWorkoutWatcher(_live, _scheduler, session, new FakePlatform { HasLiveWorkout = true },
            new ErrorLog(_logDir), _activity);
        Assert.True((await _live.StartAsync(bob)).Success);
        return (w, bob, ex);
    }

    private async Task<LiveActivityState> Locked(LiveWorkoutWatcher w)
    {
        await w.WentToBackgroundAsync();
        Assert.NotNull(_activity.Shown);
        return _activity.Shown;
    }

    private async Task<string> NameOf(int user, int exercise) =>
        (await _live.GetOpenAsync(user))!.Exercises.First(e => e.ExerciseId == exercise).Name;

    [Fact] public async Task Activity_JustStarted_ShowsNoSetsOfTwelve_AndTheFirstExercise()
    {
        var (w, bob, ex) = await StartBob();
        var s = await Locked(w);
        Assert.Equal((0, 0, 12), (s.Percent, s.DoneSets, s.PlannedSets));
        Assert.Equal(await NameOf(bob, ex[0]), s.NextExercise);
    }

    [Fact] public async Task Activity_AWarmup_Counts()
    {
        var (w, bob, ex) = await StartBob();
        await _live.SaveSetAsync(bob, ex[0], new SetInput(SetKind.Warmup, 10, 40));
        var s = await Locked(w);
        Assert.Equal((1, 12), (s.DoneSets, s.PlannedSets));
        Assert.Equal(await NameOf(bob, ex[0]), s.NextExercise);
    }

    [Fact] public async Task Activity_EachWorkingSet_CountsOne_FromTheFirst()
    {
        var (w, bob, ex) = await StartBob();
        await _live.SaveSetAsync(bob, ex[0], new SetInput(SetKind.Warmup, 10, 40));
        await _live.SaveSetAsync(bob, ex[0], new SetInput(SetKind.Working, 8, 60));
        Assert.Equal((16, 2, 12), ((await Locked(w)).Percent, _activity.Shown!.DoneSets, _activity.Shown.PlannedSets));
        await _live.SaveSetAsync(bob, ex[0], new SetInput(SetKind.Working, 8, 60));
        await _live.SaveSetAsync(bob, ex[0], new SetInput(SetKind.Working, 8, 60));
        var s = await Locked(w);
        Assert.Equal((33, 4), (s.Percent, s.DoneSets));   // a filled exercise counts its whole plan
        Assert.Equal(await NameOf(bob, ex[1]), s.NextExercise);   // the first exercise is filled
    }

    [Fact] public async Task Activity_ASetWithNoWarmupLogged_StillCounts()
    {
        var (w, bob, ex) = await StartBob();
        await _live.SaveSetAsync(bob, ex[0], new SetInput(SetKind.Working, 8, 60));
        Assert.Equal(1, (await Locked(w)).DoneSets);
    }

    [Fact] public async Task Activity_SkippingTheFirst_ShowsTheSecond()
    {
        var (w, bob, ex) = await StartBob();
        await _live.SkipAsync(bob, ex[0]);
        Assert.Equal(await NameOf(bob, ex[1]), (await Locked(w)).NextExercise);
    }

    [Fact] public async Task Activity_PickedExercise_IsTheOneShown_AndItsSetsCount()
    {
        var (w, bob, ex) = await StartBob();
        await _live.PickAsync(bob, ex[2]);
        await _live.SaveSetAsync(bob, ex[2], new SetInput(SetKind.Working, 8, 60));
        var s = await Locked(w);
        Assert.Equal(await NameOf(bob, ex[2]), s.NextExercise);
        Assert.Equal(1, s.DoneSets);
    }

    [Fact] public async Task Activity_ShownFromTheCard_MatchesWhatTheLockShows()
    {
        // Home shows the card's info after each set; locking the phone then reads the database. Both must agree.
        var (w, bob, ex) = await StartBob();
        var saved = await _live.SaveSetAsync(bob, ex[0], new SetInput(SetKind.Working, 8, 60));
        w.ShowActivity(Assert.IsType<LiveWorkoutInfo>(saved.Workout));
        var fromCard = _activity.Shown;
        var fromLock = await Locked(w);
        Assert.Equal(fromCard, fromLock);
    }

    [Fact] public void ActivityState_AllDone_HasNoNextExercise()
    {
        var info = new LiveWorkoutInfo(1, Mon, null, "Legs", _clock.Now, _clock.Now, null, [],
            [], new CheckInStatus(0, 0, 0, false), false);
        var state = LiveWorkoutWatcher.ActivityState(info);
        Assert.Null(state.NextExercise);
        Assert.Equal(0, state.Percent);
    }
}
