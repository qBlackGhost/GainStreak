using GymApp.App.ViewModels;

namespace GymApp.Tests;

/// <summary>0.29.0 declutter, Workouts / day / exercise pages: what the phones show only when it says something.</summary>
public class DeclutterTrainingTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(14, false)]
    [InlineData(15, true)]
    [InlineData(20, true)]
    public void Day_count_pill_shows_from_15_exercises(int exercises, bool shown) =>
        Assert.Equal(shown, DayViewModel.ShowsCount(exercises));

    [Fact]
    public void Exercise_page_date_only_when_not_today()
    {
        var today = new DateOnly(2026, 12, 15);
        Assert.Null(ExerciseViewModel.PageDate(today, today));
        Assert.Equal("Monday, 14 December", ExerciseViewModel.PageDate(today.AddDays(-1), today));
    }

    [Fact]
    public void Pr_week_legend_only_with_both_colours()
    {
        WeekBar Bar(bool pr, bool set = true) => new("1 Dec", "20", 50, pr, set);
        Assert.False(ExerciseViewModel.ShowsPrLegend([Bar(true), Bar(true), Bar(false, set: false)]));
        Assert.False(ExerciseViewModel.ShowsPrLegend([Bar(false), Bar(false)]));
        Assert.False(ExerciseViewModel.ShowsPrLegend([]));
        Assert.True(ExerciseViewModel.ShowsPrLegend([Bar(true), Bar(false)]));
    }
}
