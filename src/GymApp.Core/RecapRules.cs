using System.Globalization;

namespace GymApp.Core;

/// <summary>How far a muscle got towards its weekly target on the recap's muscle map (0.28.0): not trained, under half,
/// half or more, on target. One lime in three strengths on the map.</summary>
public enum MuscleLevel { None, UnderHalf, Half, OnTarget }

/// <summary>One logged set as the muscle map reads it: the day, the exercise, its one muscle group and the set's kind.</summary>
public sealed record MuscleSet(DateOnly Date, int ExerciseId, Muscle Muscle, SetKind Kind);

/// <summary>A muscle's exercises in the period against its target.</summary>
public sealed record MuscleProgress(Muscle Muscle, int Count, int Target)
{
    public MuscleLevel Level => MuscleMap.LevelOf(Count, Target);
}

/// <summary>The muscle map of a period: every muscle group, most-trained first.</summary>
public sealed record MuscleSummary(IReadOnlyList<MuscleProgress> Muscles)
{
    /// <summary>"20 exercises done": an exercise counts once per day it was trained.</summary>
    public int Exercises => Muscles.Sum(m => m.Count);
    /// <summary>"9 of 11 muscles".</summary>
    public int Trained => Muscles.Count(m => m.Count > 0);
    public int Total => Muscles.Count;
    public int OnTarget => Muscles.Count(m => m.Level == MuscleLevel.OnTarget);
    public bool IsEmpty => Exercises == 0;
    public MuscleLevel LevelOf(Muscle muscle) => Muscles.FirstOrDefault(m => m.Muscle == muscle)?.Level ?? MuscleLevel.None;
}

/// <summary>
/// The recap's muscle map (0.28.0). It counts EXERCISES, not sets: an exercise with at least one Working or Drop set on a
/// day counts once that day, for its one muscle group (no secondary muscles). Two back exercises on one day count 2; the
/// same exercise on two days counts 2; warm-ups never count. The weekly targets are the app's own guide.
/// </summary>
public static class MuscleMap
{
    public static IReadOnlyList<Muscle> All { get; } = Enum.GetValues<Muscle>();

    /// <summary>Exercises a week: Chest, Back, Quads, Hamstrings and Glutes 4; Shoulders 3; the smaller groups 2.</summary>
    public static int WeekTarget(Muscle muscle) => muscle switch
    {
        Muscle.Chest or Muscle.Back or Muscle.Quads or Muscle.Hamstrings or Muscle.Glutes => 4,
        Muscle.Shoulders => 3,
        _ => 2
    };

    /// <summary>0 is not trained; at or over the target is on target; half of it or more (rounded up) is half.</summary>
    public static MuscleLevel LevelOf(int count, int target) =>
        count <= 0 ? MuscleLevel.None
        : count >= target ? MuscleLevel.OnTarget
        : count * 2 >= target ? MuscleLevel.Half
        : MuscleLevel.UnderHalf;

    /// <summary>The map of <paramref name="from"/> to <paramref name="until"/> (both included), against the weekly targets.</summary>
    public static MuscleSummary Count(IEnumerable<MuscleSet> sets, DateOnly from, DateOnly until)
    {
        var counts = sets
            .Where(s => s.Kind is SetKind.Working or SetKind.Drop && s.Date >= from && s.Date <= until)
            .Select(s => (s.Date, s.ExerciseId, s.Muscle))
            .Distinct()
            .GroupBy(s => s.Muscle)
            .ToDictionary(g => g.Key, g => g.Count());
        return new MuscleSummary(All
            .Select(m => new MuscleProgress(m, counts.GetValueOrDefault(m), WeekTarget(m)))
            .OrderByDescending(m => m.Count).ThenBy(m => (int)m.Muscle)
            .ToList());
    }
}

/// <summary>The recap's workouts ring: training days done (Done or made up) of those planned, vacation days apart.</summary>
public sealed record WeekRing(int Done, int Planned, int Vacation)
{
    /// <summary>Every training day of the week fell on a vacation.</summary>
    public bool AllVacation => Planned == 0 && Vacation > 0;
    public bool AllDone => Planned > 0 && Done >= Planned;
}

/// <summary>A day of the recap's strip: how the day went, and whether something was logged (a check-in or sets), which
/// makes it open the day preview. Rest, vacation and missed days with nothing logged don't open.</summary>
public sealed record RecapDay(DateOnly Date, WeekChipKind Kind, bool IsToday, bool HasWorkout, bool HasSets)
{
    public bool CanOpen => HasWorkout || HasSets;
}

