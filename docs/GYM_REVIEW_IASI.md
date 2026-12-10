# Gym review: Iași (0.28 section 0c, full pass)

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

## Iași (box 47.09,27.48 – 47.22,27.68): 21 gyms in OSM

| OSM id | OSM name | Status | Found | Proposed | Conf. |
|---|---|---|---|---|---|
| n3873746772 | Metalmorphose Gym | Unsure | Metalmorphose chain (site live, no branch list): [metalmorphose.ro](https://metalmorphose.ro/) | Keep | Medium it is open |
| n4453517789 | Garage Workout | Unsure | Nothing usable found by web search. | Keep | Low |
| n4453522991 | Garage Workout | Duplicate | Same name and same coordinates as n4453517789. | Hide this one | Medium |
| n4646656393 | OXYGEN | Open | Own site, Str. Pantelimon Halipa 10: [oxygensport.ro](https://oxygensport.ro/contact-oxygen-iasi/) | Keep | High |
| n4801776627 | Club Armony | Unsure | Nothing usable found by web search. | Keep | Low |
| n5183252968 | EnerGym Center | Unsure | Nothing usable found by web search. | Keep | Low |
| n5643699423 | Baza Sportiva CFR | Unsure | A sports ground (Baza Sportivă CFR); may have no public gym. | Keep; local check | Low |
| n6744767223 | Vivertine | Duplicate | ~25 m from w836346311 "Vivertine Gym Main": one gym mapped twice. | Hide the node, keep the building | Medium |
| n10540396257 | Amis Gym | Unsure | Only a [Wellhub partner page](https://wellhub.com/ro-ro/search/partners/amis-gym/) (undated). | Keep | Low |
| n10869284975 | Metalmorphose Gym Antibiotice | Unsure | Metalmorphose Antibiotice; [Wellhub page](https://wellhub.com/ro-ro/search/partners/metalmorphose-gym-antibiotice/), Facebook not read. | Keep | Medium it is open |
| n11060648599 | diet is gym | Unsure | Nothing usable found by web search. | Keep | Low |
| n11079103662 | Stay Fit Gym | Open | Stay Fit Palas Campus, Iancu Bacalu 24: [stayfit.ro](https://stayfit.ro/iasi/palas-campus/) | Keep | High |
| n12104703181 | Oana Gold Gym | Unsure | Nothing usable found by web search. | Keep | Low |
| n12778454975 | World Class | Open | World Class Mall Moldova (254 m from the mall's geocode): [worldclass.ro](https://www.worldclass.ro/wp-json/clubs/v1/club) | Keep | High |
| n13746099899 | MTM Adamant | Open | Metalmorphose CUG, Șos. Nicolina 54: [Wellhub](https://wellhub.com/ro-ro/search/partners/metalmorphose-gym-cug/) | Keep | Medium |
| n14169913941 | Stay Fit Gym | Open | This is Stay Fit **Valea Adâncă** (35 m from Str. Principală 7), not Miroslava as the chains pass guessed: [stayfit.ro](https://stayfit.ro/iasi/valea-adanca/) | Keep | High |
| n14391251401 | Motivation Gym | Unsure | Nothing usable found by web search. | Keep | Low |
| w61421721 | Body Line Gym | Open | Body Line Tătărași, Str. Ciurchi 128 per the search summary of [www.bodylinegym.ro](https://www.bodylinegym.ro/preturi-tarife-si-abonamente-fitness-sala/) (the site refused my fetch, 503). | Keep | Medium |
| w208259488 | LaPlaya Gym | Unsure | Nothing usable found by web search. | Keep | Low |
| w215248221 | Body Line Gym Alexandru cel bun | Open | Body Line Alexandru cel Bun, opposite Piața Alexandru (same source). | Keep | Medium |
| w836346311 | Vivertine Gym Main | Open | Vivertine, Str. Anastasie Panu 26: [zilesinopti.ro](https://zilesinopti.ro/?p=81817) (undated) | Keep | Medium |

**Missing from the list** (Pin = OpenStreetMap Nominatim; only "number" or an outline is close to the building, and each still needs the 150 m check)

| Gym | Address | Pin | Pin level | Source | Proposed | Conf. |
|---|---|---|---|---|---|---|
| Stay Fit Păcurari | Str. Luca Arbore 2 | 47.17222, 27.54577 | number | [stayfit.ro](https://stayfit.ro/iasi/pacurari/) | Add | High |
| Stay Fit Palas Mall | Str. Palas 7A, bldg A1 | 47.15568, 27.58587 | number | [stayfit.ro](https://stayfit.ro/iasi/palas-mall/) | Add | High |
| Stay Fit Silk | Calea Chișinăului 22 | 47.14786, 27.60830 | number | [stayfit.ro](https://stayfit.ro/iasi/silk/) | Add | High |
| Stay Fit Iulius Mall | Bd. Tudor Vladimirescu (Iulius Mall) | 47.15529, 27.60574 | mall outline | [stayfit.ro](https://stayfit.ro/iasi/iulius-mall/) | Add | High |
| 18GYM Hala Centrală | Str. Anastasie Panu 46 | 47.16145, 27.59047 | number | [18GYM review](GYM_REVIEW_18GYM.md) | Add | High |
| World Class Iași | Str. Anastasie Panu 31 | 47.15954, 27.58788 | street only | [worldclass.ro](https://www.worldclass.ro/wp-json/clubs/v1/club) | Add; pin on the building | High |
| Stay Fit Miroslava | Str. Constantin Langa 91B, Miroslava | 47.14508, 27.53528 | street only | [stayfit.ro](https://stayfit.ro/iasi/miroslava/) | Add; pin needed | High |
| Stay Fit Tomești | Str. Prof. Petru Olteanu 51, Tomești | 47.13287, 27.68960 | street only | [stayfit.ro](https://stayfit.ro/iasi/tomesti/) | The page announces opening on **10 December** (today): check, then add | Medium |
| Stay Fit Vișan | Str. Sf. Ilie 21, Vișan (Bârnova) | 47.11696, 27.60246 | street only | [stayfit.ro](https://stayfit.ro/iasi/visan/) | Add; pin needed | High |
| Stay Fit Valea Lupului | DN28 nr. 154, Valea Lupului | none | not found | [stayfit.ro](https://stayfit.ro/iasi/valea-lupului/) | Add; pin needed | High |

**Counts:** open 8 (of which rename 0), closed 0, moved 0, missing 10 (5 with a usable pin), unsure 11, not a gym or duplicate 2.

**For your decision:**

1. Add the 5 Iași clubs with a number or mall pin (Stay Fit Păcurari, Palas Mall, Silk, Iulius Mall; 18GYM Hala Centrală)?
2. The 5 others (World Class Panu, Stay Fit Miroslava, Tomești, Vișan, Valea Lupului) need a pin placed by eye.
3. Hide the two duplicates (n4453522991, n6744767223)?
