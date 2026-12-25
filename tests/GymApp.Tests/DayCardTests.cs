using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>The weekday chips beside a Workouts card's name (0.29.0, phones).</summary>
public class DayCardTests
{
    private static string Day(int fromToday) => AppClock.Today.AddDays(fromToday).DayOfWeek.ToString()[..3];
    private static DayCardViewModel Card(string weekdays, bool isToday) =>
        new(new MenuDay(1, "Push", weekdays, 0, isToday, []), false, null!);

    [Fact] public void TodaysCard_LeavesOutTodaysWeekday_ButKeepsTheOthers()
    {
        Assert.Empty(Card(Day(0), isToday: true).OtherWeekdayChips);
        Assert.Equal([Day(3)], Card($"{Day(0)} · {Day(3)}", isToday: true).OtherWeekdayChips);
    }

    [Fact] public void OtherCards_ShowEveryWeekday()
    {
        Assert.Equal([Day(1), Day(4)], Card($"{Day(1)} · {Day(4)}", isToday: false).OtherWeekdayChips);
        Assert.Equal(["Not scheduled"], Card("", isToday: false).OtherWeekdayChips);
    }
}
