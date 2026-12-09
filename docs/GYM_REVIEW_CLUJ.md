# Gym review: Cluj-Napoca (0.28 section 0c, second pass: the independents)

Working file, **not committed until reviewed**. Nothing in any database or in `GymOverrides.json` was changed.
The chains pass (World Class, Stay Fit, 18Gym) is in `docs/GYM_REVIEW_OTHER_CITIES.md` and `docs/GYM_REVIEW_18GYM.md`;
this adds the rest. Same method and caveats as `docs/GYM_REVIEW_BUCURESTI.md`.

- **OSM data:** `leisure=fitness_centre` in the box 46.70,23.50 – 46.85,23.72, read from Overpass on 2026-12-09: **53 gyms**.
- **Checked against:** each gym's own website where OSM lists one (reachable = still operating), Burn Fitness's and
  Revo Fitness Club's club lists, and web search. No Google Maps data. Geocodes: Nominatim, one request per second.
- **Weak spot:** small gyms with only a Facebook page. I did not read Facebook; they stay **unsure**, kept as they are.
  The "unsure" lines are not evidence of closure.

## A. Open (site or chain list checked, keep)

| OSM id | Name | Found | Conf. |
|---|---|---|---|
| n4512139563 | Big Fitness | bigfitness.ro live (Str. Bucegi 19) | High |
| n2817623201 | Body Time | body-time.com live (Str. Horea 57) | High |
| n12085004200 | Avo Gym | avogym.ro live (Str. Soporului 17) | High |
| n4774980959 | Burn Fitness Club | burncluj.ro live (Mehedinți 82) | High |
| w1557315294 | Burn Fitness Flora | burncluj.ro: Aleea Padin 21, Complex Flora | High |
| n13101107975 | Burn Fitness | burncluj.ro, București 55 (geocode 46.7811, 23.6053, same spot) | High |
| n6876005885 | Burn Fitness | no address (46.7553, 23.5768); Burn lists Zorilor, Mănăștur, Mărăști, Sigma, Flora, so this is one of them | Medium |
| n11786625459 | REVO Fitness Club - MĂNĂȘTUR | revofitnessclub.ro lists Str. Berăriei 6, but that is its **Calea Turzii** club, not Mănăștur | High it exists; **rename** to "REVO Calea Turzii" (suggested) |
| n10829043174 | ReVo Gym | 46.7556, 23.5987, ~110 m from Revo's Str. Augustin Presecan 2 | Medium; rename to "REVO Fitness Club" |

## B. Missing from OSM

| Gym | Address (own site) | Geocode hint | Proposed | Conf. |
|---|---|---|---|---|
| REVO Fitness Club Mănăștur | Str. Oașului 86–90, bloc O, 24/7 | 46.7941, 23.6047 (apartments; this is nowhere near the Mănăștur district, so check the address) | Unsure; check the map | Low |
| REVO Iris (Mărăști) | Str. Dorobanților 105, parking Mărăști, etaj 4 | same address as the 18Gym n11515789505 at Calea Dorobanților 105 and Iris | Check: probably Iris; a gym with a different brand may share the mall | Low |
| Burn (rest of the chain) | Zorilor, Mănăștur, Mărăști, Sigma: addresses not read | none | Check which OSM Burn entries are which | Low |

## C. Not gyms or not public (approved 2026-12-09, added to GymOverrides.json as hide lines; not applied to any database)

merryZdance (n2817470949, a dance school, site unreachable), Alverna Spa (n2829535602, site unreachable), Runa Pilates
(n13342047455), Reshape Studio (n10035781460), Bombshell (n13334582497, probable studio), "Sală fitness angajați Digi"
(n9559990967, a company gym: hide), "Sala de Sport a Armatei" (n14270630466, military hall, not public). Medium.

## D. Unsure (no site, nothing found; keep, Low)

Granata Gym (n4575836289, granatagym.ro unreachable), 4Fitness (n5598351662), Fit Way (n6450568696), RevoGym
(n7178575385; 46.7766, 23.6119, not at any Revo address I found), Fitness (n7735234347), GG SPORT (n7848616635),
Primal Fitness (n8327424483), TTC (n8449187823), AllMotion (n8797481808), Evolve (n9524543205), Gold Gym
(n10039427032), Fortuna (n10638131383), Premium Fitness (n10685577286), Aruba Fitness Club (n10718564405), Smart Move
(n10725662918), ICON Training & Recovery (n10899577264), Best Gym (n11482934402), Body Boost (n14303205048), Shape
Express (w188117483), Total Gym (w276704120), OH Sport (w277782462), Vivacity (w1053055915).

## Counts

| Open | Closed | Moved | Missing (add) | Unsure | Not a gym |
|---|---|---|---|---|---|
| 9 (+ the chains pass) | 0 | 0 | 0 clean (3 unsure) | 22 + 3 | 7 |

## For your decision

1. Hide the 7 in C (Digi and the army hall most clearly)?
2. Rename n11786625459 to "REVO Calea Turzii" (OSM names it "Mănăștur" but its address is Calea Turzii)?
3. Revo and Burn have more clubs than OSM has clearly marked; a local look at the map would settle B.
4. The Facebook-only gyms (D) stay unsure unless you know them.
