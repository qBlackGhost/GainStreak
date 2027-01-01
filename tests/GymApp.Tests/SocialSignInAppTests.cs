using System.Net;
using System.Text;
using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Contracts;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GymApp.Tests;

/// <summary>A head's provider sheet for tests: which providers it has, and what the next sheet returns.</summary>
public sealed class FakeSocialSignIn(params string[] available) : ISocialSignIn
{
    public List<SocialAskRequest> Asked { get; } = [];
    public SocialAskStatus NextStatus { get; set; } = SocialAskStatus.Ok;
    public string? Email { get; set; } = "alex@gmail.com";

    public bool IsAvailable(string provider) => available.Contains(provider);

    public Task<SocialAskResult> AskAsync(SocialAskRequest request, CancellationToken ct = default)
    {
        Asked.Add(request);
        return Task.FromResult(NextStatus switch
        {
            SocialAskStatus.Cancelled => SocialAskResult.Cancelled(),
            SocialAskStatus.Failed => SocialAskResult.Failed("The sheet broke."),
            _ => SocialAskResult.Ok(new SocialProof(request.Provider, Token(Email), request.Nonce,
                request.Provider == SocialProviders.Apple ? "apple-code" : null))
        });
    }

    /// <summary>An unsigned JWT-shaped token with an email claim (the app only ever peeks at it).</summary>
    public static string Token(string? email)
    {
        static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var payload = email is null ? "{\"sub\":\"123\"}" : $"{{\"sub\":\"123\",\"email\":\"{email}\"}}";
        return $"{B64("{\"alg\":\"RS256\"}")}.{B64(payload)}.sig";
    }
}

/// <summary>Sign in with Google and Apple (Phase 28), the app's side: the account service over a fake server, the flow
/// that decides which buttons show, and the screens after a first sign-in. Old password accounts behave as before.</summary>
[Collection(DataDirectoryCollection.Name)]
public sealed class SocialSignInAppTests : IDisposable
{
    private const string Pw = "correct horse 1";
    private static readonly MeResponse SocialAlex = new(7, "alex_lifts", "alex@gmail.com", null, EmailConfirmed: true,
        HasPassword: false, LinkedProviders: [SocialProviders.Google]);

    private readonly TestDb _db = new();
    private readonly FakeSocialServer _server = new();
    private readonly SessionService _session = new();
    private readonly AccountService _accounts;
    private int _nonces;

    public SocialSignInAppTests()
    {
        _accounts = new AccountService(_server.Api, _db, _server.Tokens, _session, "test phone");
        _server.On("GET v1/auth/social/config", HttpStatusCode.OK,
            new SocialConfigResponse([SocialProviders.Google, SocialProviders.Apple], "web-id", "ios-id"));
        _server.On("POST v1/auth/social/nonce", _ =>
            FakeSocialServer.Respond(HttpStatusCode.OK, new SocialNonceResponse($"nonce-{++_nonces}", DateTime.UtcNow.AddMinutes(5))));
    }

    public void Dispose() => _db.Dispose();

    private static SocialProof Proof(string provider = SocialProviders.Google, string? email = "alex@gmail.com") =>
        new(provider, FakeSocialSignIn.Token(email), "nonce-x", provider == SocialProviders.Apple ? "apple-code" : null);

    private void KnownSignIn(MeResponse me) =>
        _server.On("POST v1/auth/social", HttpStatusCode.OK, new AuthResponse("token-s", me));

    private async Task SignedInSocialAsync()
    {
        KnownSignIn(SocialAlex);
        Assert.Equal(SocialSignInKind.SignedIn, (await _accounts.SignInWithSocialAsync(Proof())).Kind);
    }

    // ===== Account service =====

    [Fact] public async Task Config_IsKept_AndNoneWhenTheServerIsOld()
    {
        var config = await _accounts.GetSocialConfigAsync();
        Assert.Equal(["google", "apple"], config!.Providers);
        await _accounts.GetSocialConfigAsync();
        Assert.Single(_server.Calls, c => c == "GET v1/auth/social/config");

        var old = new AccountService(new FakeSocialServer().Api, _db, _server.Tokens, _session);   // 404 everywhere
        Assert.Null(await old.GetSocialConfigAsync());
    }

