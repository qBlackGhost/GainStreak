using GymApp.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Server;

/// <summary>Deletes expired social sign-in nonces and sign-up tickets (Phase 28). Used ones are deleted at once; these
/// are the ones nobody came back for. Like <see cref="CheckInCleanup"/> it runs from the requests that add rows (a new
/// nonce), at most once an hour per server instance, because a host that scales to zero never fires a timer.</summary>
public class SocialChallengeSweep(TimeProvider clock, ILogger<SocialChallengeSweep> log)
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private long _lastRun;

    public static Task<int> RunAsync(ServerDbContext db, TimeProvider clock, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return db.SocialChallenges.Where(c => c.ExpiresAt <= now).ExecuteDeleteAsync(ct);
    }

    /// <summary>Never throws: a failed pass mustn't fail the request that triggered it.</summary>
    public async Task RunIfDueAsync(ServerDbContext db, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcTicks;
        var last = Interlocked.Read(ref _lastRun);
        if (now - last < Interval.Ticks || Interlocked.CompareExchange(ref _lastRun, now, last) != last) return;
        try
        {
            var deleted = await RunAsync(db, clock, ct);
            if (deleted > 0) log.LogInformation("Social sign-in sweep deleted {Count} expired rows.", deleted);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Interlocked.CompareExchange(ref _lastRun, last, now);
            log.LogError(e, "Social sign-in sweep failed.");
        }
    }
}
