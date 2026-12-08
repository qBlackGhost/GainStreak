using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>Last time on the set (0.28.0, backlog 2c): last time comes from the same split day, the card's line follows
/// the set on the card, and a working set that beats it gets a tag.</summary>
public class LastTimeRuleTests
{
    private static DateOnly D(int day) => new DateOnly(2026, 11, 1).AddDays(day);
    private static SetEntry W(int day, int n, double kg, int reps) => new(D(day), n, SetKind.Working, reps, kg);

    [Fact] public void TheSplitDaysOwnSession_Wins_ElseAnyDay()
    {
        SetEntry[] sets = [W(0, 1, 80, 10), W(3, 1, 60, 12)];   // day 0 was Push, day 3 was Upper
        Assert.Equal(D(0), PrCalculator.LastSession(sets, D(7), new HashSet<DateOnly> { D(0) })[0].Date);
        Assert.Equal(D(3), PrCalculator.LastSession(sets, D(7), new HashSet<DateOnly> { D(5) })[0].Date);   // never on this day
        Assert.Equal(D(3), PrCalculator.LastSession(sets, D(7))[0].Date);
    }
}

public class LastTimeServiceTests : IDisposable
{
    private const int Press = 3;
    private readonly TestDb _db = new();
    private readonly int _alice, _push, _upper;
    private readonly DateOnly _today = AppClock.Today;

    public LastTimeServiceTests()
    {
        _alice = _db.AddUser("alice");
        var days = _db.AddSplit(_alice, ("Push", _today.DayOfWeek), ("Upper", _today.AddDays(1).DayOfWeek));
        (_push, _upper) = (days[0], days[1]);
        using var db = _db.CreateDbContext();
        foreach (var day in days)
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = day, ExerciseId = Press, Order = 1, WorkingSets = 3 });
        // Push did it a week ago, Upper three days ago (lighter), and a day with no check-in yesterday
        Log(db, -7, _push, 80);
        Log(db, -3, _upper, 60);
        db.SetLogs.Add(new SetLog { UserId = _alice, ExerciseId = Press, Date = _today.AddDays(-1), SetNumber = 1, Kind = SetKind.Working, Reps = 5, WeightKg = 50 });
        db.SaveChanges();
    }

    private void Log(Data.AppDbContext db, int daysAgo, int day, double kg)
    {
        var date = _today.AddDays(daysAgo);
        db.WorkoutLogs.Add(new WorkoutLog { UserId = _alice, Date = date, SplitDayId = day });
        db.SetLogs.Add(new SetLog { UserId = _alice, ExerciseId = Press, Date = date, SetNumber = 1, Kind = SetKind.Working, Reps = 10, WeightKg = kg });
    }

    public void Dispose() => _db.Dispose();

    [Fact] public async Task TheDaysExercises_ComeWithThatDaysLastSession()
    {
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        Assert.Equal(80, (await workouts.GetDayExercisesAsync(_alice, _push, _today))[0].LastSession[0].WeightKg);
        Assert.Equal(60, (await workouts.GetDayExercisesAsync(_alice, _upper, _today))[0].LastSession[0].WeightKg);
    }

    [Fact] public async Task TheExercisePage_FollowsItsDay_AndAnyDayWithoutOne()
    {
        var sets = new SetService(_db);
        Assert.Equal(80, (await sets.GetLastSessionAsync(_alice, Press, _today, _push))[0].WeightKg);
        Assert.Equal(60, (await sets.GetLastSessionAsync(_alice, Press, _today, _upper))[0].WeightKg);
        Assert.Equal(50, (await sets.GetLastSessionAsync(_alice, Press, _today))[0].WeightKg);   // the newest, any day
    }

    [Fact] public async Task ADayThatNeverDidIt_FallsBackToAnyDay()
    {
        using (var db = _db.CreateDbContext())
        {
            db.UserDayExercises.RemoveRange(db.UserDayExercises.Where(x => x.SplitDayId == _upper));
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = _upper, ExerciseId = 11, Order = 1, WorkingSets = 3 });
            db.SetLogs.Add(new SetLog { UserId = _alice, ExerciseId = 11, Date = _today.AddDays(-2), SetNumber = 1, Kind = SetKind.Working, Reps = 8, WeightKg = 22.5 });
            db.SaveChanges();
        }
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        Assert.Equal(22.5, (await workouts.GetDayExercisesAsync(_alice, _upper, _today))[0].LastSession[0].WeightKg);
    }
}

/// <summary>The live card: "Last time, set N:" for the set on the card, and the Beat it tag (option B).</summary>
public class LastTimeCardTests : IDisposable
{
    private const int Press = 3;
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice;
    private readonly LiveWorkoutService _live;
    private readonly SetService _sets;

