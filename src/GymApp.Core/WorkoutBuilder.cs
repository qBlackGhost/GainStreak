using System;
using System.Collections.Generic;
using System.Linq;

namespace GymApp.Core;

/// <summary>A muscle group, for the Helper. Same names and order as the app's <c>MuscleGroup</c>, so the two cast.</summary>
public enum Muscle { Chest, Back, Shoulders, Biceps, Triceps, Forearms, Quads, Hamstrings, Glutes, Calves, Core }

/// <summary>The Helper's ready-made muscle choices (step 1).</summary>
public enum FocusPreset { FullBody, Upper, Lower, Push, Pull, Legs }

/// <summary>A built-in exercise the Helper can pick, with its facts from <see cref="ExerciseGuide"/>.</summary>
public record BuilderExercise(int Id, string Name, Muscle Muscle, bool Compound, ExerciseTier Tier, string Movement);

/// <summary>An exercise already in the day (Helper's suggestions). A custom exercise has no
/// <paramref name="Compound"/> or <paramref name="Movement"/>.</summary>
public record DayItem(int ExerciseId, Muscle Muscle, bool? Compound, string? Movement, int WorkingSets);

/// <summary>What the Helper builds for: a preset (Push, Upper...) or hand-picked muscles.</summary>
public sealed record BuilderFocus
{
    private BuilderFocus(FocusPreset? preset, IReadOnlyList<Muscle> muscles) { Preset = preset; Muscles = muscles; }

    public FocusPreset? Preset { get; }
    /// <summary>The muscles, in the order slots are shared out within big and small ones.</summary>
    public IReadOnlyList<Muscle> Muscles { get; }

    public static BuilderFocus Of(FocusPreset preset) => new(preset, WorkoutBuilder.MusclesOf(preset));

    /// <summary>Hand-picked muscles, in the app's usual order; null with none.</summary>
    public static BuilderFocus? OfMuscles(IEnumerable<Muscle> muscles)
    {
        var list = muscles.Distinct().Order().ToList();
        return list.Count == 0 ? null : new BuilderFocus(null, list);
    }

    /// <summary>"Pull", "Full body", "Calves", "Biceps & Triceps", "4 muscles".</summary>
    public string Name => Preset is { } p ? WorkoutBuilder.PresetName(p)
        : Muscles.Count <= 2 ? string.Join(" & ", Muscles) : $"{Muscles.Count} muscles";

    public bool Equals(BuilderFocus? other) => other is not null && Preset == other.Preset && Muscles.SequenceEqual(other.Muscles);
    public override int GetHashCode() => HashCode.Combine(Preset, Muscles.Count);
}

/// <summary>The Helper's step 3: a recommendation (each exercise gets <see cref="RepRanges.For"/>, so isolation stays at
/// 8–12 for strength) or, with no <paramref name="Goal"/>, an own range used as typed on every exercise.</summary>
public record BuilderReps(RepRecommendation? Goal, RepRange Range)
{
    public static BuilderReps Recommended { get; } = new(RepRanges.Recommended, RepRanges.Recommended.Reps);

    /// <summary>The range for one exercise (<paramref name="compound"/> null: the user's own, as named).</summary>
    public RepRange For(bool? compound) => Goal is { } g ? RepRanges.For(g, compound) : Range;
}

/// <summary>A built list: the exercises in workout order (compounds, isolation, core) and, when fewer fit than the time
/// asked for, a line saying so.</summary>
public record BuiltWorkout(IReadOnlyList<BuilderExercise> Exercises, int Target, string? ShortNote);

public record MuscleCount(Muscle Muscle, int Count)
{
    /// <summary>"Back 3".</summary>
    public string Text => $"{Muscle} {Count}";
}

/// <summary>One addition the Helper suggests for a day, with why.</summary>
public record Suggestion(BuilderExercise Exercise, string Reason);

/// <summary>The Helper on a day with exercises: each focus muscle's count and up to three additions. None: the day
/// looks complete.</summary>
public record DaySuggestions(IReadOnlyList<MuscleCount> Counts, IReadOnlyList<Suggestion> Items, int Exercises, int Sets, int Minutes)
{
    public bool IsComplete => Items.Count == 0;
}

