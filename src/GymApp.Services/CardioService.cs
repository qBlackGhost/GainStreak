using System;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Services;

/// <summary>An open cardio timer as Home's card shows it. <see cref="GymName"/> is the gym it's checked against; null
/// when the workout wasn't verified and the timer runs unchecked.</summary>
public record CardioInfo(int Id, DateOnly Date, int? GymId, string? GymName, CardioClock Clock, CardioPause? Pause)
{
    public bool IsChecked => Clock.IsChecked;
    public bool IsRunning => Clock.RunningSince is not null;
    public int Seconds(DateTime now) => CardioRules.Seconds(Clock, now);
}

/// <summary>How a cardio timer ended: the minutes saved onto the log, the points they earn, and the log's points sync
/// for Home. <see cref="Minutes"/> 0: nothing was saved.</summary>
public record CardioEndResult(bool Success, string? Error = null, int Minutes = 0, int Points = 0, LogResult? Log = null);

/// <summary>
/// The cardio timer after a live workout (0.18.2, phones). Started from the prompt after Finish; the minutes go onto
/// the day's workout log through <see cref="WorkoutService.SetCardioForTodayAsync"/>, so they earn points as typed
/// minutes did. When the workout was verified at a gym, the card checks the phone's position while it runs
/// (<see cref="CheckAsync"/>, rules in <see cref="CardioRules"/>); the position itself is never stored. Like a live
/// workout it stops by itself after 4 hours, and what it counted is saved.
/// </summary>
/// <param name="clock">For tests; the app uses <see cref="AppClock"/>, so the TestBench can move it.</param>
public class CardioService(IDbContextFactory<AppDbContext> dbFactory, WorkoutService workouts, TimeProvider? clock = null,
    WorkoutSessionSignal? signal = null)
{
    private DateTime Now => clock is null ? AppClock.Now : clock.GetLocalNow().DateTime;
    private DateOnly Today => DateOnly.FromDateTime(Now);

    /// <summary>Starts the timer for today's logged workout; checked against its gym when it was verified at one that
    /// has a position. An open timer is returned as it is.</summary>
    public async Task<(CardioInfo? Cardio, string? Error)> StartAsync(int userId)
    {
        if (await GetOpenAsync(userId) is { } open) return (open, null);
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            // Without a logged workout (cardio on its own, 0.28.0) there is no verified gym: the timer runs unchecked
            var log = await db.WorkoutLogs.AsNoTracking().FirstOrDefaultAsync(w => w.UserId == userId && w.Date == Today);
            int? gymId = null;
            if (log is { Verified: true, GymId: { } id }
                && await db.Gyms.AnyAsync(g => g.Id == id && g.Latitude != null && g.Longitude != null))
                gymId = id;
            var now = Now;
            db.CardioSessions.Add(new CardioSession
            {
                UserId = userId, Date = Today, GymId = gymId, StartedAt = now, RunningSince = now,
                LastAtGymAt = gymId is null ? null : now,   // the workout was just verified there
            });
            await db.SaveChangesAsync();
        }
        signal?.Raise();
        return (await GetOpenAsync(userId), null);
    }

    /// <summary>The open timer, or null. One past 4 hours is stopped and saved here first.</summary>
    public async Task<CardioInfo?> GetOpenAsync(int userId)
    {
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var open = await db.CardioSessions.Include(c => c.Gym).FirstOrDefaultAsync(c => c.UserId == userId && c.EndedAt == null);
            if (open is null) return null;
            if (!LiveWorkoutRules.MustStop(open.StartedAt, open.Date, Now)) return Info(open);
        }
        await StopIfDueAsync(userId);
        return null;
    }

    /// <summary>Saves and ends a timer past 4 hours. True when it did.</summary>
    public async Task<bool> StopIfDueAsync(int userId)
    {
        int minutes, id;
        DateOnly date;
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var open = await db.CardioSessions.FirstOrDefaultAsync(c => c.UserId == userId && c.EndedAt == null);
            if (open is null || !LiveWorkoutRules.MustStop(open.StartedAt, open.Date, Now)) return false;
            var stopAt = LiveWorkoutRules.StopAt(open.StartedAt, open.Date);
            minutes = CardioRules.Minutes(CardioRules.SecondsAtStop(ClockOf(open), stopAt));
            open.CountedSeconds = CardioRules.SecondsAtStop(ClockOf(open), stopAt);
            open.RunningSince = null;
            open.EndedAt = stopAt;
            open.SavedMinutes = minutes;
            date = open.Date;
            id = open.Id;
            await db.SaveChangesAsync();
        }
        await SaveMinutesAsync(userId, id, minutes, date);
        signal?.Raise();
        return true;
    }

    /// <summary>The user's Pause. The time so far is kept.</summary>
    public Task<CardioInfo?> PauseAsync(int userId) => UpdateAsync(userId, c =>
    {
        if (c.RunningSince is null) return;
        c.CountedSeconds = CardioRules.Seconds(ClockOf(c), Now);
        c.RunningSince = null;
        c.PauseReason = CardioSession.ByUser;
    });

    /// <summary>Resume, after the user's Pause or after leaving the gym. Away from it, the next check pauses it again.</summary>
    public Task<CardioInfo?> ResumeAsync(int userId) => UpdateAsync(userId, c =>
    {
        if (c.RunningSince is not null) return;
        c.RunningSince = Now;
        c.PauseReason = null;
    });

    /// <summary>
    /// One fix from the phone, while the timer is open. Unchecked timers and unusable fixes change nothing (a vague fix
    /// indoors isn't a sign of being elsewhere). At the gym: the time since the last check counts, and a timer paused
    /// for leaving starts again. Away: a running timer pauses, counting only up to the last check that found it there.
    /// </summary>
    public Task<CardioInfo?> CheckAsync(int userId, LocationFix fix) => UpdateAsync(userId, c =>
    {
        if (c.Gym is not { Latitude: { } lat, Longitude: { } lon } gym || !GymProximity.IsUsable(fix)) return;
        var spot = new GymSpot(gym.Id, gym.Name, lat, lon, gym.OwnerUserId is not null);
        if (GymProximity.Nearest(fix, [spot]) is not null)
        {
            c.LastAtGymAt = Now;
            if (c.PauseReason == CardioSession.LeftGym) { c.RunningSince = Now; c.PauseReason = null; }
            return;
        }
        if (c.RunningSince is null) return;
        c.CountedSeconds = CardioRules.SecondsWhenLeft(ClockOf(c));
        c.RunningSince = null;
        c.PauseReason = CardioSession.LeftGym;
    });

    /// <summary>Finish cardio: saves the whole minutes onto the day's log and ends the timer. Under a minute saves
    /// nothing.</summary>
    public async Task<CardioEndResult> FinishAsync(int userId)
    {
        if (await GetOpenAsync(userId) is not { } open) return new CardioEndResult(false, "This cardio session has ended.");
        var minutes = CardioRules.Minutes(open.Seconds(Now));
        var (log, points) = await SaveMinutesAsync(userId, open.Id, minutes, open.Date);
        if (log is { Success: false }) return new CardioEndResult(false, log.Error);
        await UpdateAsync(userId, c =>
        {
            c.CountedSeconds = CardioRules.Seconds(ClockOf(c), Now);
            c.RunningSince = null;
            c.EndedAt = Now;
            c.SavedMinutes = minutes;
        });
        signal?.Raise();
        return new CardioEndResult(true, null, minutes, points, log);
    }

    /// <summary>Where a finished session's minutes go (0.28.0): onto today's log when there is one; else, as the day's own
    /// log when cardio alone counts (a rest day, long enough); else nowhere but the session, and nothing is earned. A
    /// day's sessions add up on its log. The total is set rather than added, so saving a session twice counts it once.
    /// Also returns the points this session added.</summary>
    private async Task<(LogResult? Log, int Points)> SaveMinutesAsync(int userId, int sessionId, int minutes, DateOnly date)
    {
        if (minutes <= 0) return (null, 0);
        bool hasLog;
        int logged, total;
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var log = await db.WorkoutLogs.AsNoTracking().FirstOrDefaultAsync(w => w.UserId == userId && w.Date == date);
            hasLog = log is not null;
            logged = log?.CardioMinutes ?? 0;
            var earlier = hasLog
                ? await db.CardioSessions.Where(c => c.UserId == userId && c.Date == date && c.Id != sessionId && c.EndedAt != null)
                    .SumAsync(c => c.SavedMinutes ?? 0)
                : 0;
            // The log can hold more than the sessions do (minutes typed at Finish): it never goes down
            total = Math.Min(Math.Max(logged, earlier + minutes), PointsCalculator.MaxCardioMinutes);
        }
        var saved = hasLog
            ? await workouts.SetCardioForTodayAsync(userId, total, date)
            : await workouts.LogCardioOnlyAsync(userId, total, date);
        if (!hasLog && !saved.Success) return (null, 0);   // a training day, or too short: the minutes stay on the session
        return (saved, saved.Success ? PointsCalculator.CardioPoints(total) - PointsCalculator.CardioPoints(logged) : 0);
    }

    private async Task<CardioInfo?> UpdateAsync(int userId, Action<CardioSession> change)
    {
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var open = await db.CardioSessions.Include(c => c.Gym).FirstOrDefaultAsync(c => c.UserId == userId && c.EndedAt == null);
            if (open is null) return null;
            if (!LiveWorkoutRules.MustStop(open.StartedAt, open.Date, Now))
            {
                change(open);
                await db.SaveChangesAsync();
                if (open.EndedAt is not null) return null;
                return Info(open);
            }
        }
        await StopIfDueAsync(userId);
        return null;
    }

    private static CardioClock ClockOf(CardioSession c) => new(c.CountedSeconds, c.RunningSince, c.LastAtGymAt, c.GymId is not null);

    private static CardioInfo Info(CardioSession c) => new(c.Id, c.Date, c.GymId, c.Gym?.Name, ClockOf(c),
        c.PauseReason switch { CardioSession.ByUser => CardioPause.User, CardioSession.LeftGym => CardioPause.LeftGym, _ => null });
}
