using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Tests;

/// <summary>Pounds on the workout screens (0.28.0, backlog 11): lifting weights are typed and shown in the user's unit,
/// stored in kg.</summary>
public class LiftUnitsRuleTests
{
    [Theory]
    [InlineData("135", 61.23)]
    [InlineData("132.3", 60.01)]
    [InlineData("45", 20.41)]
    [InlineData("2.5", 1.13)]
    [InlineData("315", 142.88)]
    public void TypedPounds_AreStoredAsKgWithTwoDecimals_AndReadBackUnchanged(string typed, double kg)
    {
        Assert.True(Units.TryParseLift(typed, UnitSystem.Imperial, out var stored));
        Assert.Equal(kg, stored);
        Assert.Equal(typed, Units.LiftNumber(stored, UnitSystem.Imperial));
    }

    [Fact] public void EveryWholeAndTenthPound_ReadsBackUnchanged()
    {
        for (var tenths = 0; tenths <= 10000; tenths++)
        {
            var typed = (tenths / 10.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            Units.TryParseLift(typed, UnitSystem.Imperial, out var kg);
            Assert.Equal(typed, Units.LiftNumber(kg, UnitSystem.Imperial));
        }
    }

    [Fact] public void Metric_IsUnchanged()
    {
        Assert.True(Units.TryParseLift("81,25", UnitSystem.Metric, out var kg));
        Assert.Equal(81.25, kg);
        Assert.Equal("81.25", Units.LiftNumber(kg, UnitSystem.Metric));
        Assert.Equal("81.25 kg", Units.LiftText(kg, UnitSystem.Metric));
        Assert.Equal("132.3 lb", Units.LiftText(60, UnitSystem.Imperial));
        Assert.False(Units.TryParseLift("abc", UnitSystem.Imperial, out _));
    }

    [Fact] public void Volume_IsWholeInTheUsersUnit()
    {
        Assert.Equal("26,680 kg", Units.LiftVolume(26680, UnitSystem.Metric));
        Assert.Equal("58,819 lb", Units.LiftVolume(26680, UnitSystem.Imperial));
        Assert.Equal("58,819 lb lifted · 3 sets", WeeklyRecap.VolumeText(26680, 3, UnitSystem.Imperial));
    }

    [Theory]   // 5 lb steps, always lighter, never negative
    [InlineData(135, 110)]    // 108 rounds to 110
    [InlineData(225, 180)]
    [InlineData(100, 80)]
    [InlineData(5, 0)]
    [InlineData(0, 0)]
    public void Drop_RoundsToTheNearest5Lb(double previousLb, double expectedLb)
    {
        var drop = LiveWorkoutRules.DropWeight(Units.LbToKg(previousLb), UnitSystem.Imperial);
        Assert.Equal(expectedLb.ToString("0.#"), Units.LiftNumber(drop, UnitSystem.Imperial));
    }

    [Fact] public void Steps_ArePlateFriendlyInLb_AndMapBetweenUnits()
    {
        Assert.Equal([2, 5, 10], WeightHint.StepsLb);
        Assert.Equal("5 lb", Units.LiftText(WeightHint.DefaultStepKg(0, false, "Bench press", UnitSystem.Imperial), UnitSystem.Imperial));
        Assert.Equal("2 lb", Units.LiftText(WeightHint.DefaultStepKg(0, false, "Dumbbell curl", UnitSystem.Imperial), UnitSystem.Imperial));
        Assert.Equal(WeightHint.StepsLbAsKg[1], WeightHint.StepInUnit(2.5, UnitSystem.Imperial));   // a kg step shown in lb
        Assert.Equal(2.5, WeightHint.StepInUnit(WeightHint.StepsLbAsKg[1], UnitSystem.Metric));     // and back
        Assert.True(WeightHint.IsValidStep(WeightHint.StepsLbAsKg[2]));
        Assert.False(WeightHint.IsValidStep(3));
    }

    [Theory]
    [InlineData(20, "45")]
    [InlineData(15, "32.5")]
    [InlineData(10, "22.5")]
    [InlineData(20.41, "45")]      // typed as 45 lb: stored 20.41, shown 45
    [InlineData(19.96, "44")]      // typed as 44 lb: not a round kg bar, reads back as typed
    public void Bar_ShowsARoundPoundWeight(double kg, string expected) =>
        Assert.Equal(expected, Units.BarNumber(kg, UnitSystem.Imperial));

    [Fact] public void Messages_NameWeightsInTheUsersUnit()
    {
        Assert.Equal("Weight must be 0 to 2205 lb.", Units.AsUnit("Weight must be 0 to 1000 kg.", UnitSystem.Imperial));
        Assert.Equal("The bar must be 0 to 220 lb.", Units.AsUnit("The bar must be 0 to 100 kg.", UnitSystem.Imperial));
        Assert.Equal("Weight must be 0 to 1000 kg.", Units.AsUnit("Weight must be 0 to 1000 kg.", UnitSystem.Metric));
        Assert.Equal("Lift 220 lb or more in one upper-body set.", BadgeDisplay.RuleText("Lift 100 kg or more in one upper-body set.", true));
    }

    [Fact] public void HintsAndPrTextsUseTheUnit()
    {
        var advice = WeightHint.After(new SetEntry(new DateOnly(2026, 12, 1), 1, SetKind.Working, 12, Units.LbToKg(135)),
            new RepRange(8, 12), WeightHint.StepsLbAsKg[1]);
        Assert.Equal("↑ Try 140 lb", WeightHint.Text(advice!, false, units: UnitSystem.Imperial));
        Assert.Equal("↑ Try 62.5 kg per dumbbell", WeightHint.Text(new WeightAdvice(true, 62.5), true));
        var pr = new PrEntry(new DateOnly(2026, 12, 1), 100, 5, 0, PrEntryKind.Pr);
        Assert.Equal("PR: 220.5 lb × 5. Go above 220.5 lb to beat it.", PrPrompts.For(pr, 90, 5, UnitSystem.Imperial).Text);
        Assert.Equal("220.5 lb × 5", WeeklyRecap.SetText(100, 5, UnitSystem.Imperial));
        Assert.Equal("20 lb · L 12 · R 10", PerHand.Set("20", 12, 12, 10, "lb"));
    }
}

/// <summary>The live card and the exercise page for an imperial user.</summary>
public class LiftUnitsCardTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly int _alice;
    private readonly List<int> _ex;
    private readonly LiveWorkoutService _live;
    private readonly SetService _sets;

