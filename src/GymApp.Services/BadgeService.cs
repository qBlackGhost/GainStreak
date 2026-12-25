using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;
using CorePrAdjustment = GymApp.Core.PrAdjustment;

namespace GymApp.Services;

/// <summary>A badge reached, or a tier climbed, by a <see cref="BadgeService.CheckAsync"/> (not by the quiet backfill).</summary>
public sealed record BadgeUnlock(string BadgeId, int Tier, DateOnly EarnedOn);

/// <summary>The badge settings (Phase 25). <paramref name="FeaturedId"/> is what to show next to the name, or null;
/// <paramref name="IsAutomatic"/> when the user hasn't picked one (or their pick is no longer earned).</summary>
public sealed record BadgeSettings(string? FeaturedId, int FeaturedTier, bool IsAutomatic, bool ShowsNone, bool Share, bool Imperial);

/// <summary>One line of the recount sheet (0.28.0): a badge's tier before and after, null where it wasn't earned.</summary>
public sealed record BadgeChange(string BadgeId, int? OldTier, int? NewTier);

/// <summary>The one sheet after a quiet run over the history: how many badges are earned. <paramref name="Recounted"/>:
/// it was the 0.28.0 recount, and <paramref name="Changes"/> says what moved (new first, then raised, lowered, gone).
/// <paramref name="Reset"/>: it was the 1.0 reset, and the badges start from zero.</summary>
public sealed record BadgeHistorySheet(int Count, bool Recounted, IReadOnlyList<BadgeChange> Changes, bool Reset = false);

/// <summary>What one check did: the new unlocks, newest first, and whether this was a quiet run over the history (the
/// first check, or the 0.28.0 recount).</summary>
public sealed record BadgeCheck(IReadOnlyList<BadgeUnlock> Unlocks, bool Backfilled);

/// <summary>A badge tier reached in a period (the weekly recap, 0.28.0); <see cref="On"/> null when the day isn't known.</summary>
public sealed record ReachedBadge(string Id, int Tier, DateOnly? On);

/// <summary>
/// Badges on this phone (Phase 25): builds <see cref="BadgeInputs"/> from the database, runs
/// <see cref="BadgeEvaluator"/> and stores what was earned. Stored tiers only ever go up, so a badge is kept even when
/// the logs behind it are edited or deleted. The first check stores the whole history quietly (already seen) and
/// flags the one "from your history" sheet; later checks return what is new for the unlock sheet. A phone that stored
/// badges before 0.28.0 recounts once, quietly too: <see cref="BadgeCatalog.RecountedIn028"/> are earned again from the
/// history under the new rules, and the sheet lists what changed.
/// </summary>
/// <param name="launchReset">Overrides <see cref="LaunchResetEnabled"/>, for tests.</param>
public class BadgeService(IDbContextFactory<AppDbContext> dbFactory, bool? launchReset = null)
{
    /// <summary>
    /// The one-time 1.0 reset: every badge back to zero, and only what is logged from then on counts. OFF until the 1.0
    /// update is agreed; set it to true in that build (steps: docs/FUTURE_28_BACKLOG.md, "Before the 1.0 App Store
    /// launch"). Never turn it on in a test build: it wipes the testers' badges, and their friends see it.
    /// </summary>
    public static bool LaunchResetEnabled => false;

    /// <summary>The <see cref="BadgeEvent"/> saying the 1.0 reset ran; its date is the first day that counts. It travels in
    /// backups, so restoring a backup from before 1.0 runs the reset again.</summary>
    public const string ResetEvent = "reset-1.0";
    private const string ResetSheetEvent = "reset-sheet";        // the pending sheet is the reset's
    private const string InvitesBaseEvent = "recruiter-base";    // the invites already accepted at the reset

    public const string WeGoJimEvent = "we-go-jim";
    public const string WeekResultEvent = "top-of-the-board";
    public const string InvitesEvent = "recruiter";

    /// <summary>The <see cref="BadgeEvent"/> saying the stored badges follow the 0.28.0 rules. It travels in backups.</summary>
    public const string RulesEvent = "rules";
    private const int RulesVersion = 28;
    private const string RecountSheetEvent = "rules-sheet";      // the pending sheet is the recount's
    private const string WasPrefix = "was:";                     // + badge id: the tier before the recount
    private const int WasNotEarned = -1;

