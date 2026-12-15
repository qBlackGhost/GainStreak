# 0.29 style consistency (phones)

Found while auditing the phone screens on 15 December (screenshots in the side-session notes folder, `declutter/`).
Each item is one thing shown in two or more styles, like the recap's PR card was. Pick a main style per item (the
letter); **bold** is the suggestion. Nothing is built yet. Items that change a whole screen's look get a mockup first.

| # | Thing | Styles in use now (where) | Options |
|---|-------|---------------------------|---------|
| **S1** | **PR on the exercise page** | Home Recent PRs, recap PRs, live-workout PR tag: **yellow** with a trophy. Exercise page "PERSONAL RECORD" card: big **lime** "20 kg × 5" on a plain card, square share button. | **A: yellow PR style everywhere** (yellow value, trophy, yellow round share); B: leave the exercise page lime |
| **S2** | **Back button** | Outlined pill with an arrow and the parent's name: "← Workouts", "← Pull", "← Home" (day, exercise, recap, split detail, custom exercises, tips). iOS-style chevron beside a big title: "‹ Settings", "‹ Badges" (settings, badges, add food, friend page, gyms, friend badges). | **A: chevron + title everywhere** (iOS and Android look, saves a row); B: outlined pill everywhere |
| **S3** | **"Manage food" button** | Home calorie card: **white** button. Calories tab: **lime** button. Same action. | **A: lime** (main action of the card); B: white |
| **S4** | **Week strip (7 day boxes)** | Home "This week": today **filled orange**, rest days filled grey. Workouts tab: today **outlined blue-grey**, rest days dimmed. Recap: today outlined blue-grey with a ✓, every day a "–". | **A: Home's style everywhere** (orange today, same done/missed/rest marks, one legend); B: Workouts' outlined style everywhere |
| **S5** | **Friends leaderboard rows** | Home Friends card: no avatars, rank, name + inline flame, points on the right, your row shaded. Friends tab: avatars with a lime ring, flame in a chip, "pts" under every score, "YOU" tag. | **A: Friends-tab rows on Home too** (same row, top 3 only); B: Home's lighter row on both |
| **S6** | **Card and section headings** | Uppercase spaced labels: "GYM STREAK", "PERSONAL RECORD", "PRESETS", "ACCOUNT", "FEATURED", "YOUR NEW BADGES". Bold sentence-case titles: "Recent PRs", "Weekly stats", "Last time", "Calories", "Friends". Both on the same exercise page (PERSONAL RECORD above Weekly stats). | **A: bold title for a card, uppercase only for a group label above rows** (Settings' ACCOUNT / APP); B: all bold titles |
| **S7** | **Page titles** | Workouts: date line + big title + (i) + subtitle. Splits and Inbox: big title + grey subtitle. Friends: title under the Leaderboard/Map pill with a counter. Calories and Profile: no page title. | **A: big title on every tab page, no subtitle** (Calories and Profile get one); B: leave as is |
| **S8** | **Row with a value and a chevron** | Settings and Profile "Vacation": icon, label, grey value on the right, ›. Calories "Calorie goal / Maintenance": value in **mono** font. Exercise settings "Rep range": value **under** the label, no icon. | **A: Settings' row everywhere** (value on the right, normal font); B: leave |
| **S9** | **Share buttons** | Home PR row: round outlined yellow icon. Exercise PR: square outlined icon. Last-week card: "⇧ Share" text button. Splits: "⇧ Share" pill beside the active split. | **A: icon-only round button inside a row or card, "⇧ Share" text button when it's the card's own action**; B: text buttons everywhere |
| **S10** | **Counters ("x / y")** | Grey mono: "1 / 4 done", "1 / 20", "2 / 50 friends", "0 / 20 sent". Lime mono: Badges "1 / 42". | **A: grey mono everywhere** (lime only for a goal reached); B: leave. Pairs with declutter W2 / F2 (show near the limit only) |
| **S11** | **Done marks** | Get set up: outlined circle with a ✓. Live workout list: **filled lime** circle with a ✓. Recap day box: lime ✓ under the day. Home legend: plain ✓. | **A: filled lime circle ✓ for "done" in lists** (live workout, Get set up); B: leave |
| **S12** | **Dates** | "15 Dec" (Home PRs), "Tue 15 Dec" (recap), "Tue 8 Dec" (Last time), "Tuesday, 15 December" (Workouts, exercise page), "Today" (exercise PR), "10 Dec, 23:12" (offline line). | **A: "Today" / "Yesterday" / "Tue 15 Dec" in rows and cards, the long form only in page headers**; B: leave |
| **S13** | **Close (×) buttons** | Add-to-today sheet: × in an outlined square. Last-week card: bare ×. | **A: bare × on cards, boxed × on sheets** (as now, just documented); B: one style everywhere |

Already consistent (nothing to pick): toggles, segmented pills (same component; only their width differs, Inbox and
Total / Per side are not full width), bottom sheets, How to do it links, the lime primary button.

## Built (15 December, phones, 0.29.0, option A, changelog line "Same look everywhere")

S1 (PR card, option B size), S2, S3, S4, S5, S6, S8, S10, S11 and S12 are built as option A; S7, S9 and S13 were not
re-checked. Checked on the iPhone 17 simulator (dark); not on Android or in the light theme.