    [Fact] public async Task KnownSignIn_OpensTheSession_WithAPasswordlessLocalRow()
    {
        KnownSignIn(SocialAlex);
        var outcome = await _accounts.SignInWithSocialAsync(Proof());

        Assert.Equal(SocialSignInKind.SignedIn, outcome.Kind);
        Assert.True(_session.IsLoggedIn);
        Assert.Equal("token-s", _server.Tokens.Get());
        Assert.False(_accounts.HasPassword);
        Assert.Equal(["google"], _accounts.LinkedProviders);
        await using var db = _db.CreateDbContext();
        var user = db.Users.Single();
        Assert.Equal((7, "alex_lifts", ""), (user.ServerUserId!.Value, user.Username, user.PasswordHash));
        var sent = _server.LastBody<SocialSignInRequest>("POST v1/auth/social")!;
        Assert.Equal(("google", "nonce-x", "test phone"), (sent.Provider, sent.Nonce, sent.DeviceName));
    }

    [Fact] public async Task KnownSignIn_ReusesTheLinkedRow()
    {
        await using (var db = _db.CreateDbContext())
        {
            db.Users.Add(new User { Username = "alex_lifts", Email = "alex@gmail.com", ServerUserId = 7 });
            await db.SaveChangesAsync();
        }
        await SignedInSocialAsync();
        await using var check = _db.CreateDbContext();
        Assert.Single(check.Users);
    }

    [Fact] public async Task NewSignIn_AsksForAUsername_AndCreatesNothing()
    {
        _server.On("POST v1/auth/social", HttpStatusCode.Accepted, new SocialSignUpOffer("ticket-1", "alex", "alex@gmail.com", false));
        var outcome = await _accounts.SignInWithSocialAsync(Proof());

        Assert.Equal(SocialSignInKind.NeedsUsername, outcome.Kind);
        Assert.Equal(("ticket-1", "alex"), (outcome.Offer!.Ticket, outcome.Offer.SuggestedUsername));
        Assert.False(_session.IsLoggedIn);
        await using var db = _db.CreateDbContext();
        Assert.Empty(db.Users);
    }

    [Fact] public async Task SameEmailAsAPasswordAccount_AsksToLink_WithTheTokensEmail()
    {
        _server.On("POST v1/auth/social", HttpStatusCode.Conflict,
            new { status = 409, detail = "That email has an account.", socialLinkRequired = true });
        var outcome = await _accounts.SignInWithSocialAsync(Proof());
        Assert.Equal((SocialSignInKind.LinkRequired, "alex@gmail.com", "google"), (outcome.Kind, outcome.Email, outcome.Provider));
        Assert.False(_session.IsLoggedIn);
    }

    [Fact] public async Task SignIn_Offline_Or_Refused_Fails()
    {
        _server.On("POST v1/auth/social", HttpStatusCode.Unauthorized, FakeSocialServer.Problem(401, "That sign-in didn't work. Try again."));
        var refused = await _accounts.SignInWithSocialAsync(Proof());
        Assert.Equal((SocialSignInKind.Failed, "That sign-in didn't work. Try again."), (refused.Kind, refused.Error));

        _server.Offline = true;
        Assert.Equal(SocialTexts.NeedsConnection, (await _accounts.SignInWithSocialAsync(Proof())).Error);
    }

    [Fact] public async Task CompleteSignUp_SignsInAsANewAccount()
    {
        _server.On("POST v1/auth/social/complete", HttpStatusCode.Created, new AuthResponse("token-n", SocialAlex));
        Assert.Equal(FormField.Username, (await _accounts.CompleteSocialSignUpAsync("ticket-1", "a")).Field);   // checked here first

        var r = await _accounts.CompleteSocialSignUpAsync("ticket-1", " alex_lifts ");
        Assert.True(r.Success);
        Assert.True(_session.IsNewAccount);
        Assert.True(_accounts.EmailConfirmed);
        var sent = _server.LastBody<SocialCompleteRequest>("POST v1/auth/social/complete")!;
        Assert.Equal(("ticket-1", "alex_lifts", (string?)null), (sent.Ticket, sent.Username, sent.Email));
    }

