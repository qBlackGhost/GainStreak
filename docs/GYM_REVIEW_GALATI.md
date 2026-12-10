# Gym review: Galați (0.28 section 0c, full pass)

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

## Galați (box 45.40,27.95 – 45.49,28.08): 7 gyms in OSM

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n4417540092 | EliteGym | Open | Str. Domnească 24 is **Stay Fit Winmarkt** now (7 m): [stayfit.ro](https://stayfit.ro/galati/winmarkt/); Stay Fit bought Elite Gym's Galați centre in 2024 ([economica.net](https://www.economica.net/stay-fit-gym-a-cumparat-doua-centre-de-fitness-in-braila-si-galati_725488.html)). | **Rename** to "Stay Fit Gym" | High |
| n6127087185 | Stay Fit Gym | Open | Stay Fit Central, Str. N. Bălcescu 24 (80 m): [stayfit.ro](https://stayfit.ro/galati/central/) | Keep | High |
| n6963048393 | Champions | Unsure | Nothing usable found by web search. | Keep | Low |
| n7547025686 | BUDO DRAGONS GYM | Unsure | "Budo Dragons": may be a martial-arts club. | Keep | Low |
| n8646712801 | Body Time | Unsure | body-time.ro is live but looks unchanged since 2015: [body-time.ro](https://body-time.ro/) | Keep | Low |
| n9694748247 | Max Fit 21 | Unsure | Nothing usable found by web search. | Keep | Low |
| n14229048660 | EliteGym | Unsure | elitegym.ro still lists Str. Traian 397 (17 m), but the site looks old: [elitegym.ro](https://elitegym.ro/) | Keep; check it did not close or change brand | Low |

**Missing from the list** (Pin = OpenStreetMap Nominatim; only "number" or an outline is close to the building, and each still needs the 150 m check)

| Gym | Address | Pin | Pin level | Source | Proposed | Conf. |
|---|---|---|---|---|---|---|
| Stay Fit Shopping City | Bd. George Coșbuc 251 | 45.45201, 28.03462 | number | [stayfit.ro](https://stayfit.ro/galati/shopping-city/) | Add | High |

**Counts:** open 2 (of which rename 1), closed 0, moved 0, missing 1 (1 with a usable pin), unsure 5, not a gym or duplicate 0.

**For your decision:**

1. Rename n4417540092 EliteGym to "Stay Fit Gym" and add Stay Fit Shopping City?
2. Is the EliteGym on Str. Traian still open?
