using System.Security.Claims;
using System.Security.Cryptography;
using GymApp.Contracts;
using GymApp.Core;
using GymApp.Server.Auth;
using GymApp.Server.Data;
using GymApp.Server.Feedback;
using GymApp.Server.SignIn;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GymApp.Server.Endpoints;

/// <summary>Sign in with Google and Apple (Phase 28): <c>/v1/auth/social*</c> and <c>/v1/me/identities</c>. Sessions are
/// the server's own, so a provider sign-in ends in the same <see cref="AuthResponse"/> as a password login.
/// Rules: the identity is (provider, sub), never the email; no silent merge with a password account that has the same
/// email; an account is created only at <c>complete</c>.</summary>
public static class SocialEndpoints
{
    private const string SignInFailed = "That sign-in didn't work. Try again.";
    private const string NotAvailable = "Sign in with Google or Apple isn't available.";
    private const string TicketExpired = "That took too long. Sign in with Google or Apple again.";
    private const string AlreadyHasAccount = "That sign-in already has a GainStreak account. Sign in again to use it.";
    private const string LinkedElsewhere = "That sign-in is linked to another GainStreak account.";
    private const string LastWayIn = "Add a password or link another sign-in first, so you can still sign in.";

    private static string LinkRequired(string provider) =>
        $"An account with this email already exists. Sign in to it the usual way, then link {Name(provider)} in Profile.";

    private static string AlreadyLinked(string provider) => $"Your account already has a {Name(provider)} sign-in. Unlink it first.";

    private static string Name(string provider) => provider == SocialProviders.Apple ? "Apple" : "Google";

    public static void MapSocialSignIn(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/v1/auth/social").AllowAnonymous();
        auth.MapGet("/config", (SocialSignInSettings settings) => Results.Ok(settings.ToConfig()));
        auth.MapPost("/nonce", Nonce).RequireRateLimiting(RateLimits.SocialNonce);
        auth.MapPost("", SignIn).RequireRateLimiting(RateLimits.SocialSignIn);
        auth.MapPost("/complete", Complete).RequireRateLimiting(RateLimits.SocialSignIn);

        var me = app.MapGroup("/v1/me/identities");
        me.MapPost("", Link).RequireRateLimiting(RateLimits.Password);
        me.MapDelete("/{provider}", Unlink).RequireRateLimiting(RateLimits.Password);
    }

    private static async Task<IResult> Nonce(SocialSignInSettings settings, SocialProofs proofs, SocialChallengeSweep sweep, ServerDbContext db)
    {
        if (!settings.GoogleEnabled && !settings.AppleEnabled) return Problems.NotFound(NotAvailable);
        await sweep.RunIfDueAsync(db);
        return Results.Ok(await proofs.IssueNonceAsync());
    }

    private static async Task<IResult> SignIn(SocialSignInRequest request, ServerDbContext db, SocialProofs proofs, TimeProvider clock)
    {
        var identity = await proofs.VerifyAsync(request.Provider, request.IdToken, request.Nonce);
        if (identity is null) return Problems.Unauthorized(SignInFailed);

        var now = clock.GetUtcNow().UtcDateTime;
        var linked = await db.UserIdentities.FirstOrDefaultAsync(i => i.Provider == identity.Provider && i.Subject == identity.Subject);
        if (linked is not null)
        {
            var user = await db.Users.FirstAsync(u => u.Id == linked.UserId);
            // After the token: as at login, a stranger can't find out that an account is suspended
            if (user.SuspendedAt is not null) return Problems.Forbidden(AccountEndpoints.Suspended);
            linked.LastUsedAt = now;
            var token = SessionTokens.Start(db, user.Id, request.DeviceName, now);
            await db.SaveChangesAsync();
            return Results.Ok(new AuthResponse(token, AccountEndpoints.ToMe(user, now, await SocialProofs.LinkedProvidersAsync(db, user.Id))));
        }

        // No silent merge: the same verified email on an existing account means "sign in there, then link"
        if (identity.Email is { } email && await db.Users.AnyAsync(u => u.Email == email))
            return LinkRequiredProblem(identity.Provider);

        var ticket = SessionTokens.NewToken();
        db.SocialChallenges.Add(new SocialChallenge
        {
            Kind = SocialChallengeKind.SignUp,
            Hash = SessionTokens.Hash(ticket),
            Provider = identity.Provider,
            Subject = identity.Subject,
            Email = identity.Email,
            EmailVerified = identity.Email is not null,
            EmailIsRelay = identity.EmailIsRelay,
            ExpiresAt = now + SocialChallenge.SignUpLifetime
        });
        await db.SaveChangesAsync();
        var suggested = await SuggestUsernameAsync(db, identity.Email, identity.EmailIsRelay);
        return Results.Accepted(null, new SocialSignUpOffer(ticket, suggested, identity.Email, identity.EmailIsRelay));
    }

