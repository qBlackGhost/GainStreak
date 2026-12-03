# 0.28.0, backlog 5: Beginner help — design review and plan

**Status: approved by the developer on 3 December, with − / + cards for the rep range. 5a (content) and 5b (tips screens) built on 3 December, not committed; 5b not yet checked on a simulator.** Visuals: `PHASE_28_beginner_help.html`.

**Decided by the developer (2–3 December):** Helper at the top right of the day page; suggestions as drawn when a day
has exercises; **no equipment question**; **three short steps** (muscles, time, rep range with recommendations and two
cards with − / + for an own range); a "No limit" time; goal names like "Increase mass / strength"; the weight hint under the weight
box, **per set**, up **and down**; **short tips**. The developer accepted the rest of the draft ("the rest looks good", 3 December), my picks included.

Free for everyone, phones only (iOS and Android, shared view code), offline. No server, Contracts or `MinClientVersion`
change, so no server deploy for this section.

## What the app has today (checked in the code)

- Home already has a **"Build a workout"** button (planned day with no exercises). It only opens the Workouts tab.
- A rest day has **"Start workout anyway"**: `RestDayPickerViewModel`, up to 12 exercises, a one-off live workout kept in
  `LiveWorkout.ExerciseIds`. Set counts come from the user's days, else 3 working sets (`WorkoutService`).
  `LiveWorkoutService.StartAsync` refuses picked exercises on a training day.
- 84 built-in exercises, with a name and one muscle group. **Nothing says equipment, compound or difficulty.**
- Per-user, per-exercise settings live in `ExerciseBarSetting` (total / per side, bar, one side at a time).
- `TimeLeftRules.MinutesPerSet` gives the user's own pace (3 min per set until there are 3 live workouts).
- Backups copy `ExerciseBarSettings` by column name, so new columns travel with them.

## A. Helper (build a workout)

**Entry:** Workouts → a day (for example Pull) → a wand chip, **Helper**, at the **top right of the day page** (level
with "‹ Workouts"). Add exercises and Copy a day stay as they are. No other new entry. **Keep the app uncrowded** applies
to the whole section.

- **Empty day:** Helper opens the inputs below, with the focus preselected from the day's name.
- **Day with exercises:** Helper shows **suggestions** (S1): how many exercises each muscle of the day has, and up to
  three additions with a reason ("No biceps exercise yet"). "+ Add" appends it with 3 working sets; nothing is removed or
  reordered. "Build a new list instead" opens the inputs.

**Suggestion rules** (`Core/WorkoutBuilder`, same candidates, near-twin and recency rules as below): focus
from the day's name, else the muscles already picked. In order: a focus muscle with no exercise; a big focus muscle with
no compound lift; the focus muscle with the fewest exercises (under 2). None when nothing is missing, at 8 exercises or
more, or over 75 minutes ("Pull looks complete"); never past 20 per day; no core unless the focus has it.

