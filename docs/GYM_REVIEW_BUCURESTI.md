# Gym review: București (0.28 section 0c, first pass: the chains)

Working file, **not committed until reviewed**. Nothing in any database was changed.

- **OSM data:** `leisure=fitness_centre` in the box 44.33,25.95 – 44.55,26.25 (București plus Voluntari, Otopeni,
  Popești-Leordeni, Bragadiru), read from the public Overpass server on 2026-11-25: **131 gyms** (132 on 2026-12-09, see section 6) (6 without a name).
- **Checked against:** the chains' own club lists: World Class (its own club JSON, 33 București-area clubs), Stay Fit
  (`stayfit.ro/bucuresti/<club>`, one page per club), BeFit (6 clubs), Columbia Fitness (4 clubs). No Google Maps data.
- **Method:** each club's official address was matched to the OSM gym with the same street and number; where OSM has no
  number, the nearest OSM gym by Nominatim geocode was used. A **geocode is only a hint** (most came back at street
  level); none of the "missing" pins below is good enough for the 150 m check until it is placed on the building.
- **Second pass (2026-12-09):** the independents, section 6: own sites checked where OSM lists one; Facebook-only gyms
  stay unsure.

## 1. World Class (33 clubs on worldclass.ro, 35 gyms in OSM)

29 clubs match an OSM gym by address (Downtown, Charles de Gaulle, Grand, AFI Tech, AFI Cotroceni, One Cotroceni,
Campus 6, Lujerului, Plaza, Militari, Jiului, Promenada, America House, Expo, Oregon Park, Caro, Veranda, Jolie Ville,
Atlantis, Mega Mall, Titan, Titan Park, ParkLake, InCity, București Mall, Asmita Gardens, Otopeni, Upground, Sudului).

| Item | OSM id | What | Proposed | Confidence |
|---|---|---|---|---|
| Sema Park | none | Splaiul Independenței 319, clădirea E2. Not in OSM (the nearest gym is "Daso Cado Regie" at 315B, a different gym). | **Add** (needs an exact pin) | High that it exists |
| Planet | none | Str. Emil Racoviță 1, Pipera (Voluntari). Not in OSM. | **Add** (exact pin needed) | High |
| One High District | w1579475787? | Șos. Fabrica de Glucoză 14. An unnamed "World Class" building (7 levels, 44.4774, 26.1243) sits ~500 m east of Upground; probably this one. | Keep; check on the map | Medium |
| Cosmopolis | w1208539328? | Centura București, Ștefăneștii de Jos. A "World Class" building without address at 44.5369, 26.1692 is the only candidate. | Keep; check | Low |
| World Class "Le Club" | n7009390826 | Str. Aron Cotruș 20 (44.4854, 26.0874). **Not on World Class's club list.** Tagged `branch=Le Club`, surveyed. | Unsure: maybe closed or members-only; check | Low |
| Names | several | World Class's own names would help ("World Class Titan", "…Plaza", …); the OSM names are all just "World Class". | Optional rename | n/a |

## 2. Stay Fit (about 33 clubs listed for București and Ilfov, 12 gyms in OSM)

In OSM and matching an official club: Teiul Doamnei 35A, Domenii (n8026566916, ~70 m), Lemon Park (Voluntari,
n11398454547), Colosseum / Chitilei 284, Grand Arena / Metalurgiei 12-18, Ghencea, Popești Vest 37, Otopeni /
Odăii 42, Metalurgiei 132 (n14114803103 "StayFitGym", ~350 m from the geocode, Medium).

OSM entries that match **no** club on stayfit.ro: **Progresului 151-171** (n6782638077, `oh` set) and **n8828063879**
(44.4845, 26.1197, near Fitclub Factory). Both: unsure, maybe closed or another brand; check.

**Missing from OSM** (club, official address; all High confidence that it exists, pins are geocode hints only):