/// <summary>
/// The Helper's rules (0.28.0, backlog 5d; section A of docs/mockups/PHASE_28_beginner_help.md). Pure: the same
/// candidates, choices and <see cref="Random"/> seed give the same list. Candidates are the built-ins; tier 3 is never
/// picked, custom exercises never are, and no two exercises of one <see cref="ExerciseInfo.Movement"/> go together.
/// Least recently done first (not in the last 7 days), staples before variations, then chance.
/// </summary>
public static class WorkoutBuilder
{
    public const int SetsPerExercise = 3;
    public const int FewestExercises = 3;
    public const int MostExercises = 8;
    /// <summary>"No limit": a full session, at most this many.</summary>
    public const int MostNoLimit = 10;
    public const int BigMuscleCap = 3, SmallMuscleCap = 2;
    public static readonly IReadOnlyList<int> TimeChoices = [30, 45, 60, 75];
    public const int DefaultMinutes = 45;
    /// <summary>Exercises done this recently go after the others.</summary>
    public const int RecentDays = 7;
    /// <summary>Suggestions stop at this many exercises in the day, or past <see cref="CompleteMinutes"/>.</summary>
    public const int CompleteExercises = 8;
    public const int CompleteMinutes = 75;
    public const int MostSuggestions = 3;
    /// <summary>A day's limit (DayExerciseService.MaxExercisesPerDay).</summary>
    public const int DayLimit = 20;

    private static readonly HashSet<Muscle> Big = [Muscle.Chest, Muscle.Back, Muscle.Quads, Muscle.Hamstrings, Muscle.Glutes];
    /// <summary>The rear shoulders: on a Pull day the shoulders get these only; on a Push day never.</summary>
    private static readonly HashSet<string> RearShoulder = ["face-pull", "rear-delt"];

    public static bool IsBig(Muscle muscle) => Big.Contains(muscle);

    public static IReadOnlyList<Muscle> MusclesOf(FocusPreset preset) => preset switch
    {
        FocusPreset.FullBody => [Muscle.Chest, Muscle.Back, Muscle.Quads, Muscle.Hamstrings, Muscle.Glutes, Muscle.Shoulders,
            Muscle.Biceps, Muscle.Triceps, Muscle.Core],
        FocusPreset.Upper => [Muscle.Chest, Muscle.Back, Muscle.Shoulders, Muscle.Biceps, Muscle.Triceps],
        FocusPreset.Lower => [Muscle.Quads, Muscle.Hamstrings, Muscle.Glutes, Muscle.Calves, Muscle.Core],
        FocusPreset.Push => [Muscle.Chest, Muscle.Shoulders, Muscle.Triceps],
        FocusPreset.Pull => [Muscle.Back, Muscle.Biceps, Muscle.Shoulders],
        FocusPreset.Legs => [Muscle.Quads, Muscle.Hamstrings, Muscle.Glutes, Muscle.Calves],
        _ => [],
    };

    public static string PresetName(FocusPreset preset) => preset switch
    {
        FocusPreset.FullBody => "Full body",
        _ => preset.ToString(),
    };

