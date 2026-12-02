# CLAUDE.md

GainStreak: gym tracker (.NET 10, Avalonia 12) with a small social server. The code name is "GymApp" everywhere; use "GainStreak" only in user-facing text.

## Working rules (keep context small)
- Filter noisy commands (`2>&1 | tail -n 40` or `grep -E "error|FAIL|warning:"`); never print full logs.
- Read file ranges, not whole files; don't re-read files already read this session.
- Use subagents for broad searches and iOS/Android builds and tests: report pass/fail and first errors only.
- On "handoff", update `.claude/handoff.md` in place, max ~1.5K tokens: Goal, Done, Next, Key files, Decisions and gotchas, Commands.

## Commands
- `dotnet build`; `dotnet test` (server tests need Docker); `dotnet test tests/GymApp.Tests`
- `dotnet run --project src/GymApp.Desktop` (or `GymApp.TestBench`); server: `docker compose up -d && dotnet run --project src/GymApp.Server`
- Migrations: `dotnet ef migrations add <Name> --project src/GymApp.Data --startup-project src/GymApp.Desktop`; server: `--project src/GymApp.Server --output-dir Data/Migrations`
- After entity changes: `dotnet ef dbcontext optimize --project src/GymApp.Data --startup-project src/GymApp.Desktop --output-dir CompiledModels`
- The production server needs `migrate` run before deploying a schema change.

## Structure (details: `docs/ARCHITECTURE.md`)
Local-first app, social-only server: Core (rules, `AppClock`), Social, Contracts (wire), Client, Services (SQLite), App (shared UI), heads iOS/Android/Desktop. Only App, the heads and TestBench reference Avalonia; platform differences go through `IPlatform`.

## Conventions
- `AppClock`, never `DateTime.Now`. `FooViewModel` maps to `FooView`. Style tokens in `Views/GainStreakResources.axaml` / `GainStreakStyles.axaml`; reuse `SegmentedPill` for segmented toggles, and `ResponsiveGrid`.
- New social features need `Remote*` and `Local*` implementations.
- Keep Contracts compatible; don't raise `MinClientVersion` without asking. Desktop was presented and is done (2 December 2026): no desktop updates or releases unless the phones need it (it must still build: EF commands and TestBench use it).
- Every change covers iOS and Android, or says which is missing and where it's tracked.
- Version only in `Directory.Build.props` (`0.<phase>.<fix>`; features and migrations open a phase). User-visible changes go in `CHANGELOG.md` (tester wording, `**Migration:**` line). Commit subjects start with the version; commit or push only when asked.
- Phase specs: `docs/PHASE_*.md`; follow the current one.
- Checks: after a sub-phase, `dotnet build` + app tests; at phase end, full tests, Android build, iOS Release sim build, run and scroll both phones (note real-phone checks). Server, Contracts or head changes build and test at once. Test EF changes with an iOS Release build.
- After changing the iOS `Info.plist` or entitlements, delete `obj/<config>/net10.0-ios/<rid>/AppManifest.plist` and `nativelibraries/GymApp.iOS`.
