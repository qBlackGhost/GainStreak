using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Services;

/// <summary>One option on the missed-day card. <see cref="Week"/> is the 7 days from today if it is chosen, for the day
/// strip; null for skipping. <see cref="ConfirmLabel"/> is the button that stores it.</summary>
public record MissedDayOption(MissChoice Choice, string Title, string Detail, string ConfirmLabel,
    IReadOnlyList<WeekPreviewDay>? Week = null);

/// <summary>An option with no uses left this week: shown greyed, in its place.</summary>
public record MissedDayUsed(MissChoice Choice, string Title, string Text);

/// <summary>What Home shows the day after a missed training day. <see cref="Options"/> are the ones available,
/// <see cref="Used"/> the used-up ones. <see cref="HasDayName"/>: the split names the missed day.
/// <see cref="CanEarnWeekBonus"/>: the missed day's week can still earn one.</summary>
public record MissedDayPrompt(DateOnly MissedDate, string MissedDayName, bool HasDayName, int StreakAtStake, int ShiftWeeksLeft,
    int MakeUpsLeft, IReadOnlyList<MissedDayOption> Options, IReadOnlyList<MissedDayUsed> Used, bool CanEarnWeekBonus);

public record MissedDayResult(bool Success, string? Error = null, StreakResult? Streak = null, PointsSync? Points = null);

/// <summary>
/// The missed-day choice: the day after a missed training day with a streak at stake, the user picks
/// "Shift my week a day", "Use my rest day" or "Skip it".
/// The choice is stored (one <see cref="MissedDayChoice"/> per missed day) and final.
/// </summary>
public class MissedDayService(IDbContextFactory<AppDbContext> dbFactory, StreakService streaks, PointsService points)
{
    public const string ShiftWeekTitle = "Shift my week a day";
    public const string MakeUpTitle = "Use my rest day";
    public const string ContinueTitle = "Skip it";

    /// <summary>The card's contents, or null unless the streak status is <see cref="StreakStatus.NeedsChoice"/>.</summary>
    public async Task<MissedDayPrompt?> GetPromptAsync(int userId, DateOnly? today = null)
    {
        var day = today ?? AppClock.Today;
        var streak = await streaks.GetAsync(userId, day);
        if (streak is not { Status: StreakStatus.NeedsChoice, OwedDay: { } missed }) return null;

        await using var db = await dbFactory.CreateDbContextAsync();
        if (await SessionOpenOnAsync(db, userId, missed)) return null;
        return await BuildPromptAsync(db, userId, streak.Current, missed, day);
    }

    /// <summary>What the streak needs if no workout is finished on <paramref name="day"/> (0.29.0): behind "Streak at risk"
    /// and "Train today or tomorrow to keep your streak.", which only show when they are true.</summary>
    public async Task<StreakRisk> RiskAsync(int userId, DateOnly day)
    {
        var streak = await streaks.GetAsync(userId, day);
        if (streak.Status is not (StreakStatus.PendingToday or StreakStatus.AtRisk or StreakStatus.NeedsChoice)) return StreakRisk.None;

        await using var db = await dbFactory.CreateDbContextAsync();
        var choices = await StreakService.LoadChoicesAsync(db, userId);
        var rule = await StreakService.LoadRestRuleAsync(db, userId, day);
        var (week, _, hasSplit) = await CurrentWeekAsync(db, userId, day);
        var missed = streak.Status == StreakStatus.NeedsChoice && streak.OwedDay is { } owed ? owed : day;
        return MissedDayRules.Risk(streak, MissedDayRules.CanBeSaved(week, hasSplit, missed, choices), rule.IsFrozen(day.AddDays(1)));
    }

    /// <summary>A live workout that started on <paramref name="missed"/> and is still running past midnight (0.28.0):
    /// that day isn't missed yet, so the choice waits until the session ends.</summary>
    private static Task<bool> SessionOpenOnAsync(AppDbContext db, int userId, DateOnly missed) =>
        db.LiveWorkouts.AnyAsync(l => l.UserId == userId && l.EndedAt == null && l.Date == missed);

