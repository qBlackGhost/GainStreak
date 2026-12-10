# Gym review: Constanța (0.28 section 0c, full pass)

Working file, **not committed until reviewed**. Nothing in any database was changed.

**Approved 2026-12-10:** the renames, and the missing gyms with a usable pin, are in `GymOverrides.json` (ids -11 to -37;
not applied to any database). Not added: Urban Fitness Aluminei (Oradea, still "opening soon"), gyms without a usable
pin, and all hide lines.

- **OSM data:** `leisure=fitness_centre`, read from the public Overpass server on 2026-12-10.
- **Checked against:** the chains' own club pages (Stay Fit, World Class, BeFit, Urban Fitness, 18GYM from the earlier
  review), each gym's own website where one exists, and web search. No Google Maps data. Geocodes: Nominatim only, at
  most one request per second.
- **Status:** "Open" means a current chain list, an own site or a recent source shows it. "Unsure" is **not** evidence
  of closure. Web search returned very little for small gyms and I did not read Facebook pages, so most independents
  are unsure and stay as they are.

## Constanța (box 44.10,28.50 – 44.28,28.72): 8 gyms in OSM

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n7124646879 | World Class | Open | World Class City Park, Bd. Al. Lăpușneanu 116C: [worldclass.ro](https://www.worldclass.ro/wp-json/clubs/v1/club) | Keep | High |
| n7634620486 | Oxygen Club | Open | Own site, Str. Avram Iancu 11-13 (10 m), 2025 timetable posts: [www.oxygen-club.ro](https://www.oxygen-club.ro/contact) | Keep | High |
| n7899984085 | Mega Gym | Unsure | megagym.ro no longer resolves. [Facebook page](https://www.facebook.com/megagymoficial/) and listings exist; its building was [put up for sale](https://ziarulamprenta.ro/imobiliare-constanta/cladirea-de-langa-ajofm-constanta-in-care-functioneza-mega-gym-scoasa-la-vanzare-pentru-17-milioane-de-euro/401362/) (about 2025). | Keep; local check | Low |
| n7974927603 | Total Fitness Gym | Unsure | Nothing usable found by web search. | Keep | Low |
| n8091254641 | One Yoga Studio | Not a gym | A yoga studio by its name. | Hide | Medium |
| n11155938754 | (no name, 44.1447, 28.6235) | Unsure | No name in OSM. | Keep; local check | Low |
| n12293418301 | Ogen Gym | Unsure | Nothing usable found by web search. | Keep | Low |
| w707588966 | (no name, 44.1688, 28.6321) | Unsure | No name in OSM. | Keep; local check | Low |

**Missing from the list** (Pin = OpenStreetMap Nominatim; only "number" or an outline is close to the building, and each still needs the 150 m check)

| Gym | Address | Pin | Pin level | Source | Proposed | Conf. |
|---|---|---|---|---|---|---|
| Stay Fit Supernova | Str. Cumpenei 2 | 44.16915, 28.61175 | number | [stayfit.ro](https://stayfit.ro/constanta/supernova-constanta/) | Add | High |
| 18GYM Tomis Mall | Str. Ștefan cel Mare 36-40 | 44.17842, 28.64689 | number | [18GYM review](GYM_REVIEW_18GYM.md) | Add | High |
| CrossFit C15 | Str. Caraiman 3 | 44.15705, 28.62246 | number | [crossfit.com](https://www.crossfit.com/gym/31397/crossfit-c15) | Add | Medium |
| Stay Fit Lake View | Bd. Mamaia 283C | 44.17712, 28.64162 | street only | [stayfit.ro](https://stayfit.ro/constanta/lake-view/) | Add; pin needed | High |

**Not open yet (add later):** Urban Fitness Mircea (Str. Mircea cel Bătrân 148; geocode 44.18970, 28.64283) and Brick (Str. Eliberării 2; 44.17707, 28.62306): [urbanfitness.ro](https://urbanfitness.ro/cluburi) says they open **5 January 2027**.

**Counts:** open 2 (of which rename 0), closed 0, moved 0, missing 4 (3 with a usable pin), unsure 5, not a gym or duplicate 1.

**For your decision:**

1. Add Stay Fit Supernova, 18GYM Tomis Mall and CrossFit C15? Lake View needs a pin.
2. Hide the yoga studio n8091254641?
3. Re-check Urban Fitness's two clubs after 5 January 2027.
