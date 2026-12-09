# Phase 28: Sign in with Google and Apple — options note (backlog item 14)

**Status: step 1, options only. Nothing is built; wait for the developer's OK on the questions at the end.**
Draft screens: `docs/mockups/PHASE_28_social_signin.html`. Version stays 0.28.0, one migration (server only).

## What was read

`AccountEndpoints.cs` (register, login, change email/password/username, delete), `Server/Data/User.cs`, `Contracts/Accounts.cs`,
`IAccountService`, `LoginView` / `LoginViewModel` (item 15's redesign), `ProfileViewModel` (every place a password is asked),
`RateLimits`, `PasswordHasher` (an empty or unknown hash never verifies, so "no password" can be stored as `""`),
`Entitlements.plist`, the Android and iOS csproj files, `STORE_LISTING.md`, the test-account memory.
Docs checked with context7: Android "Sign in with Google" via Credential Manager (`GetSignInWithGoogleOption`, nonce, `GoogleIdTokenCredential`,
validate on the server), Apple's identity-token claims (`iss`, `sub`, `aud`, `exp`, `nonce`, `email`, `email_verified`, `is_private_email`),
`getCredentialState`, the revoke endpoint and TN3194 (account deletion must revoke the token). **Not checked** (context7 has no .NET
entry): the exact NuGet package names and versions of the Android Credential Manager bindings, and Google's JWKS cache rules.
Those are verified at the start of step 2.

## Where things stand today

- `User` has a unique `Email` and `UsernameNormalized`; `PasswordHash` is required; sessions are our own opaque tokens, so
  **social sign-in only has to end in the same `AuthResponse(token, user)`**. Nothing else in the app changes.
- Four actions ask for the password: change email, change password, change username, delete account (all `RateLimits.Password`).
- `Login` with an account that has `PasswordHash == ""` answers "Wrong username or password" (Verify is false): old builds are safe.
- `Google.Apis.Auth` is already referenced by the server (for FCM).

## Flow per platform

| | Google | Apple |
|---|---|---|
| **iPhone** | Browser flow: `ASWebAuthenticationSession` with OAuth code + PKCE against `accounts.google.com`, iOS client ID, exchange at `oauth2.googleapis.com/token` (public client, no secret) → ID token. No SDK, so no AOT binding risk (the Google iOS SDK has no maintained .NET binding). | Native `ASAuthorizationAppleIDProvider` (scopes email, fullName), identity token + authorization code. Needs the Sign in with Apple capability on the App ID. |
| **Android** | Credential Manager, `GetSignInWithGoogleOption(serverClientId = web client ID)` with our nonce; token from `GoogleIdTokenCredential`. Use the Java callback `getCredentialAsync` (no Kotlin suspend); the repo's `KotlinSuspend.cs` exists if needed. | Not offered (Apple's web flow needs a Services ID and a redirect; see question 3). |

A new seam `ISocialSignIn` in `GymApp.App` (`Task<SocialProof?> AskAsync(provider, nonce)`, `IsAvailable(provider)`), implemented in the two heads;
desktop and the TestBench report unavailable and show no buttons (local accounts have no social sign-in: `Local*` says "not supported" so the
rule "new social features need both" is met by saying so).

The ID token is only ever carried to **our** server; the phone never trusts it.

## Server design

### Data model (one migration, `AddSocialSignIn`)