    [Fact] public async Task CompleteSignUp_TakenName_GoesUnderTheUsername()
    {
        _server.On("POST v1/auth/social/complete", HttpStatusCode.Conflict, FakeSocialServer.Problem(409, "That username is taken.", "username"));
        var r = await _accounts.CompleteSocialSignUpAsync("ticket-1", "alex");
        Assert.Equal((false, FormField.Username), (r.Success, r.Field));
    }

    [Fact] public async Task PasswordlessChanges_SendTheProof_AndNoPassword()
    {
        await SignedInSocialAsync();
        _server.On("PUT v1/me/email", HttpStatusCode.NoContent);
        _server.On("PUT v1/me/username", HttpStatusCode.OK, SocialAlex with { Username = "alex2" });
        _server.On("DELETE v1/me", HttpStatusCode.NoContent);

        Assert.True((await _accounts.ChangeEmailAsync("new@example.com", Proof())).Success);
        var email = _server.LastBody<ChangeEmailRequest>("PUT v1/me/email")!;
        Assert.Equal(("", "nonce-x"), (email.CurrentPassword, email.Proof!.Nonce));

        Assert.True((await _accounts.ChangeUsernameAsync("alex2", Proof())).Success);
        Assert.NotNull(_server.LastBody<ChangeUsernameRequest>("PUT v1/me/username")!.Proof);

        Assert.True((await _accounts.DeleteAccountAsync(Proof(SocialProviders.Apple))).Success);
        var delete = _server.LastBody<DeleteAccountRequest>("DELETE v1/me")!;
        Assert.Equal(("", "apple-code"), (delete.Password, delete.Proof!.AuthorizationCode));
        Assert.False(_session.IsLoggedIn);
    }

    [Fact] public async Task AddAPassword_SetsIt_AndSignsInOfflineWithIt()
    {
        await SignedInSocialAsync();
        _server.On("PUT v1/me/password", HttpStatusCode.NoContent);
        Assert.Equal(FormField.NewPassword, (await _accounts.SetPasswordAsync("short", Proof())).Field);

        Assert.True((await _accounts.SetPasswordAsync(Pw, Proof())).Success);
        Assert.True(_accounts.HasPassword);
        var sent = _server.LastBody<ChangePasswordRequest>("PUT v1/me/password")!;
        Assert.Equal(("", Pw, "google"), (sent.CurrentPassword, sent.NewPassword, sent.Proof!.Provider));
        await using var db = _db.CreateDbContext();
        Assert.True(PasswordHasher.Verify(Pw, db.Users.Single().PasswordHash));
    }

    [Fact] public async Task LinkAndUnlink_UpdateTheLinkedProviders()
    {
        await SignedInSocialAsync();
        _server.On("POST v1/me/identities", HttpStatusCode.OK, SocialAlex with { LinkedProviders = ["google", "apple"] });
        Assert.True((await _accounts.LinkSocialAsync(Proof(SocialProviders.Apple), null, Proof())).Success);
        Assert.Equal(["google", "apple"], _accounts.LinkedProviders);
        var link = _server.LastBody<LinkIdentityRequest>("POST v1/me/identities")!;
        Assert.Equal(("apple", (string?)null, "google"), (link.Provider, link.CurrentPassword, link.CurrentProof!.Provider));

        _server.On("DELETE v1/me/identities/google", HttpStatusCode.OK, SocialAlex with { LinkedProviders = ["apple"] });
        Assert.True((await _accounts.UnlinkSocialAsync("google", null, Proof(SocialProviders.Apple))).Success);
        Assert.Equal(["apple"], _accounts.LinkedProviders);

        _server.On("DELETE v1/me/identities/apple", HttpStatusCode.Conflict, FakeSocialServer.Problem(409, "Add a password or link another sign-in first, so you can still sign in."));
        var last = await _accounts.UnlinkSocialAsync("apple", null, Proof(SocialProviders.Apple));
        Assert.False(last.Success);
        Assert.StartsWith("Add a password", last.Error);
    }

