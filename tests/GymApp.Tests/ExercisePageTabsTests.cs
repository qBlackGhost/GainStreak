using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>Backlog 16 (0.28.0): on phones the exercise page has no sets form, only the Overview, History and Settings tabs.</summary>
public class ExercisePageTabsTests : IDisposable
{
    private const int Bench = 3;

    private readonly TestDb _db = TestDb.OnDisk();
    private readonly SessionService _session = new();
    private readonly SetService _sets;
    private readonly DayExerciseService _days;
    private readonly int _alice, _day;

    public ExercisePageTabsTests()
    {
        _alice = _db.AddUser("alice");
        using (var db = _db.CreateDbContext()) _session.SignIn(db.Users.Single(u => u.Id == _alice));
        var today = AppClock.Today;
        _day = _db.AddSplit(_alice, (today.DayOfWeek.ToString(), today.DayOfWeek))[0];
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _sets = new SetService(_db, workouts);
        _days = new DayExerciseService(_db);
    }

    public void Dispose() => _db.Dispose();

    private async Task<ExerciseViewModel> Open(bool phone)
    {
        Assert.True((await _days.AddAsync(_alice, _day, Bench)).Success);
        var vm = new ExerciseViewModel(_sets, _days, _session, () => null!, new FakePlatform { HasLiveWorkout = phone });
        vm.Load(new MenuDay(_day, "Push", "", 1, true, []), "PPL", Bench);
        for (var i = 0; i < 300 && vm.Rows.Count == 0; i++) await Task.Delay(10);
        return vm;
    }

    [Fact] public async Task Desktop_KeepsTheSetsForm()
    {
        var vm = await Open(phone: false);
        Assert.True(vm.ShowSetsForm);
        Assert.True(vm.ShowOverview && vm.ShowSettings);
        Assert.False(vm.ShowHistory);
    }

    [Fact] public async Task Phone_StartsOnOverview_AndTabsSwitch()
    {
        var vm = await Open(phone: true);
        Assert.False(vm.ShowSetsForm);
        Assert.True(vm.ShowOverview);
        Assert.False(vm.ShowSettings || vm.ShowHistory);
        vm.ShowHistoryTabCommand.Execute(null);
        Assert.True(vm.ShowHistory);
        Assert.False(vm.ShowOverview);
        vm.ShowSettingsTabCommand.Execute(null);
        Assert.True(vm.ShowSettings);
    }

    [Fact] public async Task Phone_JustAdded_OpensSettings_WithAddExercise()
    {
        var vm = await Open(phone: true);
        vm.JustAdded = true;
        Assert.True(vm.IsSettingsTab);
        Assert.True(vm.ShowAddExercise);
    }

    [Fact] public async Task History_ListsDaysWithSets_NewestFirst()
    {
        var today = AppClock.Today;
        Assert.True((await _sets.SaveDayAsync(_alice, Bench, [new SetInput(SetKind.Working, 8, 60)], today.AddDays(-9))).Success);
        Assert.True((await _sets.SaveDayAsync(_alice, Bench, [new SetInput(SetKind.Working, 6, 70)], today.AddDays(-2))).Success);
        var vm = await Open(phone: true);
        for (var i = 0; i < 300 && !vm.HasHistory; i++) await Task.Delay(10);
        Assert.Equal(2, vm.HistoryDays.Count);
        Assert.Contains("70", vm.HistoryDays[0].Sets);
        Assert.Contains("60", vm.HistoryDays[1].Sets);
    }
}