    /// <summary>The focus a day's name suggests ("Pull", "Upper A", "Chest & Back", "Arms"), or null.</summary>
    public static BuilderFocus? FocusFromName(string? dayName)
    {
        var words = new string((dayName ?? "").ToLowerInvariant().Select(c => char.IsLetter(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Has(string start) => words.Any(w => w.StartsWith(start, StringComparison.Ordinal));

        if (Has("full")) return BuilderFocus.Of(FocusPreset.FullBody);
        if (Has("upper")) return BuilderFocus.Of(FocusPreset.Upper);
        if (Has("lower")) return BuilderFocus.Of(FocusPreset.Lower);
        if (Has("push")) return BuilderFocus.Of(FocusPreset.Push);
        if (Has("pull")) return BuilderFocus.Of(FocusPreset.Pull);
        if (Has("leg")) return BuilderFocus.Of(FocusPreset.Legs);

        var muscles = new List<Muscle>();
        if (Has("chest") || Has("pec")) muscles.Add(Muscle.Chest);
        if (Has("back") || words.Contains("lats")) muscles.Add(Muscle.Back);
        if (Has("shoulder") || Has("delt")) muscles.Add(Muscle.Shoulders);
        if (Has("bicep")) muscles.Add(Muscle.Biceps);
        if (Has("tricep")) muscles.Add(Muscle.Triceps);
        if (words.Any(w => w.StartsWith("arm", StringComparison.Ordinal))) { muscles.Add(Muscle.Biceps); muscles.Add(Muscle.Triceps); }
        if (Has("forearm")) muscles.Add(Muscle.Forearms);
        if (Has("quad")) muscles.Add(Muscle.Quads);
        if (Has("hamstring")) muscles.Add(Muscle.Hamstrings);
        if (Has("glute")) muscles.Add(Muscle.Glutes);
        if (Has("calf") || Has("calves")) muscles.Add(Muscle.Calves);
        if (Has("core") || words.Contains("abs") || Has("abdominal")) muscles.Add(Muscle.Core);
        return BuilderFocus.OfMuscles(muscles);
    }

    /// <summary>How many exercises fit: time ÷ the user's minutes per set ÷ 3, from 3 to 8; null minutes ("No limit"):
    /// up to 3 per big muscle and 2 per small one, 10 in all.</summary>
    public static int TargetCount(BuilderFocus focus, int? minutes, double minutesPerSet)
    {
        if (minutes is { } m)
        {
            var sets = m / (minutesPerSet > 0 ? minutesPerSet : TimeLeftRules.DefaultMinutesPerSet);
            return Math.Clamp((int)Math.Floor(sets / SetsPerExercise + 1e-9), FewestExercises, MostExercises);
        }
        return Math.Min(MostNoLimit, focus.Muscles.Sum(x => Cap(focus, x, noLimit: true)));
    }

    /// <summary>About how long: sets × minutes per set, to the nearest 5 minutes (at least 5).</summary>
    public static int EstimateMinutes(int sets, double minutesPerSet) =>
        sets <= 0 ? 0 : Math.Max(5, (int)Math.Round(sets * minutesPerSet / 5, MidpointRounding.AwayFromZero) * 5);

    /// <summary>"≈ 45 min · 15 sets".</summary>
    public static string SummaryText(int exercises, double minutesPerSet)
    {
        var sets = exercises * SetsPerExercise;
        return $"≈ {EstimateMinutes(sets, minutesPerSet)} min · {sets} sets";
    }

    /// <summary>The candidates for one muscle of this focus: no tier 3; the rear shoulders only on a Pull day, never on a
    /// Push day; no shrugs on a Push day.</summary>
    public static bool Fits(BuilderExercise e, BuilderFocus focus, Muscle muscle) =>
        e.Muscle == muscle && e.Tier != ExerciseTier.Advanced
        && !(muscle == Muscle.Shoulders && focus.Preset == FocusPreset.Pull && !RearShoulder.Contains(e.Movement))
        && !(muscle == Muscle.Shoulders && focus.Preset == FocusPreset.Push && (RearShoulder.Contains(e.Movement) || e.Movement == "shrug"));

    /// <summary>
    /// Builds a list. Slots go round the muscles, big ones first, each big muscle's first pick a compound lift, until the
    /// target is reached or nothing fits; at most one core exercise unless Core is all that's picked.
    /// <paramref name="recent"/>: exercise ids done in the last 7 days.
    /// </summary>
    public static BuiltWorkout Build(IReadOnlyList<BuilderExercise> candidates, BuilderFocus focus, int? minutes,
        double minutesPerSet, IReadOnlySet<int> recent, Random random)
    {
        var target = TargetCount(focus, minutes, minutesPerSet);
        var ranked = Rank(candidates, recent, random);
        var order = focus.Muscles.OrderBy(m => m == Muscle.Core ? 2 : IsBig(m) ? 0 : 1).ToList();   // stable: focus order within
        var picked = new List<BuilderExercise>();
        var movements = new HashSet<string>();
        var counts = order.ToDictionary(m => m, _ => 0);

        var progress = true;
        while (picked.Count < target && progress)
        {
            progress = false;
            foreach (var muscle in order)
            {
                if (picked.Count >= target) break;
                if (counts[muscle] >= Cap(focus, muscle, minutes is null)) continue;
                var pool = ranked.Where(e => Fits(e, focus, muscle) && !movements.Contains(e.Movement)).ToList();
                var pick = counts[muscle] == 0 && IsBig(muscle) ? pool.FirstOrDefault(e => e.Compound) ?? pool.FirstOrDefault()
                    : pool.FirstOrDefault();
                if (pick is null) continue;
                picked.Add(pick);
                movements.Add(pick.Movement);
                counts[muscle]++;
                progress = true;
            }
        }

        var ordered = picked.Select((e, i) => (e, i))
            .OrderBy(x => x.e.Muscle == Muscle.Core ? 2 : x.e.Compound ? 0 : 1).ThenBy(x => x.i)
            .Select(x => x.e).ToList();
        string? note = null;
        if (minutes is { } m && ordered.Count < target)
            note = focus.Muscles.Count == 1
                ? $"Only {ordered.Count} exercises train {focus.Muscles[0]}, so this is shorter than {m} min. Add a muscle for more."
                : $"Only {ordered.Count} exercises fit these muscles, so this is shorter than {m} min. Add a muscle for more.";
        return new BuiltWorkout(ordered, target, note);
    }

    /// <summary>
    /// Suggestions for a day that has exercises: focus from the day's name, else the muscles already there. In order: a
    /// focus muscle with no exercise; a big focus muscle with no compound lift; the focus muscle with the fewest (under 2).
    /// None at 8 exercises or more, over 75 minutes, or at the day's limit; up to three, each counted as added before
    /// the next is chosen.
    /// </summary>
    public static DaySuggestions Suggest(IReadOnlyList<BuilderExercise> candidates, BuilderFocus? focus, IReadOnlyList<DayItem> day,
        double minutesPerSet, IReadOnlySet<int> recent, Random random)
    {
        focus ??= BuilderFocus.OfMuscles(day.Select(d => d.Muscle));
        var sets = day.Sum(d => d.WorkingSets);
        var minutes = EstimateMinutes(sets, minutesPerSet);
        if (focus is null) return new DaySuggestions([], [], day.Count, sets, minutes);

        var counts = focus.Muscles.Select(m => new MuscleCount(m, day.Count(d => d.Muscle == m))).ToList();
        var ranked = Rank(candidates, recent, random);
        var ids = day.Select(d => d.ExerciseId).ToHashSet();
        var movements = day.Where(d => d.Movement is not null).Select(d => d.Movement!).ToHashSet();
        var have = focus.Muscles.ToDictionary(m => m, m => day.Count(d => d.Muscle == m));
        var compounds = focus.Muscles.ToDictionary(m => m, m => day.Any(d => d.Muscle == m && d.Compound != false));
        var items = new List<Suggestion>();
        var count = day.Count;
        var plannedSets = sets;

        while (items.Count < MostSuggestions)
        {
            if (count >= CompleteExercises || count >= DayLimit || plannedSets * minutesPerSet > CompleteMinutes) break;
            BuilderExercise? First(Muscle m, bool compound) => ranked.FirstOrDefault(e =>
                Fits(e, focus, m) && !ids.Contains(e.Id) && !movements.Contains(e.Movement) && (!compound || e.Compound));

            Suggestion? next = null;
            foreach (var m in focus.Muscles.Where(m => have[m] == 0))
                if (First(m, false) is { } e) { next = new(e, MissingReason(focus, m)); break; }
            if (next is null)
                foreach (var m in focus.Muscles.Where(m => IsBig(m) && !compounds[m]))
                    if (First(m, true) is { } e) { next = new(e, $"No big {Lower(m)} lift yet"); break; }
            if (next is null)
                foreach (var m in focus.Muscles.Where(m => have[m] < 2).OrderBy(m => have[m]))   // stable: focus order on a tie
                    if (First(m, false) is { } e) { next = new(e, $"A second {Lower(m)} movement"); break; }
            if (next is null) break;

            items.Add(next);
            ids.Add(next.Exercise.Id);
            movements.Add(next.Exercise.Movement);
            have[next.Exercise.Muscle]++;
            if (next.Exercise.Compound) compounds[next.Exercise.Muscle] = true;
            count++;
            plannedSets += SetsPerExercise;
        }
        return new DaySuggestions(counts, items, day.Count, sets, minutes);
    }

    /// <summary>"Pull looks complete".</summary>
    public static string CompleteTitle(string dayName) => $"{dayName} looks complete";

    /// <summary>"6 exercises · 18 sets · ≈ 55 min. Nothing to add."</summary>
    public static string CompleteLine(DaySuggestions s) =>
        $"{(s.Exercises == 1 ? "1 exercise" : $"{s.Exercises} exercises")} · {s.Sets} sets · ≈ {s.Minutes} min. Nothing to add.";

    private static string MissingReason(BuilderFocus focus, Muscle m) =>
        m == Muscle.Shoulders && focus.Preset == FocusPreset.Pull ? "Nothing for the rear shoulders" : $"No {Lower(m)} exercise yet";

    private static string Lower(Muscle m) => m.ToString().ToLowerInvariant();

    private static int Cap(BuilderFocus focus, Muscle muscle, bool noLimit)
    {
        if (muscle == Muscle.Core && focus.Muscles.Count > 1) return 1;
        if (!noLimit) return int.MaxValue;
        return IsBig(muscle) ? BigMuscleCap : SmallMuscleCap;
    }

    // Shuffled once, then not done lately first, staples before variations: the shuffle settles ties
    private static List<BuilderExercise> Rank(IReadOnlyList<BuilderExercise> candidates, IReadOnlySet<int> recent, Random random)
    {
        var list = candidates.Where(e => e.Tier != ExerciseTier.Advanced).OrderBy(e => e.Id).ToList();
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list.OrderBy(e => recent.Contains(e.Id) ? 1 : 0).ThenBy(e => (int)e.Tier).ToList();
    }
}
