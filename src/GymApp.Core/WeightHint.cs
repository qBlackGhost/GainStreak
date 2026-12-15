namespace GymApp.Core;

/// <summary>Go up or down for the next set. <paramref name="WeightKg"/> is the total to try; null when there is no
/// weight to suggest (nothing on, or nothing left to take off), so it is words only.</summary>
public record WeightAdvice(bool Up, double? WeightKg);

/// <summary>
/// The weight hint (0.28.0, backlog 5c): from the working set before, one step up when its reps reached the top of the
/// range, one step down when they fell below the bottom, nothing inside. Advice only: nothing is filled or saved by it.
/// </summary>
public static class WeightHint
{
    public static IReadOnlyList<double> Steps { get; } = [1, 2, 2.5, 5];

    /// <summary>The steps imperial users pick from, in lb (2, 5, 10), and what they are in kg as stored.</summary>
    public static IReadOnlyList<double> StepsLb { get; } = [2, 5, 10];
    public static IReadOnlyList<double> StepsLbAsKg { get; } = StepsLb.Select(l => Math.Round(Units.LbToKg(l), 2)).ToList();

    /// <summary>The steps to choose from in a unit, in kg as stored.</summary>
    public static IReadOnlyList<double> StepsFor(UnitSystem units) => units == UnitSystem.Metric ? Steps : StepsLbAsKg;

    /// <summary>A step stored in either unit's list is valid.</summary>
    public static bool IsValidStep(double kg) => Steps.Contains(kg) || StepsLbAsKg.Contains(kg);

    /// <summary>A stored step in the user's unit's list: 1 and 2 kg are 2 lb, 2.5 kg is 5 lb, 5 kg is 10 lb, and back
    /// (2 lb is 1 kg, 5 lb 2.5 kg, 10 lb 5 kg).</summary>
    public static double StepInUnit(double kg, UnitSystem units)
    {
        if (units == UnitSystem.Metric)
        {
            var i = StepsLbAsKg.ToList().IndexOf(kg);
            return i < 0 ? kg : new[] { 1, 2.5, 5 }[i];
        }
        if (StepsLbAsKg.Contains(kg)) return kg;
        return kg <= 2 ? StepsLbAsKg[0] : kg <= 2.5 ? StepsLbAsKg[1] : StepsLbAsKg[2];
    }

    /// <summary>The step until the user picks one: 2 kg per dumbbell, 2.5 kg otherwise.</summary>
    public static double DefaultStepKg(int exerciseId, bool isBuiltIn, string exerciseName, UnitSystem units = UnitSystem.Metric) =>
        StepInUnit(ExerciseGuide.DefaultStepKg(ExerciseGuide.For(exerciseId, isBuiltIn)?.Equipment
            ?? (BarWeight.UsesDumbbells(exerciseName) ? ExerciseEquipment.Dumbbell : ExerciseEquipment.Barbell)), units);

    /// <summary>
    /// The set the hint looks at: today's last working set, else (the first set of a workout) the first working set of
    /// the last time. Warm-ups and drops are ignored. Both lists in set order.
    /// </summary>
    public static SetEntry? BeforeNext(IEnumerable<SetEntry> today, IEnumerable<SetEntry> lastSession) =>
        today.LastOrDefault(s => s.Kind == SetKind.Working) ?? lastSession.FirstOrDefault(s => s.Kind == SetKind.Working);

    /// <summary>
    /// The set "Next time try" looks at: the one the next workout's first set will look at, so today's first working set,
    /// else the last time's.
    /// </summary>
    public static SetEntry? ForNextTime(IEnumerable<SetEntry> today, IEnumerable<SetEntry> lastSession) =>
        today.FirstOrDefault(s => s.Kind == SetKind.Working) ?? lastSession.FirstOrDefault(s => s.Kind == SetKind.Working);

    /// <summary>The advice after <paramref name="before"/>; null inside the range. One side at a time: up needs both sides
    /// at the top, down if either is below the bottom.</summary>
    public static WeightAdvice? After(SetEntry? before, RepRange range, double stepKg)
    {
        if (before is not { Kind: SetKind.Working }) return null;
        var reps = before.Left is { } l && before.Right is { } r ? Math.Min(l, r) : before.Reps;
        if (reps >= range.Max)
            return new(true, before.WeightKg > 0 ? Math.Round(before.WeightKg + stepKg, 2) : null);
        if (reps < range.Min)
        {
            var lighter = Math.Round(before.WeightKg - stepKg, 2);
            return new(false, lighter > 0 ? lighter : null);
        }
        return null;
    }

    /// <summary>False when the box already starts past the advice (an up hint at or below the box's weight, a down hint at
    /// or above it): the line would contradict the box. Words-only advice and an empty box always agree.</summary>
    public static bool AgreesWithBox(WeightAdvice? advice, double? boxKg) =>
        advice?.WeightKg is not { } kg || boxKg is not { } box || (advice.Up ? kg > box + 0.001 : kg < box - 0.001);

    /// <summary>"↑ Try 62.5 kg", "↓ Try an easier version", or with <paramref name="nextTime"/> "↑ Next time try 62.5 kg".</summary>
    public static string Text(WeightAdvice advice, bool perDumbbell, bool nextTime = false, UnitSystem units = UnitSystem.Metric)
    {
        var what = advice.WeightKg is { } kg
            ? $"{Units.LiftText(kg, units)}{(perDumbbell ? " per dumbbell" : "")}"
            : advice.Up ? "a harder version" : "an easier version";
        return $"{(advice.Up ? "↑" : "↓")} {(nextTime ? "Next time try" : "Try")} {what}";
    }
}
