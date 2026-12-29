using GymApp.Core;

namespace GymApp.Tests;

public class MissedDayRulesTests
{
    // 2026-10-05 is a Monday
    private static readonly DateOnly Mon = new(2026, 10, 5);
    private static DateOnly D(int n) => Mon.AddDays(n);

    // PPL from Monday: Mon Push, Tue Pull, Wed Legs, Thu Rest, Fri Push, Sat Pull, Sun Legs
    private static readonly IReadOnlyList<ScheduleSlot> Ppl = WeekSchedule.Build("WWWRWWW", DayOfWeek.Monday, 3);
    private static readonly string[] Names = ["Push", "Pull", "Legs"];

    [Fact] public void Limits_CountByTheWeekOfTheMissedDay()
    {
        // a shift for Sunday's miss doesn't count against the next Monday's
        var choices = new Dictionary<DateOnly, MissChoice> { [D(6)] = MissChoice.ShiftWeek };
        Assert.Equal(0, MissedDayRules.Left(MissChoice.ShiftWeek, D(6), choices));
        Assert.Equal(1, MissedDayRules.Left(MissChoice.ShiftWeek, D(7), choices));
    }

    [Fact] public void Limits_AreSeparatePerOption()
    {
        var choices = new Dictionary<DateOnly, MissChoice> { [D(1)] = MissChoice.ShiftWeek, [D(2)] = MissChoice.ShiftToRest };
        Assert.Equal(0, MissedDayRules.Left(MissChoice.ShiftWeek, D(4), choices));
        Assert.Equal(1, MissedDayRules.Left(MissChoice.ShiftToRest, D(4), choices));
        Assert.Equal(int.MaxValue, MissedDayRules.Left(MissChoice.Continue, D(4), choices));
    }

    [Fact] public void ShiftedWeek_MatchesMovingThePresetStartDay() =>
        Assert.Equal(WeekSchedule.Build("WWWRWWW", DayOfWeek.Tuesday, 3), MissedDayRules.ShiftedWeek(Ppl));

    [Fact] public void ShiftPreview_MarksWhatMoves()
    {
        // Tue (Pull) missed, today Wed: the rest day moves from Thu to Fri
        var days = MissedDayRules.ShiftPreview(Ppl, Names, D(2));
        Assert.Equal(["Pull", "Legs", "Rest", "Push", "Pull", "Legs", "Push"], days.Select(d => d.Title));
        Assert.Equal([PreviewMark.Today, PreviewMark.Changed, PreviewMark.MovedRest, PreviewMark.Changed, PreviewMark.Changed,
            PreviewMark.Changed, PreviewMark.Changed], days.Select(d => d.Mark));
    }

    [Fact] public void MakeUpPreview_WhenTodayIsTheRestDay()
    {
        // Wed (Legs) missed, today Thu is the rest day that absorbs it
        var days = MissedDayRules.MakeUpPreview(Ppl, Names, D(3));
        Assert.Equal("Legs", days[0].Title);
        Assert.Equal(PreviewMark.Today, days[0].Mark);
        Assert.All(days.Skip(1), d => Assert.Equal(PreviewMark.Same, d.Mark));
        Assert.Equal(D(4), MissedDayRules.MakeUpBackOn(Ppl, D(3)));
    }

    [Fact] public void MakeUpPreview_AcrossSeveralTrainingDays()
    {
        // Fri (Push) missed, today Sat: the chain runs to next Thu
        var days = MissedDayRules.MakeUpPreview(Ppl, Names, D(5));
        Assert.Equal(["Push", "Pull", "Legs", "Push", "Pull", "Legs", "Push"], days.Select(d => d.Title));
        Assert.Equal(PreviewMark.Same, days[^1].Mark);
        Assert.Equal(D(11), MissedDayRules.MakeUpBackOn(Ppl, D(5)));
    }

    [Theory]
    [InlineData(StreakStatus.PendingToday, true, false, StreakRisk.TodayOrTomorrow)]
    [InlineData(StreakStatus.PendingToday, false, false, StreakRisk.TodayOnly)]
    [InlineData(StreakStatus.PendingToday, true, true, StreakRisk.None)]     // a vacation from tomorrow saves it
    [InlineData(StreakStatus.AtRisk, true, false, StreakRisk.TodayOnly)]
    [InlineData(StreakStatus.NeedsChoice, true, false, StreakRisk.TodayOnly)]
    [InlineData(StreakStatus.NeedsChoice, false, false, StreakRisk.None)]    // can't be saved: nothing to promise
    [InlineData(StreakStatus.Active, true, false, StreakRisk.None)]
    [InlineData(StreakStatus.Shifted, true, false, StreakRisk.None)]
    [InlineData(StreakStatus.Broken, true, false, StreakRisk.None)]
    [InlineData(StreakStatus.NotStarted, true, false, StreakRisk.None)]
    public void Risk_OnlyWhenItIsTrue(StreakStatus status, bool canBeSaved, bool frozenTomorrow, StreakRisk expected) =>
        Assert.Equal(expected, MissedDayRules.Risk(new StreakResult(3, 3, status), canBeSaved, frozenTomorrow));

    [Fact] public void RiskText_SaysTomorrowOnlyWhenTomorrowStillCounts()
    {
        Assert.Equal("Train today or tomorrow to keep your streak.", MissedDayRules.RiskText(StreakRisk.TodayOrTomorrow));
        Assert.Equal("Train today to keep your streak.", MissedDayRules.RiskText(StreakRisk.TodayOnly));
        Assert.Null(MissedDayRules.RiskText(StreakRisk.None));
    }

    [Fact] public void WeekCanStillEarn_NotInAPartialWeek_NorWithADayMissed()
    {
        TrainingDayOutcome[] open = [new(D(0), DayOutcome.Done), new(D(1), DayOutcome.Pending)];
        TrainingDayOutcome[] missed = [new(D(0), DayOutcome.Missed), new(D(1), DayOutcome.Pending)];
        Assert.True(PointsCalculator.WeekCanStillEarn(Mon, open, Mon));
        Assert.False(PointsCalculator.WeekCanStillEarn(Mon, open, D(1)));
        Assert.False(PointsCalculator.WeekCanStillEarn(Mon, open, null));
        Assert.False(PointsCalculator.WeekCanStillEarn(Mon, missed, Mon));
        Assert.False(PointsCalculator.WeekCanStillEarn(Mon, [], Mon));
    }
}