| Club | Address | Geocode hint |
|---|---|---|
| Cocor | Bd. Ion C. Brătianu 29-33 (Cocor mall) | 44.4347, 26.1030 (street) |
| Crângași | Bd. Constructorilor 16A (Auchan Crângași) | 44.4578, 26.0404 |
| Fizicienilor | Str. Fizicienilor 1 | 44.4127, 26.1503 |
| Fundeni | Șos. Fundeni 159 (Sir Fundeni) | 44.4632, 26.1539 (place) |
| Esplanada | Șos. Vergului 20 (former Cora Pantelimon) | 44.4374, 26.1866 |
| Jiului / Marmura | Bd. Bucureștii Noi 25 (Marmura Residence) | 44.4791, 26.0431 |
| Pallady | Bd. Theodor Pallady 51N | 44.4080, 26.1919 (street) |
| Pantelimon | Bd. Chișinău 1 | 44.4451, 26.1585 |
| Petre Ispirescu | Str. Petre Ispirescu 86 (Coral Center) | 44.4152, 26.0617 |
| Prosper | Calea 13 Septembrie 221-225 (Prosper Plaza) | 44.4200, 26.0657 |
| Romana | Calea Dorobanți 5-7 (Sheraton, mezanin) | 44.4466, 26.0989 (~500 m from Sky Fitness Romana, a different gym) |
| Titulescu | Șos. Nicolae Titulescu 171 | 44.4528, 26.0731 (street) |
| Valea Cascadelor | Str. Valea Cascadelor 11B | 44.4301, 26.0039 |
| Vitan | Str. Răcari 57 | 44.4132, 26.1382 |
| Supernova Alexandriei | Șos. Alexandriei 152 | 44.3995, 26.0440 |
| Dorobanți | Str. Loc. Av. Radu Beller 5-7 | 44.4611, 26.0945 |
| Domenii Business Park | Str. Copilului 20 | 44.4646, 26.0615 |
| Pipera Nord | Șos. Pipera 46H, clădirea C6 | 44.4831, 26.1097 |
| Pipera (Iride) | Bd. Dimitrie Pompei 9-9A (Iride Business Park) | not found |
| Voluntari (Gheata) | Bd. Voluntari 72 | 44.4867, 26.1802 (street) |
| Ștefănești, Balotești, Chitila, Crevedia | Ilfov villages | outside the app's city; skip for now |
| Ozana | address not found on its page | needs a look |

## 3. BeFit (6 clubs, 4 in OSM)

In OSM: Olteniței 4A (n13800632736, "Eroii Revoluției"), Ilioara 54 (n13800541348, "MPark Titan"), Pipera Plaza
(n13800621277, București Nord 14), Popești-Leordeni (n13800643176, Olteniței 27B). All four are named just "BeFIT"
(or "BeFIT Gym"); the Timișoara review's naming advice applies.

Missing: **BeFit Giurgiului** (Șos. Giurgiului 59-61) and **BeFit Timișoara** (Bd. Timișoara 14a, 44.4288, 26.0422 as
a building-level geocode, ~215 m from "GymHouse", a different gym). Both High.

## 4. Columbia Fitness (4 clubs on the site: Orhideea, Mihai Bravu, Militari, Bragadiru)

All 4 are in OSM (n6793227019 Orhideea, n13818708340 Mihai Bravu, n11229751137 Militari with no address, n13818703695
Bragadiru). **Keep**, High. Militari's entry has no name beyond "Columbia Fitness".

## 5. Counts so far

| Chain | Official clubs | In OSM | Missing |
|---|---|---|---|
| World Class | 33 | 31 (29 sure) | 2 to add (Sema Park, Planet), 2 unsure |
| Stay Fit | ~33 (about 24 in or next to the city) | 9 sure | **about 19** in the city, plus Ilfov |
| BeFit | 6 | 4 | 2 |
| Columbia | 4 | 4 | 0 |

Stay Fit is the big hole: **OSM has about a third of its Bucharest clubs**.

## 5b. More chains (own sites, 2026-11-25)

| Chain | Official clubs | In OSM | Missing / change |
|---|---|---|---|
| **Level Up** (formerly Sweat, MedLife; level-up.ro) | The Light (Bd. Iuliu Maniu 6Q, et. 11), Promenada (Str. Barbu Văcărescu 313-315), Tineretului (Calea Șerban Vodă 206-208), Arcul de Triumf (Str. Clucerului 78-80), Drumul Taberei (Bd. Drumul Taberei 115), Vitan (new, address not on the page); West Gate and Green Gate are presale; a news item also names Bd. Râmnicu Sărat 41 (Bobocica) | 1: n11508840140 "Sweat" at Iuliu Maniu 6Q | **Rename** that one to Level Up The Light (keeps the id). **Add** Promenada, Tineretului, Arcul de Triumf, Drumul Taberei; Vitan and Râmnicu Sărat once an address is confirmed. Don't add West Gate / Green Gate until open. |
| **Downtown Fitness** (downtownfitness.ro) | 5: Obor, Mihalache, Mihai Bravu, Vitan, Matei Basarab & SPA. The site shows Calea Vitan 13-19, Str. Laborator 14 and Aleea Câmpul Moșilor (Obor); I could not tell which of the other four clubs the first two belong to. | 1 (Obor, n9499379713) | **Add** 4; street addresses for Mihai Bravu, Mihalache and Matei Basarab still to read from the site |
| **KOM Fitness** (komfitness.ro) | 5: Big (Nițu Vasile 9, Piața Sudului), Metalurgiei (Bd. Metalurgiei 78), Dream Town (Amurgului 55), Fitness & Spa (Popești Vest 13), Electromagnetica (Calea Rahovei 266-268) | 4 (n12758226981, n12925628892, n10258067350, w573714246) | **Add** Electromagnetica; the OSM names are inconsistent ("KomFitness II" = Dream Town) |
| **Sas Gym** | site unreachable; not verified | 2 | unsure |
| **Nr1 Fitness, Be Live, Sky Fitness, Max Fitness, Clever Fit** | their sites were unreachable or have no list; web search found nothing usable | several | unsure; need another source or a look |

