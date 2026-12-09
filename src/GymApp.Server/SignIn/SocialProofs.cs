using GymApp.Contracts;
using GymApp.Server.Auth;
using GymApp.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Server.SignIn;

/// <summary>The database side of social sign-in (Phase 28): issues nonces, uses them up, and checks that a proof
/// belongs to an account.</summary>
public sealed class SocialProofs(ServerDbContext db, SocialTokenVerifier verifier, TimeProvider clock)
{
    /// <summary>A new single-use nonce, good for <see cref="SocialChallenge.NonceLifetime"/>.</summary>
    public async Task<SocialNonceResponse> IssueNonceAsync()
    {
        var nonce = SessionTokens.NewToken();
        var expires = clock.GetUtcNow().UtcDateTime + SocialChallenge.NonceLifetime;
        db.SocialChallenges.Add(new SocialChallenge { Kind = SocialChallengeKind.Nonce, Hash = SessionTokens.Hash(nonce), ExpiresAt = expires });
        await db.SaveChangesAsync();
        return new SocialNonceResponse(nonce, DateTime.SpecifyKind(expires, DateTimeKind.Utc));
    }

    /// <summary>Checks the token, then uses up its nonce: null if either fails. The token is checked first, so a
    /// stranger's garbage doesn't burn someone's nonce; the nonce goes in one statement, so a replayed token loses.</summary>
    public async Task<VerifiedIdentity?> VerifyAsync(string? provider, string? idToken, string? nonce)
    {
        var identity = await verifier.VerifyAsync(provider, idToken, nonce);
        if (identity is null) return null;
        var hash = SessionTokens.Hash(nonce!);
        var now = clock.GetUtcNow().UtcDateTime;
        var used = await db.SocialChallenges
            .Where(c => c.Kind == SocialChallengeKind.Nonce && c.Hash == hash && c.ExpiresAt > now)
            .ExecuteDeleteAsync();
        return used == 1 ? identity : null;
    }

    public Task<VerifiedIdentity?> VerifyAsync(SocialProof proof) => VerifyAsync(proof.Provider, proof.IdToken, proof.Nonce);

    /// <summary>Whether the proof is a fresh sign-in with an identity linked to this account. Marks the identity used.</summary>
    public async Task<VerifiedIdentity?> ProvesUserAsync(int userId, SocialProof? proof)
    {
        if (proof is null) return null;
        var identity = await VerifyAsync(proof);
        if (identity is null) return null;
        var now = clock.GetUtcNow().UtcDateTime;
        var linked = await db.UserIdentities
            .Where(i => i.UserId == userId && i.Provider == identity.Provider && i.Subject == identity.Subject)
            .ExecuteUpdateAsync(u => u.SetProperty(i => i.LastUsedAt, now));
        return linked == 1 ? identity : null;
    }

    /// <summary>The providers linked to the account, in a fixed order.</summary>
    public static async Task<List<string>> LinkedProvidersAsync(ServerDbContext db, int userId) =>
        await db.UserIdentities.Where(i => i.UserId == userId).Select(i => i.Provider).OrderBy(p => p).ToListAsync();
}