    [Fact] public async Task PasswordAccounts_FromAnOlderServer_KeepThePasswordForms()
    {
        var alice = new MeResponse(41, "alice", "alice@example.com", null);
        _server.Accepts(alice);
        _server.On("PUT v1/me/email", HttpStatusCode.NoContent);
        Assert.True((await _accounts.SignInAsync("alice", Pw)).Success);

        Assert.Null(_accounts.HasPassword);   // unknown: the forms ask for the password, as before
        Assert.Empty(_accounts.LinkedProviders);
        Assert.True((await _accounts.ChangeEmailAsync("a2@example.com", Pw)).Success);
        var sent = _server.LastBody<ChangeEmailRequest>("PUT v1/me/email")!;
        Assert.Equal((Pw, (SocialProof?)null), (sent.CurrentPassword, sent.Proof));
        Assert.DoesNotContain(_server.Calls, c => c.Contains("social"));
    }

    [Fact] public async Task LogOut_ForgetsTheSocialDetails()
    {
        await SignedInSocialAsync();
        _server.On("POST v1/auth/logout", HttpStatusCode.NoContent);
        await _accounts.LogOutAsync();
        Assert.Null(_accounts.HasPassword);
        Assert.Empty(_accounts.LinkedProviders);
    }

    [Fact] public async Task LocalAccounts_HaveNoSocialSignIn()
    {
        IAccountService local = new LocalAccountService(new AuthService(_db), new RememberMeService(_db, _session), _session, _db);
        Assert.Null(await local.GetSocialConfigAsync());
        Assert.Equal(SocialTexts.Unsupported, (await local.SignInWithSocialAsync(Proof())).Error);
        Assert.False((await local.DeleteAccountAsync(Proof())).Success);
    }

    [Fact] public void TokenPeek_ReadsTheEmail_OrNothing()
    {
        Assert.Equal("alex@gmail.com", SocialTokenPeek.Email(FakeSocialSignIn.Token("alex@gmail.com")));
        Assert.Null(SocialTokenPeek.Email(FakeSocialSignIn.Token(null)));
        Assert.Null(SocialTokenPeek.Email("not a token"));
        Assert.Null(SocialTokenPeek.Email("a.%%%.b"));
    }

    // ===== Which buttons show, and one sheet =====

    [Fact] public async Task Providers_FollowTheHead_AndTheServer()
    {
        Assert.Empty(await new SocialSignInFlow(_accounts, NoSocialSignIn.Instance).ProvidersAsync());
        Assert.DoesNotContain("GET v1/auth/social/config", _server.Calls);   // the desktop doesn't even ask

        var android = new SocialSignInFlow(_accounts, new FakeSocialSignIn(SocialProviders.Google));
        Assert.Equal(["google"], await android.ProvidersAsync());
        var iphone = new SocialSignInFlow(_accounts, new FakeSocialSignIn(SocialProviders.Apple, SocialProviders.Google));
        Assert.Equal(["apple", "google"], await iphone.ProvidersAsync());
    }

    [Fact] public async Task Iphone_ShowsNoGoogle_WhenTheServerHasNoApple()
    {
        _server.On("GET v1/auth/social/config", HttpStatusCode.OK, new SocialConfigResponse([SocialProviders.Google], "web-id", null));
        var iphone = new SocialSignInFlow(_accounts, new FakeSocialSignIn(SocialProviders.Apple, SocialProviders.Google));
        Assert.Empty(await iphone.ProvidersAsync());
    }

    [Fact] public async Task Offline_ShowsNoButtons()
    {
        _server.Offline = true;
        Assert.Empty(await new SocialSignInFlow(_accounts, new FakeSocialSignIn(SocialProviders.Google)).ProvidersAsync());
    }

    [Fact] public async Task Ask_UsesAFreshNonce_AndTheServersClientIds()
    {
        var sheet = new FakeSocialSignIn(SocialProviders.Google);
        var flow = new SocialSignInFlow(_accounts, sheet);
        var first = await flow.AskAsync(SocialProviders.Google);
        var second = await flow.AskAsync(SocialProviders.Google);

        Assert.Equal(("nonce-1", "nonce-2"), (first.Proof!.Nonce, second.Proof!.Nonce));
        Assert.Equal(new SocialAskRequest("google", "nonce-1", "web-id", "ios-id"), sheet.Asked[0]);
        Assert.Equal(SocialAskStatus.Failed, (await flow.AskAsync(SocialProviders.Apple)).Status);   // not on this head
    }

