# 0.29.0 backlog item 1: rework calories (research and audit)

Step 1 of 3 (audit, then mockups, then build after the pick). No code changed. Screenshots of today's flow:
`side-session-notes/.../calories/shots/01…06_*.png` (iPhone 17, 16 Dec; test account backed up and restored).

## What GainStreak does today (phones)

- **Data (already built, phones only, all local):** foods from a bundled USDA catalogue (offline), Open Food Facts
  (online name search and barcode, read-only) and the user's own foods; entries per meal (Breakfast / Lunch / Dinner /
  Snacks) with kcal and macros snapshotted; recents, favourites, Quick add (kcal, optional macros). The day's total is
  `CalorieLog.CaloriesConsumed`; macro goals exist (Phase 27). Nothing food-related goes to the server. **No paid
  database is used or needed.** Logging is **today only**; past days are read-only.
- **Calories tab:** ring card (kcal left, Goal, Eaten, target range, three macro bars), one lime **Manage food**
  button, Last 7 days, then a Calorie goal row and a Maintenance row (goal editing is a sheet).
- **Home:** one-row calories card plus lime **Manage food** (0.29.0 declutter; keep it).

## What it does badly (found walking it on 16 Dec)

1. **The tab never shows what you ate.** Meals and entries live only inside the Manage food sheet, under the search
   box and the New food / Quick add buttons ("Logged today" is the last block). After logging, the tab only shows
   totals. Every diary app shows the day's meals on the main screen.
2. **Everything goes through one "Manage food" sheet**, which is both the diary editor and the add flow. To change or
   delete an entry: tab → Manage food → scroll to Logged today → tap → Delete (4 taps). Adding from Recent is 2 taps
   (good); from search it is 3 taps plus typing.
3. **No per-meal add on the day view.** The meal is a segmented pill at the top of the sheet; the pill defaults to
   Lunch regardless of the hour and it is easy to log into the wrong meal.