/// <summary>The weekly recap's rules and wording (0.28.0). Weeks run Monday to Sunday (<see cref="PointsCalculator.MondayOf"/>).</summary>
public static class WeeklyRecap
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The ring from <see cref="StreakCalculator.Timeline"/> over the week: Done and Graced count as done,
    /// Frozen days are vacation and leave the plan.</summary>
    public static WeekRing Ring(IEnumerable<TrainingDayOutcome> timeline)
    {
        var days = timeline.ToList();
        return new WeekRing(
            days.Count(d => d.Outcome is DayOutcome.Done or DayOutcome.Graced),
            days.Count(d => d.Outcome != DayOutcome.Frozen),
            days.Count(d => d.Outcome == DayOutcome.Frozen));
    }

    /// <summary>The line next to the ring.</summary>
    /// <param name="isCurrent">The week is this week (so far).</param>
    /// <param name="todayToGo">Today is a training day not done yet.</param>
    /// <param name="isFirstWeek">The user started this week.</param>
    public static string Headline(WeekRing ring, bool isCurrent, bool todayToGo, bool isFirstWeek)
    {
        if (ring.AllVacation) return "On vacation all week";
        if (ring.Planned == 0) return "No training days this week";
        if (ring.AllDone) return "Every training day done";
        if (isCurrent)
        {
            if (isFirstWeek && ring.Done > 0) return "A strong start";
            if (todayToGo) return ring.Done == 0 ? "Today to go" : $"{ring.Done} done, today to go";
            return ring.Done == 0 ? "No workouts yet this week" : $"{ring.Done} of {ring.Planned} done so far";
        }
        return ring.Done == 0 ? "No workouts this week" : $"{ring.Done} of {ring.Planned} training days done";
    }

    /// <summary>"DONE", "SO FAR" (this week, not all done yet) or "VACATION", under the ring's number.</summary>
    public static string RingCaption(WeekRing ring, bool isCurrent) =>
        ring.AllVacation ? "VACATION" : isCurrent && !ring.AllDone ? "SO FAR" : "DONE";

    /// <summary>"4/4", or "0" for a vacation week.</summary>
    public static string RingText(WeekRing ring) => ring.AllVacation ? "0" : $"{ring.Done}/{ring.Planned}";

    /// <summary>"23 – 29 Nov 2026", "30 Nov – 6 Dec 2026", "28 Dec 2026 – 3 Jan 2027".</summary>
    public static string RangeText(DateOnly monday)
    {
        var sunday = monday.AddDays(6);
        var start = monday.Year != sunday.Year ? monday.ToString("d MMM yyyy", Inv)
                  : monday.Month != sunday.Month ? monday.ToString("d MMM", Inv)
                  : monday.Day.ToString(Inv);
        return $"{start} – {sunday.ToString("d MMM yyyy", Inv)}";
    }

    /// <summary>"23–29 NOV" or "30 NOV–6 DEC", for the Home card's kicker.</summary>
    public static string ShortRangeText(DateOnly monday)
    {
        var sunday = monday.AddDays(6);
        var start = monday.Month != sunday.Month ? monday.ToString("d MMM", Inv) : monday.Day.ToString(Inv);
        return $"{start}–{sunday.ToString("d MMM", Inv)}".ToUpperInvariant();
    }

    /// <summary>The line under the dates: "This week · so far", "Your first week · so far", "Last week",
    /// "Your first week", or null for an older week.</summary>
    public static string? WhenText(DateOnly monday, DateOnly today, DateOnly firstMonday)
    {
        var current = PointsCalculator.MondayOf(today);
        if (monday == current) return monday == firstMonday ? "Your first week · so far" : "This week · so far";
        if (monday == firstMonday) return "Your first week";
        return monday == current.AddDays(-7) ? "Last week" : null;
    }

    /// <summary>How much the streak grew over the week: the streak on its last day (today for this week) minus the streak
    /// the day before it started. 0 when it didn't grow (or broke).</summary>
    public static int StreakGain(int before, int end) => Math.Max(0, end - before);

    /// <summary>Volume from working and drop sets (warm-ups left out): kilograms lifted and the number of sets.</summary>
    public static (double Kg, int Sets) Volume(IEnumerable<SetEntry> sets)
    {
        var counted = sets.Where(s => s.Kind is SetKind.Working or SetKind.Drop).ToList();
        return (counted.Sum(s => s.Reps * s.WeightKg), counted.Count);
    }

    /// <summary>"26,680 kg lifted · 69 sets", or null with no sets.</summary>
    public static string? VolumeText(double kg, int sets, UnitSystem units = UnitSystem.Metric) =>
        sets == 0 ? null : $"{Units.LiftVolume(kg, units)} lifted · {Plural(sets, "set", "sets")}";

    /// <summary>Home's This week line (no kilograms): "3 of 4 workouts · 2 PRs so far", "On vacation", "No workouts
    /// planned this week".</summary>
    public static string HomeLine(WeekRing ring, int prs)
    {
        if (ring.AllVacation) return prs > 0 ? $"On vacation · {Plural(prs, "PR", "PRs")}" : "On vacation";
        var workouts = ring.Planned == 0 ? "No workouts planned" : $"{ring.Done} of {ring.Planned} workouts";
        return prs > 0 ? $"{workouts} · {Plural(prs, "PR", "PRs")} so far" : $"{workouts} so far";
    }

    /// <summary>"82.5 kg × 6", "BW × 60" for a set with no weight. Kilograms, like the workout screens.</summary>
    public static string SetText(double kg, int reps, UnitSystem units = UnitSystem.Metric) =>
        kg <= 0 ? $"BW × {reps}" : $"{Units.LiftText(kg, units)} × {reps}";

    public static string Plural(int n, string one, string many) => $"{n.ToString("N0", Inv)} {(n == 1 ? one : many)}";

    /// <summary>Home's "last week" card: on Monday and Tuesday, when the user had started by last week and hasn't closed
    /// last week's card (<paramref name="closedWeek"/> is the Monday of the week whose card was closed).</summary>
    public static bool ShowsLastWeekCard(DateOnly today, DateOnly firstMonday, DateOnly? closedWeek)
    {
        var lastMonday = PointsCalculator.MondayOf(today).AddDays(-7);
        return today.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Tuesday && firstMonday <= lastMonday && closedWeek != lastMonday;
    }

    /// <summary>The weeks the recap steps through: from the week of the first thing logged to this week. With nothing
    /// logged yet, this week alone.</summary>
    public static DateOnly FirstMonday(DateOnly? firstLogged, DateOnly today)
    {
        var current = PointsCalculator.MondayOf(today);
        return firstLogged is { } d && d <= today ? PointsCalculator.MondayOf(d) : current;
    }
}

