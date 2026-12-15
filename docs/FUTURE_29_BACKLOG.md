# Future: 0.29 backlog

Ideas for 0.29.0 (added 14 December 2026). Not a phase spec: each item gets its design reviewed before it's built
(visual draft and OK before new UI). Phones only; iOS and Android both. Ground rules as in `FUTURE_28_BACKLOG.md`.

1. **Rework calories.** Take examples from calorie apps such as Eat & Track. Open: which apps, what to copy, and a
   visual draft.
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
   card's "PR:" line is different: the record of this split day, so beating it doesn't always give the tag.
   Open: whether the two should use the same record.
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
