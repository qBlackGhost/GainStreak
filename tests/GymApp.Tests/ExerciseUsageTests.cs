using System.Net;
using GymApp.App.ViewModels;
using GymApp.Contracts;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>"Who uses it" on the exercise page (0.29.0): which exercise a phone sends, and the group it shows.</summary>
public sealed class ExerciseUsageTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 24);

    private readonly TestDb _db = new();
    private readonly FakeSocialServer _server = new();
    private readonly SessionService _session = new();
    private readonly int _me;

    public ExerciseUsageTests()
    {
        _me = _db.AddUser("alice");
        using var db = _db.CreateDbContext();
        _session.SignIn(db.Users.Single(u => u.Id == _me));
    }

    public void Dispose() => _db.Dispose();

    private void Log(int exerciseId, int daysAgo, SetKind kind = SetKind.Working, int set = 1)
    {
        using var db = _db.CreateDbContext();
        db.SetLogs.Add(new SetLog { UserId = _me, ExerciseId = exerciseId, Date = Today.AddDays(-daysAgo), SetNumber = set,
            Kind = kind, Reps = 8, WeightKg = 50 });
        db.SaveChanges();
    }

    [Fact] public async Task MainExercise_IsTheOneOnTheMostDays_OfEachMuscleGroup()
    {
        Log(8, 1); Log(8, 1, set: 2);                 // Lat Pulldown: one day
        Log(9, 2); Log(9, 9);                         // Barbell Row: two days, so it is Back's
        Log(1, 3); Log(3, 1);                         // a tie in Chest: the one done last
        Log(27, 90); Log(27, 95);                     // Squat: too old
        Log(18, 1, SetKind.Warmup);                   // warm-ups alone don't count

        await using var db = _db.CreateDbContext();
        Assert.Equal([3, 9], await MainExercisePicker.MainExercisesAsync(db, _me, Today));
    }

    [Fact] public async Task TheGroup_HasWhatOthersDo_AndTheOpenExercise_EvenAtZero()
    {
        var service = new RemoteExerciseUsageService(_server.Api, new SocialCacheStore(_db), _session, _db);
        _server.Offline = true;
        Assert.Null(await service.GetGroupAsync(_me, 8));

        _server.Offline = false;
        _server.On("GET v1/exercises/usage", HttpStatusCode.OK, new ExerciseUsageResponse([new(9, 7), new(10, 5), new(1, 30)]));
        var group = (await service.GetGroupAsync(_me, 8))!;
        Assert.Equal([("Barbell Row", 7, false), ("Lat Pulldown", 0, true), ("Seated Cable Row", 5, false)],
            group.Select(e => (e.Name, e.Users, e.IsThis)).OrderBy(e => e.Name));

        _server.Offline = true;
        Assert.Equal(3, (await service.GetGroupAsync(_me, 8))!.Count);
    }

    [Fact] public void TheRing_UsesTheSplitChartsSlices()
    {
        var slices = SplitUsageChart.Build([("Barbell Row", 7, false), ("Lat Pulldown", 3, true)], 10);
        Assert.Equal(("30%", true), (slices.Single(s => s.IsThis).PercentText, slices.Count == 2));
        Assert.Equal(10, ExerciseViewModel.MinLifters);
    }
}