- `UserIdentities`: `Id`, `UserId` (FK, cascade delete), `Provider` (`google` | `apple`), `Subject` (the token's `sub`), `Email` (at link time, nullable),
  `EmailIsRelay` (bool), `CreatedAt`, `LastUsedAt`. Unique `(Provider, Subject)`; unique `(UserId, Provider)`.
- `SocialChallenges`: `Id`, `Kind` (`nonce` | `signup`), `Hash` (SHA-256 of the random value), `Provider`, `Subject`, `Email`, `EmailVerified`, `ExpiresAt`.
  A nonce lives 5 minutes, a sign-up ticket 10; both are single use (deleted when used) and swept like `EmailCode`.
- `User.PasswordHash` becomes `""` for a social-only account (no schema change). `MeResponse` gains optional `HasPassword` and `LinkedProviders`.

### Endpoints (all new; old builds never call them)

| Method | Path | Notes |
|---|---|---|
| GET | `/v1/auth/social/config` | `{ providers, googleWebClientId, googleIosClientId }`: public IDs, so the app hides the buttons when the server isn't configured and no ID is baked into the app. |
| POST | `/v1/auth/social/nonce` | Random server nonce (anonymous, per-IP limit). |
| POST | `/v1/auth/social` | `{provider, idToken, nonce, authorizationCode?, deviceName}`. Known identity → 200 `AuthResponse` (suspended → 403 as today). Unknown identity → 202 `{ticket, suggestedUsername, email, emailIsRelay}`. Verified email already on a password account → 409 `socialLinkRequired`. |
| POST | `/v1/auth/social/complete` | `{ticket, username, deviceName}` → 201 `AuthResponse`. Same username rules, filter and unique-index race handling as `Register`; same `SignUpLimiter`. |
| POST | `/v1/me/identities` | Link (signed in): `{provider, idToken, nonce, currentPassword?}`. |
| DELETE | `/v1/me/identities/{provider}` | Unlink; refused if it would leave no way to sign in. Needs a password or proof. |

Existing request records (`ChangeEmail`, `ChangePassword`, `ChangeUsername`, `DeleteAccount`) get an optional `Proof` (`SocialProof(Provider, IdToken, Nonce, AuthorizationCode?)`);
`CurrentPassword`/`Password` become optional on the server side only (the C# records keep their positional shape for old builds, the new field is appended with a default).
An account with a password still needs the password; one without needs `Proof` (a fresh token for an identity it has linked).
Set-a-password for a social-only account is `PUT /v1/me/password` with `Proof` and a `NewPassword`.

### Token verification (the security core)

One verifier for both providers on `Microsoft.IdentityModel.JsonWebTokens`, with the key source behind `IJwksSource` so tests use fake keys:
- Signature from the provider's JWKS (`googleapis.com/oauth2/v3/certs`, `appleid.apple.com/auth/keys`), cached by `Cache-Control`, one forced refetch (rate limited) on an unknown `kid`. **RS256 only**; `none`/HS* refused.
- `iss` exact (`https://accounts.google.com` or `accounts.google.com`; `https://appleid.apple.com`), `aud` in the configured list (Google: web + iOS client IDs; Apple: `com.gainstreak.app`), `exp` with 1 minute leeway, `iat` not in the future.
- `nonce`: equals the server-issued, unexpired, unused nonce (Apple's token carries the SHA-256 of the raw nonce, which the app sends hashed; Google's carries it as given). A token without a nonce is refused even when `nonce_supported` is false.
- **Identity is `(provider, sub)`, never the email.** The email is used only if `email_verified` is true, and never taken from the request body.
- Apple email may be a private relay address (`is_private_email`): stored as the account email (it is unique and forwards), flagged on the identity. Outgoing mail to it works only after our sending address/domain is registered with Apple (below).
- New rate-limit policies for `/social*` (per IP), the same 429-without-body answer as register.
- Apple account deletion: Apple requires the token to be revoked. Deleting needs a fresh `AuthorizationCode`; the server exchanges it and calls `appleid.apple.com/auth/revoke` before deleting. This is the only place a secret is used (the Apple `.p8` key, as a server secret). Without the key, deletion still works and revocation is skipped with a log line (not acceptable for the store build, see below).

### Rules chosen

- **No silent merge.** A first Google sign-in whose verified email equals an existing account's email gets `socialLinkRequired`; the user logs in with the password once and the link is made (`/v1/me/identities`). Auto-linking would let someone who pre-registered a victim's email (never confirmed) take the account over. (Apple relay emails never match, so Apple never hits this.)
- **Username on first sign-in:** a "Choose your username" step (mockup, frame 3) with a suggestion from the email's start, or empty for a relay address; the rest is the Register rules. An account is created only at `complete`, so a cancelled step leaves nothing behind.
- **Email:** `EmailConfirmedAt` is set at creation when the provider verified it. If Apple gives no email (rare, Apple at Work/School) the step asks for one.
- **A new phone** just signs in with the provider; no password needed.
- **Recovery:** "Add a password" in Profile (proof, then a new password). With it the email reset flow and old builds work too. A Google/Apple account that is lost is the provider's problem to recover; the password is our fallback.
- **Beta test account** (a password account) is untouched. Signing into Google with its email lands on `socialLinkRequired`, which is the first test of the link flow. I never type its password.
- **Suspended** accounts are refused after the token is verified, like `Login`.

## Old builds (0.21.0 and later)

No existing endpoint or required field changes. New fields are optional (`MeResponse.HasPassword`, `LinkedProviders`, request `Proof`).
A social-only account used on an old build can't log in (no password) and sees password boxes it can't fill; the way out is "Forgot password" by email, which sets one.
`MinClientVersion` stays at 0.21.0. Tests: `ClientContractTests` (old shapes still parse and serialise), `ClientVersionTests`, a 0.21.0-shaped register/login/delete against the new server.

## What the developer must create (no secrets in chat)

**Apple Developer** (paid account, team `T836JC72YJ`):
1. App ID `com.gainstreak.app` → turn on **Sign in with Apple** (Primary App ID). Regenerate the provisioning profile; I add `com.apple.developer.applesignin = Default` to `Entitlements.plist`.
   Free-account `.dev` installs can't have it: Apple is hidden there (the push / associated-domains precedent).
2. **Key** → Keys → new key with Sign in with Apple → download the `.p8` (once). I need: **Key ID** and the **Team ID** (known). The `.p8` goes straight into Google Cloud Secret Manager / the Cloud Run secret `Apple__PrivateKey`, never into chat or the repo.
3. **Sign in with Apple for Email Communication**: register our sending domain / address (the one `EmailSender` uses) so mail reaches "Hide My Email" users. I need the sender address from you.
4. A **Services ID** is needed only if Apple sign-in comes to Android (question 3). Optional now.
5. Optional: server-to-server notification URL (`consent-revoked`, `account-deleted`) in the App ID config; a later endpoint.

**Google Cloud** (one project, OAuth consent screen: External, scopes `openid email profile`, **published to Production**, otherwise only 100 test users):
1. **Web client ID** (type Web application): used as `serverClientId` on Android and as an accepted audience. Value needed: the client ID.
2. **Android client ID**: package `com.gainstreak.app` + the SHA-1 of each signing key (debug, release/upload, and the Play App Signing key once the app is on Play). Value needed: the ID (Credential Manager only needs it to exist).
3. **iOS client ID**: bundle ID `com.gainstreak.app` (`.dev` free-account builds need a second client if you want Google there). Value needed: the client ID (its reversed form is the redirect scheme I derive).
4. Client IDs are public: they go into the server settings `Google__ClientIds` (web, iOS); the server's `/social/config` hands them to the app.

**Server deploy** (later, not part of this step): run `migrate` first (CLAUDE.md), set `Google__ClientIds`, `Apple__ClientId` (`com.gainstreak.app`), `Apple__KeyId`, `Apple__TeamId`, `Apple__PrivateKey`. With none set, the buttons simply don't show.

**Store and privacy text** (I draft): `STORE_LISTING.md` data safety (email and a provider user id, from Google/Apple, used for the account) and the privacy policy wording.

## Apple's rule (guideline 4.8)

An app that offers another third-party login (Google) must also offer a login service that limits data to name and email, lets the user hide the email, and doesn't track for ads: Sign in with Apple qualifies. So **iOS cannot ship Google without Apple**. Android has no such rule. Also required: delete account must work from inside the app and revoke Apple tokens (above).

## Options and recommendation

- **Linking:** (A, recommended) no silent merge, password once then link; (B) auto-link when the existing email is confirmed and the provider verified it (smoother, small takeover risk if the email later changes hands); (C) never link, separate accounts (duplicates).
- **Password-less actions:** (A, recommended) provider re-sign-in as proof, plus optional "Add a password"; (B) force a password at first sign-in (defeats the point); (C) email code (relay and delivery risk).
- **Google on iPhone:** (A, recommended) browser flow, no SDK; (B) Google's native SDK via a binding (the less certain build).
- **Nonce:** (A, recommended) server-issued, stored, single use; (B) client-made (cannot be bound to our server).

**Recommendation:** iPhone gets Apple + Google, Android gets Google; no silent merge; provider re-auth for sensitive actions and an optional password; browser flow for Google on iPhone and Credential Manager on Android; server-issued nonces; one verifier on `Microsoft.IdentityModel`. About 5 sub-phases: server and tests, Contracts and client, the shared screens, Android, iOS; one iOS Release build at the end.

## Not testable without your accounts

Real Apple and Google sign-ins (need the IDs above and a signed build on a device; the Simulator can't do a real Apple ID reliably). I can test with fake keys: signature, `iss`, `aud`, `exp`, nonce, replay, link rules, old-client shapes, and the UI up to the provider sheet.

## Questions for you

1. Linking: option A (no silent merge, password once)? 
2. Password-less accounts: provider re-sign-in as proof plus an optional "Add a password" in Profile?
3. Apple on Android: leave out now (Android users with an Apple account use "Add a password")? Recommended yes; the Services ID and a web flow can come later.
4. Google on iPhone: browser flow without an SDK?
5. Button wording: "Continue with Apple / Google" on both tabs, or "Sign up with" on Create account?
6. Will you create the Apple and Google items above? I'll then ask only for the non-secret IDs (client IDs, Key ID, sender address). Until then I can build and test everything with fake keys.
