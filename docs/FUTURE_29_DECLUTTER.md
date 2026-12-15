# 0.29 declutter audit (phones)

Audit only, 15 December 2026, on the iPhone 17 simulator (dark theme, the signed-in test account: 1-day streak, PPL
split with one exercise, no calorie goal, 2 friends, offline). Screenshots are in the side-session notes folder
(`declutter/01…17_*.png`). Nothing is built yet: pick items by ID.

**Yardstick.** The patterns the best-known apps in this category share:
- **Strong / Hevy** (workout loggers): a day is a plain list of exercises; no footnotes; tips show once as a coach mark,
  then never again; counters like "1 / 20" only appear when you hit a limit.
- **MyFitnessPal / Lose It / Apple Fitness**: Home shows a *one-line* calorie summary (eaten / goal / left); the full
  ring, macros and history live on the Calories tab only. An empty state is one sentence plus one button.
- **Duolingo / Snapchat** (streak apps): the streak number is said once, big; legends and rules sit behind an (i).
- **Strava / Duolingo leagues**: one friends list; tapping a leaderboard row opens the person; units ("pts") are said once.
- **iOS / Material empty states**: hide filters, "Mark all read" and counters while a list is empty.

**Value / risk:** H = high, M = medium, L = low. *Mockup* = rearranges a screen, so it needs a draft and your OK first
(visual-draft-first rule); the rest are text or show/hide changes.

---

## Home (most crowded screen: 9 cards before Friends)

| ID | What it is now | Proposed fix | Value / risk |
|----|----------------|--------------|--------------|
| **H1** | The Calories card on Home is the *whole* Calories tab card: ring, "GOAL / EATEN", three macro bars and "Manage food" (screens 03 and 10 are almost identical). | Replace it on Home with one compact row: "Calories · 0 / 2,100 kcal · 2,100 left ›" (or "Set a goal ›" when none), tap opens the Calories tab. MyFitnessPal / Apple Fitness pattern. Overlaps backlog item 1 "Rework calories"; could be done inside it. | H / M, *mockup* |
| **H2** | With no goal the calorie card says it four ways: chip "Not logged yet", ring "no goal yet", "GOAL Not set", and "No calorie goal yet." (Home and Calories tab). | Drop "No calorie goal yet." and the ring's "no goal yet" (the ring keeps "–"); keep "GOAL Not set" and the "Set a goal" button. | H / L |
| **H3** | The streak is told three times in one card plus the top bar: "1 days in a row", "Streak alive, nice.", and under the gauge "Pull done. Streak is now 1 day." | Remove "Streak alive, nice." (only the *Active* status; keep the at-risk, lost and vacation lines, they warn). Fix "1 days" → "1 day" (bug). | M / L |
| **H4** | Legend under the week strip, shown forever: "✓ Done  ↻ Made up  ✕ Missed  — Rest  ▢ Upcoming". | Move it behind a small (i) next to "This week" (tap shows the legend). The icons are learned after a week. | M / L |
| **H5** | "Today's workout · Pull · Show ⌄" card repeats the gauge ("TODAY PULL · 1 of 1 exercise") and the Workouts tab. | Remove the card from Home; the gauge's exercise count could open the list instead. | M / M, *mockup* |
| **H6** | Two offline notices on one screen: top "You're offline. Friends will update when you're back online." and in the Friends card "You're offline. Last updated 10 Dec, 23:12." | Keep only the one in the Friends card (it says more). | M / L |
| **H7** | The "Last week · 7–13 Dec" card for an empty week: "No training days this week", "0/0 workouts · 0 PRs", See recap + Share. | Don't show the card when last week had no training days (nothing to see or share). Separately, the title says "this week" on a *last week* card (wording bug). | M / L |
| **H8** | Live workout: under the card, always "Calories, PRs and friends come back when the workout ends." | Remove; the cards simply come back (Strong and Hevy say nothing). | M / L |
| **H9** | Get set up, step 2: title "Add exercises to every workout day" + "1 of 3 days are ready. Push and Legs still need exercises." | Shorten the line to "Push and Legs still need exercises." | L / L |
| **H10** | Friends card: "#3 of 3 this week" under a list where your row is already highlighted at #3. | Remove the line. | L / L |

## Live workout (walked live on 15 December; screens 20–24; the test account was backed up and restored)

Strong and Hevy, during a workout, show only the workout: the exercise, its sets, the inputs, one main button. No
streak stats, no tips after the first time, and each state said once.

