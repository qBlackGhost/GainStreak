using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Services;

/// <summary>A PR in the recap: one per exercise per day, with the record it beat (null for none before it).</summary>
public sealed record RecapPr(int ExerciseId, string ExerciseName, DateOnly Date, double WeightKg, int Reps,
    double? BeatWeightKg = null, int? BeatReps = null,
    int? Left = null, int? Right = null, int? BeatLeft = null, int? BeatRight = null);

/// <summary>
/// One week of the weekly recap (0.28.0). <see cref="Today"/> is the day it was worked out on; for this week the numbers
/// are "so far". <see cref="FirstMonday"/> is the first week the recap steps back to.
/// </summary>
public sealed record RecapWeek(
    DateOnly Monday,
    DateOnly Today,
    DateOnly FirstMonday,
    IReadOnlyList<RecapDay> Days,
    WeekRing Ring,
    int Streak,
    int StreakGain,
    DateOnly? StartedOn,
    MuscleSummary Muscles,
    IReadOnlyList<RecapPr> Prs,
    double VolumeKg,
    int Sets,
    int Points,
    IReadOnlyList<ReachedBadge> Badges)
{
    public DateOnly Sunday => Monday.AddDays(6);
    public bool IsCurrent => Monday == PointsCalculator.MondayOf(Today);
    public bool IsFirstWeek => Monday == FirstMonday;
    /// <summary>Today is in this week, is a training day, and isn't done yet.</summary>
    public bool TodayToGo => Days.Any(d => d.IsToday && d.Kind == WeekChipKind.Upcoming);
    public string Headline => WeeklyRecap.Headline(Ring, IsCurrent, TodayToGo, IsFirstWeek);
}

/// <summary>One exercise in the day preview: its working and drop sets and its best set.</summary>
public sealed record RecapDayExercise(int ExerciseId, string Name, int WorkingSets, int DropSets, double BestKg, int BestReps,
    int? BestLeft = null, int? BestRight = null);

/// <summary>A day of the recap's strip opened (0.28.0): what was logged, PRs first.</summary>
public sealed record RecapDayDetail(
    DateOnly Date,
    bool CheckedIn,
    string? Name,
    int PickedExercises,
    bool CardioOnly,
    int? CardioMinutes,
    IReadOnlyList<RecapPr> Prs,
    IReadOnlyList<RecapDayExercise> Exercises,
    int Sets,
    int Warmups,
    double VolumeKg)
{
    public string Subtitle => RecapDayText.Subtitle(CheckedIn, Name, PickedExercises, CardioOnly);
}

/// <summary>
/// The weekly recap (0.28.0): a week's ring, day strip, streak, muscle map, PRs, volume, points and badges, all from the
/// phone's own data with the existing rules (<see cref="StreakCalculator"/>, <see cref="PrCalculator"/>, the points
/// ledger, <see cref="BadgeService"/>), and the day preview.
/// </summary>
public class RecapService(IDbContextFactory<AppDbContext> dbFactory, BadgeService? badges = null)
{
    private readonly BadgeService _badges = badges ?? new BadgeService(dbFactory);

    /// <summary>The first week the recap reaches: the week of the first workout or set. This week with nothing logged.</summary>
    public async Task<DateOnly> FirstMondayAsync(int userId, DateOnly? today = null)
    {
        var day = today ?? AppClock.Today;
        await using var db = await dbFactory.CreateDbContextAsync();
        return WeeklyRecap.FirstMonday(await FirstLoggedAsync(db, userId), day);
    }

    private static async Task<DateOnly?> FirstLoggedAsync(AppDbContext db, int userId)
    {
        var logs = await db.WorkoutLogs.Where(w => w.UserId == userId).Select(w => (DateOnly?)w.Date).MinAsync();
        var sets = await db.SetLogs.Where(s => s.UserId == userId).Select(s => (DateOnly?)s.Date).MinAsync();
        return (logs, sets) switch
        {
            ({ } l, { } s) => l < s ? l : s,
            ({ } l, null) => l,
            (null, { } s) => s,
            _ => null
        };
    }

