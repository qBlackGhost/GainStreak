# Food data feasibility: Open Food Facts (OFF) for a Romanian food database

Research only, 19 December 2026. No app code touched. Scripts and data live outside the repo (see the end).

## 1. Licence and terms

Sources read on 19 Dec 2026: <https://world.openfoodfacts.org/data> (conditions for reuse),
<https://world.openfoodfacts.org/terms-of-use> (re-use section), <https://world.openfoodfacts.org/legal>,
the ODbL 1.0 text at <https://opendatacommons.org/licenses/odbl/1-0/>.
The OFF wiki attribution page sat behind a bot challenge and could not be read; the DbCL text was not read.

| Part | Licence | Source |
|---|---|---|
| The database as a whole | ODbL 1.0 | /data, /legal |
| Individual contents (the facts) | DbCL 1.0 | /data, /legal |
| Product images | CC BY-SA | /data, /legal |

Quotes from OFF:
- "The Open Food Facts database is available under the Open Database License (ODbL). The individual contents of the database are available under the Database Contents License (DbCL). Products images are available under the Creative Commons Attribution ShareAlike licence (CC-BY-SA)." (/data)
- "The licences are free licences that authorize the use and reproduction of the content for all purposes, including commercial use, under certain conditions, especially the attribution and the sharing under the same condition of derivative works." (/terms-of-use)
- "...have to mention the licence and to attribute the authorship to Open Food Facts with a link to https://openfoodfacts.org ... Such attribution is also necessary for derivative works." (/terms-of-use)
- Simplified summary: "Attribute ... (e.g. "Contains data from Open Food Facts, available under the Open Database License")" and "Share-Alike: If you publicly use any adapted version of this database, or works produced from an adapted database, you must also offer that adapted database under the ODbL and share your modifications back." (/data)
- Technical checklist on /data: use bulk exports, not the API, for offline use; "Prominent UI attribution ... with clickable links back to Open Food Facts and the ODbL license ... in the 'About' or 'Settings' sections"; "if your app allows users to add new products, update nutrition/ingredients, or submit photos, please send those contributions back to Open Food Facts". The last one is stated as "in the spirit of" share-alike, so it is a request, not clearly a licence term.
- Disclaimer: data is "as-is", "must not be used for medical purposes" (/terms-of-use). Worth a line in About for a nutrition app.

Quotes from the ODbL text:
- 4.4 b: "Extraction or Re-utilisation of the whole or a Substantial part of the Contents into a new database is a Derivative Database and must comply with Section 4.4."
- 4.4 a: "Any Derivative Database that You Publicly Use must be only under the terms of: i. This License; ..."
- 4.6: if you publicly use a Derivative Database "You must also offer to recipients ... a copy in a machine readable form of: a. The entire Derivative Database; or b. A file containing all of the alterations made..." (free of charge if distributed over the internet).
- 4.5 a: "You are not required to license Collective Databases under this License if You incorporate this Database or a Derivative Database in the collection, but this License still applies to this Database or a Derivative Database as a part of the Collective Database".
- 4.5 b: "Using this Database ... to create a Produced Work does not create a Derivative Database".
- 4.2 (notice): include the licence copy or its URI "with the Database or Derivative Database, including both in the Database ... and in any relevant documentation", and keep notices intact.
- 4.7: no technological measures that restrict the licence terms (no DRM or encryption of the extract unless an unrestricted copy is also offered).

