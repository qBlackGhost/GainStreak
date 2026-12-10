# Gym review: Oradea (0.28 section 0c, full pass)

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

## Oradea (box 47.02,21.87 – 47.11,22.00): 18 gyms in OSM

**FIT4U was sold:** Mozaik Investments (Urban Fitness) signed in September 2026 to buy Fit4U, five Oradea clubs ([financialintelligence.ro](https://financialintelligence.ro/mozaik-investments-achizitioneaza-fit4u-cea-mai-mare-retea-de-fitness-din-oradea/)). [urbanfitness.ro](https://urbanfitness.ro/cluburi) already lists five Oradea clubs under its own name, marked "opening Q4 2026".

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n2427120184 | NRGym | Unsure | nrgym.ro now shows an unrelated e-mail marketing page, so the domain was given up: it may be closed. | Keep; local check | Low |
| n4949185321 | Fit4U | Unsure | Probably FIT4U Transilvaniei (Str. Transilvaniei 15-19, [fitnet.ro](https://fitnet.ro/club-fitness-fit4u-transilvaniei-oradea), undated). Urban's list has no Transilvaniei club, but one at Str. Aluminei 45, ~700 m away. | Keep; check whether it moved to Aluminei | Low |
| n9919354709 | Get Fit | Unsure | Nothing usable found by web search. | Keep | Low |
| n14082229828 | Oxygen Gym Functional & Pilates | Unsure | Nothing usable found by web search. | Keep | Low |
| n14082229829 | BODY Time | Unsure | Nothing usable found by web search. | Keep | Low |
| n14082229830 | Evolution Fitness | Unsure | Nothing usable found by web search. | Keep | Low |
| n14082229831 | Fitfinity Gym Endorfine | Unsure | Nothing usable found by web search. | Keep | Low |
| n14082229832 | FIT4U Independenței | Open | FIT4U Independenței; Urban lists Piața Independenței 7-9: [urbanfitness.ro](https://urbanfitness.ro/cluburi) | **Rename** to "Urban Fitness" once rebranded | Medium |
| n14082229833 | Gym Mar Strong | Unsure | Nothing usable found by web search. | Keep | Low |
| n14082229834 | FIT4U Crișul | Open | FIT4U Crișul = Urban Crișul Shopping Center, Str. Republicii 30 (16 m): [urbanfitness.ro](https://urbanfitness.ro/cluburi) | **Rename** to "Urban Fitness" once rebranded | High |
| n14082229835 | BEFIT Magnolia | Open | BeFit Magnolia, Str. Transilvaniei 18: [befit.ro](https://befit.ro/cluburi-befit/oradea-magnolia) | Keep | High |
| n14255408815 | Balance Fit | Not a gym | Massage, BodyArt, yoga and pilates studio: [balancefit.ro](https://balancefit.ro) | Hide | Medium |
| w189427783 | Oxygen Gym Oncea | Unsure | Nothing usable found by web search. | Keep | Low |
| w191186245 | Oxygen Gym Nufaru | Unsure | Nothing usable found by web search. | Keep | Low |
| w421959010 | Heredeu Gold Gym Three | Unsure | Nothing usable found by web search. | Keep | Low |
| w1221599746 | Dynamic Studio | Open | Own site live, trainer-led gym: [dynamicstudio.ro](https://dynamicstudio.ro) | Keep | Medium |
| w1421573450 | Oxygen Gym Grigorescu | Unsure | Nothing usable found by web search. | Keep | Low |
| w1531213943 | Fit Body - Reformer Pilates Studio | Not a gym | A reformer pilates studio by its name. | Hide | Medium |

**Missing from the list** (Pin = OpenStreetMap Nominatim; only "number" or an outline is close to the building, and each still needs the 150 m check)

| Gym | Address | Pin | Pin level | Source | Proposed | Conf. |
|---|---|---|---|---|---|---|
| BeFit Nufărul | Piața Nucetului 12, bl. A3 | 47.03533, 21.95663 | street only | [befit.ro](https://befit.ro/cluburi-befit/oradea-nufarul-befit) | Add; pin needed | High |
| Urban Fitness Eurobusiness (ex-FIT4U Parcul Industrial) | Str. Gen. Gh. Mărdărescu 12A | 47.08378, 21.87757 | street only | [urbanfitness.ro](https://urbanfitness.ro/cluburi) | Add; pin needed | Medium |
| Urban Fitness Primăriei | Str. Primăriei 29 | 47.05682, 21.92294 | street only | [urbanfitness.ro](https://urbanfitness.ro/cluburi) | Check it is open, then add | Low |
| Urban Fitness Aluminei | Str. Aluminei 45 | 47.07241, 21.91436 | number | [urbanfitness.ro](https://urbanfitness.ro/cluburi) | Add unless it is n4949185321 moved | Low |

**Seen but not proposed:** 18GYM has an Oradea page on 18gym.ro but no address on it or in its store locator.

**Counts:** open 4 (of which rename 2), closed 0, moved 0, missing 4 (1 with a usable pin), unsure 12, not a gym or duplicate 2.

**For your decision:**

1. Rename the two FIT4U entries now, or wait until Urban Fitness rebrands them?
2. Add BeFit Nufărul and the Urban/FIT4U clubs (pins needed)?
3. Hide the two studios (n14255408815, w1531213943)?
