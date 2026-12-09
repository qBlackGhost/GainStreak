using System;

namespace GymApp.Client;

public enum ApiOutcome
{
    /// <summary>The server did it.</summary>
    Ok,
    /// <summary>The server said no: a 4xx, with its message.</summary>
    Refused,
    /// <summary>The server couldn't be reached: no connection, DNS failure, timeout, or a 5xx.</summary>
    Offline
}

/// <summary>The result of a call with no value. See <see cref="ApiResult{T}"/> for calls that return one.</summary>
public class ApiResult
{
    public const string OfflineMessage = "You're offline. Try again when you're connected.";
    public const string TooManyMessage = "Too many tries. Wait a minute and try again.";
    public const string FallbackMessage = "Something went wrong. Try again.";
    public const string UpdateRequiredMessage = "This version of GainStreak is too old. Update the app to keep using friends and the leaderboard.";

    protected ApiResult(ApiOutcome outcome, int? status, string? detail, string? field, DateTime? retryAt = null,
        bool socialLinkRequired = false)
    {
        Outcome = outcome;
        Status = status;
        Detail = detail;
        Field = field;
        RetryAt = retryAt;
        SocialLinkRequired = socialLinkRequired;
    }

    public ApiOutcome Outcome { get; }
    public bool IsOk => Outcome == ApiOutcome.Ok;
    public bool IsRefused => Outcome == ApiOutcome.Refused;
    public bool IsOffline => Outcome == ApiOutcome.Offline;

    /// <summary>The server turned this build away as too old (426). Like offline, nothing reached the server: callers
    /// keep queued uploads and cached data instead of treating it as a final "no".</summary>
    public bool IsUpdateRequired => Outcome == ApiOutcome.Refused && Status == 426;

    /// <summary>The HTTP status of a refusal (or of an Ok); null when offline.</summary>
    public int? Status { get; }

    /// <summary>The ProblemDetails <c>detail</c> of a refusal: the message to show.</summary>
    public string? Detail { get; }

    /// <summary>The form field a refusal is about (<see cref="Contracts.ProblemFields"/>), if any.</summary>
    public string? Field { get; }

    /// <summary>On a 429 from a cooldown (feedback, reports; 0.28.0): when the next try works, UTC
    /// (<see cref="Contracts.ProblemExtensions.RetryAt"/>). Null otherwise.</summary>
    public DateTime? RetryAt { get; }

    /// <summary>A 409 from a social sign-in (Phase 28) because the provider's email belongs to an account with a
    /// password: sign in with the password, then link (<see cref="Contracts.ProblemExtensions.SocialLinkRequired"/>).</summary>
    public bool SocialLinkRequired { get; }

    /// <summary>What to show the user, or null on success.</summary>
    public string? Error => Outcome switch
    {
        ApiOutcome.Offline => OfflineMessage,
        ApiOutcome.Refused => Detail ?? Status switch { 429 => TooManyMessage, 426 => UpdateRequiredMessage, _ => FallbackMessage },
        _ => null
    };

    public static ApiResult Ok(int status = 200) => new(ApiOutcome.Ok, status, null, null);
    public static ApiResult Refused(int status, string? detail, string? field = null, DateTime? retryAt = null,
        bool socialLinkRequired = false) =>
        new(ApiOutcome.Refused, status, detail, field, retryAt, socialLinkRequired);
    public static ApiResult Offline() => new(ApiOutcome.Offline, null, null, null);
}

/// <summary>The result of a call that returns a value; <see cref="Value"/> is set only when <see cref="ApiResult.IsOk"/>.</summary>
public sealed class ApiResult<T> : ApiResult
{
    private ApiResult(ApiOutcome outcome, T? value, int? status, string? detail, string? field, DateTime? retryAt = null,
        bool socialLinkRequired = false)
        : base(outcome, status, detail, field, retryAt, socialLinkRequired) => Value = value;

    public T? Value { get; }

    public static ApiResult<T> Ok(T value, int status = 200) => new(ApiOutcome.Ok, value, status, null, null);
    public static new ApiResult<T> Refused(int status, string? detail, string? field = null, DateTime? retryAt = null,
        bool socialLinkRequired = false) =>
        new(ApiOutcome.Refused, default, status, detail, field, retryAt, socialLinkRequired);
    public static new ApiResult<T> Offline() => new(ApiOutcome.Offline, default, null, null, null);

    /// <summary>A failed result as one with another value type, for passing it on.</summary>
    internal static ApiResult<T> From(ApiResult failed) => failed.Outcome switch
    {
        ApiOutcome.Refused => Refused(failed.Status!.Value, failed.Detail, failed.Field, failed.RetryAt, failed.SocialLinkRequired),
        ApiOutcome.Offline => Offline(),
        _ => throw new ArgumentException("Only a failed result can be passed on.", nameof(failed))
    };
}

/// <summary>What <see cref="SocialApiClient.SocialSignInAsync"/> came back with (Phase 28): exactly one is set.
/// <see cref="Auth"/>: signed in. <see cref="SignUp"/>: a new sign-in, the username step comes next.</summary>
public sealed record SocialSignInResult(Contracts.AuthResponse? Auth, Contracts.SocialSignUpOffer? SignUp);
