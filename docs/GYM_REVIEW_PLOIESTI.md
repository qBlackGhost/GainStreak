# Gym review: Ploiești (0.28 section 0c, full pass)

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

## Ploiești (box 44.88,25.95 – 44.98,26.10): 10 gyms in OSM

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n1872773130 | Spartan Gym | Unsure | Nothing usable found by web search. | Keep | Low |
| n2687074523 | Oxygen Fitness | Open | Own site, Bd. Republicii 65: [www.oxigenfitness.ro](https://www.oxigenfitness.ro/) | Keep | High |
| n2688264923 | World Class | Open | World Class, AFI Palace: [worldclass.ro](https://www.worldclass.ro/wp-json/clubs/v1/club) | Keep | High |
| n7488663898 | Titan Academy | Unsure | titanacademy.ro shows only a "coming soon" page: [titanacademy.ro](https://titanacademy.ro/) | Keep; local check | Low |
| n8796545699 | MaxGym | Open | Own site (Republicii 17-25): [maxgym.ro](https://maxgym.ro/) | Keep | High |
| n12902096267 | Stay Fit Gym | Open | Probably Stay Fit SFG43, Piața 1 Decembrie 1918 nr. 1 (349 m from the geocode): [stayfit.ro](https://stayfit.ro/ploiesti/sfg43/) | Keep | Medium |
| n13664508446 | Stay Fit Gym | Open | Stay Fit Nord, FunShop Park (42 m): [stayfit.ro](https://stayfit.ro/ploiesti/nord/) | Keep | High |
| n14458954773 | Dr.FIT | Unsure | Nothing usable found by web search. | Keep | Low |
| w616955014 | Freeline Fitness Club | Unsure | Nothing usable found by web search. | Keep | Low |
| w882158089 | StartGym | Unsure | Nothing usable found by web search. | Keep | Low |

**Missing from the list** (Pin = OpenStreetMap Nominatim; only "number" or an outline is close to the building, and each still needs the 150 m check)

| Gym | Address | Pin | Pin level | Source | Proposed | Conf. |
|---|---|---|---|---|---|---|
| Stay Fit Vest | Str. Târgoviștei 4 | 44.94128, 25.98922 | number | [stayfit.ro](https://stayfit.ro/ploiesti/vest/) | Add | High |

**Not open yet (add later):** Stay Fit Central Black (Republica Center, Str. Văleni 42; street-only geocode 44.95381, 26.02265): [stayfit.ro](https://stayfit.ro/ploiesti/central-black/) announces opening on **12 December** (year not stated).

**Counts:** open 5 (of which rename 0), closed 0, moved 0, missing 1 (1 with a usable pin), unsure 5, not a gym or duplicate 0.

**For your decision:**

1. Add Stay Fit Vest?
2. Add Central Black after it opens (needs a pin).