### OFF wiki "Reuse" page (text pasted by the user, last edited 21 Nov 2026)
Page: <https://wiki.openfoodfacts.org/Reuse> (the user did not give the exact URL). It covers how to get and process the data, not attribution wording. Relevant points:
- It says the data is "released as Open Data ... under the Open Database License (ODBL)" and tells re-users to read the ODbL rights and duties and the terms of use.
- Bulk data: "you must not use the API to download the whole database. Use it only if you are serving users scanning products (or searching them)." The daily CSV, JSONL, Parquet and MongoDB exports are the way for a full extract, which is what we did.
- API: it can "WRITE data about missing products, fulfilling your legal obligation towards the OdBL licence." OFF therefore reads writing missing products back as part of ODbL compliance for an app that uses the API. Plan for it if the app looks up barcodes live or lets users scan new products.
- Also notes: advanced search exports up to 10,000 rows; the CSV is tab-separated; a Parquet copy sits on Hugging Face (<https://huggingface.co/datasets/openfoodfacts/product-database>), which also carries per-language names (the CSV does not).
- The page says nothing about bundling an extract in an app or about attribution wording, so the open questions above stand.

### What bundling a filtered extract in a closed-source app means (my reading, not legal advice)
1. A filtered extract shipped inside the app is a "Derivative Database" (4.4 b) and shipping it to users is public use. So **the extract itself must be offered under ODbL**, machine readable, free of charge: in practice a public download of the SQLite or CSV plus the filter script (4.6 b allows "the method of making the alterations").
2. The share-alike does not by itself reach the app's source code. The app only uses the database; 4.5 a and 4.5 b are the relevant carve-outs. **Open question for OFF or a lawyer**: whether an app that bundles the extract and reads it directly counts as a "collective" arrangement (code stays closed) or whether OFF sees the bundle as one derivative work. Plain ODbL practice says the code stays closed if the DB file is a separate, openly published file.
3. **Merging user-added foods or our hand-curated generics into the same file** makes them part of the Derivative Database, so they fall under share-alike too if that file ships. Cleaner: keep the OFF extract as its own table or file, and keep curated generics (our own data, taken from other sources) separate. Foods users add stay on the phone and are not "publicly used" unless uploaded.
4. Attribution: link to openfoodfacts.org and the ODbL, in About, and ideally next to a food that came from OFF.
5. Images: CC BY-SA. Do not bundle them. No images in the extract.
6. Premium: no field-of-use restriction in ODbL or the OFF terms; "all uses, including commercial". A paid tier does not change the conditions. It only matters if a paid feature were the database itself, and even then ODbL allows charging for the app, not for exclusive rights to the data.
7. **Ask OFF (reuse@openfoodfacts.org, named on /data) or a lawyer**: points 2 and 3, whether a link to a published extract file satisfies 4.6, and whether sending user-created products back is expected for an app that scans labels. The terms are governed by French law and the French text prevails over the English translation.

## 2. Obtaining the data

| Item | Value |
|---|---|
| File | `en.openfoodfacts.org.products.csv.gz` (official nightly CSV, tab-separated) |
| URL | `https://static.openfoodfacts.org/data/en.openfoodfacts.org.products.csv.gz` (redirects to an S3 bucket) |
| Server date | Last-Modified Sat 19 Dec 2026 10:15:53 GMT, downloaded 19 Dec 2026 about 12:24 UTC |
| Size | 1,574,731,976 bytes (1.47 GiB), `gzip -t` OK |
| Rows | 4,973,947 products worldwide |
| Where | `/tmp/off-data/` (own empty directory, outside the repo, untouched) |

One single download of the official dump, no API calls. Parsing took 76 s on this Mac.
Limitation: the CSV has no per-language name column or language code, so name language below is a heuristic (see 3).

## 3. Romania subset

Filter: `countries_tags` contains `en:romania`. Rules for "passes": name present, kcal/P/C/F all present, none negative, kcal at most 900, P+C+F at most 100.5 g, and kcal within 25% of 4P+4C+9F (or within 10 kcal, so water and zero drinks do not fail on rounding).

| Measure | Count | % of RO |
|---|---:|---:|
| Products tagged Romania | **53,204** | 100% |
| of which only Romania (no other country) | 49,211 | 92.5% |
| Have a name | 46,087 | 86.6% |
| Have kcal | 14,324 | 26.9% |
| Have protein / carbs / fat | 14,494 / 14,414 / 14,509 | about 27% |
| kcal missing but kJ present (could derive) | 285 | 0.5% |
| Have all four macros | 13,970 | 26.3% |
| Name + all four macros | 13,319 | 25.0% |
| **Pass the sanity check** | **12,994** | **24.4%** |
| Complete but fail | 325 | |
| Have a barcode (8 to 14 digits) | 53,141 | 99.9% |
| Have serving size text / numeric serving grams | 7,545 / 7,310 | 14.2% / 13.7% |
| Passing, with serving size / grams | 6,833 / 6,685 | 52.6% / 51.4% of passing |
| Passing, with a brand | 12,215 | 94% |
| Duplicate barcodes | 0 | |
| Passing, duplicate name + brand (extra rows) | 512 | 12,482 unique pairs |

Why the 325 fail: kcal mismatch over 25%: 286; P+C+F over 100 g: 27; kcal over 900: 12; negatives: 0.

Name language (heuristic: Romanian diacritics, or more Romanian than English common words; "unk" = one-word or brand names that fit neither):

| | all RO (46k named) | passing (12,994) |
|---|---:|---:|
| Romanian with diacritics | 5,111 | 2,065 |
| Probably Romanian (words) | 13,519 | 2,658 |
| Probably English | 1,773 | 1,555 |
| Unknown / other (brands, German, Italian, ...) | 25,684 | 6,716 |
| No name | 7,117 | |

So roughly 36% of passing names read as Romanian, 12% English, and over half cannot be told apart. Many "unknown" ones are product names that are the same in any language ("Cascaval", "Lipie"), so the true Romanian share is higher than the heuristic says, but the list is clearly mixed-language and also holds Romanian foods spelled without diacritics ("Paine Alba").

Sold in Romania via other tags:
- Tagged Romania together with other countries: 3,993 (France 1,634, Bulgaria 1,052, Germany 979, Poland 901, Spain 869, Italy 845). These are already in the 53,204.
- Not tagged Romania, but the name has ș/ț (Romanian-only letters): 1,966, of which **1,239 pass**. These are probably Romanian products with a wrong country tag; adding them lifts passing to about 14.2k. They need a manual look before inclusion.
- Tagged `en:moldova`: 1,893 (not analysed, Romanian-speaking market).
- Cross-border brands (Lidl, Kaufland, Carrefour, Milka, Kinder) sold in Romania are often tagged only for the country of the uploader, so some are missing.

Passing products by brand (top): no brand 779, Carrefour 518, Lidl 268, Auchan 189, Kaufland 168, K-Classic 120, Pilos 101, Olympus 99, Milbona 92, Penny 89. Shop own-brands dominate. 11,841 of 12,994 were modified in the last two years (the data is current). Only 3 names have under 3 characters, 281 are ALL CAPS.

## 4. Quality sample (seed 11)

### 40 random passing products
Verdict by eye: **clean enough**. Numbers are plausible. Weaknesses are names, not macros.

```
code          | name                                           | brand           | kcal | P/C/F
7622202398384 | 7 days double van cirese                       | Mondelez        | 439 | 5.4/45/26
5941232410548 | Eco Millet - Mei Ecologic                      | Driedfruits     | 373 | 11/78.2/4.2
5000159610674 | bounty trio                                    | Mars&CO         | 487 | 3.8/59/26
5902431270753 | Red Cherry Pepper Filled With Cream Cheese     | Grikios         | 198 | 3.2/10.9/15
4008432043691 | Cascaval                                       | Kaufland        | 370 | 28.2/0.1/28.5
4337256770996 | American Style Cookies                         |                 | 502 | 7/58/26
5941356512296 | Diana sunca presata praga                      | Diana           | 104 | 17/2.6/2.8
9555487800250 | 12000052 Mixed Berries Yogurt                  | Farm Fresh      | 59.6| 2.2/10/1.2
5941868300404 | Lipie                                          | Zaman           | 290 | 12.65/58.26/0.34
5942204007520 | PEPSI ZERO ZAHAR TWIST CU GUST DE LAMAIE       | PEPSI           | 0.6 | 0/0/0
5391521697288 | Multigrain wraps                               | Bfree           | 193 | 4.1/28/2.9
20486570      | Cottage Cheese                                 | Milbona         | 70  | 12/4.3/0.5
5949065032005 | Super Smoothie Berry Energuse                  | innocent        | 53  | 1.5/11/0
2919256000864 | MA CARTOFI PRAJITI KG                          | Mega Image      | 236 | 3.74/29/11.02
4056489204046 | Muesli Bar Chocolate                           | Crownfield      | 436 | 7.5/64.8/15.1
5941486000434 | Tomi Ketchup Dulce                             | Tomi            | 88  | 1/21/0
0036595328366 | tortilla wraps classic                         | Snack Day (Lidl)| 310 | 9.9/52/6.5
5941209020695 | Casa Buna smantana 20% 370G                    | Danone          | 201 | 2.7/2.5/20
4049728003456 | Branza fagaras 5,8% grasime                    | Kaufland        | 117 | 13/3.6/5.6
9006900014872 | Pfaner l'anneele mon lime                      | Pfanner         | 50  | 0.5/12/0.5
4063367178528 | Eiscreme waffel                                | Kaufland        | 205 | 3.1/21/12
2023235104686 | Paine Alba Carrefour                           | Carrefour       | 191 | 6.76/38.3/0.77
5949084030402 | Oua De Prepelita                               | Auchan          | 158 | 11/2/12
5941265023449 | Obrajori Sunca de porc                         | CrisTim         | 107.86 | 22.04/0.65/1.9
4335619098138 | p                                              | Lidl            | 216 | 1.4/30/10
5941444001954 | Lapte 3,5% Grasime                             | Pilos           | 62  | 3/4.5/3.5
80761761      | Kinder Bueno White 39g                         | Kinder Bueno    | 571 | 8.5/53/35.9
8004030383555 | Tonno all'Olio di Oliva                        | Rio Mare        | 403 | 17/0/37
5941850537641 | Humus naut tahini                              | (none)          | 265 | 7.5/21.5/15.2
```
(27 of the 40 shown; the full 40 and 20 are in `/tmp/off-out/stats.txt`. Diacritics are present in the data; some are stripped here for width.)

Observations: mix of Romanian, English, German, Italian names; packaging text leaks into names ("370G", "39g", "KG", an item code "12000052"); odd values such as 107.393 kcal or 0.606 kcal (computed values from a label in kJ) need rounding; a few junk names ("p"); typos ("Pfaner l'anneele"). Macros of real supermarket products look right.

### 20 random failing products
Verdict: **the check catches real errors**; almost all 20 are genuinely wrong or incomplete.

| name | brand | kcal | P/C/F | problem |
|---|---|---:|---|---|
| hazelnuts cream | Datella | 586 | 12.5/23.4/0.00005 | fat typo |
| Telemea de vaca | Hochland | 139.5 | 15/0.7/24 | kcal vs fat |
| Protein R | Redis Nutritie | 503 | 26/43/249 | fat 249 g |
| Apa minerala naturala necarbogazoasa | Velingrad | 0 | 40.8/3.27/42.87 | mineral content put in macros |
| Solevita Multi Fruct | | 2000 | 0.5/0/0.5 | kJ in kcal field |
| Seminte de in | Natura Plus | 2580 | 18.3/1.6/42.2 | kJ in kcal field |
| Apa minerala carbogazificata | Bilbor | 784 | 0/196/0 | wrong unit |
| Robusta Moulu | Carrefour | 0 | 14.4/40.2/15.4 | kcal 0 |
| Birra Moretti | Sale di Mare | 42 | 0/3.8/0 | beer: alcohol kcal not in 4/4/9 (false fail) |
| Orbit bubblemint | Wrigley's | 149 | 0/62/0 | polyols (false fail) |
| Pufuletii Duffy | | 507 | 3.9/10/26.4 | wrong carbs |
| Greek Style Yogurt Coconut | Milbona | 107 | 3/16.2/9.2 | kcal too low for the fat |
| OREZ CU PUI, Red Kidney Beans, Fuzetea, Wet Mango, paine fara gluten, Cătină, Milete | | | | mismatch of 25% to 40%, some false fails (fibre, polyols, alcohol) |

A few false fails exist (alcohol, polyols, fibre, sweeteners), maybe 10 to 15% of the 325. Losing them is harmless.

### Generics check (Romania-tagged products only)
The most important finding: OFF holds **packaged products**, not foods. Plain foods exist as scattered brand entries, often with missing macros.

| Food | Matches / passing | Best entry | Verdict |
|---|---|---|---|
| banană | 73 / 49 | "Banane" (brand "buah") 346 kcal, 4.1/75/0.7. That is **dried** banana, not fresh (about 89 kcal). Other "Banane" rows have no macros | Found, **wrong** |
| piept de pui | 830 / 126 | "Piept De Pui" Cocorico 103 kcal, 23.3/0.2/0.9 (right for raw). Many "piept pui" rows with no macros | Found, one good row |
| ouă | 171 / 70 | "Oua" Familia Toneli 135 kcal, 12.6/1.6/8.7 | Found, fine |
| orez | 243 / 200 | "Orez" Kaufland 342 kcal, 7/76/0.9 (raw white rice) | Found, fine |
| pâine | 346 / 289 | "Pâine" Dencopan 220, 8.2/50.6/1.1; "Paine Alba" Carrefour 191 | Found, but each loaf differs a lot |
| lapte | 762 / 468 | "Lapte" Lidl 62 kcal, 3/4.5/3.5; Pilos 3.5% 62 | Found, fine |
| iaurt | 473 / 294 | "Iaurt" Danone 67 to 76 kcal; one no-brand "Iaurt" 59 kcal with 8.3 g protein looks odd | Found, many brands |
| mere | 239 / 151 | only apple pie, vinegar, "mere piata Lidl" with no macros | **Not found** as a plain food |
| cartofi | 136 / 112 | only "Cartofi Pai" (fries) 76 kcal (frozen/raw-cut), Cartofi Bio no macros | **Not found** (raw potato) |
| ovăz | 130 / 108 | "Ovaz" Tastesylvania 408 (odd), Oats Sanovita 372 | Found, one weak |
| brânză telemea | 548 / 68 | "Telemea" IBANESTI 198, 16/0.8/14.5; Nature's Promise 230. Most telemea rows have no macros | Found, 2 usable |
| mămăligă | 31 / 17 | "Malai" Boromir 352 / Titan 347 (cornmeal). **No cooked mamaliga** | Not found cooked |
| sarmale | 12 / 7 | "Sarmale cu legume" Chef Select 94, 2.9/11/3.8; "Sarmale cu ciuperci" Mega Apetit 71 | Found, 2 ready-made |

Summary: 9 of 13 have a usable row, but not one is a clean generic: names such as "Banane" mean different things, and fresh fruit, vegetables, raw meat, cooked dishes (mamaliga, sarmale, ciorba) are mostly missing.

## 5. Size and speed

Built a real SQLite file from the passing rows (name, brand, barcode, kcal rounded, P, C, F rounded to 0.1, serving grams, serving text, plus a NOCASE index on name). Ranking for a "most plausible" cut: Romanian-looking name, has serving, has brand, scan count, completeness.

| Version | Rows | SQLite | JSON | JSON gzipped |
|---|---:|---:|---:|---:|
| Most plausible 10k | 10,000 | 1.16 MB | 0.76 MB | 0.31 MB |
| "20k" | **only 12,994 pass**, so same as all | 1.45 MB | 0.98 MB | 0.39 MB |
| All passing | 12,994 | 1.45 MB | 0.98 MB | 0.39 MB |

(Relaxing the filters, for example keeping rows with kcal derived from kJ or a macro missing, would add only a few hundred rows.) An FTS5 table for word search could double the SQLite size, about 3 MB. Size is a non-issue either way.

Speed, measured on this Mac with plain SQLite: prefix `LIKE 'bana%'` on the indexed column with `LIMIT 30`: 0.01 ms; "contains" `LIKE '%bana%'` full scan: 0.12 ms for 13k rows. Phones are maybe 5 to 20 times slower, so well under 5 ms even for a full scan. In-memory filtering of a JSON list would be equally fast. No indexing tricks are needed. Barcode lookup is a point query.

## 6. Recommendation

1. **Go, with a smaller promise.** OFF is good for packaged products: about 13k clean Romanian products (24% of the 53k tagged), 99.9% with barcodes, mostly shop brands (Carrefour, Lidl, Auchan, Kaufland, Penny) and current. It is **not** a source of generic foods.
2. Filter rules: tagged `en:romania` only (the ș/ț rows from other tags are mostly Turkish, so they are out); name 3+ characters; kcal, P, C, F present; none negative; kcal at most 900; P+C+F at most 100.5 g; kcal within 25% of 4P+4C+9F (or 10 kcal); drop duplicate name+brand pairs (about 500); round kcal to whole and macros to 0.1; clean names (title case, strip "370G"/"KG" tails); keep serving grams when present (only half have them); keep the barcode as text; no images.
3. Generic-food gap: hand-curate about **300 to 500 foods** (fresh fruit about 40, vegetables about 60, raw meat and fish about 50, eggs, dairy, grains, legumes, oils, nuts, bread types, and about 100 Romanian dishes such as mamaliga, sarmale, ciorba, mici, cozonac). Source them from a licence-clean list of your own, not from OFF, to avoid share-alike on them. Expect the user's own list to beat OFF even for the few generics that exist, because OFF's "Banane" is dried banana.
4. About screen text: "Packaged food data from Open Food Facts (openfoodfacts.org), available under the Open Database License (opendatacommons.org/licenses/odbl/1-0/). Individual contents under the Database Contents License. Nutrition values are indicative only and not for medical use." Both links clickable, and a download link to the published extract plus the filter script (ODbL 4.6). Put the ODbL notice with the data file too (4.2).
5. Risks: (a) share-alike on the bundled extract and how OFF reads "app + bundled data", so ask OFF at reuse@openfoodfacts.org before shipping; (b) keep curated and user foods out of the OFF file; (c) 75% of Romanian OFF products lack macros, so barcode scans of new products will often miss and label scan or manual entry must be a smooth fallback (and contributing the result back to OFF is requested); (d) mixed-language names make prefix search weaker, so add an accent-insensitive search column and aliases; (e) OFF is crowd-sourced: errors that pass the check still exist; consider a visible "from Open Food Facts" label and an edit option; (f) refresh the extract each release from a fresh dump (daily file), with the same script.

## Files
- Dump: `/tmp/off-data/en.openfoodfacts.org.products.csv.gz` (1.57 GB, untouched).
- Scripts (not in git, not in `tools/`): `/tmp/off-scripts/analyze.py` (streams the dump, pulls the Romania rows) and `/tmp/off-scripts/stats.py` (counts, samples, generics, SQLite and JSON sizes). Run with `python3 -I script <dump-or-json> <out>`.
- Outputs: `/tmp/off-out/ro.json`, `/tmp/off-out/stats.txt` (full 40 + 20 samples), `/tmp/off-out/db/*.db`.
- Filter and clean script for the extract: `tools/food-data/build_ro_foods.py` (not in git yet). On the 19 Dec dump it keeps 12,714 rows (CSV 0.92 MB, SQLite 1.7 MB) after name cleanup, de-duplication and the looser band for alcohol, gum and sweeteners. Decision: only products tagged Romania are used. An optional extra set (name has ș/ț, not tagged Romania) was tried and dropped: a 40-row sample showed most were Turkish products. Moldova (barcode prefix 484) was not pursued.

## Bundled in the app (0.29.0, pending OFF's reply)
The cleaned list (12,714 products) is built into the app so search and barcode lookup work offline. **No release or TestFlight/tester build may include it until OFF answers** (mail sent to reuse@openfoodfacts.org, 20 Dec 2026).

How it works: `Resources/foods_off.tsv` (embedded, 0.89 MB) is read by `OffStarterFoods`. Its foods are `FoodSource.OpenFoodFacts` keyed by barcode, so they de-duplicate with online OFF results and are logged and snapshotted like them. Search order: own foods, generic list, bundled OFF, then online OFF.

To refresh the data: run `tools/food-data/build_ro_foods.py` on a new dump and copy `foods_off.tsv` to `src/GymApp.Services/Resources/`.

### If OFF says no: delete exactly this
1. `src/GymApp.Services/OffStarterFoods.cs` and `src/GymApp.Services/Resources/foods_off.tsv`.
2. In `src/GymApp.Services/GymApp.Services.csproj`: the `foods_off.tsv` EmbeddedResource line.
3. In `src/GymApp.Services/FoodService.cs`: in `SearchLocalAsync` the block from `var starter = ...` to `result.AddRange(...)` (restore the shorter generic-only return), in `LookupBarcodeAsync` the `OffStarterFoods.Find` line, and `PrepareSearchAsync` with its call in `AddFoodViewModel.LoadAsync`.
4. `tests/GymApp.Tests/OffStarterFoodsTests.cs`.
5. `CHANGELOG.md`: the "About 12,700 packaged foods" line.
6. Optional: the credit line `FoodCredit` in `ProfileViewModel.cs` can stay (online OFF results still need it); the TSV output block in `tools/food-data/build_ro_foods.py` can go. Foods users already logged from the list stay in their own table as normal OFF-sourced copies (they are the user's data); there is no migration.
Quick off switch without deleting: `OffStarterFoods.Enabled = false`.
