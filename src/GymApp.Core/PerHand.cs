using System;
using System.Linq;

namespace GymApp.Core;

/// <summary>
/// Exercises done one side at a time (0.28.0, backlog 2b): each set has one weight and left and right reps. The set
/// counts once, with its better side as its reps, so points, volume and "filled" need no changes. PRs compare the total of
/// both sides (0.29.0, <see cref="TotalReps"/>).
/// </summary>
public static class PerHand
{
    // Built-ins that start with "One side at a time" on; the user can switch any exercise
    private static readonly string[] OneSidedWords =
        ["one arm", "one-arm", "single arm", "single-arm", "one leg", "one-leg", "single leg", "single-leg", "bulgarian",
         "concentration"];

    private static readonly string[] OneSidedNames = ["preacher hammer curl", "step-up"];

    /// <summary>Whether the exercise starts as one side at a time, before the user switches it.</summary>
    public static bool IsOneSidedByDefault(string exerciseName)
    {
        var name = exerciseName.ToLowerInvariant();
        return OneSidedWords.Any(name.Contains) || OneSidedNames.Contains(name);
    }

    /// <summary>The reps that count for a set with both sides: the better side.</summary>
    public static int CountedReps(int left, int right) => Math.Max(left, right);

    /// <summary>"12/10" (left/right) for a set with both sides, else its reps.</summary>
    public static string Reps(int reps, int? left, int? right) =>
        left is { } l && right is { } r ? $"{l}/{r}" : reps.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>What PRs compare at the same weight: both sides added up. A set without sides counts its reps for each.</summary>
    public static int TotalReps(int reps, int? left, int? right) =>
        left is { } l && right is { } r ? l + r : reps * 2;

    /// <summary>"20 kg × 12", or "20 kg × 12/10" (left/right) for a set with both sides.</summary>
    public static string Set(string kg, int reps, int? left, int? right, string unit = "kg") =>
        $"{kg} {unit} × {Reps(reps, left, right)}";

    /// <summary><see cref="Set"/> for a screen reader, which would read "12/10" as a fraction.</summary>
    public static string Spoken(string kg, int reps, int? left, int? right, string unit = "kg") =>
        left is { } l && right is { } r ? $"{kg} {unit}, left {l}, right {r}" : $"{kg} {unit} × {reps}";
}
