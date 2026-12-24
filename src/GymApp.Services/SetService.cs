using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;
using CorePrAdjustment = GymApp.Core.PrAdjustment;
using DbPrAdjustment = GymApp.Data.Models.PrAdjustment;

namespace GymApp.Services;

/// <summary>One row on the exercise screen.</summary>
/// <summary>A set to save. One side at a time (0.28.0): give <paramref name="Left"/> and <paramref name="Right"/>; the
/// saved reps are then the better side, whatever <paramref name="Reps"/> says.</summary>
public record SetInput(SetKind Kind, int Reps, double WeightKg, int? Left = null, int? Right = null)
{
    /// <summary>The reps that count: the better side when both are given.</summary>
    public int CountedReps => Left is { } l && Right is { } r ? PerHand.CountedReps(l, r) : Reps;
}

/// <summary>How the weight is typed for a bar exercise (see BarWeight). Default: the total, no bar.</summary>
public record BarSetting(bool PerSide, double? BarKg)
{
    public static readonly BarSetting Total = new(false, null);
}

/// <summary>One exercise's rep settings (0.28.0, backlog 5c). <paramref name="Range"/> is its own range and
/// <paramref name="Off"/> "No rep range"; with neither it follows <paramref name="Default"/>, the profile's default as it
/// applies to this exercise (null: no default). <paramref name="StrengthKeptAtMass"/>: the default is strength, but this is
/// an isolation exercise. <paramref name="StepKg"/> null: the exercise's usual weight step.</summary>
public record RepSetting(RepRange? Range, double? StepKg, bool Off = false, RepRange? Default = null, bool StrengthKeptAtMass = false)
{
    public static readonly RepSetting None = new(null, null);

    /// <summary>The range the weight hint works with; null: no hint.</summary>
    public RepRange? InUse => Off ? null : Range ?? Default;
}

public record SetResult(bool Success, string? Error = null, string? Field = null);

/// <summary>Everything the PR logic needs for one exercise. Sets and Adjustments are the raw data, so the
/// view model can also recompute a PR from a subset (for the prompt while typing).</summary>
public record ExerciseHistory(IReadOnlyList<SetEntry> Sets, IReadOnlyList<CorePrAdjustment> Adjustments)
{
    /// <summary>The PR right now, with the full history of entries.</summary>
    public PrHistory Pr => PrCalculator.Compute(Sets, Adjustments);

    /// <summary>The PR as it stood before <paramref name="day"/> started (that day's sets and adjustments ignored).</summary>
    public PrHistory PrBefore(DateOnly day) =>
        PrCalculator.Compute(Sets.Where(s => s.Date < day), Adjustments.Where(a => a.Date < day));
}

/// <summary>A PR for the dashboard: the set that beat the previous best.</summary>
/// <summary>A PR for the dashboard. The Prev* fields are the record it beat (null for a first one), for the PR card's "before".</summary>
public record RecentPr(int ExerciseId, string ExerciseName, DateOnly Date, double WeightKg, int Reps,
    double? PrevWeightKg = null, int? PrevReps = null, DateOnly? PrevDate = null,
    int? Left = null, int? Right = null, int? PrevLeft = null, int? PrevRight = null);

/// <param name="workouts">Keeps today's workout log's completion in line with the saved sets (Phase 18). Absent in
/// tests that only check sets.</param>
public class SetService(IDbContextFactory<AppDbContext> dbFactory, WorkoutService? workouts = null)
{
    public const int MaxSetsPerExercisePerDay = 30;
    public const int MaxReps = 100;
    public const double MaxWeightKg = 1000;

    /// <summary>The user's unit for lifting weights (backlog 11), read once when a workout screen opens; metric if unknown.</summary>
    public UnitSystem UnitsFor(int userId)
    {
        using var db = dbFactory.CreateDbContext();
        return db.UserProfiles.Where(p => p.UserId == userId).Select(p => (UnitSystem?)p.Units).FirstOrDefault() ?? UnitSystem.Metric;
    }
    public const double MaxOneRepMaxKg = 2000;
    public const double MaxBarKg = 100;

    private static DateOnly Today() => AppClock.Today;