    /// <summary>
    /// Stores the choice for yesterday's missed day, then recalculates the streak and syncs points. Refused (with a
    /// message, never an exception) unless the status is still NeedsChoice, the missed day is yesterday and the option
    /// is available. "Shift my week a day" also moves the split one day later and records the new week from today.
    /// </summary>
    public async Task<MissedDayResult> ChooseAsync(int userId, MissChoice choice, DateOnly? today = null)
    {
        var day = today ?? AppClock.Today;
        var streak = await streaks.GetAsync(userId, day);
        if (streak is not { Status: StreakStatus.NeedsChoice, OwedDay: { } missed } || missed != day.AddDays(-1))
            return new MissedDayResult(false, "Nothing to choose today.");

        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            if (await SessionOpenOnAsync(db, userId, missed))
                return new MissedDayResult(false, "Finish yesterday's workout first.");
            var prompt = await BuildPromptAsync(db, userId, streak.Current, missed, day);
            if (prompt.Options.All(o => o.Choice != choice))
                return new MissedDayResult(false, "That option isn't available.");

            await using var tx = await db.Database.BeginTransactionAsync();
            db.MissedDayChoices.Add(new MissedDayChoice { UserId = userId, Date = missed, Choice = choice });
            if (choice == MissChoice.ShiftWeek && !await ShiftWeekAsync(db, userId, day))
                return new MissedDayResult(false, "Pick a split first.");
            try
            {
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch (DbUpdateException)
            {
                // the unique (user, date) index: another tap or window already chose
                return new MissedDayResult(false, "You've already chosen for that day.");
            }
        }

        var result = await streaks.RecalculateAsync(userId, day);
        return new MissedDayResult(true, Streak: result, Points: await points.SyncAsync(userId, day));
    }

    private async Task<MissedDayPrompt> BuildPromptAsync(AppDbContext db, int userId, int atStake, DateOnly missed, DateOnly today)
    {
        var (dates, schedule, choices, rule) = await StreakService.LoadAsync(db, userId, today);
        var (week, names, hasSplit) = await CurrentWeekAsync(db, userId, today);
        var missedDay = TodayPlan.Resolve(week, names, missed);
        // The strip's boxes are narrow: without a split, "Train" instead of "Workout"
        var stripNames = hasSplit ? names : ["Train"];

        var monday = PointsCalculator.MondayOf(missed);
        var timeline = StreakCalculator.Timeline(dates, schedule, choices, today, monday, monday.AddDays(6), rule);
        var canEarn = PointsCalculator.WeekCanStillEarn(monday, timeline, schedule.Count == 0 ? null : schedule[0].EffectiveFrom);

        var shiftsLeft = MissedDayRules.Left(MissChoice.ShiftWeek, missed, choices);
        var makeUpsLeft = MissedDayRules.Left(MissChoice.ShiftToRest, missed, choices);
        var options = new List<MissedDayOption>();
        var used = new List<MissedDayUsed>();

        if (hasSplit)
        {
            if (shiftsLeft > 0)
                options.Add(new MissedDayOption(MissChoice.ShiftWeek, ShiftWeekTitle, "Your plan stays a day later · once a week",
                    "Shift my week", MissedDayRules.ShiftPreview(week, stripNames, today)));
            else used.Add(new MissedDayUsed(MissChoice.ShiftWeek, ShiftWeekTitle, "Used this week"));
        }

        if (MissedDayRules.HasRestDay(week))
        {
            if (makeUpsLeft > 0)
                options.Add(new MissedDayOption(MissChoice.ShiftToRest, MakeUpTitle,
                    $"Back to normal {MissedDayRules.MakeUpBackOn(week, today).DayOfWeek} · {makeUpsLeft} left this week",
                    MakeUpTitle, MissedDayRules.MakeUpPreview(week, stripNames, today)));
            else used.Add(new MissedDayUsed(MissChoice.ShiftToRest, MakeUpTitle,
                $"{MissedDayRules.MaxMakeUpsPerWeek} of {MissedDayRules.MaxMakeUpsPerWeek} used"));
        }

        var plan = TodayPlan.Resolve(week, names, today);
        options.Add(new MissedDayOption(MissChoice.Continue, ContinueTitle,
            (plan.IsTraining ? $"{plan.Title} today as planned" : "Rest today") + (canEarn ? " · no week bonus" : ""),
            "Reset streak to 0"));

        return new MissedDayPrompt(missed, missedDay.Title, hasSplit && missedDay.IsTraining, atStake, shiftsLeft, makeUpsLeft,
            options, used, canEarn);
    }

