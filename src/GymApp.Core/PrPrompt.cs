using System.Globalization;

namespace GymApp.Core;

public enum PrStatus { Info, Below, Tie, NewPr }

public record PrPrompt(string Text, PrStatus Status);

/// <summary>One row of today's draft on the exercise screen. Null = not typed yet (or not a number).</summary>
public record DraftSet(SetKind Kind, double? WeightKg, int? Reps, int? Left = null, int? Right = null);

public static class PrPrompts
{
    /// <param name="pr">The current best (PrHistory.Current), or null if there is none yet.</param>
    /// <param name="weightKg">What is typed in the weight field so far, null if empty.</param>
    /// <param name="reps">What is typed in the reps field so far, null if empty.</param>
    public static PrPrompt For(PrEntry? pr, double? weightKg, int? reps = null, UnitSystem units = UnitSystem.Metric)
    {
        string Kg(double kg) => Units.LiftText(kg, units);
        if (pr is null)
            return new("No PR yet. Your first working set sets it.", PrStatus.Info);

        var label = $"PR: {Kg(pr.WeightKg)} × {pr.Reps}";
        if (weightKg is not { } w)
            return new(label, PrStatus.Info);

        if (w > pr.WeightKg)
            return new($"{label}. {Kg(w)} is heavier, so any reps is a new PR.", PrStatus.NewPr);

        if (w < pr.WeightKg)
            return new($"{label}. Go above {Kg(pr.WeightKg)} to beat it.", PrStatus.Below);

        // same weight: reps decide
        if (reps is not { } r)
            return new($"{label}. Do {pr.Reps + 1}+ reps at {Kg(w)} for a new PR.", PrStatus.Info);
        if (r > pr.Reps)
            return new($"{label}. New PR!", PrStatus.NewPr);
        if (r == pr.Reps)
            return new($"{label}. That ties your PR, one more rep beats it.", PrStatus.Tie);
        return new($"{label}. {pr.Reps + 1 - r} more rep(s) to beat it.", PrStatus.Below);
    }

    /// <summary>
    /// The row of today's draft that will count as today's PR, or null: the best typed working row (the first of
    /// equals), if it beats <see cref="PrCalculator.RecordBefore"/>. Sets already saved today are ignored, because the
    /// draft replaces them when saved.
    /// </summary>
    public static int? NewPrRow(
        IReadOnlyList<DraftSet> rows, IEnumerable<SetEntry> savedSets, IEnumerable<PrAdjustment> adjustments, DateOnly today)
    {
        var best = rows.Select((r, i) => (Row: r, Index: i))
            .Where(x => x.Row.Kind == SetKind.Working && x.Row.WeightKg is not null && x.Row.Reps is > 0)
            .OrderByDescending(x => x.Row.WeightKg).ThenByDescending(x => PerHand.TotalReps(x.Row.Reps!.Value, x.Row.Left, x.Row.Right)).ThenBy(x => x.Index)
            .FirstOrDefault();
        if (best.Row is null) return null;
        return PrCalculator.RecordBefore(savedSets, adjustments, today) is { } before
               && PrCalculator.Beats(best.Row.WeightKg!.Value, best.Row.Reps!.Value, before, best.Row.Left, best.Row.Right)
            ? best.Index
            : null;
    }

}