    private static readonly MuscleGroup[] Legs = [MuscleGroup.Quads, MuscleGroup.Hamstrings, MuscleGroup.Glutes, MuscleGroup.Calves];

    /// <summary>
    /// Recomputes the badges and stores what was earned. Call it after anything is logged (the sync hooks), on
    /// foreground and on screen changes. Pass <paramref name="friendCheckIns"/> when they were just fetched: days the
    /// user trained at the same gym as a friend are stored, since the server keeps check-ins only 31 days.
    /// </summary>
    public async Task<BadgeCheck> CheckAsync(int userId, DateOnly? today = null, IReadOnlyList<FriendCheckIn>? friendCheckIns = null)
    {
        var day = today ?? AppClock.Today;
        await using var db = await dbFactory.CreateDbContextAsync();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return new BadgeCheck([], false);

        if (friendCheckIns is not null)
        {
            await StoreFriendDaysAsync(db, userId, friendCheckIns, day);
            await db.SaveChangesAsync();                                  // the inputs below read them back
        }

        if ((launchReset ?? LaunchResetEnabled) && !await db.BadgeEvents.AnyAsync(e => e.UserId == userId && e.Kind == ResetEvent))
        {
            await ResetForLaunchAsync(db, user, day);
            return new BadgeCheck([], true);                              // quiet, and the empty list is uploaded
        }

        var stored = await db.EarnedBadges.Where(e => e.UserId == userId).ToDictionaryAsync(e => e.BadgeId);
        var backfill = !user.BadgesBackfilled;
        var onNewRules = await db.BadgeEvents.AnyAsync(e => e.UserId == userId && e.Kind == RulesEvent);
        var recount = !backfill && !onNewRules;
        var before = stored.ToDictionary(e => e.Key, e => e.Value.Tier);
        var cleared = recount ? BadgeCatalog.RecountedIn028.Where(stored.ContainsKey).ToList() : [];

        // A cleared badge doesn't count as earned already (100% Completion): the history has to earn it again
        var inputs = await BuildInputsAsync(db, user, day, stored.Keys.Except(cleared).ToHashSet());
        var progress = BadgeEvaluator.Evaluate(inputs, day);
        var now = AppClock.Now;
        foreach (var id in cleared)
        {
            var row = stored[id];
            var p = progress.First(x => x.Id == id);
            if (!p.Earned)
            {
                db.EarnedBadges.Remove(row);
                stored.Remove(id);
            }
            else if (p.Tier != row.Tier)                                     // the same tier keeps its date
            {
                row.Tier = p.Tier;
                row.EarnedOn = p.EarnedOn ?? day;
            }
        }
        var quiet = backfill || recount;
        var unlocks = new List<BadgeUnlock>();
        foreach (var p in progress.Where(p => p.Earned))
        {
            var earnedOn = p.EarnedOn ?? day;
            if (!stored.TryGetValue(p.Id, out var row))
            {
                db.EarnedBadges.Add(new EarnedBadge
                    { UserId = userId, BadgeId = p.Id, Tier = p.Tier, EarnedOn = earnedOn, SeenAt = quiet ? now : null });
                unlocks.Add(new BadgeUnlock(p.Id, p.Tier, earnedOn));
            }
            else if (p.Tier > row.Tier)                                      // raise only: never taken away
            {
                row.Tier = p.Tier;
                row.EarnedOn = earnedOn;
                row.SeenAt = quiet ? now : null;
                unlocks.Add(new BadgeUnlock(p.Id, p.Tier, earnedOn));
            }
        }

        if (backfill)
        {
            user.BadgesBackfilled = true;
            user.BadgeHistorySheetPending = unlocks.Count > 0;
        }
        if (recount) StoreRecountSheet(db, user, day, before, progress, now, stored.Values);
        if (!onNewRules) db.BadgeEvents.Add(new BadgeEvent { UserId = userId, Kind = RulesEvent, Date = day, Value = RulesVersion });
        await db.SaveChangesAsync();
        return quiet
            ? new BadgeCheck([], true)
            : new BadgeCheck(unlocks.OrderByDescending(u => u.EarnedOn).ToList(), false);
    }

