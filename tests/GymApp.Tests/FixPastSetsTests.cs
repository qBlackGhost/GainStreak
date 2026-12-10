using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Tests;

/// <summary>Backlog 16 (0.28.0): fixing past sets. Weight and reps can be changed and sets deleted, nothing added; PRs
/// follow, an earlier day's points and streak don't.</summary>
public class FixPastSetsTests : IDisposable
{
    private const int Bench = 3;

    private readonly TestDb _db = TestDb.OnDisk();
    private readonly SetService _sets;
    private readonly WorkoutService _workouts;
    private readonly int _alice, _day;
    private readonly DateOnly _today = AppClock.Today;

    public FixPastSetsTests()
    {
        _alice = _db.AddUser("alice");
        _day = _db.AddSplit(_alice, (_today.DayOfWeek.ToString(), _today.DayOfWeek))[0];
        _workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _sets = new SetService(_db, _workouts);
    }

    public void Dispose() => _db.Dispose();

    private static SetInput Work(double kg, int reps) => new(SetKind.Working, reps, kg);
    private static SetInput Drop(double kg, int reps) => new(SetKind.Drop, reps, kg);
    private static SetInput Warm(double kg, int reps) => new(SetKind.Warmup, reps, kg);

    private async Task Log(DateOnly date, params SetInput[] sets) =>
        Assert.True((await _sets.SaveDayAsync(_alice, Bench, sets, date)).Success);

    private Task<List<SetEntry>> Day(DateOnly date) => _sets.GetDayAsync(_alice, Bench, date);

    private async Task<FixSetsSheetViewModel> Sheet(DateOnly date, UnitSystem units = UnitSystem.Metric,
        bool perSide = false, double? barKg = null) =>
        new(_sets, _alice, Bench, "Bench press", date, _today, await Day(date), units, perSide, barKg,
            () => Task.CompletedTask, () => { });

    [Fact] public async Task CorrectingATypo_RecalculatesThePr()
    {
        await Log(_today.AddDays(-7), Work(70, 8));
        await Log(_today.AddDays(-3), Work(600, 8));
        Assert.Equal(600, (await _sets.GetHistoryAsync(_alice, Bench)).Pr.Current!.WeightKg);

        Assert.True((await _sets.CorrectDayAsync(_alice, Bench, _today.AddDays(-3), [Work(60, 8)])).Success);

        var pr = (await _sets.GetHistoryAsync(_alice, Bench)).Pr.Current!;
        Assert.Equal(70, pr.WeightKg);
        Assert.Equal(_today.AddDays(-7), pr.Date);
        Assert.Empty(await _sets.GetRecentPrsAsync(_alice));
    }

    [Fact] public async Task Correct_NeverAdds()
    {
        await Log(_today.AddDays(-3), Work(60, 8));
        Assert.False((await _sets.CorrectDayAsync(_alice, Bench, _today.AddDays(-3), [Work(60, 8), Work(60, 8)])).Success);
        Assert.False((await _sets.CorrectDayAsync(_alice, Bench, _today.AddDays(-4), [Work(60, 8)])).Success);
        Assert.False((await _sets.CorrectDayAsync(_alice, Bench, _today.AddDays(1), [Work(60, 8)])).Success);
        Assert.Single(await Day(_today.AddDays(-3)));
        Assert.Empty(await Day(_today.AddDays(-4)));
    }

    [Fact] public async Task Correct_KeepsTheDropRules()
    {
        var date = _today.AddDays(-2);
        await Log(date, Warm(40, 10), Work(70, 8), Drop(50, 8));
        var refused = await _sets.CorrectDayAsync(_alice, Bench, date, [Warm(40, 10), Drop(50, 8)]);
        Assert.False(refused.Success);
        Assert.Equal(3, (await Day(date)).Count);   // all or nothing
    }

