# Changelog

Versions follow the rules in the README: before 1.0, **0.&lt;phase&gt;.&lt;fix&gt;**, where the middle number is the implementation plan's phase and the last counts fixes within it. 1.0.0 will be the first public release.

## Next update

- **Tidier page tops (phones):** the space between a page's title and what's under it is now the same on every page. In the Inbox, **Mark all read** sits beside the title.
- **Week on one line (phones):** on Friends, **This week / All time** takes the whole width and the week's dates sit on one line under it.
- **One Sign-in row (phones):** Settings no longer has a separate **Password** row; open **Sign-in** to change or add your password. **Migration:** none.
- **Apple-only accounts on Android:** an account that signs in only with Apple was offered **Confirm with Google**, which could not work. Changing the email, password or username and deleting the account now say to do it on your iPhone, or to set a password with **Forgot password** first. **Migration:** none.

## 0.29.0

- **Barcode scanner reads more reliably (iPhone):** the scanner could stop reacting to barcodes while the camera was still showing. It now keeps reading, and zooms in a little so the barcode is sharp when it fills the frame. **Migration:** none.
- **Packaged foods are easier to find (phones):** **7days** and **7 days** now find the same foods, words written together work (**cocacola**), one wrong letter is forgiven (**ciocolta**), and when nothing matches three or more words, the search also shows foods that match all but one. The same product is no longer listed several times. **Migration:** none.
- **Shorter pop-ups and cards (phones):** pop-ups, sheets and reminder notifications say much less and show what each choice does. The missed-workout card shows the next 7 days for each option, what happens to your streak and the smaller week bonus. Finishing or ending a workout early shows the points on the buttons. Some texts that were wrong or left something out are fixed (delete account, shared splits, "Streak at risk" on days when it wasn't). **Migration:** none.
- **Portrait only (phones):** the app no longer turns sideways when you rotate the phone. **Migration:** none.
- **Messages that promised too much (phones):** the missed-workout reminder no longer comes when the streak can't be saved any more; vacation now says **Do today's workout first** when a workout is owed today; the delete-exercise pop-up only lists **PR history** when there is some; and **Streak at risk** still shows when ending a live workout if part of Home couldn't load. **Migration:** none.
- **No reminder while you work out (phones):** reminders such as **Today is Push** could still arrive during a live workout or a cardio timer. They are now held back while one is running; if you end a workout without logging it and the reminder time is still ahead, it comes as usual. **Migration:** none.
- **No false error while typing (iPhone):** a "Something went wrong" banner could show while filling in a form, from a fault in the keyboard handling that doesn't stop you typing. It is still written to the error log, without the banner. **Migration:** none.
- **Helper for choosing a split (phones):** a **Helper** button at the top right of the Splits page asks how many days you can train and how long you've been lifting (and, from 4 days a week with 6 months or more of lifting, what suits you best). It then suggests one of the built-in splits for the days you picked, with the week it gives you, the reasons and one other option. **Set it up** opens the split's page with the days chosen; nothing changes until you tap **Use this split**. **Migration:** none.
- **Weekdays beside the workout's name (phones):** on Workouts, each card shows its weekdays (Mon, Thu) next to the name instead of on a line below. Today's workout shows **Today** in place of today's weekday. **Migration:** none.
- **Titles and chips no longer cut off or wrap (phones):** a long exercise name on the live workout card no longer has the bottom of letters like **g** cut off. On Workouts, the set count moved to its own line under the workout's name, so **Today**, the weekdays and **Next up** have the full width. **Migration:** none.
- **Good for moved on a split's page (phones):** the **Good for** list is now inside **About this split** at the bottom, so choosing your week comes first. **Migration:** none.
- **Clearer rest-day line on a split's page:** it now says rest days keep your streak. It used to say they count toward it, which stopped being true in 0.18.1. **Migration:** none.
- **Privacy policy in the app:** **Profile → Settings** has a **Privacy policy** row that opens it. **Migration:** none.
- **Gym lists no longer use a backup server in Russia:** when GainStreak's own server can't answer, the app asks only the main public OpenStreetMap search server, twice, and no longer maps.mail.ru. **Migration:** none.
- **iPhone only for now:** the iOS app no longer has its own iPad version. **Migration:** none.
- **The gym map keeps its tiles (phones):** parts of the map you've already seen are saved on the phone (up to 50 MB) and reused for at least a week, so it opens faster, uses less data and still shows them offline. The server can also point the app at another map provider without an app update. The map credit now sits above the bottom sheet, and tapping it opens the provider's copyright page. If the map provider starts refusing the app, it tells the GainStreak server (the error code, app version and phone type, nothing stored), which alerts the developer. **Migration:** none; deploy the server for the alert and before changing provider.
- **Who uses an exercise (phones):** the exercise page's **Overview** shows a ring like the split page's: for the muscle group, what share of lifters do each exercise most, with the open one in lime. It appears once at least 10 lifters have numbers for that group, and custom exercises don't have it. Your phone sends only the built-in exercise you did most for each muscle group in the last 90 days, never your sets or weights (see the privacy policy). **Migration:** the server needs `migrate` (adds MainExercises) before it is deployed; nothing changes on the phone.
- **See how an exercise is done (phones):** **How to do it** now starts with a short looping animation for 46 exercises, at least 3 per muscle group and all the recommended ones, with the worked muscles in lime. It plays offline, only while the sheet is open. The other exercises show the text as before. **Migration:** none.
- **Recommended exercises (phones):** 23 exercises have a lime star after their name in the lists where you add or swap exercises and on the exercise page. It is a suggestion only: the order of the lists and what the Helper picks are unchanged. **Migration:** none.
- **PRs for one-arm and one-leg exercises count both sides (phones):** a personal record now shows like a logged set, **20 kg × 8/10** (left, then right). A heavier weight is still always a PR; at the same weight, both sides added together must go up (after 9/10, a 10/10 is a PR and a 10/9 is not). **Edit PR** has **Left reps** and **Right reps**, and the estimated 1RM uses the average of the two. Past sets everywhere read the same way instead of "L 8 · R 10". PRs are worked out again from your sets, so some past ones may appear or disappear; badges you earned stay. **Migration:** adds PrAdjustment.RepsLeft and RepsRight (phones).
- **19 more exercises (phones):** **Core:** Machine Crunch, Crunch, Side Plank, Captain's Chair Leg Raise. **Chest:** Decline Bench Press, Cable Crossover. **Back:** Machine Row, Straight-Arm Pulldown. **Shoulders:** Machine Lateral Raise, Front Raise, Barbell Shrug, Dumbbell Shrug. **Biceps:** EZ-Bar Curl, Machine Preacher Curl. **Triceps:** Machine Triceps Extension, Triceps Dip Machine. **Legs and glutes:** Smith Machine Squat, Step-Up, Machine Hip Thrust. Each has **How to do it** lines and the Helper can suggest them. If you had made your own exercise with one of these names, it is now the built-in one: you see it once, with all your sets, PRs and days, under the built-in's muscle group. **Migration:** adds the 19 exercises on the phone and moves your history from a same-named exercise of yours; nothing you logged is lost.
- **Set up an exercise you add or swap in during a workout (phones):** after you choose the exercise, a pop-up lets you pick its warm-up and working sets (for today only), rep range, whether you type the total or per side with a bar, one side at a time and the weight hint step. The next time you add the same exercise, or swap the same pair (say Incline press for Chest press), the pop-up shows what you chose with **Keep these** or **Change**. Several exercises go one at a time with **Next** and **Back**; closing the pop-up goes back to the list with your picks still ticked and nothing added. **Migration:** adds a small table for what the app remembers (LiveSetupMemories) and a column on live workouts (SetupSets).
- **Set up your exercises before a rest day workout (phones):** after you pick exercises on a rest day and press **Start**, the same pop-up now goes through them one by one (warm-up and working sets, rep range, weight entry, one side at a time, hint step) and the workout starts after the last one. An exercise you set up before shows what you chose, to keep or change. Closing the pop-up goes back to the list with your picks still ticked and nothing started. **Migration:** none (it uses what the pop-up for added exercises already added).
- **Scroll bar no longer covers the buttons in lists (phones):** in Weight history the scroll bar sat on top of each row's delete button; every scrolling list on the phones now keeps a small gap on the right for the bar. **Migration:** none.
- **Old catalogue foods no longer jump the queue in the food search (phones):** a food that came from the removed USDA list (for example "Bananas, raw") and that you logged only once and never starred now comes after the common foods and packaged foods, so searching "banana" lists "Banană" first. It is still found, and foods you starred or used more than once stay at the top. **Migration:** none.
- **Recipes in the food log (phones):** on the add page, **New recipe** (it replaces **Quick add**) lets you build a dish from ingredients: search any food (yours, the common foods, packaged foods, online), type the grams of each, and optionally the servings and the cooked weight. **Next** then shows the result on its own screen (per 100 g, per serving or the whole recipe, with a calorie split bar in the protein, carbs and fat colours and a small card with the numbers of each ingredient); the app saves the recipe as a food of your own, per 100 g and per serving (for example "1 bowl"), so it appears in search, Frequent, Recent and Starred and is logged by grams or by serving like any food. **Edit this recipe** in the amount pop-up changes it later; days you already logged keep their numbers, and so does a recipe when one of its ingredient foods is deleted. Old Quick add entries can still be opened and edited. **Migration:** adds one column (the ingredient list) to your foods on the phone; nothing is lost.
- **Calories has its own icon (phones):** the Calories tab, the Home calories card and the points list use a fork and knife; the flame now means only your streak. **Migration:** none.
- **Common foods in the food search (phones):** searching "pui", "banană", "mămăligă" or "chicken" now finds a built-in list of about 360 everyday foods: fruit and vegetables, meat, fish, eggs, dairy, bread, rice, pasta, mămăligă, beans, nuts, drinks and Romanian dishes (sarmale, ciorbe, mici, papanași…). Each has kcal and macros per 100 g and a usual serving (for example 1 banana, about 120 g). Your own foods come first, then these, then Open Food Facts. Diacritics and English names work ("mamaliga", "rice"). The numbers are estimates: tell us the ones that look wrong. What you logged keeps the numbers it had. **Migration:** none.
- **About 12,700 packaged foods from Romanian shops in the food search, offline (phones):** searching "lapte", "cascaval" or a brand like "Pilos" now also lists products from Open Food Facts that are built into the app (name, brand, calories, protein, carbs, fat and the serving when known), after your own foods and the common foods; typing or scanning a barcode finds them without internet. Foods you log keep their numbers as before. Profile shows the Open Food Facts credit and licence. **Migration:** none.
- **The Gym streak numbers stay during a live workout (phones):** the card's title, your days in a row, best streak and gyms this month are shown above the gauge while a workout is live, as before. **Migration:** none.
- **Cardio notification and Live Activity no longer show stale numbers (phones):** while the cardio timer runs, the Android notification used to freeze its bar and points when the app went to the background. It now shows the running clock and "Next point at 10 min" (20, 30), and paused or away from the gym it still shows the exact bar and points. On the iPhone, the Lock Screen and Dynamic Island ring is now one plain circle, without stops at 10 and 20 minutes, that fills by itself over the 30 minutes while the app is in the background, under the same "Next point at 10 min" line. The iPhone's workout Live Activity lost its progress bar too: it shows "3 of 5 sets" next to the ring, and the expanded island shows the sets and the percent. **Migration:** none.
- **Opening the live workout from the Lock Screen or notification keeps Home as it was (phones):** tapping the Live Activity, the Dynamic Island or the Android notification while the app is already on Home no longer rebuilds the page: it stays where you scrolled, and what you typed in the weight and reps boxes stays. From any other screen it still takes you to Home. **Migration:** none.
- **"Try ..." hint no longer disagrees with the weight box (phones):** with a rep range of 5–9, a first set of 55 kg × 10 and last week's second set at 60 kg, the second set's box holds 60 kg, and the line used to say "↑ Try 57.5 kg" as if it were raising the first set. An "↑ Try" line now only shows when it is heavier than what the box holds; the "↓ Try" line shows when it is lighter. Everything else about the hint is unchanged. **Migration:** none.
- **Workout on the Lock Screen (iPhone):** the exercise you're on now sits directly under the day's name, on the Lock Screen and in the opened Dynamic Island; there used to be a gap between them. The number of sets moved to the end of the progress bar, and in the Dynamic Island so did the percent. A long exercise name now takes two lines instead of being cut off. The Android notification is unchanged. **Migration:** none.
- **Only the Drop button for drop sets (phones):** the "＋ Drop after set N" link under the sets is gone. Press **↓ Drop** beside **Next** to log the set and add its drop, also on the last set of an exercise. If you pressed **Next** by mistake, open the **Workout** back to that exercise, tap the set to change it and press **↓ Drop** there. **Migration:** none.
- **Progress arc waits for your drop sets (phones):** when the set you log with **↓ Drop** finishes an exercise, the page no longer scrolls up and the arc at the top no longer fills at once. It moves after you log your drops and press **Done** (or **Cancel**, or log the third drop). **Migration:** none.
- **Rest time follows the rep range (phones):** the rest line in **How to do it** now depends on the exercise's rep range: 3–5 min for 1–5 reps, 2–3 min for 6–8, 90 sec – 2 min for 9–12, 1–1.5 min for 13–20 and about 1 min above that. A range of your own goes by its middle. With no rep range set it shows what it did before. **Migration:** none.
- **Recent PRs in yellow (phones):** the **Recent PRs** card on Home now matches the PR tag and the PR line in the live workout: a soft yellow glow and outline on the card, a round yellow trophy at the start of each row, and the sets in PR yellow instead of lime. Each row now shows the exercise name across the full width with the set and date beneath it, and the share button is an outlined yellow circle instead of a lime icon. **Migration:** none.
- **Recap PRs in yellow (phones):** the **PRs** card in the weekly recap now looks like **Recent PRs** on Home: a soft yellow glow and outline, a trophy by the title, and each PR with a round yellow trophy, the exercise name, the set in yellow and its day. **Migration:** none.
- **A roomier Add exercise sheet (phones):** **Add exercise for today** opens on **Today's muscles** (the muscles of today's workout), then a short **Not trained this week** list. Rows have more room, with the muscle under the name, the last set on the right and a round tick. What you picked shows as chips above the button (tap one to remove it). The long note about points is gone. **Migration:** none.
- **Finishing a workout (and cardio) shows the arc and the points (phones):** when the workout, or the workout plus cardio, is over, any new badges come first (Next, Done). Then Home plays the finish: the page eases up, the arc catches fire, and the level card counts **all** the points in one go (the workout's and the cardio's together, also when you started the cardio from inside the workout). **Migration:** none.
- **Trophy in the PR tag (phones):** the yellow **PR** tag on an exercise in the live workout shows a trophy instead of a lightning bolt, like the "PR:" line on the card. **Migration:** none.
- **One PR in the live workout (phones):** the **PR:** line on an exercise's card and the yellow **PR** tag in the list now use the same record, your best ever from earlier days (the same one Home's Recent PRs, the exercise page, points and badges use). Before, the line showed the best of this split day, so you could beat one and not the other. Beat it with a working set and the line goes up and the tag shows up together. The weights and reps filled in from last time are unchanged. **Migration:** none.