    [Fact] public void ConfirmProvider_IsALinkedOneThisHeadCanShow()
    {
        var android = new SocialSignInFlow(_accounts, new FakeSocialSignIn(SocialProviders.Google));
        Assert.Equal("google", android.ConfirmProvider(["apple", "google"]));
        Assert.Null(android.ConfirmProvider(["apple"]));
        var iphone = new SocialSignInFlow(_accounts, new FakeSocialSignIn(SocialProviders.Apple, SocialProviders.Google));
        Assert.Equal("apple", iphone.ConfirmProvider(["google", "apple"]));
    }

    // ===== Screens =====

    private sealed class App : IAsyncDisposable
    {
        private readonly TempDataDirectory _data = new();
        public readonly FakeSocialServer Server = new();
        public readonly FakeSocialSignIn Sheet;
        public readonly ServiceProvider Sp;

        public App(params string[] providers)
        {
            Sheet = new FakeSocialSignIn(providers);
            var sc = AppServices.Create(localSocial: false, new FakePlatform { SocialSignIn = Sheet });
            sc.AddSingleton(Server.Api);
            sc.AddSingleton<Client.ITokenStore>(Server.Tokens);
            Sp = sc.BuildServiceProvider();
            using (var db = Sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext()) db.Database.Migrate();
            var nonces = 0;
            Server.On("GET v1/auth/social/config", HttpStatusCode.OK, new SocialConfigResponse([SocialProviders.Google, SocialProviders.Apple], "web-id", "ios-id"));
            Server.On("POST v1/auth/social/nonce", _ =>
                FakeSocialServer.Respond(HttpStatusCode.OK, new SocialNonceResponse($"nonce-{++nonces}", DateTime.UtcNow.AddMinutes(5))));
        }

        public MainViewModel Shell => Sp.GetRequiredService<MainViewModel>();
        public T Get<T>() where T : notnull => Sp.GetRequiredService<T>();

        public async ValueTask DisposeAsync()
        {
            await Sp.DisposeAsync();
            _data.Dispose();
        }
    }

    [Fact] public async Task LoginButtons_FollowTheHead()
    {
        await using var android = new App(SocialProviders.Google);
        var login = android.Get<LoginViewModel>();
        await login.Social.LoadAsync();
        Assert.Equal((false, true, true), (login.Social.ShowApple, login.Social.ShowGoogle, login.Social.IsVisible));

        await using var desktop = new App();
        var register = desktop.Get<RegisterViewModel>();
        await register.Social.LoadAsync();
        Assert.False(register.Social.IsVisible);
    }

    [Fact] public async Task FirstSignIn_ChoosesAUsername_ThenOpensAsANewAccount()
    {
        await using var app = new App(SocialProviders.Google);
        var shell = app.Shell;
        app.Server.On("POST v1/auth/social", HttpStatusCode.Accepted, new SocialSignUpOffer("ticket-1", "alex", "alex@gmail.com", false));
        var login = Assert.IsType<LoginViewModel>(shell.Current);

        await login.Social.ContinueCommand.ExecuteAsync(SocialProviders.Google);
        var choose = Assert.IsType<ChooseUsernameViewModel>(shell.Current);
        Assert.Equal("alex", choose.Username);
        Assert.Contains("alex@gmail.com", choose.SignedInAs);
        Assert.False(choose.NeedsEmail);

        await choose.CreateCommand.ExecuteAsync(null);   // the terms first
        Assert.NotNull(choose.TermsError);
        Assert.DoesNotContain("POST v1/auth/social/complete", app.Server.Calls);

        app.Server.On("POST v1/auth/social/complete", HttpStatusCode.Created, new AuthResponse("token-n", SocialAlex));
        choose.AgreedToTerms = true;
        await choose.CreateCommand.ExecuteAsync(null);
        Assert.True(app.Get<SessionService>().IsLoggedIn);
        Assert.IsType<ProfileSetupViewModel>(shell.Current);   // the email is confirmed by the provider: no code step
    }