4. **No re-logging shortcut beyond Recent.** No "copy yesterday", no copy a meal, no saved meals ("my usual
   breakfast"). Gym people eat the same few meals; this is the biggest missing speed-up.
5. **Search ranks catalogue names badly.** "chicken" lists "Fat, chicken", "Chicken spread", "Chicken, meatless"
   before anything you would eat; USDA names ("Frankfurter, chicken", "KFC, Popcorn Chicken 22 kcal · 1 piece") read
   oddly. No "breast", "cooked" or "raw" handling.
6. **Clutter in the sheet:** "Enter a barcode number" link plus the barcode button, a hint sentence, and New food /
   Quick add buttons all sit above the results; the result list is pushed down and partly hidden behind the tab bar.
   The "+" on a result logs the default serving at once (fast), but the row shows no confirmation except a notice
   that shifts the list down.
7. **Macros are bars without a goal read-out** until targets are set ("13 g" with a bar that is only a share);
   nothing says "30 g left". The ring and the bars say different things (remaining vs eaten).
8. **Last 7 days** is the only history: no way to see what a past day contained except tapping a bar, and a forgotten
   dinner from yesterday cannot be added (spec decision 3, "Later").

## Worth copying (and from whom)

I could not identify an app called "Eat & Track": a search finds only a "Food: Diary" listing whose developer is
"Eat and Track" with almost no description. I used the patterns the established trackers share instead (descriptions
from vendor pages and reviews, not hands-on testing):

- **Diary on the main screen, meals as sections with a "+" per meal** (MyFitnessPal, Lose It, Yazio, Cronometer): the
  day is the screen; the add flow opens from a meal's "+" so the meal is already chosen.
- **Remaining as the headline** (MyFitnessPal "Remaining = goal − food"; Lose It "Budget"): one number, calories
  left; macros underneath as "left" or "eaten / goal".
- **Add flow = search, with Recent / Frequent / My meals tabs** and a one-tap add (Lose It, MyFitnessPal); the
  barcode button sits inside the search field.
- **Quick add** as a small action, not a main button (MyFitnessPal, Cronometer, Lose It; Yazio lacks it).
- **Copy a meal or a day from earlier / saved meals** (all four): the reason diaries stay usable for months.
- **Swipe a diary row to delete**, tap to edit (iOS convention, Lose It, Cronometer).
- **Goal editing in one place** with a plain explanation, kept off the main screen (we already do this).
- Not worth copying: social feed, recipes import, AI photo logging, micronutrient tables, water, fasting,
  ad-style upsells. Each needs data or cost we don't have, or is clutter against the 0.29.0 "less crowded" goal.

## Directions

Free vs Premium: logging, the food data and history stay free (never lock the user's own data); the Premium plan only
lists nutrition correlations. None of these directions adds anything Premium. Nothing here touches the declined list.

### A. Diary on the tab (recommended)
- **Calories tab:** keep the ring card (headline "kcal left", macros as "left / goal"), drop the big Manage food
  button, and show **four meal sections** under it: name, kcal, the entries, and a **+** on the section header.
  Tap an entry to edit, swipe to delete. Last 7 days and the goal rows stay below, unchanged.
- **Add page (a full page, not a pop-up, per your note):** opens from a meal's "+" (meal already chosen, shown as the title; a small meal switch stays).
  Search first; the barcode button moves into the search field; "Enter a barcode number", "New food" and "Quick add"
  fold into one "More" row below the results. Result rows get a check mark and a toast when logged. The amount (grams or serving, the four numbers, Log) stays a bottom pop-up over the page.
- **Home:** the one-row card and its button stay; the button opens the sheet at the meal for the current time.
- **Effort:** medium (CaloriesView/ViewModel regroup, AddFoodView trimmed; reuses `FoodService.GetDayAsync`).
- **Risk:** low-medium (visual; the same entries and totals). iOS and Android share the UI.
- **Data / server:** none. No migration, no Contracts change.

### B. A plus fast re-logging
- Everything in A, plus: **Copy yesterday** (or copy a meal from a past day) as a button on each meal section, a
  **Frequent** list (the most-logged foods per meal) at the top of the add sheet, and better search ranking (foods you
  logged first; shorter names first; hide odd catalogue entries).
- **Effort:** medium-large (A plus a service method that copies entries and a ranking change in `SearchLocalAsync`).
- **Risk:** medium (ranking can surprise; copy must respect today-only logging and the day's total / points sync).
- **Data / server:** none for copying and ranking (`UseCount`, `LastUsedAt` exist). No migration.

### C. Full diary (A, B plus saved meals and past days)
- Adds **My meals** (save a meal's entries as one named item, log it with one tap), and **edit past days**
  (yesterday's forgotten dinner), plus a day picker at the top of the tab.
- **Effort:** large. **Risk:** high: reverses spec decision 3, recomputes points and streak for past days, and the
  points rules for a retro-logged day need a decision from you.
- **Data / server:** saved meals need a new table, so an EF migration (opens a phase) and a regenerated compiled
  model; backup/restore must include it. Still no server or Contracts change.

## Recommendation

**A now** (it fixes findings 1, 2, 3, 6 and 7 with no data change), **plus the copy-yesterday and Frequent parts of
B** if you want it faster to log (findings 4, 5). C is a later phase of its own. Mockups for the three are in
`docs/mockups/PHASE_29_calories.html`.

## For the build step (after you pick)
Checks: `dotnet build` and `dotnet test tests/GymApp.Tests` per sub-step; iOS screenshots; hub to check Android and
the light theme later (meal sections, swipe-to-delete on Android, sheet over the tab bar). CHANGELOG `## 0.29.0` entry
with a `**Migration:** none` line (A and B). Version stays 0.29.0.

## Data quality for Romanian users (user's note, 16 Dec)

- Open Food Facts counts for products sold in Romania (`ro.openfoodfacts.org`, 16 Dec): about **53,000** products, of
  which about **15,400 (29%)** have the nutrition facts marked completed and about **37,600 (71%)** are still "to be
  completed" (name and photo only). The flag is community-set, so treat it as approximate. This matches what testers see.
- Proposal: **search and barcode results only offer foods that have kcal** (hide or grey out the rest; a scan of a
  product without nutrition goes to "Add it as my food" with the name and barcode prefilled). Rank results with all
  three macros first. Add Romanian names for common USDA staples so "piept de pui" finds "Chicken breast".
- AI is not recommended as the food database (accuracy, per-call cost, needs a server proxy and sends meals off the
  phone, against "food data stays on the phone"). A later, optional step: read the nutrition table from a photo with the
  phone's built-in text recognition (no server), to fill in "Add it as my food" for products that lack data.

## Status (19 December 2026)

- **Direction chosen: A.** Built on the phones: meals on the Calories tab with a + per meal, tap to edit, swipe to
  delete; the add flow is a full page (Frequent / Recent / Starred, barcode button inside the search box, New food /
  Quick add / Enter barcode in one row); copy yesterday; macro bars read "eaten / goal".
- **Product direction (19-20 Dec):** no USDA catalogue search. Free tier: quick add, recents, favourites, own foods,
  barcode (Open Food Facts), and a nutrition label photo scan with on-device text recognition (step 2). Later: a
  bundled Romanian starter list from Open Food Facts (waiting for the licence reply: nothing bundled yet), a curated
  generic foods list, recipes. AI logging is a later Premium idea; nothing is built for it.
- **Removed (step 1):** `Catalog/foods.db` (2.3 MB, embedded and extracted to the data folder on first run, and the
  extracted copy (another 2.3 MB on phones that ran it) is deleted at start-up), `FoodCatalog` (loader and FTS search), `tools/food-catalog` (the
  builder), the Romanian alias list and the search ranking that only served the catalogue. `FoodSource.Usda` stays:
  foods an older build saved from the catalogue remain the user's own rows (recents, starred, past entries, the
  maintenance calculation read entries and snapshots, never the catalogue).
- Older sections above describe the audit as of 16 December and are kept as history.

## Step 2: nutrition label scan (19 December 2026)

- **Done:** the parser, `GymApp.Core/NutritionLabelParser.cs`, with 20 tests in `NutritionLabelParserTests.cs` (Romanian and
  English, two columns in either order, kJ only, serving only, US labels, values on the line below, upper case with
  recognition slips). It reads kcal, protein, carbs and fat per 100 g and per serving, never takes kJ for kcal, converts a
  kJ-only energy line, calculates per 100 from a serving column when the weight is printed, and leaves anything it cannot
  read empty with a plain note for the user.
- **Mockup:** `docs/mockups/PHASE_29_label_scan.html` (OK'd with two changes: no live viewfinder of our own, an edit note on the check screen).
- **Built (phones):** Scan label in the add page's bottom row (Enter barcode is a "Type barcode" link at the top right), the photo choice, the check screen (the New food form prefilled: the label's own kcal is prefilled in an editable Calories field and kept when protein, carbs or fat are edited; without a label kcal the field follows the macros. Decided by the user 20 Dec), Save and log / Save without logging, "No nutrition table found" with Enter it by hand, the barcode kept when it came from an unknown barcode. `OcrRows` joins recognised pieces into table rows (wrapped cells, tall header blocks).
- **iPhone:** `IosLabelTextReader`: system camera or photo library (`UIImagePickerController`), Apple Vision text recognition on the phone. Tested in the Simulator with a rendered Romanian label through the photo library: all four numbers, the serving and the per-serving column were read. `NSCameraUsageDescription` now mentions labels.
- **Android:** `AndroidLabelTextReader`: Google's ML Kit document scanner (camera and gallery in one Play services screen, no camera permission) and ML Kit Latin text recognition, both from Play services (`Xamarin.GooglePlayServices.MLKit.DocumentScanner` 116.0.0.5, `...Text.Recognition` 119.0.2.1), so no model is bundled. Builds; not run on a device or emulator.
- **Platform plan (as first written; see Built):** iPhone: Apple Vision text recognition (system framework, no size) behind a new `IPlatform`-style
  `ILabelTextReader`; the camera string in `Info.plist` changes (then delete `AppManifest.plist` and `nativelibraries/GymApp.iOS`).
  Android: Google ML Kit text recognition (`Xamarin.Google.MLKit.TextRecognition`, latest 116.0.1.10; the Latin model is bundled, a few MB
  per CPU architecture; not yet referenced: only the Play Services code scanner is), camera permission already declared for the barcode scanner.
