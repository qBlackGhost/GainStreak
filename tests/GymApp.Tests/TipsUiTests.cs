using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GymApp.Tests;

/// <summary>The "How to do it" sheet (0.28.0, backlog 5b): its content and closing.</summary>
public class HowToSheetTests
{
    private const int BenchPress = 1;

    [Fact] public void TheSheet_ShowsTheExercisesLines_AndOneRestLine()
    {
        var info = ExerciseGuide.For(BenchPress, isBuiltIn: true)!;
        var sheet = HowToSheetViewModel.For(BenchPress, isBuiltIn: true, "Bench Press", () => { })!;
        Assert.Equal("Bench Press", sheet.ExerciseName);
        Assert.Equal((info.Setup, info.Avoid, info.Breathe), (sheet.Setup, sheet.Avoid, sheet.Breathe));
        Assert.Equal(ExerciseGuide.RestText(info.Compound), sheet.RestText);
        Assert.Equal("Not medical advice.", sheet.Disclaimer);
    }

    [Fact] public void ACustomExercise_HasNoSheet() =>
        Assert.Null(HowToSheetViewModel.For(BenchPress, isBuiltIn: false, "My press", () => { }));

    [Fact] public void Close_RunsTheClose()
    {
        var closed = false;
        HowToSheetViewModel.For(BenchPress, isBuiltIn: true, "Bench Press", () => closed = true)!.CloseCommand.Execute(null);
        Assert.True(closed);
    }
}

/// <summary>The live card's "How to do it" link: built-ins only, and it follows the exercise on the card.</summary>
public class HowToCardTests : IDisposable
{
    private const int Planned = 3, Replacement = 1;
    private readonly TestDb _db = TestDb.OnDisk();
    private readonly int _alice, _day, _custom, _spare;
    private readonly LiveWorkoutService _live;
    private readonly SetService _sets;

    public HowToCardTests()
    {
        _alice = _db.AddUser("alice");
        _day = _db.AddSplit(_alice, (AppClock.Today.DayOfWeek.ToString(), AppClock.Today.DayOfWeek))[0];
        using (var db = _db.CreateDbContext())
        {
            var custom = new Exercise { Name = "My machine", MuscleGroup = MuscleGroup.Chest, OwnerUserId = _alice };
            db.Exercises.Add(custom);
            db.SaveChanges();
            _custom = custom.Id;
            var spare = new Exercise { Name = "Spare machine", MuscleGroup = MuscleGroup.Chest, OwnerUserId = _alice };
            db.Exercises.Add(spare);
            db.SaveChanges();
            _spare = spare.Id;   // not in the plan, to swap in
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = _day, ExerciseId = Planned, Order = 1, WorkingSets = 1 });
            db.UserDayExercises.Add(new UserDayExercise { UserId = _alice, SplitDayId = _day, ExerciseId = _custom, Order = 2, WorkingSets = 1 });
            db.SaveChanges();
        }
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _sets = new SetService(_db, workouts);
        _live = new LiveWorkoutService(_db, workouts, _sets, new StreakService(_db));
    }

    public void Dispose() => _db.Dispose();

    private async Task<LiveWorkoutCardViewModel> Card(Action<CheckInExerciseInfo, RepRange?>? howTo)
    {
        var start = await _live.StartAsync(_alice);
        Assert.True(start.Success, start.Error);
        return new LiveWorkoutCardViewModel(_live, _sets, NoLocationProvider.Instance, _alice, start.Workout!,
            _ => { }, _ => Task.CompletedTask, () => { }, (_, _) => { }, null, howTo);
    }

    [Fact] public async Task ABuiltIn_HasTheLink_ForTheExerciseOnTheCard()
    {
        CheckInExerciseInfo? asked = null;
        var card = await Card((info, _) => asked = info);
        Assert.True(card.HasHowTo);
        card.OpenHowToCommand.Execute(null);
        Assert.Equal((Planned, true, card.ExerciseName), (asked!.ExerciseId, asked.IsBuiltIn, asked.Name));
    }

    [Fact] public async Task ACustomExercise_HasNoLink()
    {
        CheckInExerciseInfo? asked = null;
        var card = await Card((info, _) => asked = info);
        card.Rows[1].PickCommand.Execute(null);
        for (var i = 0; i < 300 && card.ExerciseName != "My machine"; i++) await Task.Delay(10);
        Assert.Equal("My machine", card.ExerciseName);
        Assert.False(card.HasHowTo);
        card.OpenHowToCommand.Execute(null);
        Assert.Null(asked);
    }

    [Fact] public async Task TheLink_FollowsASwap()
    {
        CheckInExerciseInfo? asked = null;
        var card = await Card((info, _) => asked = info);
        await card.SwapToAsync(Planned, Replacement);
        card.OpenHowToCommand.Execute(null);
        Assert.Equal(Replacement, asked!.ExerciseId);

        await card.SwapToAsync(Replacement, _spare);
        Assert.Equal("Spare machine", card.ExerciseName);
        Assert.False(card.HasHowTo);
    }

    [Fact] public async Task AHeadWithoutTips_HasNoLink() => Assert.False((await Card(null)).HasHowTo);
}

