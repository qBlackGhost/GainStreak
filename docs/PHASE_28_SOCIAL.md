# Backlog 8: friend page and "trained together"

Chosen 9 December 2026, instead of reactions, nudges and weekly challenges (not liked; don't propose them again).
Sharing a PR as a card was already built (a0d6c03). Mockup: `mockups/PHASE_28_social.html`.

**State:** built (10 December 2026) for both phones and checked on the iOS Simulator and the Android emulator. Still to
check on a real phone: scrolling on the friend page.

## What it is

- **Friend page:** tap a friend on the leaderboard or in Your friends. You and them side by side (points this week,
  total points, level, streak, badges), the days you trained together, the gyms they checked in at lately, and their
  badges. It takes the place of today's friend badges screen as where a tap goes.
- **Trained together:** a day in the last 30 when your workout and their check-in name the same gym. The friend list
  shows "Trained together 3×".
- **Friend row:** the whole row opens the page. Name and badge, then one line: level and "Trained together 3×" (the
  level's name when there's none). **Remove friend and Report move to the bottom of the page** (reworked 9 December,
  the first row was too crowded). Both are red outlined buttons (10 December, instead of the mockup's text links).

## Rules

- No server, wire, database or privacy change: the phone works it out from the leaderboard, friends' shared check-ins
  and its own workouts. No migration; old versions are unaffected.
- Only the friend has to share check-ins. You don't, since your side never leaves the phone.
- Same gym on the same day; there are no times, so it may be morning and evening.
- Custom gyms never match. A gym removed from this phone's list doesn't match either.
- Only 30 days, as far back as the server keeps check-ins for friends.
- Blocking or removing a friend removes the page and the count.
- Offline: cached data, with the usual "You're offline" line.

## Code

- `GymApp.Core/TrainedTogether.cs`: the matching rule.
- `GymApp.Services/FriendPageService.cs`: the page's data and the counts. It uses `ILeaderboardService` and
  `IFriendCheckInSource`, so both wirings (Remote and Local) are covered.
- `GymApp.App`: `FriendPageViewModel`, `FriendPageView`, the friend row in `FriendsView` and the navigation (shared by
  both phones).
