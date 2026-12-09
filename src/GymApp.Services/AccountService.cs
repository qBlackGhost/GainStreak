using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GymApp.Client;
using GymApp.Contracts;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Services;

/// <summary>
/// Accounts on the social server, which is the real login; the local <see cref="User"/> row is its cache, linked by
/// <see cref="User.ServerUserId"/>, so every local table keeps pointing at the local id and no workout data moves.
/// The local row also caches the email and a hash of the password, so this phone's own account can sign in offline.
/// The signed-in row is marked with a hash of the session token (in <see cref="User.RememberTokenHash"/>), so a restart
/// with no connection knows whose token it holds.
/// </summary>
public class AccountService(
    SocialApiClient api, IDbContextFactory<AppDbContext> dbFactory, ITokenStore tokens, SessionService session,
    string? deviceName = null) : IAccountService
{
    public const string WrongLogin = "Wrong username or password.";
    public const string SessionEndedNotice = "Your session ended. Sign in again.";
    public const string NeedsEmailMessage = "Add an email to move your account online.";
    public const string RenameNeedsConnectionMessage = "Changing your username needs a connection. Try again when you're online.";
    public const string RenameNotAvailableMessage = "Changing your username isn't available yet. Try again later.";

    private readonly string _device = deviceName ?? Environment.MachineName;

    /// <summary>Only ever from the server this session, so it isn't kept on the phone.</summary>
    public bool? EmailConfirmed { get; private set; }

    /// <summary>From the server, like <see cref="EmailConfirmed"/>.</summary>
    public DateTime? UsernameChangeAllowedAt { get; private set; }

    public async Task<AccountResult> RegisterAsync(string username, string email, string password)
    {
        username = username.Trim();
        email = Credentials.NormalizeEmail(email);
        if (CheckNew(username, email, password) is { } invalid) return invalid;

        // An account from before Phase 14 on this computer should be moved online, not registered next to itself
        await using (var db = await dbFactory.CreateDbContextAsync())
            if (await db.Users.AnyAsync(u => u.ServerUserId == null && (u.Username == username || u.Email == email)))
                return AccountResult.Fail("This computer already has that account. Sign in with it to move it online.", FormField.Username);

        var r = await api.RegisterAsync(new RegisterRequest(username, email, password, _device));
        if (!r.IsOk) return Failed(r);
        var user = await SaveLinkedAsync(r.Value!.User, password, localUserId: null, r.Value.Token);
        return SignedIn(user, r.Value.Token, newAccount: true);
    }

    public async Task<AccountResult> SignInAsync(string login, string password)
    {
        login = login.Trim();
        var r = await api.LoginAsync(new LoginRequest(login, password, _device));

        if (r.IsOk)
        {
            var me = r.Value!.User;
            await using var db = await dbFactory.CreateDbContextAsync();
            // No linked row yet, but this computer's account from before Phase 14 has the same login and password:
            // it's the same person, so their workouts join the server account instead of starting a new local user
            var localId = await db.Users.Where(u => u.ServerUserId == me.Id).Select(u => (int?)u.Id).FirstOrDefaultAsync()
                ?? (await FindUnlinkedAsync(db, login, password))?.Id;
            var user = await SaveLinkedAsync(me, password, localId, r.Value.Token);
            return SignedIn(user, r.Value.Token);
        }

        // Offline, or this build is too old for the server: this phone's own account still signs in from its cache,
        // so workouts can be logged; friends show cached data until there's a connection (or an update)
        if (r.IsOffline || r.IsUpdateRequired)
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            var cached = await FindLocalAsync(db, login, linked: true);
            if (cached is null || !PasswordHasher.Verify(password, cached.PasswordHash))
                return AccountResult.Fail(cached is null ? r.Error! : WrongLogin);
            // Too old a build isn't offline: the update banner says why friends are stale, not "you're offline"
            session.SignIn(cached, offline: r.IsOffline);
            return AccountResult.Ok(cached, offline: r.IsOffline);
        }

        // Refused. A 401 is a wrong login, and never falls back to the cache; it may be an account not online yet
        if (r.Status == 401)
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            if (await FindUnlinkedAsync(db, login, password) is { } local)
                return new AccountResult(false) { MoveOnline = new MoveOnlineOffer(local.Id, local.Username, local.Email) };
            return AccountResult.Fail(WrongLogin);
        }
        return Failed(r);
    }

    public async Task<AccountResult> MoveOnlineAsync(int localUserId, string password, string? email = null, string? username = null)
    {
        User local;
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var found = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == localUserId && u.ServerUserId == null);
            if (found is null || !PasswordHasher.Verify(password, found.PasswordHash)) return AccountResult.Fail(WrongLogin);
            local = found;
        }

        var name = (username ?? local.Username).Trim();
        var mail = email is null ? local.Email : Credentials.NormalizeEmail(email);
        if (mail is null) return AccountResult.Fail(NeedsEmailMessage, FormField.Email);
        if (Credentials.CheckUsername(name) is { } nameError) return AccountResult.Fail(nameError, FormField.Username);
        if (Credentials.CheckEmail(mail) is { } emailError) return AccountResult.Fail(emailError, FormField.Email);

        // Old local passwords may break today's rules; the server checks, and its message goes under the password
        var r = await api.RegisterAsync(new RegisterRequest(name, mail, password, _device));
        if (!r.IsOk) return Failed(r);
        var user = await SaveLinkedAsync(r.Value!.User, password, localUserId, r.Value.Token);
        return SignedIn(user, r.Value.Token);
    }

    // The token RestoreWithoutWaitingAsync signed in with, until ConfirmRestoredAsync has asked the server about it
    private string? _unconfirmed;
    private int _ending;

    public async Task<bool> RestoreWithoutWaitingAsync()
    {
        if (tokens.Get() is not { } token) return false;
        User? cached;
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var hash = TokenHash(token);
            cached = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.ServerUserId != null && u.RememberTokenHash == hash);
        }
        if (cached is null) return await RestoreAsync();   // nobody marked with this token: the server decides, as before
        _unconfirmed = token;
        session.SignIn(cached);
        return true;
    }

    public async Task ConfirmRestoredAsync()
    {
        if (Interlocked.Exchange(ref _unconfirmed, null) is not { } token) return;
        var r = await api.GetMeAsync();
        // Signed out, or into another account, while the server was answering: nothing left to confirm
        if (session.CurrentUser is not { } current || tokens.Get() != token) return;
        if (r.IsOk)
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == current.Id);
            if (user is null || user.ServerUserId != r.Value!.Id)
            {
                await EndSessionAsync();
                return;
            }
            await RefreshAsync(db, user, r.Value!, password: null);
            Remember(r.Value!);
            await db.SaveChangesAsync();
            session.Reload(user);
            return;
        }
        if (r.IsOffline) session.MarkOffline();
        else if (!r.IsUpdateRequired) await EndSessionAsync();   // 401 or any other refusal: the token is no good
    }

    public async Task<bool> RestoreAsync()
    {
        if (tokens.Get() is not { } token) return false;
        var r = await api.GetMeAsync();
        if (r.IsOk)
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            var user = await db.Users.FirstOrDefaultAsync(u => u.ServerUserId == r.Value!.Id);
            if (user is null)
            {
                // The token outlived this computer's copy of the account (deleted locally): sign in again to rebuild it
                tokens.Clear();
                return false;
            }
            await RefreshAsync(db, user, r.Value!, password: null);
            Remember(r.Value!);
            user.RememberTokenHash = TokenHash(token);
            await db.SaveChangesAsync();
            session.SignIn(user);
            return true;
        }
        // Offline, or too old a build (the token may still be good: keep it for after the update)
        if (r.IsOffline || r.IsUpdateRequired)
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            var hash = TokenHash(token);
            var cached = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.ServerUserId != null && u.RememberTokenHash == hash);
            if (cached is null) return false;
            session.SignIn(cached, offline: r.IsOffline);
            return true;
        }
        // 401: expired or revoked. Anything else: the token is no good either way
        tokens.Clear();
        return false;
    }

    public async Task LogOutAsync()
    {
        // Best effort: offline, the server's session just runs out on its own
        if (tokens.Get() is not null) await api.LogoutAsync();
        await ForgetAsync(clearCache: true);
        session.SignOut();
    }

    /// <summary>The server said the token is no longer valid (the client's SessionExpired). Signs out to the login screen.</summary>
    public async Task EndSessionAsync()
    {
        // Once: the client's SessionExpired and ConfirmRestoredAsync can both report the same 401
        if (!session.IsLoggedIn || Interlocked.Exchange(ref _ending, 1) == 1) return;
        try
        {
            await ForgetAsync(clearCache: false);
            session.SignOut(SessionEndedNotice);
        }
        finally
        {
            Interlocked.Exchange(ref _ending, 0);
        }
    }

    public async Task<AccountResult> SendConfirmCodeAsync()
    {
        var r = await api.SendConfirmCodeAsync();
        return r.IsOk ? new AccountResult(true) : Failed(r);
    }

    public async Task<AccountResult> ConfirmEmailAsync(string code)
    {
        var r = await api.ConfirmEmailAsync(new ConfirmEmailRequest(code.Trim()));
        if (!r.IsOk) return Failed(r);
        EmailConfirmed = true;
        return new AccountResult(true);
    }

    public async Task<AccountResult> RequestPasswordResetAsync(string email)
    {
        email = Credentials.NormalizeEmail(email);
        if (Credentials.CheckEmail(email) is { } emailError) return AccountResult.Fail(emailError, FormField.Email);
        var r = await api.RequestPasswordResetAsync(new PasswordResetRequest(email));
        return r.IsOk ? new AccountResult(true) : Failed(r);
    }

    public async Task<AccountResult> ResetPasswordAsync(string email, string code, string newPassword)
    {
        email = Credentials.NormalizeEmail(email);
        if (Credentials.CheckPassword(newPassword) is { } passwordError) return AccountResult.Fail(passwordError, FormField.NewPassword);
        var r = await api.ResetPasswordAsync(new PasswordResetConfirmRequest(email, code.Trim(), newPassword));
        if (!r.IsOk) return Failed(r);

        // The cached copy too, or the old password would still sign in on this phone while offline
        await using var db = await dbFactory.CreateDbContextAsync();
        var hash = PasswordHasher.Hash(newPassword, PasswordHasher.DeviceIterations);
        await db.Users.Where(u => u.ServerUserId != null && u.Email == email).ExecuteUpdateAsync(u => u
            .SetProperty(x => x.PasswordHash, hash)
            .SetProperty(x => x.RememberTokenHash, (string?)null));
        return new AccountResult(true);
    }

    public Task<AccountResult> ChangeEmailAsync(string newEmail, string currentPassword) =>
        ChangeEmailAsync(newEmail, currentPassword, proof: null);

    public Task<AccountResult> ChangeEmailAsync(string newEmail, SocialProof proof) => ChangeEmailAsync(newEmail, "", proof);

    private async Task<AccountResult> ChangeEmailAsync(string newEmail, string currentPassword, SocialProof? proof)
    {
        if (session.CurrentUser is not { } current) return AccountResult.Fail("Sign in first.");
        var email = Credentials.NormalizeEmail(newEmail);
        if (Credentials.CheckEmail(email) is { } emailError) return AccountResult.Fail(emailError, FormField.Email);

        var r = await api.ChangeEmailAsync(new ChangeEmailRequest(currentPassword, email, proof));
        if (!r.IsOk) return Failed(r);

        await using var db = await dbFactory.CreateDbContextAsync();
        var user = await db.Users.FirstAsync(u => u.Id == current.Id);
        await FreeLocalNamesAsync(db, user.Username, email, user.Id);
        user.Email = email;
        await db.SaveChangesAsync();
        current.Email = email;
        EmailConfirmed = false;
        return AccountResult.Ok(user);
    }

    public async Task<AccountResult> ChangePasswordAsync(string currentPassword, string newPassword)
    {
        if (session.CurrentUser is not { } current) return AccountResult.Fail("Sign in first.");
        if (Credentials.CheckPassword(newPassword) is { } passwordError) return AccountResult.Fail(passwordError, FormField.NewPassword);

        var r = await api.ChangePasswordAsync(new ChangePasswordRequest(currentPassword, newPassword));
        if (!r.IsOk) return Failed(r);
        return await SavePasswordAsync(current, newPassword);
    }

    public async Task<AccountResult> SetPasswordAsync(string newPassword, SocialProof proof)
    {
        if (session.CurrentUser is not { } current) return AccountResult.Fail("Sign in first.");
        if (Credentials.CheckPassword(newPassword) is { } passwordError) return AccountResult.Fail(passwordError, FormField.NewPassword);

        var r = await api.SetPasswordAsync(newPassword, proof);
        if (!r.IsOk) return Failed(r);
        _hasPassword = true;
        return await SavePasswordAsync(current, newPassword);
    }

    /// <summary>The new password's hash on the local row, so this phone signs in with it offline too.</summary>
    private async Task<AccountResult> SavePasswordAsync(User current, string newPassword)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var user = await db.Users.FirstAsync(u => u.Id == current.Id);
        user.PasswordHash = PasswordHasher.Hash(newPassword, PasswordHasher.DeviceIterations);
        await db.SaveChangesAsync();
        current.PasswordHash = user.PasswordHash;
        return AccountResult.Ok(user);
    }

    public Task<AccountResult> ChangeUsernameAsync(string newUsername, string currentPassword) =>
        ChangeUsernameAsync(newUsername, currentPassword, proof: null);

    public Task<AccountResult> ChangeUsernameAsync(string newUsername, SocialProof proof) => ChangeUsernameAsync(newUsername, "", proof);

    private async Task<AccountResult> ChangeUsernameAsync(string newUsername, string currentPassword, SocialProof? proof)
    {
        if (session.CurrentUser is not { } current) return AccountResult.Fail("Sign in first.");
        var username = newUsername.Trim();
        if (Credentials.CheckUsername(username) is { } nameError) return AccountResult.Fail(nameError, FormField.Username);

        var r = await api.ChangeUsernameAsync(new ChangeUsernameRequest(username, currentPassword, proof));
        if (r.IsOffline) return AccountResult.Fail(RenameNeedsConnectionMessage);
        // A server from before 0.28.0 has no such endpoint
        if (r.Status == 404) return AccountResult.Fail(RenameNotAvailableMessage);
        if (!r.IsOk)
        {
            // Inside the waiting time: the message has the date, and the screen wants it too
            if (r.Status == 429 && r.Field == ProblemFields.Username && (await api.GetMeAsync()).Value is { } fresh)
                UsernameChangeAllowedAt = fresh.UsernameChangeAllowedAt;
            return Failed(r);
        }

        var me = r.Value!;
        User user;
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            user = await db.Users.FirstAsync(u => u.Id == current.Id);
            await RefreshAsync(db, user, me, password: null);
            await db.SaveChangesAsync();
        }
        Remember(me);
        await RenameInCacheAsync(dbFactory, current.Id, me.Username);
        current.Username = me.Username;
        session.NotifyUserUpdated();
        return AccountResult.Ok(user);
    }

    public async Task<UsernameChangeCheck> CheckUsernameChangeAsync()
    {
        var r = await api.GetMeAsync();
        if (r.IsOk) Remember(r.Value!);
        // Refused (too old a build, say) counts as not reachable for a rename too
        return new UsernameChangeCheck(r.IsOk, UsernameChangeAllowedAt);
    }

    /// <summary>The cached boards show this user's own row under its old name until the next fetch: rewrite those rows
    /// now, so a rename shows at once, offline too. Friends, requests, the inbox and friends' check-ins only hold
    /// other people's names.</summary>
    internal static async Task RenameInCacheAsync(IDbContextFactory<AppDbContext> dbFactory, int userId, string username)
    {
        var cache = new SocialCacheStore(dbFactory);
        foreach (var key in new[] { SocialCacheKeys.LeaderboardThisWeek, SocialCacheKeys.LeaderboardAllTime, SocialCacheKeys.LeaderboardLastWeek })
            await cache.UpdateAsync<LeaderboardResponse>(userId, key, board => board with
            {
                Rows = board.Rows.Select(row => row.IsYou ? row with { Username = username } : row).ToList()
            });
    }

    public Task<AccountResult> DeleteAccountAsync(string password) => DeleteAccountAsync(password, proof: null);

    public Task<AccountResult> DeleteAccountAsync(SocialProof proof) => DeleteAccountAsync("", proof);

    private async Task<AccountResult> DeleteAccountAsync(string password, SocialProof? proof)
    {
        if (session.CurrentUser is not { } current) return AccountResult.Fail("Sign in first.");
        var r = await api.DeleteAccountAsync(new DeleteAccountRequest(password, proof));
        if (r.IsOffline) return AccountResult.Fail("Deleting your account needs a connection. Try again when you're online.");
        if (!r.IsOk) return Failed(r);

        // Only once the server has deleted it: otherwise a failure would leave an online account with no local data
        await using (var db = await dbFactory.CreateDbContextAsync())
            await LocalAccounts.DeleteUserAsync(db, current.Id);
        tokens.Clear();
        session.SignOut();
        return new AccountResult(true);
    }

    // --- Sign in with Google and Apple (Phase 28) ---

    private bool? _hasPassword;
    private IReadOnlyList<string> _linked = [];
    private SocialConfigResponse? _config;

    /// <summary>The server's word when known; before it (offline since the app started), a local row without a password
    /// hash is an account made with a provider (a password set or changed on this phone always leaves one).</summary>
    public bool? HasPassword => _hasPassword ?? (session.CurrentUser is { PasswordHash: "" } ? false : null);

    public IReadOnlyList<string> LinkedProviders => _linked;

    public async Task<SocialConfigResponse?> GetSocialConfigAsync()
    {
        if (_config is not null) return _config;
        var r = await api.GetSocialConfigAsync();
        // Offline or refused (a server from before 0.28.0 answers 404): no buttons, ask again next time
        if (!r.IsOk || r.Value!.Providers is not { Count: > 0 }) return null;
        return _config = r.Value;
    }

    public async Task<SocialNonceResult> GetSocialNonceAsync()
    {
        var r = await api.GetSocialNonceAsync();
        if (r.IsOffline) return SocialNonceResult.Fail(SocialTexts.NeedsConnection);
        return r.IsOk ? new SocialNonceResult(r.Value!.Nonce, null) : SocialNonceResult.Fail(r.Error!);
    }

    public async Task<SocialSignInOutcome> SignInWithSocialAsync(SocialProof proof)
    {
        var r = await api.SocialSignInAsync(new SocialSignInRequest(proof.Provider, proof.IdToken, proof.Nonce, _device,
            proof.AuthorizationCode));
        if (r.IsOffline) return SocialSignInOutcome.Fail(proof.Provider, SocialTexts.NeedsConnection);
        if (r.SocialLinkRequired)
            return new SocialSignInOutcome(SocialSignInKind.LinkRequired, proof.Provider) { Email = SocialTokenPeek.Email(proof.IdToken) };
        if (!r.IsOk) return SocialSignInOutcome.Fail(proof.Provider, r.Error!);
        if (r.Value!.SignUp is { } offer) return new SocialSignInOutcome(SocialSignInKind.NeedsUsername, proof.Provider) { Offer = offer };

        var auth = r.Value.Auth!;
        int? localId;
        await using (var db = await dbFactory.CreateDbContextAsync())
            localId = await db.Users.Where(u => u.ServerUserId == auth.User.Id).Select(u => (int?)u.Id).FirstOrDefaultAsync();
        var user = await SaveLinkedAsync(auth.User, password: null, localId, auth.Token);
        return new SocialSignInOutcome(SocialSignInKind.SignedIn, proof.Provider) { Account = SignedIn(user, auth.Token) };
    }

    public async Task<AccountResult> CompleteSocialSignUpAsync(string ticket, string username, string? email = null)
    {
        username = username.Trim();
        if (Credentials.CheckUsername(username) is { } nameError) return AccountResult.Fail(nameError, FormField.Username);
        if (email is not null)
        {
            email = Credentials.NormalizeEmail(email);
            if (Credentials.CheckEmail(email) is { } emailError) return AccountResult.Fail(emailError, FormField.Email);
        }
        var r = await api.CompleteSocialSignUpAsync(new SocialCompleteRequest(ticket, username, _device, email));
        if (!r.IsOk) return Failed(r);
        var user = await SaveLinkedAsync(r.Value!.User, password: null, localUserId: null, r.Value.Token);
        return SignedIn(user, r.Value.Token, newAccount: true);
    }

    public async Task<AccountResult> LinkSocialAsync(SocialProof proof, string? currentPassword, SocialProof? currentProof = null)
    {
        if (session.CurrentUser is null) return AccountResult.Fail("Sign in first.");
        var r = await api.LinkIdentityAsync(new LinkIdentityRequest(proof.Provider, proof.IdToken, proof.Nonce,
            string.IsNullOrEmpty(currentPassword) ? null : currentPassword, currentProof));
        if (!r.IsOk) return Failed(r);
        Remember(r.Value!);
        return new AccountResult(true);
    }

    public async Task<AccountResult> UnlinkSocialAsync(string provider, string? currentPassword, SocialProof? proof = null)
    {
        if (session.CurrentUser is null) return AccountResult.Fail("Sign in first.");
        var r = await api.UnlinkIdentityAsync(provider,
            new UnlinkIdentityRequest(string.IsNullOrEmpty(currentPassword) ? null : currentPassword, proof));
        if (!r.IsOk) return Failed(r);
        Remember(r.Value!);
        return new AccountResult(true);
    }

    /// <summary>What this session keeps from the server's view of the account (not stored on the phone).</summary>
    private void Remember(MeResponse me)
    {
        EmailConfirmed = me.EmailConfirmed;
        UsernameChangeAllowedAt = me.UsernameChangeAllowedAt;
        // An older server sends neither: unknown stays unknown, and the forms ask for the password as before
        if (me.HasPassword is { } hasPassword) _hasPassword = hasPassword;
        if (me.LinkedProviders is { } linked) _linked = linked.ToList();
    }

    // --- Helpers ---

    private AccountResult SignedIn(User user, string token, bool newAccount = false)
    {
        tokens.Set(token);
        session.SignIn(user, newAccount: newAccount);
        return AccountResult.Ok(user);
    }

    /// <summary>Clears the token and this computer's mark of it; with <paramref name="clearCache"/>, the cached friend data too.
    /// Workouts stay.</summary>
    private async Task ForgetAsync(bool clearCache)
    {
        EmailConfirmed = null;
        UsernameChangeAllowedAt = null;
        _hasPassword = null;
        _linked = [];
        tokens.Clear();
        if (session.CurrentUser is not { } user) return;
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.RememberTokenHash, (string?)null));
        if (clearCache) await db.SocialCache.Where(c => c.UserId == user.Id).ExecuteDeleteAsync();
    }

    /// <summary>Creates or updates the local row for a server account (the row <paramref name="localUserId"/> if given),
    /// caching its username, email, password hash and sharing setting, and marks it as the holder of <paramref name="token"/>.</summary>
    private async Task<User> SaveLinkedAsync(MeResponse me, string? password, int? localUserId, string token)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var user = localUserId is { } id ? await db.Users.FirstAsync(u => u.Id == id) : null;
        if (user is null)
        {
            user = new User();
            db.Users.Add(user);
        }
        user.ServerUserId = me.Id;
        user.RememberTokenHash = TokenHash(token);
        Remember(me);
        await RefreshAsync(db, user, me, password);
        await db.SaveChangesAsync();
        return user;
    }

    /// <summary>Copies the server's view of the account onto the local row (not saved).</summary>
    private static async Task RefreshAsync(AppDbContext db, User user, MeResponse me, string? password)
    {
        await FreeLocalNamesAsync(db, me.Username, me.Email, user.Id);
        user.Username = me.Username;
        user.Email = me.Email;
        // The row on a new phone is newer than the account: the date only ever moves back (Weigh-in Habit's cutoff)
        if (me.CreatedAt is { } created && created.ToUniversalTime() < user.CreatedAt) user.CreatedAt = created.ToUniversalTime();
        if (password is not null && !PasswordHasher.Verify(password, user.PasswordHash))
            user.PasswordHash = PasswordHasher.Hash(password, PasswordHasher.DeviceIterations);

        if (user.Id == 0)
        {
            if (me.ShareGymCheckIns is not null || me.Avatar is not null)
                db.UserProfiles.Add(new UserProfile { User = user, ShareGymCheckIns = me.ShareGymCheckIns, Avatar = me.Avatar });
            return;
        }

        // A sharing or avatar change still waiting to upload is newer than what the server says
        var pending = await db.SyncStates.Where(s => s.UserId == user.Id)
            .Select(s => new { s.SharingDirtySince, s.AvatarDirtySince }).FirstOrDefaultAsync();
        if (pending is { SharingDirtySince: not null, AvatarDirtySince: not null }) return;
        if (await ProfileService.ProfileForWriteAsync(db, user.Id) is not { } profile) return;
        if (pending?.SharingDirtySince is null) profile.ShareGymCheckIns = me.ShareGymCheckIns;
        if (pending?.AvatarDirtySince is null) profile.Avatar = me.Avatar;
    }

    /// <summary>
    /// Usernames and emails are unique locally too, but the server decides who owns one now. Another local row holding
    /// it is out of date (an account deleted on the server, then the name taken by someone else) or an account from
    /// before Phase 14: it keeps its data and gets a free name ("alice.12") and no email.
    /// </summary>
    private static async Task FreeLocalNamesAsync(AppDbContext db, string username, string? email, int keepUserId)
    {
        var others = await db.Users
            .Where(u => u.Id != keepUserId && (u.Username == username || (email != null && u.Email == email)))
            .ToListAsync();
        foreach (var other in others)
        {
            if (string.Equals(other.Username, username, StringComparison.OrdinalIgnoreCase))
            {
                var suffix = $".{other.Id}";
                other.Username = other.Username[..Math.Min(other.Username.Length, Credentials.MaxUsernameLength - suffix.Length)] + suffix;
            }
            if (email is not null && other.Email == email) other.Email = null;
        }
        if (others.Count > 0) await db.SaveChangesAsync();
    }

    /// <summary>The local row the login names (by email if it has an '@'), linked or not.</summary>
    private static Task<User?> FindLocalAsync(AppDbContext db, string login, bool linked)
    {
        var users = db.Users.AsNoTracking().Where(u => (u.ServerUserId != null) == linked);
        if (login.Contains('@'))
        {
            var email = Credentials.NormalizeEmail(login);
            return users.FirstOrDefaultAsync(u => u.Email == email);
        }
        return users.FirstOrDefaultAsync(u => u.Username == login);   // NOCASE
    }

    private static async Task<User?> FindUnlinkedAsync(AppDbContext db, string login, string password) =>
        await FindLocalAsync(db, login, linked: false) is { } u && PasswordHasher.Verify(password, u.PasswordHash) ? u : null;

    private static AccountResult? CheckNew(string username, string email, string password)
    {
        if (Credentials.CheckUsername(username) is { } nameError) return AccountResult.Fail(nameError, FormField.Username);
        if (Credentials.CheckEmail(email) is { } emailError) return AccountResult.Fail(emailError, FormField.Email);
        if (Credentials.CheckPassword(password) is { } passwordError) return AccountResult.Fail(passwordError, FormField.Password);
        return null;
    }

    /// <summary>A refusal or offline result as an account error, with the server's field mapped to the form's.</summary>
    private static AccountResult Failed(ApiResult r) => AccountResult.Fail(r.Error!, r.Field switch
    {
        ProblemFields.Username => FormField.Username,
        ProblemFields.Email => FormField.Email,
        ProblemFields.Password => FormField.Password,
        ProblemFields.NewPassword => FormField.NewPassword,
        ProblemFields.Proof => FormField.Proof,
        _ => null
    });

    private static string TokenHash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
