using System.Security.Claims;
using GymApp.Contracts;
using GymApp.Core;
using GymApp.Server.Auth;
using GymApp.Server.Data;
using GymApp.Server.Email;
using GymApp.Server.Feedback;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GymApp.Server.Endpoints;

/// <summary><c>/v1/auth</c> (register, login, logout, password reset) and <c>/v1/me</c> (the account itself).</summary>
public static class AccountEndpoints
{
    private const string UsernameTaken = "That username is taken.";
    private const string EmailUsed = "That email is already used.";
    private const string WrongLogin = "Wrong username or password.";
    private const string WrongPassword = "That password is not right.";
    public const string Suspended = "This account is suspended. Write to gainstreak.app@gmail.com if you think that's a mistake.";
    private const string SameEmail = "That is already your email.";
    private const string SameUsername = "That is already your username.";

    /// <summary>Every reset request takes at least this long, longer than sending an email usually does, so the time
    /// it takes doesn't say whether an account has that address.</summary>
    private static readonly TimeSpan ResetRequestTakes = TimeSpan.FromSeconds(3);

    /// <summary>Verified against when the login matches no user, so an unknown name costs as much time as a wrong password.</summary>
    private static readonly Lazy<string> DummyHash = new(() => PasswordHasher.Hash(Guid.NewGuid().ToString()));

    public static void MapAccounts(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/v1/auth");
        auth.MapPost("/register", Register).AllowAnonymous().RequireRateLimiting(RateLimits.Register);
        auth.MapPost("/login", Login).AllowAnonymous().RequireRateLimiting(RateLimits.Login);
        auth.MapPost("/logout", Logout).RequireAuthorization();
        auth.MapPost("/password-reset", RequestPasswordReset).AllowAnonymous().RequireRateLimiting(RateLimits.PasswordReset);
        auth.MapPost("/password-reset/confirm", ResetPassword).AllowAnonymous().RequireRateLimiting(RateLimits.PasswordReset);

        var me = app.MapGroup("/v1/me");
        me.MapGet("", GetMe);
        me.MapPut("/email", ChangeEmail).RequireRateLimiting(RateLimits.Password);
        me.MapPost("/email/code", SendConfirmCode).RequireRateLimiting(RateLimits.EmailCode);
        me.MapPost("/email/confirm", ConfirmEmail).RequireRateLimiting(RateLimits.EmailCode);
        me.MapPut("/password", ChangePassword).RequireRateLimiting(RateLimits.Password);
        me.MapPut("/username", ChangeUsername).RequireRateLimiting(RateLimits.Password);
        me.MapDelete("", DeleteAccount).RequireRateLimiting(RateLimits.Password);
    }

    private static async Task<IResult> Register(RegisterRequest request, ServerDbContext db, TimeProvider clock,
        SignUpLimiter signUps, HttpContext http)
    {
        // The same answer the rate limiter gives (429, no body), so the app shows its usual "too many tries" message
        var address = RateLimits.AddressKey(http.Connection.RemoteIpAddress);
        if (signUps.IsFull(address)) return Results.StatusCode(StatusCodes.Status429TooManyRequests);

        var username = (request.Username ?? "").Trim();
        var email = Credentials.NormalizeEmail(request.Email ?? "");
        var password = request.Password ?? "";
        if (Credentials.CheckUsername(username) is { } nameError) return Problems.BadRequest(nameError, ProblemFields.Username);
        if (Credentials.CheckEmail(email) is { } emailError) return Problems.BadRequest(emailError, ProblemFields.Email);
        if (Credentials.CheckPassword(password) is { } passwordError) return Problems.BadRequest(passwordError, ProblemFields.Password);

        var normalized = User.NormalizeUsername(username);
        if (await db.Users.AnyAsync(u => u.UsernameNormalized == normalized)) return Problems.Conflict(UsernameTaken, ProblemFields.Username);
        if (await db.Users.AnyAsync(u => u.Email == email)) return Problems.Conflict(EmailUsed, ProblemFields.Email);

        var now = clock.GetUtcNow().UtcDateTime;
        var user = new User
        {
            Username = username,
            UsernameNormalized = normalized,
            Email = email,
            PasswordHash = PasswordHasher.Hash(password),
            CreatedAt = now
        };
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            // Someone registered the same name or email between the check and the insert
            return pg.ConstraintName == ServerDbContext.EmailIndex
                ? Problems.Conflict(EmailUsed, ProblemFields.Email)
                : Problems.Conflict(UsernameTaken, ProblemFields.Username);
        }

