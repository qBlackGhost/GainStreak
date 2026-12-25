namespace GymApp.Contracts;

/// <summary>One projected day: what the stats will be on <see cref="Date"/> if nothing new is logged.</summary>
public sealed record StatsDayRequest(DateOnly Date, int TotalPoints, int WeekPoints, int CurrentStreak);

/// <summary>Replaces every day the server holds for you. At most 31 days, no date twice, the first within 2 days of today.
/// <see cref="Split"/> also replaces your active split, for the split usage counts; null means none chosen.
/// <see cref="MainExercises"/> (0.29.0) replaces your main built-in exercise of each muscle group (ids, at most
/// <see cref="MaxMainExercises"/>); null, as older apps send, leaves them as they are.</summary>
public sealed record StatsUploadRequest(IReadOnlyList<StatsDayRequest> Days, ActiveSplitRequest? Split = null,
    IReadOnlyList<int>? MainExercises = null)
{
    public const int MaxMainExercises = 20;
}

/// <summary>Sent as <c>thisWeek</c>, <c>allTime</c> or <c>lastWeek</c>, also in the <c>period</c> query parameter.
/// <see cref="LastWeek"/> (Phase 25) is the finished week before the viewer's current one; older clients never ask for it.</summary>
public enum LeaderboardPeriod { ThisWeek, AllTime, LastWeek }

/// <summary><see cref="Points"/> is what the row is ranked by (the period's points); the level is always the all-time one.
/// <see cref="Avatar"/> is the user's choice in <c>AvatarChoice</c> form, null for the plain initials.
/// <see cref="FeaturedBadge"/> (Phase 25) is the badge shown next to the name as <c>"&lt;id&gt;:&lt;tier&gt;"</c>
/// (<c>"streak:3"</c>), null when they show none or don't share their badges; older clients ignore it.</summary>
public sealed record LeaderboardRowResponse(
    int Rank, int UserId, string Username, int Points, int Level, string LevelName, int CurrentStreak, bool IsYou, string? Avatar = null,
    string? FeaturedBadge = null);

/// <summary>The board for one period. <see cref="WeekStart"/>..<see cref="WeekEnd"/> is the week containing the viewer's today.</summary>
public sealed record LeaderboardResponse(
    LeaderboardPeriod Period, DateOnly WeekStart, DateOnly WeekEnd, IReadOnlyList<LeaderboardRowResponse> Rows);