    /// <summary>The sets logged for this exercise on <paramref name="today"/> (default: the real today).</summary>
    public async Task<List<SetEntry>> GetDayAsync(int userId, int exerciseId, DateOnly? today = null)
    {
        var date = today ?? Today();
        await using var db = await dbFactory.CreateDbContextAsync();
        var rows = await db.SetLogs.AsNoTracking()
            .Where(s => s.UserId == userId && s.ExerciseId == exerciseId && s.Date == date)
            .OrderBy(s => s.SetNumber)
            .ToListAsync();
        return rows.Select(ToEntry).ToList();
    }

    /// <summary>
    /// Replaces today's sets for this exercise with the given rows (numbered 1..n in order). One call covers
    /// add, edit and remove; an empty list clears the day. All or nothing, and a rejected save keeps the old
    /// sets. Today only (no backdating); <paramref name="today"/> is for tests. Never touches the streak.
    /// </summary>
    public async Task<SetResult> SaveDayAsync(
        int userId, int exerciseId, IReadOnlyList<SetInput> sets, DateOnly? today = null)
    {
        var date = today ?? Today();
        var saved = await ReplaceDayAsync(userId, exerciseId, date, sets);
        if (saved.Success) await RefreshCompletionAsync(userId, date);
        return saved;
    }

    /// <summary>
    /// Fixing past sets (0.28.0, backlog 16): replaces the sets already logged on <paramref name="date"/> with the
    /// corrected rows. It only changes or removes sets: nothing can be added, and a day without sets stays so. PRs follow
    /// on their own (they are worked out from the sets). An earlier day's workout log is left alone, so its points and the
    /// streak don't move; today's completion follows the sets, as after any save.
    /// </summary>
    public async Task<SetResult> CorrectDayAsync(
        int userId, int exerciseId, DateOnly date, IReadOnlyList<SetInput> sets, DateOnly? today = null)
    {
        var day = today ?? Today();
        var logged = date > day ? [] : await GetDayAsync(userId, exerciseId, date);
        if (logged.Count == 0) return new(false, "There are no sets to fix on that day.");
        if (sets.Count > logged.Count) return new(false, "Sets can't be added here.");

        var saved = await ReplaceDayAsync(userId, exerciseId, date, sets);
        if (saved.Success && date == day) await RefreshCompletionAsync(userId, date);
        return saved;
    }

    // The sets are saved by now; a failed refresh only leaves the log's count for the next save
    private async Task RefreshCompletionAsync(int userId, DateOnly date)
    {
        if (workouts is null) return;
        try { await workouts.RefreshCompletionAsync(userId, date); }
        catch (Exception) { }
    }