        var token = SessionTokens.Start(db, user.Id, request.DeviceName, now);
        await db.SaveChangesAsync();

        // Only a created account counts. A spike across the server goes to Discord before answering: Cloud Run may
        // stop the app once the response is sent
        if (signUps.Record(address) is { } lastHour && http.RequestServices.GetService<DiscordFeedbackForwarder>() is { } discord)
            await discord.PostSignUpAlertAsync(lastHour);

        return Results.Created("/v1/me", new AuthResponse(token, ToMe(user, now)));
    }

    private static async Task<IResult> Login(LoginRequest request, ServerDbContext db, TimeProvider clock)
    {
        var login = (request.Login ?? "").Trim();
        var password = request.Password ?? "";
        // No real password is this long, and hashing a huge one is wasted work; the length says nothing about the user
        if (password.Length > Credentials.MaxPasswordLength) return Problems.Unauthorized(WrongLogin);

        User? user;
        if (login.Contains('@'))
        {
            var email = Credentials.NormalizeEmail(login);
            user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        }
        else
        {
            var normalized = User.NormalizeUsername(login);
            user = await db.Users.FirstOrDefaultAsync(u => u.UsernameNormalized == normalized);
        }

        // Always hash, so the response time doesn't tell which usernames exist
        var valid = PasswordHasher.Verify(password, user?.PasswordHash ?? DummyHash.Value) && user is not null;
        if (!valid) return Problems.Unauthorized(WrongLogin);
        // Only after the password: a stranger can't find out that an account is suspended
        if (user!.SuspendedAt is not null) return Problems.Forbidden(Suspended);

        // The password is right and in hand: bring an older hash up to today's work factor (saved with the session below)
        if (PasswordHasher.NeedsRehash(user.PasswordHash)) user.PasswordHash = PasswordHasher.Hash(password);

        var now = clock.GetUtcNow().UtcDateTime;
        var token = SessionTokens.Start(db, user.Id, request.DeviceName, now);
        await db.SaveChangesAsync();
        return Results.Ok(new AuthResponse(token, ToMe(user, now)));
    }

    private static async Task<IResult> Logout(ClaimsPrincipal principal, ServerDbContext db)
    {
        var sessionId = principal.SessionId();
        await db.Sessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> GetMe(ClaimsPrincipal principal, ServerDbContext db, TimeProvider clock)
    {
        var userId = principal.UserId();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        return user is null ? Results.NotFound() : Results.Ok(ToMe(user, clock.GetUtcNow().UtcDateTime));
    }

    /// <summary>Phase 28. Everything else relates to the user by id, so friendships, shares, blocks, reports and the
    /// invite code all carry over; other users read the new name on their next request. The old name is free at once.
    /// A change of capital letters only doesn't count towards the waiting time.</summary>
    private static async Task<IResult> ChangeUsername(ChangeUsernameRequest request, ClaimsPrincipal principal,
        ServerDbContext db, TimeProvider clock)
    {
        var username = (request.Username ?? "").Trim();
        if (Credentials.CheckUsername(username) is { } nameError) return Problems.BadRequest(nameError, ProblemFields.Username);

        var userId = principal.UserId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return Results.NotFound();
        // Suspending ends every session, so this is only a backstop
        if (user.SuspendedAt is not null) return Problems.Forbidden(Suspended);
        if (!IsCurrentPassword(request.CurrentPassword, user))
            return Problems.BadRequest(WrongPassword, ProblemFields.Password);
        if (user.Username == username) return Problems.BadRequest(SameUsername, ProblemFields.Username);

        var now = clock.GetUtcNow().UtcDateTime;
        var normalized = User.NormalizeUsername(username);
        var capitalsOnly = normalized == user.UsernameNormalized;
        if (!capitalsOnly)
        {
            if (AllowedAt(user, now) is { } allowedAt)
                return Problems.TooManyRequests(Credentials.UsernameChangeTooSoonMessage(allowedAt), ProblemFields.Username,
                    new Dictionary<string, object?> { ["usernameChangeAllowedAt"] = allowedAt });
            if (await db.Users.AnyAsync(u => u.UsernameNormalized == normalized))
                return Problems.Conflict(UsernameTaken, ProblemFields.Username);
            user.UsernameChangedAt = now;
        }

        db.UsernameChanges.Add(new UsernameChange { UserId = user.Id, OldUsername = user.Username, NewUsername = username, ChangedAt = now });
        user.Username = username;
        user.UsernameNormalized = normalized;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Someone took the name between the check and the update
            return Problems.Conflict(UsernameTaken, ProblemFields.Username);
        }
        return Results.Ok(ToMe(user, now));
    }

    /// <summary>When the next rename works, or null when it works now.</summary>
    private static DateTime? AllowedAt(User user, DateTime now) =>
        user.UsernameChangedAt is { } changed && changed + Credentials.UsernameChangeCooldown > now
            ? DateTime.SpecifyKind(changed + Credentials.UsernameChangeCooldown, DateTimeKind.Utc)
            : null;

    private static async Task<IResult> ChangeEmail(ChangeEmailRequest request, ClaimsPrincipal principal, ServerDbContext db)
    {
        var email = Credentials.NormalizeEmail(request.Email ?? "");
        if (Credentials.CheckEmail(email) is { } emailError) return Problems.BadRequest(emailError, ProblemFields.Email);

        var userId = principal.UserId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return Results.NotFound();
        if (!IsCurrentPassword(request.CurrentPassword, user))
            return Problems.BadRequest(WrongPassword, ProblemFields.Password);
        if (user.Email == email) return Problems.BadRequest(SameEmail, ProblemFields.Email);
        if (await db.Users.AnyAsync(u => u.Email == email)) return Problems.Conflict(EmailUsed, ProblemFields.Email);

        user.Email = email;
        user.EmailConfirmedAt = null;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Someone took the email between the check and the update
            return Problems.Conflict(EmailUsed, ProblemFields.Email);
        }
        // A code sent to the old address means nothing now
        await db.EmailCodes.Where(c => c.UserId == userId).ExecuteDeleteAsync();
        return Results.NoContent();
    }

    /// <summary>The app asks for the code from its confirm screen, not as part of signing up or changing the email: those
    /// must answer inside its 10-second timeout, which a cold start plus a slow mail server could use up.</summary>
    private static async Task<IResult> SendConfirmCode(ClaimsPrincipal principal, ServerDbContext db, EmailCodeService codes)
    {
        var userId = principal.UserId();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return Results.NotFound();
        if (user.EmailConfirmedAt is not null) return Problems.Conflict(EmailCodeRules.AlreadyConfirmedMessage);
        return await codes.SendAsync(user, EmailCodePurpose.ConfirmEmail) switch
        {
            EmailCodeService.Outcome.Sent => Results.NoContent(),
            EmailCodeService.Outcome.TooSoon => Problems.BadRequest(EmailCodeRules.TooSoonMessage),
            _ => Problems.BadRequest(EmailCodeRules.NotSentMessage)
        };
    }

    private static async Task<IResult> ConfirmEmail(ConfirmEmailRequest request, ClaimsPrincipal principal, ServerDbContext db,
        EmailCodeService codes, TimeProvider clock)
    {
        var userId = principal.UserId();
        if (!await codes.CheckAsync(userId, EmailCodePurpose.ConfirmEmail, request.Code))
            return Problems.BadRequest(EmailCodeRules.WrongCodeMessage);
        var now = clock.GetUtcNow().UtcDateTime;
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(u => u.SetProperty(x => x.EmailConfirmedAt, now));
        return Results.NoContent();
    }

    /// <summary>Always answers the same, after <see cref="ResetRequestTakes"/>. A suspended account gets no code.</summary>
    private static async Task<IResult> RequestPasswordReset(PasswordResetRequest request, ServerDbContext db, EmailCodeService codes)
    {
        var wait = Task.Delay(ResetRequestTakes);
        var email = Credentials.NormalizeEmail(request.Email ?? "");
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email && u.SuspendedAt == null);
        if (user is not null) await codes.SendAsync(user, EmailCodePurpose.ResetPassword);
        await wait;
        return Results.NoContent();
    }

    /// <summary>The right code proves the inbox, so the email counts as confirmed too. Every device has to sign in again:
    /// someone resetting a password may be locking a stranger out.</summary>
    private static async Task<IResult> ResetPassword(PasswordResetConfirmRequest request, ServerDbContext db, EmailCodeService codes, TimeProvider clock)
    {
        var newPassword = request.NewPassword ?? "";
        if (Credentials.CheckPassword(newPassword) is { } passwordError) return Problems.BadRequest(passwordError, ProblemFields.NewPassword);

        var email = Credentials.NormalizeEmail(request.Email ?? "");
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email && u.SuspendedAt == null);
        if (user is null || !await codes.CheckAsync(user.Id, EmailCodePurpose.ResetPassword, request.Code))
            return Problems.BadRequest(EmailCodeRules.WrongCodeMessage);

        await using var tx = await db.Database.BeginTransactionAsync();
        user.PasswordHash = PasswordHasher.Hash(newPassword);
        user.EmailConfirmedAt ??= clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync();
        await db.Sessions.Where(s => s.UserId == user.Id).ExecuteDeleteAsync();
        await tx.CommitAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> ChangePassword(ChangePasswordRequest request, ClaimsPrincipal principal, ServerDbContext db)
    {
        var userId = principal.UserId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return Results.NotFound();
        if (!IsCurrentPassword(request.CurrentPassword, user))
            return Problems.BadRequest(WrongPassword, ProblemFields.Password);
        var newPassword = request.NewPassword ?? "";
        if (Credentials.CheckPassword(newPassword) is { } passwordError) return Problems.BadRequest(passwordError, ProblemFields.NewPassword);

        // Every other device has to sign in again with the new password; this one stays signed in
        var sessionId = principal.SessionId();
        await using var tx = await db.Database.BeginTransactionAsync();
        user.PasswordHash = PasswordHasher.Hash(newPassword);
        await db.SaveChangesAsync();
        await db.Sessions.Where(s => s.UserId == userId && s.Id != sessionId).ExecuteDeleteAsync();
        await tx.CommitAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteAccount([FromBody] DeleteAccountRequest request, ClaimsPrincipal principal, ServerDbContext db)
    {
        var userId = principal.UserId();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return Results.NotFound();
        if (!IsCurrentPassword(request.Password, user))
            return Problems.BadRequest(WrongPassword, ProblemFields.Password);

        // The database cascades to sessions and, from 13e on, friendships, stats and check-ins; from 0.28.0 the
        // username history too
        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync();
        return Results.NoContent();
    }

    /// <summary>No real password is longer than the limit, and hashing a huge one is wasted work (as at login).</summary>
    private static bool IsCurrentPassword(string? given, User user) =>
        given is { Length: <= Credentials.MaxPasswordLength } && PasswordHasher.Verify(given, user.PasswordHash);

    private static MeResponse ToMe(User user, DateTime now) => new(user.Id, user.Username, user.Email, user.ShareGymCheckIns,
        user.Avatar, user.EmailConfirmedAt is not null, AllowedAt(user, now), DateTime.SpecifyKind(user.CreatedAt, DateTimeKind.Utc));
}