/// <summary>The exercise page's link, and the sheet and Tips screen through the shell.</summary>
[Collection(DataDirectoryCollection.Name)]
public sealed class TipsNavigationTests : IAsyncLifetime
{
    private readonly TempDataDirectory _data = new();
    private readonly FakePlatform _platform = new() { HasTips = true };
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
        var splits = _sp.GetRequiredService<SplitService>();
        var preset = (await splits.GetPresetsAsync())[0];
        Assert.True(await splits.SelectAsync(_userId, preset.Id, preset.Variants.FirstOrDefault()?.Id, null));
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

    [Fact] public void TheIButton_OpensTips_AndBackGoesToWorkouts()
    {
        var workouts = Assert.IsType<WorkoutsViewModel>(_shell.Current);
        Assert.True(workouts.HasTips);
        workouts.OpenTipsCommand.Execute(null);

        var tips = Assert.IsType<TipsViewModel>(_shell.Current);
        Assert.Equal(AppTab.Workouts, _shell.SelectedTab);
        Assert.Equal(GeneralTips.All, tips.Tips);
        Assert.Equal(GeneralTips.Disclaimer, tips.Disclaimer);

        tips.BackCommand.Execute(null);
        Assert.IsType<WorkoutsViewModel>(_shell.Current);

        _shell.ShowTips();
        Assert.True(_shell.GoBack());   // Android's back
        Assert.IsType<WorkoutsViewModel>(_shell.Current);
    }

    [Fact] public void TheSheet_OpensInThePopup_AndBackOrCloseShutsIt()
    {
        _shell.OpenHowTo(1, isBuiltIn: true, "Bench Press");
        var sheet = Assert.IsType<HowToSheetViewModel>(_shell.Popup);
        Assert.Equal("Bench Press", sheet.ExerciseName);
        Assert.True(_shell.GoBack());
        Assert.Null(_shell.Popup);
        Assert.IsType<WorkoutsViewModel>(_shell.Current);

        _shell.OpenHowTo(1, isBuiltIn: true, "Bench Press");
        ((HowToSheetViewModel)_shell.Popup!).CloseCommand.Execute(null);
        Assert.Null(_shell.Popup);

        _shell.OpenHowTo(1, isBuiltIn: false, "My press");
        Assert.Null(_shell.Popup);
    }

    private async Task<ExerciseViewModel> OpenExercise(int exerciseId)
    {
        var day = _menu.Days[0];
        await _sp.GetRequiredService<DayExerciseService>().AddAsync(_userId, day.SplitDayId, exerciseId);   // may be planned already
        _shell.ShowExercise(day, _menu.SplitName, exerciseId);
        var vm = Assert.IsType<ExerciseViewModel>(_shell.Current);
        await Until(() => vm.Title != "");
        return vm;
    }

    [Fact] public async Task TheExercisePage_HasTheLink_ForABuiltIn()
    {
        var vm = await OpenExercise(1);
        Assert.True(vm.HasHowTo);
        vm.OpenHowToCommand.Execute(null);
        Assert.Equal(vm.Title, Assert.IsType<HowToSheetViewModel>(_shell.Popup).ExerciseName);
    }

    [Fact] public async Task TheExercisePage_HasNoLink_ForACustomExercise()
    {
        var created = await _sp.GetRequiredService<ExerciseService>().CreateAsync(_userId, "My machine", MuscleGroup.Chest);
        Assert.True(created.Success, created.Error);
        var vm = await OpenExercise(created.Exercise!.Id);
        Assert.False(vm.HasHowTo);
        vm.OpenHowToCommand.Execute(null);
        Assert.Null(_shell.Popup);
    }
}
