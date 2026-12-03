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

    /// <summary>The step until the user picks one: 2 kg per dumbbell, 2.5 kg otherwise.</summary>
    public static double DefaultStepKg(int exerciseId, bool isBuiltIn, string exerciseName) =>
        ExerciseGuide.DefaultStepKg(ExerciseGuide.For(exerciseId, isBuiltIn)?.Equipment
            ?? (BarWeight.UsesDumbbells(exerciseName) ? ExerciseEquipment.Dumbbell : ExerciseEquipment.Barbell));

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

    /// <summary>"↑ Try 62.5 kg", "↓ Try an easier version", or with <paramref name="nextTime"/> "↑ Next time try 62.5 kg".</summary>
    public static string Text(WeightAdvice advice, bool perDumbbell, bool nextTime = false)
    {
        var what = advice.WeightKg is { } kg
            ? $"{NumberParsing.FormatKg(kg)} kg{(perDumbbell ? " per dumbbell" : "")}"
            : advice.Up ? "a harder version" : "an easier version";
        return $"{(advice.Up ? "↑" : "↓")} {(nextTime ? "Next time try" : "Try")} {what}";
    }
}
