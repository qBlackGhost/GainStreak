# Future: next update backlog

From the user's real-iPhone checks of the 0.29.0 beta (31 December 2026). Not a phase spec: each item gets its design
reviewed before it's built (visual draft and OK before new UI). Phones only; iOS and Android both.

1. **Spacing under page titles.** Check the space between the title and the rest of the page on Friends, Workouts,
   Splits and the other pages.
2. **Friends week card header.** The text at the top of the card with the week's date may need to be smaller so it
   fits on one row.
3. **Activity level updates by itself.** Steps already follow Apple Health. The app asked whether to change the
   activity level from moderately active to less active; could it change automatically instead? Open: it changes the
   calorie targets, so decide whether to tell the user after an automatic change. Check Health Connect too.
4. **Offline map goes blank when zooming out.** The map works offline until you zoom out. Likely only the zoom levels
   already seen are saved; consider showing saved tiles scaled down. Don't bulk-download tiles (OpenStreetMap's rules).
5. **Barcode scanning (bug).** On a real iPhone the scanner did not pick up a Coca-Cola Zero. It was a bottle and the
   scanner never reacted, so it is the camera scan, not the lookup. Open: which scans do work, lighting, distance.
6. **Missing food.** A common product, the 7Days Oreo croissant, was not found. Relates to the bundled Romanian list
   (`FUTURE_29_FOOD_DATA.md`).
7. **iPhone text size.** The app does not follow the system text size (checked on a real iPhone).
8. **Two password rows on Profile.** The **Sign-in** row (value "Password", lock icon) sits right above the
   **Password** row (lock icon). Merge them or make them clearly different (`ProfileView.axaml`, `SignInSummary`).