    [Fact] public async Task CancelledSheet_StaysOnLogin_Quietly()
    {
        await using var app = new App(SocialProviders.Google);
        app.Sheet.NextStatus = SocialAskStatus.Cancelled;
        var login = Assert.IsType<LoginViewModel>(app.Shell.Current);
        await login.Social.ContinueCommand.ExecuteAsync(SocialProviders.Google);
        Assert.Same(login, app.Shell.Current);
        Assert.Null(login.Error);
        Assert.DoesNotContain("POST v1/auth/social", app.Server.Calls);

        app.Sheet.NextStatus = SocialAskStatus.Failed;
        await login.Social.ContinueCommand.ExecuteAsync(SocialProviders.Google);
        Assert.Equal("The sheet broke.", login.Error);
    }

    [Fact] public async Task SameEmail_LogsInWithThePassword_ThenLinks()
    {
        await using var app = new App(SocialProviders.Google);
        var shell = app.Shell;
        app.Server.On("POST v1/auth/social", HttpStatusCode.Conflict, new { status = 409, detail = "Linked?", socialLinkRequired = true });
        var login = Assert.IsType<LoginViewModel>(shell.Current);
        await login.Social.ContinueCommand.ExecuteAsync(SocialProviders.Google);

        var link = Assert.IsType<LinkExistingAccountViewModel>(shell.Current);
        Assert.False(link.AsksLogin);
        Assert.Equal("Log in and link Google", link.LinkLabel);
        Assert.StartsWith("alex@gmail.com already belongs", link.Intro);

        app.Server.RefusesLogin();
        link.Password = "wrong";
        await link.LinkCommand.ExecuteAsync(null);
        Assert.Equal(AccountService.WrongLogin, link.Error);

        var alex = new MeResponse(9, "alex", "alex@gmail.com", null, EmailConfirmed: true, HasPassword: true, LinkedProviders: []);
        app.Server.Accepts(alex);
        app.Server.On("POST v1/me/identities", HttpStatusCode.OK, alex with { LinkedProviders = ["google"] });
        link.Password = Pw;
        await link.LinkCommand.ExecuteAsync(null);

        Assert.True(app.Get<SessionService>().IsLoggedIn);
        var sent = app.Server.LastBody<LinkIdentityRequest>("POST v1/me/identities")!;
        // One fresh sheet after the 409 (the first proof was used up), kept for the second password try
        Assert.Equal(("google", "nonce-2", Pw), (sent.Provider, sent.Nonce, sent.CurrentPassword));
        Assert.Equal(2, app.Sheet.Asked.Count);
        Assert.Equal(["google"], app.Get<IAccountService>().LinkedProviders);
    }

    [Fact] public async Task UsernameSheet_ConfirmsWithTheProvider_ForAPasswordlessAccount()
    {
        await SignedInSocialAsync();
        _server.On("PUT v1/me/username", HttpStatusCode.OK, SocialAlex with { Username = "alex_new" });
        var flow = new SocialSignInFlow(_accounts, new FakeSocialSignIn(SocialProviders.Google));
        string? renamed = null;
        var sheet = new ChangeUsernameSheetViewModel(_accounts, "alex_lifts", () => { }, n => renamed = n,
            new ProviderConfirmation("Confirm with Google", async show =>
            {
                var asked = await flow.AskAsync(SocialProviders.Google);
                return asked.Proof;
            }));

        Assert.False(sheet.AsksPassword);
        Assert.Equal("Confirm with Google", sheet.ChangeLabel);
        sheet.NewUsername = "alex_new";
        Assert.True(sheet.CanChange);   // no password to type
        await sheet.ChangeCommand.ExecuteAsync(null);
        Assert.Equal("alex_new", renamed);
        Assert.Equal("google", _server.LastBody<ChangeUsernameRequest>("PUT v1/me/username")!.Proof!.Provider);
    }