    public LastTimeCardTests()
    {
        _alice = _db.AddUser("alice");
        var today = AppClock.Today;
        var day = _db.AddSplit(_alice, (today.DayOfWeek.ToString(), today.DayOfWeek))[0];
        using (var db = _db.CreateDbContext())
        {
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = day, ExerciseId = Press, Order = 1, WorkingSets = 4 });
            var last = today.AddDays(-7);
            db.WorkoutLogs.Add(new WorkoutLog { UserId = _alice, Date = last, SplitDayId = day });
            (double kg, int reps)[] sets = [(80, 10), (80, 8), (75, 8)];
            for (var i = 0; i < sets.Length; i++)
                db.SetLogs.Add(new SetLog { UserId = _alice, ExerciseId = Press, Date = last, SetNumber = i + 1, Kind = SetKind.Working,
                    WeightKg = sets[i].kg, Reps = sets[i].reps });
            db.SaveChanges();
        }
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _sets = new SetService(_db, workouts);
        _live = new LiveWorkoutService(_db, workouts, _sets, new StreakService(_db));
    }

    public void Dispose() => _db.Dispose();

    private async Task<LiveWorkoutCardViewModel> Card()
    {
        var start = await _live.StartAsync(_alice);
        Assert.True(start.Success, start.Error);
        return new LiveWorkoutCardViewModel(_live, _sets, GymApp.App.NoLocationProvider.Instance, _alice, start.Workout!,
            _ => { }, _ => Task.CompletedTask, () => { });
    }

    private static async Task Log(LiveWorkoutCardViewModel card, string kg, string reps)
    {
        card.WeightText = kg;
        card.RepsText = reps;
        await card.NextCommand.ExecuteAsync(null);
        Assert.Null(card.Error);
    }

    [Fact] public async Task ThePrLine_ShowsTheDaysBest_AndRisesWithToday()
    {
        var card = await Card();
        Assert.Equal("80 kg × 10", card.PrText);   // last workout's best on this day
        await Log(card, "82.5", "5");
        Assert.Equal("82.5 kg × 5", card.PrText);
    }

    [Fact] public async Task ThePrLine_IsHidden_WithNoHistory()
    {
        using (var db = _db.CreateDbContext()) { db.SetLogs.RemoveRange(db.SetLogs); db.SaveChanges(); }
        var card = await Card();
        Assert.Null(card.PrText);
        Assert.Equal("", card.WeightText);
    }

    [Fact] public async Task TheFields_FollowLastWorkoutsSetNumbers()
    {
        var card = await Card();
        Assert.Equal(("80", "10"), (card.WeightText, card.RepsPlaceholder));   // set 1
        await Log(card, "85", "5");   // heavier today: set 2 still starts from last workout's set 2
        Assert.Equal(("80", "8"), (card.WeightText, card.RepsPlaceholder));
        await Log(card, "80", "8");
        Assert.Equal(("75", "8"), (card.WeightText, card.RepsPlaceholder));   // set 3
        await Log(card, "75", "8");
        Assert.Equal(("75", "8"), (card.WeightText, card.RepsPlaceholder));   // set 4: no set 4 last time, so the set before
        Assert.Equal("", card.RepsText);
    }

    [Fact] public async Task DropButton_LogsTheSet_ThenOpensTheDrop_EvenOnTheLastSet()
    {
        var card = await Card();
        Assert.True(card.ShowDropBeside);
        await Log(card, "80", "10");
        await Log(card, "80", "8");
        await Log(card, "75", "8");
        card.WeightText = "75";
        card.RepsText = "8";
        await card.LogAndDropCommand.ExecuteAsync(null);   // the 4th and last set
        Assert.Null(card.Error);
        Assert.True(card.IsDropping);
        Assert.Equal("60", card.WeightText);   // about 20% lighter than 75
        card.RepsText = "10";
        await card.LogDropCommand.ExecuteAsync(null);
        var sets = _db.CreateDbContext().SetLogs.Where(x => x.UserId == _alice && x.Date == AppClock.Today)
            .OrderBy(x => x.SetNumber).Select(x => x.Kind).ToList();
        Assert.Equal([SetKind.Working, SetKind.Working, SetKind.Working, SetKind.Working, SetKind.Drop], sets);
    }

    [Fact] public async Task BeatingIt_ShowsByHowMuch_OnTheRightBox()
    {
        var card = await Card();
        card.WeightText = "82.5";
        card.RepsText = "6";
        Assert.Equal(("↑ +2.5 kg on last time", true, false), (card.BeatText, card.BeatsWeight, card.BeatsReps));

        card.WeightText = "80";
        card.RepsText = "11";
        Assert.Equal(("↑ +1 rep on last time", false, true), (card.BeatText, card.BeatsWeight, card.BeatsReps));

        card.RepsText = "10";   // a tie isn't a beat
        Assert.False(card.HasBeat);
        card.WeightText = "77.5";
        card.RepsText = "15";   // lighter never beats it, whatever the reps
        Assert.False(card.HasBeat);
    }

    [Fact] public async Task TheHomeArc_CountsExercises_NotSets()
    {
        var card = await Card();
        Assert.Equal(0, card.Progress);
        await Log(card, "80", "10");
        Assert.Equal((0.0, "0 of 1 exercise"), (card.Progress, card.ProgressText));   // 1 of 4 sets: the exercise isn't done
        await Log(card, "80", "8");
        await Log(card, "75", "8");
        await Log(card, "75", "8");
        Assert.Equal((1.0, "1 of 1 exercise"), (card.Progress, card.ProgressText));
    }
}
