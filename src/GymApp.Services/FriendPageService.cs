using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Data;
using GymApp.Social;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Services;

/// <summary>A friend's page: you and them on this week's and the all-time board (the all-time rows' points are the
/// totals), the days you trained together and the gyms they checked in at, both newest first. Stale when any of it came
/// from the cache. Badges are read separately (<see cref="IBadgeShareService"/>).</summary>
public sealed record FriendPage(
    LeaderboardRow YouThisWeek, LeaderboardRow FriendThisWeek,
    LeaderboardRow YouAllTime, LeaderboardRow FriendAllTime,
    IReadOnlyList<SharedSession> Together, IReadOnlyList<FriendCheckIn> Visits) : ICachedResult
{
    public bool IsStale { get; init; }
    public DateTime? FetchedAt { get; init; }
}

/// <summary>
/// The friend page and the "trained together" counts (backlog 8). Only puts together what the app already reads, the
/// leaderboard and friends' shared check-ins, with your own workouts, so it works with both the Remote and the Local
/// services and needs nothing new from the server. Only reads.
/// </summary>
public class FriendPageService(
    ILeaderboardService leaderboard, IFriendCheckInSource checkIns, IDbContextFactory<AppDbContext> dbFactory)
{
    /// <summary>The page, or null when <paramref name="friendId"/> isn't on your board (not a friend any more, or
    /// nothing was ever fetched while offline).</summary>
    /// <param name="friendId">The friend service's id (a server id in remote mode), as the board rows carry it.</param>
    public async Task<FriendPage?> GetAsync(int userId, int friendId, DateOnly? today = null)
    {
        var day = today ?? AppClock.Today;
        var week = await leaderboard.GetAsync(userId, LeaderboardPeriod.ThisWeek, day);
        var all = await leaderboard.GetAsync(userId, LeaderboardPeriod.AllTime, day);
        if (week?.You is not { } youWeek || all?.You is not { } youAll) return null;
        var friendWeek = week.Rows.FirstOrDefault(r => !r.IsYou && r.UserId == friendId);
        var friendAll = all.Rows.FirstOrDefault(r => !r.IsYou && r.UserId == friendId);
        if (friendWeek is null || friendAll is null) return null;

        var (raw, together) = await ReadAsync(userId, day);
        var visits = raw.Where(c => c.FriendUserId == friendId && FriendMapRules.InRange(c.Date, day, MapRange.Month))
            .OrderByDescending(c => c.Date).ToList();

        ICachedResult[] reads = raw is ICachedResult cached ? [week, all, cached] : [week, all];
        var stale = reads.Where(r => r.IsStale).ToList();
        return new FriendPage(youWeek, friendWeek, youAll, friendAll, together.GetValueOrDefault(friendId) ?? [], visits)
        {
            IsStale = stale.Count > 0,
            // The oldest of what's out of date, else the board's own time
            FetchedAt = stale.Count > 0 ? stale.Min(r => r.FetchedAt) : week.FetchedAt
        };
    }

    /// <summary>How many days in the last 30 you trained with each friend; friends with none are left out.</summary>
    public async Task<IReadOnlyDictionary<int, int>> GetTogetherCountsAsync(int userId, DateOnly? today = null)
    {
        var (_, together) = await ReadAsync(userId, today ?? AppClock.Today);
        return together.ToDictionary(t => t.Key, t => t.Value.Count);
    }

    private async Task<(IReadOnlyList<FriendCheckIn> CheckIns, IReadOnlyDictionary<int, IReadOnlyList<SharedSession>> Together)>
        ReadAsync(int userId, DateOnly today)
    {
        var since = FriendMapRules.WindowStart(today);
        var theirs = await checkIns.GetFriendGymCheckInsAsync(userId, since);
        await using var db = await dbFactory.CreateDbContextAsync();
        var mine = await db.WorkoutLogs.AsNoTracking()
            .Where(l => l.UserId == userId && l.GymId != null && l.Date >= since)
            .Select(l => new GymVisit(l.Date, l.GymId!.Value))
            .ToListAsync();
        return (theirs, TrainedTogether.ByFriend(mine, theirs, today));
    }
}
