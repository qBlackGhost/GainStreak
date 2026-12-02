using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Services;

/// <summary>What a sync changed, for the points notice. <see cref="Added"/> is in date order; <see cref="Removed"/>
/// are the entries the rules no longer want (e.g. after undoing a check-in).</summary>
public record PointsSync(int OldTotal, int NewTotal, LevelInfo OldLevel, LevelInfo NewLevel, IReadOnlyList<PointsAward> Added,
    IReadOnlyList<PointsAward> Removed)
{
    public bool LeveledUp => NewLevel.Number > OldLevel.Number;
}

/// <summary>One ledger line for the history screen. <see cref="WorkoutLabel"/> names a workout from its log: "Workout at
/// Iron Gym", "Workout (not verified)", with "partial" below 70% of its exercises.</summary>
public record PointsLine(DateOnly Date, PointsReason Reason, int Amount, string? WorkoutLabel = null)
{
    public string Label => WorkoutLabel ?? PointsCalculator.DisplayName(Reason);

    /// <summary>The workout line's name for a log; plain "Workout" for one from before 0.18.0.</summary>
    public static string ForWorkout(WorkoutRecord w, string? gymName)
    {
        var partial = !PointsCalculator.IsComplete(w);
        return w.Verified switch
        {
            true when gymName is not null => partial ? $"Workout at {gymName} (partial)" : $"Workout at {gymName}",
            true => partial ? "Workout (verified, partial)" : "Workout (verified)",
            false => partial ? "Workout (not verified, partial)" : "Workout (not verified)",
            null => partial ? "Workout (partial)" : "Workout"
        };
    }
}

/// <summary>The user's total, level and ledger, newest first.</summary>
public record PointsOverview(int Total, LevelInfo Level, IReadOnlyList<PointsLine> History);

/// <param name="sync">Told after every sync and rebuild, since every stats change ends here (log, undo, missed-day
/// choice, split changes, calorie logs, the startup catch-up). A no-op when absent.</param>
public class PointsService(IDbContextFactory<AppDbContext> dbFactory, ISocialSyncHooks? sync = null)
{
    /// <summary>Reads the cached total and the ledger. Doesn't sync; the hooks keep it current.</summary>
    public async Task<PointsOverview?> GetAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var total = await db.Users.Where(u => u.Id == userId).Select(u => (int?)u.Points).FirstOrDefaultAsync();
        if (total is not { } points) return null;

        var history = await db.PointsEntries.AsNoTracking()
            .Where(p => p.UserId == userId)
            .OrderByDescending(p => p.Date).ThenByDescending(p => p.Id)
            .Select(p => new PointsLine(p.Date, p.Reason, p.Amount, null))
            .ToListAsync();

