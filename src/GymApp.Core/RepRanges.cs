namespace GymApp.Core;

/// <summary>A rep range, both ends included.</summary>
public readonly record struct RepRange(int Min, int Max)
{
    /// <summary>"8–12".</summary>
    public string Text => $"{Min}–{Max}";
}

public enum RepGoal { Mass, Strength, Endurance }

/// <summary>One of the named ranges. <paramref name="Reps"/> is what compound lifts get.</summary>
public record RepRecommendation(RepGoal Goal, string Name, string Line, RepRange Reps);

/// <summary>
/// Rep ranges (0.28.0, backlog 5c): three named ranges, or the user's own From and To. Used by the profile's default,
/// the exercise page's sheet and the Helper.
/// </summary>
public static class RepRanges
{
    public const int Lowest = 1;
    public const int Highest = 50;
    public const string Custom = "Your own range";

    /// <summary>In the order shown; the first (<see cref="Recommended"/>) is where a picker with no range starts.</summary>
    public static IReadOnlyList<RepRecommendation> All { get; } =
    [
        new(RepGoal.Mass, "Increase mass", "Medium weight", new(8, 12)),
        new(RepGoal.Strength, "Increase strength", "Heavy weight", new(4, 6)),
        new(RepGoal.Endurance, "Increase endurance", "Light weight", new(15, 20)),
    ];

    public static RepRecommendation Recommended => All[0];

    /// <summary>The line under "Increase strength" on an isolation exercise.</summary>
    public const string StrengthIsolationLine = "Only big lifts go heavy";

    /// <summary>What a recommendation means for one exercise: only compound lifts go heavy, so strength keeps an isolation
    /// exercise at the mass range. <paramref name="compound"/> null (the user's own exercise): as named.</summary>
    public static RepRange For(RepRecommendation goal, bool? compound) =>
        goal.Goal == RepGoal.Strength && compound == false ? Recommended.Reps : goal.Reps;

    /// <summary>What the profile's default range means for one exercise: a default that reads as strength keeps an
    /// isolation exercise at the mass range, as picking strength on it would.</summary>
    public static RepRange FromDefault(RepRange range, bool? compound) => Match(range, compound: true) is { } g ? For(g, compound) : range;

    public static bool IsValid(int min, int max) => min >= Lowest && max <= Highest && min < max;

    /// <summary>The recommendation a range reads as on this exercise (the first that matches), or null for an own
    /// range.</summary>
    public static RepRecommendation? Match(RepRange range, bool? compound) => All.FirstOrDefault(g => For(g, compound) == range);

    public static string Name(RepRange range, bool? compound) => Match(range, compound)?.Name ?? Custom;
}
