# Future: 0.29 backlog

Ideas for 0.29.0 (added 14 December 2026). Not a phase spec: each item gets its design reviewed before it's built
(visual draft and OK before new UI). Phones only; iOS and Android both. Ground rules as in `FUTURE_28_BACKLOG.md`.

1. **Rework calories.** Take examples from calorie apps such as Eat & Track. Open: which apps, what to copy, and a
   visual draft.
   - **Done (0.29.0, phones, step 1, 19 Dec):** direction A (see `FUTURE_29_CALORIES.md`): meals on the Calories tab,
     the add flow as a full page, Frequent / Recent / Starred, copy yesterday. The USDA catalogue is removed from
     search (search = your foods + Open Food Facts). Not checked on Android, in the light theme or on a real phone.
   - **Done (0.29.0, phones, step 2, 19 Dec):** nutrition label scan, on-device (Apple Vision on iPhone, ML Kit on Android). iPhone checked in the Simulator through the photo library; Android builds but is unchecked; the camera needs a real phone. Later: a bundled Romanian
     starter list (waiting on the Open Food Facts licence reply), a hand-curated generic list, recipes.
2. **Live workout notification gap (bug).** There is a gap between the day's name and the exercise being done.
   - **Done (0.29.0, iPhone):** the exercise sits under the day's name on the Lock Screen and in the expanded Dynamic
     Island. Android unchanged: no empty space there, but the system puts the progress bar between the title and the
     text. Not checked on a real phone.
3. **Drop sets: keep only the Drop button.** Remove the "＋ Drop after set N" link from the live workout.
   - **Done (0.29.0, phones):** the link is gone (view, `StartDropCommand`, drop offer). Drop mode is entered by **↓ Drop**
     beside Next. Gap closed as the user asked: a set logged with Next gets **↓ Drop** while it is being changed
     (tap its chip), when it is the exercise's last working set (`EditAndDropCommand`). Not checked on a real phone.
4. **PR tag in live workouts (question, answered 14 December).** A yellow "PR" on an exercise's row in the list, once
   all its planned working sets are logged, when a working set today beats the all-time record from earlier days
   (heavier, or the same weight with more reps). Warm-ups and drops don't count; the first time is the baseline. The
   card's "PR:" line used to be different: the record of this split day, so beating it didn't always give the tag.
   - **Done (0.29.0, phones):** both use the all-time record from earlier days (the rule Home's Recent PRs, the exercise
     page, points and badges use); today's sets raise the line as they are logged. Set prefill is unchanged. Android and
     light theme: not checked yet.
5. **Adding an exercise to the current workout doesn't look good.** Redesign it.
   - **Done (0.29.0, phones; option C of `docs/mockups/PHASE_29_add_exercise_sheet.html`, only the picker sheet):**
     `RestDayPickerViewModel.ForAdd` (add mode): "Today's muscles" filter first, "Not trained this week" (up to 5 recent
     exercises of muscles with nothing in the last 7 days), roomy two-line rows, round ticks, picks as chips, no note and no
     subtitle. Swap and the rest day's picker are unchanged. Not checked on a phone yet.
6. **Semi circle after drop sets.** It should move after the drop sets are logged, not before.
   - **Done (0.29.0, phones):** the semicircle is Home's progress arc (counts exercises). When the set logged with ↓ Drop
     finishes its exercise, `LiveWorkoutCardViewModel` holds the arc's scroll-and-fill (`_ringDeferred`) until the drops
     end (Done, Cancel or the third drop). Before: it scrolled and filled at once, before the drops.
7. **How to do it: rest time depends on the rep range.**
   - **Done (0.29.0, phones):** `ExerciseGuide.RestText(compound, reps)`: middle of the range ≤5 → 3–5 min, ≤8 → 2–3,
     ≤12 → 90 sec–2 min, ≤20 → 1–1.5, else about 1 min; no range keeps the old lift-type line. The sheet gets the range
     from the live card and the exercise page (`OpenHowTo(..., reps)`).
8. **Recent PRs card:** match the colors and style of the PR card and tags.
   - **Done (0.29.0, phones; option C of `docs/mockups/PHASE_29_recent_prs.html`, glow made stronger, approved):** `PrsCard` in
     `HomeView.axaml` uses `PrGlowBrush` / `PrGlowLine` (new, both themes), a trophy badge per row and `PrYellowInk` sets.
