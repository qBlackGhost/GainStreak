namespace GymApp.Server.Data;

/// <summary>A Google or Apple sign-in linked to an account (Phase 28). The identity is <c>(Provider, Subject)</c>,
/// never the email. One per provider and account. Deleted with the user.</summary>
public class UserIdentity
{
    public const int MaxProviderLength = 16;
    public const int MaxSubjectLength = 255;

    public long Id { get; set; }
    public int UserId { get; set; }

    /// <summary><see cref="Contracts.SocialProviders"/>.</summary>
    public string Provider { get; set; } = "";

    /// <summary>The token's <c>sub</c>.</summary>
    public string Subject { get; set; } = "";

    /// <summary>The provider's verified email at link time; null if it gave none.</summary>
    public string? Email { get; set; }

    /// <summary>An Apple "Hide My Email" relay address.</summary>
    public bool EmailIsRelay { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime LastUsedAt { get; set; }
}

public enum SocialChallengeKind { Nonce, SignUp }

/// <summary>A server-issued nonce, or a sign-up ticket waiting for its username (Phase 28). Only the SHA-256 of the
/// value is stored; single use (deleted when used); expired rows are swept by <see cref="SocialChallengeSweep"/>.</summary>
public class SocialChallenge
{
    public static readonly TimeSpan NonceLifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan SignUpLifetime = TimeSpan.FromMinutes(10);

    public long Id { get; set; }
    public SocialChallengeKind Kind { get; set; }
    public string Hash { get; set; } = "";

    // A sign-up ticket's verified identity; null for a nonce
    public string? Provider { get; set; }
    public string? Subject { get; set; }
    public string? Email { get; set; }
    public bool EmailVerified { get; set; }
    public bool EmailIsRelay { get; set; }

    public DateTime ExpiresAt { get; set; }
}
