# Future: 0.28 backlog — data safety, live workout, beginner help, recap, social (all in 0.28.0)

**Status: in progress, all of it ships as one 0.28.0 update** (the developer's call, 29–30 November 2026: one version,
one changelog entry, commits named "0.28.0: …"). Done so far: the gym override layer (0b), backup and restore and CSV export (1),
drop sets (2a), per hand (2b), last time on the set (2c), quick swap (2d), add an exercise for today (2e), the Inbox badge (9), the training-day
reminder body (7), the lime checkboxes (10), and from the 27 November list the feedback cooldown and both bugs. A list of
approved ideas, in the order to build them. Not a phase
spec yet: before work starts, each item gets its design reviewed (drafted as options for the developer to pick from),
the items marked "open" get their design chosen, and this file is split into phase specs (`PHASE_<N>_*.md`). The
live workout updates (section 2) were first planned as 0.27.2 and now belong to 0.28.

Phones only (the desktop is frozen, CLAUDE.md "Desktop freeze"): gate anything the desktop can't show through
`IPlatform`, and don't build a desktop layout. The desktop only has to keep building and starting.

## Ground rules (when this becomes a spec)

- Do not run `git commit` or `git push`.
- Checks follow CLAUDE.md "Checks, for every phase". Every sub-phase that changes an entity also regenerates the
  compiled model (`dotnet ef dbcontext optimize ...`) and gets an iOS Release build for the Simulator (full AOT).
- Keep `Contracts` backward compatible: only add optional fields, never raise `MinClientVersion` above 0.21.0.
  `ClientContractTests` and `ClientVersionTests` must pass.
- Scrolling stays smooth: after each sub-phase that adds or changes a list or a long screen, scroll it on both phones
  (Release build) and check for stutter or lag (CLAUDE.md, "Checks, for every phase"). The new screens in this doc
  (backup, tips, recap, set rows with last-time text) are the ones most likely to need it.
- Use `AppClock`, never `DateTime.Now`. A new segmented toggle uses `Views/SegmentedPill`.
- Every user-visible change gets a `CHANGELOG.md` entry ending with a `**Migration:**` line when there is one. Commit
  subjects start with the version.

## Ruled out (don't add these)

Rest timer (no per-exercise timers, rest notifications or countdown, and a drop set does not "skip" anything), plate
calculator, RPE or reps in reserve, and the deload prompt. Supersets and import from notes are deferred, not part of
0.28 unless the developer says so (don't add a `SupersetGroup` or an import screen).

## 0. Gym data cleanup and the override layer (build first)

The gym list is a copy of OpenStreetMap, imported weekly on the server (`GymImport`, `OsmGyms`, served by `GET /v1/gyms`),
so it is only as fresh as OpenStreetMap: a closed gym stays until a volunteer removes it, and a new one is missing until
a volunteer adds it (example: Gym One 1 in Timișoara is at an old location that closed years ago, and its new location
is not listed). It matters beyond the map: a live workout is verified by being near a gym, so a missing gym means an
unverified workout and reduced points.

**Plan (decided): a read-only pilot in Timișoara, then a reviewed override layer, then the other cities.**

### 0a. Pilot in Timișoara (read-only, changes nothing)

- Fetch Timișoara's gyms read-only: from the public OpenStreetMap servers (Overpass), or from a list exported from the
  server if the developer provides one.
- For each gym, search the web (its site, Facebook page, listings) to check whether it still seems open and where it is
  now. Also look for well-known gyms missing from the list (the big chains and well-reviewed local gyms).
- Write a **review table** (a working file in `docs/`, for example `docs/GYM_REVIEW_TIMISOARA.md`, not committed until
  the developer has reviewed it): one line per gym with the status (still open, closed, moved, missing from the list,
  unsure), what was found, source links, a confidence level, and for a moved or missing gym its address and coordinates.
- Rules for the research: no copying from Google Maps or other sources whose terms forbid storing the data; coordinates
  come from an address lookup on OpenStreetMap's public geocoder (with its usage limits); anything not clear stays
  "unsure" and is never guessed. Small gyms with only a Facebook page are the weak spot; say so in the table.
- **Nothing in any database is changed in this step.**

### 0b. Review, then the override layer

**Built in 0.28.0** with the Timișoara lines: the `GymOverrides` server table, filled from the checked-in
`src/GymApp.Server/GymOverrides.json` by the `gym-overrides` command (Development applies it on start; production only
by running the command). Added gyms use negative ids with type Node, so the app needed no `Contracts` field and no
change. `gym-overrides` and the weekly import list the lines OpenStreetMap may have caught up with. Still open: the
exact pins for Alma Libre (B13) and Banu Sport (B12), and City of Mara (B14) once it opens in January 2027.

- The developer approves or rejects each line of the table.
- Approved changes go into an **override layer on the server**, not into the `OsmGyms` rows: the weekly import
  re-syncs `OsmGyms` by OpenStreetMap id and would undo a direct edit. The layer (a new server table, with a migration;
  names to be designed) can **hide** an OpenStreetMap gym (closed or moved), **rename** one (same place, new owner or
  name; it keeps the OpenStreetMap id, so past workouts keep pointing to the same gym; decided in the Timișoara review)
  and **add** a gym that has no OpenStreetMap id (new or missing). `GET /v1/gyms` applies it after the import data, so
  it survives every import.
- **When OpenStreetMap catches up** (the developer may fix gyms there too, `docs/OSM_EDITING_GUIDE.md`), an override
  must not double up: the import should report an added gym that now has an OpenStreetMap gym within about 50 m, a
  rename whose OpenStreetMap name now matches, and a hide whose gym is gone from the data, so the developer can drop
  that override line.
- Applied only through a reviewed change the developer can read first (a migration or an admin command like
  `migrate`), never by editing the live database by hand. Production changes always need the developer's go-ahead.
- **Contracts and the app:** an added gym has no `OsmType` or `OsmId`, so the gym record sent to the app needs an
  optional id of the server's own for these (additive, old builds ignore it and never call this endpoint anyway;
  confirm with the `server-compat-reviewer` agent). The app's local `Gym` (and the rule that a gym a `WorkoutLog`
  points to is never deleted, only deactivated) must handle a hidden gym and an added one, including a hidden gym that
  past workouts point to. Tests: the layer survives an import, a hidden gym leaves the box response, a renamed gym keeps
  its id with the new name, an added gym appears, and the app deactivates a hidden gym without deleting it.
- Both phones: the work is the server plus shared client code, with no platform-specific part.
- Attribution: the OpenStreetMap data stays under its license (credit it where the map credits it); the added gyms
  are the app's own data.

### 0c. The other cities

- If the pilot works well, repeat 0a and 0b for the other Romanian cities, biggest first (București, Cluj-Napoca,
  Iași, Constanța and so on), one review table per city. Each city goes through the same review before anything is
  applied.

### Not decided yet (ideas for later)

In-app **Report** buttons ("Closed", "Moved", "Wrong name") and an **Add a gym here** button feeding the same override
layer, promotion from several users' verified workouts, showing how long ago a gym was last edited, and loading more
countries on the server so the map is fast everywhere. None of these is in 0.28 until the developer picks them.

## 1. Data safety

Workouts live only on the device, so a lost phone loses all history. Build this right after the gym data cleanup (section 0), since it protects the most.

- **Backup and restore.** Back up the app's SQLite data (and the session settings that matter) to a file the user
  chooses, or to iCloud on iOS. Restore replaces local data after a clear confirmation. Open design points: what the
  backup contains (everything local: workouts, sets, PRs, body data, calories; not the account token), a format version
  so a newer app can read an older backup, and what happens when a backup is from a newer schema than the app.
  Restore must go through the same migrations as a fresh start and be tested against a database with every migration
  applied.
