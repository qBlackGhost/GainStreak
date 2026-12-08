# 0.28.0 backlog 2n: workouts across midnight (design note, nothing built)

## What the code does today

- `LiveWorkoutRules.StopAt` = earlier of start + 4 h (`MaxLength`) and the midnight after `LiveWorkout.Date`. `MustStop`,
  `StopsAtMidnight`, `LiveWorkoutService.GetOpenAsync`/`IsOpenAsync`/`StopIfDueAsync`, `CardioService` (3 places),
  `LiveWorkoutWatcher` (`EndsAt` for the Live Activity / Android notification) and `HomeViewModel.RefreshStopNoteAsync`
  all read it. `AutoStop` is "Midnight" or "FourHours" (`LiveWorkout.cs`, string column, no new value needed).
- **The live session is already pinned to its start day.** `LiveWorkout.Date` is set once at start, and every call in
  `LiveWorkoutService` passes `live.Date` (`SaveDayAsync`, `LogTodayAsync`, `RefreshCompletionAsync`,
  `SetCardioForTodayAsync`, `AttachEarlierCardioAsync`, `MarkVerifiedAsync`, the exercise lists for swap/add/"last time").
  So sets, the `WorkoutLog`, points and the streak day already land on the start day. Midnight is only a stop rule.
- Everything outside the live session uses `AppClock.Today` (Home, `GetTodayAsync`, `StreakService`, manual `SetService`
  saves, reminders). After midnight, "today" is the next day for all of those.
- `ClientDates` (server) accepts a client date within 2 days of server UTC date. A set or log dated "yesterday" at 01:00
  is well inside it, also across time zones.
- `StreakCalculator`: logs are one per date, past days are final; a log on D counts for D. Nothing in it knows times.

## Which day does a cross-midnight workout belong to?

| Option | How | Streak / rest day / points | Verdict |
|---|---|---|---|
| **A. Start day** | Keep `live.Date`; just stop the midnight cut | 23:00 to 01:00 counts as day D, as one workout, full points, nothing new in the calculators. Already how data is written | Recommended |
| B. End day | Move the date at the end | Needs to re-date the sets, log, verified gym and points after the fact; D loses the day while the user is mid-set; a 23:00 start counts for tomorrow's streak. Breaks "past days never change" while the session runs | No |
| C. Day with most sets | Decide at finish | Same re-dating as B, and the day flips depending on pace; no way to explain it in one line | No |

Option A needs no data-model change, no migration, no Contracts change, no `MinClientVersion`.

## What changes with A

1. **Rule:** `StopAt` = start + a maximum length only (no midnight). `StopsAtMidnight` goes away; new `AutoStop` is always
   "FourHours" (or whatever the max becomes). Old rows with "Midnight" keep working for their stop note.
2. **Maximum length:** keep **4 h**. The cap exists so a forgotten session closes; a late start at 23:50 ends at 03:50.
   Option: 5 h. 4 h is unchanged, so I recommend leaving it.
3. **Cardio** shares `StopAt`; same rule (a cardio at 23:50 to 00:30 is saved on D).
4. **Live Activity / notification:** `EndsAt` comes from `StopAt`, so it moves from midnight to start + 4 h. Nothing else.
5. **Stop note** (`HomeViewModel`): only the 4-hour text is left. The "today" wording for midnight stops goes. Same one-line
   text as today, no new UI, so no mockup is needed.
6. **Split-day change mid-session:** a session has one `SplitDayId` fixed at start. Push at 23:30 stays Push after 00:00 (the
   planned Pull for the new date is not offered while the session is open). No change.
7. **Same-day "last time", swap, add:** keyed to `live.Date`, so they keep working across midnight.
8. **Reminders:** `ReminderPlanner` looks at today's log. At 00:05 it would treat the new day D+1 as untrained and could
   say "train today" while the user is still lifting D. Proposed: suppress the D+1 morning/evening reminders while a live session is open
   (check `IsOpenAsync` at planning time). The "missed day, choose before midnight" push (line ~135) must not fire for a
   day whose session is still open.

## Edge cases (timelines to turn into tests)

| # | Timeline | Result with A |
|---|---|---|
| 1 | Start 23:00, set logged 00:40, finish 01:00 | One session on D, one log on D, points on D. Today (D+1) untouched. No stop note |
| 2 | Start 23:50, user trains until 02:30 | Same, still open at 00:00. Stops at 03:50 if left |
| 3 | Push at 23:30 (D). Finish at 23:50. At 00:00 tap Start for the new day's Pull | Two days, two sessions: Push on D, Pull on D+1. Allowed because the first is closed. If Push is still open at 00:00: **Start resumes Push** (one open session per user, `StartAsync` returns the running one, dated D); Pull can start once Push is finished |
| 4 | Left open overnight: start 23:00, no touch | Stops at 03:00, saved on D, counted if at least half the exercises are filled (as today), else a stop note that it didn't count. Streak for D settled when D+1 begins; for D+1 the user can still log normally |
| 5 | Train D+1 as usual after a 23:00 to 01:00 workout on D | Fine: separate day, separate log. The one open session cannot overlap, because A ends it first |
| 6 | Streak check at 00:10 while the session is open | D is already logged once half the exercises are filled; if not yet logged, D is "owed" at 00:00 and the miss-choice prompt (NeedsChoice) could appear for D at 00:00 during the session. Fix: while a live session is open, the choice prompt for D waits (the session may log D any minute) |
| 7 | Rest day D, Extra workout at 23:30 to 00:30 | Counts on D (verified rule unchanged). Cardio after: also D |
| 8 | Time zone or clock change during the session | `StartedAt` stays local; length is computed on local times, as now. No new risk |

Edge 6 is the one real hazard: the streak walk and "missed yesterday" logic must not call D missed while D's session is open
and unlogged. The log only appears once half the exercises are filled, so a 23:55 start with a slow first exercise could
hit it. I'd check this in `StreakService`/`HomeViewModel` before building.

## Not affected

`StreakCalculator`, `PointsCalculator`, `ClientDates` (2-day allowance is enough), Contracts, database.

## Open questions for you

1. **Day:** OK with option A (the day it started)?
2. **Max length:** keep 4 hours, or raise it (5 h)?
3. **Open session at midnight:** is it OK that Start is refused until it is finished (edge 3), with the existing "Finish your workout first" message?
4. **Reminders (point 8) and the missed-day prompt (edge 6):** OK to hold both while a session is open? I'd do it.
5. **Old stop-note text:** after this the only note is "stopped after 4 hours", and the "today to keep your streak" wording goes. OK?

## Build plan after OK (all in shared code, so both phones)

`LiveWorkoutRules` (drop midnight), `LiveWorkoutService`/`CardioService`/`LiveWorkoutWatcher` (follow the rule),
`HomeViewModel` stop note, `ReminderPlanner` + missed-choice hold, tests in `tests/GymApp.Tests` for edges 1 to 6,
CHANGELOG entry, backlog update, then build and test, iOS Release sim build, Android emulator (user signs in).