    /// <summary>The username step: the same rules, checks and race handling as register, and the same sign-up limit.
    /// A refused username leaves the ticket for another try; the account uses it up.</summary>
    private static async Task<IResult> Complete(SocialCompleteRequest request, ServerDbContext db, TimeProvider clock,
        SignUpLimiter signUps, HttpContext http)
    {
        var address = RateLimits.AddressKey(http.Connection.RemoteIpAddress);
        if (signUps.IsFull(address)) return Results.StatusCode(StatusCodes.Status429TooManyRequests);

        var now = clock.GetUtcNow().UtcDateTime;
        var hash = SessionTokens.Hash(request.Ticket ?? "");
        var ticket = await db.SocialChallenges.FirstOrDefaultAsync(c =>
            c.Kind == SocialChallengeKind.SignUp && c.Hash == hash && c.ExpiresAt > now);
        if (ticket is null) return Problems.BadRequest(TicketExpired);

        var username = (request.Username ?? "").Trim();
        if (Credentials.CheckUsername(username) is { } nameError) return Problems.BadRequest(nameError, ProblemFields.Username);
        var email = ticket.Email ?? Credentials.NormalizeEmail(request.Email ?? "");
        if (ticket.Email is null && Credentials.CheckEmail(email) is { } emailError) return Problems.BadRequest(emailError, ProblemFields.Email);

        var normalized = User.NormalizeUsername(username);
        if (await db.Users.AnyAsync(u => u.UsernameNormalized == normalized)) return Problems.Conflict(AccountEndpoints.UsernameTaken, ProblemFields.Username);
        if (await db.Users.AnyAsync(u => u.Email == email))
            return ticket.EmailVerified ? LinkRequiredProblem(ticket.Provider!) : Problems.Conflict(AccountEndpoints.EmailUsed, ProblemFields.Email);

        var user = new User
        {
            Username = username,
            UsernameNormalized = normalized,
            Email = email,
            EmailConfirmedAt = ticket.EmailVerified ? now : null,
            PasswordHash = "",   // none until "Add a password"; an empty hash never verifies, so password login can't get in
            CreatedAt = now
        };
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            try
            {
                db.Users.Add(user);
                await db.SaveChangesAsync();
                db.UserIdentities.Add(new UserIdentity
                {
                    UserId = user.Id,
                    Provider = ticket.Provider!,
                    Subject = ticket.Subject!,
                    Email = ticket.Email,
                    EmailIsRelay = ticket.EmailIsRelay,
                    CreatedAt = now,
                    LastUsedAt = now
                });
                db.SocialChallenges.Remove(ticket);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
            {
                // Someone took the name or email, or the same sign-in finished on another phone, between check and insert
                return pg.ConstraintName switch
                {
                    ServerDbContext.EmailIndex => ticket.EmailVerified ? LinkRequiredProblem(ticket.Provider!)
                        : Problems.Conflict(AccountEndpoints.EmailUsed, ProblemFields.Email),
                    ServerDbContext.IdentitySubjectIndex => Problems.Conflict(AlreadyHasAccount),
                    _ => Problems.Conflict(AccountEndpoints.UsernameTaken, ProblemFields.Username)
                };
            }
        }

        db.ChangeTracker.Clear();
        var token = SessionTokens.Start(db, user.Id, request.DeviceName, now);
        await db.SaveChangesAsync();
        if (signUps.Record(address) is { } lastHour && http.RequestServices.GetService<DiscordFeedbackForwarder>() is { } discord)
            await discord.PostSignUpAlertAsync(lastHour);
        return Results.Created("/v1/me", new AuthResponse(token, AccountEndpoints.ToMe(user, now, [ticket.Provider!])));
    }

