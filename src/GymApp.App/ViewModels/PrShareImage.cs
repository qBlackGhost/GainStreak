using System;
using System.Globalization;
using System.Linq;
using GymApp.Core;

namespace GymApp.App.ViewModels;

/// <summary>
/// What a PR card says (0.28.0, docs/mockups/PHASE_28_pr_card.html option B): the exercise, the record before and the new
/// one, and the gain. 1080 × 1350, always dark, drawn by <see cref="Views.PrImageView"/> like the weekly recap's image.
/// Nothing personal on it, only the exercise and the sets; weights follow the unit setting.
/// </summary>
public sealed class PrShareImage
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The PR card for a record. <paramref name="previous"/> is the record it beat; null for a first PR.</summary>
    public static PrShareImage From(string exercise, DateOnly date, double weightKg, int reps,
        double? previousWeightKg, int? previousReps, DateOnly? previousDate, DateOnly today, UnitSystem units,
        int? left = null, int? right = null, int? previousLeft = null, int? previousRight = null)
        => new(exercise, date, weightKg, reps, previousWeightKg, previousReps, previousDate, today, units,
            left, right, previousLeft, previousRight);

    private PrShareImage(string exercise, DateOnly date, double weightKg, int reps,
        double? previousWeightKg, int? previousReps, DateOnly? previousDate, DateOnly today, UnitSystem units,
        int? left, int? right, int? previousLeft, int? previousRight)
    {
        ExerciseName = exercise;
        DateText = date.ToString("d MMMM yyyy", Inv);
        Unit = Units.WeightUnit(units);
        NowValue = Units.LiftNumber(weightKg, units);
        NowSub = $"× {PerHand.Reps(reps, left, right)} · {Short(date, today)}";
        HasBefore = previousWeightKg is not null && previousReps is not null && previousDate is not null;
        if (HasBefore)
        {
            BeforeValue = Units.LiftNumber(previousWeightKg!.Value, units);
            BeforeSub = $"× {PerHand.Reps(previousReps!.Value, previousLeft, previousRight)} · {Short(previousDate!.Value, today)}";
            // One side at a time: the gain is in both sides' total
            var oneSided = left is not null || previousLeft is not null;
            GainText = Gain(weightKg, oneSided ? PerHand.TotalReps(reps, left, right) : reps, previousWeightKg.Value,
                oneSided ? PerHand.TotalReps(previousReps.Value, previousLeft, previousRight) : previousReps.Value, units);
        }
        else GainText = "First record";
        FileName = $"GainStreak-pr-{Slug(exercise)}-{date.ToString("yyyy-MM-dd", Inv)}.png";
    }

    /// <summary>"+5 kg · +5.3%" when the weight went up, "+1 rep" when only the reps did, null otherwise (an edited record).</summary>
    public static string? Gain(double weightKg, int reps, double previousKg, int previousReps, UnitSystem units)
    {
        var up = weightKg - previousKg;
        if (up > 0.001)
        {
            var text = $"+{Units.LiftNumber(up, units)} {Units.WeightUnit(units)}";
            return previousKg > 0 ? $"{text} · +{Math.Round(up / previousKg * 100, 1).ToString("0.#", Inv)}%" : text;
        }
        return Math.Abs(up) <= 0.001 && reps > previousReps ? $"+{reps - previousReps} rep{(reps - previousReps == 1 ? "" : "s")}" : null;
    }

    private static string Short(DateOnly date, DateOnly today) => date == today ? "today" : date.ToString("d MMM", Inv);

    private static string Slug(string name)
    {
        var chars = name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        return string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
    }

    public string ExerciseName { get; }
    /// <summary>The day it was set: "6 December 2026".</summary>
    public string DateText { get; }
    public string Unit { get; }
    public string NowValue { get; }
    /// <summary>"× 5 · today".</summary>
    public string NowSub { get; }
    public bool HasBefore { get; }
    public string BeforeValue { get; } = "";
    public string BeforeSub { get; } = "";
    /// <summary>The line under the tiles: the gain, "First record" for a first PR, or null (an edited record).</summary>
    public string? GainText { get; }
    public string FileName { get; }
}
