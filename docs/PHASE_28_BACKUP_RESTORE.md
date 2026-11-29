# 0.28.0: Backup and restore — spec for Claude Code

Version 0.28.0. From `docs/FUTURE_28_BACKLOG.md` section 1 (data safety). Phones only (the desktop is frozen). The
approved screen draft is `docs/mockups/PHASE_28_backup_restore.html` (and `.png`).

Workouts live only on the phone. The phones' own system backups already hold the app's data folder (iCloud Backup
includes Application Support on iOS; Android's Auto Backup is on), so a phone restored from its system backup gets its
history back. This phase adds a **file you keep**: moving to a new phone (also iPhone to Android and back), reinstalling
without a full phone restore, or keeping a copy before a risky change. The CSV export from section 1 is a later phase.

## Decisions (developer, 2026-11-29)

- **What a backup holds: this account only.** Its workouts, sets, PRs (adjustments), splits and their exercises, body
  data, calories, foods and food log, schedule, vacations, cardio, points history, badges and its settings (goals,
  theme, selected split, streak numbers). Never the password, the session token or the cached email. Other accounts
  used on the same phone are left out.
- **Where it goes: a file you save.** Back up opens the system's save screen and Restore its open screen, through
  Avalonia's `StorageProvider` (Files and iCloud Drive on iOS, the Storage Access Framework with Google Drive and
  Downloads on Android). Shared code; no automatic backups.
- **Restore replaces** this account's data on the phone with the backup's, after a confirm that shows both sides'
  counts. It can't be undone; **Back up this phone first** (on by default) saves the current data before replacing.
- **Which account:** the account the backup came from (the same server account, or the same username for an account
  with no server link), **or an account with no workouts yet**. Refused into another account with its own history, so
  two people's data never mix.
- Row position: the last row of Settings' APP group. Each phone names only its own system backup ("iCloud" on iOS,
  "Google" on Android).

## The file

- `GainStreak-<username>-<yyyy-MM-dd-HHmm>.gainstreak` ("Back up this phone first" adds `-before-restore`), so two backups never share a name and the save screen never asks to replace one: on iOS its "Keep Both" answer left the older file empty in the Simulator. Gzip-compressed JSON, `"format": "gainstreak-backup"`, a
  `formatVersion` (1), the app version, the **last applied app migration** (the schema the rows match), when it was made
  (UTC), the account (username, server user id), counts for the confirm, and the rows.
- Rows are written per table with their columns by name from the EF model, so a newer app reads an older backup (a
  column the backup doesn't have keeps its default) and nothing new needs a hand-written mapping.
- **A newer backup is refused:** its migration isn't one this app knows, so "Update GainStreak to restore this backup."
- Ids: built-in exercises, splits, split days and variants are seeded by migrations, so their ids are the same on every
  install and kept as they are. Rows the account owns get new ids on restore, and every reference to them is mapped.
  Gyms and cities come from OpenStreetMap or the server, so referenced ones travel with the backup and are matched by
  their OSM type and id on restore (an OSM gym also by its city), and added when missing. Custom gyms are the account's own.
- **Left out on purpose:** the live workout in progress, and everything the server owns or the app re-downloads
  (`SocialCache`, `SyncState`, friendships, blocks, invites). A test fails if a new table that points to `User` is
  neither backed up nor listed as left out.

## Restore

1. Read and check the file: a backup at all, not newer, the account rule. Nothing changes on a refusal.
2. Confirm: the backup's account, date and version, its counts next to this phone's (workouts, sets, weigh-ins), and
   how many workouts on the phone aren't in the backup.
3. Optionally save a backup of the phone first.
4. In one transaction: remove the account's rows, insert the backup's, update the account's settings. A failure
   leaves the phone as it was.
5. Then: the account's stats and check-ins are marked to upload (`SyncState`), and the session is refreshed so every
   screen reloads. Badges, points and streak come from the backup's own rows.

The last backup's date is kept per account in `backups.json` in the data folder (no app migration).

## Sub-phases

- **Part 1: the file and `BackupService`** (`GymApp.Services`): write, read and check, restore. Tests on the real
  migrations: a round trip into a fresh account and into the same account, custom splits and exercises remapped,
  OSM gyms and cities matched or added, the account rules, a newer or broken file refused and changing nothing, other
  accounts' rows untouched, the left-out tables, and every `User`-linked table covered.
- **Part 2: the screen**: `IPlatform.HasBackup` (phones and the TestBench), the Settings row and the Backup and restore
  sheet as drawn, with every state in the draft. `BackupViewModel` tests.
- **Part 3: checks**: CLAUDE.md "Checks, for every phase" (full tests, both phone builds, the iOS Release build for the
  Simulator, since restoring writes through EF on iOS), a round trip on the Simulator and the emulator, iOS to Android
  with the same file, and the changelog.

## Ground rules

- Do not commit or push unless the developer asks.
- `AppClock`, never `DateTime.Now`. Both phones: shared code; the pickers are Avalonia's on both heads, so nothing is
  head-specific beyond `HasBackup`. Say so in the report.
- No server change, no `Contracts` change.