    private async Task<SetResult> ReplaceDayAsync(int userId, int exerciseId, DateOnly date, IReadOnlyList<SetInput> sets)
    {
        if (sets.Count > MaxSetsPerExercisePerDay)
            return new(false, $"At most {MaxSetsPerExercisePerDay} sets per exercise per day.");
        foreach (var s in sets)
        {
            if (SidesError(s) is { } sideError) return new(false, sideError);
            if (ValidateSet(s.CountedReps, s.WeightKg) is ({ } error, _)) return new(false, error);
        }
        if (DropError(sets) is { } dropError) return new(false, dropError);

        await using var db = await dbFactory.CreateDbContextAsync();
        if (!await ExerciseAvailableAsync(db, userId, exerciseId)) return new(false, "Exercise not found.");

        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            await db.SetLogs
                .Where(s => s.UserId == userId && s.ExerciseId == exerciseId && s.Date == date)
                .ExecuteDeleteAsync();

            var number = 0;
            foreach (var s in sets)
                db.SetLogs.Add(new SetLog
                {
                    UserId = userId, ExerciseId = exerciseId, Date = date, SetNumber = ++number,
                    Kind = s.Kind, Reps = s.CountedReps, WeightKg = Math.Round(s.WeightKg, 2),
                    RepsLeft = s.Left is not null && s.Right is not null ? s.Left : null,
                    RepsRight = s.Left is not null && s.Right is not null ? s.Right : null
                });

            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateException)
        {
            return new(false, "Could not save your sets.");
        }
        return new(true);
    }

    /// <summary>One side at a time (0.28.0): both sides or neither, each 0 to <see cref="MaxReps"/> (one side can fail at
    /// 0); the better side is checked like any reps.</summary>
    internal static string? SidesError(SetInput s) => (s.Left, s.Right) switch
    {
        (null, null) => null,
        ({ } l, { } r) when l is >= 0 and <= MaxReps && r is >= 0 and <= MaxReps => null,
        (not null, not null) => $"Reps must be 0 to {MaxReps} on each side.",
        _ => "Enter the reps for both sides.",
    };

    /// <summary>A drop (0.28.0) must come right after a working set or another drop, at most
    /// <see cref="LiveWorkoutRules.MaxDropsPerSet"/> in a row.</summary>
    internal static string? DropError(IReadOnlyList<SetInput> sets)
    {
        var drops = 0;
        for (var i = 0; i < sets.Count; i++)
        {
            if (sets[i].Kind != SetKind.Drop) { drops = 0; continue; }
            if (i == 0 || sets[i - 1].Kind == SetKind.Warmup) return "A drop set must follow a working set.";
            if (++drops > LiveWorkoutRules.MaxDropsPerSet) return $"At most {LiveWorkoutRules.MaxDropsPerSet} drops after a set.";
        }
        return null;
    }

    /// <summary>All sets and PR adjustments for one exercise, for the PR display, the history list and the prompt.</summary>
    public async Task<ExerciseHistory> GetHistoryAsync(int userId, int exerciseId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var sets = await db.SetLogs.AsNoTracking()
            .Where(s => s.UserId == userId && s.ExerciseId == exerciseId)
            .ToListAsync();
        var adjustments = await db.PrAdjustments.AsNoTracking()
            .Where(a => a.UserId == userId && a.ExerciseId == exerciseId)
            .ToListAsync();

        return new ExerciseHistory(
            sets.Select(ToEntry).ToList(),
            adjustments.Select(a => new CorePrAdjustment(a.Date, a.WeightKg, a.Reps, a.OneRepMaxKg, a.RepsLeft, a.RepsRight)).ToList());
    }

    /// <summary>Sets from the most recent earlier session, for the "pre-fill from last time" button. With a
    /// <paramref name="splitDayId"/>, that split day's own last session wins (0.28.0), else any day's.</summary>
    public async Task<IReadOnlyList<SetEntry>> GetLastSessionAsync(int userId, int exerciseId, DateOnly? today = null,
        int? splitDayId = null)
    {
        var history = await GetHistoryAsync(userId, exerciseId);
        if (splitDayId is not { } dayId) return PrCalculator.LastSession(history.Sets, today ?? Today());
        await using var db = await dbFactory.CreateDbContextAsync();
        var sameDay = (await db.WorkoutLogs.AsNoTracking()
            .Where(w => w.UserId == userId && w.SplitDayId == dayId)
            .Select(w => w.Date)
            .ToListAsync()).ToHashSet();
        return PrCalculator.LastSession(history.Sets, today ?? Today(), sameDay);
    }

    /// <summary>
    /// The user's most recent PRs across all exercises, newest first, for the dashboard. Only real PRs count (a set
    /// that beat the earlier days' best, one per exercise per day), not the first day of an exercise or a manual
    /// correction. Ties on a date are ordered by exercise name.
    /// </summary>
    public async Task<IReadOnlyList<RecentPr>> GetRecentPrsAsync(int userId, int count = 3)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        // Just the columns the PR rule reads: this is every working set the user ever logged
        var sets = await db.SetLogs.Where(s => s.UserId == userId && s.Kind == SetKind.Working)
            .Select(s => new { s.ExerciseId, Entry = new SetEntry(s.Date, s.SetNumber, s.Kind, s.Reps, s.WeightKg, s.RepsLeft, s.RepsRight) })
            .ToListAsync();
        var adjustments = await db.PrAdjustments.AsNoTracking().Where(a => a.UserId == userId).ToListAsync();
        var ids = sets.Select(s => s.ExerciseId).Distinct().ToList();
        var names = await db.Exercises.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Name);
        var adjustmentsBy = adjustments.ToLookup(a => a.ExerciseId);

        return sets.GroupBy(s => s.ExerciseId)
            .SelectMany(g =>
            {
                var entries = PrCalculator.Compute(g.Select(s => s.Entry),
                    adjustmentsBy[g.Key].Select(a => new CorePrAdjustment(a.Date, a.WeightKg, a.Reps, a.OneRepMaxKg, a.RepsLeft, a.RepsRight))).Entries;
                return entries.Select((e, i) => (e, prev: i > 0 ? entries[i - 1] : null)).Where(x => x.e.Kind == PrEntryKind.Pr)
                    .Select(x => new RecentPr(g.Key, names.GetValueOrDefault(g.Key, "Exercise"), x.e.Date, x.e.WeightKg, x.e.Reps,
                        x.prev?.WeightKg, x.prev?.Reps, x.prev?.Date,
                        x.e.Left, x.e.Right, x.prev?.Left, x.prev?.Right));
            })
            .OrderByDescending(p => p.Date).ThenBy(p => p.ExerciseName)
            .Take(count)
            .ToList();
    }

    /// <summary>For the Home hint: sets were logged today, whatever the exercise.</summary>
    public async Task<bool> HasSetsTodayAsync(int userId, DateOnly? today = null)
    {
        var date = today ?? Today();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.SetLogs.AnyAsync(s => s.UserId == userId && s.Date == date);
    }

    /// <summary>
    /// Manually sets the current best ("modify the PR"). From today on it replaces the derived PR and later
    /// sets are compared against it. oneRepMaxKg null = estimate with Epley. One adjustment per exercise per
    /// day: setting it twice in a day updates the same row. One side at a time: give <paramref name="left"/> and
    /// <paramref name="right"/>; the reps are then the better side.
    /// </summary>
    public async Task<SetResult> SetPrAsync(
        int userId, int exerciseId, double weightKg, int reps, double? oneRepMaxKg = null, DateOnly? today = null,
        int? left = null, int? right = null)
    {
        var input = new SetInput(SetKind.Working, reps, weightKg, left, right);
        if (SidesError(input) is { } sides) return new(false, sides, FormField.Reps);
        reps = input.CountedReps;
        if (ValidateSet(reps, weightKg) is ({ } error, var field)) return new(false, error, field);
        if (oneRepMaxKg is { } rm && (!double.IsFinite(rm) || rm < weightKg || rm > MaxOneRepMaxKg))
            return new(false, $"The 1RM must be at least the weight and at most {MaxOneRepMaxKg:0} kg.", FormField.OneRepMax);

        var date = today ?? Today();
        weightKg = Math.Round(weightKg, 2);
        oneRepMaxKg = oneRepMaxKg is { } v ? Math.Round(v, 2) : null;

        await using var db = await dbFactory.CreateDbContextAsync();
        if (!await ExerciseAvailableAsync(db, userId, exerciseId)) return new(false, "Exercise not found.");

        var row = await db.PrAdjustments.FirstOrDefaultAsync(a =>
            a.UserId == userId && a.ExerciseId == exerciseId && a.Date == date);
        if (row is null)
            db.PrAdjustments.Add(new DbPrAdjustment
            {
                UserId = userId, ExerciseId = exerciseId, Date = date,
                WeightKg = weightKg, Reps = reps, OneRepMaxKg = oneRepMaxKg, RepsLeft = left, RepsRight = right
            });
        else
        {
            row.WeightKg = weightKg;
            row.Reps = reps;
            row.OneRepMaxKg = oneRepMaxKg;
            row.RepsLeft = left;
            row.RepsRight = right;
        }

        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return new(false, "Could not save the PR."); }
        return new(true);
    }

    /// <summary>Undoes a manual adjustment; the derived PR from the sets applies again.</summary>
    public async Task<bool> RemovePrAdjustmentAsync(int userId, int exerciseId, DateOnly date)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var deleted = await db.PrAdjustments
            .Where(a => a.UserId == userId && a.ExerciseId == exerciseId && a.Date == date)
            .ExecuteDeleteAsync();
        return deleted > 0;
    }

    /// <summary>How this user types the weight for this exercise; the total when never changed.</summary>
    public async Task<BarSetting> GetBarSettingAsync(int userId, int exerciseId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.ExerciseBarSettings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == userId && x.ExerciseId == exerciseId);
        return row is null ? BarSetting.Total : new BarSetting(row.PerSide, row.BarKg);
    }

    /// <summary>Remembers Total / Per side and the bar weight for this exercise. Only changes how the weight is
    /// typed; the logged sets keep their totals.</summary>
    public async Task<SetResult> SaveBarSettingAsync(int userId, int exerciseId, BarSetting setting)
    {
        if (setting.BarKg is { } bar && (!double.IsFinite(bar) || bar < 0 || bar > MaxBarKg))
            return new(false, $"The bar must be 0 to {MaxBarKg:0} kg.", FormField.Weight);

        await using var db = await dbFactory.CreateDbContextAsync();
        if (!await ExerciseAvailableAsync(db, userId, exerciseId)) return new(false, "Exercise not found.");

        var row = await db.ExerciseBarSettings.FirstOrDefaultAsync(x => x.UserId == userId && x.ExerciseId == exerciseId);
        if (row is null)
            db.ExerciseBarSettings.Add(row = new ExerciseBarSetting { UserId = userId, ExerciseId = exerciseId });
        row.PerSide = setting.PerSide;
        row.BarKg = setting.BarKg is { } kg ? Math.Round(kg, 2) : null;

        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return new(false, "Could not save the bar weight."); }
        return new(true);
    }

    /// <summary>The exercises (of <paramref name="exerciseIds"/>) this user does one side at a time (0.28.0): their own
    /// switch, else the exercise's default by name.</summary>
    public async Task<HashSet<int>> GetOneSidedAsync(int userId, IReadOnlyCollection<int> exerciseIds)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var names = await db.Exercises.AsNoTracking().Where(e => exerciseIds.Contains(e.Id))
            .Select(e => new { e.Id, e.Name }).ToListAsync();
        var chosen = await db.ExerciseBarSettings.AsNoTracking()
            .Where(x => x.UserId == userId && exerciseIds.Contains(x.ExerciseId) && x.OneSided != null)
            .ToDictionaryAsync(x => x.ExerciseId, x => x.OneSided!.Value);
        return names.Where(e => chosen.TryGetValue(e.Id, out var on) ? on : PerHand.IsOneSidedByDefault(e.Name))
            .Select(e => e.Id).ToHashSet();
    }

    public async Task<bool> IsOneSidedAsync(int userId, int exerciseId) =>
        (await GetOneSidedAsync(userId, [exerciseId])).Contains(exerciseId);

    /// <summary>"One side at a time" for this exercise, for this user only. The sets already logged keep their sides.</summary>
    public async Task<SetResult> SaveOneSidedAsync(int userId, int exerciseId, bool oneSided)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!await ExerciseAvailableAsync(db, userId, exerciseId)) return new(false, "Exercise not found.");
        var row = await db.ExerciseBarSettings.FirstOrDefaultAsync(x => x.UserId == userId && x.ExerciseId == exerciseId);
        if (row is null)
            db.ExerciseBarSettings.Add(row = new ExerciseBarSetting { UserId = userId, ExerciseId = exerciseId });
        row.OneSided = oneSided;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return new(false, "Could not save the setting."); }
        return new(true);
    }

    /// <summary>The rep settings (0.28.0, backlog 5c) of <paramref name="exerciseIds"/>: those this user changed and, with
    /// a default range, all of them; the others have <see cref="RepSetting.None"/>.</summary>
    public async Task<Dictionary<int, RepSetting>> GetRepSettingsAsync(int userId, IReadOnlyCollection<int> exerciseIds)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var rows = await db.ExerciseBarSettings.AsNoTracking()
            .Where(x => x.UserId == userId && exerciseIds.Contains(x.ExerciseId)
                        && (x.RepRangeMin != null || x.WeightStepKg != null || x.NoRepRange))
            .ToListAsync();
        var settings = rows.ToDictionary(x => x.ExerciseId, x => new RepSetting(
            x.RepRangeMin is { } min && x.RepRangeMax is { } max ? new RepRange(min, max) : null, x.WeightStepKg, x.NoRepRange));
        if (await DefaultRepRangeAsync(db, userId) is not { } usual) return settings;

        var exercises = await db.Exercises.AsNoTracking().Where(e => exerciseIds.Contains(e.Id))
            .Select(e => new { e.Id, e.OwnerUserId }).ToListAsync();
        foreach (var e in exercises)
        {
            var applied = RepRanges.FromDefault(usual, ExerciseGuide.For(e.Id, e.OwnerUserId is null)?.Compound);
            settings[e.Id] = settings.GetValueOrDefault(e.Id, RepSetting.None) with { Default = applied, StrengthKeptAtMass = applied != usual };
        }
        return settings;
    }

    /// <summary>The profile's default rep range; null when off.</summary>
    public async Task<RepRange?> GetDefaultRepRangeAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await DefaultRepRangeAsync(db, userId);
    }

    /// <summary>Sets the default rep range, or turns it off with null. The exercises' own settings stay.</summary>
    public async Task<SetResult> SaveDefaultRepRangeAsync(int userId, RepRange? range)
    {
        if (range is { } r && !RepRanges.IsValid(r.Min, r.Max)) return InvalidRange();
        await using var db = await dbFactory.CreateDbContextAsync();
        int? min = range?.Min, max = range?.Max;
        var changed = await db.Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.DefaultRepMin, min).SetProperty(x => x.DefaultRepMax, max));
        return changed == 1 ? new(true) : new(false, "Could not save the rep range.");
    }

    private static async Task<RepRange?> DefaultRepRangeAsync(AppDbContext db, int userId)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.DefaultRepMin, u.DefaultRepMax }).FirstOrDefaultAsync();
        return user is { DefaultRepMin: { } min, DefaultRepMax: { } max } && RepRanges.IsValid(min, max) ? new RepRange(min, max) : null;
    }

    private static SetResult InvalidRange() =>
        new(false, $"Reps go from {RepRanges.Lowest} to {RepRanges.Highest}, and From must be below To.", FormField.Reps);

    public async Task<RepSetting> GetRepSettingAsync(int userId, int exerciseId) =>
        (await GetRepSettingsAsync(userId, [exerciseId])).GetValueOrDefault(exerciseId, RepSetting.None);

    /// <summary>Sets or clears the exercise's rep range and weight step, for this user only.</summary>
    public async Task<SetResult> SaveRepSettingAsync(int userId, int exerciseId, RepSetting setting)
    {
        var own = setting.Off ? null : setting.Range;
        if (own is { } range && !RepRanges.IsValid(range.Min, range.Max)) return InvalidRange();
        if (setting.StepKg is { } step && !WeightHint.IsValidStep(step))
            return new(false, "Pick one of the weight steps.", FormField.Weight);

        await using var db = await dbFactory.CreateDbContextAsync();
        if (!await ExerciseAvailableAsync(db, userId, exerciseId)) return new(false, "Exercise not found.");
        var row = await db.ExerciseBarSettings.FirstOrDefaultAsync(x => x.UserId == userId && x.ExerciseId == exerciseId);
        if (row is null)
            db.ExerciseBarSettings.Add(row = new ExerciseBarSetting { UserId = userId, ExerciseId = exerciseId });
        row.RepRangeMin = own?.Min;
        row.RepRangeMax = own?.Max;
        row.NoRepRange = setting.Off;
        row.WeightStepKg = setting.StepKg;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return new(false, "Could not save the rep range."); }
        return new(true);
    }

    internal static SetEntry ToEntry(SetLog s) => new(s.Date, s.SetNumber, s.Kind, s.Reps, s.WeightKg, s.RepsLeft, s.RepsRight);

    private static Task<bool> ExerciseAvailableAsync(AppDbContext db, int userId, int exerciseId) =>
        db.Exercises.AnyAsync(e => e.Id == exerciseId && (e.OwnerUserId == null || e.OwnerUserId == userId));

    private static (string? Error, string? Field) ValidateSet(int reps, double weightKg)
    {
        if (reps < 1 || reps > MaxReps) return ($"Reps must be 1 to {MaxReps}.", FormField.Reps);
        if (!double.IsFinite(weightKg) || weightKg < 0 || weightKg > MaxWeightKg)
            return ($"Weight must be 0 to {MaxWeightKg:0} kg.", FormField.Weight);
        return (null, null);
    }
}