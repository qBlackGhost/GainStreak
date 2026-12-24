using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>A row of the share image's "EXERCISES PER MUSCLE" list: a muscle (or "+ 4 more"), its count and its level.</summary>
public sealed record RecapShareMuscleRow(string Name, string Count, MuscleLevel Level);

/// <summary>How a day of the share image's strip looks: lime when done (or made up), blue for vacation, grey otherwise.</summary>
public enum RecapShareDayLook { Plain, Done, Vacation }

public sealed record RecapShareDay(string Letter, RecapShareDayLook Look);

/// <summary>A PR row of the share image: the exercise and the set.</summary>
public sealed record RecapSharePr(string Exercise, string Value);

/// <summary>
/// What the weekly recap's share image says (0.28.0, docs/mockups/PHASE_28_recap.html section 7): 1080 × 1350, always
/// dark, drawn by <see cref="Views.RecapImageView"/>. Users with the muscle map get the "with muscle map" version (map,
/// exercises per muscle, PRs); the others the plain one (big ring, streak, PRs, day strip). No badges, insights, points
/// or friends on it. This week reads "so far", the way the recap page does.
/// </summary>
public sealed class RecapShareImage
{
    /// <summary>Muscles listed by name; the rest are one "+ N more" row.</summary>
    public const int TopMuscles = 5;
    /// <summary>PRs listed; more read "+ N more PRs".</summary>
    public const int ShownPrs = 3;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static RecapShareImage From(RecapWeek week, bool withMap, bool imperial = false) => new(week, withMap, imperial);

    private RecapShareImage(RecapWeek week, bool withMap, bool imperial)
    {
        WithMap = withMap;
        IsSoFar = week.IsCurrent;
        Kicker = week.IsCurrent ? "WEEK · SO FAR" : "WEEK";
        RangeText = WeeklyRecap.RangeText(week.Monday);
        RingText = WeeklyRecap.RingText(week.Ring);
        RingCaption = week.Ring.AllVacation ? "VACATION" : week.IsCurrent && !week.Ring.AllDone ? "SO FAR" : "WORKOUTS";
        RingDone = week.Ring.Done;
        RingPlanned = week.Ring.Planned;
        Headline = week.Headline;
        HasStreak = week.Streak > 0;
        StreakText = week.Streak.ToString(Inv);
        PrCountText = week.Prs.Count.ToString(Inv);
        PrLabel = week.Prs.Count == 1 ? "new PR" : "new PRs";
        Muscles = week.Muscles;
        HasMuscles = !week.Muscles.IsEmpty;
        MuscleRows = MuscleRowsOf(week.Muscles);
        Days = week.Days.Select(d => new RecapShareDay(d.Date.ToString("ddd", Inv)[..1],
            d.Kind is WeekChipKind.Done or WeekChipKind.MadeUp || d.Kind == WeekChipKind.Rest && d.HasWorkout ? RecapShareDayLook.Done
            : d.Kind == WeekChipKind.Vacation ? RecapShareDayLook.Vacation
            : RecapShareDayLook.Plain)).ToList();
        var shown = week.Prs.Count > ShownPrs + 1 ? ShownPrs : week.Prs.Count;   // never "+ 1 more PRs": the fourth just shows
        Prs = week.Prs.Take(shown).Select(p => new RecapSharePr(p.ExerciseName, WeeklyRecap.SetText(p.WeightKg, p.Reps, imperial ? UnitSystem.Imperial : UnitSystem.Metric, p.Left, p.Right))).ToList();
        MorePrsText = week.Prs.Count > shown ? $"+ {week.Prs.Count - shown} more PRs" : null;
        Footer = withMap ? "Once a day · helper muscles count half · no warm-ups" : "Warm-ups not counted";
        FileName = $"GainStreak-week-{week.Monday.ToString("yyyy-MM-dd", Inv)}.png";
    }

    /// <summary>The trained muscles, most first (ties in the map's order); past <see cref="TopMuscles"/>, one "+ N more"
    /// row with the highest count left and its level.</summary>
    public static IReadOnlyList<RecapShareMuscleRow> MuscleRowsOf(MuscleSummary muscles)
    {
        var trained = muscles.Muscles.Where(m => m.Count > 0)
            .Select((m, i) => (m, i)).OrderByDescending(x => x.m.Count).ThenBy(x => x.i).Select(x => x.m).ToList();
        var top = trained.Count > TopMuscles + 1 ? TopMuscles : trained.Count;   // a sixth muscle shows instead of "+ 1 more"
        var rows = trained.Take(top).Select(m => new RecapShareMuscleRow(m.Muscle.ToString(), m.Count.ToString(Inv), m.Level)).ToList();
        if (trained.Count > top)
        {
            var next = trained[top];
            rows.Add(new RecapShareMuscleRow($"+ {trained.Count - top} more", next.Count.ToString(Inv), next.Level));
        }
        return rows;
    }

    /// <summary>The map version (the user has the muscle map) or the plain one.</summary>
    public bool WithMap { get; }
    /// <summary>This week, not over yet.</summary>
    public bool IsSoFar { get; }
    /// <summary>"WEEK", or "WEEK · SO FAR" for this week.</summary>
    public string Kicker { get; }
    public string RangeText { get; }
    public string RingText { get; }
    /// <summary>Under the plain version's ring number: "WORKOUTS", "SO FAR" (this week, not all done) or "VACATION".</summary>
    public string RingCaption { get; }
    public int RingDone { get; }
    public int RingPlanned { get; }
    public string Headline { get; }
    public bool HasStreak { get; }
    public string StreakText { get; }
    public string PrCountText { get; }
    public string PrLabel { get; }
    public MuscleSummary Muscles { get; }
    public bool HasMuscles { get; }
    public IReadOnlyList<RecapShareMuscleRow> MuscleRows { get; }
    public IReadOnlyList<RecapShareDay> Days { get; }
    public IReadOnlyList<RecapSharePr> Prs { get; }
    public string? MorePrsText { get; }
    public string Footer { get; }
    public string FileName { get; }
}