    private async Task<(int? Filled, int Points)> LogAndPoints(DateOnly date)
    {
        await using var db = _db.CreateDbContext();
        var log = await db.WorkoutLogs.SingleAsync(w => w.UserId == _alice && w.Date == date);
        return (log.FilledExercises, (await db.Users.SingleAsync(u => u.Id == _alice)).Points);
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(0)]
    public async Task DeletingSets_ChangesOnlyTodaysWorkout(int offset)
    {
        var date = _today.AddDays(offset);
        Assert.True((await new DayExerciseService(_db).AddAsync(_alice, _day, Bench)).Success);
        await Log(date, Work(60, 8), Work(60, 8), Work(60, 8));
        Assert.True((await _workouts.LogTodayAsync(_alice, _day, date)).Success);
        var before = await LogAndPoints(date);
        Assert.Equal(1, before.Filled);

        Assert.True((await _sets.CorrectDayAsync(_alice, Bench, date, [Work(60, 8)])).Success);

        var after = await LogAndPoints(date);
        if (offset < 0) Assert.Equal(before, after);
        else Assert.Equal(0, after.Filled);
    }

    [Fact] public async Task Sheet_SavesOnlyWhatChanged_AndKeepsUntouchedWeightsExact()
    {
        var date = _today.AddDays(-1);
        await Log(date, Work(61.23, 8), Work(70, 6));
        var sheet = await Sheet(date, UnitSystem.Imperial);
        Assert.False(sheet.CanSave);

        sheet.Rows[1].RepsText = "5";
        Assert.True(sheet.CanSave);
        await sheet.SaveCommand.ExecuteAsync(null);

        var saved = await Day(date);
        Assert.Equal(61.23, saved[0].WeightKg);
        Assert.Equal(70, saved[1].WeightKg);
        Assert.Equal(5, saved[1].Reps);
    }

    [Fact] public async Task Sheet_DeletingASet_AsksAndTakesItsDrops()
    {
        var date = _today.AddDays(-1);
        await Log(date, Warm(40, 10), Work(70, 8), Drop(55, 8), Drop(45, 8), Work(70, 6));
        var sheet = await Sheet(date);
        Assert.Equal(["W", "1", "↓", "↓", "2"], sheet.Rows.Select(r => r.Label));

        sheet.Rows[1].RemoveCommand.Execute(null);
        Assert.Equal("Delete set 1 and its 2 drops?", sheet.ConfirmText);
        Assert.Equal(5, sheet.Rows.Count);
        Assert.False(sheet.CanSave);
        sheet.KeepCommand.Execute(null);
        Assert.Equal(5, sheet.Rows.Count);

        sheet.Rows[1].RemoveCommand.Execute(null);
        sheet.ConfirmRemoveCommand.Execute(null);
        Assert.Equal(["W", "1"], sheet.Rows.Select(r => r.Label));
        await sheet.SaveCommand.ExecuteAsync(null);

        var saved = await Day(date);
        Assert.Equal([SetKind.Warmup, SetKind.Working], saved.Select(s => s.Kind));
        Assert.Equal(6, saved[1].Reps);
    }

    [Fact] public async Task Sheet_DeletingEverySet_RemovesTheDay()
    {
        var date = _today.AddDays(-1);
        await Log(date, Work(70, 8));
        var sheet = await Sheet(date);
        sheet.Rows[0].RemoveCommand.Execute(null);
        Assert.True(sheet.IsEmptied);
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.Empty(await Day(date));
    }

    [Fact] public async Task Sheet_PerSide_AndOneSide()
    {
        var date = _today.AddDays(-1);
        await Log(date, new SetInput(SetKind.Working, 9, 100, 9, 8));
        var sheet = await Sheet(date, perSide: true, barKg: 20);
        var row = sheet.Rows[0];
        Assert.Equal("40", row.WeightText);
        Assert.Equal("9", row.LeftRepsText);
        Assert.Equal("8", row.RepsText);

        row.WeightText = "30";
        row.LeftRepsText = "7";
        await sheet.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(await Day(date));
        Assert.Equal(80, saved.WeightKg);
        Assert.Equal((7, 8, 8), (saved.Left, saved.Right, saved.Reps));
    }

    [Fact] public async Task Sheet_RefusesAnEmptyBox()
    {
        var date = _today.AddDays(-1);
        await Log(date, Work(70, 8));
        var sheet = await Sheet(date);
        sheet.Rows[0].RepsText = "";
        await sheet.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Set 1: enter the weight and the reps.", sheet.Error);
        Assert.Equal(8, Assert.Single(await Day(date)).Reps);
    }
}