    // ===== Profile =====

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    [Fact] public async Task Profile_PasswordlessAccount_ConfirmsWithGoogle_AndCanAddAPassword()
    {
        await using var app = new App(SocialProviders.Google);
        app.Server.On("POST v1/auth/social", HttpStatusCode.OK, new AuthResponse("token-s", SocialAlex));
        app.Server.On("GET v1/me", HttpStatusCode.OK, SocialAlex);
        await Assert.IsType<LoginViewModel>(app.Shell.Current).Social.ContinueCommand.ExecuteAsync(SocialProviders.Google);
        Assert.True(app.Get<SessionService>().IsLoggedIn);

        var profile = app.Get<ProfileViewModel>();
        await Until(() => profile.ShowGoogleRow);
        Assert.False(profile.AccountHasPassword);
        Assert.Equal((true, true, false), (profile.ShowGoogleRow, profile.GoogleLinked, profile.ShowAppleRow));   // Android: no Apple
        Assert.Equal(("Confirm with Google", "Delete with Google", "Add a password", "Google"),
            (profile.SaveEmailLabel, profile.DeleteButtonLabel, profile.PasswordButtonLabel, profile.SignInSummary));

        app.Server.On("PUT v1/me/password", HttpStatusCode.NoContent);
        profile.ChangePasswordCommand.Execute(null);
        profile.NewPassword = profile.ConfirmNewPassword = Pw;
        await profile.SavePasswordCommand.ExecuteAsync(null);
        Assert.Null(profile.NewPasswordError);
        Assert.True(profile.AccountHasPassword);
        Assert.Equal("Password added. You can sign in with it on any phone.", profile.Info);
        Assert.NotNull(app.Server.LastBody<ChangePasswordRequest>("PUT v1/me/password")!.Proof);
    }

    [Fact] public async Task Profile_AppleOnlyOnAndroid_OffersNoConfirmation()
    {
        await using var app = new App(SocialProviders.Google);   // Android's sheet: Google only
        var both = SocialAlex with { LinkedProviders = ["apple", "google"] };
        var appleOnly = SocialAlex with { LinkedProviders = ["apple"] };
        app.Server.On("POST v1/auth/social", HttpStatusCode.OK, new AuthResponse("token-s", both));
        app.Server.On("GET v1/me", HttpStatusCode.OK, both);
        await Assert.IsType<LoginViewModel>(app.Shell.Current).Social.ContinueCommand.ExecuteAsync(SocialProviders.Google);

        // Reached on the phone itself: unlinking Google leaves the session signed in and the account Apple-only
        var profile = app.Get<ProfileViewModel>();
        await Until(() => profile.GoogleLinked && profile.AppleLinked);
        app.Server.On("DELETE v1/me/identities/google", HttpStatusCode.OK, appleOnly);
        profile.ToggleProviderCommand.Execute(SocialProviders.Google);
        await profile.ConfirmSignInActionCommand.ExecuteAsync(null);
        Assert.Null(profile.SignInError);
        Assert.False(profile.GoogleLinked);

        // This phone can't confirm, so nothing that needs it is offered
        Assert.False(profile.CanConfirm);
        Assert.Equal((false, false, ""), (profile.CanToggleGoogle, profile.CanToggleApple, profile.PasswordFormNote));

        // The forms hide their buttons; the commands still refuse without opening a sheet or sending anything
        var sheets = app.Sheet.Asked.Count;
        var calls = app.Server.Calls.Count;
        await profile.DeleteAccountCommand.ExecuteAsync(null);
        Assert.Equal(ProfileViewModel.NoConfirmProviderMessage, profile.DeleteError);
        Assert.Equal((sheets, calls), (app.Sheet.Asked.Count, app.Server.Calls.Count));
    }

    [Fact] public async Task UsernameSheet_SaysItCantConfirm_AndKeepsChangeOff()
    {
        await SignedInSocialAsync();
        var sheet = new ChangeUsernameSheetViewModel(_accounts, "alex_lifts", () => { }, _ => { },
            new ProviderConfirmation("Confirm with Google", _ => Task.FromResult<SocialProof?>(null), Available: false));
        sheet.NewUsername = "alex_new";
        Assert.Equal((true, false, "Change"), (sheet.CannotConfirm, sheet.CanChange, sheet.ChangeLabel));
    }

