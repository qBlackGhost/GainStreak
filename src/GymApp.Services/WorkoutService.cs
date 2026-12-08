using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Services;

/// <summary>What Home shows for today. Title is empty when the user has no split. The exercise counts are today's
/// log's (Phase 18), null without a log or for a log from before 0.18.0.</summary>
public record TodayInfo(DateOnly Date, bool HasSplit, bool IsTraining, string Title, bool Logged,
    int? FilledExercises = null, int? TotalExercises = null, bool? Verified = null);

public record LogResult(bool Success, string? Error = null, StreakResult? Streak = null, PointsSync? Points = null);

/// <summary>A split day that can be checked in.</summary>
public record CheckInDay(int SplitDayId, string Name);

/// <summary>One exercise in the rest day's picker (0.18.1): its muscle group ("Custom" for the user's own), and the top
/// working set of the last time it was done (null if never), for the Recent list.</summary>
public record PickableExercise(int ExerciseId, string Name, string Group, DateOnly? LastDate, string? LastText);

/// <summary>One exercise in the check-in popup, with the sets already logged for it today and the sets of the most
/// recent earlier session (empty when there is none).</summary>
/// <see cref="InsteadOfId"/> and <see cref="InsteadOf"/>: the planned exercise it replaces for today's live workout (quick
/// swap, 0.28.0), or null. <see cref="IsAdded"/>: added to today's live workout only (0.28.0, backlog 2e).
public record CheckInExerciseInfo(int ExerciseId, string Name, int WarmupSets, int WorkingSets, IReadOnlyList<SetEntry> TodaySets,
    IReadOnlyList<SetEntry> LastSession, int? InsteadOfId = null, string? InsteadOf = null, bool IsAdded = false,
    PrEntry? RecordBefore = null, bool IsBuiltIn = false, PrEntry? DayRecord = null)
{
    /// <summary>Today's session beats the record. <see cref="RecordBefore"/> and <see cref="IsBuiltIn"/> (not one of
    /// the user's own exercises, so it has a "How to do it" sheet) are filled for the live workout only.</summary>
    public bool IsPr => PrCalculator.IsSessionPr(TodaySets, RecordBefore);

    /// <summary>The PR line of the live card (0.28.0, backlog 17): the best working set of this exercise on this split day,
    /// before today, or the all-time record (<see cref="RecordBefore"/>) when this day never did it or there is no day.
    /// Today's sets raise it as they are logged.</summary>
    public PrEntry? PrNow
    {
        get
        {
            var best = DayRecord ?? RecordBefore;
            foreach (var s in TodaySets.Where(x => x.Kind == SetKind.Working))
                if (best is null || PrCalculator.Beats(s.WeightKg, s.Reps, best))
                    best = new PrEntry(s.Date, s.WeightKg, s.Reps, 0, PrEntryKind.Pr);
            return best;
        }
    }
}

/// <summary>
/// What the check-in popup shows. <see cref="PlannedDay"/> is null on a rest day or with no split; then
/// <see cref="PickableDays"/> lists the split's days that have exercises. <see cref="Day"/> is the day the
/// <see cref="Exercises"/> and <see cref="Status"/> are for (null when there's nothing to check in).
/// </summary>
public record CheckInInfo(DateOnly Date, bool HasSplit, bool Logged, CheckInDay? PlannedDay,
    IReadOnlyList<CheckInDay> PickableDays, CheckInDay? Day, IReadOnlyList<CheckInExerciseInfo> Exercises, CheckInStatus Status);

/// <summary>One exercise of the dashboard's "Today's workout" card. <see cref="LastTopSet"/> is the heaviest working
/// set of the last session before today (most reps on a tie), or null with no earlier session.</summary>
public record TodayExercise(string Name, int WarmupSets, int WorkingSets, SetEntry? LastTopSet);

/// <summary>The dashboard's "Today's workout": the planned day (the same plan as the check-in, so it follows shifts
/// and make-up chains) and its exercises in order. <see cref="DayName"/> is null on a rest day or with no split.</summary>
public record TodayWorkoutInfo(DateOnly Date, bool HasSplit, string? DayName, IReadOnlyList<TodayExercise> Exercises);