    /// <summary>The user's current week and day names. Without a usable split it's the latest schedule row (or every
    /// day a training day with no schedule at all), with every training day called "Workout".</summary>
    internal static async Task<(IReadOnlyList<ScheduleSlot> Week, IReadOnlyList<string> Names, bool HasSplit)> CurrentWeekAsync(
        AppDbContext db, int userId, DateOnly today)
    {
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId);
        if (user.SelectedSplitId is { } splitId
            && await LoadSplitAsync(db, splitId, tracked: false) is { } split
            && SplitSchedule.Resolve(split, user) is { } resolved)
            return (resolved.Week, resolved.Days.Select(d => d.Name).ToList(), true);

        var pattern = await db.UserSchedules.AsNoTracking()
            .Where(s => s.UserId == userId && s.EffectiveFrom <= today)
            .OrderByDescending(s => s.EffectiveFrom)
            .Select(s => s.WeekPattern)
            .FirstOrDefaultAsync() ?? "WWWWWWW";
        return (WeekSchedule.Build(pattern, DayOfWeek.Monday, 1), ["Workout"], false);
    }

    /// <summary>Moves the selected split one day later: a preset's start day, or every weekday of a custom split.
    /// Then records the new week from today (replacing a row already there for today). Changes are saved by the caller.</summary>
    private static async Task<bool> ShiftWeekAsync(AppDbContext db, int userId, DateOnly today)
    {
        var user = await db.Users.FirstAsync(u => u.Id == userId);
        if (user.SelectedSplitId is not { } splitId || await LoadSplitAsync(db, splitId, tracked: true) is not { } split)
            return false;

        if (split.OwnerUserId is null)
            user.SplitStartDay = Next(user.SplitStartDay ?? DayOfWeek.Monday);
        else
        {
            foreach (var d in split.Days.Where(d => d.Weekday is not null))
                d.Weekday = Next(d.Weekday!.Value);
            // Custom splits rotate Monday-first by Order, so the day that wrapped from Sunday to Monday comes first now
            var order = 1;
            foreach (var d in split.Days.OrderBy(d => d.Weekday is null).ThenBy(d => ((int)(d.Weekday ?? 0) + 6) % 7))
                d.Order = order++;
        }

        if (SplitSchedule.Resolve(split, user) is not { } resolved) return false;
        var pattern = WeekPattern.From(resolved.Week);
        var row = await db.UserSchedules.FirstOrDefaultAsync(s => s.UserId == userId && s.EffectiveFrom == today);
        if (row is null)
            db.UserSchedules.Add(new UserSchedule { UserId = userId, EffectiveFrom = today, WeekPattern = pattern, SplitId = splitId });
        else
        {
            row.WeekPattern = pattern;
            row.SplitId = splitId;
        }
        return true;
    }

    private static Task<WorkoutSplit?> LoadSplitAsync(AppDbContext db, int splitId, bool tracked)
    {
        var q = db.WorkoutSplits.Include(s => s.Days).Include(s => s.Variants);
        return (tracked ? q : q.AsNoTracking()).FirstOrDefaultAsync(s => s.Id == splitId);
    }

    private static DayOfWeek Next(DayOfWeek d) => (DayOfWeek)(((int)d + 1) % 7);
}
