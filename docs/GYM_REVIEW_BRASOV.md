# Gym review: Brașov (0.28 section 0c, full pass)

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

## Brașov (box 45.58,25.50 – 45.72,25.68): 16 gyms in OSM

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n4582598206 | AMG Studio | Unsure | "AMG Studio": may be a studio, not a gym. | Keep | Low |
| n8227784358 | World Class | Open | World Class AFI, Bd. 15 Noiembrie 78: [worldclass.ro](https://www.worldclass.ro/wp-json/clubs/v1/club) | Keep | High |
| n9972406629 | Belaqva Active Wellness | Open | Own site live: [belaqva.com](https://belaqva.com/) | Keep | High |
| n10637654199 | GrandFitness Astra | Open | GrandFitness lists Str. Poienelor 5: [grand-fitness.ro](https://grand-fitness.ro/) | Keep | High |
| n11225071988 | Sala Fitness | Unsure | Nothing usable found by web search. | Keep | Low |
| n11409310864 | Ironwill | Unsure | Nothing usable found by web search. | Keep | Low |
| n11929170260 | Big Gym | Unsure | Only OSM's Facebook link, not read. | Keep | Low |
| n13069163380 | Stay Fit Gym | Open | Stay Fit Tractorul (6 m from Str. Ioan Popasu 52): [stayfit.ro](https://stayfit.ro/brasov/tractorul/) | Keep | High |
| n13178967101 | RedGym Fitness | Open | Own site, Str. Nicolae Titulescu 2: [redgymbrasov.com](https://redgymbrasov.com/) | Keep | High |
| n13481418629 | My Kinetic | Unsure | "My Kinetic": possibly a physiotherapy cabinet. | Keep | Low |
| n13897763549 | Stay Fit Gym | Open | Stay Fit **Bartolomeu** (72 m from Str. Institutului 8B): [stayfit.ro](https://stayfit.ro/brasov/bartolomeu/) | Keep | High |
| w37636988 | Ursu | Unsure | Nothing usable found by web search. | Keep | Low |
| w272862128 | Grand Fitness | Open | GrandFitness, Str. 13 Decembrie 96: [grand-fitness.ro](https://grand-fitness.ro/) | Keep | High |
| w272880463 | Ninete | Unsure | Nothing usable found by web search. | Keep | Low |
| w272987155 | GymPuls | Unsure | Nothing usable found by web search. | Keep | Low |
| w468710801 | Squash Brasov | Not a gym | A squash club (same address as GymPuls). | Hide | Medium |

**Missing from the list** (Pin = OpenStreetMap Nominatim; only "number" or an outline is close to the building, and each still needs the 150 m check)

| Gym | Address | Pin | Pin level | Source | Proposed | Conf. |
|---|---|---|---|---|---|---|
| Stay Fit Craiter | Fundătura Hărmanului 2 (Duplex 2) | 45.66432, 25.63542 | number | [stayfit.ro](https://stayfit.ro/brasov/craiter/) | Add | High |
| BeFit Saturn | Bd. Saturn 32 | 45.64172, 25.63471 | number (32A) | [befit.ro](https://befit.ro/cluburi-befit/brasov-saturn) | Add | High |
| 18GYM Unirea Mall | Bd. Gării 3A | 45.66090, 25.61054 | number | [18GYM review](GYM_REVIEW_18GYM.md) | Add | High |
| 18GYM Astra | Str. Ferencz Szemler 12-14 | 45.64579, 25.62761 | street only | [18GYM review](GYM_REVIEW_18GYM.md) | Add; the chain's own pin in the 18GYM review is better | High |
| 18GYM Coresi | Str. Tudor Arghezi 2 | 45.66422, 25.61870 | street only | [18GYM review](GYM_REVIEW_18GYM.md) | Add; same | High |
| 18GYM Zizinului | not read | none | not found | [18GYM review](GYM_REVIEW_18GYM.md) | Add once the address is known | Medium |
| BeFit Sânpetru | Str. Sfântu Ștefan 9, Sânpetru | 45.69272, 25.62595 | street only | [befit.ro](https://befit.ro/cluburi-befit/brasov-sanpetru-befit) | Add; pin needed | High |

**Not open yet (add later):** Urban Fitness: two Brașov clubs announced ("ITC", Q1 2027; "Astra Carpați", 15 January 2027), no addresses: [urbanfitness.ro](https://urbanfitness.ro/cluburi).

**Seen but not proposed:** CrossFit Fabric ([crossfit.com](https://www.crossfit.com/gym/22764/crossfit-fabric)): no street found.

**Counts:** open 7 (of which rename 0), closed 0, moved 0, missing 7 (3 with a usable pin), unsure 8, not a gym or duplicate 1.

**For your decision:**

1. Add Stay Fit Craiter, BeFit Saturn and 18GYM Unirea Mall (number pins)? Four more need a pin or an address.
2. Hide the squash club w468710801?