- **Home, less crowded (phones):** the calories card is one line ("0 / 2,100 kcal · 2,100 left", or "no goal yet") with **Manage food**; the full card lives on the Calories tab. The week legend sits behind the **(i)** next to **This week**. "Streak alive, nice." is gone, "1 days" reads "1 day", the "#3 of 3" line under Friends is gone, the offline notice shows once, and an empty last week no longer gets a "Last week" card (when it does, it says "last week"). The "Gym streak" title matches the other cards, and the step in **Get set up** just names the days that still need exercises. **Migration:** none.
- **Live workout, less text (phones):** while a workout is live, the "Calories, PRs and friends come back…" line is hidden (the Gym streak numbers stay). "Tap an exercise to do it now." and "Tap a logged set to change it." show only during your first 3 workouts. "EXERCISE 1 OF 3" and "of 3" in "Set 1 of 3" are gone (the arc and the set boxes show it), finished rows have just the check (and PR tag), "Changing" is the one word for editing a set, and "Every set is logged. Tap one to change it." is gone. **Migration:** none.
- **Workouts, a day and an exercise (phones):** the day page footnote is just "Removing an exercise keeps its logged sets and PR." and the split name and "Exercises" title are gone. The Workouts tab drops the date line and "today is Pull", and empty days have just the **Add exercises** button. An exercise page has one row under the name (muscle and **How to do it**), shows the date only for a past day, and the PR legend only when it tells bars apart. **Migration:** none.
- **Personal record on the exercise page (phones):** the card now looks like the other PRs: a yellow trophy, "20 kg × 5" in yellow on one line with the date, and round share and edit buttons beside the title. **Migration:** none.
- **Calories, Friends, Inbox, Profile and recap, less text (phones):** Calories shows "Log a day to see your week." until a day is logged. Friends has one list: leaderboard rows open the friend, **Your friends** folds into one row, "pts" is a column heading, and the friend and sent counters show only near the limit. The empty Inbox shows only "You're all caught up" and **Find friends**. Profile has **⚙ Settings** beside the title, a shorter featured-badge line, and no "Recently earned" that repeats it. The recap drops the "Front view" and "Back view" captions and shows the muscle-tap hint until you've tapped one ("1 exercise done"). **Migration:** none.
- **Calories shows your day (phones):** the **Calories** tab lists Breakfast, Lunch, Dinner and Snacks under the ring, with what you ate in each and a **+** on every meal (lime for the meal that fits the hour). Tap a food to change its amount, or swipe it left and tap **Delete** (swipe all the way and it deletes at once). The big **Manage food** button on the tab is gone; Home keeps its **Manage food** button, which opens the add page at the current meal. **Migration:** none.
- **Scan a nutrition label (phones):** on the add page, **Scan label** takes a photo of a nutrition table (or a picture from your photos) and reads it on your phone: no internet, no limit, nothing is sent anywhere. English and Romanian labels. You get a **Check the numbers** page with the label's own calories and protein, carbs and fat per 100 g (worked out from the serving when that is all the label gives), a note about anything it was unsure of, and empty amber boxes for what it could not read. Type the name, fix anything wrong (the calories stay as the label says unless you change them), then **Save and log** (it opens the amount) or **Save without logging**. The food joins your own foods, so it shows up in search, and scanning its barcode finds it later if you scanned the barcode first. **Enter barcode** is now **Type barcode** inside the barcode scanner. **Migration:** none.
- **Per-side total on one line (phones):** in a live workout, the line under the weight in Per side mode ("= 40 kg (10 × 2 + 20 bar)") sits under both boxes on one line instead of wrapping onto two. **Migration:** none.
- **Macro bars always show a goal (phones):** protein, carbs and fat read **eaten / goal** (for example 13 / 150 g) and fill toward it, on Calories and on Home, as soon as you have a calorie goal. Without your own macro goals, the goals come from your body data, or a 30 / 40 / 30 split of your calorie goal. **Migration:** none.
- **Adding food is a full page (phones):** **+** opens **Add to Lunch** (tap the title to switch meal) with search, the barcode button inside the search box, and buttons for your own foods in one row at the bottom (hidden while you type). The **+** on a result still logs one serving at once and turns into a tick; tap the food itself to pick the amount in a pop-up that shows how many calories you have left after it. **Migration:** none.
- **Copy yesterday and Frequent (phones):** an empty meal whose meal yesterday had food shows **Copy yesterday's lunch · 850 kcal**; one tap copies it (+10 points once if it gets you on target). The add page opens on **Frequent**, the foods you log most for that meal, with **Recent** and **Starred** beside it. **Migration:** none.
- **Food search covers your own foods and Open Food Facts (phones):** the built-in US food list (about 8,000 foods, 2.4 MB) is gone, so search no longer lists foods like "Fat, chicken". Search finds the foods you have logged, starred or created, and Open Food Facts products when you are online; with nothing typed you see Frequent, Recent and Starred. Foods you already logged keep their numbers and stay in your Recent, Starred and past days. The credit line in Profile names Open Food Facts only. **Migration:** none.
- **Same look everywhere (phones):** the back button on the day, exercise, recap and similar pages is a chevron beside the title, like Settings. **Manage food** is lime on Home too. Today is orange in the Workouts and recap week strips, as on Home. Home's Friends card shows the same rows as the Friends tab, and values in the Calories rows use the Settings style. Done marks in **Get set up** are filled lime circles like the live workout's. **Migration:** none.
- **Light theme and small fixes (phones):** the protein number (and its bar) is dark green instead of lime on the pale tiles in light theme (food amount pop-up, recipe Nutrition screen, macro tiles); the meal arrow after "Add to Breakfast" no longer shrinks; the "Give the recipe a name." message goes away once you type a name; the end-workout sheet reads "End this workout early?" (your sets are kept). **Migration:** none.
- **New barcode icon (phones):** the scan button in the food search, and **Scan with the camera**, now show a scan frame with bars. **Migration:** none.
- **Type barcode moved into the scanner (phones):** the link at the top of the add food page is gone. Tap the barcode icon, and if the code won't scan, tap **Type barcode** on the iPhone camera screen, or the enter-code-manually button on Android's scanner. **Migration:** none.

## 0.28.0

