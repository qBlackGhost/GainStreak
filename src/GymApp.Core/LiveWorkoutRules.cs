namespace GymApp.Core;

/// <summary>One exercise of a live workout's day, in plan order: its planned sets and the sets logged for it today.</summary>
public record LiveExercise(int ExerciseId, int WarmupSets, int WorkingSets, IReadOnlyList<SetEntry> TodaySets)
{
    public CheckInExercise ToRuleInput() => new(ExerciseId, WorkingSets, TodaySets);

    public bool IsFilled => CheckInRule.IsFilled(ToRuleInput());

    /// <summary>The planned working sets; at least one, like <see cref="CheckInRule.IsFilled"/>.</summary>
    public int PlannedWorking => Math.Max(1, WorkingSets);

    public int LoggedWarmups => TodaySets.Count(s => s.Kind == SetKind.Warmup);
    public int LoggedWorking => TodaySets.Count(s => s.Kind == SetKind.Working);

    /// <inheritdoc cref="LiveWorkoutRules.DropsAfterLastWorking"/>
    public int? DropsAfterLastWorking => LiveWorkoutRules.DropsAfterLastWorking(TodaySets);

    /// <inheritdoc cref="LiveWorkoutRules.CanAddDrop"/>
    public bool CanAddDrop => LiveWorkoutRules.CanAddDrop(TodaySets);
}

/// <summary>The set to log next on the card: its kind and its 1-based number within that kind.</summary>
public record LiveSet(SetKind Kind, int Number);

/// <summary>How a live workout ended: <see cref="Full"/> with 70% or more of the exercises filled,
/// <see cref="Half"/> with 50% to 69% (both already logged), <see cref="NotCounted"/> below half.</summary>
public enum LiveOutcome { NotCounted, Half, Full }

/// <summary>Phase 18's live workout: which exercise and set the card shows, and when a session stops by itself.</summary>
public static class LiveWorkoutRules
{
    /// <summary>Drops after one working set (0.28.0).</summary>
    public const int MaxDropsPerSet = 3;

    /// <summary>The card's hints ("Tap an exercise to do it now.", "Tap a logged set to change it.") show during the
    /// user's first 3 workouts only (0.29.0, L1).</summary>
    public const int HintWorkouts = 3;

    /// <summary>The hints show while this is one of the user's first <see cref="HintWorkouts"/> workouts;
    /// <paramref name="workoutNumber"/> counts this one (1 for the first).</summary>
    public static bool ShowHints(int workoutNumber) => workoutNumber <= HintWorkouts;

    /// <summary>The drops logged after the day's last working set (0.28.0), when nothing else came after them: the
    /// chain a new drop would add to. Null when the day's last set isn't a working set or a drop.</summary>
    public static int? DropsAfterLastWorking(IEnumerable<SetEntry> todaySets)
    {
        var rest = todaySets.Where(s => s.Kind != SetKind.Warmup).OrderBy(s => s.SetNumber).ToList();
        var drops = 0;
        for (var i = rest.Count - 1; i >= 0 && rest[i].Kind == SetKind.Drop; i--) drops++;
        return drops == rest.Count ? null : drops;
    }

    /// <summary>A drop can follow the day's last working set (or its drops), up to <see cref="MaxDropsPerSet"/>.</summary>
    public static bool CanAddDrop(IEnumerable<SetEntry> todaySets) => DropsAfterLastWorking(todaySets) is < MaxDropsPerSet;

    /// <summary>A drop's suggested weight: about 20% lighter than the set before it, to the nearest 2.5 kg, always lighter
    /// than that set and never below 0.</summary>
    public static double DropWeight(double previousKg, UnitSystem units = UnitSystem.Metric)
    {
        if (previousKg <= 0) return 0;
        if (units == UnitSystem.Imperial)
        {
            // The nearest 5 lb, always lighter than the set before
            var lb = Units.KgToLb(previousKg);
            var dropLb = Math.Round(lb * 0.8 / 5, MidpointRounding.AwayFromZero) * 5;
            if (dropLb >= Math.Round(lb, 1)) dropLb = Math.Max(0, Math.Round(lb, 1) - 5);
            return Math.Round(Units.LbToKg(dropLb), 2);
        }
        var w = Math.Round(previousKg * 0.8 / 2.5, MidpointRounding.AwayFromZero) * 2.5;
        return w < previousKg ? w : Math.Max(0, previousKg - 2.5);
    }

    /// <summary>A session stops this long after it started.</summary>
    public static readonly TimeSpan MaxLength = TimeSpan.FromHours(4);

    /// <summary>Away from the app this long with a set logged: "Continue your workout?" (the notification, and the popup
    /// on coming back).</summary>
    public static readonly TimeSpan NudgeAfter = TimeSpan.FromMinutes(12);

    /// <summary>The next set of <paramref name="exercise"/>: warm-ups first, then working sets. Null once the exercise
    /// is filled, even when a planned warm-up was left out (sets from the Day screen).</summary>
    public static LiveSet? NextSet(LiveExercise exercise)
    {
        if (exercise.IsFilled) return null;
        if (exercise.LoggedWarmups < exercise.WarmupSets) return new LiveSet(SetKind.Warmup, exercise.LoggedWarmups + 1);
        return new LiveSet(SetKind.Working, exercise.LoggedWorking + 1);
    }