- **Export to CSV (done 7 December).** In the Backup and restore sheet: `sets.csv` and `workouts.csv` only (the
  developer's pick; body weight and food left out), shared together through the share sheet, kg plus an lb column for
  imperial users, UTF-8 with BOM, formula-safe text cells. Read-only, no schema change.
- **Encryption** (27 November list; decided 9 December, `docs/PHASE_28_ENCRYPTION.md`). **No user-facing encryption in 0.28.0**:
  a password option on backups was built and removed (too much for average users). The live database stays plain (the OS
  protects it; SQLCipher is no longer free for .NET). `BackupCrypto` and `BackupService`'s optional `password` stay, tested
  and unused by the UI, for Premium cloud backups or a later "protect this file" option.

## 2. Live workout updates

Order: drop sets (2a), per hand (2b), last time on the set (2c), quick swap (2d), then the requested live workout
changes (2e to 2m). Each is reviewed before the next starts. Read before changing anything: `LiveWorkoutCardView.axaml` and its view model, `LiveWorkout`,
`LiveWorkoutWatcher`, `SetLog`, `PrCalculator` (`SetKind`, `SetEntry`), `Exercise`, `UserDayExercise`,
`ExerciseBarSetting`, `Contracts/Shares.cs` (`SharedExercise`) and `SplitShareService`.

### 2a. Drop sets

A drop set is a lighter set done right after a working set on the same exercise, with no break between them.

- `SetKind` gains `Drop`. Stored as an int, so the app's SQLite needs no data change for existing rows; confirm the
  column type and the compiled model.
- A drop set's weight is lower than the set it follows. It is shown under that set in the live workout and in the
  workout history.
- **Counting rules (confirmed):** drops count toward volume and points like a working set, but **never toward PRs**
  (`PrCalculator` ignores `SetKind.Drop` for best-set and 1RM). Warmups keep their existing rules.
- **Built in 0.28.0, design A + C** (mockup `docs/mockups/PHASE_28_drop_sets.html`):
  - After a working set is logged with Next, a lime link **＋ Drop after set N** shows under the chips until the next
    set is logged or the card is moved by hand. When that set filled the exercise and the card moved on, the next card
    shows **＋ Drop after <exercise> set N** at its top; it picks that exercise again (the service keeps the card on it
    for drops) and **Done** goes back to the plan.
  - Drop mode: a "↓ —×—" chip after the chain, the weight prefilled `LiveWorkoutRules.DropWeight` (about 20% lighter,
    nearest 2.5 kg) with the previous set's reps as the hint, **Cancel** / **Log drop**, then **Done** / **Log drop**.
    At most `LiveWorkoutRules.MaxDropsPerSet` (3) per working set.
  - Stored as `SetKind.Drop` in the day's set order: a drop belongs to the working set before it. `SetService` refuses
    a drop that doesn't follow a working set or a drop, or a fourth in a row. No delete on the live card (as for other
    sets); the exercise page can remove one.
  - Counting: lifetime volume and reps badges (Heavy Lifter, Rep Machine) include drops; PRs, the weight badges,
    "Top set" and the exercise being filled don't. Points don't count sets at all, so nothing changes there.
- Tests: `PrCalculator` ignores drops; points and volume include them; a live workout with a drop set survives the
  app being killed and reopened (the `LiveWorkout` rule).
- **Migration:** none for drops (`SetLog.Kind` is stored as a string, so "Drop" is just a new value; the compiled model
  is unchanged).

### 2b. Per hand (unilateral exercises)

**Built in 0.28.0, design B** (mockup `docs/mockups/PHASE_28_per_hand.html`): one weight, Left and Right reps.
- **The switch:** "One side at a time" on the exercise's page, for any exercise, per user (`ExerciseBarSetting.OneSided`,
  null = the default by name, `PerHand.IsOneSidedByDefault`: one-arm, single-arm, one/single-leg, Bulgarian,
  concentration, Preacher Hammer Curl). It isn't on `Exercise`, so one user switching a built-in doesn't change it for
  another account on the phone.
- **Storage:** `SetLog.Reps` stays the reps that count, the **better side**; `RepsLeft` and `RepsRight` (both or
  neither) keep the sides. So PRs, points, volume, badges and "filled" needed no change: the set counts once, and its
  PR set is its better side.
- **Live card:** Left and Right share the reps half of the row (`RepsText` is the right side), Enter goes weight →
  left → right → log; chips "20 · 12/10", Last time "20 kg · L 12 · R 10". One side can be 0, not both.
- **Exercise page:** the reps column is Left and a "Right" line sits under each row. Switching on copies the typed reps
  to both sides; switching off keeps the better side. The check-in sheet shows the counted reps and keeps a set's sides
  while those are unchanged (no Left/Right boxes there; it's mostly the desktop's path).
- **Not done:** sharing. A shared split doesn't carry the switch (`SharedExercise.IsUnilateral` was the plan); the
  receiver gets the default by name. Do it with the next server work, with `ClientContractTests` and the
  `server-compat-reviewer` agent.
- **Migration:** app SQLite `PerHand` (`SetLog.RepsLeft`, `SetLog.RepsRight`, `ExerciseBarSetting.OneSided`), compiled
  model regenerated.

### 2c. Last time on the set

**Built in 0.28.0** (mockup `docs/mockups/PHASE_28_last_time.html`): the card's line is "Last time, set N:" for the set on
the card (the edited set while changing one; hidden for a drop), the "Beat it" hint is **option B** (a lime edge on the box
that beats it and a "↑ +2.5 kg on last time" tag, working sets only, `PrCalculator.Beats`), and the split day is read
from each date's `WorkoutLog.SplitDayId` (no migration; `PrCalculator.LastSession(sets, before, sameDay)`). The weight box
now starts from the same set of last workout (section 17); the card's line shows the PR instead.
The original notes follow.

Show what the user did last time, on the set they are about to log.

- No schema change. On opening an exercise in the live workout, load the most recent date before today that has
  `SetLog` rows for it, and match sets by kind and number: working set 1 shows last time's working set 1, and so on.
  A drop set compares to last time's drop; a per hand set compares left and right separately.