    /// <summary>The week containing <paramref name="anyDay"/>, as of <paramref name="today"/>. Badges are left out with
    /// <paramref name="withBadges"/> false (Home's line and card don't show them).</summary>
    public async Task<RecapWeek> GetWeekAsync(int userId, DateOnly anyDay, DateOnly? today = null, bool withBadges = true)
    {
        var now = today ?? AppClock.Today;
        var monday = PointsCalculator.MondayOf(anyDay);
        var sunday = monday.AddDays(6);
        var last = sunday < now ? sunday : now;   // this week counts up to today

        await using var db = await dbFactory.CreateDbContextAsync();
        var (dates, schedule, choices, rule) = await StreakService.LoadAsync(db, userId, now);
        var firstLogged = await FirstLoggedAsync(db, userId);
        var firstMonday = WeeklyRecap.FirstMonday(firstLogged, now);

        // Ring and strip: the same replay as Home's This week row
        var timeline = StreakCalculator.Timeline(dates, schedule, choices, now, monday, sunday, rule);
        DateOnly? firstSchedule = schedule.Count == 0 ? null : schedule[0].EffectiveFrom;
        DateOnly? firstWorkout = dates.Count == 0 ? null : dates.Min();
        var since = (firstSchedule, firstWorkout) switch
        {
            ({ } s, { } w) => s < w ? s : w,
            ({ } s, null) => s,
            (null, { } w) => w,
            _ => now
        };
        var chips = WeekRow.BuildWeek(monday, timeline, now, rule.Frozen, since);
        // Training days before the user started can't have been missed: they leave the plan, as on Home they show as rest
        var ring = WeeklyRecap.Ring(timeline.Where(t => t.Date >= since));

        // Streak on the week's last day (today for this week), and how much it grew over the week
        var streakEnd = monday > now ? 0 : StreakCalculator.Calculate(dates.Where(d => d <= last), schedule, choices, last, rule).Current;
        var dayBefore = monday.AddDays(-1);
        var streakBefore = StreakCalculator.Calculate(dates.Where(d => d <= dayBefore), schedule, choices, dayBefore, rule).Current;

        // The week's sets: the muscle map, volume and the strip's "something logged"
        var weekSets = await db.SetLogs.AsNoTracking()
            .Where(s => s.UserId == userId && s.Date >= monday && s.Date <= sunday)
            .Select(s => new { s.Date, s.ExerciseId, s.SetNumber, s.Kind, s.Reps, s.WeightKg, s.Exercise.MuscleGroup, s.Exercise.Name, BuiltIn = s.Exercise.OwnerUserId == null })
            .ToListAsync();
        var muscles = MuscleMap.Count(weekSets.Select(s => new MuscleSet(s.Date, s.ExerciseId, (Muscle)s.MuscleGroup, s.Kind, s.Name, s.BuiltIn)),
            monday, sunday);
        var (volume, setCount) = WeeklyRecap.Volume(weekSets.Select(s => new SetEntry(s.Date, s.SetNumber, s.Kind, s.Reps, s.WeightKg)));

        var logDays = dates.Where(d => d >= monday && d <= sunday).ToHashSet();
        var setDays = weekSets.Select(s => s.Date).ToHashSet();
        var days = chips.Select(c => new RecapDay(c.Date, c.Kind, c.IsToday, logDays.Contains(c.Date), setDays.Contains(c.Date))).ToList();

        var prs = await PrsAsync(db, userId, monday, sunday);
        var points = await db.PointsEntries.Where(p => p.UserId == userId && p.Date >= monday && p.Date <= sunday)
            .SumAsync(p => (int?)p.Amount) ?? 0;
        var reached = withBadges && monday <= now ? await _badges.GetReachedAsync(userId, monday, last) : [];

        return new RecapWeek(monday, now, firstMonday, days, ring, streakEnd, WeeklyRecap.StreakGain(streakBefore, streakEnd),
            firstLogged is { } f && f >= monday && f <= sunday ? f : null,
            muscles, prs, volume, setCount, points, reached);
    }

    /// <summary>The PRs from <paramref name="from"/> to <paramref name="until"/>: one per exercise per day (the PR rule),
    /// in date order, each with the record it beat.</summary>
    private static async Task<IReadOnlyList<RecapPr>> PrsAsync(AppDbContext db, int userId, DateOnly from, DateOnly until)
    {
        // Only exercises trained in the period can have a PR in it
        var ids = await db.SetLogs.Where(s => s.UserId == userId && s.Kind == SetKind.Working && s.Date >= from && s.Date <= until)
            .Select(s => s.ExerciseId).Distinct().ToListAsync();
        if (ids.Count == 0) return [];
        var sets = await db.SetLogs.Where(s => s.UserId == userId && s.Kind == SetKind.Working && ids.Contains(s.ExerciseId) && s.Date <= until)
            .Select(s => new { s.ExerciseId, Entry = new SetEntry(s.Date, s.SetNumber, s.Kind, s.Reps, s.WeightKg, s.RepsLeft, s.RepsRight) })
            .ToListAsync();
        var adjustments = (await db.PrAdjustments.AsNoTracking().Where(a => a.UserId == userId && ids.Contains(a.ExerciseId)).ToListAsync())
            .ToLookup(a => a.ExerciseId);
        var names = await db.Exercises.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Name);