public class WorkoutService(IDbContextFactory<AppDbContext> dbFactory, StreakService streaks, PointsService points,
    ISocialSyncHooks? sync = null)
{
    private record Plan(int SplitId, TodayWorkout Workout, SplitDay? Day);

    public const string NeedsChoiceError = "Choose what to do about yesterday's missed workout first.";

    public async Task<TodayInfo> GetTodayAsync(int userId, DateOnly? date = null)
    {
        var today = date ?? Today();
        await using var db = await dbFactory.CreateDbContextAsync();

        var log = await db.WorkoutLogs.AsNoTracking().Where(w => w.UserId == userId && w.Date == today)
            .Select(w => new { w.FilledExercises, w.TotalExercises, w.Verified }).FirstOrDefaultAsync();
        var logged = log is not null;
        var plan = await PlanTodayAsync(db, userId, today);

        return plan is null
            ? new TodayInfo(today, false, true, "", logged, log?.FilledExercises, log?.TotalExercises, log?.Verified)
            : new TodayInfo(today, true, plan.Workout.IsTraining, plan.Workout.Title, logged, log?.FilledExercises, log?.TotalExercises,
                log?.Verified);
    }

    public async Task<TodayWorkoutInfo> GetTodayWorkoutAsync(int userId, DateOnly? today = null)
    {
        var date = today ?? Today();
        await using var db = await dbFactory.CreateDbContextAsync();
        var plan = await PlanTodayAsync(db, userId, date);
        if (plan?.Day is not { } day) return new TodayWorkoutInfo(date, plan is not null, null, []);

        var exercises = await ExercisesAsync(db, userId, day.Id, date);
        return new TodayWorkoutInfo(date, true, day.Name, exercises.Select(e => new TodayExercise(e.Name, e.WarmupSets, e.WorkingSets,
            e.LastSession.Where(s => s.Kind == SetKind.Working)
                .OrderByDescending(s => s.WeightKg).ThenByDescending(s => s.Reps).FirstOrDefault())).ToList());
    }

    /// <summary>
    /// What the check-in popup needs: today's planned day (null on a rest day or with no split), the exercises of the
    /// day being checked in with the sets already logged today, and the <see cref="CheckInRule"/> status.
    /// On a rest day the user picks the day they trained from <see cref="CheckInInfo.PickableDays"/>;
    /// <paramref name="splitDayId"/> is that pick (default: the day already logged today, else the first pickable day).
    /// </summary>
    public async Task<CheckInInfo> GetCheckInAsync(int userId, int? splitDayId = null, DateOnly? today = null)
    {
        var date = today ?? Today();
        await using var db = await dbFactory.CreateDbContextAsync();

        var log = await db.WorkoutLogs.AsNoTracking().FirstOrDefaultAsync(w => w.UserId == userId && w.Date == date);
        var plan = await PlanTodayAsync(db, userId, date);
        var planned = plan?.Day is { } p ? new CheckInDay(p.Id, p.Name) : null;

        IReadOnlyList<CheckInDay> pickable = [];
        var day = planned;
        if (plan is not null && planned is null)
        {
            pickable = await PickableDaysAsync(db, userId);
            day = pickable.FirstOrDefault(d => d.SplitDayId == splitDayId)
                  ?? pickable.FirstOrDefault(d => d.SplitDayId == log?.SplitDayId)
                  ?? pickable.FirstOrDefault();
        }

        var exercises = day is null ? [] : await ExercisesAsync(db, userId, day.SplitDayId, date);
        return new CheckInInfo(date, plan is not null, log is not null, planned, pickable, day, exercises, Status(exercises));
    }

    /// <summary>
    /// Logs a workout for today, and only today (no backdating). The day must pass <see cref="CheckInRule"/> with
    /// the sets already saved today, so save them first (<see cref="SetService.SaveDayAsync"/>). On a training day
    /// the planned day is used; <paramref name="splitDayId"/> is only for rest days, where the user picks one of
    /// their split's days. Tapping twice is harmless: the unique (user, date) index keeps one log per day, and the
    /// second call just returns the current streak. Refused while yesterday's missed workout still needs a choice
    /// (<see cref="StreakStatus.NeedsChoice"/>).
    /// <paramref name="cardioMinutes"/> is the optional cardio done with the workout (null or 0 for none); it earns
    /// <see cref="PointsCalculator.CardioPoints"/> on top of the workout's points.
    /// <paramref name="verifiedGymId"/>: the live workout found the phone at this gym (18c), so the log is verified and
    /// gets that gym; without it the log is unverified (the desktop always) and gets the automatic gym.
    /// </summary>
    public async Task<LogResult> LogTodayAsync(int userId, int? splitDayId = null, DateOnly? today = null, int? cardioMinutes = null,
        int? verifiedGymId = null, IReadOnlyList<int>? pickedExerciseIds = null)
    {
        var date = today ?? Today();
        if (cardioMinutes is < 0 or > PointsCalculator.MaxCardioMinutes)
            return new LogResult(false, $"Cardio must be between 0 and {PointsCalculator.MaxCardioMinutes} minutes.");
        if (cardioMinutes == 0) cardioMinutes = null;

        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            if (!await db.WorkoutLogs.AnyAsync(w => w.UserId == userId && w.Date == date))
            {
                if ((await streaks.GetAsync(userId, date)).Status == StreakStatus.NeedsChoice)
                    return new LogResult(false, NeedsChoiceError);

                var plan = await PlanTodayAsync(db, userId, date);
                if (plan is null) return new LogResult(false, "Pick a split and build a workout first.");

                CheckInDay? day = plan.Day is { } p ? new CheckInDay(p.Id, p.Name) : null;
                if (pickedExerciseIds is { Count: > 0 })
                {
                    // A rest day's workout of hand-picked exercises (0.18.1): no split day, the list is kept on the log
                    if (day is not null) return new LogResult(false, "Pick exercises only on a rest day.");
                    var picked = await PickedExercisesAsync(db, userId, pickedExerciseIds, date);
                    if (picked.Count == 0) return new LogResult(false, "Pick at least one exercise.");
                    var pickedStatus = Status(picked);
                    if (!pickedStatus.CanLog)
                        return new LogResult(false,
                            $"Fill in at least {pickedStatus.Required} of {pickedStatus.Total} exercises to log this workout.");
                    if (verifiedGymId is { } pv && !await GymService.Pickable(db, userId).AnyAsync(g => g.Id == pv)) verifiedGymId = null;
                    var pickedGym = verifiedGymId ?? await AutomaticGymAsync(db, userId);
                    db.WorkoutLogs.Add(new WorkoutLog
                    {
                        UserId = userId, Date = date, ExerciseIds = LiveWorkoutRules.FormatIds(picked.Select(e => e.ExerciseId)),
                        GymId = pickedGym, CardioMinutes = cardioMinutes, Verified = verifiedGymId is not null,
                        FilledExercises = pickedStatus.Filled, TotalExercises = pickedStatus.Total
                    });
                    if (!await TrySaveLogAsync(db, userId, date)) return new LogResult(false, "Could not save your workout.");
                    if (pickedGym is not null) Hooks.MarkCheckInsDirty(userId);
                    return await RefreshAsync(userId, date);
                }
                if (day is null)
                {
                    if (splitDayId is not { } picked) return new LogResult(false, "Pick the day you trained.");
                    day = await db.SplitDays.Where(d => d.SplitId == plan.SplitId && d.Id == picked)
                        .Select(d => new CheckInDay(d.Id, d.Name)).FirstOrDefaultAsync();
                    if (day is null) return new LogResult(false, "That day isn't in your split.");
                }

                var exercises = await ExercisesAsync(db, userId, day.SplitDayId, date);
                var status = Status(exercises);
                if (status.Total == 0) return new LogResult(false, $"Build a workout for {day.Name} first.");
                if (!status.CanLog)
                    return new LogResult(false,
                        $"Fill in at least {status.Required} of {status.Total} exercises to log this workout.");

                if (verifiedGymId is { } v && !await GymService.Pickable(db, userId).AnyAsync(g => g.Id == v)) verifiedGymId = null;
                var gymId = verifiedGymId ?? await AutomaticGymAsync(db, userId);
                db.WorkoutLogs.Add(new WorkoutLog
                {
                    UserId = userId, Date = date, SplitDayId = day.SplitDayId, Name = day.Name, GymId = gymId, CardioMinutes = cardioMinutes,
                    Verified = verifiedGymId is not null, FilledExercises = status.Filled, TotalExercises = status.Total
                });
                try
                {
                    await db.SaveChangesAsync();
                    // With no gym yet there's no check-in; it comes when the gym is picked (SetGymForTodayAsync)
                    if (gymId is not null) Hooks.MarkCheckInsDirty(userId);
                }
                catch (DbUpdateException)
                {
                    // Most likely the unique (user, date) index: another tap or window already logged today
                    db.ChangeTracker.Clear();
                    if (!await db.WorkoutLogs.AnyAsync(w => w.UserId == userId && w.Date == date))
                        return new LogResult(false, "Could not save your workout.");
                }
            }
        }

        return await RefreshAsync(userId, date);
    }

    /// <summary>
    /// Brings today's log in line with today's sets: how many of its day's exercises are filled (Phase 18), so the
    /// points follow when sets are added, changed or removed after logging. Today only; past days never change, and
    /// nothing happens without a log. Recalculates points when the count changed. <see cref="SetService"/> calls it
    /// after every save.
    /// </summary>
    public async Task<PointsSync?> RefreshCompletionAsync(int userId, DateOnly? today = null)
    {
        var date = today ?? Today();
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var log = await db.WorkoutLogs.FirstOrDefaultAsync(w => w.UserId == userId && w.Date == date);
            if (log is null) return null;
            CheckInStatus status;
            if (log.SplitDayId is { } dayId) status = Status(await ExercisesAsync(db, userId, dayId, date));
            else if (log.ExerciseIds is { Length: > 0 } picked)   // a rest day's hand-picked workout (0.18.1)
                status = Status(await PickedExercisesAsync(db, userId, LiveWorkoutRules.ParseIds(picked), date));
            else return null;
            if (log.FilledExercises == status.Filled && log.TotalExercises == status.Total) return null;
            log.FilledExercises = status.Filled;
            log.TotalExercises = status.Total;
            await db.SaveChangesAsync();
        }
        return await points.SyncAsync(userId, date);
    }

    /// <summary>The live workout found the phone at <paramref name="gymId"/> after today's log was written (18c): the log
    /// becomes verified, at that gym (so the gym question isn't asked and friends' check-ins show it), and points follow.
    /// Nothing happens without a log.</summary>
    public async Task<PointsSync?> MarkVerifiedAsync(int userId, int gymId, DateOnly? today = null)
    {
        var date = today ?? Today();
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var log = await db.WorkoutLogs.FirstOrDefaultAsync(w => w.UserId == userId && w.Date == date);
            if (log is null || !await GymService.Pickable(db, userId).AnyAsync(g => g.Id == gymId)) return null;
            if (log is { Verified: true } && log.GymId == gymId) return null;
            log.Verified = true;
            log.GymId = gymId;
            await db.SaveChangesAsync();
        }
        Hooks.MarkCheckInsDirty(userId);
        await streaks.RecalculateAsync(userId, date);   // a verified workout on a rest day adds to the streak (0.18.1)
        return await points.SyncAsync(userId, date);
    }

    /// <summary>Saves the cardio done with today's workout onto its log (the live workout asks at Finish). Null or 0
    /// clears it. Nothing happens without a log.</summary>
    public async Task<LogResult> SetCardioForTodayAsync(int userId, int? cardioMinutes, DateOnly? today = null)
    {
        var date = today ?? Today();
        if (cardioMinutes is < 0 or > PointsCalculator.MaxCardioMinutes)
            return new LogResult(false, $"Cardio must be between 0 and {PointsCalculator.MaxCardioMinutes} minutes.");
        if (cardioMinutes == 0) cardioMinutes = null;

        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var log = await db.WorkoutLogs.FirstOrDefaultAsync(w => w.UserId == userId && w.Date == date);
            if (log is null) return new LogResult(false, "Log the workout first.");
            if (log.CardioMinutes == cardioMinutes) return new LogResult(true, Points: await points.SyncAsync(userId, date));
            log.CardioMinutes = cardioMinutes;
            await db.SaveChangesAsync();
        }
        return new LogResult(true, Points: await points.SyncAsync(userId, date));
    }

    /// <summary>
    /// A cardio session on its own (0.28.0, backlog 2k): on a rest day, or with no split, it becomes the day's log
    /// (<see cref="WorkoutLog.CardioOnly"/>), which adds a streak day like a verified rest-day workout and earns its cardio
    /// points but no workout points. It needs <see cref="CardioRules.MinRestDayMinutes"/>. On a training day with no
    /// workout logged nothing is written: the minutes stay on the session (<see cref="AttachEarlierCardioAsync"/> adds them
    /// to the workout's log if it is logged later that day). When a log exists already, the minutes go onto it.
    /// </summary>
    public async Task<LogResult> LogCardioOnlyAsync(int userId, int minutes, DateOnly? today = null)
    {
        var date = today ?? Today();
        if (minutes is < CardioRules.MinRestDayMinutes or > PointsCalculator.MaxCardioMinutes)
            return new LogResult(false, $"Cardio on its own counts from {CardioRules.MinRestDayMinutes} minutes.");
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            if (await db.WorkoutLogs.AnyAsync(w => w.UserId == userId && w.Date == date))
                return await SetCardioForTodayAsync(userId, minutes, date);
            if ((await streaks.GetAsync(userId, date)).Status == StreakStatus.NeedsChoice)
                return new LogResult(false, NeedsChoiceError);
            var plan = await PlanTodayAsync(db, userId, date);
            if (plan?.Day is not null) return new LogResult(false, "Cardio on its own counts on a rest day.");
            db.WorkoutLogs.Add(new WorkoutLog { UserId = userId, Date = date, CardioMinutes = minutes, CardioOnly = true });
            if (!await TrySaveLogAsync(db, userId, date)) return new LogResult(false, "Could not save your cardio.");
        }
        return await RefreshAsync(userId, date);
    }

    /// <summary>The workout was logged after cardio that same day (0.28.0): the day's finished cardio sessions that no log
    /// has taken yet go onto the new log, so cardio first and the workout after counts like the other way round.</summary>
    public async Task<PointsSync?> AttachEarlierCardioAsync(int userId, DateOnly? today = null)
    {
        var date = today ?? Today();
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var log = await db.WorkoutLogs.FirstOrDefaultAsync(w => w.UserId == userId && w.Date == date);
            if (log is null || log.CardioOnly || log.CardioMinutes is > 0) return null;
            var minutes = await db.CardioSessions.Where(c => c.UserId == userId && c.Date == date && c.EndedAt != null)
                .SumAsync(c => c.SavedMinutes ?? 0);
            if (minutes <= 0) return null;
            log.CardioMinutes = Math.Min(minutes, PointsCalculator.MaxCardioMinutes);
            await db.SaveChangesAsync();
        }
        return await points.SyncAsync(userId, date);
    }

    /// <summary>The gym a new check-in gets by itself: the user's gym when "Ask for gym" is off, as long as it's still
    /// pickable. Otherwise none; with "Ask for gym" on, Home asks with that gym preselected.</summary>
    private static async Task<int?> AutomaticGymAsync(AppDbContext db, int userId)
    {
        var p = await db.UserProfiles.AsNoTracking().Where(x => x.UserId == userId)
            .Select(x => new { x.AskForGymAfterCheckIn, x.HomeGymId }).FirstOrDefaultAsync();
        if (p is not { AskForGymAfterCheckIn: false, HomeGymId: { } gymId }) return null;
        return await GymService.Pickable(db, userId).AnyAsync(g => g.Id == gymId) ? gymId : null;
    }

    /// <summary>
    /// Undoes today's check-in, and only today's: deletes the log (and with it today's gym choice), then
    /// recalculates the streak and points, so the +5 and any week bonus it earned go away. If today's streak was the
    /// best one, the best streak goes back too. Today's sets stay.
    /// Nothing logged is harmless, like a double tap.
    /// </summary>
    public async Task<LogResult> UndoTodayAsync(int userId, DateOnly? today = null)
    {
        var date = today ?? Today();
        int deleted;
        await using (var db = await dbFactory.CreateDbContextAsync())
            deleted = await db.WorkoutLogs.Where(w => w.UserId == userId && w.Date == date).ExecuteDeleteAsync();
        if (deleted > 0) Hooks.MarkCheckInsDirty(userId);

        return await RefreshAsync(userId, date, undoneToday: deleted > 0);
    }

    private async Task<LogResult> RefreshAsync(int userId, DateOnly date, bool undoneToday = false)
    {
        var streak = await streaks.RecalculateAsync(userId, date, undoneToday);
        return new LogResult(true, Streak: streak, Points: await points.SyncAsync(userId, date));
    }

    private static DateOnly Today() => AppClock.Today;

    private ISocialSyncHooks Hooks => sync ?? NoSocialSync.Instance;

    /// <summary>Saves a new log; false when it didn't save and no log for the day exists either (a second tap that
    /// already logged it counts as saved, like the unique (user, date) index intends).</summary>
    private static async Task<bool> TrySaveLogAsync(AppDbContext db, int userId, DateOnly date)
    {
        try { await db.SaveChangesAsync(); return true; }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return await db.WorkoutLogs.AnyAsync(w => w.UserId == userId && w.Date == date);
        }
    }

    /// <summary>The most exercises a rest day's hand-picked workout may have.</summary>
    public const int MaxPickedExercises = 12;

    /// <summary>
    /// Hand-picked exercises (a rest day's workout, 0.18.1) in the order given, like a split day's: each with its planned
    /// sets (from the first of the user's days that has it, else none and 3 working sets), today's sets and the last
    /// earlier session. Ids the user can't see, and repeats, are left out.
    /// </summary>
    private static async Task<IReadOnlyList<CheckInExerciseInfo>> PickedExercisesAsync(
        AppDbContext db, int userId, IReadOnlyList<int> exerciseIds, DateOnly date)
    {
        var (swaps, added) = await SessionAsync(db, userId, date, null);
        var picked = exerciseIds.Distinct().Take(MaxPickedExercises).ToList();
        var addedHere = added.Where(id => !picked.Contains(id)).ToHashSet();
        var original = picked.Concat(addedHere).ToList();
        var ids = original.Select(id => swaps.GetValueOrDefault(id, id)).Distinct().ToList();
        var insteadOf = original.Where(swaps.ContainsKey).ToDictionary(id => swaps[id], id => id);
        var names = await db.Exercises.AsNoTracking()
            .Where(e => ids.Contains(e.Id) && (e.OwnerUserId == null || e.OwnerUserId == userId))
            .ToDictionaryAsync(e => e.Id, e => e.Name);
        var plannedIds = original.Concat(ids).Distinct().ToList();
        var planned = (await db.UserDayExercises.AsNoTracking()
                .Where(x => x.UserId == userId && plannedIds.Contains(x.ExerciseId))
                .OrderBy(x => x.SplitDayId).ThenBy(x => x.Order)
                .Select(x => new { x.ExerciseId, x.WarmupSets, x.WorkingSets })
                .ToListAsync())
            .GroupBy(x => x.ExerciseId).ToDictionary(g => g.Key, g => g.First());
        var sets = await db.SetLogs.AsNoTracking()
            .Where(s => s.UserId == userId && s.Date <= date && ids.Contains(s.ExerciseId))
            .ToListAsync();
        var byExercise = sets.ToLookup(s => s.ExerciseId, SetService.ToEntry);
        var originalNames = await SwapNamesAsync(db, insteadOf.ToDictionary(p => p.Value, p => p.Value));

        return ids.Where(names.ContainsKey).Select(id =>
        {
            var all = byExercise[id].ToList();
            var plan = planned.GetValueOrDefault(insteadOf.TryGetValue(id, out var planFor) ? planFor : id);   // a swap keeps its slot's sets
            int? from = insteadOf.TryGetValue(id, out var f) ? f : null;
            return new CheckInExerciseInfo(id, names[id], plan?.WarmupSets ?? 0, plan?.WorkingSets ?? DefaultPickedSets,
                all.Where(s => s.Date == date).OrderBy(s => s.SetNumber).ToList(),
                PrCalculator.LastSession(all, date), from, from is { } o ? originalNames.GetValueOrDefault(o) : null,
                addedHere.Contains(from ?? id));
        }).ToList();
    }

    /// <summary>Working sets of a picked exercise that isn't in any of the user's days.</summary>
    public const int DefaultPickedSets = 3;

    /// <summary>Quick swap (0.28.0): the swaps of <paramref name="date"/>'s latest live workout for that split day (null:
    /// a rest day's hand-picked workout), planned exercise → replacement. Empty with no live workout that day.</summary>
    private static async Task<(IReadOnlyDictionary<int, int> Swaps, IReadOnlyList<int> Added)> SessionAsync(
        AppDbContext db, int userId, DateOnly date, int? splitDayId)
    {
        var session = await db.LiveWorkouts.AsNoTracking()
            .Where(l => l.UserId == userId && l.Date == date && l.SplitDayId == splitDayId)
            .OrderByDescending(l => l.Id)
            .Select(l => new { l.SwappedExerciseIds, l.AddedExerciseIds })
            .FirstOrDefaultAsync();
        return (LiveWorkoutRules.ParseSwaps(session?.SwappedExerciseIds), LiveWorkoutRules.ParseIds(session?.AddedExerciseIds));
    }

    /// <summary>Exercises added for today (0.28.0, backlog 2e), in the order added: the user's own planned sets for
    /// them from the first of their days that has them, else none and <see cref="DefaultPickedSets"/> working sets.
    /// Ids the user can't see are left out.</summary>
    private static async Task<List<(int ExerciseId, string Name, int WarmupSets, int WorkingSets)>> AddedAsync(
        AppDbContext db, int userId, IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) return [];
        var names = await db.Exercises.AsNoTracking()
            .Where(e => ids.Contains(e.Id) && (e.OwnerUserId == null || e.OwnerUserId == userId))
            .ToDictionaryAsync(e => e.Id, e => e.Name);
        var planned = (await db.UserDayExercises.AsNoTracking()
                .Where(x => x.UserId == userId && ids.Contains(x.ExerciseId))
                .OrderBy(x => x.SplitDayId).ThenBy(x => x.Order)
                .Select(x => new { x.ExerciseId, x.WarmupSets, x.WorkingSets })
                .ToListAsync())
            .GroupBy(x => x.ExerciseId).ToDictionary(g => g.Key, g => g.First());
        return ids.Where(names.ContainsKey)
            .Select(id => (id, names[id], planned.GetValueOrDefault(id)?.WarmupSets ?? 0,
                planned.GetValueOrDefault(id)?.WorkingSets ?? DefaultPickedSets))
            .ToList();
    }

    private static async Task<Dictionary<int, string>> SwapNamesAsync(AppDbContext db, IReadOnlyDictionary<int, int> swaps)
    {
        if (swaps.Count == 0) return [];
        var ids = swaps.Values.ToList();
        return await db.Exercises.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Name);
    }

    /// <summary>Hand-picked exercises with today's sets (the live workout's card for a rest day's own workout).</summary>
    public async Task<IReadOnlyList<CheckInExerciseInfo>> GetPickedExercisesAsync(int userId, IReadOnlyList<int> exerciseIds, DateOnly date)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await WithRecordsAsync(db, userId, await PickedExercisesAsync(db, userId, exerciseIds, date), date, null);
    }

    /// <summary>
    /// The rest day's exercise picker (0.18.1): every exercise the user can do, with the top working set of the last
    /// time it was done before <paramref name="today"/>. Most recently done first, then the rest by muscle group and name.
    /// </summary>
    public async Task<IReadOnlyList<PickableExercise>> GetPickerChoicesAsync(int userId, DateOnly? today = null)
    {
        var date = today ?? Today();
        await using var db = await dbFactory.CreateDbContextAsync();
        var exercises = await db.Exercises.AsNoTracking()
            .Where(e => e.OwnerUserId == null || e.OwnerUserId == userId)
            .ToListAsync();
        // Only the days that were some exercise's last time, not every set ever logged
        var lastDays = await db.SetLogs
            .Where(s => s.UserId == userId && s.Date < date && s.Kind == SetKind.Working && s.Reps >= 1)
            .GroupBy(s => s.ExerciseId)
            .Select(g => g.Max(s => s.Date))
            .Distinct()
            .ToListAsync();
        var sets = await db.SetLogs.AsNoTracking()
            .Where(s => s.UserId == userId && lastDays.Contains(s.Date) && s.Kind == SetKind.Working && s.Reps >= 1)
            .Select(s => new { s.ExerciseId, s.Date, s.Reps, s.WeightKg })
            .ToListAsync();
        var units = await db.UserProfiles.AsNoTracking().Where(p => p.UserId == userId).Select(p => (UnitSystem?)p.Units)
            .FirstOrDefaultAsync() ?? UnitSystem.Metric;
        var last = sets.GroupBy(s => s.ExerciseId).ToDictionary(g => g.Key, g =>
        {
            var day = g.Max(s => s.Date);
            var top = g.Where(s => s.Date == day).OrderByDescending(s => s.WeightKg).ThenByDescending(s => s.Reps).First();
            return (day, text: top.WeightKg > 0
                ? $"{Units.LiftText(top.WeightKg, units)} × {top.Reps}"
                : $"BW × {top.Reps}");
        });

        // Most recent first (never done last), then the muscle groups in their usual order with custom exercises after
        return exercises
            .Select(e => (e, has: last.TryGetValue(e.Id, out var l), l))
            .OrderByDescending(x => x.has ? x.l.day : DateOnly.MinValue)
            .ThenBy(x => x.e.OwnerUserId is null ? (int)x.e.MuscleGroup : int.MaxValue)
            .ThenBy(x => x.e.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => new PickableExercise(x.e.Id, x.e.Name, GroupName(x.e), x.has ? x.l.day : null, x.has ? x.l.text : null))
            .ToList();

        static string GroupName(Exercise e) => e.OwnerUserId is null ? e.MuscleGroup.ToString() : "Custom";
    }

    private static CheckInStatus Status(IReadOnlyList<CheckInExerciseInfo> exercises) =>
        CheckInRule.Evaluate(exercises.Select(e => new CheckInExercise(e.ExerciseId, e.WorkingSets, e.TodaySets)));

    private static async Task<IReadOnlyList<CheckInExerciseInfo>> ExercisesAsync(
        AppDbContext db, int userId, int splitDayId, DateOnly date)
    {
        var planned = await db.UserDayExercises.AsNoTracking()
            .Where(x => x.UserId == userId && x.SplitDayId == splitDayId)
            .OrderBy(x => x.Order)
            .Select(x => new { x.ExerciseId, x.Exercise.Name, x.WarmupSets, x.WorkingSets })
            .ToListAsync();
        // That day's live workout (0.28.0): exercises added for today join the end (2e), and a swap does another
        // exercise in a planned or added one's place, with its sets (2d)
        var (swaps, added) = await SessionAsync(db, userId, date, splitDayId);
        var plannedIds = planned.Select(x => x.ExerciseId).ToHashSet();
        var extras = await AddedAsync(db, userId, added.Where(id => !plannedIds.Contains(id)).ToList());
        var slots = planned.Select(x => (x.ExerciseId, x.Name, x.WarmupSets, x.WorkingSets, IsAdded: false))
            .Concat(extras.Select(x => (x.ExerciseId, x.Name, x.WarmupSets, x.WorkingSets, IsAdded: true)))
            .ToList();
        var names = await SwapNamesAsync(db, swaps);
        var rows = slots.Select(x => swaps.TryGetValue(x.ExerciseId, out var to) && names.TryGetValue(to, out var name)
                ? new { ExerciseId = to, Name = name, x.WarmupSets, x.WorkingSets, InsteadOfId = (int?)x.ExerciseId, InsteadOf = (string?)x.Name, x.IsAdded }
                : new { x.ExerciseId, x.Name, x.WarmupSets, x.WorkingSets, InsteadOfId = (int?)null, InsteadOf = (string?)null, x.IsAdded })
            .ToList();
        var ids = rows.Select(r => r.ExerciseId).ToList();
        // Only the day itself and each exercise's last earlier day, not years of sets
        var lastDays = await db.SetLogs
            .Where(s => s.UserId == userId && s.Date < date && ids.Contains(s.ExerciseId))
            .GroupBy(s => s.ExerciseId)
            .Select(g => g.Max(s => s.Date))
            .ToListAsync();
        // ...and each exercise's last earlier day on this split day, which "last time" prefers (0.28.0)
        var lastOnThisDay = await db.SetLogs
            .Where(s => s.UserId == userId && s.Date < date && ids.Contains(s.ExerciseId)
                        && db.WorkoutLogs.Any(w => w.UserId == userId && w.Date == s.Date && w.SplitDayId == splitDayId))
            .GroupBy(s => s.ExerciseId)
            .Select(g => g.Max(s => s.Date))
            .ToListAsync();
        var days = lastDays.Concat(lastOnThisDay).Append(date).Distinct().ToList();
        var sets = await db.SetLogs.AsNoTracking()
            .Where(s => s.UserId == userId && ids.Contains(s.ExerciseId) && days.Contains(s.Date))
            .ToListAsync();
        var byExercise = sets.ToLookup(s => s.ExerciseId, SetService.ToEntry);
        var sameDay = lastOnThisDay.ToHashSet();

        return rows.Select(r =>
        {
            var all = byExercise[r.ExerciseId].ToList();
            return new CheckInExerciseInfo(r.ExerciseId, r.Name, r.WarmupSets, r.WorkingSets,
                all.Where(s => s.Date == date).OrderBy(s => s.SetNumber).ToList(),
                PrCalculator.LastSession(all, date, sameDay), r.InsteadOfId, r.InsteadOf, r.IsAdded);
        }).ToList();
    }

    /// <summary>The exercises of one split day in plan order, with the sets logged for them on <paramref name="date"/> and
    /// the last earlier session (the live workout's card).</summary>
    public async Task<IReadOnlyList<CheckInExerciseInfo>> GetDayExercisesAsync(int userId, int splitDayId, DateOnly date)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await WithRecordsAsync(db, userId, await ExercisesAsync(db, userId, splitDayId, date), date, splitDayId);
    }

    /// <summary>Adds each exercise's record before <paramref name="date"/> (the live workout's PR tag, 0.28.0). Separate,
    /// as it reads every working set of these exercises.</summary>
    private static async Task<IReadOnlyList<CheckInExerciseInfo>> WithRecordsAsync(
        AppDbContext db, int userId, IReadOnlyList<CheckInExerciseInfo> exercises, DateOnly date, int? splitDayId)
    {
        var ids = exercises.Select(e => e.ExerciseId).ToList();
        var sets = (await db.SetLogs
                .Where(s => s.UserId == userId && s.Date < date && s.Kind == SetKind.Working && ids.Contains(s.ExerciseId))
                .Select(s => new { s.ExerciseId, Entry = new SetEntry(s.Date, s.SetNumber, s.Kind, s.Reps, s.WeightKg) })
                .ToListAsync())
            .ToLookup(s => s.ExerciseId, s => s.Entry);
        var adjustments = (await db.PrAdjustments.AsNoTracking()
                .Where(a => a.UserId == userId && a.Date <= date && ids.Contains(a.ExerciseId))
                .ToListAsync())
            .ToLookup(a => a.ExerciseId, a => new GymApp.Core.PrAdjustment(a.Date, a.WeightKg, a.Reps, a.OneRepMaxKg));
        var builtIn = (await db.Exercises
                .Where(e => ids.Contains(e.Id) && e.OwnerUserId == null)
                .Select(e => e.Id)
                .ToListAsync())
            .ToHashSet();
        // The dates this split day was logged: its own best sets (a rest day's picked workout has none)
        var dayDates = splitDayId is { } dayId
            ? (await db.WorkoutLogs.AsNoTracking().Where(w => w.UserId == userId && w.Date < date && w.SplitDayId == dayId)
                .Select(w => w.Date).ToListAsync()).ToHashSet()
            : [];
        return exercises.Select(e => e with
        {
            DayRecord = PrCalculator.Compute(sets[e.ExerciseId].Where(x => dayDates.Contains(x.Date))).Current,
            RecordBefore = PrCalculator.RecordBefore(sets[e.ExerciseId], adjustments[e.ExerciseId], date),
            IsBuiltIn = builtIn.Contains(e.ExerciseId),
        }).ToList();
    }

    /// <summary>The selected split's days that have at least one exercise, for the rest-day picker.</summary>
    private static async Task<IReadOnlyList<CheckInDay>> PickableDaysAsync(AppDbContext db, int userId)
    {
        var splitId = await db.Users.Where(u => u.Id == userId).Select(u => u.SelectedSplitId).FirstOrDefaultAsync();
        if (splitId is not { } id) return [];
        return await db.SplitDays.AsNoTracking()
            .Where(d => d.SplitId == id && db.UserDayExercises.Any(x => x.UserId == userId && x.SplitDayId == d.Id))
            .OrderBy(d => d.Order)
            .Select(d => new CheckInDay(d.Id, d.Name))
            .ToListAsync();
    }

    /// <summary>Today's plan. While a "make it up before my next rest day" chain is open, today's workout is
    /// yesterday's scheduled one (see <see cref="StreakService.MakeUpDayAsync"/>), so that day is planned instead.</summary>
    private async Task<Plan?> PlanTodayAsync(AppDbContext db, int userId, DateOnly today) =>
        await PlanAsync(db, userId, await streaks.MakeUpDayAsync(userId, today) ?? today);

    private static async Task<Plan?> PlanAsync(AppDbContext db, int userId, DateOnly date)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || user.SelectedSplitId is not { } splitId) return null;

        var split = await db.WorkoutSplits.AsNoTracking()
            .Include(s => s.Days).Include(s => s.Variants)
            .FirstOrDefaultAsync(s => s.Id == splitId);
        var resolved = split is null ? null : SplitSchedule.Resolve(split, user);
        if (resolved is null) return null;

        var workout = TodayPlan.Resolve(resolved.Week, resolved.Days.Select(d => d.Name).ToList(), date);
        var day = workout.RotationIndex is { } i ? resolved.Days[i % resolved.Days.Count] : null;
        return new Plan(splitId, workout, day);
    }
}