    [Fact] public async Task Profile_PasswordAccount_LinksGoogle_WithThePassword()
    {
        await using var app = new App(SocialProviders.Google);
        var alice = new MeResponse(41, "alice", "alice@example.com", null, EmailConfirmed: true, HasPassword: true, LinkedProviders: []);
        app.Server.Accepts(alice);
        Assert.True((await app.Get<IAccountService>().SignInAsync("alice", Pw)).Success);

        var profile = app.Get<ProfileViewModel>();
        await Until(() => profile.ShowGoogleRow);
        Assert.Equal((true, false, "Link", "Delete everything"),
            (profile.AccountHasPassword, profile.GoogleLinked, profile.GoogleActionLabel, profile.DeleteButtonLabel));

        app.Server.On("POST v1/me/identities", HttpStatusCode.OK, alice with { LinkedProviders = ["google"] });
        profile.ToggleProviderCommand.Execute(SocialProviders.Google);
        Assert.True(profile.IsConfirmingSignIn);
        await profile.ConfirmSignInActionCommand.ExecuteAsync(null);
        Assert.Equal("Enter your password.", profile.SignInError);

        profile.SignInPassword = Pw;
        await profile.ConfirmSignInActionCommand.ExecuteAsync(null);
        Assert.Null(profile.SignInError);
        Assert.True(profile.GoogleLinked);
        Assert.False(profile.IsConfirmingSignIn);
        Assert.Equal(Pw, app.Server.LastBody<LinkIdentityRequest>("POST v1/me/identities")!.CurrentPassword);
    }

    [Theory]
    [InlineData(false, "Enter your password to unlink Google. You'll need it to sign in.")]
    [InlineData(true, "Enter your password to unlink Google.")]
    public async Task Profile_Unlink_SaysYoullNeedThePassword_OnlyWhenNoOtherSignInStaysLinked(bool appleToo, string expected)
    {
        await using var app = new App(SocialProviders.Google);
        app.Server.Accepts(new MeResponse(41, "alice", "alice@example.com", null, EmailConfirmed: true, HasPassword: true,
            LinkedProviders: appleToo ? ["apple", "google"] : ["google"]));
        Assert.True((await app.Get<IAccountService>().SignInAsync("alice", Pw)).Success);

        var profile = app.Get<ProfileViewModel>();
        await Until(() => profile.ShowGoogleRow);
        profile.ToggleProviderCommand.Execute(SocialProviders.Google);
        Assert.Equal(expected, profile.SignInActionText);
    }

    [Theory]
    [InlineData(true, "", "Password", "Set", "Change")]
    [InlineData(true, "apple", "Apple, Password", "Set", "Change")]
    [InlineData(true, "google", "Google, Password", "Set", "Change")]
    [InlineData(true, "google,apple", "3 ways", "Set", "Change")]
    [InlineData(false, "apple", "Apple", "Not set", "Add a password")]
    [InlineData(false, "google", "Google", "Not set", "Add a password")]
    [InlineData(false, "google,apple", "Apple, Google", "Not set", "Add a password")]
    public async Task Profile_SignInRow_SaysEveryWay_AndTheAccountPageSaysWhetherThePasswordIsSet(
        bool password, string linked, string summary, string passwordText, string button)
    {
        await using var app = new App(SocialProviders.Google);
        app.Server.Accepts(new MeResponse(41, "alice", "alice@example.com", null, EmailConfirmed: true, HasPassword: password,
            LinkedProviders: linked.Split(',', StringSplitOptions.RemoveEmptyEntries)));
        Assert.True((await app.Get<IAccountService>().SignInAsync("alice", Pw)).Success);

        var profile = app.Get<ProfileViewModel>();
        await Until(() => profile.ShowGoogleRow);
        Assert.Equal((summary, passwordText, button), (profile.SignInSummary, profile.PasswordRowText, profile.PasswordButtonLabel));
    }

    [Fact] public async Task Profile_OnTheDesktop_ShowsNoSignInRows_AndKeepsThePasswordForms()
    {
        await using var app = new App();
        app.Server.Accepts(new MeResponse(41, "alice", "alice@example.com", null));
        Assert.True((await app.Get<IAccountService>().SignInAsync("alice", Pw)).Success);

        var profile = app.Get<ProfileViewModel>();
        await Task.Delay(50);
        Assert.Equal((false, false), (profile.ShowGoogleRow, profile.ShowAppleRow));
        Assert.Equal(("Password", "Set"), (profile.SignInSummary, profile.PasswordRowText));   // the row stays without Apple and Google
        Assert.True(profile.AccountHasPassword);
        Assert.Equal(("Save email", "Save password", "Change"), (profile.SaveEmailLabel, profile.SavePasswordLabel, profile.PasswordButtonLabel));
        Assert.DoesNotContain(app.Server.Calls, c => c.Contains("social"));
    }
}