**Inputs, three short steps** (Back and Next, progress dots):
1. **Muscles:** Full body, Upper, Lower, Push, Pull, Legs, or hand-picked muscle chips (preselected from the day's name).
2. **Time:** 30 / 45 / 60 / 75 min / **No limit**.
3. **Rep range:** three recommendations (see C; "Increase mass" preselected, then whatever was used last) and two cards,
   "From" and "To", each with − and + buttons, for an own range such as 6–9. The cards show the picked recommendation's
   numbers; changing one turns it into an own range. "Build workout".

No equipment question: the Helper picks from all built-ins; Swap and remove cover a machine the gym doesn't have.

**Rules** (`Core/WorkoutBuilder`, pure and tested):
- Sets = time ÷ the user's minutes per set; exercises = sets ÷ 3, kept between 3 and 8. **No limit:** a full session for
  the focus (up to 3 exercises per big muscle, 2 per small one, 10 in all), with the estimated time shown.
- Slots are shared across the picked muscles, big muscles first; each big muscle gets one compound lift before any
  second exercise. Order: compounds, then isolation, then core. At most one core exercise unless only Core is picked.
- Candidates: all built-ins. Tier 1 (staples) before tier 2 (variations); tier 3 (JM Bench Press,
  Good Morning, Ab Wheel Rollout and the like) is never auto-picked. Custom exercises aren't used.
- No near-twins in one workout (one "movement" each: not both Bench Press and Smith Press).
- **Not the same every time:** exercises not done in the last 7 days come first, then a random choice among equals.
  "Shuffle" draws again; each row also has Swap (the quick swap picker). Nothing about past builds is stored.
- Too little for the choice (for example 5 slots of Calves only): fewer exercises, with a line saying so.

**Result** (a built list): the exercises with sets, "≈ 45 min · 15 sets", Shuffle, per-row swap and remove, then:
- **Save to <day>** (the day Helper was opened from). If it has exercises, an Add / Replace switch above the button (in Add mode it reads
  "Add to <day>").
- On a rest day also **Start today only** (the one-off workout, not saved).
- Rows read "3 sets × 8–12 reps". Saving or starting sets that rep range on the listed exercises that have none; a range
  already set is never overwritten.
- Saving writes `UserDayExercise` rows through `DayExerciseService` (add or replace, 20 per day as today) and returns to
  the day page, where it is edited like any list.

**Points and streak:** no rule changes. A built workout is an ordinary one.

## B. Tips and form tips

**Short on purpose:** a user should read it between two sets.
- **How to do it** (built-ins only): three lines, **Setup**, **Avoid**, **Breathe**, each one short sentence (70
  characters at most, checked by a test), and one rest line ("Rest 2–3 min" for compound lifts, "Rest about 1 min"
  otherwise; text only, no countdown). A small "Not medical advice." Nothing else in the sheet.
- **Live card:** a "How to do it" link under the exercise name opens the sheet, so the card doesn't grow.
- **Exercise page:** a small "How to do it" link beside the muscle pill, opening the same sheet.
- **Custom exercises:** no link and no card.
- **Tips screen:** five tips, all visible, a title and at most two short sentences each (warm up, pick a weight, form
  first, rest, show up). Opened from a small "i" button by the Workouts title.

**Content source:** written for GainStreak (original text, nothing copied from sites or books), in C# in
`Core/ExerciseGuide.cs` next to the equipment (for the weight step), compound, tier and movement values, keyed by the seeded ids, like
`SplitGuides`. English, like the rest of the app. A test fails if a built-in has no entry. The developer reviews the text
in a generated table before it ships; the screens carry "General guidance, not medical advice."

## C. Rep range and weight hint

**Recommendations** (plus an own range on two − / + cards, From and To, 1–50, From below To):

| Name | Reps | One line | Isolation exercises |
| --- | --- | --- | --- |
| **Increase mass** | 8–12 | medium weight | 8–12 |
| **Increase strength** | 4–6 | heavy weight | 8–12 (only compound lifts go heavy) |
| **Increase endurance** | 15–20 | light weight | 15–20 |

An own range applies to every exercise as typed.

- **Set up:** step 3 of the Helper, or a "Rep range" row on the exercise page (next to "One side at a time"). The sheet
  there is the same: three recommendations, the two − / + cards, "No rep range", and the weight step behind one "Change" line
  (default 2 kg for dumbbells, 2.5 kg otherwise; 1 / 2 / 2.5 / 5). Off until set.
- **Weight hint, per working set** (`Core/WeightHint`, pure and tested): look at the working set before this one.
  - Reps **at or above the top**: "↑ Try 62.5 kg · Use" (that set's weight + one step).
  - Reps **below the bottom**: "↓ Try 57.5 kg · Use" (that set's weight − one step).
  - Inside the range: nothing.
  - For the first set of a workout, "the set before" is the first working set of the last time (Q1).
  - Warm-ups and drops are ignored. One side at a time: up needs both sides at the top; down if either is below.
  - Weight 0, or nothing left to take off: words only ("Try a harder version" / "Try an easier version").
- **Where:** one full-width line under the weight and reps boxes on the live card; the exercise page shows "Next time try
  62.5 kg". "Use" only fills the weight box (Per side mode: (suggested total − bar) ÷ 2); nothing is saved or filled by
  itself.
- **Research (3 December):** NSCA-based summaries put strength at 6 reps or fewer, size at about 6–12 and muscular
  endurance at 12 or more; ACSM gives novices 8–12 RM; muscle grows across a wide range of loads (Schoenfeld 2021). The
  usual "double progression" adds weight only once **all** sets reach the top, and seldom tells the lifter to go down;
  the per-set up and down rule is the developer's choice and reacts faster. Sources:
  [rep ranges study guide](https://app.achievable.me/study/cscs/learn/program-design-for-resistance-training-training-frequency-exercise-order-and-training-load-and-repetitions),
  [ACSM 2009](https://pubmed.ncbi.nlm.nih.gov/19204579/),
  [Schoenfeld 2021](https://www.mdpi.com/2075-4663/9/2/32),
  [double progression](https://legionathletics.com/double-progression).

## Code and data

| Part | Code | Data |
| --- | --- | --- |
| Content | `Core/ExerciseGuide.cs` (84 entries), `Core/GeneralTips.cs`, tests | none |
| Tips UI | `HowToSheetView`/`ViewModel`, `TipsView`/`ViewModel`, links in `ExerciseView`, link in `LiveWorkoutCardView`, navigation | none |
| Hint | `Core/WeightHint.cs`; `SetService` read and save; live card and exercise page; `RepRangeSheetView` (shared with step 3) | **migration** |
| Builder | `Core/RepRanges.cs`, `Core/WorkoutBuilder.cs`; `Services/WorkoutBuilderService.cs`; `HelperSheetView`/`ViewModel` (three steps, result, suggestions); Helper chip in the `DayView` header (new `IcWand`) | two columns |

**One migration** (the backlog expected none for the builder; the hint needs one):
`ExerciseBarSetting.RepRangeMin int?`, `RepRangeMax int?`, `WeightStepKg double?`, and `User.BuilderRepMin int?` and
`User.BuilderRepMax int?` (the remembered range). All nullable. Then the compiled model, an iOS Release build, backup tests. As with every
migration, a backup made after it can't be restored by an older build. Server: nothing.

Desktop: no new UI; it only has to build and start (the migration applies there too).

## Steps (large, so four; checks and a stop after each)

1. **5a Content:** `ExerciseGuide` + general tips + tests, and the text table for the developer's review.
2. **5b Tips UI:** How to do it sheet and its links, rest line, Tips screen. Screenshots and scrolling on both phones.
3. **5c Rep range and weight hint:** migration, rules, rep range sheet, hint. `dotnet build`, app tests, Android build, iOS Release sim.
4. **5d Build a workout:** rules (including suggestions), service, sheet, Helper at the top of the day page. Same checks, plus both phones.

5a comes first because 5b, 5c (dumbbell step, rest line) and 5d use it. One `CHANGELOG.md` entry under 0.28.0, with a
`**Migration:**` line for 5c.

## Decided

| Topic | Choice |
| --- | --- |
| Helper's place | top right of the day page |
| Day that already has exercises | up to three suggestions added one by one; a new list one link away |
| Inputs | three short steps: muscles, time (with No limit), rep range; no equipment |
| Rep range | named recommendations plus an own range on two − / + cards |
| Weight hint | under the boxes; after each working set, up at the top, down below the bottom |
| Tips | short |

## Accepted with the draft (pick first, 3 December)

| # | Question | Pick | Other |
| --- | --- | --- | --- |
| Q1 | Hint on a workout's first set | **from last time's first working set** | from last time's last set; no hint on set 1 |
| Q2 | "Increase strength" on isolation exercises | **keep them at 8–12** | 4–6 on everything |
| Q3 | Sets in a built workout | **3 working sets each, no planned warm-ups** | 4 for compounds; warm-ups on the first lift |
| Q4 | Saving a built list | **to the day Helper was opened from**; "Start today only" on a rest day | also create a new day in a custom split |
| Q5 | Variety | **least recently done + random, Shuffle** | fixed rotation of plans |
| Q6 | Tips on the live card | **a "How to do it" link opening a sheet** | expands inside the card |
| Q7 | Tips screen entry | **small "i" by the Workouts title** | a row in Profile |
| Q8 | Tip text | **I write it, you review the table; English** | you write it |
| Q9 | Weight step | **per exercise, default 2 / 2.5 kg** | fixed 2.5 kg |

## Default rep range (added 3 December, draft `PHASE_28_rep_range_default.html`, accepted)
- Profile → Settings → Training → Rep range: the three ranges, an own range, or Off (how everyone starts). No range is
  marked "Recommended" anywhere.
- An exercise follows the default unless it has its own range or "No rep range"; its sheet has "Use my default". A strength
  default keeps isolation exercises at 8–12. The weight step stays per exercise.
- The Helper starts step 3 on the default. Picking it saves nothing; another pick is saved on listed exercises without their
  own range. Exercises with their own range say "yours" in the list.
