namespace GymApp.Core;

/// <summary>How long the user has been lifting, the split Helper's second question.</summary>
public enum LiftingTime { UnderSixMonths, SixMonthsOrMore }

/// <summary>The split Helper's last question, asked only when it changes the answer.</summary>
public enum SplitFocus { TwiceAWeek, OneMuscleADay, MoreRest }

/// <summary>A preset (by its seeded id, as in <see cref="SplitGuides"/>) at one of its days per week.</summary>
public record SplitPick(int PresetId, int Days);

/// <param name="OtherLabel">When the other option is the better one: "For more rest".</param>
public record SplitSuggestion(SplitPick Pick, IReadOnlyList<string> Reasons, SplitPick Other, string OtherLabel);

/// <summary>
/// The rules of the split Helper (0.29.0, docs/mockups/PHASE_29_split_helper.html): from days per week, time lifting and
/// focus to one of the built-in presets, with the reasons and one other option. The suggestion has exactly the days the
/// user picked, also for a new lifter (the owner's choice); only "One muscle a day" at 6 days and "More rest" give fewer.
/// </summary>
public static class SplitHelper
{
    public const int MinDays = 2, MaxDays = 6;

    private static readonly SplitPick FullBody2 = new(4, 2), FullBody3 = new(4, 3), UpperLower = new(2, 4),
        PplUpperLower = new(3, 5), Bro = new(5, 5), Ppl = new(1, 6);

    /// <summary>The focuses to choose from; empty when the question is skipped. No preset trains one muscle a day in 4 days.</summary>
    public static IReadOnlyList<SplitFocus> Focuses(int days, LiftingTime time) =>
        time == LiftingTime.UnderSixMonths || days < 4 ? []
        : days == 4 ? [SplitFocus.TwiceAWeek, SplitFocus.MoreRest]
        : [SplitFocus.TwiceAWeek, SplitFocus.OneMuscleADay, SplitFocus.MoreRest];

    /// <param name="focus">Ignored when <see cref="Focuses"/> doesn't offer it.</param>
    public static SplitSuggestion Suggest(int days, LiftingTime time, SplitFocus focus = SplitFocus.TwiceAWeek)
    {
        days = Math.Clamp(days, MinDays, MaxDays);
        var isNew = time == LiftingTime.UnderSixMonths;
        if (!Focuses(days, time).Contains(focus)) focus = SplitFocus.TwiceAWeek;

        return (days, focus) switch
        {
            (2, _) => new(FullBody2,
                ["Two sessions are enough to train every muscle twice.", "Two or three rest days between sessions."],
                FullBody3, "If you find a third day"),
            (3, _) => new(FullBody3,
                ["Every muscle is trained three times a week.",
                 isNew ? "You repeat the main lifts often, which helps you learn them." : "If you miss a session, no muscle is left out that week.",
                 "At least one rest day between sessions."],
                isNew ? FullBody2 : UpperLower, isNew ? "For busier weeks" : "If you find a fourth day"),
            (4, SplitFocus.MoreRest) => new(FullBody3,
                ["One day less, so you never train two days in a row.", "Every muscle is still trained three times a week."],
                UpperLower, "If you want all 4 days"),
            (4, _) => new(UpperLower,
                ["Fits the 4 days you have.", "Every muscle is trained twice a week.",
                 isNew ? "Only two different days to learn." : "Never more than two training days in a row."],
                FullBody3, isNew ? "If 4 days feel like a lot" : "For more rest"),
            (5, SplitFocus.OneMuscleADay) => new(Bro,
                ["Fits the 5 days you have.", "One muscle group gets the whole session.", "Each muscle then rests for about a week."],
                PplUpperLower, "To train each muscle twice"),
            (5, SplitFocus.MoreRest) => new(UpperLower,
                ["One day less, with three rest days a week.", "Every muscle is still trained twice a week."],
                PplUpperLower, "If you want all 5 days"),
            (5, _) => new(PplUpperLower,
                ["Fits the 5 days you have.", "Every muscle is trained about twice a week.", "A rest day after the first three sessions."],
                isNew ? UpperLower : Bro, isNew ? "If 5 days feel like a lot" : "For one muscle a day"),
            (_, SplitFocus.OneMuscleADay) => new(Bro,
                ["One muscle group gets the whole session.", "It takes 5 days, so you get two rest days."],
                Ppl, "If you want all 6 days"),
            (_, SplitFocus.MoreRest) => new(PplUpperLower,
                ["One day less, with two rest days a week.", "Every muscle is still trained about twice a week."],
                Ppl, "If you want all 6 days"),
            _ => new(Ppl,
                ["Fits the 6 days you have.", "Every muscle is trained twice a week.", "Three focused days that repeat."],
                isNew ? UpperLower : PplUpperLower, isNew ? "If 6 days feel like a lot" : "For one more rest day"),
        };
    }
}