/// <summary>The day preview's wording (0.28.0): what the day was called, and each exercise's line.</summary>
public static class RecapDayText
{
    /// <summary>"Legs · checked in", "Workout · 3 exercises you picked · checked in", "Cardio · checked in", or
    /// "Sets logged, not checked in".</summary>
    /// <param name="name">The name saved on the log (a split day's), null for a rest day's picks and cardio alone.</param>
    public static string Subtitle(bool checkedIn, string? name, int pickedExercises, bool cardioOnly)
    {
        if (!checkedIn) return "Sets logged, not checked in";
        if (cardioOnly) return "Cardio · checked in";
        if (!string.IsNullOrWhiteSpace(name)) return $"{name} · checked in";
        return pickedExercises > 0
            ? $"Workout · {WeeklyRecap.Plural(pickedExercises, "exercise", "exercises")} you picked · checked in"
            : "Workout · checked in";
    }

    /// <summary>"4 sets", "2 sets + 1 drop", "1 drop".</summary>
    public static string SetsText(int working, int drops) =>
        (working, drops) switch
        {
            (_, 0) => WeeklyRecap.Plural(working, "set", "sets"),
            (0, _) => WeeklyRecap.Plural(drops, "drop", "drops"),
            _ => $"{WeeklyRecap.Plural(working, "set", "sets")} + {WeeklyRecap.Plural(drops, "drop", "drops")}"
        };

    /// <summary>"Volume · 12 sets · 2 warm-ups not counted".</summary>
    public static string VolumeLine(int sets, int warmups) =>
        warmups > 0
            ? $"Volume · {WeeklyRecap.Plural(sets, "set", "sets")} · {WeeklyRecap.Plural(warmups, "warm-up", "warm-ups")} not counted"
            : $"Volume · {WeeklyRecap.Plural(sets, "set", "sets")}";
}