    /// <summary>
    /// The exercise on the card: the one the user picked (<paramref name="currentExerciseId"/>, even a filled one,
    /// to change its sets), else the first in plan order that isn't filled or skipped, then the skipped ones in the
    /// order they were skipped. Null when every exercise is filled.
    /// </summary>
    public static LiveExercise? Current(IReadOnlyList<LiveExercise> plan, int? currentExerciseId,
        IReadOnlyList<int> skippedExerciseIds)
    {
        if (currentExerciseId is { } picked && plan.FirstOrDefault(e => e.ExerciseId == picked) is { } chosen) return chosen;
        return plan.FirstOrDefault(e => !e.IsFilled && !skippedExerciseIds.Contains(e.ExerciseId))
               ?? skippedExerciseIds.Select(id => plan.FirstOrDefault(e => e.ExerciseId == id))
                   .FirstOrDefault(e => e is { IsFilled: false })
               ?? plan.FirstOrDefault(e => !e.IsFilled);
    }

    /// <summary>The exercises in the order the card works through them: the plan's order with skipped ones moved to
    /// the end, in the order they were skipped.</summary>
    public static IReadOnlyList<LiveExercise> Order(IReadOnlyList<LiveExercise> plan, IReadOnlyList<int> skippedExerciseIds)
    {
        var skipped = skippedExerciseIds.Select(id => plan.FirstOrDefault(e => e.ExerciseId == id)).OfType<LiveExercise>().ToList();
        return plan.Where(e => !skipped.Contains(e)).Concat(skipped).ToList();
    }

    /// <summary>A session must stop 4 hours after it started. Midnight no longer stops it (0.28.0): a late workout
    /// belongs to the day it started and may run past 00:00. <paramref name="date"/> is kept for the callers.</summary>
    public static bool MustStop(DateTime startedAt, DateOnly date, DateTime now) => StopAt(startedAt, date) <= now;

    /// <summary>When a session stops by itself: 4 hours after it started.</summary>
    public static DateTime StopAt(DateTime startedAt, DateOnly date) => startedAt + MaxLength;

    /// <summary>
    /// Sets done out of the planned ones, for the Live Activity (0.20.0; warm-ups count since 0.28.0): each exercise
    /// counts its planned working sets and planned warm-ups, a set counted the way <see cref="CheckInRule.IsFilled"/>
    /// does (a rep or more). A warm-up logged beyond the plan counts too, in both numbers. Extra working sets and drops
    /// don't, and an exercise that is filled counts its whole plan, even when a planned warm-up was left out.
    /// </summary>
    public static (int Done, int Planned) SetProgress(IReadOnlyList<LiveExercise> plan)
    {
        var done = 0;
        var planned = 0;
        foreach (var e in plan)
        {
            var warmups = Math.Max(e.WarmupSets, e.TodaySets.Count(s => s.Kind == SetKind.Warmup && s.Reps >= 1));
            var total = warmups + e.PlannedWorking;
            planned += total;
            done += e.IsFilled
                ? total
                : Math.Min(e.TodaySets.Count(s => s.Kind == SetKind.Warmup && s.Reps >= 1), warmups)
                  + Math.Min(e.TodaySets.Count(s => s.Kind == SetKind.Working && s.Reps >= 1), e.PlannedWorking);
        }
        return (done, planned);
    }

    /// <summary>The whole percent of <paramref name="done"/> out of <paramref name="planned"/>, rounded down, so 100 means
    /// every set is done.</summary>
    public static int Percent(int done, int planned) => planned <= 0 ? 0 : Math.Clamp(done * 100 / planned, 0, 100);

    public static LiveOutcome Outcome(int filled, int total) =>
        total == 0 || filled < CheckInRule.RequiredFor(total) ? LiveOutcome.NotCounted
        : filled >= CheckInRule.RequiredForFull(total) ? LiveOutcome.Full
        : LiveOutcome.Half;

    /// <summary>"12,7" → [12, 7]; anything that isn't a number is dropped.</summary>
    public static IReadOnlyList<int> ParseIds(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => int.TryParse(p, out var id) ? id : (int?)null).OfType<int>().Distinct().ToList();

    public static string FormatIds(IEnumerable<int> ids) => string.Join(",", ids.Distinct());

    /// <summary>Quick swap (0.28.0): "5:9,7:12" as planned exercise → its replacement for the session.</summary>
    public static IReadOnlyDictionary<int, int> ParseSwaps(string? text)
    {
        var swaps = new Dictionary<int, int>();
        foreach (var pair in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (pair.Split(':') is [var a, var b] && int.TryParse(a, out var planned) && int.TryParse(b, out var replacement)
                && planned != replacement)
                swaps[planned] = replacement;
        return swaps;
    }

    public static string FormatSwaps(IReadOnlyDictionary<int, int> swaps) =>
        string.Join(",", swaps.Where(p => p.Key != p.Value).Select(p => $"{p.Key}:{p.Value}"));

    /// <summary>0.29.0: "9:1:4,12:0:3" as exercise → (warm-up, working) sets chosen for an exercise added or swapped in.</summary>
    public static IReadOnlyDictionary<int, (int Warmup, int Working)> ParseSetup(string? text)
    {
        var setup = new Dictionary<int, (int, int)>();
        foreach (var part in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (part.Split(':') is [var a, var b, var c] && int.TryParse(a, out var id) && int.TryParse(b, out var warm)
                && int.TryParse(c, out var work) && warm >= 0 && work >= 1)
                setup[id] = (warm, work);
        return setup;
    }

    public static string FormatSetup(IReadOnlyDictionary<int, (int Warmup, int Working)> setup) =>
        string.Join(",", setup.Select(p => $"{p.Key}:{p.Value.Warmup}:{p.Value.Working}"));
}