## 6. Independents and noise (second pass, 2026-12-09)

OSM re-read on 2026-12-09: **132 gyms** (one more than on 2026-11-25). Checked: each gym's own website where the OSM
entry lists one (reachable = still operating, with address read from the page), plus web search. **Web search found
almost nothing for București independents** (it returns directory pages with no data); most small gyms live only on
Facebook or Instagram, which I did not read. That is the weak spot, as in Timișoara: those stay **unsure** and keep
their OSM entry. Nothing was guessed. Geocodes from Nominatim (1 request/s) are street/house hints, not exact pins.

### 6a. Open, site checked (keep)

| OSM id | Name | Found | Proposed | Conf. |
|---|---|---|---|---|
| n9884752284 | FitMotion Gym | fitmotiongym.ro live, prices current; clubs Drumul Taberei and Prelungirea Ghencea 147K | Keep | High |
| n10574852353 | Be Live Fitness | belivefitness.ro live; Valea Oltului 67-71 area is the "Drumul Taberei" club | Keep | High |
| n13039403770 | Be LIVE Fitness Aviației | belivefitness.ro: Str. Nicolae Coculescu 1C, Sector 1 | Keep | High |
| n10893422850 | 700 Fit Club | go700.ro: Str. Brașov 25 (Drumul Taberei) | Keep | High |
| n12856986014 | Fitology | fitology.ro: Bd. Unirii 18, non-stop | Keep | High |
| n13162424502 | Infinity Gym (Panduri 71) | infinitygym.ro lists Panduri | Keep | High |
| n12107874913 | Infinity Gym (no address) | at 44.4419, 26.1663, ~120 m from the site's Pantelimon club (Șos. Pantelimon 300, geocode 44.4422, 26.1667) | Approved 2026-12-09: rename "Infinity Gym Pantelimon" (in GymOverrides.json) | Medium |
| n14056796075 | Matrix Gym | matrixgymtitan.ro live, Bd. Basarabia | Keep | High |
| n12207186671 | GymHouse | gymhouse.ro live, Drumul Taberei | Keep | High |
| n12667426502 | Daso Cado Regie | gym.dasocado.ro live | Keep | High |
| n13686410760 | The Block Gym | theblockgym.ro live (page text not readable) | Keep | Medium |
| n12194806434 | Siena Fitness and Spa | siena-fit.ro live, Popești-Leordeni | Keep | High |
| n11530720722 | My Motric | mymotric.ro live (Splaiul Unirii 165) | Keep | Medium |
| n4716466504 | Daimon Wellness | daimonclub.ro live (social club; gym part not confirmed) | Keep | Low |
| n10276703685 | Wellness Club by Greenfield | club.greenfieldresidence.ro live (residents' club, may not be open to all) | Keep | Low |
| n11735416869 | *(no name)* | militariwellness.ro live: it is "Militari Wellness" | Approved 2026-12-09: **rename** "Militari Wellness" (in GymOverrides.json) | Medium |

### 6b. Sites not reachable (unsure)

Alexa Fitt (n4783430792, alexafitt.com), Nr1 Fitness (n8143644129 Iuliu Maniu 244J, nr1fitness.ro; the chain's first
Romanian club opened near Păcii metro, Rotar Park, plausibly this one), Sky Fitness Romana (n9947523117), Crystal Iron Gym
(n12297209170), Johnson Fitness (n14135693260), Galactic Gym (n14290035701, a climbing wall), Max Fitness Sud
(w170986589), Best Fitness Gym (w295154510). Each timed out or failed from here, which proves nothing (could be my
network). **Unsure, Low, keep.** Sas Gym ×2 (n5754905621 Drumul Taberei 89B, n6779147078 Piața Alba Iulia): no site found,
search found nothing; unsure, keep.

### 6c. Not gyms (approved 2026-12-09, added to GymOverrides.json as hide lines; not applied to any database)

Pilates and yoga: Body Tailors Pilates (n12688650475, site says "Pilates Reformer"), Luma Pilates (n13086863188),
Pilates House Morarilor (n13911752051), Pilates Rocks (n6484905501), Shaya Pilates (n6484905499), Studio 35 Pilates
(n10277931746). Dance/other: Magic Dance (n10786628505, "școala de dans"), Zumba Fitness (n12057549622), Cemtrul Ananda
(n7018311385), Power Plate (n6937143921), "Sala de antrenament pentru box" (w450195002, a building). Confidence Medium
(High for Magic Dance, Body Tailors).

### 6d. Duplicates

n12109781163 "Fitness Evolution" and unnamed w1307423669 are the same spot (44.441, 26.1567): hide the unnamed one.
Fitology ×2 are two places (see 6a for Unirii; n11619043395 at 44.4428, 26.1183 is unchecked). "nr1 fitness" n13274641333 vs n8143644129 and the two
Infinity Gyms are different places.

### 6e. Unsure, no source found (keep, Low)

Lady Fit (n3462280482), Luca's Gym (n4318030295), Fit4You (n5014501522), omnix (n5387160422), Costin Bucura Studio
(n5714641937), Berry fitness & spa (n5939276218), Gema Fitness (n6859019448), Beat45 (n6968373513), Equilibrium
(n6677085386), Dinamic Fitness Club (n8164508686), Get Fit 113 (n8367069791), Fitclub Factory (n8828063882), World Gym
(n9891656069), Bodyfit (n10210281018), Clever Fit (n10719604562), Urban Fitness & Gym (n10925348224), Natural High
(n11099015005), North District Gym (n11099158939, Facebook only), Lady Factory Gym (n11101750341), My Gym
(n11514826264), Fitology Sport Studio (n11619043395), Total Power (n12330502775), TONIC FIT (n12413892801), Fight Fit
by Cristi Spetcu (n12829024801, Facebook only), Anturaj Fitness (n13729530234; bucharest.ro lists hours Mon-Fri
07-22, Sat 09-18), Elite Gym (n14316593717), Wellness Club (w176329459), NYX (w497099835), Alexandreea Club Fitness & SPA
(w781297040). No name: n6484902509, w692336082, w972906687, w1568673178 (each needs a look on the map).

### 6f. Missing from OSM (found on the gyms' own sites; geocodes are hints)

| Gym | Address (own site) | Geocode hint | Proposed | Conf. |
|---|---|---|---|---|
| 700 Fit Club Băneasa | Str. Horia Măcelariu 83, Sector 1 | 44.4903, 26.0884 (building, Cortina Residence) | Add (pin check) | High it exists |
| 700 Fit Club Pantelimon | Șos. Pantelimon 248-250, bl. 59-60, mezanin | 44.4430, 26.1544 (house) | Add (pin check); ~250 m from OSM "Fitness Evolution", a different name | High |
| FitMotion Gym Ghencea | Prelungirea Ghencea 147K, Sector 6 | 44.4100, 26.0060 (building) | Add | High |
| Level Up Vitan | Bd. Râmnicu Sărat 41 (Bobocica) | 44.4091, 26.1402 (a fast-food at that number, so the mall is nearby) | Add; pin on the mall | Medium |
| Infinity Gym Militari Gorjului | listed on infinitygym.ro, street not read | none | Unsure; read the page | Medium |

### 6g. Well-known names looked up

Gold's Gym, Pure Fitness, Fitness One, Smart Gym: no București club found by search (only US Gold's Gym pages).
Unsure, nothing proposed.

