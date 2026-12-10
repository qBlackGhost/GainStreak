# Gym review: Sibiu, Bacău, Pitești, Arad and Târgu Mureș (0.28 section 0c, full pass)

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

## Sibiu (box 45.75,24.08 – 45.83,24.20): 8 gyms in OSM

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n5916268285 | Power Kick Fitness | Unsure | Nothing usable found by web search. | Keep | Low |
| n5963273589 | Global gym | Unsure | Nothing usable found by web search. | Keep | Low |
| n8260620977 | Wolf Gym Fitness & Bodybuilding | Unsure | Facebook only, not read. | Keep | Low |
| n11261954053 | Unic Gym | Unsure | unicgym.ro answers with a bot check, so I could not read it. The company reports 2025 revenue ([termene.ro](https://termene.ro/en/firma/44927417-UNIC-GYM-FITNESS-SRL)). | Keep | Low |
| n12009812214 | 24 Fit | Unsure | Nothing usable found by web search. | Keep | Low |
| n12033642675 | Body Time | Unsure | BeFit Hipodrom (Aleea Seviș 2A) geocodes 78 m away, on a street-level hit: either neighbours or BeFit took over this space. | Keep; check whether to rename to BeFit | Low |
| n13888822301 | Fitness Welt | Unsure | Nothing usable found by web search. | Keep | Low |
| w513289508 | Gym Tonic | Unsure | Nothing usable found by web search. | Keep | Low |

**Missing from the list** (Pin = OpenStreetMap Nominatim; only "number" or an outline is close to the building, and each still needs the 150 m check)

| Gym | Address | Pin | Pin level | Source | Proposed | Conf. |
|---|---|---|---|---|---|---|
| Stay Fit Promenada | Str. Lector 1-3A | 45.79654, 24.16352 | number | [stayfit.ro](https://stayfit.ro/sibiu/promenada/) | Add | High |
| 18GYM Dumbrava | Piața Unirii 10 | 45.79235, 24.14783 | number | [18GYM review](GYM_REVIEW_18GYM.md) | Add | High |
| BeFit Metalurgiștilor | Str. Metalurgiștilor 1-3 | 45.79711, 24.13539 | number | [befit.ro](https://befit.ro/cluburi-befit/sibiu-metalurgistilor) | Add | High |
| BeFit Șerbota | Str. Șerbota 1A | 45.79367, 24.16235 | street only | [befit.ro](https://befit.ro/cluburi-befit/sibiu-serbota) | Add; pin needed | High |
| BeFit Hipodrom | Aleea Seviș 2A | 45.77418, 24.15288 | street only | [befit.ro](https://befit.ro/cluburi-befit/sibiu-hipodrom) | See n12033642675 | High |
| Stay Fit Malului | Str. Malului 8 | 45.79920, 24.14392 | street only | [stayfit.ro](https://stayfit.ro/sibiu/malului/) | Add; pin needed | High |
| Stay Fit Shopping City | Shopping City Sibiu (Șelimbăr) | 45.77721, 24.17139 | bus stop at the mall | [stayfit.ro](https://stayfit.ro/sibiu/shopping-city/) | Add; pin needed | High |

**Seen but not proposed:** CrossFit Sibiu by EE ([crossfit.com](https://www.crossfit.com/gym/35342/crossfit-sibiu-by-ee)): no street found.

**Counts:** open 0 (of which rename 0), closed 0, moved 0, missing 7 (3 with a usable pin), unsure 8, not a gym or duplicate 0.

**For your decision:**

1. Add the 3 number-pin clubs; 4 more need pins.
2. Is Body Time at Hipodrom now BeFit?

## Bacău (box 46.53,26.86 – 46.61,26.96): 7 gyms in OSM

**City Gym was bought** by Mozaik Investments and is being folded into Urban Fitness ([startupcafe.ro](https://startupcafe.ro/?p=104274), July 2026). [urbanfitness.ro](https://urbanfitness.ro/cluburi) lists three open Bacău clubs.

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n9256460177 | Alternativ Sport Club | Unsure | Nothing usable found by web search. | Keep | Low |
| n12883932743 | The Gym Bacau | Unsure | thegymbacau.ro answers with a bot check, so I could not read it. | Keep | Low |
| n13037204086 | Know Limits | Open | Own site, Bd. Unirii 2: [knowlimitsstudio.ro](https://knowlimitsstudio.ro/) | Keep | High |
| n14137984865 | City Gym | Open | City Gym; Urban's Piața Sud club (Str. Carpați 8A) is 168 m away: [urbanfitness.ro](https://urbanfitness.ro/cluburi) | **Rename** to "Urban Fitness" | Medium |
| n14214113926 | Urban' Fitness | Open | Urban Supernova, Str. Milcov 2-4 (85 m): [urbanfitness.ro](https://urbanfitness.ro/cluburi) | **Rename** to "Urban Fitness" (OSM has "Urban' Fitness") | High |
| w439331273 | (no name, 46.5682, 26.9176) | Unsure | No name in OSM. | Keep; local check | Low |
| w1012749493 | Sala de gimnastică „Monica Roșu" | Not a gym | The "Monica Roșu" artistic gymnastics hall, not a public gym. | Hide | Medium |

**Missing from the list** (Pin = OpenStreetMap Nominatim; only "number" or an outline is close to the building, and each still needs the 150 m check)

| Gym | Address | Pin | Pin level | Source | Proposed | Conf. |
|---|---|---|---|---|---|---|
| BeFit Luceafărul | Str. Nicolae Bălcescu 3 | 46.56716, 26.91071 | number | [befit.ro](https://befit.ro/cluburi-befit/bacau-luceafarul) | Add | High |
| BeFit Universitate | Str. Spiru Haret 8 | 46.55554, 26.90774 | number | [befit.ro](https://befit.ro/cluburi-befit/bacau-universitate) | Add | High |
| Urban Fitness Arena Mall | Str. Ștefan cel Mare 28 | 46.58026, 26.91469 | number | [urbanfitness.ro](https://urbanfitness.ro/cluburi) | Add | High |
| 18GYM Central Plaza | Str. Erou Ciprian Pintea 29 | 46.55568, 26.91693 | number | [18GYM review](GYM_REVIEW_18GYM.md) | Add | High |
| Stay Fit Aurora | Str. Narciselor 14bis (Aurora Retail Park) | 46.53952, 26.90970 | retail park outline | [stayfit.ro](https://stayfit.ro/bacau/aurora/) | Add | High |

**Counts:** open 3 (of which rename 2), closed 0, moved 0, missing 5 (5 with a usable pin), unsure 3, not a gym or duplicate 1.

**For your decision:**

1. Add the 5 missing clubs (all have usable pins)?
2. Rename City Gym and Urban' Fitness to "Urban Fitness"; hide the gymnastics hall?

## Pitești (box 44.82,24.82 – 44.90,24.93): 6 gyms in OSM

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n4621364014 | Xtreme Fitness | Unsure | A directory places it in the New Planet building ([fitnet.ro](https://fitnet.ro/cluburi-fitness-pitesti), undated). | Keep | Low |
| n11514613627 | Impact Fitness Studio | Unsure | impact-fitness.ro gives Bd. N. Bălcescu 138A, non-stop: [impact-fitness.ro](https://impact-fitness.ro/). My geocode of that number was street level and 940 m off, so check the pin. | Keep | Medium it is open |
| n11830875120 | Stay Fit Gym | Open | Stay Fit Argeș Mall (114 m): [stayfit.ro](https://stayfit.ro/pitesti/arges-mall/) | Keep | High |
| n12237762184 | clever fit | Unsure | Nothing usable found by web search. | Keep | Low |
| n12375871248 | Stay Fit Gym | Open | Stay Fit Central, Mall Trivale: [stayfit.ro](https://stayfit.ro/pitesti/central/) | Keep | High |
| w261105325 | Elyssium Gym | Open | Own site, Bd. Frații Golești 55: [elyssiumgym.ro](https://elyssiumgym.ro/) | Keep | Medium |

**Missing from the list** (Pin = OpenStreetMap Nominatim; only "number" or an outline is close to the building, and each still needs the 150 m check)

| Gym | Address | Pin | Pin level | Source | Proposed | Conf. |
|---|---|---|---|---|---|---|
| Stay Fit Nord | Bd. N. Bălcescu 26 per a directory; the chain's page prints no address | 44.87955, 24.83928 | street only | [stayfit.ro](https://stayfit.ro/pitesti/nord/), [fitnet.ro](https://fitnet.ro/cluburi-fitness-pitesti) | Add; pin needed | Medium |

**Seen but not proposed:** United Fitness Center (Bd. N. Bălcescu, Complex Big, non-stop; [unitedfitness.ro](https://unitedfitness.ro/) answers but shows no readable text): no number, not geocoded.

**Counts:** open 3 (of which rename 0), closed 0, moved 0, missing 1 (0 with a usable pin), unsure 3, not a gym or duplicate 0.

**For your decision:**

1. Add Stay Fit Nord once someone places the pin.

## Arad (box 46.14,21.26 – 46.22,21.38): 6 gyms in OSM

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n11218068040 | Kratos Gym 3 | Unsure | Nothing usable found by web search. | Keep | Low |
| n12145955446 | Top Fighter's Club | Unsure | "Top Fighter's Club": may be a fight club. | Keep | Low |
| n13118865699 | 18Gym | Unsure | 18GYM's store locator puts its Arad club at Calea Aurel Vlaicu 267 (Agora), 636 m from this node: [18GYM review](GYM_REVIEW_18GYM.md) | Keep; check whether the node is misplaced | Low |
| n13685010210 | Kratos Gym 1 | Unsure | Nothing usable found by web search. | Keep | Low |
| n13745160502 | Trucker's Gym | Unsure | Nothing usable found by web search. | Keep | Low |
| w317679436 | Lifestyle Gym | Open | Lifestyle Gym 1, Calea Aurel Vlaicu 165 (73 m): [lifestyle-gym.ro](https://lifestyle-gym.ro) | Keep | High |

**Missing from the list** (Pin = OpenStreetMap Nominatim; only "number" or an outline is close to the building, and each still needs the 150 m check)

| Gym | Address | Pin | Pin level | Source | Proposed | Conf. |
|---|---|---|---|---|---|---|
| Stay Fit AFI | Calea Aurel Vlaicu 14 | 46.19207, 21.31701 | number | [stayfit.ro](https://stayfit.ro/arad/afi/) | Add | High |
| Lifestyle Gym 2 (Micălaca) | Str. Viorelelor 1 | 46.18065, 21.34357 | number | [lifestyle-gym.ro](https://lifestyle-gym.ro) | Add | Medium |
| Lifestyle Gym 3 (Adora) | Str. Cocorilor 49 | 46.18917, 21.30333 | number | [lifestyle-gym.ro](https://lifestyle-gym.ro) | Add | Medium |
| Stay Fit Vladimirescu | Str. Cetății Orod, Vladimirescu | 46.15613, 21.39334 | street only | [stayfit.ro](https://stayfit.ro/arad/vladimirescu/) | Add; pin needed | High |

**Not open yet (add later):** Urban Fitness, Calea 6 Vânători 2-4 (46.19036, 21.31930; 165 m from Kratos Gym 3), Q1 2027: [urbanfitness.ro](https://urbanfitness.ro/cluburi).

**Seen but not proposed:** CrossFit Arad ([crossfit.com](https://www.crossfit.com/gym/31684/crossfit-arad)): no street found.

**Counts:** open 1 (of which rename 0), closed 0, moved 0, missing 4 (3 with a usable pin), unsure 5, not a gym or duplicate 0.

**For your decision:**

1. Add Stay Fit AFI and Lifestyle Gym 2 and 3?
2. Where is 18GYM Arad really (n13118865699 or Agora)?

## Târgu Mureș (box 46.51,24.50 – 46.58,24.62): 12 gyms in OSM

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n948403343 | Gold gym | Unsure | Perhaps Gold Gym's Str. Ostrovului 6 club (the geocoder does not know that street): [gold-gym.ro](https://gold-gym.ro/) | Keep | Medium it is open |
| n4904741140 | CrossFit | Unsure | Nothing usable found by web search. | Keep | Low |
| n9481223162 | 18 Gym | Open | 18GYM Aleea Carpați (8 m): [18GYM review](GYM_REVIEW_18GYM.md) | Keep | High |
| n9481819807 | Beauty&Infrashape Studio | Not a gym | A beauty and slimming studio; bisstudio.ro no longer resolves. | Hide | Medium |
| n9481819809 | Gold Gym | Unsure | Gold Gym's site now lists only Str. Ostrovului 6 and Str. Livezeni 6, not Bd. 1 Decembrie 1918 179: [gold-gym.ro](https://gold-gym.ro/) | Keep; check whether closed | Low |
| n9483865470 | 18 Gym | Open | 18GYM Pandurilor (the chain's pin is 495 m off): [18GYM review](GYM_REVIEW_18GYM.md) | Keep | Medium |
| n9500565497 | Studio Atletica | Unsure | "Studio Atletica": may be a studio. | Keep | Low |
| n10235313743 | FG Academy | Unsure | Nothing usable found by web search. | Keep | Low |
| n12082367447 | 18 Gym Tudor Auchan | Open | 18GYM Tudor Auchan (53 m); it was missing at the time of the 18GYM review: [18GYM review](GYM_REVIEW_18GYM.md) | Keep | High |
| n12601373029 | Procardia Gymnastic Club | Not a gym | A medical and recovery centre: [www.procardia.org](https://www.procardia.org/) | Hide | Medium |
| n13464234572 | Agora Fitness Center | Unsure | Nothing usable found by web search. | Keep | Low |
| w88279881 | Gold Gym Tudor | Open | Gold Gym, Str. Livezeni 6 (145 m): [gold-gym.ro](https://gold-gym.ro/) | Keep | High |

**Missing from the list** (Pin = OpenStreetMap Nominatim; only "number" or an outline is close to the building, and each still needs the 150 m check)

| Gym | Address | Pin | Pin level | Source | Proposed | Conf. |
|---|---|---|---|---|---|---|
| 18GYM Mureș Mall | Piața Victoriei 14, floor 2 | 46.53994, 24.55771 | number | [18GYM review](GYM_REVIEW_18GYM.md) | Add | High |

**Counts:** open 4 (of which rename 0), closed 0, moved 0, missing 1 (1 with a usable pin), unsure 6, not a gym or duplicate 2.

**For your decision:**

1. Add 18GYM Mureș Mall; hide the beauty studio and the medical centre?
2. Is the Gold Gym at 1 Decembrie 179 closed?