    /// <summary>The 1.0 reset: removes every badge and stores the day counting starts. That's today, or tomorrow when
    /// today already has a workout, so nothing from before comes back; an account made today keeps its first workout.
    /// The sheet comes up only for someone who had badges.</summary>
    private static async Task ResetForLaunchAsync(AppDbContext db, User user, DateOnly day)
    {
        var userId = user.Id;
        var earned = await db.EarnedBadges.Where(e => e.UserId == userId).ToListAsync();
        var events = await db.BadgeEvents.Where(e => e.UserId == userId).ToListAsync();
        var trainedToday = await db.WorkoutLogs.AnyAsync(w => w.UserId == userId && w.Date == day)
                           || await db.SetLogs.AnyAsync(s => s.UserId == userId && s.Date == day);
        var from = trainedToday && UsingSince(user) != day ? day.AddDays(1) : day;

        db.EarnedBadges.RemoveRange(earned);
        db.BadgeEvents.RemoveRange(events.Where(e => e.Kind == RecountSheetEvent || e.Kind.StartsWith(WasPrefix, StringComparison.Ordinal)));
        void Add(string kind, DateOnly date, int value) =>
            db.BadgeEvents.Add(new BadgeEvent { UserId = userId, Kind = kind, Date = date, Value = value });
        Add(ResetEvent, from, 1);
        Add(InvitesBaseEvent, day, MaxInvites(events));
        if (events.All(e => e.Kind != RulesEvent)) Add(RulesEvent, day, RulesVersion);
        if (earned.Count > 0) Add(ResetSheetEvent, day, 1);
        user.BadgesBackfilled = true;
        user.BadgeHistorySheetPending = earned.Count > 0;

        var profile = await db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
        if (profile?.FeaturedBadge is { } featured && featured != NoFeatured)
        {
            profile.FeaturedBadge = null;
            profile.UpdatedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync();
    }

    private static int MaxInvites(IEnumerable<BadgeEvent> events) =>
        events.Where(e => e.Kind == InvitesEvent).Select(e => e.Value).DefaultIfEmpty(0).Max();

    /// <summary>The local day the account was made on this phone.</summary>
    private static DateOnly UsingSince(User user) =>
        DateOnly.FromDateTime(DateTime.SpecifyKind(user.CreatedAt, DateTimeKind.Utc).ToLocalTime());

    /// <summary>Keeps what the recount changed until its sheet is shown, and marks anything still unseen as seen: the one
    /// sheet replaces the unlock sheets.</summary>
    private static void StoreRecountSheet(AppDbContext db, User user, DateOnly day, IReadOnlyDictionary<string, int> before,
        IReadOnlyList<BadgeProgress> progress, DateTime now, IEnumerable<EarnedBadge> kept)
    {
        foreach (var row in kept) row.SeenAt ??= now;
        var after = progress.Where(p => p.Earned).ToDictionary(p => p.Id, p => p.Tier);
        // A badge kept though the logs no longer show it isn't in "after", and didn't change
        var changed = after.Where(a => !before.TryGetValue(a.Key, out var old) || a.Value > old
                                       || (a.Value < old && BadgeCatalog.RecountedIn028.Contains(a.Key)))
            .Select(a => a.Key)
            .Concat(BadgeCatalog.RecountedIn028.Where(id => before.ContainsKey(id) && !after.ContainsKey(id)))
            .ToList();
        foreach (var id in changed)
            db.BadgeEvents.Add(new BadgeEvent
                { UserId = user.Id, Kind = WasPrefix + id, Date = day, Value = before.GetValueOrDefault(id, WasNotEarned) });
        user.BadgeHistorySheetPending = changed.Count > 0 || before.Count > 0 || after.Count > 0;
        if (user.BadgeHistorySheetPending)
            db.BadgeEvents.Add(new BadgeEvent { UserId = user.Id, Kind = RecountSheetEvent, Date = day, Value = 1 });
    }

    /// <summary>What the badge screen shows: every badge's progress, with the stored (kept) tiers on top. Nothing is
    /// stored; call <see cref="CheckAsync"/> for that.</summary>
    public async Task<IReadOnlyList<BadgeProgress>> GetProgressAsync(int userId, DateOnly? today = null)
    {
        var day = today ?? AppClock.Today;
        await using var db = await dbFactory.CreateDbContextAsync();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return [];
        var stored = await db.EarnedBadges.AsNoTracking().Where(e => e.UserId == userId).ToDictionaryAsync(e => e.BadgeId);
        var progress = BadgeEvaluator.Evaluate(await BuildInputsAsync(db, user, day, stored.Keys.ToHashSet()), day);
        return progress.Select(p => stored.TryGetValue(p.Id, out var row) && (!p.Earned || row.Tier > p.Tier)
                ? Kept(p, row)
                : p)
            .ToList();
    }

    /// <summary>A badge whose stored tier is above what the logs show now (they were edited or deleted): the stored
    /// tier stays, and the bar aims at the tier after it.</summary>
    private static BadgeProgress Kept(BadgeProgress p, EarnedBadge row)
    {
        var tiers = BadgeCatalog.Find(p.Id)?.Tiers ?? [];
        var tier = Math.Max(p.Tier, row.Tier);
        double? target = tiers.Count == 0 ? null : tier < tiers.Count ? tiers[tier] : null;
        return p with { Earned = true, Tier = tier, EarnedOn = row.EarnedOn, Target = target };
    }

    /// <summary>
    /// The badges and tiers the user reached from <paramref name="from"/> to <paramref name="until"/> (the weekly recap,
    /// 0.28.0), oldest first: the history is evaluated as it stood the day before and on the last day, and each badge
    /// whose tier went up counts, with the day its tier was reached when the rules know it. Badges that come from events
    /// (a stored tier only) count by their stored date.
    /// </summary>
    public async Task<IReadOnlyList<ReachedBadge>> GetReachedAsync(int userId, DateOnly from, DateOnly until)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || until < from) return [];
        var stored = await db.EarnedBadges.AsNoTracking().Where(e => e.UserId == userId).ToDictionaryAsync(e => e.BadgeId);
        var keys = stored.Keys.ToHashSet();
        var before = BadgeEvaluator.Evaluate(await BuildInputsAsync(db, user, from.AddDays(-1), keys, asOfToday: true), from.AddDays(-1))
            .ToDictionary(p => p.Id);
        var end = BadgeEvaluator.Evaluate(await BuildInputsAsync(db, user, until, keys, asOfToday: true), until);

