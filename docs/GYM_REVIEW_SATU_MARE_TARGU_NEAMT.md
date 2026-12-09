# Gym review: Satu Mare and Târgu Neamț (0.28 section 0c)

Working file, **not committed until reviewed**. Nothing in any database or in `GymOverrides.json` was changed.
Same method and caveats as `docs/GYM_REVIEW_BUCURESTI.md`. Read 2026-12-09 from the public Overpass server
(`leisure=fitness_centre`; Overpass was overloaded and needed retries). Web search was used for each gym; **it returned
almost nothing for small gyms in these two towns**, and I did not read Facebook pages, so everything not on a chain's
own list stays **unsure**. No Google Maps data was used.

## Satu Mare (box 47.73,22.81 – 47.86,22.95): 4 gyms in OSM

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n11925648756 | Drillboons Gym | Unsure | Str. Alexandru Odobescu 16 (47.8100, 22.8761). Nothing found by web search. | Keep | Low |
| n12945130807 | Robi Fitness | Unsure | No address in OSM (47.7913, 22.8748). Nothing found. It is 141 m from the 18GYM address below, so a different gym (per `GYM_REVIEW_18GYM.md`). | Keep | Low |
| w1073426993 | One More | Unsure | No address (47.7891, 22.8908); a building outline. Nothing found; the name is generic and may not be a gym. | Keep; needs a local check | Low |
| w1154377136 | Sala Dinamic | Unsure | No address (47.7713, 22.8893); a building outline. Nothing found. | Keep; needs a local check | Low |

**Missing from the list**

| Gym | Address | Pin | Proposed | Conf. |
|---|---|---|---|---|
| 18GYM Satu Mare | Str. Corneliu Coposu 6 | 47.79028, 22.87379 (the chain's own coordinates from its store locator, see `GYM_REVIEW_18GYM.md`; no OSM gym within 100 m) | **Approved 2026-12-09: added** as id -10 in GymOverrides.json (pin check on the imagery still advised) | High that the chain lists it; I could not find a second source |
| Body Fit (electrofitness, a studio) | Str. Aurel Popp 16 | none | Unsure whether it is a gym; skip | Low |
| Supersonic Gym | Str. Nicolae Golescu 43 | none (company registry only, activity code 9313) | Unsure; check by looking | Low |

CrossFit Satu Mare SRL shows 0 RON revenue for 2025 in the company registry, so it may have closed; not in OSM, nothing
proposed. World Class and Stay Fit have no Satu Mare club (stayfit.ro has no page for it; World Class not checked
beyond the earlier chains pass). Not checked: Wellhub partners.

## Târgu Neamț (box 47.15,26.28 – 47.28,26.48): 0 gyms in OSM on the first read; **4 after your edits on 2026-12-09**

Overpass returned an empty result for `leisure=fitness_centre` (retried once; a second query on `sport=fitness` also
returned nothing). The town has no gym on the list at all, so a workout there can never be verified as at a gym.
Web search found no gym in Târgu Neamț (only Piatra Neamț, about 30 km away, which has 18GYM at Bd. Nicolae Dăscălescu 260 and a FITFABRIK
SRL fitness registration). stayfit.ro has no page for Târgu Neamț. **Nothing can be proposed without a local source:**
no names, addresses or pins were found, and none were guessed.

**Asked about by name (2026-12-09): Zeus Gym and Steelman.** Web search found no page for either in Târgu Neamț (the
only "Zeus Gym" hits are in Slovakia), and OpenStreetMap's Nominatim geocoder found no place of either name there. Both
are probably Facebook-only. **Unsure, no address, no pin: nothing can be added without a street.** If you give me the
street and number, I can geocode each; the pin must still be checked on the building (150 m rule).

**Addresses you gave (2026-12-09), geocoded on Nominatim:**

| Gym | Address you gave | Geocode | Verdict |
|---|---|---|---|
| Zeus Gym | Complex Comercial, Str. Mihail Kogălniceanu, 615200 | Street only: Str. Mihail Kogălniceanu runs through town, one hint at 47.2073, 26.3673 (the street, not the complex). No number, so the complex is unknown. | **Not good enough for a pin.** Needs the complex's name or number, or a look on the map. Not added. |
| Steelman | Aleea Salcâmilor nr. 1, et. 2, 615200 | Nominatim has no "Aleea Salcâmilor" in Târgu Neamț (three spellings tried). | **No pin.** Needs a map look (the street may be unmapped or named differently). Not added. |

**Added by you on OpenStreetMap, 2026-12-09 (confirmed on Overpass, edit date 2026-12-09):**

| OSM id | OSM name | Pin | Note |
|---|---|---|---|
| w50074141 | Zeuzgym | 47.2062, 26.3593 | An older way you retagged. Name spelled "Zeuzgym". |
| w1591857078 | Zeuz Gym | 47.2066, 26.3655 | ~490 m from the first: your second Zeuz location. |
| w1591854214 | C. S. Steelman | 47.2061, 26.3601 | ~65 m from the first Zeuzgym. |
| w1591855586 | Aer SportClub | 47.2015, 26.3591 | |

These are building outlines with no address tags. The app picks them up at the next weekly import, so **no override is
needed**; nothing was added to `GymOverrides.json`. Optional: add `addr:*` and a consistent name ("Zeuz Gym" for both).

## Counts

| | Open | Closed | Moved | Missing (add) | Unsure |
|---|---|---|---|---|---|
| Satu Mare | 0 | 0 | 0 | 1 (18GYM) | 4 in OSM + 2 unlisted |
| Târgu Neamț | 0 | 0 | 0 | 0 | 0 |

## For your decision

1. Add 18GYM Satu Mare (the only clean line, from the chain's own coordinates)?
2. Târgu Neamț: do you know its gyms (names or streets)? Give me a list and I will geocode them on OSM's Nominatim,
   or add them on OpenStreetMap yourself (`docs/OSM_EDITING_GUIDE.md`); the web gave nothing I could trust.
3. Satu Mare's four unsure gyms need a look on the ground or on Facebook (not read here).
