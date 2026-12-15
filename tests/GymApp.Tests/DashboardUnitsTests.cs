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

    // ===== 0.29 declutter (Home) =====

    [Theory]
    [InlineData(15, "Today")]
    [InlineData(14, "Yesterday")]
    [InlineData(8, "Tue 8 Dec")]
    public void RecentPr_DateReadsTodayYesterdayOrTheDay(int day, string expected) =>
        Assert.Equal(expected, RecentPrViewModel.DayLabel(new DateOnly(2026, 12, day), new DateOnly(2026, 12, 15)));

    [Theory]
    [InlineData(0, null, "0 kcal eaten · no goal yet")]
    [InlineData(1200, 2100, "1,200 / 2,100 kcal · 900 left")]
    [InlineData(2300, 2100, "2,300 / 2,100 kcal · 200 over")]
    public void CaloriesRow_SaysEatenGoalAndLeft(int eaten, int? goal, string expected) =>
        Assert.Equal(expected, HomeViewModel.CaloriesRowLine(eaten, goal));

    private static LeaderboardRow Row(int rank, bool you = false) =>
        new(rank, rank, $"user{rank}", 100 - rank, LevelCalculator.For(0), 0, you);

    [Fact]
    public void FriendsCard_ShowsTheTop3_PlusYouWhenLower()
    {
        Assert.Equal([1, 2, 3], HomeViewModel.TopRows([Row(1), Row(2, true), Row(3), Row(4)]).Select(r => r.Rank));
        Assert.Equal([1, 2, 3, 5], HomeViewModel.TopRows([Row(1), Row(2), Row(3), Row(4), Row(5, true)]).Select(r => r.Rank));
    }

    [Fact]
    public void LastWeekCard_HiddenForAWeekWithoutTrainingDays()
    {
        Assert.False(HomeViewModel.ShowsLastWeekCard(new WeekRing(0, 0, 0)));
        Assert.True(HomeViewModel.ShowsLastWeekCard(new WeekRing(0, 4, 0)));
        Assert.True(HomeViewModel.ShowsLastWeekCard(new WeekRing(0, 0, 7)));   // all vacation still shows
    }
}