        // A workout entry says where and how much, from its day's log
        var logs = (await db.WorkoutLogs.AsNoTracking().Where(w => w.UserId == userId)
                .Select(w => new { Record = new WorkoutRecord(w.Date, w.FilledExercises, w.TotalExercises, w.Verified), Gym = w.Gym!.Name })
                .ToListAsync())
            .ToDictionary(x => x.Record.Date);
        history = history.Select(l => l.Reason == PointsReason.Workout && logs.TryGetValue(l.Date, out var log)
            ? l with { WorkoutLabel = PointsLine.ForWorkout(log.Record, log.Record.Verified == true ? log.Gym : null) }
            : l).ToList();
        return new PointsOverview(points, LevelCalculator.For(points), history);
    }

    /// <summary>
    /// Brings the ledger in line with <see cref="PointsCalculator"/> for the current and the previous week.
    /// Entries dated before that window are frozen, so later rule or schedule changes can't rewrite them; the
    /// previous week stays open because a grace payment on Monday can still settle its bonus.
    /// Call it after "I went today", a calorie log, a schedule change, and at app start or sign-in.
    /// A user who was never backfilled gets a full <see cref="RebuildAsync"/> instead.
    /// </summary>
    public async Task<PointsSync?> SyncAsync(int userId, DateOnly? today = null)
    {
        var day = today ?? AppClock.Today;
        await using var db = await dbFactory.CreateDbContextAsync();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return null;

        var result = !user.PointsBackfilled
            ? await ApplyAsync(db, user, await FirstLogAsync(db, userId, day), day, rebuild: true)
            : await ApplyAsync(db, user, WindowStart(day), day, rebuild: false);
        (sync ?? NoSocialSync.Instance).MarkStatsDirty(userId);
        return result;
    }

    /// <summary>The same as <see cref="SyncAsync"/>, with the window starting at the user's first log, so existing
    /// workouts and calorie logs earn their points. Sets <see cref="User.PointsBackfilled"/>.</summary>
    public async Task<PointsSync?> RebuildAsync(int userId, DateOnly? today = null)
    {
        var day = today ?? AppClock.Today;
        await using var db = await dbFactory.CreateDbContextAsync();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return null;
        var result = await ApplyAsync(db, user, await FirstLogAsync(db, userId, day), day, rebuild: true);
        (sync ?? NoSocialSync.Instance).MarkStatsDirty(userId);
        return result;
    }

    /// <summary>Runs the one-time rebuild for every user that hasn't had it. Call once at startup.</summary>
    public async Task BackfillAllAsync(DateOnly? today = null)
    {
        List<int> ids;
        await using (var db = await dbFactory.CreateDbContextAsync())
            ids = await db.Users.Where(u => !u.PointsBackfilled).Select(u => u.Id).ToListAsync();

        foreach (var id in ids)
            await RebuildAsync(id, today);
    }

    /// <summary>The Monday of the previous week: the first day the sync may still change.</summary>
    public static DateOnly WindowStart(DateOnly today) => PointsCalculator.MondayOf(today).AddDays(-7);

    private static async Task<DateOnly> FirstLogAsync(AppDbContext db, int userId, DateOnly today)
    {
        var firstWorkout = await db.WorkoutLogs.Where(w => w.UserId == userId).MinAsync(w => (DateOnly?)w.Date);
        var firstCalories = await db.CalorieLogs.Where(c => c.UserId == userId).MinAsync(c => (DateOnly?)c.Date);
        return new[] { firstWorkout, firstCalories, today }.Where(d => d is not null).Min()!.Value;
    }

    /// <summary>The cardio minutes saved with workout logs from <paramref name="from"/> on.</summary>
    /// <summary>Completion and verification of the workout logs from <paramref name="from"/> on.</summary>
    internal static Task<List<WorkoutRecord>> WorkoutRecordsAsync(AppDbContext db, int userId, DateOnly from) =>
        db.WorkoutLogs.Where(w => w.UserId == userId && w.Date >= from)
            .Select(w => new WorkoutRecord(w.Date, w.FilledExercises, w.TotalExercises, w.Verified, w.CardioOnly))
            .ToListAsync();

    internal static Task<List<CardioRecord>> CardioAsync(AppDbContext db, int userId, DateOnly from) =>
        db.WorkoutLogs.Where(w => w.UserId == userId && w.Date >= from && w.CardioMinutes != null)
            .Select(w => new CardioRecord(w.Date, w.CardioMinutes!.Value))
            .ToListAsync();

    private static async Task<PointsSync> ApplyAsync(AppDbContext db, User user, DateOnly windowStart, DateOnly today, bool rebuild)
    {
        var userId = user.Id;

        // All workout dates, schedule rows and missed-day choices: the streak replay needs them from the first workout on to know
        // each day's outcome (a debt can carry into the window). Calorie logs only matter inside the window.
        var workoutDates = await db.WorkoutLogs.Where(w => w.UserId == userId).Select(w => w.Date).ToListAsync();
        var schedule = await db.UserSchedules.Where(s => s.UserId == userId)
            .OrderBy(s => s.EffectiveFrom)
            .Select(s => new ScheduleChange(s.EffectiveFrom, s.WeekPattern))
            .ToListAsync();
        var calories = await db.CalorieLogs.Where(c => c.UserId == userId && c.Date >= windowStart)
            .Select(c => new CalorieRecord(c.Date, c.CaloriesConsumed, c.GoalAtTime))
            .ToListAsync();
        var cardio = await CardioAsync(db, userId, windowStart);
        var workouts = await WorkoutRecordsAsync(db, userId, windowStart);

        var choices = await StreakService.LoadChoicesAsync(db, userId);
        var timeline = StreakCalculator.Timeline(workoutDates, schedule, choices, today,
            windowStart, PointsCalculator.MondayOf(today).AddDays(6), await StreakService.LoadRestRuleAsync(db, userId, today));
        DateOnly? scheduleStart = schedule.Count == 0 ? null : schedule[0].EffectiveFrom;
        var wanted = PointsCalculator.Calculate(workoutDates, timeline, scheduleStart, calories, today, windowStart, cardio, workouts)
            .ToDictionary(a => a.DedupKey);

        var oldTotal = user.Points;
        var added = new List<PointsAward>();
        var removed = new List<PointsAward>();

        await using var tx = await db.Database.BeginTransactionAsync();

        // Every key, so nothing is awarded twice; only the window's entries are loaded to change (older ones are frozen)
        var storedKeys = (await db.PointsEntries.Where(p => p.UserId == userId).Select(p => p.DedupKey).ToListAsync()).ToHashSet();
        var stored = await db.PointsEntries
            .Where(p => p.UserId == userId && p.Date >= windowStart && p.Reason != PointsReason.Adjustment)
            .ToListAsync();

        foreach (var entry in stored)
        {
            if (!wanted.TryGetValue(entry.DedupKey, out var w))
            {
                db.PointsEntries.Remove(entry);
                removed.Add(new PointsAward(entry.Reason, entry.Amount, entry.Date, entry.DedupKey));
                continue;
            }
            // A +50 week can't turn into +25 by the rules, but keep the entry exact if it ever does
            entry.Reason = w.Reason;
            entry.Amount = w.Amount;
            entry.Date = w.Date;
        }

        foreach (var w in wanted.Values.Where(w => !storedKeys.Contains(w.DedupKey)).OrderBy(w => w.Date))
        {
            db.PointsEntries.Add(new PointsEntry
                { UserId = userId, Reason = w.Reason, Amount = w.Amount, Date = w.Date, DedupKey = w.DedupKey });
            added.Add(w);
        }

        await db.SaveChangesAsync();

        user.Points = await db.PointsEntries.Where(p => p.UserId == userId).SumAsync(p => p.Amount);
        if (rebuild) user.PointsBackfilled = true;
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        return new PointsSync(oldTotal, user.Points, LevelCalculator.For(oldTotal), LevelCalculator.For(user.Points), added,
            removed.OrderBy(r => r.Date).ToList());
    }
}