- **Scrolling from a text box (phones):** dragging up or down with your finger on a box you aren't typing in now scrolls the page, and the keyboard stays closed. It used to hold the page still and open the keyboard. Tap the box to type, as before. **Migration:** none.
- **Lime boxes instead of blue (phones):** the box you're typing in now has a **lime** outline instead of the blue one (a darker green on the light theme, so it shows on white). Selected text is black on lime and the drag handles are lime; drop-down lists and loading bars that used blue are green too, also on phones that have their own accent colour. **Migration:** none.
- **Fix a mistyped set (phones):** on an exercise's page, tap a day in **History** to change a set's weight or reps, or delete a set (its drop sets go with it), then **Save changes**. Your PR, last time and charts follow. Fixing an earlier day doesn't change its points or your streak, and badges you already have stay. Sets can't be added there. **Migration:** none.
- **Underscores in "Also block" (phones):** in **Report or block**, the checkbox now shows the whole username; it used to drop underscores ("alex_page" read as "alexpage"). **Migration:** none.
- **Friend page and "Trained together" (phones):** tap a friend on the leaderboard or in **Your friends** to open their page. It shows you and them side by side (points this week, total points, level, streak, badges), the days you **trained together** (same gym, same day, last 30 days), the gyms they checked in at lately and their badges. In **Your friends** the whole row now opens the page and says, for example, "Trained together 3×". **Remove friend** and **Report** moved to the bottom of the page, as red outlined buttons. Gyms and days show only when your friend shares check-ins; custom gyms don't count. **Migration:** none.
- **Sign in with Google and Apple (phones):** **Log in** and **Create account** now have **Continue with Google** (both phones) and **Continue with Apple** (iPhone only) under the username form, and **Log in** fits on one screen without scrolling. On **Create account**, the **I agree to the Terms of Use** box now lines up with its text. A first sign-in asks you to **choose a username**; if that email already has an account with a password, you log in with the password once and the two are linked, never merged silently. In **Profile > Sign-in** you can link or unlink Google and Apple, and **Add a password** (a way back in if you lose the Google or Apple account). An account with no password confirms rename, email change, password and delete with the Google or Apple sheet instead of a password. Deleting an Apple account also revokes it with Apple. The buttons show only when the server has the sign-in set up, so older versions and the beta server without it look as before, and older app versions keep working (an account made with Google or Apple can't log in on them until you add a password). **Migration:** server database (`AddSocialSignIn`: linked sign-ins and short-lived sign-in checks); run `migrate` before deploying the server.
- **Workouts across midnight (phones):** a late workout no longer stops at midnight. A workout (and a cardio session) that starts at 23:00 can run until 01:00 or later and counts as one workout on **the day it started**, with the same streak day and points. It still stops by itself after **4 hours**, so a forgotten one ends at 03:00. If you start a workout on one day and it is still open after midnight, you finish it before starting the next day's; and the "you missed yesterday" choice waits until it is finished. **Migration:** none.
- **Live workout: drop on this set, PR line, amounts from last workout (phones):** a new **↓ Drop** button sits beside **Next** on a working set: it logs the set and goes straight to the drop after it, also on the last set of an exercise (no more going back). The line under the exercise name now shows **PR:** with a trophy and your best set of this exercise on this workout day (or your all-time PR when this day never did it; nothing before your first set), instead of "Last time, set N". The weight in the box now comes from the same set of your last workout of this day, set by set (warm-ups, each hand and drops too); the reps show as grey hints. With fewer sets last time, the extra sets keep the weight of the set before. At the bottom of the card, **Start cardio** and **Finish workout** now share a line, both with an outline, and drop mode no longer shows the "Drop after set N" heading or the "Lighter, no rest" note. **Migration:** none.
- **Muscle map: helper muscles and tapping (phones):** an exercise now also works its helper muscles, which count **half an exercise** on the map. A bench press counts 1 for Chest and half for Shoulders and Triceps, so a muscle can read 2.5/4. "Exercises done" still counts each exercise once, and your own exercises have no helper muscles yet. **Tap a muscle** on the front or back figure, on its chip under the map or on its row in All muscles to see what trained it and on which days (helpers marked "also works"); tap it again or press ✕ to close. A tap just beside a thin muscle picks it too. The share picture uses the new counts. **Migration:** none.
- **Flame logo without the black box (phones):** the flame at the top left of every screen, and on the log in, create account, forgot password, confirm email and profile setup screens, now sits directly on the page with its lime outline, instead of inside a black rounded square. The app icon and the start screen are unchanged.
- **Popup buttons no longer cut off (phones):** in "Continue your workout?", **Continue** and **Finish workout early** now sit one above the other, so the text fits.
- **Calmer gauge label (phones):** the small text above the big word on Home's gauge (for example "WORKOUT IN PROGRESS") is smaller and less spread out, with a bit more room below it.
- **New exercise page (phones):** an exercise's page no longer has boxes for weight and reps; you log sets in the live workout. The page now has three tabs: **Overview** (personal record, Weekly stats and last time), **History** (the days you did it and the sets) and **Settings** (planned sets, one side at a time, rep range, Total / Per side and the bar). **Fix a past set** is not here yet.
- **Pounds in your workouts (phones):** if your units are imperial (Profile), the live workout, the exercise page, the "I went today" popup, the weight-step chooser and the recap now show and take **lb** instead of kg: weight boxes, Per side and bar, last time, the "↑ Try" hint, PR text, the top set chart and the lifted total. A weight you type reads back as typed (135 stays 135). Drop sets drop to the nearest 5 lb, and the weight step offers 2, 5 or 10 lb. Saved workouts don't change; switching units just shows them the other way. **Migration:** none.
- **Per side total no longer cut off (phones):** under a bar exercise's weight, the line "= 40 kg (15 × 2 + 10 bar)" now wraps onto a second line on the exercise page and in the live workout instead of running off the edge, also with long numbers like 127.5 × 2 + 20 bar.
- **Weekly recap (phones):** tap **Recap ›** on Home's This week card (it also shows "3 of 4 workouts · 2 PRs so far") to see a week at a time, with arrows back to your first week; this week shows "so far".
  - **Muscle map** first (Premium later, free for now): front and back figures coloured by how close each muscle got to its weekly target (the app's own guide), a colour key, and an **All muscles** list with each count. It counts exercises: each exercise counts once per day you train it, warm-ups don't.
  - The **workouts ring** with the day strip, streak and PRs, and the kilograms lifted. Tap a day you trained to see its workout: name, PRs, each exercise's best set and the volume.
  - Your **PRs** (the first three, the rest under **Show more**) and one **Friends** card: your new badges as a grid, then everyone's points and badges this week or last week, with gold, silver and bronze for the top three; tap a friend to compare badges.
  - On **Monday and Tuesday**, Home shows a **last week** card with See recap and Share; close it with ×.
  - **Share** (at the bottom of the recap, **Share so far** for this week) makes a picture of the week to send through the phone's share sheet or save to Photos: the workouts ring, streak and new PRs, the muscle map with the five most trained muscles, and up to three PRs. No friends, points or badges are on it. On iPhone, the first **Save Image** asks to add photos.
  - Workouts now keep the name of the day they were logged as, so old weeks still say "Legs" after you change your split.
- **Level card shows points as 2 / 100 (phones):** the line under the bar ("98 points to Novice") is gone; the title now reads, for example, "Beginner · 2 / 100 pts".
- **Points animation (phones):** when a workout, a cardio session or a check-in earns points, Home's level card now plays it: the bar grows to its new value in fire colours, like the ring in a live workout, and settles back to lime. On a level-up it fills to the end, the flame rises over the level square, which heats up and turns into the next number, and the bar fills to what is left. With **Reduce Motion** (iPhone) or **Remove animations** (Android) on, the card just updates. After a workout the cardio question comes first; the level card only changes once you skip it or finish the cardio, then the badges you earned show first, and once you close them Home scrolls to the top and plays the points. The gym and share questions wait for the animation and come back a second after it ends.
- **PR card (phones):** share a personal record as a picture. On an exercise's **Overview** tab, tap the share icon next to **Edit PR**; on Home, tap the share icon on a row of **Recent PRs** (a PR you just set shows there right after the workout). The picture shows the exercise, the record before and the new one, and the gain (for example "+5 kg · +5.3%"), in kg or lb as your units say, with the GainStreak flame and nothing personal on it.
- **Opens faster:** the app no longer waits for the server before showing Home, so a slow or sleeping connection doesn't keep you on the loading screen (up to 10 seconds before). If the server then says your session ended, you're taken to Log in as before. Starting after an update still takes a moment longer, once.
- **Loading animation (phones):** while GainStreak opens, the flame now draws itself: a lime line climbs up both sides from the bottom and meets at the tip, while the small yellow centre is already there, then the amber and the orange-red fill up around it. The animation always plays through once (under 2 seconds) before the app shows, and repeats if the app is still loading. With **Reduce Motion** on (iPhone) or **Remove animations** on (Android), the finished flame stays still. The black box behind the flame is gone here and on the phone's own first screen (the iPhone launch screen and Android 12+'s splash, which also lost its circle), which stay still. The loading screen is now black even when your phone is in light mode (it was white).
- **Opens a little faster on Android:** the database's one-off set-up now starts as the app opens instead of after the logo screen, which took a few seconds on some starts.
- **New checkboxes:** every checkbox in the app is now a lime square with a black tick that draws itself in when you tap it. With **Reduce Motion** on (iPhone) or **Remove animations** on (Android), it just switches.
- **No more stuck splash after an update:** if the app was closed or killed in the middle of starting after an update, it could sit on its logo screen on every later start. It now clears the leftover and opens normally.
- **Android's Back goes one step at a time:** with a sheet or popup open, one press could count twice, skipping a step in the Helper or also leaving the screen behind the popup.
- **Legs have their own badges:** leg lifts (quads, hamstrings, glutes, calves, and the Deadlift) now count towards three new badges with higher weights, and the old ones count your **upper body** (Core included).
  - **Ground Shaker:** lifetime leg volume, from **T. rex** (8 t) through **Titanosaur** (70 t) and **Walking excavator** (600 t) to **Colossus** (2,000 t).
  - **Tree Trunks:** 2×, 3×, 4× or 5× your body weight in one leg set.
  - A new **secret badge** for one very heavy leg set.
  - **Heavy Lifter**, **Bodyweight Club**, **Triple Digits** and **Light Weight, Baby!** no longer count leg lifts.
- **Your badges are counted again, once,** on the first start: Heavy Lifter, Bodyweight Club, Triple Digits, Light Weight, Baby!, PR Breaker, PR Week and Weigh-in Habit are earned again from your history under the new rules, so some can go down or disappear. Your other badges stay. One sheet shows what's new and what changed.
- **Weigh-in Habit counts Apple Health and Health Connect weigh-ins** from the day you started using GainStreak. Older imported ones don't count; weigh-ins you type always do.
- Friends on an older version don't see the new leg badges until they update.
- **PRs count once per session:** only your best working set of the day is compared with all your earlier days, so an exercise gives at most **one PR per day**. Two or three rising sets used to count two or three PRs.
  - **Your history is recounted** with the new rule. Your current record doesn't change, but the first day of an exercise is now just its starting point, and the **PR Breaker** and **PR Week** badges count fewer PRs.
  - **Live workout (phones):** once you finish an exercise with a new PR, it gets a **yellow ⚡ PR** tag in the exercise list. A PR from an exercise you didn't finish shows in **Recent PRs** after the workout.
  - On the exercise page only the day's best row turns lime, and saving a better set later the same day says **Today's PR is now …**.
- **Exercise page, new order (phones):** your **Personal record** (now smaller) is at the top, then **Weekly stats**, **Today's sets** and **Last time**. The **Top set per session** chart is gone from phones.
- **Change your username (phones):** **Profile → Settings → Username** opens **Change username**. Type the new name, your current password, and tap **Change**.
  - **Friends see the new name straight away** in their list, the leaderboard, their inbox and the map. Your friendships, shares, badges and stats stay as they were.
  - **Your invite link and QR code keep working**, even ones you already shared or printed; whoever opens them sees your new name.
  - **You sign in with the new name** from then on. The old one stops working, and anyone can take it.
  - **Once every 30 days.** The sheet tells you the date when you can change it again. Changing only capital letters ("alex" to "Alex") is always allowed and doesn't start the 30 days.
  - The same rules as a new account: 3 to 32 letters, digits, `_`, `.` or `-`, at least one letter. The sheet checks as you type; a name someone already has is refused when you tap **Change**.
  - It needs a connection: offline, the sheet says so and **Change** stays off.
- **Show password everywhere:** every box that asks for your password now has **Show password**, as Log in and Create account already did: **Change email**, **Change password** (one button for all three boxes), **Delete account** and **Change username**.
- **Backup and restore (phones):** **Profile → Settings → Backup and restore** saves your history to a file you keep, and brings it back.
  - **Back up now** saves a `.gainstreak` file wherever you pick: Files or iCloud Drive on iPhone, Google Drive or Downloads on Android. It holds this account's workouts, sets, PRs, splits, body data, calories and foods, badges and settings, never your password.
  - **Restore from a file…** shows what's in the backup next to what's on the phone (workouts, sets, weigh-ins) before anything changes. Restoring **replaces** this account's data on the phone with the backup's, and **Back up this phone first** (on by default) saves what's there now before it does.
  - **Moving phones:** a backup made on an iPhone restores on Android and the other way round. Sign in to the same account on the new phone, then restore.
  - A backup goes back into the account it came from, or into an account with no workouts yet. It's refused while a workout is running, and a backup from a newer GainStreak asks you to update first.
  - Your streak, points and badges come back with it, and Friends see them once the app syncs.
  - The Settings row shows when you last backed up. The phone's own iCloud or Google backup may already cover the phone itself; this file is yours to move and keep.
  - **Export to a spreadsheet:** **Export CSV files** in the same sheet sends two files through the share sheet: `sets.csv` (every set, with date, workout, exercise, muscle, kind, weight and reps) and `workouts.csv` (each workout day, with exercises done, check-in at the gym, cardio minutes, sets and volume). Weights are in kg, with a pounds column too if you use imperial units. They open in Numbers, Excel or Google Sheets and can't be restored.
- **Drop sets in the live workout (phones):** right after you log a working set, **＋ Drop after set 2** appears under the sets. Tap it to log a lighter set straight after, with no rest.
  - The weight starts about 20% lighter (to the nearest 2.5 kg) and the reps hint is the set before it. **Log drop** saves it and offers the next drop, lighter again; **Done** goes back to your next set. Up to 3 drops after a set.
  - After the last set of an exercise the card moves on as usual, and the next card offers **＋ Drop after Chest press set 3**, which takes you back for the drop.
  - Drops show as **↓ 65×10** next to their set, and as **↓ Drop** in **Last time** and on the exercise's page. Tap one to change it, like any set.
  - **How they count:** like a working set for your lifetime volume and reps (Heavy Lifter, Rep Machine), but never for a PR, never as one of the exercise's planned sets, and not for the heaviest-weight badges.
  - Editing the day's sets on the exercise's page or in the check-in keeps a drop a drop, and removing a set removes its drops too.
- **One side at a time (phones):** for exercises done one arm or one leg at a time, a set now has one weight and **Left** and **Right** reps.
  - Turn it on with **One side at a time** on the exercise's page, for any exercise. It's on from the start for the one-sided built-ins (One-Arm Dumbbell Row, One Arm Cable Pushdown, Bulgarian Split Squat, Preacher Hammer Curl), and it's only for you.
  - In the live workout, Left and Right sit beside the weight; the keyboard's Next goes weight, left, right, then logs the set. Sets show as **20 · 12/10**, and **Last time** as **20 kg · L 12 · R 10**.
  - **How it counts:** a set counts once, with its better side as its reps, for points, volume and PRs. One side can be 0 (it failed), but not both.
  - On the exercise's page each set shows its type on top and **KG**, **L** and **R** side by side underneath. Turning the switch on copies the reps you typed to both sides, and turning it off keeps the better side.
- **The live workout card keeps what you're typing** when the workout refreshes in the background (for example right after a set is saved on Android), instead of starting the set over.
- **Quick swap (phones):** machine taken? **⇄ Swap** under "Skip for now" on the live workout card swaps the exercise for another, for today only; your split stays the same. The picker opens on the same muscle group, with last time's top set beside each exercise. The replacement takes the planned one's place and sets and counts toward the workout, points and streak in its place. A tag says "Instead of Cable Fly" with **Undo** until its first set is logged; sets already logged before the swap stay with the exercise they were logged on.
- **Add an exercise for today (phones):** "＋ Add exercise for today" at the end of the live workout's exercise list adds one or more exercises to today's workout only; your split stays the same. They join the end of the list as "added today", with the sets they have on another of your days (else 3 working sets), and a ✕ takes one off again until its first set. They count toward the workout like the planned ones, so an added exercise you don't finish lowers the share of exercises done, and can lower the points; the picker says so.
- **How to do it (phones):** under the exercise's name on the live workout card, **ⓘ How to do it** opens a short sheet for that exercise: **Setup**, **Avoid** and **Breathe** in one sentence each, how long to rest, and "Not medical advice.". It follows the card when you swap, add or pick another exercise. The same link sits beside the muscle on the exercise's page. Built-in exercises only; your own exercises have none. Back, ✕ or a tap outside closes it.
- **Tips (phones):** the small round **i** beside the **Workouts** title opens five short tips (warm up, pick a weight, form first, rest, show up). Back goes to Workouts.
- **Default rep range (phones):** **Profile → Settings → Training → Rep range** sets one range for every exercise: the same three choices, your own From and To, or **Off** (how it starts). Each exercise's page then says "Your default · Increase mass" (with strength, isolation exercises stay at 8–12). Change only the exceptions: pick another range on that exercise ("Only this exercise"), **No rep range** to turn its hint off, or **Use my default** to go back. With a default on, the weight hint shows on every exercise.
- **Rep range and weight hint (phones):** a **Rep range** row under "One side at a time" on the exercise's page opens a sheet with three choices: **Increase mass** (8–12 reps), **Increase strength** (4–6; isolation exercises like curls stay at 8–12, since only big lifts go heavy) and **Increase endurance** (15–20). Or set your own From and To (1 to 50) with − and +, or pick **No rep range**. **Change** under it sets how much the hint adds or takes off: 2.5 kg, or 2 kg per dumbbell, unless you pick 1, 2, 2.5 or 5 kg. Nothing is saved until Save; back, ✕, Cancel or a tap outside leaves it as it was. Off until you set it, for your own exercises too.
  - With a range, the live workout card shows it after the set ("Set 2 of 3 · 8–12 reps"). When the working set before reached the top of the range, a line under the boxes says "↑ Try 62.5 kg" (one step more); below the bottom, "↓ Try 57.5 kg"; inside, nothing. The first set looks at last time's first working set. Warm-ups and drops are left out, and nothing shows while you change a logged set. One side at a time goes up only when both sides reached the top.
  - **Use** puts the weight in the box (in Per side mode, what goes on each side) and the line goes; nothing is saved by itself. With nothing on the bar, or nothing left to take off, the line says "Try a harder version" or "Try an easier version" instead.
  - The exercise's page shows "↑ Next time try 62.5 kg" above Today's sets, from today's saved sets.
- **Helper (phones):** a **Helper** chip with a wand at the top right of a day's page (Workouts → a day) builds a workout for you, from the built-in exercises.
  - **An empty day:** three short steps. **Which muscles?** (Full body, Upper, Lower, Push, Pull, Legs, or pick muscles; the day's name picks one for you), **How long have you got?** (30, 45, 60 or 75 min, or **No limit** for a full session of up to 10 exercises) and **How many reps?** (the rep range choices, or your own From and To; your default range if you set one; otherwise Increase mass at first, then what you used last). **Build workout** shows the list: each exercise with "3 sets × 8–12 reps", about how long it takes at your own pace ("≈ 45 min · 15 sets"), **Shuffle** for another list, ⇄ to swap one (also for a machine your gym doesn't have) and ✕ to remove one.
  - Big lifts come first, then the smaller ones, with no two versions of the same movement, and exercises you haven't done in the last week come first, so it isn't the same list every time. When too few exercises fit what you picked (Calves alone, say), the list is shorter and a line says why.
  - **Save to <day>** puts the list in that day with 3 working sets each, and you're back on the day's page to change it like any list. If the day already has exercises, pick **Add to its list** or **Replace it** first. On a rest day, **Start today only** starts it once as today's workout without saving it. Saving or starting sets the picked rep range on exercises that don't have their own yet; one you set yourself is never changed (the list marks it "yours"), **No rep range** stays, and with a default range, picking the default saves nothing.
  - **A day with exercises:** Helper shows how many exercises each of the day's muscles has and up to three to add, each with why ("No biceps exercise yet"). **+ Add** puts it at the end with 3 sets. When nothing is missing, at 8 exercises or over 75 minutes, it says the day looks complete. **Build a new list instead** opens the three steps.
  - Back closes the swap list first, then goes back a step; ✕ or a tap outside closes the Helper.
- **Warm-ups count in the progress (phones):** the percent and the set count in the Dynamic Island and on the Lock Screen now include warm-up sets, planned or logged beyond the plan, so a workout with warm-ups no longer sits at 0% through them. Drops and extra working sets still don't count, and a finished exercise counts all of its plan even if a planned warm-up was left out. Points are unchanged.
- **Workout progress notification (Android):** while a live workout is open, a silent ongoing notification shows the day and the percent of sets done (warm-ups included), the exercise on the card, a progress bar and the running timer, like the iPhone's Live Activity. Tapping it opens the app; it goes away when the workout ends, or by itself when the session stops (4 hours, or midnight). It has its own "Workout progress" channel in the system settings.
- **Live Activity ring, no longer cut off (iPhone):** the progress ring in the Dynamic Island (expanded, compact and minimal) and on the Lock Screen is drawn inside its frame, so its outer edge is no longer clipped, with a slightly thicker stroke and a stronger track so it reads at a glance. The Lock Screen's ring is a little larger so "100%" fits inside it.
- **Tapping the live workout notification opens the live workout (phones):** the Live Activity (iPhone) and the ongoing notification (Android) open the app on Home, where the live card is, instead of wherever it was left.
- **Badges earned during a workout wait until it ends (phones):** a badge or tier that unlocks while a live workout (or a cardio session) is open no longer pops up over your sets. When the workout ends, they come up together after it, one after another with Next, and Done on the last.
- **Starting a workout opens at the top (phones):** tapping Start workout on Home, from the widget's Start control or from the day picker now scrolls the page to the top, where the arc and the exercise card begin, instead of leaving it where the button was.
- **Time left (phones):** during a live workout, a lime pill in the ring says about how long is left, for example "≈ 20 min left" ("Almost done" under 5 minutes). It is the sets still to do times your own pace from your latest workouts, or 3 minutes a set until there are three. The iPhone Lock Screen shows it under the running timer; the Android notification beside the set count.
- **The streak in the top bar keeps up:** it now changes as soon as you finish or undo a workout; before, it showed the old number until you opened another screen.
- **No streak line during a workout (phones):** while a live workout or a cardio session is open, the line under the streak ("Log today's workout to keep your streak." and the like) is hidden, since it makes no sense there. The streak count stays, and the line comes back when the session ends.
- **The ring fills after each finished exercise (phones):** the half-circle on Home counts exercises, and it moves only when you finish one. Right after the last set of an exercise, the page eases up to the top of the live screen, and only then does the ring fill, so you always see it. Other sets move nothing. With the phone's reduce-motion setting on ("Reduce Motion" on iPhone, "Remove animations" on Android) the page jumps to the top and the ring updates at once.
- **Last time, set by set (phones):** the live workout's "Last time" line now follows the set you're on ("Last time, set 3: 75 kg × 8") instead of always showing last session's best set, and changing a logged set compares it with the same set from last time. When what you type beats it (more weight, or more reps at the same weight), that box gets a lime edge and a tag says by how much ("↑ +2.5 kg on last time").
- **Last time means this split day:** Push's Chest Press no longer shows Upper's Chest Press. "Last time" (the live workout, the check-in's "Use last time", and the exercise page's placeholders and "Fill from last time") is the last time this split day did the exercise, and any day's when this day never has. A day you saved sets without checking in counts only then.
- **Today's sets, simpler (phones):** the Warm-up sets and Working sets counters are gone. Each set's ✕ removes it, and **＋ Warm-up** (added after the other warm-ups) and **＋ Set** at the bottom add one; a line under them still counts the sets. The plan for next time follows the rows, as before.
- **Start workout comes back after Undo.** Undoing today's check-in on Home left an empty space where the button should be, until the app was restarted.
- **Timișoara's gym list is corrected:** the map and the gym picker now show the gyms OpenStreetMap was missing, with the right names, checked one by one against the chains' own sites. This needs no app update. A phone loads a city's gyms again every 30 days, so to see the changes now, tap the refresh button (↻) in the gym picker.
  - **Added:** Gym One 2, World Class Shopping City, BeFit Hanover, BeFit Modern, Iguana Modern, Stay Fit Central, Stay Fit Nord, Stay Fit Giroc and 27Fit. A workout at one of them now counts as at a gym.
  - **Renamed:** the World Class at VOX Technology Park is now **BeFit VOX**, and Smartfit Studio 2 is **World Class Buziașului**. Past workouts there keep their gym.
  - **Removed:** a yoga studio that was listed as a gym. Past workouts there keep it.
  - Without a connection to the server, the app reads OpenStreetMap directly, and that list doesn't have these corrections until the server answers again.
- **Reordering a workout day's exercises works on phones again:** on a day long enough to scroll, dragging an exercise by its handle (⋮⋮) scrolled the page instead, and the exercise stayed faded. Now the handle moves the exercise, and swiping anywhere else on the list still scrolls the page. The "Drag to reorder" tip no longer pops up under your finger.
- **"Away from …?" asks again after a missed location:** when your phone couldn't get a location in time, Home waited 6 hours before looking again, so a trip could go unnoticed. Now it tries again after about 15 minutes.
- **The Inbox number shows up on its own:** a new friend request or share now shows its red number next to Inbox right after you sign in, when you open the app or come back to it, after a sync, and about once a minute while the app is open. Before, it often showed only after you'd opened the Inbox once. With no signal, the last number stays instead of disappearing.
- **A short wait between feedback messages, and between reports:** after you send feedback, or report someone, the next one can go 10 minutes later. Feedback and the report popup say when ("You can send again at 14:35."), with Send greyed out until then; blocking still works at once. The wait is the same for everyone and is checked by the server, so it keeps protecting the developer's inbox from spam. Older versions of the app see "Too many tries" instead.
- **Friends and Inbox refresh when you come back to the app**, so a friend's new name (or a new request) shows without leaving the screen.
- The desktop doesn't get Change username, Backup and restore, How to do it, Tips, Rep range or the Helper (it stays as it is for the presentation).
- **Cardio is its own session (phones):** **Start cardio** sits under Logged on the finished-workout screen, small inside the live workout card, also once every exercise is done ("Finish Push and start cardio?"), and under Start workout on Home (on a rest day it is the lime, leading button). The "Add a cardio session?" prompt after a workout stays, restyled in sky blue. While cardio runs, Home shows only the streak and the timer (like the live workout); the rest comes back when you finish. Badges earned in the workout wait for the cardio question and show after the cardio ends or is skipped. The runner is the drafts' line figure, not an emoji. The timer card fills the screen under the streak counter, all in sky blue: the time in big digits in the middle, a bar of three segments for 10, 20 and 30 minutes (+1, +2, +3 centered under them), a "Next point in 5:33" chip, and Pause and Finish cardio low on the card. After **Finish and start**, the badge sheet and the gym question wait until the cardio ends.
- **Cardio on its own counts on a rest day:** from 10 minutes it adds a streak day and cardio points, but no workout points. On a training day with no workout nothing is saved as a day. It runs without a gym check when there is no verified workout. Cardio done before a workout the same day is added to that workout, and several sessions on one day add up.
- **Cardio on the Lock Screen and in the notification:** the iPhone Live Activity shows a runner in a ring that fills over the three steps, with the running time (island and Lock Screen); Android's ongoing notification shows "Cardio · +N pt", a bar toward the next point, the time, and Pause / Finish cardio buttons, or "Save 14 min" after you leave the gym.
- **A new training day reminder (phones):** under **Today is *workout***, it now says "You still have time to train today, go to the gym and start your workout!" It no longer mentions your streak. The missed day reminder is unchanged.
- **Home in pounds:** with imperial units, **Recent PRs** and the last-time weights on **Today's workout** now show lb. They showed kg whatever you picked. The workout and exercise screens still use kg.
- **Migration:** the server's database (`UsernameChange`: when you last renamed, and a short history of your previous usernames for moderation; `GymOverrides`: the reviewed gym corrections, filled from `GymOverrides.json` by the `gym-overrides` command). The app's database: `PerHand` (left and right reps on a set, and the "One side at a time" switch) `QuickSwap` (the live workout's swaps for the day) and `AddedExercises` (exercises added to it for the day) and `CardioOnlyLog` (a log made by cardio alone on a rest day) and `RepRange` (each exercise's rep range and weight step, and the range the workout Helper remembers) and `DefaultRepRange` (the default rep range, and No rep range per exercise) and `RecapWorkoutName` (the name a workout was logged under, filled in for older workouts from their split day, and the week whose "last week" card was closed). A backup made with this version can't be restored by an older build. Drops need no change of their own: a drop is a new kind of set in the existing column. The badge changes need no migration; the server also sends when your account was made, so deploy it with this version.

## 0.27.2

- **Desktop catches up for the presentation (run from source, no release):** the desktop app now has the phones' **Calories** screen (ring, macro bars, **Manage food**, past-day card, macro goals) and the **Body** card on Profile (weight chart, **Log**, **History**). The old Weight card is gone.
- **Map: the gym card's button is now "Set my gym":** it used to say "Check in first" until you had logged a workout, then "I trained here today". It now makes that gym **your gym** (the white dot, which distances are measured from) in one tap, with no workout needed, and shows "Your gym" once it is. Today's gym is still set from the Today line and Home's gym prompt, and a gym in a city you're only visiting can't be your gym. Phones and desktop (shared screen).
- The desktop still has no live workout or live location: you log a workout you already did that day, as before.
- **Profile:** only one **Vacation** card shows (phones showed two), and the **Calorie goal and maintenance** button is gone; the goal is on the Calories screen. On the desktop the two columns are balanced: **Home city** moved under **Body data**.
- **Calories on the desktop:** a wide window shows the screen in two columns, today's card and the goal on the left, **Last 7 days** on the right.
- **Home on the desktop:** **Calories** and **Friends** sit side by side on top, with **Recent PRs** and **Today's workout** below; a hidden card no longer leaves a gap.
- **Create account:** the **Terms of Use** checkbox no longer overlaps its text.
- **TestBench:** **Load demo data** (or `--seed-demo`) fills a local demo account, alex, with five weeks of workouts, weigh-ins, a week of food, badges and four friends in Timișoara who share their gym check-ins on the map. There is also an empty account, new_user, for showing the first start. The TestBench now always shows badges.
- **Migration:** none.

## 0.27.1

- **Invite links from Instagram (and other apps' browsers) open the app:** Instagram, Facebook, TikTok and similar apps open links in their own browser, which never hands an invite link to GainStreak, so your friend always ended up in TestFlight, even with the app installed. A phone that opens an invite link in a browser now sees a page with **Open in GainStreak**, which opens the app at the invite, and a button to get the app. On Android, **Open in GainStreak** goes to Google Play when the app isn't installed. If nothing happens, the page says to open the link in Safari or Chrome. Your friend needs this version of the app for **Open in GainStreak** to go straight to the invite.
- Links opened from Messages, WhatsApp, Mail or the camera keep opening the app directly, as before.
- **Text that ran off the screen on phones:** the "… is now your split" confirmation and the Map's "Today logged at …" note now wrap (the note's **Undo** and close buttons stay on screen). So do a long gym name in the cardio card and in the live workout's "At … ✓" pill, and the gym form's "OpenStreetMap only knows the street here." and its address.
- **Adding a custom gym on a phone:** the gym list drew over the **Add a gym** form, the form ran under the **Cancel** button, and tapping **Name** often did nothing. While the form is open it now takes the list's place and scrolls on its own; the list comes back when you save or cancel.
- **Changing today's gym on a narrow phone:** in **Where did you train today?**, **Cancel** ran off the right edge. **No gym today** now has its own row above **Add custom gym** and **Cancel**.
- **Custom gym names** can be up to 40 characters (was 60), so they fit on the map, the cardio card and the live workout. Gyms you already named keep their names.
- **Fewer scroll bars (phones):** pages scroll without a bar; only lists (gyms, exercises, history) keep theirs.
- **Home after a workout (phones):** once today's workout is finished, **Today's workout** moves down under **Recent PRs**, just above **Friends**, folded; **Show** opens its exercises.
- **Live workout (phones):**
  - **Skip for now** goes to the next exercise and leaves the skipped one where it is in the list (marked Skipped); it still comes back once the others are done.
  - **Finish** is no longer beside **Next**: a **Finish workout** link sits at the bottom of the card, where **End workout** is before half the exercises are done (only one of them shows at a time).
  - With every exercise done, **Finish workout** finishes straight away, without asking again.
  - Logged sets read "1: 60×8" in slimmer chips (three fit on a row), and a dumbbell exercise says **Per dumbbell** under the weight.
- **After a workout:** "Want to log your gym?" and "Show this check-in to friends?" wait until you've answered **Continue with a cardio session?**, instead of covering it.
  Home no longer flashes for a moment before the cardio screen.
- **Adding exercises to a day:** an exercise picked from **Add exercises** shows **Add exercise** instead of **Save sets**, and pressing it goes back to the Add exercises list for the next one.
- **Exercise page on small phones:** the **Warm-up sets** and **Working sets** pills and the **reps** boxes no longer cut off their words.
- **Live Activity (iPhone):** an orange flame before the day's name, and a dumbbell in the progress ring in the Dynamic Island (also when it shares the island with music or a timer). The island's bottom row shows the exercise and the percent.
- **Live Activity count fixed:** right after **Start workout**, the Lock Screen could keep showing the starting numbers while you logged your first sets. It now updates from the first set. (Warm-ups still don't count toward the sets; only working sets do.)
- **Weigh-in Habit counts weigh-ins you log in GainStreak:** weigh-ins that come over from Apple Health still give Bodyweight Club your body weight, but they no longer build the Weigh-in Habit badge. Log your weight in the app to keep the run going.
- **Body data:** with Apple Health not connected yet, a **Sync with Apple Health** row at the top connects it. Once every body data field is filled and you have no calorie goal yet, saving shows **Set calorie goal**, which opens Calories with the goal sheet open (a weigh-in isn't needed). In the calorie goal's custom macros, the **g** now sits outside the number boxes.
- **Apple Health shares what you allow:** if you share only some things (say height but not weigh-ins), those still fill in; one type GainStreak can't read no longer stops the others.
- **Dark by default (phones):** the app, the sign-in screens included, now starts dark. Accounts still set to **System** move to **Dark**; switch back under **Profile → Theme** (System follows your phone).
- **Migration:** the app's database (data only: `Users.ThemePreference` from System to Dark).

## 0.27.0

- **A calmer Calories screen (phones):** the first card is now **Calories**, with a bigger ring that fills in lime as you eat and turns red once you're over your target range. Beside it, **Goal** and **Eaten** in plain numbers and your target range. **Last 7 days** fills the rest of the screen; **Calorie goal** and **Maintenance** sit just below, a short scroll away.
- **Macro bars:** under the ring, protein, carbs and fat each have a bar with "eaten / target" ("90 / 144 g"). A macro past its target turns red. Without targets, a bar shows that macro's share of the day's calories.
- **Manage food:** the **Add food** button is now **Manage food**. With something logged, the sheet opens at today's list, where you can change or remove an item.
- **Past days:** tap a past day's bar in **Last 7 days** for a card with that day's ring split into protein, carbs and fat, the grams and percentages, how it went against that day's goal, and **See what you ate**.
- **Macros for what you type:** a **New food** and a **Quick add** now ask for protein, carbs and fat (0 is fine) and work out the calories for you ("= 330 kcal"). Foods from the catalogue and Open Food Facts keep their label values; one with calories but no macros asks for them first.
- **Calorie goal, macros first:** pick **Lose**, **Maintain** or **Gain**, then **Recommended** or **Custom**.
  - **Recommended** sets protein, carbs and fat in grams per kilo of body weight, different for men and women, a little more carbs the more active you are, and your goal is what they add up to. It never goes under the safe minimum. It follows your weight as a 2-week average and only moves when that changes by a kilo, so one heavy morning doesn't change your targets; when it does, the Calories screen tells you once.
  - **Custom:** type your own grams; the calorie goal is worked out from them. **Start from recommended** fills them in to adjust.
  - A goal you set before this update stays as it is until you pick one of the two.
- **Maintenance:** the row shows your maintenance calories and opens **Profile, Body data**.
- **Home (phones):** the calories card matches the Calories screen: the same ring, Goal and Eaten, macro bars and **Manage food**.
- **Profile (phones):** a new **Body** card with your weight chart, **Log**, **History** and **Body data**. **Vacation** has its own row. **Body data** now shows only your measurements.
  - **The weight chart** works like Apple Health's: **W / M / 6M**, touch and hold then slide to read any day under your thumb, swipe sideways for earlier weeks, or tap a day.
  - **History** lists every weigh-in by month, with the change since the one before, and lets you delete one.
- **Gyms load much faster** and no longer fail when the public map server is busy: in Romania the app now gets a city's gyms from the GainStreak server, in well under a second. Elsewhere, or if our server can't answer, it asks the public map server as before. Gyms are the same OpenStreetMap data, refreshed weekly.
- The desktop app doesn't change.
- **Migration:** the app's database (`MacroGoals`, `MacroPlan`: macro targets and the goal's mode) and the server's Postgres (`OsmGyms`: the gyms table). Run `migrate`, then `import-gyms --country romania` once, before deploying the server, and schedule `import-gyms` weekly. 0.21.0 and later keep working.

## 0.26.1

- **Home (phones):** the date and greeting above the level card are gone, so the level card and the whole **Gym streak** card now fit on one screen without scrolling. The streak line ("Do Push today to keep your streak.") moved into the streak card, with a lime strip when a workout is still owed today and ice blue on a rest day. The level card is smaller, with **History** on the title line, and the streak number, **Best streak** and **Gyms this month** share one row. The gauge is bigger.
- **Settings button (Profile):** the sliders icon in the corner is now a **Settings** button with a gear and the word, so it's easy to find.
- **Body data:** the **Weight** card now shows on the Body data page too. Before, the Home setup card and Calories sent you there to add your weight, but the page had no weight field, and the step stayed open until you logged it from Profile.
- **Your QR code:** the QR sheet is smaller, so it fits without a scroll bar.
- **Finding gyms in a city:** the loading line and the error message wrap on narrow screens instead of running off the edge. A server that doesn't answer within 20 seconds now makes the app try the other one, instead of giving up.
- The desktop app doesn't change.
- **Migration:** none. The server doesn't change.

## 0.26.0

- **Food log (phones):** Calories now keeps what you ate, not just one number. **Add food** (on the ring card, or **+ Add** next to a meal) opens a sheet with **Breakfast / Lunch / Dinner / Snacks**.
  - **Search:** type a food and your own foods and recent ones come first, then generic foods from a USDA catalogue that is built into the app and works offline, then packaged products from Open Food Facts when you're online. Names follow your phone's language where Open Food Facts has them.
  - **Scan a barcode:** the barcode button opens the camera; point it at a packaged food and it opens at its amount. No camera access, or no camera? **Enter a barcode number** types it instead. On Android the scanner is Google's and downloads once on first use ("The scanner is getting ready" until then).
  - **Barcode not found:** **Add it as my food** saves it under that barcode, so the next scan finds it, or **Search by name**.
  - **The amount:** grams or millilitres, or a serving where the food has one; calories, protein, carbs and fat update as you type, then **Log**. Star a food to keep it near the top.
  - **Your own foods:** **New food** (per 100 g or per serving, with an optional serving) and **Edit this food**. Editing a catalogue or Open Food Facts food makes your own copy. Numbers that look wrong (more than 100 g of macros per 100 g, no energy) open the form to fix first.
  - **Quick add:** type just a number of calories, with an optional label, as before; it shows as "Quick add".
  - **The day adds itself up:** the Calories screen lists each meal with its foods; tap one to change the amount or delete it. The ring, week bars, Home's card, streak and the +10 points for hitting your target all read the day's total, so nothing about points changes. Days you logged before as one number show as "Logged as a total".
  - **Past days** show their meals read-only; you log today only. Changing a food later never changes what you logged.
  - **Privacy:** what you eat stays on your phone. A barcode or search text goes to Open Food Facts with no account or identifier. The camera only reads the number; nothing is recorded. Profile's About credits USDA FoodData Central and Open Food Facts.
- The desktop app doesn't change.
- **Migration:** the app's database (`FoodLog`: foods and food entries). The server doesn't change, and 0.21.0 and later keep working.

## 0.25.0

- **Badges (phones):** GainStreak now awards badges for what you already log. Profile has a new **Badges** card; **See all** opens the badges screen.
  - **21 badges to work towards** in four groups: Consistency (Streak, Perfect Week, On Ice, Weekend Warrior, Split Finisher), Strength (PR Breaker, Heavy Lifter, Century, Bodyweight Club, Rep Machine, Exercise Explorer, PR Week), Body & health (Fuel Streak, Weigh-in Habit, Cardio Minutes) and Social & gyms (Regular, Explorer, We Go Jim, Recruiter, Top of the Board, and a Monthly Challenge from December).
  - **Levels:** most badges climb from **Steel** to **Lime**, **Fire** and **Blaze**. One-time badges are lime. Heavy Lifter shows how much you've lifted in all: a car, an elephant, a blue whale, a space station.
  - **18 hidden badges** show as a dashed **?** with a hint until you earn one. No spoilers here.
  - **The badges screen** shows how many you have, the closest one to earn next and an **All / Earned / Locked** switch. Tap a badge for its rule, its levels and your progress ("61 t / 150 t", in lb if you use pounds).
  - **Earned is earned:** a badge or level is never taken away, even if you later edit or delete the log that earned it.
  - **Your history counts:** the first start after updating awards what your past logs already earned, quietly, with one sheet: "You earned 9 badges from your history".
  - **New badge sheet:** earning a badge or a new level shows a sheet with its level, **Share with friends** and **Done**. Several at once: swipe through them.
  - **Badges don't add points,** so levels and the leaderboard work as before.
- **Featured badge:** one badge shows on your avatar's corner, after your name on the friends' leaderboard and next to your name in a gym's card on the map (tap the pin; pins themselves stay plain). You can feature a secret badge too: friends who haven't found it see a **?** instead, and the picker tells you so. Until you pick one it's your highest level, newest first. **Change** on the Badges card opens a picker with a preview, or **Show no badge**.
- **Friends' badges:** tap a friend on the leaderboard or in the friends list, or **Badges** in a gym's card on the map, to see their badges: their featured badge, how many they have, how many you both have, and **All / Both have / Only <name>**. Under each badge you see how you compare: your level ("You: Fire"), or **You:** with a green check or a red cross. A hidden badge you haven't earned stays a **?**. Offline, the last copy shows with a note.
- **Friends can see my badges** (on the Badges card, on by default): off hides your badges and your featured badge from friends everywhere.
- The desktop app doesn't change.
- **Migration:** the app's database (badges, featured badge, sharing) and the server's Postgres (`UserBadges`, invite records, featured badge and sharing on users). The server keeps the last 21 days of uploaded stats for last week's leaderboard. Run `migrate` before deploying the server. 0.21.0 and later keep working.

## 0.24.1

- **A clearer map:** the Map's streets are drawn at full strength instead of dimmed, so the grey haze over the map is gone, and zooming in and out no longer leaves darker and lighter patches while new tiles load.
- **The map fills the Friends tab:** on the phones it now runs right up to the top bar, with rounder corners, and the **Leaderboard / Map** switch floats on it instead of sitting on a black strip above it.
- **One pill on the map:** on the phones the map keeps just **Today / 7 days / 30 days**, a little slimmer. **Latest / All visits** moved to the map settings (the sliders button) as **Every gym visited**: off shows each friend at their latest gym, on shows a pin at every gym they went to in that time.
- **More room for the map:** the map's bottom sheet no longer has the **Today · Check in** row on the phones; check in from Home. The sheet starts with **Your gym**, so more of the map shows.
- **No grey square on the top bar:** touching the bell (Inbox) or your avatar (Profile) no longer flashes a grey square behind it.
- **No migration.** The server doesn't change.

## 0.24.0

- **Home Screen widgets on the iPhone (iOS 17 and later):** long-press the Home Screen, tap **Edit → Add Widget** and search for GainStreak.
  - **GainStreak (small):** one widget, four choices. Long-press it, **Edit Widget**, and pick **Streak**, **Level & points**, **Today's plan** or **Body**. Each copy keeps its own choice, so two can sit side by side.
  - **Today's plan (medium):** today's day of your split and its exercises, with last time's top set, as on Home.
  - **Progress (medium):** your streak next to your level and points.
  - **Body (medium):** your weight with its trend, and this week's steps from Apple Health. **Edit Widget** picks whether the weight change is over 7 or 30 days.
  - **Overview (large):** streak, level, today's plan, weight and steps. **Edit Widget** can hide the weight and steps row.
  - **Tap a widget** and the app opens where it points: the streak on **Home**, the level on the **points history**, the plan on **today's workout day** (Splits on a rest day), weight and steps on **Profile → Body data**.
  - **They follow the app:** the streak turns orange once today is logged, and says when a day is pending, a rest day, missed or on vacation. They update when you log something, change screens or leave the app, and move on to tomorrow's plan at midnight. If the app hasn't been opened since, they ask you to open it rather than guess.
  - **Light and dark** follow the phone. Logged out, they show no one's data.
- **Control Center controls (iOS 18 and later):** **Start workout** opens Home and starts today's workout (on a rest day, the exercise picker), **Today's plan** opens Home and **Log weight** opens Body data. Add them from Control Center's **+**.
- **Steps on the widgets** need Apple Health on in Profile; without it the Body widget says so. Nothing from the widgets leaves your phone.
- Android and the desktop app don't change.
- **No migration.** The server doesn't change.

## 0.23.1

- **Profile is tidier on the phones:** it now shows just you: your streak, level and points, your weight, and two rows for **Body data** and **Vacation**. The body data row sums it up ("Male · Age 28 · 180 cm · Active") with your maintenance estimate under it; tap it to edit. Unsaved edits wait there and the row says so.
- **Settings:** the new button at the top right of your profile card opens a list of **Email**, **Password**, **Notifications**, **Apple Health** (Health Connect on Android), **Home city** and **Appearance**, each showing what it's set to. Tap one for its page; the arrow at the top (or Android's back) takes you back. **Send feedback**, **Log out** and **Delete account** are at the bottom of the list.
- **Edit body data** in Calories and **Fill in your body data** on Home open the Body data page straight away.
- **Apple Health asking something?** Its row says **Needs an answer** until you pick, so the question isn't missed now that it's a page away.
- **New switches** that spring across with a check when on, in Profile's settings and the Map's settings (Visible to friends, Ask for gym). The training day reminder's time is set on two wheels right in the card, no popup.
- **Avatar letters:** an avatar without a picture shows one letter for a one-word username ("cristi" → C) and two for two words split by `_`, `.` or `-` ("andrei.m" → AM), everywhere: the app bar, Profile, friends, the leaderboard, the Inbox and the map's pins.
- **New usernames need a letter:** one made only of digits (and `_`, `.`, `-`) is refused with "Your username needs at least one letter." Existing accounts keep theirs. Digits before a letter don't count for the avatar: "1cristi" shows C.
- The desktop app doesn't change.
- **No migration.** The server refuses digits-only usernames too (it shares the rule), for every app version.

## 0.23.0

- **Health Connect (Android):** turn it on in **Profile → Health Connect**, and choose in Android's sheet what GainStreak may use. It's off until you do. It works like Apple Health on the iPhone.
  - **Saved to Health Connect:** your finished workouts (with the day's name), your cardio sessions and the weigh-ins you log. Fix a weigh-in or undo a workout and Health Connect follows; the last 30 days are kept in step.
  - **Read from Health Connect:** weigh-ins from a smart scale or another app fill the days you haven't logged; your height fills an empty field, and where Health Connect says something different, the card asks **Use Health Connect's** or **Keep mine**; your steps of the last 30 days suggest an activity level (**Use it** / **Not now**). Health Connect has no birth date or gender, so those stay yours to fill in.
  - **Your typed values win,** nothing from Health Connect earns points or changes your streak, and it never leaves your phone.
  - **Turned something off in the sheet?** The card says what isn't saved, and **Open Settings** takes you to Health Connect, where **App permissions** has GainStreak.
  - **Android 13 or older:** Health Connect is a separate app there. Turning it on opens it on Google Play; install it and turn it on again.
  - **Turning it off** stops reading and saving; what's already in Health Connect stays there.
- **The privacy policy** has a Health Connect section.
- **No migration:** it uses the same settings as Apple Health. The server doesn't change.

## 0.22.0

- **Friend notifications on your phone:** GainStreak tells you when someone sends you a friend request, accepts yours, or adds you with your QR code, even when the app is closed.
  - **Tap it** and a request opens the **Inbox** on **Requests**, ready to accept; an accepted request or a new friend opens **Friends**.
  - **Turn them on** in **Profile → Notifications → Friend requests**, or with **Turn on** on the card in Friends, which shows once you have friends or requests. If you already allowed notifications for Reminders, they're on from the start.
  - **While the app is open,** a notification shows at the top, unless you're already on the Inbox or Friends: then the list just updates.
  - **Only on this phone,** and only for the account signed in on it. Logging out stops them at once, and another account signed in on the same phone never gets yours.
  - **What's sent:** Apple or Google deliver each notification with your friend's username and what happened, nothing else. Declined, cancelled or removed requests and blocks never notify anyone.
  - **No more than one** "wants to be your friend" from the same person in 12 hours.
  - On the iPhone and on Android; the desktop app doesn't change.
- **Profile:** Reminders moved into the new **Notifications** card, next to Friend requests.
- **The privacy policy** has a row for the push token, and says what Apple and Google see.
- **Migration:** server Postgres (`PushDevices`: one push token per signed-in session, deleted with it) and app SQLite (`AddFriendNotifications`: the Friend requests switch and the card's Not now).
## 0.21.2

- **Uploads that could go missing:** when the server was busy (its rate limit), slow, or your session had ended, the app treated the answer as a final "no" and dropped the upload. Your points, check-ins, picture or the sharing setting then stayed out of date for friends until you changed them again. They now wait and go on the next sync, as they do offline. This matters most for **turning sharing off**: that now always reaches the server.
- **Turning sharing on:** if the check-ins got to the server before the setting, they waited up to 15 minutes. They now go right after the setting, in the same sync.
- **Removed or blocked friends offline:** someone you removed or blocked could still show in the friends list, the leaderboard or on the map if you opened those with no connection afterwards. They're now gone from all three at once. The same goes for a request you accepted, declined or cancelled.
- **Faster with a long history:** Home, the check-in popup, the live workout card and the rest-day exercise picker read only the sets they show (today's and each exercise's last session) instead of every set you ever logged. With three years of workouts they load two to three times faster.
- **Server, account safety:** changing your email or password and deleting your account now allow 10 tries a minute at the current password; after that the app says "Too many tries". Email codes sent at the same moment are each counted as a try. Neither needs an app update.
- **Phone polish:**
  - **Get set up** on Home is one checklist: the next step is open with its button, the others are rows you tap (a lock marks a step that waits for the one before). Home no longer repeats "Pick a split" in the streak card and Today's workout.
  - **Split cards** say their days a week once, are about half as tall, and the whole card opens the split. A custom split keeps **Edit** and **Delete** under it.
  - **This week** on a new account no longer shows red crosses for days before you picked a split or logged a workout.
  - **Buttons dim when pressed**, so a tap is acknowledged at once.
  - **Switches** in Profile are lime when on, not the system's blue.
  - **Smaller fixes:** the scroll indicator no longer covers the right edge of cards, Home's level card is as wide as the others, the birth date boxes line up, and Calories says "No days logged yet" where it said "0 of 0 logged days on target".

## 0.21.1

- **Signing up on a busy network:** a mistake when signing up, such as a username that's taken, no longer uses up a try. Many phones on one mobile network can now sign up within the same hour, where five tries used to block everyone sharing that network's address for an hour.
- Only the server changes, so no app update is needed.

## 0.21.0

- **Add friends with a QR code:** in **Friends → Add friends**, tap **Show my QR code**. A friend scans it with their phone's camera, and GainStreak opens on their Friends tab with **"yourname wants to be your friend"**. They tap **Accept** and you're friends at once, with no request to wait on.
  - **No app yet?** The link takes them to the App Store or Google Play first. Once they have the app, they scan again.
  - **Copy link or Share** to send it in a message instead. The link works the same as the code. On a computer, the link shows the QR code to scan with a phone.
  - **Reset link** makes a new code and link; the old ones stop working. Use it if a link got somewhere it shouldn't.
  - **Offline:** the sheet shows your saved link. Opening someone's link offline says so, with **Try again**.
  - **Opened before you've signed in?** Sign in first, and Friends opens with the invite.
  - **The usual rules hold:** 50 friends at most, and a code from someone you blocked, or who blocked you, doesn't work. Your username isn't in the link.
- **The privacy policy** has a row for the invite code.
- **Migration:** `FriendInvites` on the server (a new `FriendInvites` table: one code per account, deleted with it) and in the app's SQLite (the same table, for the TestBench's local mode).

## 0.20.0

- **Your workout in the Dynamic Island (iPhone):** leave the app during a workout and the Dynamic Island shows how much of it you've done, as a ring and a percent. Touch and hold it for the day, the next exercise, your sets so far and a running timer. iPhones without a Dynamic Island show the same on the Lock Screen.
  - **The percent counts working sets:** 7 of 15 planned sets is 47%, so it moves with every set. Warm-ups and extra sets don't count.
  - **It goes away** when you finish or end the workout, or when it stops by itself after 4 hours or at midnight.
  - Needs iOS 16.2 or later, with Live Activities allowed for GainStreak in Settings.
- **Apple Health (iPhone):** turn it on in **Profile → Apple Health**, and choose in iOS's sheet what GainStreak may use. It's off until you do.
  - **Saved to Health:** your finished workouts (with the day's name), your cardio sessions and the weigh-ins you log. Fix a weigh-in or undo a workout and Health follows; the last 30 days are kept in step.
  - **Read from Health:** weigh-ins from a smart scale or another app fill the days you haven't logged; height, birth date and gender fill empty body data, and where Health says something different, the card asks **Use Health's** or **Keep mine**; your steps of the last 30 days suggest an activity level (**Use it** / **Not now**).
  - **Your typed values win:** nothing you entered is overwritten without asking, and a weigh-in you type replaces the one from Health that day.
  - **Nothing from Health earns points** or changes your streak, and it never leaves your phone.
  - **Turning it off** stops reading and saving; what's already in Health stays there.
- **Migration:** `AppleHealth` in the app's SQLite (`UserProfiles` gets the Apple Health setting, when it was turned on, and what was last suggested or kept from Health; `WeightLogs` gets whether a weigh-in came from Health). The server doesn't change.

## 0.19.0

- **Vacation mode:** going away? Put your streak on vacation and it stays frozen until you're back, instead of breaking.
  - **Up to 7 days, once every 2 months:** pick the day you're back, at most 7 days away. The 2 months count from when a vacation starts, and ending one early still uses it up.
  - **Frozen, not growing:** on vacation days the streak neither grows nor breaks, and no day is missed. Home shows it on ice: **ON VACATION · FROZEN · Back on …**, with a moon on those days in This week.
  - **Training on vacation:** a workout verified at a gym still adds a day. One that isn't verified, including any workout logged on the desktop, is logged and earns its points but doesn't add a day.
  - **Today already logged?** Then the vacation starts tomorrow, so today's workout keeps counting.
  - **A missed day comes first:** if yesterday's missed day still needs a choice, or a day is owed, settle that before the vacation can start.
  - **Where:** Profile has a new **Vacation** card on every device: when you're back, or when the next one is available, and **Plan a vacation**.
  - **I'm back:** end it early from Home or Profile. Today stays frozen and your streak counts again from tomorrow. A vacation that hasn't started yet is cancelled instead, and doesn't use anything up.
  - **Welcome back!** on the first normal day, on Home and as a 9:00 reminder (with Reminders on). No training-day or missed-day reminders while you're away.
  - **The week bonus** is judged on your other training days; a week that's all vacation earns none.
- **"Away from Timișoara? On vacation?" (phones):** when you open the app far from your home city (more than 40 km outside it), Home asks. **Yes, freeze my streak** picks the day you're back; **Not on vacation** isn't asked again on this trip.
  - **When:** at most every 6 hours, only if location is already allowed and precise; the app never asks for location for this. There's no check without a home city, without a streak to keep, on vacation, or within 2 months of the last one.
  - **Your location stays on your phone:** it's compared there with your home city and dropped.
- **Gyms near you, on vacation (phones):** **Show me gyms near me** on Home finds the city you're in and shows its gyms on the map, with **Back to Timișoara** to see home. A workout at one of them is verified and adds a day.
  - **What's sent:** only your position rounded to about 1 km, to OpenStreetMap, to name the city, and only when you tap. If that doesn't work, or you'd rather not, **Search for the city instead**.
  - **The city stays** on the map until the vacation ends. Your home city, your gym and your friends' map don't change.
- **The location prompt** now also mentions noticing trips and gyms near you. The privacy policy says the same.
- **Migration:** `Vacations` in the app's SQLite (a new `Vacations` table: the dates, the city being visited and whether Welcome back was shown; and two `UserProfiles` columns, the time of the last look for a trip and "Not on vacation"). The server doesn't change.

## 0.18.2

- **Time your cardio after a workout (phones):** when you finish a workout, GainStreak asks **Continue with a cardio session?** Tap **Continue with cardio** and a timer starts on Home, under the streak card. **Skip** if you're done for the day.
  - **The ring** fills toward your next point and the time counts up in the middle. Cardio earns the same as before: +1 point for every 10 minutes, up to +3 at 30 minutes.
  - **Pause and Resume** any time. **Finish cardio** saves the whole minutes onto today's workout and adds the points. Under a minute saves nothing.
  - **Stay at the gym:** when your workout was verified at a gym, the timer checks once a minute that you're still there. Leave, and it pauses and offers to save what you did; come back and it goes on by itself.
  - **Locked phone:** your phone can't be checked while it's locked. When you open the app again at the gym, the whole time counts. Opened somewhere else, the timer pauses at the last check that found you at the gym.
  - **Not verified:** after a workout that wasn't verified at a gym (location off, or not at one of your gyms), the timer runs without checks and says so.
  - **Stops by itself** after 4 hours or at midnight, like a workout, and saves what it counted.
  - **Finish** no longer asks you to type cardio minutes. The desktop's "I went today" keeps its cardio box.
  - **Undo** for today's workout is hidden while the timer runs, since the minutes go onto it.
- **Migration:** `CardioTimer` in the app's SQLite (a new `CardioSessions` table: the timer's times and the gym it checks, never a position). The server doesn't change.

## 0.18.1

- **Rest days keep your streak, they don't grow it:** a rest day no longer adds a day. Your streak is kept but frozen until your next workout.
  - **On ice:** on a rest day the streak turns cold blue instead of fire: the flame and number on Home, the arc, the app bar and Profile. It's back on fire with your next workout.
  - **Training on a rest day:** a workout verified at one of your gyms (phones) adds a day as before. A workout that isn't verified, including every workout logged on the desktop, doesn't add one, and on its own doesn't start a new streak.
  - **Making up a missed day:** a rest day still pays for a missed training day, so the streak is kept, but it only adds a day when the workout is verified.
  - **Nothing taken away:** rest days before you update keep their +1, so your streak doesn't drop. The new rule starts the first day you open 0.18.1. Best streaks are unchanged.
  - **Friends** see your streak under the same rule. Points don't change.
- **Pick your own exercises on a rest day (phones):** **Start workout anyway** now opens a list of every exercise instead of asking which day of your split you're doing. Pick as many as you like, up to 12, and start.
  - **Finding them:** search by name, or use the chips: **Recent** (what you did lately, with your top set last time), **All**, or a muscle group.
  - **Your picks** show in a tray at the bottom in the order you picked them, and the workout follows that order.
  - **Sets:** an exercise that's in one of your days keeps its planned sets; any other gets 3 working sets.
  - **Same rules as any workout:** it counts once half the exercises are done, and full points need 70% and the gym. Verified at your gym, it adds a day to your streak.
  - **No split day needed:** you don't have to build a workout first to train on a rest day. The desktop keeps the "I went today" check-in.
- **Live workout card on phones:** during a workout, the card under the streak showed a line of code instead of the exercise and its sets. It shows the card again.
- **First workout on iPhone:** after answering the location question at your first **Start workout**, the workout didn't open until you restarted the app. It opens straight away now.
- **Migration:** `StreakRestRule` and `PickedRestDayExercises` in the app's SQLite (a new `Users` column, the day the rest-day rule started for you; new `ExerciseIds` columns on `LiveWorkouts` and `WorkoutLogs`, and a live workout's split day can now be empty). The server doesn't change.

## 0.18.0

- **Live workouts on phones:** on a phone you now log at the gym, as you train. Tap **Start workout** on Home, and the card under the streak shows one exercise and one set at a time: type the weight and reps, then **Next**. The weight starts from your last set or last time.
  - **Any order:** **Skip for now** moves an exercise to the end, and tapping an exercise in the list does it now, so a busy machine doesn't hold you up.
  - **Changing a set:** tap a logged set to change its weight or reps.
  - **Bar exercises:** a Total / Per side switch and the bar's weight, like the Exercise screen. It locks after an exercise's first set, so all its sets are typed the same way.
  - **Focus:** while a workout runs, Home shows only the streak card and the workout. The semicircle fills as you finish exercises, and calories, PRs and friends come back when you're done.
  - **Finish** appears once half the exercises are done. **End workout** stops early without logging; your sets are kept.
  - **Not on the desktop:** the desktop keeps the "I went today" check-in. This is the first time phones and the desktop log differently.
- **Verified at gym:** during a workout the phone checks whether you're at one of your gyms (within about 150 m, 250 m for your own gyms). If you are, the workout is verified there: "At Iron Gym ✓", and that gym is logged for you.
  - **On the phone only:** your location never leaves it, and it's only read while a workout is open.
  - **Saying no:** you can refuse location; your workouts still count.
  - **Precise location:** it's needed to tell which gym you're at. Android explains this before it asks, and with approximate location the card asks you to turn precise on.
  - **Not at a gym:** the card says so, with **Add this gym**.
- **Points for a workout:** the full **+5** now needs a verified workout with at least 70% of its exercises done. Everything else that counts earns **+2**: under 70%, or not verified. That includes **every workout logged on the desktop**. Workouts from before 0.18.0 keep their +5. Week bonuses and cardio are unchanged.
- **Points history:** workouts now read "Workout at Iron Gym", "Workout (not verified)" or "(partial)".
- **The app pushes for the whole workout:** nothing during a workout says it already counts, and finishing early tells you what you'd miss ("do 1 more for full points"). The result appears after **Finish**.
- **"Continue your workout?":** leave the app for 12 minutes with a set logged and you get a notification. Coming back shows **Continue** or **Finish workout early**, and says beforehand when finishing now wouldn't count or would earn half points. Notifications are asked for at your first workout.
- **Workouts stop by themselves** after 4 hours or at midnight. Home tells you once how it went, or that it didn't count and your streak needs a workout today or tomorrow.
- **Custom gyms need an address** now, picked from the search, so workouts there can be verified. Gyms you added before keep working, with a note to add one.
- **Log in on phones:** the text at the bottom is smaller, so the whole screen fits without scrolling.
- **Friends' leaderboard:** your points there follow the same rule. Older builds are turned away once 0.18.0 is out.
- **Migration:** `LiveWorkouts` in the app's SQLite (a new `LiveWorkouts` table, and new `WorkoutLogs` and `Users` columns for live workouts and workout verification). The server doesn't change.

## 0.17.1

- **Signing up and changing your email:** these no longer wait for the email to go out, so a slow mail server can't make them look offline. The code is sent when the **Confirm your email** screen opens, which now also opens after you change your email.
- **Codes that didn't send:** if a code can't be sent, you can ask for another straight away.

## 0.17.0

- **Report or block someone:** tap the flag beside a friend or a search result, or **Report or block** on anything in your inbox. Pick what's wrong, add a note if you like, and send it. **Also block** is on by default.
- **Blocking:** ends any friendship or request between you, and neither of you can find the other or send a request. They aren't told: to them your username just doesn't exist. Splits and workouts waiting between you are deleted.
- **Blocked list:** the people you've blocked are in a new **Blocked** card on Friends, with **Unblock**. Unblocking doesn't bring the friendship back; either of you can send a new request.
- **Confirm your email:** after signing up, you get a 6-digit code by email to type in. You can do it later: nothing is held back, and Profile reminds you until it's done. Changing your email means confirming the new one.
- **Forgot password?** on Log in: enter your email, then the code and a new password. It signs out every device.
- **Terms of use:** creating an account now means ticking a box to agree to the [terms](https://qblackghost.github.io/GainStreak-releases/terms.html), which also go on the website.
- **Show password:** the eye inside the password boxes is gone. A small **Show password** button sits beside the Password label on Log in and Create account, where it shows both boxes at once, and they stay shown as you move between fields.
- **Keyboard on phones:** on Log in and Create account the keyboard's key moves to the next field, and on the last Create account field it closes the keyboard. Tapping outside a field closes the keyboard on every screen.
- **Usernames:** new accounts can't use slurs or profanity, or names that pass as staff (`admin`, `support`, `gainstreak`). Existing usernames keep working.
- **Suspended accounts:** an account that breaks the rules can be suspended after a report. It's signed out everywhere, can't sign in, and disappears from search, leaderboards, friend lists, the map and shares. Its workouts stay on the phone, and lifting the suspension brings everything back.
- **Leaderboard on phones:** a long username no longer runs into the **YOU** tag. The name gets the whole line, the tag sits beside your level, and a streak of 0 is hidden.
- **Migration:** `AddUserBlocks` in the app's SQLite (a new `UserBlocks` table, used by the TestBench's local mode) and `AddUserBlocksAndReports`, `AddUserSuspension` and `AddEmailConfirmation` in the server's Postgres (new `UserBlocks`, `UserReports` and `EmailCodes` tables, two new `Users` columns). Run the server's `migrate` before deploying it.

## 0.16.1

- **Splits:** the small **New split** button is gone; the dashed card under your splits does the same.
- **Avatars:** tap your avatar on Profile to pick one of nine colours and show your initials or one of eight icons. It shows in the app bar, the sidebar, the leaderboard and your friends list, and friends see it too.
- **Level rings:** every avatar on the leaderboard and friends list, and your own, has a ring that follows the level: dark at levels 1–2, silver at 3–4, lime at 5–6 and gold at Legend.
- **Migration:** `AddAvatar` in the app's SQLite (a new `UserProfiles` and a new `SyncStates` column) and `AddUserAvatar` in the server's Postgres (a new `Users` column). Run the server's `migrate` before deploying it.

## 0.16.0

- **GainStreak on phones:** first beta builds for Android (Google Play internal testing, or an APK sent directly) and iPhone (TestFlight). They're the same app as on the desktop: same account, same rules, same server. Workouts stay on the device they were logged on, so a phone and a computer signed in to one account each keep their own.
- **Phone layout:**
  - Five tabs at the bottom: Splits, Workouts, a raised Home button, Calories and Friends. Profile and the inbox are in the top bar.
  - Popups open as sheets from the bottom, and the Android back button goes back.
  - Friends holds both the leaderboard and the map behind a Leaderboard / Map switch.
  - The map fills the screen. Its sheet shows your gym until you drag it up, and the map's settings sit behind the sliders button.
- **Signing in on a phone:** the session is kept in the iPhone's Keychain or Android's encrypted storage.
- **Reminders (phones):** Profile → Reminders, off until you turn them on, which asks for permission. There's a reminder on training days at a time you pick (18:00 by default), and one the morning after a missed day (09:00). The desktop has no reminders.
- **"Please update":** when the server turns an old build away, the banner's **Update** button opens the Play Store on Android (iPhone once the App Store listing exists).
- **Log in and Create account:** a sliding Log in / Create account switch, a fade between the two, and a show-password eye on both.
- **Splits:** the **Set active** button is gone; **Open** does the same.
- **My exercises:** a new look. Your exercises are grouped by muscle with a search, and each one shows how many days it's in and how many sets you've logged. **New exercise** is at the top, and deleting now asks in a popup.
- **New split and New exercise are popups:** both open over the screen you're on instead of as a page, a sheet from the bottom on phones and a centered card on the desktop. For a split, tap the days in one row and a box to name each picked day appears. For an exercise, pick the muscle group from chips. An exercise created from a day goes straight into that day, and **Manage your exercises** opens your list, where **Edit** uses the same popup.
- **Friends:** the note under the title ("Friends see your username…") is gone, and so is the Sent requests card: the requests you sent are listed in the Add friend card, under the search, with **Cancel** on each.
- **Get set up:** step 2's button now opens Workouts instead of a single day.
- **Profile on phones:** Body data is more compact. Units and Gender sit side by side, the birth date fits on one row, Height sits beside your age, and activity is three short choices with their daily steps. **Save profile** sits right beside the maintenance estimate.
- **Profile:** the Units and Gender switches are smaller, and the Height box is sized like the other fields. **Visible to friends** and **Your gym on the Map** are gone from the home city card; sharing is still on the Map. On the weight chart every weigh-in is a dot: tap one (or use the arrow keys) to see its weight and day above it, the newest to start with.
- **Workouts:** an empty day's card no longer has **Copy from a day** beside **Add exercises** (it opened the same page). Copying is still on the day's page.
- **A workout day's page:** the note under the exercises now says to tap (or open) an exercise to log its sets. On phones the list fills the card and scrolls with the page instead of in a box of its own. In **Copy from another day**, **Cancel** and **Copy exercises** sit side by side across the bottom.
- **An exercise's page:** a new **Weekly stats** card at the top charts the heaviest working set of each week, six weeks at a time, with the weeks you set a PR in lime. Swipe it (or use ‹ ›) for earlier or later weeks. It replaces the PR history list; an edited PR now has **Undo edit** next to **Edit PR**. The PR hint under each set ("PR 80 kg × 6 · 7+ reps…", "New PR!") is gone; a set that beats the PR still turns its boxes lime. The Total / Per side switch is smaller, with the bar's weight on the same row.
- **An exercise's page on phones:** the top-set chart comes before today's sets, **Add set** and **Save sets** sit side by side across the card, "Working" fits on one line in the set rows, and the Warm-up / Working counters fit their pills.
- **A split's page:** the notes beside **Use this split** and under "About this split" are gone, on the desktop too. **Use this split** is bigger and in the middle of the card, with **Edit split** under it for custom splits, and the setup card is more compact.
- **A split's page on phones:** "Good for" is now a small card at the top. The start day row is gone: tap a day in **Your week** to start the split there, and the start day turns lime. "Who uses it" is smaller, with the donut beside its legend.
- **Migration:** `AddReminders` in the app's SQLite (four new `Users` columns). The server is unchanged.

## 0.15.6

- **Profile setup:** right after creating an account, a new screen asks for gender (Male, Female or Prefer not to say), birth date, height, current weight, activity and home city before Home. Everything is optional: **Skip for now** saves nothing, and **Save and continue** saves only what was filled in (the weight as today's weigh-in). A box shows how many of the five body answers are in and, once all are, the maintenance estimate. After saving, a summary lists each answer or "Not set" and offers to use the estimate as the daily calorie goal. Signing in, even on a new device, still goes straight to Home.
- **Gender:** the Profile screen's "Sex" field is now labelled "Gender", and the maintenance hint asks for your gender. The stored value is unchanged.
- **Get set up:** step 2 is now "Add exercises to every workout day": it names the split's days, says which still need exercises ("1 of 3 days are ready. Pull and Legs still need exercises.") and opens the next empty one, today's first. It's done once every day has exercises; today's day alone still unlocks check-in. Step 3 first asks for body data (birth date, height, weight and activity, opening Profile), then turns into the calorie goal with the maintenance estimate. Gender isn't required, so "Prefer not to say" doesn't block it.
- **Profile layout:** Weight sits under Body data on the left; Home city moved to the top of the right column, above Account and Appearance.
- **Exercises:** 19 new built-in exercises: Machine Chest Press, Pec Deck, Dumbbell Fly, Chest-Supported Row, Chin-Up, Close Grip Lat Pulldown, Back Extension, Machine Shoulder Press, Arnold Press, Reverse Pec Deck, Cable Curl, Rope Pushdown, Overhead Cable Triceps Extension, Goblet Squat, Stiff-Leg Deadlift, Dumbbell Romanian Deadlift, Hip Abduction, Hip Adduction (both under Glutes) and Hanging Knee Raise.
- **Migration:** `MoreExercises` in the app's SQLite (new rows in `Exercises`). The server is unchanged.

## 0.15.5

- **Inbox:** a new Inbox screen, in the sidebar above Friends, holds friend requests and the splits and workouts friends share. An All / Requests / Workouts pill filters it; new items have a dot until **Mark all read**, and the sidebar's red badge (now on every screen) counts them. Accept and Decline work right there; what was done from the inbox is listed under Earlier. Friends now only lists the requests you sent, and the dashboard's Friends card has no badge of its own.
- **Sharing:** Workouts and Splits have a lime **Share** button. Pick a workout (a day of your split) or a whole split, tick up to 10 friends and send. The friend gets a card in their inbox with a preview:
  - **A split** comes with every day and its exercises. Adding it asks which weekday day 1 starts on (a custom split keeps its gaps, shifted to that day) and, for a built-in split, whether the shared exercises replace yours on that split or it becomes a new custom split. It becomes the active split.
  - **A workout** loads into a day of your current split (a day with the same name is picked first), added to the end or replacing the list.
  - Exercises travel by name: built-ins match by name, a friend's custom exercise reuses yours of the same name or is created. Shares are snapshots, removed once added or dismissed, and dropped after 30 days or when you're no longer friends.
- **Adding exercises:** adding an exercise to a workout day opens that exercise right away, so its sets can be set up.
- **Split page:** the button on the active split reads **In use** (greyed) until you change the days per week or the start day, then **Save**.
- **Server:** `POST /v1/shares`, `GET /v1/shares` and `DELETE /v1/shares/{id}`, friends only, at most 30 shares an hour per user and 30 waiting per receiver.
- **Migration:** `Shares` in the server's Postgres (a new table). Run it before deploying. The app's database is unchanged; which inbox items were read and the Earlier list are kept in a small `inbox-<user>.json` file next to it.

## 0.15.4

- **Per side weight:** bar exercises (barbell lifts, Smith machine, EZ bar curls, picked by name; custom exercises too) have a Total / Per side toggle on the exercise screen. Per side takes the plates on one side and an optional bar weight, and each row shows the total, e.g. "= 140 kg total (60 × 2 + 20 bar)". Switching converts what's typed. Sets still store the total, so PRs, points and stats are unchanged. The mode and bar weight are remembered per exercise.
- **Cardio:** the check-in takes optional cardio minutes, saved with the day's workout. +1 point per full 10 minutes, at most +3 a session. Cardio entries show in the points history under Workouts.
- **Migrations:** `CardioMinutes` (`WorkoutLogs.CardioMinutes`) and `ExerciseBarSettings` (a new table), both in the app's SQLite. The server is unchanged.

## 0.15.3

- **Split usage:** a split's page has a "Who uses it" card under the setup card: a donut of the share of lifters on each preset and on custom splits, with this split's slice in the accent and its share in the middle. Splits under 10% (other than the one shown) are grouped into "Other", whose legend row names them. Preset cards in the split list show "N% of lifters". The numbers come from the server; without them the card and the line stay hidden, and offline the last fetched numbers are shown.
- **Recommended days:** preset cards and the split page show "Recommended for N days / week", from the preset's default number of days.
- **Server:** the stats upload (`PUT /v1/me/stats`) also carries the active split: the preset's id, or no id for a custom split. Older builds don't send it and aren't counted. `GET /v1/splits/usage` (signed in) returns how many accounts use each preset and custom splits.
- **Map:** turning "Visible to friends" on or off reloads the map, your pin and your friends' check-ins at once. Your pin now also shows when today's gym is in a city whose gyms were loaded after the Map opened (before, it appeared only after reopening the Map). Your pin never depended on the setting.
- **Gym list loading:** the public map servers can take minutes when busy. After 15 seconds the loading line says "Still loading. The map servers are busy right now." with **Try again**, which drops the waiting request and sends a new one.
- **Migration:** `SplitUsage` in the server's Postgres (`Users.SplitPresetId` and `Users.UsesCustomSplit`). Run it before deploying. The app's database is unchanged.

## 0.15.2

The first build for beta testers, with 0.15.1's light theme. 0.15.1 had no release of its own.

- **Light theme (12e):** Profile → Appearance now works: System (the default, follows Windows or macOS), Light or Dark, applied at once and kept on the account. The login screens follow the system. Every screen takes its colors from one set of light and dark tokens (`IronlogResources.axaml`) instead of fixed dark colors, after the Light page of the Gym App design canvas: off-white page, white cards, ink text, and a darker lime for accent text and outlines on white.
- **Installers and updates:** releases are built with Velopack (`build/release.sh`): a `.pkg` installing `GainStreak.app` for Apple silicon and Intel Macs, and a `Setup.exe` for Windows. Installed copies check the release folder at startup and download a newer version in the background; a banner offers "Restart now", or it installs at the next start.
- **Server address built in:** a release now carries the social server's address (`GymAppServerUrl` in `Directory.Build.props`), so testers don't set `GYMAPP_SERVER_URL`. The variable still overrides it, and publishing a release without an address stops with an error.
- **Hosted social server:** the beta server runs on Google Cloud Run (scales to zero, one instance at most) with Postgres on Neon, and release builds point at it. Secrets (the connection string and the Discord webhook) live in Secret Manager.
- **Server works on hosts that scale to zero:** the check-in cleanup runs from check-in uploads, at most once a day per instance, instead of on a daily timer an idle instance never reaches. Feedback is posted to Discord before the request answers instead of from a background queue. A failed post still answers 204, and each new feedback retries the last week's unforwarded rows (10 at most, stopping at the first failure).
- **Proxy check:** `Diagnostics__LogProxyHeaders=true` logs the proxy's address, `X-Forwarded-For`/`X-Forwarded-Proto` and the client IP the server settles on, for setting `ForwardedHeaders__KnownNetworks` on a new host. Off by default, since it logs client IPs. On Cloud Run that's `169.254.0.0/16`.
- **Migration:** `ThemePreference` in the app's database (`Users.ThemePreference`, "System" for existing accounts).

## 0.15.0

- **New name and icon:** the app is now GainStreak. Window titles, the sidebar and sign-in brand, messages and the version line in Profile use the new name, and the app icon is the fire-orange flame-arrow with a lime outline. The executable is `GainStreak` (`GainStreak.exe` on Windows), and on macOS the Dock shows the GainStreak name and icon. Code, project names and the data folder are unchanged.
- **Points history as a popup:** "History" on the dashboard's level card opens it over the page instead of a separate screen. It shows the total and progress to the next level, the ledger by week with a subtotal each, a filter (All, Workouts, Weeks, Calories) and how points are earned. Escape, the close button or a click outside closes it.

- **Phase 15, crash reports and the version check:**
  - Every `errors.log` entry names the app version and system. **Feedback**, in its own Support section of the sidebar, opens a popup to report a problem or suggest an idea. **Send** posts it to the server, which stores it and forwards it to the developer's Discord channel. A problem attaches the error report (the app, the system and the log, newest 100 KB) unless turned off; "See what's sent" shows it first, and user names are taken out of file paths before anything leaves the device. Offline or refused, the note stays and "Copy instead" puts it on the clipboard. "Show log file" opens its folder.
  - Server: `POST /v1/feedback` (signed in, 5 an hour per user), the `Feedback` table (deleted with the account) and `Feedback__DiscordWebhookUrl` for forwarding.
  - The app sends its version (`X-App-Version`) with every server call. With `MinClientVersion` set, the server answers older builds, and builds that send no version, with 426 and "please update". The app shows that as a banner, keeps signing in from its cache so workouts still work, and keeps its pending uploads for after the update.
  - **Migration:** `AddFeedback` in the server's Postgres (the `Feedback` table). The app's database is unchanged.

## 0.14.1

The app on the social server. Workouts stay on the device; accounts, friends, the leaderboard and shared check-ins move to the server.

- **Phase 14, the app on the server:**
  - Server additions: change the account email, and replace all of your shared check-ins in one call.
  - `GymApp.Client`: a typed client for the server, where every call is Ok, Refused (with the server's message) or Offline, a 10-second timeout, and the session token stored in a file only you can read.
  - Accounts on the server: register, sign in with your username or email and stay signed in until you log out. Change your email or password, and delete your account (online and on the device) from Profile. "Remember me" is gone.
  - Offline sign-in on your own device with your last password; a wrong password from the server never falls back to it.
  - "Move this account online" for accounts from before the server: keeps their workouts, points and streak.
  - Friends, requests and both leaderboards from the server, kept on the device and shown offline with "Last updated ...". Friend actions need a connection.
  - Uploads of your sharing setting, the last 31 days of check-ins and the 14-day points and streak projection, retried until they get through (after a check-in or undo, a gym change, a sharing change, at sign-in, every 15 minutes and when the connection comes back).
  - The friends map from the server, matched to the gyms and cities on this device.
  - TestBench: a Social switch, Local (the default, no server needed) or Server.
- **Migration:** `SocialServerLink` in the app's database (the link to the server account, the offline cache and the pending uploads). Existing data is unchanged.

## 0.13.0

- **Phase 13, the social server:** an ASP.NET Core API on Postgres for accounts, friends, the leaderboard and shared gym check-ins, with rate limits, a Docker image and migrations run on their own. The app doesn't use it yet.

## 0.12.0

The first complete version of the app. It covers Phases 0 to 12 of the implementation plan.

- **Phase 0, project setup:** a solution with Core, Data, Services, Desktop (Avalonia) and Tests projects.
- **Phase 1, data model:** EF Core with SQLite, the first migration, and seeded preset splits (PPL, Upper/Lower, PPL + Upper/Lower, Full Body, Bro Split).
- **Phase 2, accounts:** register and sign in with hashed passwords, and a "remember me" sign-in.
- **Phase 3, splits:** pick a preset split or build a custom one with your own training days.
- **Phase 4, schedule and streaks:** preset layouts with a chosen start day, schedule history so changes never rewrite the past, the "I went today" log, and a streak where rest days count and a miss can be made up the next day (the grace rule).
- **Phase 5, exercises and PRs:** a built-in exercise list per muscle group, custom exercises, exercises per split day with planned sets, set logging, PR history with an Epley 1RM estimate, and manual PR edits.
- **Phase 6, profile:** sex, birth date, height, activity level, units (metric or imperial), weigh-ins, and a maintenance-calorie estimate.
- **Phase 7, calorie goals:** lose, maintain or gain with a suggested goal and safe limits, plus daily calorie logs with a target range.
- **Phase 8, points and levels:** a points ledger for workouts, complete weeks (+50, or +25 with a made-up day) and calorie targets, with levels computed from the total.
- **Phase 9, gyms:** a home city from Nominatim, gyms from Overpass cached per city, a list or map picker, custom gyms with address search, the gym logged per workout, and gyms visited per month.
- **Phase 10, friends:** friend requests and a friends-only leaderboard (this week or all time) with each friend's streak.
- **Phase 11, check-in rules:** undo today's check-in (and the points it earned), a check-in that needs most of the day's exercises filled in, and last session's sets as placeholders.
- **Phase 12, polish:**
  - Streak fix: a user with no streak no longer flips between 1 and 0.
  - Missed-day choice the day after a miss: shift the whole schedule (once a week), make it up before the next rest day (twice a week), or skip it.
  - Home is now a dashboard: today's workout, this week's row, recent PRs and the friends card.
  - Validation and error handling: stricter usernames and passwords, whole-number parsing, messages next to each field, Retry for online searches, an offline note on the map, and a global error handler that writes `errors.log`.
  - Light and dark themes with a theme setting, and the app icon. *(12e, still to do.)*
  - Release prep: one shared version, the version shown in Profile, the README and this changelog.
