using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GymApp.Client;
using GymApp.Contracts;
using GymApp.Server.SignIn;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GymApp.Server.Tests;

/// <summary>Fake provider keys and tokens (Phase 28): nothing here talks to Google or Apple.</summary>
public sealed class FakeProviders : IJwksSource, IAppleRevoker
{
    public const string GoogleWeb = "web-client.apps.googleusercontent.com";
    public const string GoogleIos = "ios-client.apps.googleusercontent.com";
    public const string AppleClient = "com.gainstreak.app";
    public const string Kid = "test-key-1";

    public static IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Google:ClientIds"] = $"{GoogleWeb};{GoogleIos}",
        ["Apple:ClientId"] = AppleClient,
    };

    private readonly RsaSecurityKey _key = new(RSA.Create(2048)) { KeyId = Kid };

    public List<string> Revoked { get; } = [];
    public int Refreshes { get; private set; }

    public Task<IReadOnlyList<SecurityKey>> GetKeysAsync(string provider, bool refresh, CancellationToken ct = default)
    {
        if (refresh) Refreshes++;
        return Task.FromResult<IReadOnlyList<SecurityKey>>([_key]);
    }

    public Task<bool> RevokeAsync(string authorizationCode, CancellationToken ct = default)
    {
        Revoked.Add(authorizationCode);
        return Task.FromResult(true);
    }

    /// <summary>A token as the provider would sign it. <paramref name="nonce"/> is the raw server nonce (Apple's
    /// carries its SHA-256, as the app sends it); <paramref name="edit"/> changes any claim (null removes it).</summary>
    public string Token(string provider, string subject, string? nonce, string? email = null, bool emailVerified = true,
        TimeProvider? clock = null, Action<Dictionary<string, object?>>? edit = null, SecurityKey? signWith = null, string? alg = null)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow().ToUnixTimeSeconds();
        var apple = provider == SocialProviders.Apple;
        var claims = new Dictionary<string, object?>
        {
            ["iss"] = apple ? "https://appleid.apple.com" : "https://accounts.google.com",
            ["aud"] = apple ? AppleClient : GoogleWeb,
            ["sub"] = subject,
            ["iat"] = now,
            ["exp"] = now + 600,
            ["nonce"] = nonce is null ? null : apple ? SocialTokenVerifier.Sha256Hex(nonce) : nonce,
        };
        if (email is not null)
        {
            claims["email"] = email;
            claims["email_verified"] = apple ? (emailVerified ? "true" : "false") : emailVerified;
        }
        edit?.Invoke(claims);
        var payload = JsonSerializer.Serialize(claims.Where(c => c.Value is not null).ToDictionary(c => c.Key, c => c.Value));
        if (alg == "none")
        {
            static string B64(string s) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(s));
            return $"{B64($$"""{"alg":"none","kid":"{{Kid}}","typ":"JWT"}""")}.{B64(payload)}.";
        }
        var key = signWith ?? _key;
        var algorithm = alg ?? SecurityAlgorithms.RsaSha256;
        return new JsonWebTokenHandler().CreateToken(payload, new SigningCredentials(key, algorithm));
    }
}

/// <summary>Sign in with Google and Apple against the real server, with fake provider keys.</summary>
public class SocialSignInTests(PostgresFixture postgres) : ServerTest(postgres)
{
    private readonly FakeProviders _providers = new();

    protected override IReadOnlyDictionary<string, string?> Settings => FakeProviders.Settings;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IJwksSource>(_providers);
        services.AddSingleton<IAppleRevoker>(_providers);
    }

    private async Task<string> NonceAsync(SocialApiClient? api = null)
    {
        var r = await (api ?? Api()).GetSocialNonceAsync();
        Assert.True(r.IsOk, r.Error);
        return r.Value!.Nonce;
    }

    /// <summary>A fresh proof for that identity (a new nonce each time, as the app does).</summary>
    private async Task<SocialProof> ProofAsync(string provider, string subject, string? email = null, string? code = null)
    {
        var nonce = await NonceAsync();
        return new SocialProof(provider, _providers.Token(provider, subject, nonce, email, clock: Clock), nonce, code);
    }

    private async Task<ApiResult<SocialSignInResult>> SignInAsync(SocialApiClient api, string provider, string subject, string? email = null)
    {
        var p = await ProofAsync(provider, subject, email);
        return await api.SocialSignInAsync(new SocialSignInRequest(p.Provider, p.IdToken, p.Nonce, "phone"));
    }

    /// <summary>Signs up a social-only account and returns the client signed in as it.</summary>
    private async Task<(SocialApiClient Api, MeResponse Me)> SocialAccountAsync(string username, string provider = SocialProviders.Google,
        string subject = "g-1", string? email = null)
    {
        var tokens = new MemoryTokenStore();
        var api = Api(tokens);
        var offer = await SignInAsync(api, provider, subject, email ?? $"{username}@gmail.com");
        Assert.True(offer.IsOk, offer.Error);
        Assert.NotNull(offer.Value!.SignUp);
        var done = await api.CompleteSocialSignUpAsync(new SocialCompleteRequest(offer.Value.SignUp!.Ticket, username, "phone"));
        Assert.True(done.IsOk, done.Error);
        Assert.Equal(201, done.Status);
        tokens.Set(done.Value!.Token);
        return (api, done.Value.User);
    }

    private async Task<(SocialApiClient Api, MeResponse Me)> PasswordAccountAsync(string username)
    {
        var tokens = new MemoryTokenStore();
        var api = Api(tokens);
        var r = await api.RegisterAsync(new RegisterRequest(username, $"{username}@example.com", DefaultPassword, "phone"));
        Assert.True(r.IsOk, r.Error);
        tokens.Set(r.Value!.Token);
        return (api, r.Value.User);
    }

    // --- Config and nonce ---

    [Fact] public async Task Config_ListsBothProviders_AndTheGoogleClientIds()
    {
        var r = await Api().GetSocialConfigAsync();
        Assert.True(r.IsOk, r.Error);
        Assert.Equal([SocialProviders.Apple, SocialProviders.Google], r.Value!.Providers);
        Assert.Equal(FakeProviders.GoogleWeb, r.Value.GoogleWebClientId);
        Assert.Equal(FakeProviders.GoogleIos, r.Value.GoogleIosClientId);
    }

    // --- Token checks ---

    public static TheoryData<string> BadTokens =>
    [
        "bad signature", "wrong issuer", "wrong audience", "expired", "issued in the future", "no nonce", "wrong nonce",
        "alg none", "HS256", "unknown kid", "no subject", "provider mismatch", "not a jwt"
    ];

    [Theory, MemberData(nameof(BadTokens))]
    public async Task BadTokens_AreRefused_AndAGoodOneWorks(string kind)
    {
        var api = Api();
        var nonce = await NonceAsync(api);
        var now = Clock.GetUtcNow().ToUnixTimeSeconds();
        var g = SocialProviders.Google;
        string Make(Action<Dictionary<string, object?>>? edit = null, SecurityKey? key = null, string? alg = null) =>
            _providers.Token(g, "g-1", nonce, "alice@gmail.com", clock: Clock, edit: edit, signWith: key, alg: alg);
        var provider = g;
        var token = kind switch
        {
            "bad signature" => Make(key: new RsaSecurityKey(RSA.Create(2048)) { KeyId = FakeProviders.Kid }),
            "wrong issuer" => Make(c => c["iss"] = "https://accounts.evil.com"),
            "wrong audience" => Make(c => c["aud"] = "someone-else.apps.googleusercontent.com"),
            "expired" => Make(c => c["exp"] = now - 120),
            "issued in the future" => Make(c => c["iat"] = now + 600),
            "no nonce" => Make(c => c["nonce"] = null),
            "wrong nonce" => Make(c => c["nonce"] = "something else"),
            "alg none" => Make(alg: "none"),
            "HS256" => Make(key: new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)) { KeyId = FakeProviders.Kid },
                alg: SecurityAlgorithms.HmacSha256),
            "unknown kid" => Make(key: new RsaSecurityKey(RSA.Create(2048)) { KeyId = "other-kid" }),
            "no subject" => Make(c => c["sub"] = null),
            "provider mismatch" => Make(),
            _ => "not.a.jwt"
        };
        if (kind == "provider mismatch") provider = SocialProviders.Apple;   // a Google token sent as Apple

        var refused = await api.SocialSignInAsync(new SocialSignInRequest(provider, token, nonce, "phone"));
        Assert.Equal(401, refused.Status);
        if (kind == "unknown kid") Assert.True(_providers.Refreshes > 0);   // tried a fresh key set first

        // The control: a good token with a nonce that hasn't been used
        Assert.True((await SignInAsync(api, g, "g-1", "alice@gmail.com")).IsOk);
    }

    [Fact] public async Task Nonce_IsSingleUse_MustBeIssued_AndExpires()
    {
        var api = Api();
        var nonce = await NonceAsync(api);
        var token = _providers.Token(SocialProviders.Google, "g-1", nonce, clock: Clock);
        var request = new SocialSignInRequest(SocialProviders.Google, token, nonce, "phone");
        Assert.Equal(202, (await api.SocialSignInAsync(request)).Status);
        Assert.Equal(401, (await api.SocialSignInAsync(request)).Status);   // replayed

        var madeUp = "made-up-nonce";
        var unissued = _providers.Token(SocialProviders.Google, "g-1", madeUp, clock: Clock);
        Assert.Equal(401, (await api.SocialSignInAsync(new SocialSignInRequest(SocialProviders.Google, unissued, madeUp, "phone"))).Status);

        var old = await NonceAsync(api);
        Clock.Fixed = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(6);
        var late = _providers.Token(SocialProviders.Google, "g-1", old, clock: Clock);
        Assert.Equal(401, (await api.SocialSignInAsync(new SocialSignInRequest(SocialProviders.Google, late, old, "phone"))).Status);

        // The sweep removes what nobody came back for
        await using var db = Db();
        Assert.True(await SocialChallengeSweep.RunAsync(db, Clock) >= 1);
        Assert.Equal(0, await db.SocialChallenges.CountAsync(c => c.ExpiresAt <= Clock.GetUtcNow().UtcDateTime));
    }

    [Fact] public async Task AppleNonce_IsTheSha256OfTheRawOne()
    {
        var api = Api();
        var nonce = await NonceAsync(api);
        // Apple's token carrying the raw nonce instead of its hash is refused
        var raw = _providers.Token(SocialProviders.Apple, "a-1", nonce, clock: Clock, edit: c => c["nonce"] = nonce);
        Assert.Equal(401, (await api.SocialSignInAsync(new SocialSignInRequest(SocialProviders.Apple, raw, nonce, "phone"))).Status);
        Assert.Equal(202, (await SignInAsync(api, SocialProviders.Apple, "a-1")).Status);
    }

    [Fact] public async Task UnverifiedEmail_IsNotUsed_AndTheUsernameStepAsksForOne()
    {
        var api = Api();
        var nonce = await NonceAsync(api);
        var token = _providers.Token(SocialProviders.Google, "g-1", nonce, "alice@gmail.com", emailVerified: false, clock: Clock);
        var offer = (await api.SocialSignInAsync(new SocialSignInRequest(SocialProviders.Google, token, nonce, "phone"))).Value!.SignUp!;
        Assert.Null(offer.Email);
        Assert.Null(offer.SuggestedUsername);

        var noEmail = await api.CompleteSocialSignUpAsync(new SocialCompleteRequest(offer.Ticket, "alice", "phone"));
        Assert.Equal(ProblemFields.Email, noEmail.Field);
        var done = await api.CompleteSocialSignUpAsync(new SocialCompleteRequest(offer.Ticket, "alice", "phone", "Alice@Example.com"));
        Assert.True(done.IsOk, done.Error);
        Assert.Equal("alice@example.com", done.Value!.User.Email);
        Assert.False(done.Value.User.EmailConfirmed);
    }

    // --- New accounts ---

    [Fact] public async Task NewAccount_ViaTicket_ThenSignsInAgain_AndHasNoPassword()
    {
        var api = Api();
        var offer = (await SignInAsync(api, SocialProviders.Google, "g-1", "Alice.Lifts@gmail.com")).Value!.SignUp!;
        Assert.Equal("alice.lifts@gmail.com", offer.Email);
        Assert.Equal("alice.lifts", offer.SuggestedUsername);   // emails are stored lowercase
        Assert.False(offer.EmailIsRelay);

        var done = await api.CompleteSocialSignUpAsync(new SocialCompleteRequest(offer.Ticket, "alice", "phone"));
        Assert.True(done.IsOk, done.Error);
        var me = done.Value!.User;
        Assert.True(me.EmailConfirmed);
        Assert.False(me.HasPassword);
        Assert.Equal([SocialProviders.Google], me.LinkedProviders);

        // The ticket is used up, and the same sign-in now just signs in
        Assert.Equal(400, (await api.CompleteSocialSignUpAsync(new SocialCompleteRequest(offer.Ticket, "alice2", "phone"))).Status);
        var again = await SignInAsync(Api(), SocialProviders.Google, "g-1", "alice.lifts@gmail.com");
        Assert.Equal(200, again.Status);
        Assert.Equal(me.Id, again.Value!.Auth!.User.Id);

        // An empty password never logs in
        var login = await Client.PostAsJsonAsync("/v1/auth/login", new LoginRequest("alice", "", "phone"));
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact] public async Task Complete_UsernameTakenOrRefused_KeepsTheTicketForAnotherTry()
    {
        await PasswordAccountAsync("bobby");
        var api = Api();
        var offer = (await SignInAsync(api, SocialProviders.Google, "g-1", "bobby@gmail.com")).Value!.SignUp!;
        Assert.NotEqual("bobby", offer.SuggestedUsername);   // taken: a number is added
        Assert.StartsWith("bobby", offer.SuggestedUsername);

        var taken = await api.CompleteSocialSignUpAsync(new SocialCompleteRequest(offer.Ticket, "BOBBY", "phone"));
        Assert.Equal(409, taken.Status);
        Assert.Equal(ProblemFields.Username, taken.Field);
        var bad = await api.CompleteSocialSignUpAsync(new SocialCompleteRequest(offer.Ticket, "a b", "phone"));
        Assert.Equal(400, bad.Status);
        Assert.Equal(ProblemFields.Username, bad.Field);
        Assert.True((await api.CompleteSocialSignUpAsync(new SocialCompleteRequest(offer.Ticket, offer.SuggestedUsername!, "phone"))).IsOk);
    }

    [Fact] public async Task Ticket_ExpiresAfterTenMinutes()
    {
        var api = Api();
        var offer = (await SignInAsync(api, SocialProviders.Google, "g-1", "alice@gmail.com")).Value!.SignUp!;
        Clock.Fixed = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(11);
        Assert.Equal(400, (await api.CompleteSocialSignUpAsync(new SocialCompleteRequest(offer.Ticket, "alice", "phone"))).Status);
    }

    [Fact] public async Task AppleRelayEmail_IsFlagged_AndGetsNoSuggestion()
    {
        var api = Api();
        var nonce = await NonceAsync(api);
        var token = _providers.Token(SocialProviders.Apple, "a-1", nonce, "xyz123@privaterelay.appleid.com", clock: Clock,
            edit: c => c["is_private_email"] = "true");
        var offer = (await api.SocialSignInAsync(new SocialSignInRequest(SocialProviders.Apple, token, nonce, "phone"))).Value!.SignUp!;
        Assert.True(offer.EmailIsRelay);
        Assert.Null(offer.SuggestedUsername);
        Assert.Equal("xyz123@privaterelay.appleid.com", offer.Email);
    }

    // --- Linking ---

    [Fact] public async Task SameEmailAsAPasswordAccount_NeedsLinking_ThenSignsIn()
    {
        var (alice, me) = await PasswordAccountAsync("alice");
        var first = await SignInAsync(Api(), SocialProviders.Google, "g-1", "alice@example.com");
        Assert.Equal(409, first.Status);
        Assert.True(first.SocialLinkRequired);

        var g = await ProofAsync(SocialProviders.Google, "g-1", "alice@example.com");
        var wrong = await alice.LinkIdentityAsync(new LinkIdentityRequest(g.Provider, g.IdToken, g.Nonce, "wrong password"));
        Assert.Equal(ProblemFields.Password, wrong.Field);

        g = await ProofAsync(SocialProviders.Google, "g-1", "alice@example.com");
        var linked = await alice.LinkIdentityAsync(new LinkIdentityRequest(g.Provider, g.IdToken, g.Nonce, DefaultPassword));
        Assert.True(linked.IsOk, linked.Error);
        Assert.Equal([SocialProviders.Google], linked.Value!.LinkedProviders);
        Assert.True(linked.Value.HasPassword);

        var again = await SignInAsync(Api(), SocialProviders.Google, "g-1", "alice@example.com");
        Assert.Equal(me.Id, again.Value!.Auth!.User.Id);

        // A second Google account on the same user, or this one on another user, is refused
        g = await ProofAsync(SocialProviders.Google, "g-2");
        Assert.Equal(409, (await alice.LinkIdentityAsync(new LinkIdentityRequest(g.Provider, g.IdToken, g.Nonce, DefaultPassword))).Status);
        var (bob, _) = await PasswordAccountAsync("bobby");
        g = await ProofAsync(SocialProviders.Google, "g-1");
        Assert.Equal(409, (await bob.LinkIdentityAsync(new LinkIdentityRequest(g.Provider, g.IdToken, g.Nonce, DefaultPassword))).Status);
    }

    [Fact] public async Task Unlink_IsRefusedWhenItLeavesNoWayIn()
    {
        var (alice, _) = await SocialAccountAsync("alice");
        var g = await ProofAsync(SocialProviders.Google, "g-1");
        var last = await alice.UnlinkIdentityAsync(SocialProviders.Google, new UnlinkIdentityRequest(Proof: g));
        Assert.Equal(409, last.Status);

        // A social-only account links Apple by proving Google, then can drop Google
        var current = await ProofAsync(SocialProviders.Google, "g-1");
        var a = await ProofAsync(SocialProviders.Apple, "a-1");
        var linked = await alice.LinkIdentityAsync(new LinkIdentityRequest(a.Provider, a.IdToken, a.Nonce, CurrentProof: current));
        Assert.True(linked.IsOk, linked.Error);
        Assert.Equal([SocialProviders.Apple, SocialProviders.Google], linked.Value!.LinkedProviders);

        var noProof = await alice.UnlinkIdentityAsync(SocialProviders.Google, new UnlinkIdentityRequest());
        Assert.Equal(ProblemFields.Proof, noProof.Field);
        a = await ProofAsync(SocialProviders.Apple, "a-1", code: "apple-code-1");
        var unlinked = await alice.UnlinkIdentityAsync(SocialProviders.Google, new UnlinkIdentityRequest(Proof: a));
        Assert.True(unlinked.IsOk, unlinked.Error);
        Assert.Equal([SocialProviders.Apple], unlinked.Value!.LinkedProviders);
        Assert.Empty(_providers.Revoked);   // only unlinking Apple revokes

        Assert.Equal(404, (await alice.UnlinkIdentityAsync(SocialProviders.Google, new UnlinkIdentityRequest(Proof: a))).Status);
    }

    [Fact] public async Task PasswordAccount_UnlinksWithThePassword()
    {
        var (alice, _) = await PasswordAccountAsync("alice");
        var g = await ProofAsync(SocialProviders.Google, "g-1");
        Assert.True((await alice.LinkIdentityAsync(new LinkIdentityRequest(g.Provider, g.IdToken, g.Nonce, DefaultPassword))).IsOk);
        Assert.Equal(400, (await alice.UnlinkIdentityAsync(SocialProviders.Google, new UnlinkIdentityRequest("wrong"))).Status);
        var r = await alice.UnlinkIdentityAsync(SocialProviders.Google, new UnlinkIdentityRequest(DefaultPassword));
        Assert.True(r.IsOk, r.Error);
        Assert.Empty(r.Value!.LinkedProviders!);
    }

    // --- Proof instead of a password ---

    [Fact] public async Task SocialOnly_RenamesChangesEmailAndSetsAPassword_WithProof()
    {
        var (alice, _) = await SocialAccountAsync("alice");

        var none = await alice.ChangeUsernameAsync(new ChangeUsernameRequest("alice2", ""));
        Assert.Equal(ProblemFields.Proof, none.Field);
        var otherIdentity = await ProofAsync(SocialProviders.Google, "g-someone-else");
        Assert.Equal(ProblemFields.Proof, (await alice.ChangeUsernameAsync(new ChangeUsernameRequest("alice2", "", otherIdentity))).Field);
        var renamed = await alice.ChangeUsernameAsync(new ChangeUsernameRequest("alice2", "", await ProofAsync(SocialProviders.Google, "g-1")));
        Assert.True(renamed.IsOk, renamed.Error);
        Assert.Equal("alice2", renamed.Value!.Username);

        var email = await alice.ChangeEmailAsync(new ChangeEmailRequest("", "alice@example.com", await ProofAsync(SocialProviders.Google, "g-1")));
        Assert.True(email.IsOk, email.Error);

        // A refused new password doesn't use up the proof's nonce
        var proof = await ProofAsync(SocialProviders.Google, "g-1");
        Assert.Equal(ProblemFields.NewPassword, (await alice.SetPasswordAsync("short", proof)).Field);
        var set = await alice.SetPasswordAsync("a brand new pass", proof);
        Assert.True(set.IsOk, set.Error);
        var me = await alice.GetMeAsync();
        Assert.True(me.Value!.HasPassword);
        Assert.True((await Api().LoginAsync(new LoginRequest("alice2", "a brand new pass", "phone"))).IsOk);

        // With a password, the password is needed again: a proof no longer stands in for it
        var withProof = await alice.ChangeUsernameAsync(new ChangeUsernameRequest("Alice2", "", await ProofAsync(SocialProviders.Google, "g-1")));
        Assert.Equal(ProblemFields.Password, withProof.Field);
    }

    [Fact] public async Task SocialOnly_AppleDelete_RevokesWithTheCode()
    {
        var (alice, me) = await SocialAccountAsync("alice", SocialProviders.Apple, "a-1", "alice@icloud.com");
        Assert.Equal(400, (await alice.DeleteAccountAsync(new DeleteAccountRequest(""))).Status);
        var proof = await ProofAsync(SocialProviders.Apple, "a-1", code: "apple-code-1");
        Assert.True((await alice.DeleteAccountAsync(new DeleteAccountRequest("", proof))).IsOk);
        Assert.Equal(["apple-code-1"], _providers.Revoked);
        await using var db = Db();
        Assert.False(await db.Users.AnyAsync(u => u.Id == me.Id));
        Assert.False(await db.UserIdentities.AnyAsync());
    }

    [Fact] public async Task SocialOnly_GoogleDelete_NeedsNoCode()
    {
        var (alice, me) = await SocialAccountAsync("alice");
        Assert.True((await alice.DeleteAccountAsync(new DeleteAccountRequest("", await ProofAsync(SocialProviders.Google, "g-1")))).IsOk);
        Assert.Empty(_providers.Revoked);
        await using var db = Db();
        Assert.False(await db.Users.AnyAsync(u => u.Id == me.Id));
    }

    [Fact] public async Task Suspended_IsRefusedAfterTheToken()
    {
        var (_, me) = await SocialAccountAsync("alice");
        await using (var db = Db())
            await db.Users.Where(u => u.Id == me.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.SuspendedAt, DateTime.UtcNow));
        var r = await SignInAsync(Api(), SocialProviders.Google, "g-1");
        Assert.Equal(403, r.Status);
        Assert.Equal(Endpoints.AccountEndpoints.Suspended, r.Detail);
    }
}

/// <summary>A server with no social settings: no providers, no nonces.</summary>
public class SocialSignInOffTests(PostgresFixture postgres) : ServerTest(postgres)
{
    [Fact] public async Task Config_IsEmpty_AndNonceIs404()
    {
        var api = Api();
        var config = await api.GetSocialConfigAsync();
        Assert.True(config.IsOk, config.Error);
        Assert.Empty(config.Value!.Providers);
        Assert.Null(config.Value.GoogleWebClientId);
        Assert.Equal(404, (await api.GetSocialNonceAsync()).Status);
        var signIn = await api.SocialSignInAsync(new SocialSignInRequest(SocialProviders.Google, "x.y.z", "n", "phone"));
        Assert.Equal(401, signIn.Status);
    }
}

/// <summary>Installed builds from 0.21.0 on: their request shapes still work against the Phase 28 server, and the new
/// response fields don't break their parsing.</summary>
public class SocialSignInCompatTests(PostgresFixture postgres) : ServerTest(postgres)
{
    protected override string? MinClientVersion => "0.21.0";
    protected override IReadOnlyDictionary<string, string?> Settings => FakeProviders.Settings;

    /// <summary>MeResponse as 0.21.0 knew it.</summary>
    private sealed record OldMe(int Id, string Username, string Email, bool? ShareGymCheckIns, string? Avatar = null,
        bool EmailConfirmed = false);

    private sealed record OldAuth(string Token, OldMe User);

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string json, string? token = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        request.Headers.Add(ClientVersions.Header, "0.21.0");
        if (token is not null) request.Headers.Authorization = new("Bearer", token);
        return await Client.SendAsync(request);
    }

    [Fact] public async Task The021Shapes_RegisterLoginChangeAndDelete()
    {
        var register = await SendAsync(HttpMethod.Post, "/v1/auth/register",
            """{"username":"alice","email":"alice@example.com","password":"correct horse 1","deviceName":"desktop"}""");
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var auth = (await register.Content.ReadFromJsonAsync<OldAuth>(ApiFormat.Json))!;
        Assert.Equal("alice", auth.User.Username);

        var login = await SendAsync(HttpMethod.Post, "/v1/auth/login",
            """{"login":"alice","password":"correct horse 1","deviceName":"desktop"}""");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Put, "/v1/me/password",
            """{"currentPassword":"correct horse 1","newPassword":"correct horse 2"}""", auth.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Put, "/v1/me/email",
            """{"currentPassword":"correct horse 2","email":"alice2@example.com"}""", auth.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Delete, "/v1/me",
            """{"password":"wrong"}""", auth.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, "/v1/me",
            """{"password":"correct horse 2"}""", auth.Token)).StatusCode);
    }

    [Fact] public void OldJson_ParsesIntoTheNewRecords_AndNewJsonIntoTheOld()
    {
        var me = JsonSerializer.Deserialize<MeResponse>("""{"id":7,"username":"alice","email":"a@example.com","shareGymCheckIns":true}""", ApiFormat.Json)!;
        Assert.Null(me.HasPassword);
        Assert.Null(me.LinkedProviders);
        var delete = JsonSerializer.Deserialize<DeleteAccountRequest>("""{"password":"p"}""", ApiFormat.Json)!;
        Assert.Null(delete.Proof);
        var change = JsonSerializer.Deserialize<ChangePasswordRequest>("""{"currentPassword":"a","newPassword":"b"}""", ApiFormat.Json)!;
        Assert.Null(change.Proof);

        var newJson = JsonSerializer.Serialize(new MeResponse(7, "alice", "a@example.com", null, HasPassword: false,
            LinkedProviders: [SocialProviders.Apple]), ApiFormat.Json);
        Assert.Equal(new OldMe(7, "alice", "a@example.com", null), JsonSerializer.Deserialize<OldMe>(newJson, ApiFormat.Json));
        // An old build sending no proof field serialises the same as before
        Assert.DoesNotContain("proof\":{", JsonSerializer.Serialize(new DeleteAccountRequest("p"), ApiFormat.Json));
    }

    [Fact] public async Task The021Build_ReachesTheNewRoutes()
    {
        var r = await SendAsync(HttpMethod.Post, "/v1/auth/social/nonce", "{}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }
}

public class SocialSignInSettingsTests
{
    private static Microsoft.Extensions.Configuration.IConfiguration Config(params (string Key, string Value)[] values) =>
        new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();

    [Fact] public void Read_SplitsTheGoogleIds_AndAHalfSetOrBrokenAppleKeyThrows()
    {
        Assert.Equal(SocialSignInSettings.Off.ToConfig().Providers, SocialSignInSettings.Read(Config()).ToConfig().Providers);
        var s = SocialSignInSettings.Read(Config(("Google:ClientIds", " web ; ios,extra ")));
        Assert.Equal(["web", "ios", "extra"], s.GoogleClientIds);
        Assert.False(s.AppleEnabled);
        Assert.Throws<InvalidOperationException>(() => SocialSignInSettings.Read(Config(("Apple:ClientId", "a"), ("Apple:KeyId", "k"))));
        Assert.Throws<InvalidOperationException>(() => SocialSignInSettings.Read(Config(("Apple:ClientId", "a"), ("Apple:KeyId", "k"),
            ("Apple:TeamId", "t"), ("Apple:PrivateKey", "not a key"))));

        using var ec = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var pem = ec.ExportPkcs8PrivateKeyPem().Replace("\n", "\\n");   // as a one-line secret
        var withKey = SocialSignInSettings.Read(Config(("Apple:ClientId", "a"), ("Apple:KeyId", "k"), ("Apple:TeamId", "t"), ("Apple:PrivateKey", pem)));
        Assert.NotNull(withKey.AppleKey);
        Assert.DoesNotContain("PRIVATE", withKey.AppleKey!.ToString());
    }
}