## Counts (whole București review)

| Status | Lines |
|---|---|
| Open, confirmed (chains by club list, independents by own site) | about 120 (chains ~58, independents 14 in 6a) |
| Unsure (kept) | about 45 (6b 9 + 6e 33 + unnamed/other) |
| Not a gym (hide candidates) | 11 |
| Duplicate | 1 |
| Missing from OSM, to add | about 24 (Stay Fit ~19, BeFit 2, World Class 2, Downtown 4, KOM 1, Level Up, 700 Fit ×2, FitMotion, Sema Park…) |
| Rename | 2 (Militari Wellness, Infinity Gym Pantelimon) |

Counts are approximate; chain figures are in sections 1-5b.

## Left to do

- Facebook/Instagram-only gyms (about 30 in 6e) were not read; the bigger Level Up, Downtown (3 addresses), Sas Gym,
  Sky Fitness and Nr1 need a retry from another network or a local look.
- Every "missing" pin needs an exact placement before step 0b.

## Questions for the developer

1. Bucharest is ~5 times Timișoara. Do the independents one by one with web search (slow, mostly "unsure"), or only
   fix the chains first (Stay Fit's 19 missing clubs alone would help most users) and leave the independents?
2. The missing clubs need exact pins before the override layer or OSM can take them (section "Getting an exact pin" of
   the Timișoara review). Do you want to do the OSM edits for Stay Fit yourself (`docs/OSM_EDITING_GUIDE.md`), or give
   me the 150 m check as the rule and I place them with the best geocode?
