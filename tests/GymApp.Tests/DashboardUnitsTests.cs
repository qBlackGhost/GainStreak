using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>Home's Recent PRs and "last time" weights follow the user's units.</summary>
public sealed class DashboardUnitsTests
{
    private static readonly DateOnly Day = new(2026, 12, 1);

    [Theory]
    [InlineData(UnitSystem.Metric, 81.25, "81.25 kg × 5")]
    [InlineData(UnitSystem.Imperial, 100, "220.5 lb × 5")]
    public void RecentPr_ShowsTheUsersUnits(UnitSystem units, double kg, string expected)
    {
        var card = new RecentPrsCardViewModel();
        card.Apply([new RecentPr(1, "Bench press", Day, kg, 5)], units);

        Assert.Equal(expected, card.Items.Single().Value);
    }

    [Theory]
    [InlineData(UnitSystem.Metric, "60 kg × 8")]
    [InlineData(UnitSystem.Imperial, "132.3 lb × 8")]
    public void LastTime_ShowsTheUsersUnits(UnitSystem units, string expected)
    {
        var row = new TodayExerciseViewModel(
            new TodayExercise("Bench press", 0, 3, new SetEntry(Day, 1, SetKind.Working, 8, 60)), units);

        Assert.Equal(expected, row.LastTime);
    }
}