| ID | What it is now | Proposed fix | Value / risk |
|----|----------------|--------------|--------------|
| **L1** | Hints shown every workout: "Tap an exercise to do it now." above the list, "Tap a logged set to change it." under the set chips. | Show each hint only for the first 3 workouts (a stored count), like Hevy's one-time tips; then never. | M / L |
| **L2** | During a workout the streak block above the gauge stays: "0 days in a row · BEST STREAK 0 days · GYMS THIS MONTH 0" (screen 20). | Hide the streak numbers while a workout is live; the gauge already shows the progress. They come back with the other cards when the workout ends. | H / M, *mockup* |
| **L3** | An exercise whose sets are all logged says it twice: "All sets logged" and "Every set is logged. Tap one to change it." (screen 22). | Keep "All sets logged"; remove the second line (the chips already look tappable; L1 covers the hint). | M / L |
| **L4** | "Every exercise done" + "That's the whole workout." (screen 21). | Remove "That's the whole workout." | L / L |
| **L5** | Exercise position said twice: kicker "EXERCISE 1 OF 1" on the card and "1 of 1 exercise" under PULL in the gauge. Same for sets: "Set 1 of 3" above three numbered chips "1: –×– 2: –×– 3: –×–" (screen 24). | Drop the kicker (the gauge has it) and "of 3" from the set line ("Set 1"), since the chips show the count. | M / L |
| **L6** | Each finished row reads "✓ Bench Press · 🏆 PR · Done": the check and "Done" say the same; while changing a set the row says "Editing" but the card says "Changing set 3". | Remove "Done" (keep the check and the PR tag); use one word for editing ("Changing" in both, or drop it from the row). | L / L |
| **L7** | "🔒 Total weight" above "Weight (kg)" on bar exercises, every set (screen 23). | Show it only when it's "Per side" (the less usual mode), or fold it into the label: "Weight (kg, total)". | L / L |
| ~~**L8**~~ | **Dropped 15 Dec: keep the list.** While one exercise is open, the full exercise list, Add exercise, Start cardio and Finish workout all stay under it, so one workout shows "Bench Press" twice (card and list) and the screen is two screens long (screen 23). | Collapse the list to one row "Exercises 1 / 2 ›" while an exercise is open; it opens on tap (Hevy and Strong keep the list *or* the exercise, not both). | M / M, *mockup* |
| **L9** | Add-to-today sheet says "today's muscles" three times: the selected chip "Today's muscles", "Today: Chest", and the header "TODAY'S MUSCLES". | Keep the chip; drop the section header; keep "Today: Chest" (it says which muscles). Backlog item 5 just redesigned this sheet, so check with that work. | L / L |
| **L10** | Undo check-in sheet: title "Undo today's check-in?" and the body starts with the same question again. | Body: "You'll lose today's +2 Workout points and your streak goes back." (keeps the points rule). | L / L |

## Workouts tab and a day page

| ID | What it is now | Proposed fix | Value / risk |
|----|----------------|--------------|--------------|
| **W1** | Day page footnote, three lines, forever: "Tap an exercise to see its record and settings; log sets in the live workout. Hold the handle to reorder. Removing an exercise keeps its logged sets and PR." | Cut to "Removing an exercise keeps its logged sets and PR." (that part protects data; the rest is learned by doing). | H / L |
| **W2** | Day page header stack: "Pull", chip "Tue · Sat", subtitle "Push / Pull / Legs", counter "1 / 20", card title "Exercises", line "1 exercise · 3 planned sets". | Drop the split subtitle and the "Exercises" title; show "1 / 20" only from 15 exercises on (Strong pattern). | M / L |
| **W3** | Workouts tab: "today" is said three times: date line "Tuesday, 15 December", subtitle "Push / Pull / Legs · today is Pull", the "Today" badge on the Pull card (plus the outlined Tue in the strip). | Remove the date line and "· today is Pull"; keep the strip highlight and the "Today" badge. | M / L |
| **W4** | Each empty day card: dashed box "No exercises yet / Add some, or copy them from another day." above a full-width "Add exercises" button, while the header already says "0 exercises". | Remove the dashed box; keep the button. | M / L |

## Exercise page

| ID | What it is now | Proposed fix | Value / risk |
|----|----------------|--------------|--------------|
| **E1** | Two chip rows under the name: "Chest · ⓘ How to do it · Pull · Tue · Sat" and "Exercise 1 of 1 · Tuesday, 15 December"; the back button already says "← Pull". | One row: "Chest · ⓘ How to do it". Drop "Pull · Tue · Sat" and "Exercise 1 of 1"; show the date only when it isn't today (a past day's page logs for that date). | M / L |
| **E2** | Weekly stats legend "■ PR week" even when every bar is a PR week (all bars the same colour). | Show the legend only when the chart has both colours. | L / L |

## Calories tab

| ID | What it is now | Proposed fix | Value / risk |
|----|----------------|--------------|--------------|
| **C1** | "Last 7 days" with nothing logged: seven "–", seven empty bars, "0 on target". | Until a day is logged, replace the chart with one line: "Log a day to see your week." | M / L |

(H2 also applies here: the tab shares the calorie card. Fits backlog item 1.)

## Friends

| ID | What it is now | Proposed fix | Value / risk |
|----|----------------|--------------|--------------|
| **F1** | "Your friends" lists the same two people right below the leaderboard. | Make leaderboard rows open the friend's page and fold the list into a single "Your friends (2) ›" row (Strava pattern). | M / M, *mockup* |
| **F2** | "Leaderboard" said twice (top segment and card title), plus counters "2 / 50 friends" and "0 / 20 sent". | Drop the card title (keep "Week of 7–13 Dec" and the This week / All time pill); show the counters only near the limit (40 friends, 15 sent). | M / L |
| **F3** | "pts" under every score; QR row caption "Friends scan it to add you, or send them the link." | "pts" once as a column header; caption → "Or share a link." | L / L |

