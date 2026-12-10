# Gym review: Craiova (0.28 section 0c, full pass)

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

## Craiova (box 44.28,23.72 – 44.38,23.88): 2 gyms in OSM

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n8440456143 | (no name, 44.3288, 23.7770) | Open | SQD (Squad) Fitness, Calea Severinului 2E: OSM's own [Facebook link](https://www.facebook.com/sqdfitness/) (not read); a directory lists "Squad fitness" at the address. | **Rename** to "SQD Fitness" (it has no name) | Medium |
| w529799094 | Fitness Club Relaxsim | Unsure | Nothing usable found by web search. | Keep | Low |

**Missing from the list** (Pin = OpenStreetMap Nominatim; only "number" or an outline is close to the building, and each still needs the 150 m check)

| Gym | Address | Pin | Pin level | Source | Proposed | Conf. |
|---|---|---|---|---|---|---|
| Stay Fit Mercur | Calea Unirii 14 | 44.31735, 23.79398 | number | [stayfit.ro](https://stayfit.ro/craiova/mercur/) | Add | High |
| Stay Fit Promenada | Calea Severinului 61 | 44.33075, 23.77054 | number | [stayfit.ro](https://stayfit.ro/craiova/promenada/) | Add | High |

**Seen but not proposed:** Not added, evidence too weak: "Noua Fitness Gym" (Bd. Tineretului 18D, a directory listing only), CrossFit Craiova ([crossfit.com](https://www.crossfit.com/gym/34702/crossfit-craiova), no street), Gym Addict SRL and Luxsim Fitness SRL (company registry seats). With 2 gyms in OSM for a city this size, many independents are certainly missing and I could not find them.

**Counts:** open 1 (of which rename 1), closed 0, moved 0, missing 2 (2 with a usable pin), unsure 1, not a gym or duplicate 0.

**For your decision:**

1. Add the two Stay Fit clubs and name n8440456143 "SQD Fitness"?
2. Craiova needs local knowledge: which gyms do people use there?