        DateOnly? StoredIn(string id) =>
            stored.TryGetValue(id, out var row) && row.EarnedOn >= from && row.EarnedOn <= until ? row.EarnedOn : null;
        var reached = new List<ReachedBadge>();
        foreach (var p in end.Where(p => p.Earned))
        {
            var was = before.GetValueOrDefault(p.Id);
            if (was is { Earned: true } && was.Tier >= p.Tier) continue;
            var on = p.EarnedOn is { } d && d >= from && d <= until ? d : StoredIn(p.Id);
            reached.Add(new ReachedBadge(p.Id, p.Tier, on));
        }
        foreach (var row in stored.Values.Where(r => r.EarnedOn >= from && r.EarnedOn <= until))
            if (reached.All(r => r.Id != row.BadgeId) && !before.ContainsKey(row.BadgeId) && BadgeCatalog.Find(row.BadgeId) is not null)
                reached.Add(new ReachedBadge(row.BadgeId, row.Tier, row.EarnedOn));
        return reached.Where(r => BadgeCatalog.Find(r.Id) is not null)
            .OrderBy(r => r.On ?? until).ThenBy(r => r.Id).ToList();
    }

    /// <summary>The user's earned badges.</summary>
    public async Task<IReadOnlyList<EarnedBadge>> GetEarnedAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.EarnedBadges.AsNoTracking().Where(e => e.UserId == userId)
            .OrderByDescending(e => e.EarnedOn).ThenBy(e => e.BadgeId).ToListAsync();
    }

    /// <summary>Unlocks not shown yet (newest first), e.g. when the app closed before the sheet came up.</summary>
    public async Task<IReadOnlyList<BadgeUnlock>> GetUnseenAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return (await db.EarnedBadges.AsNoTracking().Where(e => e.UserId == userId && e.SeenAt == null).ToListAsync())
            .OrderByDescending(e => e.EarnedOn)
            .Select(e => new BadgeUnlock(e.BadgeId, e.Tier, e.EarnedOn))
            .ToList();
    }

    /// <summary>The unlock sheet showed these.</summary>
    public async Task MarkSeenAsync(int userId, IEnumerable<string> badgeIds)
    {
        var ids = badgeIds.ToList();
        await using var db = await dbFactory.CreateDbContextAsync();
        var now = AppClock.Now;
        foreach (var row in await db.EarnedBadges.Where(e => e.UserId == userId && ids.Contains(e.BadgeId) && e.SeenAt == null).ToListAsync())
            row.SeenAt = now;
        await db.SaveChangesAsync();
    }

    /// <summary>The sheet after a quiet run over the history, once: it's cleared by this call. Null when there is none to
    /// show.</summary>
    public async Task<BadgeHistorySheet?> TakeHistorySheetAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is not { BadgeHistorySheetPending: true }) return null;
        user.BadgeHistorySheetPending = false;
        var rows = await db.BadgeEvents
            .Where(e => e.UserId == userId && (e.Kind == RecountSheetEvent || e.Kind == ResetSheetEvent || e.Kind.StartsWith(WasPrefix)))
            .ToListAsync();
        var earned = await db.EarnedBadges.AsNoTracking().Where(e => e.UserId == userId)
            .ToDictionaryAsync(e => e.BadgeId, e => e.Tier);
        var changes = rows.Where(r => r.Kind.StartsWith(WasPrefix, StringComparison.Ordinal))
            .Select(r =>
            {
                var id = r.Kind[WasPrefix.Length..];
                return new BadgeChange(id, r.Value == WasNotEarned ? null : r.Value,
                    earned.TryGetValue(id, out var tier) ? tier : null);
            })
            .OrderBy(c => c.OldTier is null ? 0 : c.NewTier is null ? 3 : c.NewTier > c.OldTier ? 1 : 2)
            .ThenBy(c => CatalogIndex(c.BadgeId))
            .ToList();
        db.BadgeEvents.RemoveRange(rows);
        await db.SaveChangesAsync();
        return new BadgeHistorySheet(earned.Count, rows.Any(r => r.Kind == RecountSheetEvent), changes,
            rows.Any(r => r.Kind == ResetSheetEvent));
    }

    private static int CatalogIndex(string id)
    {
        for (var i = 0; i < BadgeCatalog.All.Count; i++)
            if (BadgeCatalog.All[i].Id == id) return i;
        return int.MaxValue;
    }

    /// <summary>"none" in <see cref="UserProfile.FeaturedBadge"/>: the user chose to show no badge.</summary>
    public const string NoFeatured = "none";

    /// <summary>The user's badge settings and the featured badge to show: the chosen one while it's still earned,
    /// else the automatic one (the highest tier, then the newest), or none.</summary>
    public async Task<BadgeSettings> GetSettingsAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var profile = await db.UserProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId);
        var earned = await db.EarnedBadges.AsNoTracking().Where(e => e.UserId == userId).ToListAsync();
        var choice = profile?.FeaturedBadge;
        var featured = Resolve(choice, earned);
        return new BadgeSettings(featured?.BadgeId, featured?.Tier ?? 0, choice is null || (choice != NoFeatured && featured?.BadgeId != choice),
            choice == NoFeatured, profile?.ShareBadges ?? true, profile?.Units == UnitSystem.Imperial);
    }

    /// <summary>The featured badge for a stored choice: none for <see cref="NoFeatured"/>, the chosen badge while it's
    /// still earned, else the automatic one.</summary>
    public static EarnedBadge? Resolve(string? choice, IEnumerable<EarnedBadge> earned)
    {
        if (choice == NoFeatured) return null;
        var list = earned.ToList();
        return list.FirstOrDefault(e => e.BadgeId == choice) ?? Automatic(list);
    }

    /// <summary>The automatic featured badge: the highest tier (one-time badges count as below Steel), then the newest.</summary>
    public static EarnedBadge? Automatic(IEnumerable<EarnedBadge> earned) =>
        earned.OrderByDescending(e => e.Tier).ThenByDescending(e => e.EarnedOn).ThenBy(e => e.BadgeId).FirstOrDefault();

    /// <summary>Sets the featured badge: an earned badge's id, <see cref="NoFeatured"/>, or null for automatic.</summary>
    public async Task SetFeaturedAsync(int userId, string? badgeId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var profile = await ProfileAsync(db, userId);
        profile.FeaturedBadge = badgeId;
        profile.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    /// <summary>Whether friends may see the user's badges.</summary>
    public async Task SetShareAsync(int userId, bool share)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var profile = await ProfileAsync(db, userId);
        profile.ShareBadges = share;
        profile.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    /// <summary>Clears every badge and the backfill flag, for the TestBench's admin window only.</summary>
    public async Task ResetAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.EarnedBadges.Where(e => e.UserId == userId).ExecuteDeleteAsync();
        await db.BadgeEvents.Where(e => e.UserId == userId).ExecuteDeleteAsync();
        var user = await db.Users.FirstAsync(u => u.Id == userId);
        user.BadgesBackfilled = false;
        user.BadgeHistorySheetPending = false;
        await db.SaveChangesAsync();
    }

    /// <summary>Stores a badge as just earned at <paramref name="tier"/>, unseen, for the TestBench's admin window.</summary>
    public async Task AwardAsync(int userId, string badgeId, int tier, DateOnly? on = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.EarnedBadges.FirstOrDefaultAsync(e => e.UserId == userId && e.BadgeId == badgeId);
        if (row is null) db.EarnedBadges.Add(row = new EarnedBadge { UserId = userId, BadgeId = badgeId });
        row.Tier = tier;
        row.EarnedOn = on ?? AppClock.Today;
        row.SeenAt = null;
        var user = await db.Users.FirstAsync(u => u.Id == userId);
        user.BadgesBackfilled = true;
        if (!await db.BadgeEvents.AnyAsync(e => e.UserId == userId && e.Kind == RulesEvent))   // or the recount takes it back
            db.BadgeEvents.Add(new BadgeEvent { UserId = userId, Kind = RulesEvent, Date = AppClock.Today, Value = RulesVersion });
        await db.SaveChangesAsync();
    }

    private static async Task<UserProfile> ProfileAsync(AppDbContext db, int userId)
    {
        var profile = await db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
        if (profile is null) db.UserProfiles.Add(profile = new UserProfile { UserId = userId });
        return profile;
    }

    /// <summary>A finished leaderboard week (Top of the Board, 25d). Stored once per week; a later call for the same
    /// week changes nothing, so a week is never counted twice.</summary>
    public async Task RecordWeekResultAsync(int userId, DateOnly weekStart, bool first)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await db.BadgeEvents.AnyAsync(e => e.UserId == userId && e.Kind == WeekResultEvent && e.Date == weekStart)) return;
        db.BadgeEvents.Add(new BadgeEvent { UserId = userId, Kind = WeekResultEvent, Date = weekStart, Value = first ? 1 : 0 });
        await db.SaveChangesAsync();
    }

    /// <summary>How many people joined through the user's invite (Recruiter), from the server. Kept as the highest
    /// count seen, so a friend who leaves doesn't take the count down.</summary>
    public async Task RecordAcceptedInvitesAsync(int userId, int count, DateOnly? today = null)
    {
        if (count <= 0) return;
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.BadgeEvents.FirstOrDefaultAsync(e => e.UserId == userId && e.Kind == InvitesEvent);
        if (row is null) db.BadgeEvents.Add(new BadgeEvent { UserId = userId, Kind = InvitesEvent, Date = today ?? AppClock.Today, Value = count });
        else if (count > row.Value) row.Value = count;
        else return;
        await db.SaveChangesAsync();
    }

    /// <summary>Whether the result of the week starting <paramref name="weekStart"/> is stored yet.</summary>
    public async Task<bool> HasWeekResultAsync(int userId, DateOnly weekStart)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.BadgeEvents.AnyAsync(e => e.UserId == userId && e.Kind == WeekResultEvent && e.Date == weekStart);
    }

    /// <summary>Stores the days a friend checked in at the OSM gym the user trained at that day. Friends' check-ins
    /// carry this phone's gym id when the gym is known here (<see cref="RemoteFriendCheckInSource"/>).</summary>
    private static async Task StoreFriendDaysAsync(AppDbContext db, int userId, IReadOnlyList<FriendCheckIn> checkIns, DateOnly today)
    {
        var friendDays = checkIns.Where(c => !c.IsCustomGym && c.GymId > 0 && c.Date <= today)
            .Select(c => (c.Date, c.GymId)).ToHashSet();
        if (friendDays.Count == 0) return;
        var from = friendDays.Min(f => f.Date);
        var mine = await db.WorkoutLogs.AsNoTracking()
            .Where(w => w.UserId == userId && w.Date >= from && w.GymId != null && w.Gym!.OsmId != null)
            .Select(w => new { w.Date, GymId = w.GymId!.Value })
            .ToListAsync();
        var days = mine.Where(w => friendDays.Contains((w.Date, w.GymId))).Select(w => w.Date).Distinct().ToList();
        if (days.Count == 0) return;
        var known = await db.BadgeEvents.Where(e => e.UserId == userId && e.Kind == WeGoJimEvent && days.Contains(e.Date))
            .Select(e => e.Date).ToListAsync();
        foreach (var d in days.Except(known))
            db.BadgeEvents.Add(new BadgeEvent { UserId = userId, Kind = WeGoJimEvent, Date = d, Value = 1 });
    }

    /// <summary>Everything the evaluator needs, read from this phone's database.</summary>
    /// <param name="asOfToday">The recap (0.28.0): the longest streak as of <paramref name="today"/> only, not the stored best,
    /// so a past day's badges come out as they were then.</param>
    internal static async Task<BadgeInputs> BuildInputsAsync(AppDbContext db, User user, DateOnly today, IReadOnlySet<string> earned,
        bool asOfToday = false)
    {
        var userId = user.Id;
        var events = await db.BadgeEvents.AsNoTracking().Where(e => e.UserId == userId).ToListAsync();
        var countFrom = events.Where(e => e.Kind == ResetEvent).Select(e => (DateOnly?)e.Date).Max();   // the 1.0 reset

        var logs = await db.WorkoutLogs.AsNoTracking().Where(w => w.UserId == userId && w.Date <= today)
            .Select(w => new
            {
                w.Date, w.GymId, GymOsmType = w.Gym == null ? null : w.Gym.OsmType, GymOsmId = w.Gym == null ? null : w.Gym.OsmId,
                SplitId = w.SplitDay == null ? (int?)null : w.SplitDay.SplitId, w.SplitDayId,
                w.FilledExercises, w.TotalExercises, w.CardioMinutes,
            })
            .ToListAsync();
        string? GymKey(int? gymId, OsmElementType? type, long? osmId) =>
            gymId is null ? null
            : type is { } t && osmId is { } id ? BadgeInputs.OsmGymKey(t.ToString(), id)
            : BadgeInputs.CustomGymKey(gymId.Value);
        var workouts = logs.Select(w => new BadgeWorkout(w.Date, GymKey(w.GymId, w.GymOsmType, w.GymOsmId), w.SplitId, w.SplitDayId,
            w.FilledExercises, w.TotalExercises, w.CardioMinutes)).ToList();

        var sets = await db.SetLogs.AsNoTracking().Where(s => s.UserId == userId && s.Date <= today)
            .Select(s => new { s.Date, s.ExerciseId, s.SetNumber, s.Kind, s.Reps, s.WeightKg, s.RepsLeft, s.RepsRight, s.Exercise.MuscleGroup })
            .ToListAsync();
        var adjustments = (await db.PrAdjustments.AsNoTracking().Where(a => a.UserId == userId).ToListAsync())
            .GroupBy(a => a.ExerciseId)
            .ToDictionary(g => g.Key,
                g => (IReadOnlyList<CorePrAdjustment>)g.Select(a => new CorePrAdjustment(a.Date, a.WeightKg, a.Reps, a.OneRepMaxKg, a.RepsLeft, a.RepsRight)).ToList());

        var (dates, schedule, choices, rule) = await StreakService.LoadAsync(db, userId, today);
        if (countFrom is { } first) dates = dates.Where(d => d >= first).ToList();       // the badges' streak starts over too
        var streak = StreakCalculator.Calculate(dates, schedule, choices, today, rule);
        var trainingDays = dates.Count == 0
            ? []
            : StreakCalculator.Timeline(dates, schedule, choices, today, dates.Min(), today, rule);

        var splitIds = workouts.Where(w => w.SplitId is not null).Select(w => w.SplitId!.Value).Distinct().ToList();
        var splitDays = (await db.SplitDays.AsNoTracking().Where(d => splitIds.Contains(d.SplitId))
                .Select(d => new { d.SplitId, d.Id }).ToListAsync())
            .GroupBy(d => d.SplitId)
            .ToDictionary(g => g.Key, g => (IReadOnlySet<int>)g.Select(d => d.Id).ToHashSet());

        var gymByDate = workouts.Where(w => w.GymKey is not null).ToDictionary(w => w.Date, w => w.GymKey!);
        var buddyDays = events.Where(e => e.Kind == WeGoJimEvent && gymByDate.ContainsKey(e.Date))
            .Select(e => new BadgeFriendCheckIn(e.Date, gymByDate[e.Date])).ToList();

        return new BadgeInputs
        {
            Workouts = workouts,
            Sets = sets.Select(s => new BadgeSet(s.Date, s.ExerciseId, s.SetNumber, s.Kind, s.Reps, s.WeightKg,
                Legs.Contains(s.MuscleGroup), s.RepsLeft, s.RepsRight)).ToList(),
            PrAdjustments = adjustments,
            LongestStreak = asOfToday || countFrom is not null ? streak.Longest : Math.Max(user.LongestStreak, streak.Longest),
            TrainingDays = trainingDays,
            ColdDays = dates.Count == 0 ? [] : StreakCalculator.ColdDays(dates, schedule, choices, today, rule),
            Calories = await db.CalorieLogs.AsNoTracking().Where(c => c.UserId == userId)
                .Select(c => new BadgeCalorieDay(c.Date, c.GoalAtTime, c.CaloriesConsumed)).ToListAsync(),
            WeighIns = await db.WeightLogs.AsNoTracking().Where(w => w.UserId == userId)
                .Select(w => new BadgeWeighIn(w.Date, w.WeightKg, w.FromHealth)).ToListAsync(),
            LiveWorkouts = await db.LiveWorkouts.AsNoTracking().Where(l => l.UserId == userId)
                .Select(l => new BadgeLiveWorkout(l.Date, l.StartedAt, l.EndedAt, l.AutoStop != null)).ToListAsync(),
            // A session's minutes are already on the day's log (CardioService), so only the session itself is passed
            Cardio = await db.CardioSessions.AsNoTracking().Where(c => c.UserId == userId && c.EndedAt != null && c.SavedMinutes > 0)
                .Select(c => new BadgeCardio(c.Date, 0)).ToListAsync(),
            FriendCheckIns = buddyDays,
            SplitDays = splitDays,
            Vacations = (await StreakService.LoadVacationsAsync(db, userId))
                .Select(v => new BadgeVacation(v.Start, v.EndedEarlyOn is { } ended ? ended.AddDays(1) : v.Return)).ToList(),
            BirthDate = await db.UserProfiles.AsNoTracking().Where(p => p.UserId == userId).Select(p => p.BirthDate).FirstOrDefaultAsync(),
            WeekResults = events.Where(e => e.Kind == WeekResultEvent)
                .Select(e => new BadgeWeekResult(e.Date, e.Value == 1)).ToList(),
            AcceptedInvites = Math.Max(0, MaxInvites(events)
                - events.Where(e => e.Kind == InvitesBaseEvent).Select(e => e.Value).DefaultIfEmpty(0).Max()),
            PreviouslyEarned = earned,
            UsingSince = UsingSince(user),
            CountFrom = countFrom,
        };
    }
}