## Profile

| ID | What it is now | Proposed fix | Value / risk |
|----|----------------|--------------|--------------|
| **P1** | Username cut to "sim_pag…" because a large "⚙ Settings" button shares the row. | Make Settings a gear icon only (Instagram / Strava). Small, but changes the header: quick draft first. | M / L, *mockup (small)* |
| **P2** | Featured badge text, four lines: "Picked for you: your highest tier. Shown next to your name on the map and leaderboard". | "Shown next to your name on the map and leaderboard." (keeps the visibility part). | M / L |
| **P3** | "Recently earned" shows the same single badge as Featured right above it. | Hide "Recently earned" when it would only repeat the featured badge. | L / L |
| **P4** | Body card with no weigh-ins: "AVERAGE –", "9–15 Dec", an empty chart with a 0/1/2 axis, then the log field. | Hide the chart and average until the first entry; keep the log field and buttons. | M / L |

## Inbox

| ID | What it is now | Proposed fix | Value / risk |
|----|----------------|--------------|--------------|
| **I1** | Empty Inbox: subtitle "Nothing waiting", a disabled "Mark all read", All / Requests / Workouts tabs, "You're all caught up" + a two-line explanation + Find friends, and a footer "Requests you've sent and your friends list stay on the Friends page." | While empty: hide the subtitle, "Mark all read" and the tabs; drop the footer. Keep "You're all caught up", its line and Find friends. | H / L |

## Recap

| ID | What it is now | Proposed fix | Value / risk |
|----|----------------|--------------|--------------|
| **R1** | Workouts ring "1/5 SO FAR" next to the heading "1 of 5 done so far" (and label "WORKOUTS"). | Keep the ring; drop the heading (the streak and PR lines move up). The recap design was approved 4 December, so this is your call. | L / M |
| **R2** | Muscle map: captions "Front view" / "Back view" and "Tap a muscle to see what trained it." every time. Also "1 exercises done" (plural bug). | Remove the two captions; show the tap hint only the first time. Fix the plural. | L / L |

---

## Left alone on purpose (they explain a rule, privacy, safety or the law)

- Points: "+2 pts · not verified", "Add gym", cardio "10 min +1 / 20 +2 / 30 +3", the location and verification lines
  ("You're not at one of your gyms…", "Location is off…", "Your location stays on your phone").
- Rules: leaderboard "Ranked by points. Ties share a rank. The streak is shown, not used for ranking.", recap
  "Each exercise counts once per day… Warm-ups don't count.", PRs "one per exercise per day", "Saving sets does not count
  as going to the gym…", Edit PR's explanation, "Copies the exercises and planned sets, never logged sets or PRs.",
  the kept half of W1, streak at-risk / lost / vacation messages.
- Privacy: "Friends see the gym and the day, never the time", "Friends can see my badges · Earned badges and tiers
  only, not your progress", the friend-notification line about Apple / Google.
- Safety and legal: calorie "Safe limits: at least 1,500 kcal…", the email-not-confirmed warning, the food data credit
  (USDA / Open Food Facts, ODbL), errors and the one offline line kept in H6.
- Settings and Badges pages: already clean, nothing proposed.

## Bugs seen in passing (not declutter)

- "1 days in a row" (Home streak) and "1 exercises done" (recap): plurals. Folded into H3 and R2.
- The empty "Last week" card says "No training days this week". Folded into H7.
- Home's week strip shows Monday as "Rest" while Workouts shows Monday as "Push" (maybe the split started on
  Tuesday; not checked).
- The live workout was checked by backing up the simulator's app data, undoing today's check-in, starting Pull and
  adding Cable Fly, then restoring the backup (the account is back to "Pull logged, 1-day streak"). Not seen: drop sets
  mid-entry, one side at a time, cardio and the finish animation.

## Decided 15 December (round 2 mockup: `docs/mockups/PHASE_29_declutter_round2.html`)

- Everything in `PHASE_29_declutter.html` approved except: L8 dropped (the list stays); the exercise PR card redrawn as option B (round share and pencil buttons in the title row, "20 kg × 5" on one line at the first size; the bigger-weight version was not taken); Settings moves next to the Profile title as "⚙ Settings" (replaces P1).

## Built

- **Recap PRs card** (15 December, asked for directly): now uses Home's Recent PRs look: the yellow glowing card, a
  trophy by the title, and each row with a round trophy badge, the name, the set in yellow and "· Tue 15 Dec". The rule
  "one per exercise per day" stays. No per-PR share button (Home has one; the recap shares the whole week instead).

- **Declutter round** (15 December, phones, version 0.29.0, changelog lines added): built H1–H4, H6–H10, L1–L7, L9, L10,
  W1–W4, E1, E2, C1, F1–F3, P2–P4, I1, R1 and R2 as decided above; L8 dropped; P1 became the "⚙ Settings" pill. Checked on
  the iPhone 17 simulator (dark theme). Not checked: Android, light theme. H5 (the Today's workout card) and R1 are marked
  built only if the earlier session did them; confirm on the next Home pass.