    public LiftUnitsCardTests()
    {
        _alice = _db.AddUser("alice");
        using (var db = _db.CreateDbContext())
        {
            db.UserProfiles.Add(new UserProfile { UserId = _alice, Units = UnitSystem.Imperial });
            db.SaveChanges();
        }
        var day = _db.AddSplit(_alice, (AppClock.Today.DayOfWeek.ToString(), AppClock.Today.DayOfWeek))[0];
        _ex = _db.AddDayExercises(_alice, day, 2, warmupSets: 0, workingSets: 2);
        var workouts = new WorkoutService(_db, new StreakService(_db), new PointsService(_db));
        _sets = new SetService(_db, workouts);
        _live = new LiveWorkoutService(_db, workouts, _sets, new StreakService(_db));
    }

    public void Dispose() => _db.Dispose();

    [Fact] public async Task Card_TakesPounds_StoresKg_AndDropsRoundTo5Lb()
    {
        var start = await _live.StartAsync(_alice);
        var card = new LiveWorkoutCardViewModel(_live, _sets, GymApp.App.NoLocationProvider.Instance, _alice, start.Workout!,
            _ => { }, _ => Task.CompletedTask, () => { });
        Assert.Equal("Weight (lb)", card.WeightLabel);

        card.WeightText = "135";
        card.RepsText = "8";
        await card.NextCommand.ExecuteAsync(null);
        Assert.Null(card.Error);

        using var db = _db.CreateDbContext();
        var saved = db.SetLogs.AsNoTracking().Single(l => l.UserId == _alice);
        Assert.Equal(61.23, saved.WeightKg);

        // A drop after it: 20% lighter, to 110 lb
        await card.StartDropCommand.ExecuteAsync(null);
        Assert.Equal("110", card.WeightText);
    }

    [Fact] public async Task PerSideDrop_IsAMultipleOf5LbPerSide()
    {
        var start = await _live.StartAsync(_alice);
        var card = new LiveWorkoutCardViewModel(_live, _sets, GymApp.App.NoLocationProvider.Instance, _alice, start.Workout!,
            _ => { }, _ => Task.CompletedTask, () => { });
        card.IsPerSide = true;
        card.BarText = "45";
        card.WeightText = "135";
        card.RepsText = "8";
        await card.NextCommand.ExecuteAsync(null);
        await card.StartDropCommand.ExecuteAsync(null);
        Assert.Equal("110", card.WeightText);   // 135 per side drops 20% (108), to the nearest 5 lb
    }

    [Fact] public void SetService_KnowsTheUnit_AndTheStepsAreValid()
    {
        Assert.Equal(UnitSystem.Imperial, _sets.UnitsFor(_alice));
        Assert.Equal(UnitSystem.Metric, _sets.UnitsFor(_alice + 99));
    }
}
