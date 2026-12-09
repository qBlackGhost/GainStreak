# 0.28.0: Encryption — options note (step 1, no code yet)

From `docs/FUTURE_28_BACKLOG.md` section 1 ("Encryption", 27 November list). **Decided (developer, 2026-12-09): option B**, optional per backup, no password recovery. Built, then **the sheet's switch and
password prompt were removed the same day** (too much for average users); `BackupCrypto` and the service's optional
`password` stay unused by the UI, with their tests. Questions 4 to 6 weren't answered separately: minimum 8 characters, `formatVersion`
unchanged (the encrypted header has its own version byte), and **export compliance is still open for the developer**
(App Store Connect's encryption question before the next TestFlight build).

## What exists today

- The live database is plain SQLite, `gymapp.db` in the app's data folder (`AppDbContext.cs:78`, `UseSqlite`), through
  `Microsoft.EntityFrameworkCore.Sqlite` 10.0.12 with its default bundled SQLite (`e_sqlite3`). The compiled model
  (`CompiledModels`) and migrations don't depend on the SQLite build.
- The `.gainstreak` backup is gzip-compressed JSON (`BackupService.WriteAsync`/`ReadAsync`, `format`/`formatVersion` 1),
  written and read through Avalonia's `StorageProvider`. It is readable by anyone who gets the file.
- Keys: the iOS `KeychainTokenStore` (`AfterFirstUnlockThisDeviceOnly`, so it never leaves the phone) and Android's
  `KeystoreTokenStore` (a Keystore-encrypted file) hold only the session token.
- iOS already protects the app folder with the system's data protection while the phone is locked; Android has
  file-based encryption on every phone it supports. The phones' own system backups (iCloud, Google) hold the folder.
- `ITSAppUsesNonExemptEncryption = false` in `Info.plist` (HTTPS only), see "Export compliance" below.

## Threat model

| Threat | Today | Matters? |
|---|---|---|
| Lost or stolen **locked** phone | Covered by the OS (passcode, data protection, file-based encryption). | Already handled. |
| Lost phone **unlocked**, or malware/root/jailbreak reading the app folder | Database is plain. | Rare for a gym log; an app-level key in the Keychain/Keystore only helps a little (same device, same unlock state). |
| **The `.gainstreak` file** saved to Files, iCloud Drive, Google Drive, or sent by chat or email | Plain: weights, body weight, calories, schedule, username. Health-adjacent data (FUTURE_PREMIUM: "treat backups as private health data"). | **Yes, this is the real exposure.** The file leaves the phone's protection and sits in cloud storage or a mail attachment. |
| System iCloud/Google backup of the app folder | Protected by the account's own encryption/2FA, not by us. | Out of scope. |
| Another person with the unlocked phone opening the app | Not an encryption problem. | No. |

Conclusion: the backup file is the weak spot. Encrypting the live database protects mostly against cases the OS
already covers, at a high cost (below).

## Options

### A. Encrypt the live database (SQLCipher or similar)

- Packages: the free `SQLitePCLRaw.bundle_e_sqlcipher` and `bundle_e_sqlite3mc` are **deprecated and no longer
  published from 3.0** (SQLitePCLRaw v3 notes). Remaining routes: SQLCipher builds bought from Zetetic, the SQLite
  Encryption Extension (paid licence), or SQLite3 Multiple Ciphers through SourceGear's paid build service, or building
  SQLCipher ourselves for iOS (arm64 and simulator) and Android (4 ABIs) and wiring it as `e_sqlite3`.
- Size: roughly +1 to +3 MB per ABI and an OpenSSL/CommonCrypto dependency; our own build means owning updates.
- Risk: the key must live in the Keychain/Keystore. **A missing key (reinstall, new phone, Keychain restore quirks, a
  Keystore key invalidated by a lock-screen change) makes the whole database unreadable**, which breaks the "never
  lose the user's data" rule unless every such path has a fallback. iOS Keychain items with `ThisDeviceOnly` don't
  survive a restore to a new phone while the iCloud-restored database file does, so a restored phone would hold a
  database nobody can open.
- Migration of existing databases: a one-time `sqlcipher_export` to a new file, with a window where a failure or a kill
  mid-way must leave the plain database intact. Startup cost for the export on large databases; the EF "warm-up" at
  start (0.28.0) and the full-AOT iOS build must be re-tested with the new native library. The FoodCatalog's read-only
  SQLite connection shares the same native library, so it would also need the encrypted-capable build.
- Verdict: high complexity, a paid or self-maintained dependency, real lockout risk, small gain over what the OS gives.

### B. Password-protected backup files only (recommended)

- The user chooses a password when making a backup (optional, off by default or asked each time). The file is then
  `AES-256-GCM` over the existing gzip payload, with a key from **PBKDF2-HMAC-SHA256** (`Rfc2898DeriveBytes.Pbkdf2`,
  about 600,000 iterations, random 16-byte salt) and a random 12-byte nonce; header carries a magic, `formatVersion`
  (2 only for encrypted files), KDF parameters, salt and nonce. The whole file is one GCM message, so a wrong password,
  truncation or corruption fails the tag check and nothing is restored (the existing rule: nothing changes on a refusal).
  For files over a few MB, chunked GCM (each chunk with its own counter nonce and a final-chunk flag) keeps memory low;
  a backup is a few hundred KB to a few MB, so a single message is acceptable.
- Libraries: only `System.Security.Cryptography`, already in the shared runtime; no new package, no native library, no
  change to the SQLite build, compiled model or migrations. `AesGcm` and `Rfc2898DeriveBytes.Pbkdf2` are in .NET on
  iOS (Apple's crypto) and Android (platform crypto). **Not checked with a doc source here** (Context7 has no .NET
  runtime docs); step 2 starts with a one-line `AesGcm.IsSupported` / round-trip check on the iOS Simulator and the
  emulator before building on it. Argon2 is **not** in .NET; it would need a managed package (NSec/Konscious) and
  its memory cost on phones; PBKDF2 with a high iteration count is enough for a user-typed password here.
- Cross-platform: the file depends only on the password, so an iPhone backup restores on Android and back.
- Old unencrypted backups: restore detects the gzip header (`1F 8B`) and takes today's path; new encrypted files start
  with a different magic. A newer file on an older app is refused by the existing "Update GainStreak" rule.
- Lockout: no key to lose on a phone. The only way to lose a backup is forgetting its password, which is the point of a
  password. A phone's data is never touched (the live database stays as it is), so the worst case is "this file can't
  be opened", with the phone's own data intact.
- Cost: small. A password field with "Show" and a confirm field on Back up, a password prompt on Restore, a "wrong
  password" and a "damaged file" message, tests. No key store at all, so **no `IPlatform` seam is needed** and both
  phones share the code (Avalonia pickers already shared).

### C. Backups encrypted with a key kept on the phone (Keychain/Keystore), no password

- Easy to use (no password), but the file is then readable only on a phone that has the key: a **new phone, a
  reinstall or the other platform could not restore it**, which is exactly what backups are for. Rejected.

### D. Both A and B

Adds A's costs and risks on top of B for a small extra gain. Only worth revisiting if Premium's server backups
(FUTURE_PREMIUM section 2) need encryption at rest; that is a separate design (client-side encryption with the user's
password would reuse B's format).

## Export compliance (apply to B or A)

`ITSAppUsesNonExemptEncryption = false` is true today because the app only uses HTTPS. Encrypting user files with AES
via system APIs is **not covered by that answer** under Apple's wording (encryption beyond OS-provided TLS for
data you protect yourself), and the US rules for mass-market encryption (self-classification, possibly an annual
report) may apply. Not verified here; before shipping B the developer should check Apple's export compliance
questions in App Store Connect and the Info.plist key, and update `docs/STORE_LISTING.md` line 98 accordingly. This is
a store-process step, not code, but it can delay a TestFlight build.

## Recommendation

**Option B: encrypt backup files with a user-typed password; leave the live database as it is.** It fixes the one real
exposure (a file in the cloud or a mail attachment), needs no new packages, no native code, no key store and no
migration, cannot lock the user out of the phone's own data, and works across iOS and Android. Defaults:

- Encryption **optional**, a toggle on the Back up screen (remembered), because a forgotten password makes the file
  useless and many users keep the file only in their own iCloud or Google Drive.
- Password at least 8 characters, typed twice, "Show" option. The password is never stored (not in the Keychain, not
  in `backups.json`).
- "Back up this phone first" before a restore uses the same password prompt only if the toggle is on.
- No hint, no recovery: the confirm text says so plainly.

## Questions for the developer

1. **Scope:** password-protected backups only (recommended), or also encrypting the live database (A, needs a paid or
   self-built SQLCipher, and an unrecoverable-key risk)?
2. **Default:** optional per backup (recommended) or always required once the feature ships?
3. **Forgotten password:** accept "no recovery" (recommended; nothing on the phone is affected), or add a second
   passphrase/recovery file (more complexity, not recommended)?
4. **Password rules:** minimum 8 characters, no other rules (recommended)? Remember the toggle but never the password?
5. **Export compliance:** will you check the App Store Connect encryption answer (and the key in `Info.plist`) before
   the next TestFlight build?
6. **Premium cloud backups later:** should the file format leave room for that now (a `formatVersion` 2 header with the
   KDF parameters is enough; recommended), or is that out of scope?

## Step 2 (after OK, for B)

`BackupCrypto` in `GymApp.Services` (encrypt/decrypt a stream, header, tag errors mapped to `WrongPassword` and
`Damaged`); `BackupService.WriteAsync/ReadAsync` take an optional password; `BackupSheetViewModel` and its view get the
toggle and prompts; tests: round trip, wrong password, plain old backup restores, truncated and bit-flipped files,
empty password refused, nothing changes on any refusal; CHANGELOG entry in tester wording (no `**Migration:**` line
needed: no schema change); iOS Release simulator build and an emulator round trip, with a file made on one and
restored on the other.