    /// <summary>Links the provider in the token to the signed-in account, after the usual owner check.</summary>
    private static async Task<IResult> Link(LinkIdentityRequest request, ClaimsPrincipal principal, ServerDbContext db,
        SocialProofs proofs, TimeProvider clock)
    {
        var userId = principal.UserId();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return Results.NotFound();
        if (user.SuspendedAt is not null) return Problems.Forbidden(AccountEndpoints.Suspended);
        if (await AccountEndpoints.CheckOwnerAsync(user, request.CurrentPassword, request.CurrentProof, proofs) is { } refused)
            return refused;

        var identity = await proofs.VerifyAsync(request.Provider, request.IdToken, request.Nonce);
        if (identity is null) return Problems.BadRequest(SignInFailed, ProblemFields.Proof);

        var now = clock.GetUtcNow().UtcDateTime;
        var owner = await db.UserIdentities.Where(i => i.Provider == identity.Provider && i.Subject == identity.Subject)
            .Select(i => (int?)i.UserId).FirstOrDefaultAsync();
        if (owner == userId) return Results.Ok(AccountEndpoints.ToMe(user, now, await SocialProofs.LinkedProvidersAsync(db, userId)));
        if (owner is not null) return Problems.Conflict(LinkedElsewhere);
        if (await db.UserIdentities.AnyAsync(i => i.UserId == userId && i.Provider == identity.Provider))
            return Problems.Conflict(AlreadyLinked(identity.Provider));

        db.UserIdentities.Add(new UserIdentity
        {
            UserId = userId,
            Provider = identity.Provider,
            Subject = identity.Subject,
            Email = identity.Email,
            EmailIsRelay = identity.EmailIsRelay,
            CreatedAt = now,
            LastUsedAt = now
        });
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            return pg.ConstraintName == ServerDbContext.IdentitySubjectIndex
                ? Problems.Conflict(LinkedElsewhere)
                : Problems.Conflict(AlreadyLinked(identity.Provider));
        }
        return Results.Ok(AccountEndpoints.ToMe(user, now, await SocialProofs.LinkedProvidersAsync(db, userId)));
    }

    /// <summary>Refused when it would leave no way to sign in (no password, no other provider). Unlinking Apple with an
    /// Apple proof that carries an authorization code revokes the Apple sign-in too.</summary>
    private static async Task<IResult> Unlink(string provider, [FromBody] UnlinkIdentityRequest? request, ClaimsPrincipal principal,
        ServerDbContext db, SocialProofs proofs, IAppleRevoker apple, TimeProvider clock)
    {
        var userId = principal.UserId();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return Results.NotFound();
        var identity = await db.UserIdentities.FirstOrDefaultAsync(i => i.UserId == userId && i.Provider == provider);
        if (identity is null) return Problems.NotFound($"Your account has no {Name(provider)} sign-in.");
        // Before the owner check, so a refusal doesn't use up the nonce
        var others = await db.UserIdentities.CountAsync(i => i.UserId == userId && i.Id != identity.Id);
        if (!AccountEndpoints.HasPassword(user) && others == 0) return Problems.Conflict(LastWayIn);

        var proof = request?.Proof;
        if (await AccountEndpoints.CheckOwnerAsync(user, request?.CurrentPassword, proof, proofs) is { } refused) return refused;

        if (provider == SocialProviders.Apple && proof is { Provider: SocialProviders.Apple, AuthorizationCode: { Length: > 0 } code }
            && (!AccountEndpoints.HasPassword(user) || await proofs.ProvesUserAsync(userId, proof) is not null))
            await apple.RevokeAsync(code);

        db.UserIdentities.Remove(identity);
        await db.SaveChangesAsync();
        return Results.Ok(AccountEndpoints.ToMe(user, clock.GetUtcNow().UtcDateTime, await SocialProofs.LinkedProvidersAsync(db, userId)));
    }

    private static IResult LinkRequiredProblem(string provider) =>
        Results.Problem(detail: LinkRequired(provider), statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { [ProblemExtensions.SocialLinkRequired] = true });

    /// <summary>The email's start, cleaned to the username rules, with a number if it's taken; null for a relay address
    /// or when nothing usable comes out.</summary>
    internal static async Task<string?> SuggestUsernameAsync(ServerDbContext db, string? email, bool relay)
    {
        if (email is null || relay) return null;
        var local = email[..email.IndexOf('@')];
        var cleaned = new string(local.Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-').ToArray());
        if (cleaned.Length > Credentials.MaxUsernameLength - 3) cleaned = cleaned[..(Credentials.MaxUsernameLength - 3)];
        if (Credentials.CheckUsername(cleaned) is not null) return null;

        var candidates = new List<string> { cleaned };
        for (var i = 0; i < 5; i++) candidates.Add(cleaned + RandomNumberGenerator.GetInt32(10, 1000));
        var normalized = candidates.Select(User.NormalizeUsername).ToList();
        var taken = await db.Users.Where(u => normalized.Contains(u.UsernameNormalized)).Select(u => u.UsernameNormalized).ToListAsync();
        return candidates.FirstOrDefault(c => !taken.Contains(User.NormalizeUsername(c)) && Credentials.CheckUsername(c) is null);
    }
}