- Each set row shows "Last: 80 kg × 8" (or "Last: 20 kg · L 12 · R 10" for per hand).
- **Prefill:** the weight and reps fields start from that set. The user taps Log if it's the same or edits it.
- **"Last time" comes from the same split day** (27 November list). Push's Chest press and Upper's Chest press are
  different setups, so the last session is the last time *this split day* (the live workout's `SplitDayId`) did the
  exercise, falling back to the exercise on any day when this day has no history (and on a rest day's own workout).
  Today the sets don't record their day: decide whether to read it from that date's `WorkoutLog.SplitDayId` (no
  schema change; a date with no log, or two days logged, falls back) or to store the day on `SetLog`. The same rule
  feeds the card's "Last time" line, the prefill and the check-in's "Use last time".
- **"Beat it" hint:** optional, a quiet nudge when the entered weight is higher, or reps higher at the same weight,
  than last time. Reuse `PrCalculator`'s comparison, not new maths. No hint when there is no history.
- No history for the exercise: nothing is shown and the fields behave as today.
- Tests: matching by set number when the counts differ (last time 4 sets, today's plan 3), a skipped exercise, a
  warmup set not matching a working set, and the date lookup across a vacation or a gap.

### 2d. Quick swap

**Built in 0.28.0** (mockup `docs/mockups/PHASE_28_quick_swap.html`, option **A**: "⇄ Swap" under "Skip for now"). The swaps
are `LiveWorkout.SwappedExerciseIds` ("planned:replacement" pairs; migration `QuickSwap`), and `WorkoutService` puts the
replacement in the planned exercise's slot for that date's latest live workout, so the plan, the ring, the check-in, the
log's filled count, points and the streak all count it. The picker is the rest day's in one-pick mode, opened on the
swapped exercise's muscle group, with exercises already in the workout dimmed. The replacement keeps the planned warm-up
and working sets; sets logged before a swap stay on their exercise; "Instead of X · Undo" until the replacement's first
set; swapping back to the planned exercise undoes it. A later live workout the same day starts without the swaps.
The original notes follow.

Replace an exercise mid-workout (machine taken) without editing the split.

- A "Swap" action on the current exercise in the live card opens the exercise picker (the same one used to pick a rest
  day's exercises).
- The swap is **for this session only**: the split and `UserDayExercise` rows are unchanged. The sets logged from then
  on belong to the new exercise.
- `LiveWorkout` must remember it so it survives the app being killed: a new nullable column that maps the planned
  exercise id to the replacement (for example `SwappedExerciseIds`, like `SkippedExerciseIds`). Rules to settle in the
  design review: what happens to sets already logged on the original exercise (kept on it), whether the replacement
  inherits the planned warmup and working set counts (yes, by default), and whether a swap can be undone.
- **Design: open.** Decide where the Swap action lives in the card and what the list looks like; draft options before
  building.
- **Migration:** app SQLite (`LiveWorkout`), plus regenerate the compiled model.

### 2e. Add an exercise for today only

**Built in 0.28.0** (mockup `docs/mockups/PHASE_28_add_exercise.html`, option **A**: a dashed "＋ Add exercise for today"
row at the end of the exercise list). `LiveWorkout.AddedExerciseIds` (migration `AddedExercises`); `WorkoutService` puts
them after the planned exercises for that date's latest live workout (swaps apply to them too), with their planned sets
from the user's first day that has them, else 3 working. The picker is the rest day's, several at a time, with the
points line; "added today" in the list, ✕ until the first set. Up to 12.
The original notes follow.

- In the live workout, an "Add exercise" action opens the exercise picker and adds the exercise to **today's workout
  only**; the split and `UserDayExercise` rows are never changed. It sits next to "Swap" (2d) in the same menu, and uses
  the same session record on `LiveWorkout` (a new nullable column, for example `ExtraExerciseIds`, like
  `SkippedExerciseIds`, so it survives the app being killed).
- Sets logged on it are normal sets: they appear in history, PRs, volume and points like any other.
- **Counting (decided):** an added exercise **changes the percent**. It is added to the plan's totals, so the ring, the
  Live Activity percent and the points' share of exercises done (`FilledExercises` over `TotalExercises`, the 50% and
  70% thresholds) all include it. Consequence to design for: adding an exercise and not finishing it lowers the share,
  so it can lower the points; show this in the Add exercise sheet in one line.
- **Migration:** app SQLite (`LiveWorkout`), plus the compiled model.

### 2f. Warm-up sets count in the progress

- Warm-up sets count toward the progress of every exercise, in the live workout (the ring, the "N of M" text and the
  chips) and in the Live Activity and the live notification (the ring, percent and set count). Today they are left out.
- Planned warm-ups come from `UserDayExercise.WarmupSets`; a warm-up that was not planned but was logged counts too.
- **Points are not affected (checked in the code):** the ring and the Live Activity show the share of planned **sets**
  done (`LiveWorkoutRules.SetProgress`, working sets only today). Points use a different number: the share of
  **exercises** with their sets filled (`PointsCalculator`, `FilledExercises` over `TotalExercises`: half points from
  50%, full from 70%). Counting warm-ups in the ring changes only what the ring and the island show.
- iOS (`GymApp.iOS.LiveActivity`, Swift) and Android (the ongoing workout notification) both change; the app side is
  `LiveWorkoutWatcher` and `LiveWorkoutRules`.

- **Built in 0.28.0:** `LiveWorkoutRules.SetProgress` counts planned warm-ups and unplanned logged ones; a filled exercise
  counts its whole plan. Shared code, so the iOS Live Activity follows with no Swift change. **Home arc (changed 2 December, replaces option C of
  `docs/mockups/PHASE_28_set_ring.html`):** it counts exercises again and fills only when an exercise is completed
  (see 2j); the Live Activity and the Android notification keep counting sets, warm-ups included. **Android:** `AndroidLiveActivity` (an
  ongoing notification, channel `workout_live`) is the counterpart of the Live Activity, drawn in
  `docs/mockups/PHASE_28_live_notification.html`, fed by the same `LiveActivityState`. **Not done:** the mockup's
  "Finish workout" action (finishing needs the app's own flow, so tapping opens the app instead).

### 2g. Live Activity ring: cut off, and a little more visible (iOS bug fix)

- On the full (expanded) Dynamic Island the progress circle is slightly cut off. Fix the layout in the widget
  extension (`GymApp.iOS.LiveActivity`): give the ring room inside the island's expanded region, and check the compact
  and minimal presentations and the Lock Screen at the same time. Check it on a real iPhone with and without a Dynamic
  Island, and with the largest text size.
- **A little more visible** (27 November list): the percent ring in the Live Activity and Dynamic Island is too faint.
  Give it more contrast against its track or a slightly thicker stroke, in light and dark, in the same pass as the
  cut-off fix since it's the same view. Draft it first.
- Android: check the ongoing workout notification's progress for the same cut-off and the same faintness, and match it.
- **Built in 0.28.0** (draft: `docs/mockups/PHASE_28_activity_ring.html`): the ring is inset by half its stroke so nothing is
  clipped, the stroke is 6 pt expanded, 3 pt compact and minimal, 7 pt on the Lock Screen, and the ring's track is 34%
  white. Checked only as a rendered ring and a Swift build; the island itself, a phone without a Dynamic Island and the
  largest text size are in `docs/REAL_PHONE_CHECKS.md`. Android's progress bar is drawn by the system (no ring), so
  nothing to match there. A tap on the Live Activity or the Android notification opens Home (`gainstreak://open/live`,
  `WidgetTarget.LiveWorkout`).

### 2h. Starting a workout opens at the top

- When a workout starts, the live card's page shows its top (scroll position reset to the top), not wherever the
  previous screen was left. Applies to both phones; shared view code in `GymApp.App`.
- **Built in 0.28.0:** `HomeViewModel.LiveStarted` fires once the card is up (every start goes through `StartAsync`: the button,
  the day picker and the widget's Start control); `HomeView` scrolls `MainScroll` to the top after layout. Checked on
  the Android emulator from a scrolled-down Home; the iOS Simulator wasn't run.

### 2i. No streak line during a live workout

- The Home streak card shows a line about logging a workout to keep the streak ("Log today's workout to keep your
  streak.", "Do *workout name* today to keep your streak.", "Work out today to keep your streak.", and the other
  `StreakNote` texts in `HomeViewModel`, shown in `HomeView.axaml`). It appears in the card with the progress ring while
  a live workout is open, where it makes no sense.
- While a live workout is open (and during a live cardio session, 2k), **hide that line** (`StreakNote`); it comes back
  when the session ends. The streak count itself stays. Both phones, shared view code.
- The text under the set chips ("Tap a logged set to change it.") is **not** part of this and stays.
- **Built in 0.28.0:** `HomeViewModel.ShowStreakNote` (note set, no live workout, no cardio card) drives the line's visibility in
  `HomeView.axaml`. Checked on the Android emulator during a live workout; the iOS Simulator wasn't run, and the
  cardio case is covered by the same property but wasn't seen on screen.

### 2j. Ring animation after logging a set

- After logging a set, or finishing an exercise, the page scrolls up a little so the progress ring (the semicircle in
  the live card's header) is fully visible, and then the ring plays its fill animation to the new percent. If the ring
  is already visible, only the fill plays.
- Respect the phone's "reduce motion" setting (no scroll animation, the ring just updates). Keep it short and smooth:
  see the scrolling check in the ground rules. Both phones; shared view code, with the platform's reduce-motion flag
  read through `IPlatform`.
- **Built in 0.28.0 (draft: `docs/mockups/PHASE_28_ring_after_exercise.html`, approved 2 December):** the ring counts
  exercises and only an exercise completing moves it. `LiveWorkoutCardViewModel.ExerciseCompleting` (the saved set raises
  the filled count) makes `HomeViewModel` hold the arc (`HoldingFill`); `HomeView` eases the page to the top (420 ms
  ease-out), then `ReleaseFill` lets the arc's 0.7 s transition play. Reduce motion (`IPlatform.ReduceMotion`: iOS
  `UIAccessibility.IsReduceMotionEnabled`, Android animator duration scale 0) jumps instead. Other sets move nothing.

### 2j-b. Badge unlocks wait for the workout to end (1 December request)

- **Built in 0.28.0:** `MainViewModel.PresentBadgeNewsAsync` holds while a live workout or a cardio session is open (the
  unlocks stay unseen in `EarnedBadge.SeenAt`). `HomeViewModel` calls `PresentBadgeNewsAfterSessionAsync` when the workout
  or the cardio ends: it runs the badge check first, so the workout's own badges join the same sheet, then shows the
  existing unlock sheet (`BadgeUnlockViewModel`: Next between badges, Done on the last). Any other screen change also
  retries, so nothing is lost if an end path is missed. Both phones, shared code. Not checked on a phone yet.

### 2n. Workouts across midnight (2 December request; decided and built 8 December, see `docs/PHASE_28_midnight.md`)

- **Done (phones, shared code):** a session belongs to the day it started and stops only after 4 hours (no midnight cut; cardio too); the Live Activity/notification end time follows; the missed-day choice for the start day waits while its session is open. Tests added. Not checked on a phone yet. The notes below are the original request.

- **Today:** a live workout can't run across midnight. `LiveWorkoutRules.StopAt` ends a session at 4 hours or at midnight,
  whichever is first (`MustStop`, `StopsAtMidnight`; `LiveWorkout.AutoStop` is "Midnight" or "FourHours"), and the stop
  note says so. A workout started at 23:00 therefore ends at 00:00 (an hour in), not at 03:00, and a session that ends at
  midnight is saved on the day it started. Real use: a late session that starts at 23:00 and ends at 01:00 is cut in two
  or cut short.
- **Needs rethinking, nothing decided.** Things to settle first: which day the workout belongs to (the day it started, the
  day it ended, or the day most of its sets fall on); how that fits the streak and rest-day rules (`StreakCalculator`),
  the 2-day client date check (`ClientDates`), points and `PointsCalculator`, the daily check-in log (`WorkoutLog.Date`
  and `SetLog.Date` are one date each, today's sets are found by date), the same-day "last time" and the swap and add
  rules that read "that date's" live workout, the Live Activity and Android notification end time
  (`LiveActivityState.EndsAt`), the cardio timer (same stop rule), reminders at night, and a workout that spans a
  split day change (Push at 23:30, Pull from 00:00). Draft the options before any code.
- Both phones; shared rules in `GymApp.Core`, plus the stop note in `HomeViewModel`.

### 2k. Cardio as its own live session

- **No more automatic cardio.** Finishing a workout no longer starts cardio by itself. A **Start cardio** button is
  offered instead: on the finished-workout screen, and also in the card with the progress ring, so cardio can be
  started **on its own, without a strength workout**.
- Starting cardio turns the live screen into a **live cardio session** with only the timer (no exercises, no ring).
- **Live Activity and notification for cardio:** a new Dynamic Island (compact, expanded and minimal) and Lock Screen
  layout showing the timer and a cardio label, and the Android ongoing notification for cardio. New design: draft
  options for the developer to pick from before building. Pass the session kind (workout or cardio) to the activity;
  keep the existing workout layout unchanged.
- Gym verification, pausing when the user leaves the gym, resuming when they return, and saving stay as they are in
  Phase 18.2.
- **Counting (decided):** a cardio-only session is **not** a workout, so on a training day it adds no streak day and no
  workout points. On a **rest day** it counts: it **increases the streak** (adds a streak day) and **gives cardio
  points** for it. Work out how this fits the rest-day rule (0.18.1: a rest day already keeps the streak alive without
  adding), the "Double Up" badge, the points calculator (`PointsCalculator`) and the streak rules (`StreakCalculator`),
  and test: cardio on a rest day adds one streak day and cardio points; cardio on a training day with no workout adds
  neither; cardio after a workout behaves as today.
- Cardio after a strength workout (the "Double Up" badge, Health export of both sessions) must still work.
- **What the code does today (read 2 December, before building):**
  - `CardioService.StartAsync` refuses without today's `WorkoutLog` ("Log the workout first."), copies the gym only when
    that log was `Verified`, and `FinishAsync` saves the minutes onto the log (`WorkoutService.SetCardioForTodayAsync`).
    Points come from the log's minutes (`CardioRecord`, `PointsCalculator.CardioPoints`: +1 per 10 minutes, at most +3),
    and the `CardioSession` itself keeps `SavedMinutes`.
  - So a cardio-only session needs a decision on **where its minutes live**: a rest day's session would create the day's
    log (an "extra workout" log, as "Log extra workout" does today, which is what adds the streak day), while on a
    training day with no workout the minutes can stay on the `CardioSession` only (no log, no streak day, no points) and
    attach to the day's log if the workout is logged later that day. Without a workout there is also no verified gym to
    check against, so a cardio-only session starts **unchecked** unless the phone is at a known gym (decide: check the
    position once at the start, or leave it unchecked).
  - `LiveWorkoutRules.MustStop` (4 hours or midnight) applies to cardio as it does to workouts; see 2n.
- Drafts for the screens, the Live Activity and the Android notification: `docs/mockups/PHASE_28_cardio_session.html`
  (made 2 December; pick one option per section before building).

**Built in 0.28.0 (2k):** counting rules (`WorkoutLog.CardioOnly`, migration `CardioOnlyLog`, rest-day rule, no workout
points, 10-minute minimum, earlier cardio attached to the workout's log); the three Start cardio buttons (A1a, A2a, A3a);
the kept after-workout prompt in sky blue; the B2 timer (streak above, 10/20/30 bar, centered labels); iPhone Live
Activity C2 (`gs_live_activity_show_cardio`, sky runner in a three-step ring); Android D1 notification with Pause /
Resume / Finish cardio buttons (`CardioNotificationActions`, `MainActivity.CardioActionExtra`).
**Not done / not verified:**
- Android (emulator, 2 December): the notification's Pause, Resume and Finish cardio work, Finish also with the app's
  process killed. iPhone Simulator: Skip on the after-workout prompt then shows the waiting badges.
- A day's sessions add up on its log (a second session used to replace the first one's minutes).
- Not seen: the left-the-gym state, a session over 1 hour, the rest-day lime button, scroll checks.
- The Live Activity ring and points only update while the app runs (each minute); in the background they stay at the last
  state, the timer keeps counting. No island layouts seen (the simulator is an iPhone 17e): only the Lock Screen.
- Android buttons open the app to act (the timer lives in the app); from a closed app the action waits for Home to load.
- Left-the-gym Live Activity wording is simple ("Left the gym" / "Paused"); no separate Save button on iPhone.

### 2l. Estimated time left (27 November list)

- Show roughly how long the rest of the workout takes, for example "About 35 min left".
- **Open:** what it's based on (sets left × the user's own average time per set from past live workouts, from
  `LiveWorkout` start and end times and the sets logged; a fixed guess per set until there's history), whether drops
  and warm-ups count, and where it shows (the live workout card, the Live Activity, the Android notification). Draft
  the options first.
- No schema change expected. Both phones; the Live Activity and the notification are each head's own code.

**Built in 0.28.0** (draft `docs/mockups/PHASE_28_time_left.html`, chosen 2 December: the pill in the ring, the
user's own pace, also on the Lock Screen under the timer and in the Android notification; `TimeLeftRules`).

### 2m. Live workout: both-phones and checks

- Every item from 2e to 2l is checked on both phones (CLAUDE.md "Both phones, every change"); the iOS-only ones are
  2g and the Swift side of 2f and 2k, with an Android notification counterpart named in each.
- Scrolling check on the live workout card after 2h and 2j, on a Release build.

## 3. PRs count per session (rule change)

**Built (2 December 2026), phones not yet checked.** Design: `mockups/PHASE_28_pr_per_session.html`. Chosen: the tag in
the live exercise list (yellow pill, Y1), nothing extra when finishing early (Home's Recent PRs), no previous sets in
the live workout, and on the phones' exercise page the order Personal record (compact), Weekly stats, Today's sets,
Last time, without Top set per session (this replaces "previous sets under the PR card" below). A session is a calendar
day until 2n is settled. Badge thresholds unchanged.

Today `PrCalculator.Compute` replays every working set in order, so two sets in one session can each be a PR. The new
rule:

- **A PR is the session's best set against the best of all earlier sessions.** Order the sets of an exercise by
  session (date). Within a session only the **best set** counts (the existing `Beats` rule: heavier weight wins; at the
  same weight, more reps wins). It is a PR only if it beats the best set of every **previous session**.
- **At most one PR per exercise per session.** If two sets in a session both beat the last session, it is still one PR
  (the session's best set). A heavier or longer set later in the same session raises that session's PR value without
  adding a second PR.
- A first set that is lower than a later set in the same session never makes the later set an extra PR.
- Warm-ups (and drops, from 2a) still never count. Manual PR adjustments (`PrAdjustment`) are applied before the day's
  sets, as now, and a session on the adjustment's date is compared against it.
- The first session of an exercise is the baseline (one baseline entry, its best set).
- **Live workout (decided):** a PR is shown **only when the exercise is finished** (or when the workout is
  finished), using the session's best set for that exercise, so it appears once per exercise per session. It does not
  pop up on a set while the exercise is still being done.
- **What changes in the numbers:** PR history is computed from the sets, so existing history recalculates by itself
  and past same-session "extra" PRs disappear. Check everything that counts PRs: the PR list, points for PRs (if any),
  the badges PR Breaker and PR Week, the weekly recap and the friend stats. The Phase 25 re-earn-from-history run
  (section 4) recalculates badges once, so users don't lose or gain them silently.
- Tests: two improving sets in one session = one PR; a higher set later in the same session keeps one PR; a set that
  only beats an earlier set of the same session is no PR; ties; manual adjustment; first session baseline.
- **Previous sets under the PR section** (27 November list). On an exercise's page, move the list of previous sets
  ("Last time") so it sits right under the Personal record card. Open: the exercise page only, or the live workout's
  exercise view too. Done with this section since both touch the PR card. Shared view (`ExerciseView.axaml`); the
  desktop keeps building, its layout isn't checked.

## 4. Leg and upper-body badges (Phase 25 update)

**Built (2 December 2026), phones not yet checked.** Design: `mockups/PHASE_28_leg_badges.html` (all its picks) and
`mockups/PHASE_28_quadzilla_footprint.html` (F2). Core is upper body; the built-in Deadlift counts as a leg lift in the
weight badges only. Ground Shaker 8 / 70 / 600 / 2,000 t, Tree Trunks 2 / 3 / 4 / 5×, Quadzilla 200 kg; Light Weight,
Baby! is upper body only. **Changed from the text below:** the recount clears only the badges whose rules changed
(`BadgeCatalog.RecountedIn028`), marked done by a `BadgeEvents` row (no migration), and its sheet lists what changed.
The weigh-in cutoff is `User.CreatedAt`, moved earlier by the server's new `MeResponse.CreatedAt` and by a restored
backup. Open: real-phone checks, the server deploy.

A person who leg-presses 200 kg would fill most strength badges instantly, so leg lifts get their own badges with much
higher weight thresholds, and the existing strength badges count the upper body.

- **Muscle groups:** legs = Quads, Hamstrings, Glutes, Calves; upper body = Chest, Back, Shoulders, Biceps, Triceps,
  Forearms; Core goes with the upper body. Open: confirm this split and where Core belongs.
- **Separate badges** with their own name, their own leg-themed artwork and their own thresholds, for the badges that
  depend on weight: Heavy Lifter (lifetime volume), Bodyweight Club (a multiple of body weight in one set) and Triple
  Digits (100 kg in one set). Heavy Lifter, Bodyweight Club and Triple Digits are the ones to split (confirmed). Still to
  choose: the leg names and thresholds (draft a proposal for the developer to pick from, with the thresholds much
  higher than the upper-body ones). Count-based badges (Century,
  Rep Machine, Exercise Explorer) stay as they are.
- Existing badges keep their ids (never renamed, they are sent on the wire); the leg versions are new ids. The
  upper-body versions count only upper-body exercises, so their progress changes.
- **0.28 launch: re-earn from history.** On the first start of 0.28 the app clears earned badges and recalculates them
  from the logged sets with the new rules, with the one "You earned N badges from your history" sheet and no unlock
  sheets. No other user data changes. It runs once (a stored flag), per phone.
- **Weigh-in Habit counts Health weigh-ins, but only from when the user started using the app.** Today (0.27.1)
  Weigh-in Habit skips every weigh-in imported from Apple Health (`WeighIn.FromHealth`), so a smart-scale user gets no
  credit. Change it: weigh-ins imported from Health **count**, but only those dated **on or after the day the user
  started using the app**. Weigh-ins from before that day never count, so a user who shares their whole Health history
  (or whose last weeks of weigh-ins are imported on first connect) doesn't get the badge from past data; it starts
  from that point on.
  - **Cutoff (decided):** the local date the user first started using the app on this account
    (`User.CreatedAt`, as a local date), not the day Apple Health was connected. A
    restore from backup (section 1) must keep the original cutoff, so a new phone doesn't reset it or let the old
    history count.
  - Weigh-ins typed in the app always count, as today. A weigh-in typed on a day that already has an imported one
    replaces it (existing behaviour), and then counts as typed.
  - **Bodyweight Club** keeps using the latest weight (typed or from Health) as the body weight for its multiple;
    that is a value, not a count, so the cutoff doesn't change it (decided).
  - Applies to both phones: `FromHealth` covers Apple Health (iOS) and Health Connect (Android, Phase 23); the rule
    lives in shared code (`BadgeInputs`, `BadgeEvaluator`, `BadgeCatalog`), so one change covers both.
  - The 0.28 re-earn-from-history run uses this rule, so an existing user's Weigh-in Habit is recalculated once.
  - Tests: a Health weigh-in before the cutoff doesn't count, one on the cutoff day does, an imported flood of past
    weeks adds nothing, a Health weigh-in after the cutoff counts, a typed weigh-in always counts, and the weeks-in-a-row
    logic still breaks on a missing week.
- Friends see badges through the server: new badge ids are additive (old clients ignore unknown ones), but confirm
  with the `server-compat-reviewer` agent, and plan what a friend on an older build sees.
- Both phones; shared code and the badge artwork (new leg glyphs in the badge set).

## 5. Beginner help (free, no premium plumbing)

Free: the beginner basics are what bring people in, so none of this is paywalled. Deeper analysis is premium (see
`FUTURE_PREMIUM.md`). Phones only. Read the existing live workout card, `SplitService`, and the built-in exercise list
before designing; every item below needs its design drafted as options first.

- **"Build a workout" button.** Pick a goal or muscle groups and how much time there is, and the app builds a workout
  from the built-in exercises (a few per muscle group, compound lifts first, a sensible number of sets). The result is
  a one-off workout or a new split day the user can edit, like the existing hand-picked workout for a rest day.
  Rules-based, offline, no schema change expected. Open design: the inputs (muscle groups, time, equipment), and how
  it avoids repeating the same workout every time.
- **Tips and form tips (text).** Short written cues per exercise (setup, the common mistake, breathing) on the
  exercise in the live workout and the exercise detail, plus general tips on a Tips screen. Built-in exercises only;
  stored as app content, not on the server. The animated GIFs are separate (premium, see `FUTURE_PREMIUM.md`).
- **Weight increase hint from a rep range (basic).** The user picks a rep range for an exercise (for example 8 to 12);
  when every working set reaches the top of it, the live workout suggests adding weight next time (a fixed step such
  as 2.5 kg). A hint only, never applied automatically; no history beyond the last session. The deeper versions
  (plateau detection, trends) stay premium. Pairs with "last time on the set" (section 2). Warmups are ignored and
  drops never count.
- **Rest guidance as a tip, not a timer.** The rest timer is ruled out (see above). A static line on the exercise
  ("heavy lifts: 2 to 3 minutes, lighter work: about a minute") is just a tip and is allowed; it has no countdown, no
  notification and no Live Activity change.

## 6. Weekly and monthly recap

**Design approved 4 December** (`docs/mockups/PHASE_28_recap.html`, draft v9). It replaces what this section said
before where they differ: the muscle map comes first and counts exercises; a workouts ring, not volume, is the
headline; friends' points and badges share one card; workout names are saved with each log (a migration). The weekly
recap is free except the muscle map; the **monthly recap is Premium**; both are free until Premium launches
(`FUTURE_PREMIUM.md`). Build order: the weekly recap (done), its share image (done 7 December: the map version from
draft section 7 while `RecapViewModel.HasMuscleMap` is true, the plain S2 after; shared from the recap page and the
Monday card), then the monthly recap and its image.

The deeper insights (overload suggestions, plateau detection, per-muscle volume, trends, year in review) are premium,
see `FUTURE_PREMIUM.md`. The free insight is the recap.

- **Weekly and monthly recap.** A summary of volume, PRs and streak for the week or month, shareable as an image
  through the share sheet. Pure rules in `GymApp.Core` over `SetLog` plus an image drawn by a control, like
  `QrCodeView`; no server involvement. Warmups are ignored; drops never count toward PRs. Pairs with the PR card
  below, so build the image drawing once.

## 7. Training-day reminder body (small, no schema change)

**Built in 0.28.0** (4 December).

The reminder that tells the user to go to the gym (the "Training day" reminder, `ReminderPlanner.Training` in
`GymApp.Services`, scheduled by both phone heads) has a new body.

- **Today:** title "Today is *workout name*" (or "Training day" when there is no name), body "Check in when you've
  trained to keep your *N*-day streak." (or "...to start your streak.").
- **Title: unchanged.** It stays "Today is *workout name*" (and "Training day" when there is no name).
- **New body:** "You still have time to train today, go to the gym and start your workout!"
- **The streak line is dropped (decided).** The body is just the new sentence; the reminder no longer says how long
  the streak is, and the `StreakDays` text is no longer used by this reminder.
- The wording lives in the shared planner, so iOS and Android change together; nothing in a head needs editing.
  `ReminderPlanner` tests that check the body text must be updated.
- The "Missed day" reminder ("Your streak is at stake") and "Welcome back" are unchanged.

## 8. Social (changed 9 December; no server change)

Reactions, nudges and weekly friend challenges were drafted and **not liked**: don't build or propose them. Sharing a PR
as a card is built (a0d6c03); a "send to a friend" version stays an optional later idea.

Chosen instead: a **friend page** and **"trained together"** (same gym, same day, last 30 days). Spec:
`PHASE_28_SOCIAL.md`, mockup `mockups/PHASE_28_social.html`. **Built (10 December, phones)**; scrolling not yet checked on a real phone.

## 9. Inbox badge shows only after opening the Inbox (bug fix)

The red number next to Inbox (the sidebar on the desktop, the app bar on the phones) must show for any new
notification, not only after the user has opened the Inbox once.

- **What happens today:** `InboxService.UnreadCount` is 0 until something calls `GetAsync` or `RefreshUnreadAsync`
  (`GymApp.Services/InboxService.cs`). It is refreshed only from a few places (`HomeViewModel` after some loads,
  `FriendsViewModel` after accepting, `MainViewModel` on a friend push), and `SessionService.Changed` resets it to 0.
  So a request or notification that arrives while the user is on another screen, or right after sign-in, shows no number
  until they open the Inbox.
- **Wanted:** refresh the count (a) right after sign-in and on app start, (b) when the app returns to the foreground
  (iOS and Android both), (c) after each social sync and each Friends, Home and Leaderboard load, and (d) on a slow timer
  while the app is open (about every 60 seconds, paused offline). A push for a friend event refreshes it at once
  (already done for Phase 22 pushes; check it also covers a request that is accepted or declined).
- **Rules:** the refresh only reads and sets the number (no marking as seen); an offline refresh leaves the last number
  alone instead of clearing it; opening the Inbox still clears it with `MarkAllRead`. Keep it cheap: one inbox read per
  refresh, never on every scroll.
- **Both phones and the desktop:** the count lives in shared code, so the foreground hook is the only per-head part
  (`IPlatform` or the existing lifecycle seam). Tests in `InboxServiceTests`: count appears without a prior `GetAsync`
  of the screen, survives an offline refresh, and goes to 0 after `MarkAllRead`.

## 10. Look and feel

- **Checkboxes: lime with a check animation (done 7 December, option A of `docs/mockups/PHASE_28_checkboxes.html`).**
  One app-wide CheckBox theme (`Views/GainStreakCheckBox.axaml`, included in `GymApplication.axaml`, so every current
  and future checkbox gets it): a 22 pt filled lime square with a black tick, grey outline when off (`CheckBoxLine`),
  fill fading in 120 ms and the tick drawing itself in 180 ms; no animation with the phone's reduce-motion setting
  (GymApplication gives each CheckBox the `reduceMotion` class). The draft's 8% pop was left out so already-ticked
  boxes never replay it when a screen opens. Light and dark, both phones (the desktop gets it too).
- **Shorter loading screen at opening** (30 November). The splash after a cold start stays up too long. Measure where
  the time goes first (Avalonia start, the database migration and compiled model, `AppStartup.PrepareAsync`, Home's
  first `RefreshAsync` with its server calls), then show Home as soon as local data is ready and let the social parts
  fill in after. Both phones, checked in a Release build (a Debug build starts much slower).
  - **Measured 7 December** (`StartupTrace`, "[startup]" lines in the simulator log and logcat; Release builds with an
    unreachable server so the saved sign-ins were kept). iPhone sim, splash to Home: 1.6-2.4 s, of which the server's
    sign-in check 0.3-0.5 s even with no network (on a real network a round trip to a server that may be starting up,
    up to the 10 s timeout), opening the database 0.2 s, the migration check 0.15-0.3 s, building the main screen
    0.5-0.75 s, Home's first draw 0.3-0.6 s. Android emulator: process to splash 1.6-2.9 s, opening the database
    1-2.5 s, the migration check 1.2-1.8 s, points backfill 0.45-0.8 s (Home not measured: the emulator had no account).
  - **Done 7 December:** (1) the phones sign in from the account marked with the saved token without waiting for the
    server; `AccountService.ConfirmRestoredAsync` asks the server once Home is up and refreshes the account, shows the
    offline line, or signs out as a session that ended (the desktop still waits, as before). (2) The migration check is
    skipped when the database file carries this build's stamp (`AppStartup.SchemaStamp` in SQLite's `user_version`,
    written after a migration finishes, so a file put back from another version is still migrated). Measured after:
    iPhone sim Debug splash to Home 1.1-1.4 s (2.5 s before; the server check is gone from the splash, the migration
    skip saves about 0.2 s). On Android the skip saves almost nothing: most of the "migration" time was EF's one-off
    setup on the first query, which now lands on the points backfill (3.4-3.9 s in a Debug build) instead.
  - **Next, in this order** (suggested 7 December; measure each with the `[startup]` lines):
    1. **Start EF's setup at the very beginning (Android's biggest win).** Its one-off first-query setup costs 3-4 s
       on the Android emulator (Debug) and starts only after the splash. Kick it off on a background thread as the app
       opens (or find which part costs, e.g. loading the compiled model), so it overlaps Avalonia's start (1.6-2.9 s
       on Android) instead of following it. Small change.
    2. **Build Home's screen while the splash is up.** The UI thread is idle during the database work: create the
       main screen and Home's layout then, and fill in the data when it's ready. About 0.5-0.75 s on the iPhone sim,
       likely more on real phones.
    3. **Build Home's cards below the first screen after it shows.** Home's layout is about 1,700 lines and most of
       it is off screen at first; building it just after the first frame shortens the first draw (0.3-0.6 s on the
       sim). Bigger change: only if 1 and 2 aren't enough.
    4. **Measure on real phones** (Release). The iPhone sim runs on a fast Mac and the emulator is slower than most
       phones; neither stands in for the real thing. iPhone via the free-account install script; an Android phone
       needs its data backed up first. Also measure Home on Android Release once a device has an account on a server
       it can reach.
    5. **Record slow starts for testers** (the developer decides: it changes what the error report contains). One
       line in `errors.log` when a cold start takes over about 4 s, with the `[startup]` steps, so feedback reports
       show where testers' phones spend the time.
    - Later: a custom startup profile for the Android Release build (profiled AOT) may cut the time before the
      splash; needs a real-device run, so after 1 and 2. If startup gets fast enough, decide whether the loading
      animation below is still worth it.
    - Don't install an Android Release build over the Debug one: the install uninstalls the app first and wipes its
      data (7 December).
- **A small animation while the app loads** (30 November; done 8 December, option B of
  `docs/mockups/PHASE_28_loading.html`, as the developer refined it). `SplashView` (the app's first view, shared by both
  phones; the native iOS and Android splash stays still) draws the flame in a 1.7 s loop: a lime line (4 pt, thinner
  than the logo's) climbs both sides from the bottom over a dim outline and meets at the tip, the small yellow core is
  there from the start, then the amber and the orange-red grow out from the middle (a clipped ellipse and scaled
  shapes, animated by size in `SplashView.axaml`), with no black tile. Reduce Motion (`IPlatform.ReduceMotion`) shows
  the finished flame still (set in `SplashView.axaml.cs`). The native screens match: iOS `LaunchIcon@3x.png` is the bare
  flame on transparent, Android 12+ uses `drawable/splash_flame.xml` (the mipmap icon has the black square baked in,
  which the system showed as a circle). The simulator caches launch screens: only an uninstall and reinstall shows a
  changed one. The animation is mandatory (developer's choice, 8 December): `SplashView.WaitForCycleEndAsync` holds
  Home until the next whole 1.7 s loop ends, counted from the splash's first drawn frame and at least one full loop
  (so the fastest start now shows Home after about 2 s; a slower one after the loop it is in). Not on a start error,
  and not with Reduce Motion. Avalonia gotchas: a type selector doesn't match a
  subclass (`UserControl.x` missed `SplashView`), and `RenderTransform` can't be animated, only
  `ScaleTransform.ScaleX/ScaleY`.
- **Startup, 8 December:** the database's one-off EF set-up (service provider, compiled model, first query) now starts
  on a background thread from the heads (`AppStartup.WarmUpDatabaseInBackground`, called in `AndroidApp` and
  `AppDelegate` before Avalonia starts), so it overlaps Avalonia's start. Android emulator Debug, slow cold start:
  splash to end of startup work 5.1-6.4 s before, about 1.5 s after (Home about 3-4 s sooner; emulator timings swing
  between about 1.5 s and 8 s per start). iPhone sim Release: splash to Home's first frame 0.5 s warm (1.0 s first
  run), Home data 1.0-1.5 s after the splash. Steps 2 and 3 above weren't needed; still open: real-phone
  measurements and the slow-start line in `errors.log`.
- **Points animation that fills the level bar** (1 December; done 8 December, drafts `docs/mockups/PHASE_28_points_animation.html`
  v7, developer's picks). Plays on Home's level card (there is no separate finished-workout screen: Home is what shows
  after Finish and after cardio, so option C became "the card itself", with no extra strip and no "+N pts" chip; the text
  notice `PointsNotice` stays). `HomeViewModel.ApplyPoints` sets `PointsGain` (a `PointsGainInfo`: old and new level and
  progress) when a sync added points and the card had already shown a level; `HomeView.PointsGain.cs` plays it one step
  per frame: the bar grows from the old value in fire colours (red-orange with a glow, like the live arc) and settles back
  to the accent (900 ms + 700 ms); on a level-up it runs to full, the app's flame (`LevelFlame` in `HomeView.axaml`)
  rises over the level square, which goes amber then orange-red then back to lime, the old number fades out and the next
  pops in, then the bar empties and fills to the remainder (about 3.2 s). It waits while the cardio question, a running
  workout or cardio hide the card (5 minutes at most), and is skipped with Reduce Motion (`IPlatform.ReduceMotion`) or when
  the card is scrolled off screen. No rule changes, no schema. Both phones (shared view code); the desktop gets it too.
  The points show after the cardio question (9 December change): while it is up `ApplyPoints` keeps them in
  `_pendingPoints`; Skip applies them, Finish cardio applies its own sync, both through `BadgesThenPointsAsync`: the badge sheet shows first
  (`MainViewModel.WaitForBadgeSheetAsync` waits for it to close), then the points play, then the gym and share questions
  return 1 s after the animation (`BadgesFirst` and `GainHold` hold them). Order: finish, cardio, badges, level animation, popups; the card compares with the total it shown (`_shownTotal`), so points earned
  during a live workout still play. Badges-first order (9 December): tests pass, not yet seen on a screen. The animation itself was seen on the iOS
  simulator 8 December; not yet on Android or real phones.
- **PR card** (done 8 December, `docs/mockups/PHASE_28_pr_card.html` option B, entries X and Y, always dark). The shared
  image-drawing is `PrImageView` (360 × 450 laid out, 1080 × 1350 PNG, like `RecapImageView`) fed by `PrShareImage` (pure,
  tested). Shared from the exercise page's PR card (share icon beside Edit PR, `ExerciseViewModel.SharePrCommand`) and from
  Home's Recent PRs rows (the PR just set is the top row after Finish). Before = the previous PR entry (`RecentPr` got
  optional `Prev*` fields; no server or Contracts change); gain "+5 kg · +5.3%" or "+1 rep"; a first PR says "First record".
  Follows the unit setting. The finish screen has no list of its own (see above). Shown on phones that can share a picture.

**The 27 November list, sorted:** the feedback and report cooldown, drag to reorder and the vacation prompt shipped in
0.28.0. The rest now sits where it fits: encryption in **1**, the same-day prefill in **2c**, the ring in **2g**, the
time left in **2l**, previous sets under the PR card in **3**, and checkboxes here. The loading screen items (30 November) are here too.

## 11. Pounds on the workout screens (4 December; done 7 December)

- **Today:** units (metric or imperial) apply to body data, calories, badges, widgets and, since 4 December, Home's
  Recent PRs and the last-time weights on Today's workout. The live workout, the exercise page and the other workout
  screens still show and take kg for everyone, so an imperial user sees both.
- **Wanted:** show and type lifting weights in lb for imperial users. Weights stay stored in kg.
- **Open:** typing and rounding (a value typed in lb must read back unchanged), plate-friendly steps in lb (the drop
  set's 2.5 kg rounding, the rep range's weight step, **Per side** and bar weights), the Live Activity, the Android
  notification, shared splits and backups. Check every hardcoded "kg" in `GymApp.App`, the services and both heads.
- **Affects the recap (6):** its weights should match what the workout screens show.
- Both phones; mostly shared code. Draft any changed controls first.
- **Done 7 December:** the live card, exercise page, "I went today" popup, weight-step sheet, recap and widget last-time
  follow the unit (`Units.LiftNumber/TryParseLift`, `SetService.UnitsFor`); stored in kg. Typed lb reads back unchanged
  (0.1 lb). Drops round to 5 lb; weight steps are 2 / 5 / 10 lb (stored as kg equivalents). The Live Activity and
  Android notification show no weights. Seen on the iOS simulator (iPhone 17e) and Android emulator in both units.
  **Not confirmed:** the exercise page's sets-table weight box at 360 dp (a 5-character lb value was clipped; columns
  now `14,110,1.5*,0.75*,44`, not re-seen), the check-in popup, and a real phone. Then fixed (not re-seen on a device): a round kg bar shows as the nearest 2.5 lb (20 kg → 45), per side drops step 5 lb per side, kg messages and the hidden-badge rules show lb.

## 12. Muscle map follow-ups (4 December; Premium) (phones done 8 December)

The muscle map (`docs/mockups/muscle_map.html`) is the main feature of the weekly and monthly recap (draft
`docs/mockups/PHASE_28_recap.html`), Premium and free until Premium launches. It counts **exercises**, not sets.

- **Secondary muscles.** Each exercise has one `Exercise.MuscleGroup`, so a squat shades the quads but not the glutes.
  Add secondary muscles for the built-in exercises and decide how they count and shade, and what custom exercises do.
  Wanted before Premium launches.
- **Tapping a muscle.** Tap a muscle on the map to see what trained it in the period (the exercises and their days),
  and a way to close it. Targets must work on a narrow phone, where small muscles are hard to hit.

**Done 8 December** (draft `docs/mockups/PHASE_28_muscle_map_followups.html`, options A/B/A approved): built-in exercises have
helper muscles in `GymApp.Core/SecondaryMuscles.cs` (by seeded id, no migration) that count **half** an exercise;
"exercises done" counts main muscles only; custom exercises have none (an optional "Also works" picker would need a
migration, left for later). Tapping a muscle (figures, chips, All muscles rows) opens a panel under the map with its
exercises and days; taps snap to the nearest muscle within 14 pt. The share image has the new counts and a footer line.

## 13. The line under the per side weight is cut off (4 December, bug; done 7 December)

- **Seen:** under **Per side (kg)**, next to **Reps**, the total reads "= 40 kg (15 × 2 + 10 ba" with the end cut off.
- **Check first:** which screen and build it's from. The live workout card's line was made to wrap during beginner help
  (`LiveWorkoutCardView.axaml` ~284); also check the exercise page's total (`ExerciseView.axaml` ~497).
- **Wanted:** the whole line shows on a narrow phone, also with long numbers (127.5 × 2 + 20 bar). Both phones.
- **7 December:** the cut-off text is the live card's ("=" first, no "total"). That line has wrapped since 3 December,
  so the phone likely had an older build. The exercise page's line had no wrapping; it now wraps (uncommitted, not seen
  on a phone yet). Checking it found the typing bug in **16**.
- **Done 7 December:** both lines wrap. Seen on the iOS simulator (iPhone 17e, Debug build): the exercise page shows
  "= 275 kg total (127.5 × 2 + 20 / bar)" whole on two lines. The live card's line is unchanged code (wraps since
  3 December). Seen on the Android emulator (Debug build): on a normal screen it fits on one line, and on a 360 dp
  wide screen it wraps ("= 275 kg (127.5 × 2 + 20 / bar)"), nothing cut off. Not seen on the iOS simulator; check on a real phone.

## 14. Sign in with Google and Apple (4 December)

- Let people create an account and sign in with Google or Apple, next to username and password.
- **Open:** linking to an existing account, how a username is chosen on first sign-in, what replaces the password where
  the app asks for it (change username or email, delete account, a new phone), and Apple's rule that an app offering
  Google sign-in must also offer a privacy-friendly option such as Sign in with Apple.
- Needs the server, `Contracts` (optional additions only) and native code in both phone apps. Draft the screens first.
- **Built 9 December (not deployed, nothing committed):** options and decisions in `docs/PHASE_28_SOCIAL_SIGNIN.md`, draft in
  `docs/mockups/PHASE_28_social_signin.html`. Server, shared screens and both heads are written and build; Apple (iPhone only)
  and Google (both). Still open: the developer's Apple and Google accounts and IDs (listed in the note), a real sign-in on a
  phone, the Android emulator and iOS Release checks, and the server deploy (`migrate`, then the `Google__*` and `Apple__*` settings).

## 15. Redesign the top-left logo (4 December) (phones done 7 December)

- Redesign the flame logo at the top left of the screen (the app bar). Draft options first.
- **Decided 7 December (`docs/mockups/PHASE_28_logo.html`):** keep the flame, remove the black tile in the app bar only (lime outline on dark and light); app icon, splash and widgets unchanged. Resource `GainStreakFlame`; the desktop sidebar keeps the tiled logo.

## 16. Exercise page: log in the live workout, new layout (7 December) (phones done 7 December; fixing past sets done 10 December)

- **Built (option B, `docs/mockups/PHASE_28_exercise_page.html`):** tabs Overview, History and Settings on the phones; the sets form stays on desktop only. No "add to workout" button (the developer: build workouts before starting them). Edit PR stays in the PR card on Overview.
- **Fixing past sets (10 December, `docs/mockups/PHASE_28_past_sets.html`, smaller version of option A):** a day in History opens a sheet (`FixSetsSheetViewModel`) to change weight or reps and delete sets; a set's drops go with it. `SetService.CorrectDayAsync` never adds, and leaves an earlier day's workout log alone (points and streak unchanged; today's completion follows the sets). Badges are never taken away. **Left out, add only if testers ask:** adding a missed set, switching warm-up / working.

- **Idea (the developer's, 7 December):** on the phones, kg and reps are filled in during the **live workout** only, not
  on an exercise's page (Workouts → a day → an exercise, `ExerciseView` / `ExerciseViewModel`). The page then shows
  the exercise (PR, Weekly stats, last time, how to do it, settings such as Per side, one side at a time and rep range)
  instead of a sets form.
- **The developer doesn't like the current layout:** redesign the page. Draft options first (a visual before UI work;
  whole-screen design goes to Opus).
- **Open:** where past or missed sets are added or fixed after the fact (today the page's **Save sets** does that, and
  "Fill from last time"); what happens to sets saved for today outside a live workout; where Per side, one side at a
  time and the rep range are set if the page has no rows (the live card has the Total / Per side switch already); and
  the desktop, which has no live workout (frozen, but it must keep building).
- **Bug found 7 December (iPhone simulator, Debug):** typed weights and reps on this page never reach the view model.
  The boxes show 27,5 and 8, but no total line or lime PR appears, and **Save sets** says "Set 1: enter the weight…".
  Happens with the on-screen keypad too. Cause not found (code-behind, `MainView` tap handling and `FormKeys` look
  harmless; Avalonia's TextBox still updates on every keystroke). Not checked on a real phone or Android. Moot if the
  sets form goes; otherwise fix it first.
- Both phones; shared view code.

## 17. Drop sets: add them to the current set (8 December)

- **Idea (the developer's, 8 December):** a user should be able to add a drop set to the set they are on now, before
  tapping Next or Finish. Today the **＋ Drop after set N** link only shows after the working set is logged with Next,
  and after the last set of an exercise the card moves on, so adding the drop means going back to the previous
  exercise. Most people do a drop set as the last set, and switching from exercise to exercise is inconvenient.
- **Open (draft options first, visual draft and OK before building):** where the control sits on the card (a "Drop"
  toggle or link beside Next / Finish on the current set), how it reads next to the existing drop mode (2a, design A + C:
  prefilled `LiveWorkoutRules.DropWeight`, up to `MaxDropsPerSet`), whether Next on the last set then asks for the drop
  weight and reps in one step, and what the Live Activity, the progress ring and "last time" show.
- Keep the stored shape (`SetKind.Drop` after its working set) and the counting rules of 2a. Both phones.
- **Built (8 December, phones), mockup `PHASE_28_live_workout_drop_pr.html`, chosen D1 + P1 + R2:**
  - **D1:** a **↓ Drop** button beside Next on a working set (`LogAndDropCommand`): logs the set, then opens drop mode
    on that exercise (going back to it when the set filled it). The "＋ Drop after set N" link stays after Next. The ring and
    Live Activity/notification count planned sets only, so drops change nothing there.
  - **P1:** the card's "Last time, set N" line is now **PR: 85 kg × 6** with the `IcTrophy` icon (yellow, as on the PR card):
    the best working set of the exercise on this split day (`CheckInExerciseInfo.DayRecord`, from that day's
    `WorkoutLog.SplitDayId` dates), else the all-time record, raised by today's sets; hidden with no history. Per hand
    shows the larger side's reps. The last-time data still feeds the prefill hints and the Beat it tag.
  - **R2:** weight in the box is set N of the last workout of this day (kind and number, as 2c), reps stay a grey hint;
    with fewer sets last time the weight of the set before today, hint from its last set. Drop mode: the drop that
    followed the same set last time, else 20% lighter. Overrides 2c's "box starts from today's set before it".

## 18. Stronger password hashing (9 December; server)

- **Today:** `Core/PasswordHasher.cs` uses PBKDF2-SHA256 with a random 16-byte salt and 210,000 iterations (checked 9 December:
  sound otherwise, constant-time compare, dummy hash for unknown users, session tokens stored hashed). OWASP's current
  guidance for PBKDF2-SHA256 is 600,000.
- **Done (9 December, server-only, no visible change, no migration):** `PasswordHasher.ServerIterations` is 600,000
  (OWASP's figure for PBKDF2-HMAC-SHA256, checked 9 December). The stored text `v1.<iterations>.<salt>.<key>` already
  carried its count, so old hashes verify side by side; `NeedsRehash` + the server login re-hash an older hash after a
  right password (saved with the session; a wrong password changes nothing). Verify now returns false for an unknown
  version, a count outside 1,000 to 2,000,000 or damaged base64 instead of throwing. New accounts and password
  changes on the server use 600,000.
- **Phones keep 210,000** (`DeviceIterations`) for their own local copy (offline sign-in only), so sign-in on a phone
  costs what it did. Not raised or timed on a real phone; raise it only if wanted.
- **Argon2id: not worth it here.** OWASP ranks it first, but .NET has no built-in one; it would need a third-party
  native or managed package on Cloud Run, plus the iOS/Android AOT builds if the shared class used it, for a
  small-user-count server where 600,000 PBKDF2 is within OWASP's accepted options. Revisit only if a FIPS or
  breach-driven reason appears; the `v1.` prefix leaves room for a `v2.` format.
- **Cost (this Mac, M-series):** about 27 ms at 210,000 and 82 ms at 600,000 per hash. Cloud Run's shared vCPU is
  usually 3 to 5 times slower, so expect roughly 0.25 to 0.4 s per sign-in, still under the one second OWASP suggests.
  Check the first login's latency in the Cloud Run logs after deploying. Sign-in already hashes a dummy for unknown names.
- **At deploy:** nothing special (no `migrate`). Users re-hash at their next sign-in; users who never sign in again keep
  the 210,000 hash, which still verifies. Rolling back the server is safe: the old code reads any `v1.` count.

## Before the 1.0 App Store launch

- **Wipe all badges to zero** when 1.0 launches on the App Store (a one-time reset on the first start of 1.0, with
  no history re-earn), as the developer decided. This is separate from the 0.28 re-earn-from-history run.
  **Built and switched off** (25 December 2026): `BadgeService.LaunchResetEnabled` is `false`, so nothing changes yet.
  - To turn it on, once the 1.0 update is agreed: set `LaunchResetEnabled` to `true` in the same build as version
    1.0.0, review the sheet text (`BadgeUnlockViewModel.ResetLine`, Eyebrow and Headline) on a phone, and add a
    `CHANGELOG.md` entry. `BadgeLaunchResetTests.TheSwitch_IsOffBefore1_0_AndOnFromIt` fails if version and switch disagree.
    The beta testers' phones reset at their first start of that build too.
  - What it does: removes every earned badge once per account and stores the first day that counts (today, or tomorrow
    if today already has a workout). Earlier logs earn nothing, but a new PR still has to beat the old best. The badge
    streak starts over; the app's own streak, workouts and PRs don't change. The picked featured badge is cleared, invites
    accepted before don't count, and friends see the empty list after the next sync. No migration; a backup from before
    1.0 resets again when restored.

## Order and versions

Everything below ships as **0.28.0** (one version, one changelog entry); the order is the build order.

1. Gym data cleanup: the Timișoara pilot and the override layer (done), then the other cities.
2. Data safety: backup and restore (done), CSV export (done), encryption (decided: not now).
3. Live workout: drop sets (done), per hand (done), last time on the set (done), quick swap (done), then the
   requested changes (add exercise (done), warm-ups in the progress, the ring cut off and more visible, top of page, streak
   line hidden, ring animation, cardio as its own session, time left).
4. PRs count per session, with previous sets moved under the PR card.
5. Leg and upper-body badges (and the 0.28 badge re-earn).
6. Beginner help: build a workout, tips and form tips, the weight increase hint.
7. Weekly and monthly recap (and the image-drawing control it shares with the PR card).
8. Training-day reminder body (done).
9. Look and feel: the lime checkboxes (done), a shorter loading screen and its animation, the points animation.
10. PR card, then reactions and weekly challenges (server work, last).
11. Pounds on the workout screens (added 4 December; its place in the order isn't decided).
12. Muscle map follow-ups: secondary muscles and tapping a muscle (added 4 December; before Premium launches).
13. The cut-off line under the per side weight (bug; added 4 December).
14. Sign in with Google and Apple (added 4 December; server work; built 9 December, waiting for the developer's accounts).
15. Redesign the top-left logo (added 4 December).
16. Exercise page: log only in the live workout, and a new layout (added 7 December; phones done, past-set editing open).
17. Drop sets: add them to the current set, before Next / Finish (added 8 December).
18. Stronger password hashing: more PBKDF2 iterations, re-hash on login (done 9 December; server-only).
The place of 13 to 18 in the order isn't decided.

Each item still gets its design reviewed and drafted before it's built, and the server stays compatible with 0.21.0.
