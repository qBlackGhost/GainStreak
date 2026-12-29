namespace GymApp.Core;

/// <summary>How a day of the 7-day strip compares with the plan as it is now.</summary>
public enum PreviewMark { Today, Changed, MovedRest, Same }

/// <summary>One day of a week preview: "Fri · Rest" or "Wed · Pull".</summary>
public record WeekPreviewDay(DayOfWeek Weekday, bool IsTraining, string Title, PreviewMark Mark);

/// <summary>What the streak needs when today's workout isn't done (0.29.0): nothing is at risk (a rest day, no streak,
/// today already logged, or it can't be saved anyway), a workout today or tomorrow, or only one today.</summary>
public enum StreakRisk { None, TodayOrTomorrow, TodayOnly }

/// <summary>
/// The rules and texts behind the missed-day choice. Pure logic: the service passes in the user's current week
/// (Monday-first, from <see cref="WeekSchedule"/>) and the split's day names.
/// </summary>
public static class MissedDayRules
{
    /// <summary>"Shift my week a day" uses per Monday-to-Sunday week, counted by the missed day's week.</summary>
    public const int MaxWeekShiftsPerWeek = 1;

    /// <summary>"Use my rest day" uses per Monday-to-Sunday week, counted by the missed day's week.</summary>
    public const int MaxMakeUpsPerWeek = 2;

    /// <summary>How many uses of <paramref name="choice"/> are left in the week of <paramref name="missed"/>,
    /// given the user's stored choices (keyed by missed date). Continue has no limit.</summary>
    public static int Left(MissChoice choice, DateOnly missed, IReadOnlyDictionary<DateOnly, MissChoice> choices)
    {
        var max = choice switch
        {
            MissChoice.ShiftWeek => MaxWeekShiftsPerWeek,
            MissChoice.ShiftToRest => MaxMakeUpsPerWeek,
            _ => int.MaxValue
        };
        if (max == int.MaxValue) return max;

        var monday = PointsCalculator.MondayOf(missed);
        var used = choices.Count(c => c.Value == choice && c.Key >= monday && c.Key <= monday.AddDays(6));
        return Math.Max(0, max - used);
    }

    /// <summary>The week moved one day later: each weekday gets the slot of the day before it (Sunday wraps to Monday).</summary>
    public static IReadOnlyList<ScheduleSlot> ShiftedWeek(IReadOnlyList<ScheduleSlot> week) =>
        week.Select(s => week.Single(p => p.Weekday == Previous(s.Weekday)) with { Weekday = s.Weekday })
            .OrderBy(s => ((int)s.Weekday + 6) % 7)
            .ToList();

    /// <summary>The 7 days from <paramref name="today"/> on after "Shift my week a day".</summary>
    public static IReadOnlyList<WeekPreviewDay> ShiftPreview(IReadOnlyList<ScheduleSlot> week, IReadOnlyList<string> dayNames, DateOnly today)
    {
        var shifted = ShiftedWeek(week);
        return Preview(week, dayNames, today, d => TodayPlan.Resolve(shifted, dayNames, d));
    }

    /// <summary>The 7 days from <paramref name="today"/> on after "Use my rest day": each day does the day before's
    /// workout, until the next rest day absorbs the slip. Needs a week with a rest day.</summary>
    public static IReadOnlyList<WeekPreviewDay> MakeUpPreview(IReadOnlyList<ScheduleSlot> week, IReadOnlyList<string> dayNames, DateOnly today)
    {
        var back = MakeUpBackOn(week, today);
        return Preview(week, dayNames, today, d => TodayPlan.Resolve(week, dayNames, d < back ? d.AddDays(-1) : d));
    }

    /// <summary>The first normal day again after "Use my rest day": the one after the next rest day, today included.</summary>
    public static DateOnly MakeUpBackOn(IReadOnlyList<ScheduleSlot> week, DateOnly today)
    {
        for (var d = today; d < today.AddDays(7); d = d.AddDays(1))
            if (!week.Single(s => s.Weekday == d.DayOfWeek).IsTraining) return d.AddDays(1);
        throw new ArgumentException("The week needs a rest day.", nameof(week));
    }

    private static IReadOnlyList<WeekPreviewDay> Preview(IReadOnlyList<ScheduleSlot> week, IReadOnlyList<string> dayNames,
        DateOnly today, Func<DateOnly, TodayWorkout> after) =>
        Enumerable.Range(0, 7).Select(i =>
        {
            var day = today.AddDays(i);
            var before = TodayPlan.Resolve(week, dayNames, day);
            var w = after(day);
            var mark = i == 0 ? PreviewMark.Today
                : w.IsTraining == before.IsTraining && w.Title == before.Title ? PreviewMark.Same
                : w.IsTraining ? PreviewMark.Changed
                : PreviewMark.MovedRest;
            return new WeekPreviewDay(day.DayOfWeek, w.IsTraining, w.IsTraining ? w.Title : "Rest", mark);
        }).ToList();

    public static bool HasRestDay(IReadOnlyList<ScheduleSlot> week) => week.Any(s => !s.IsTraining);

    /// <summary>Whether a miss on <paramref name="missed"/> still has a way to be saved: a shift (needs a split) or a
    /// make-up (needs a rest day) left in its week.</summary>
    public static bool CanBeSaved(IReadOnlyList<ScheduleSlot> week, bool hasSplit, DateOnly missed,
        IReadOnlyDictionary<DateOnly, MissChoice> choices) =>
        (hasSplit && Left(MissChoice.ShiftWeek, missed, choices) > 0)
        || (HasRestDay(week) && Left(MissChoice.ShiftToRest, missed, choices) > 0);

    /// <summary>
    /// What a day without a finished workout means for the streak. A day already owed must be paid today; otherwise a
    /// missed training day can still be saved tomorrow, when <paramref name="canBeSaved"/> (see <see cref="CanBeSaved"/>),
    /// and a vacation starting tomorrow (<paramref name="frozenTomorrow"/>) saves it by itself.
    /// </summary>
    public static StreakRisk Risk(StreakResult streak, bool canBeSaved, bool frozenTomorrow) => streak.Status switch
    {
        StreakStatus.AtRisk => StreakRisk.TodayOnly,
        StreakStatus.NeedsChoice => canBeSaved ? StreakRisk.TodayOnly : StreakRisk.None,
        StreakStatus.PendingToday when frozenTomorrow => StreakRisk.None,
        StreakStatus.PendingToday => canBeSaved ? StreakRisk.TodayOrTomorrow : StreakRisk.TodayOnly,
        _ => StreakRisk.None
    };

    /// <summary>"Train today or tomorrow to keep your streak.", or null when nothing is at risk.</summary>
    public static string? RiskText(StreakRisk risk) => risk switch
    {
        StreakRisk.TodayOrTomorrow => "Train today or tomorrow to keep your streak.",
        StreakRisk.TodayOnly => "Train today to keep your streak.",
        _ => null
    };

    private static DayOfWeek Previous(DayOfWeek d) => (DayOfWeek)(((int)d + 6) % 7);
}