        var result = new List<RecapPr>();
        foreach (var g in sets.GroupBy(s => s.ExerciseId))
        {
            var entries = PrCalculator.Compute(g.Select(s => s.Entry),
                adjustments[g.Key].Select(a => new Core.PrAdjustment(a.Date, a.WeightKg, a.Reps, a.OneRepMaxKg, a.RepsLeft, a.RepsRight))).Entries;
            for (var i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.Kind != PrEntryKind.Pr || e.Date < from || e.Date > until) continue;
                var beat = i > 0 ? entries[i - 1] : null;
                result.Add(new RecapPr(g.Key, names.GetValueOrDefault(g.Key, "Exercise"), e.Date, e.WeightKg, e.Reps,
                    beat?.WeightKg, beat?.Reps, e.Left, e.Right, beat?.Left, beat?.Right));
            }
        }
        return result.OrderBy(p => p.Date).ThenBy(p => p.ExerciseName).ToList();
    }

    /// <summary>A day of the strip: the workout's name, the exercises with their best sets, PRs first, and the volume.
    /// Null when nothing was logged that day.</summary>
    public async Task<RecapDayDetail?> GetDayAsync(int userId, DateOnly date)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var log = await db.WorkoutLogs.AsNoTracking().Where(w => w.UserId == userId && w.Date == date)
            .Select(w => new { w.Name, DayName = w.SplitDay == null ? null : w.SplitDay.Name, w.ExerciseIds, w.CardioOnly, w.CardioMinutes })
            .FirstOrDefaultAsync();
        var sets = await db.SetLogs.AsNoTracking().Where(s => s.UserId == userId && s.Date == date)
            .Select(s => new { s.ExerciseId, s.Exercise.Name, s.SetNumber, s.Kind, s.Reps, s.WeightKg, s.RepsLeft, s.RepsRight })
            .ToListAsync();
        if (log is null && sets.Count == 0) return null;

        var exercises = sets.Where(s => s.Kind is SetKind.Working or SetKind.Drop)
            .GroupBy(s => s.ExerciseId)
            .Select(g =>
            {
                var best = g.Where(s => s.Kind == SetKind.Working).DefaultIfEmpty(g.First())
                    .OrderByDescending(s => s.WeightKg).ThenByDescending(s => PerHand.TotalReps(s.Reps, s.RepsLeft, s.RepsRight)).First();
                return new RecapDayExercise(g.Key, g.First().Name, g.Count(s => s.Kind == SetKind.Working),
                    g.Count(s => s.Kind == SetKind.Drop), best.WeightKg, best.Reps, best.RepsLeft, best.RepsRight);
            })
            .OrderBy(e => sets.Where(s => s.ExerciseId == e.ExerciseId).Min(s => s.SetNumber))
            .ThenBy(e => e.Name)
            .ToList();
        var (volume, counted) = WeeklyRecap.Volume(sets.Select(s => new SetEntry(date, s.SetNumber, s.Kind, s.Reps, s.WeightKg)));

        return new RecapDayDetail(date, log is not null, log?.Name ?? log?.DayName,
            LiveWorkoutRules.ParseIds(log?.ExerciseIds).Count, log?.CardioOnly == true, log?.CardioMinutes,
            await PrsAsync(db, userId, date, date), exercises, counted, sets.Count(s => s.Kind == SetKind.Warmup), volume);
    }

    /// <summary>The Monday of the week whose Home "last week" card was closed last, or null.</summary>
    public async Task<DateOnly?> GetCardClosedWeekAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Users.Where(u => u.Id == userId).Select(u => u.RecapCardClosedWeek).FirstOrDefaultAsync();
    }

    /// <summary>Closes Home's "last week" card for that week; next week's comes on its own Monday.</summary>
    public async Task CloseCardAsync(int userId, DateOnly monday)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(u => u.SetProperty(x => x.RecapCardClosedWeek, monday));
    }
}
