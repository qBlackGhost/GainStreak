namespace GymApp.Core;

/// <summary>One of your own workouts at a gym: the day and this phone's gym id.</summary>
public sealed record GymVisit(DateOnly Date, int GymId);

/// <summary>A day you and a friend trained at the same gym.</summary>
public sealed record SharedSession(DateOnly Date, string GymName);

/// <summary>
/// "Trained together" (backlog 8): the days a friend's shared check-in and your own workout name the same gym. Worked
/// out on the phone from what it already has, over the friends map's 30 days; nothing is sent anywhere. Only the friend
/// has to share check-ins. A custom gym never matches (its id means nothing on another phone), and there are no times,
/// so "together" means the same gym on the same day.
/// </summary>
public static class TrainedTogether
{
    /// <summary>Per friend id, newest first, one per day. Friends with no shared day are left out.</summary>
    public static IReadOnlyDictionary<int, IReadOnlyList<SharedSession>> ByFriend(
        IEnumerable<GymVisit> yours, IEnumerable<FriendCheckIn> theirs, DateOnly today)
    {
        var mine = yours.Select(v => (v.Date, v.GymId)).ToHashSet();
        return theirs
            .Where(c => !c.IsCustomGym && FriendMapRules.InRange(c.Date, today, MapRange.Month) && mine.Contains((c.Date, c.GymId)))
            .GroupBy(c => c.FriendUserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<SharedSession>)g
                .DistinctBy(c => c.Date)
                .OrderByDescending(c => c.Date)
                .Select(c => new SharedSession(c.Date, c.GymName))
                .ToList());
    }
}