9. **PR tag icon:** maybe a trophy instead of the lightning bolt (the card's "PR:" line already has a trophy).
   - **Done (0.29.0, phones):** the live workout's PR tag shows `IcTrophy` (`PrYellowInk`); `IcBolt` was unused and is removed.
10. **Finishing a workout + cardio: show the arc and the points (15 December request).** The points were counted twice
    when the cardio was started from inside the workout, and the badge sheet came before the points and the arc.
    - **Done (0.29.0, phones; not checked on a phone yet; badges first, as the user chose):** `HomeViewModel.BadgesThenPointsAsync`:
      the badge sheets come first (Next, Done); the fire arc is held (`_holdFire`) while the cardio question, the cardio or
      a popup covers Home, and after the last sheet the page eases to the top, the arc draws (1.4 s) and the level card
      plays all points once. `_deferPoints` keeps the workout's points for the cardio's sync when the cardio starts from
      inside the workout. No unit test: the flow needs the shell and the view.

11. **Live workout keeps the streak card (15 December request).** Keep the previous card with the streak days, gyms
    this month, etc. at the top of Home during a live workout (0.29.0's declutter hides the streak block while the
    workout is live). Open: what exactly comes back (the whole Gym Streak card, or only the numbers), and a visual
    draft next to the gauge.
    - **Done (0.29.0, phones; user chose option A of `docs/mockups/PHASE_29_live_streak_numbers.html`; not checked in the simulator):**
      the `.streakTop.live` hiding rule and its bindings are gone from `HomeView.axaml`; the whole header stays while live.
12. **Opening the live workout from the Live Activity or notification (bug/request, 15 December).** Coming in through
    the Lock Screen / Dynamic Island / Android notification should keep Home as it was: no scroll to the top. Also
    remove the "modified" text (for example the weight) that shows after opening it that way. Open: reproduce on both
    phones and find which text this is.
    - **Done (0.29.0, phones; not checked on a phone or simulator):** `MainViewModel.OpenWidgetAsync` called `ShowHome()` for the
      live link, which builds a new Home (scrolled to the top, live card rebuilt with its boxes back on the prefill: likely
      the "modified" weight text). Now it does nothing when Home is already showing without a popup
      (`StaysOnHome`); Android's notification uses the same link. Test in `WidgetTests`. Not confirmed: that the stray text
      was this; if it still shows, the user should say which text.
13. **Cardio ring in the Live Activity and notification must match the real progress (15 December, bug).** The
    cardio progress circle on the Lock Screen / Dynamic Island / Android notification only matches the in-app
    progress after the app is opened; while the app is in the background it is behind. Both phones. Open: how
    the ring is fed (update pushes while backgrounded, or a timer-driven ring on iOS via the activity's own
    date range, and the equivalent on Android).
    - **Android done (0.29.0, chosen by the user: chronometer, static bar; not checked on a phone):** cause: the app only pushes
      the state while its timer card ticks, so in the background only the system-driven clock moved. While running, the
      notification now shows no bar or points, only the chronometer and "Next point (+N) at h:mm"
      (`CardioRules.NextPointClock`); paused or away it keeps the exact bar. **iPhone done (checked on the simulator's Lock Screen):** while running, the ring is one plain `ProgressView(timerInterval:)` over
      30 min (a version masked into three arcs rendered as fragments and was dropped), and no bar (a 10-minute step bar can't loop in the
      background, so it was dropped; the workout activity lost its bar too: "3 of 5 sets" text; Lock Screen and expanded and compact island checked on the simulator for cardio and a workout);
      the line reads "Next point at 10/20/30 min" (same text on Android; static, so it can be
      a step behind while the app sleeps) and the island's "+N" hides while running. Paused or away: the same circle, frozen at the
      time counted (no stops at 10/20; the thin stroke matches the system ring's). Still to confirm on a real phone with the app in the background.
      `CardioRules.NextPointClock` is no longer used by the heads.
14. **"Try ..." hint wrong on the second set (bug, 15 December).** Example: rep range 5-9, this workout's first set
    is 55 kg × 10 (above the range), and last week's first set was weaker but its second set was 60 × 10. On the
    second set the box is prefilled with last week's 60 kg, but the **Try 57.5 kg** prompt appears, as if it were
    raising the first set. The hint and the prefill disagree: the hint should be based on the same set the box
    follows (last week's matching set, and today's set before it), not on the first set only. Open: reproduce with
    those numbers (`LiveWorkoutCardViewModel` Prefill / "Try" hint, `RepRangeUiTests`), decide the rule, add a test.
   - **Done (0.29.0, phones):** the hint's weight must go past the box's prefill (`WeightHint.AgreesWithBox`, used in
     `ShowRepHint` with `PrefillKg`): an up hint at or below the box, or a down hint at or above it, is hidden. The
     example now shows no hint on set 2 (box 60). Tests in `RepRangeUiTests`.
