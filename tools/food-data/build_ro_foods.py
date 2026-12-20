#!/usr/bin/env python3
"""Filter the Open Food Facts CSV dump down to clean Romanian packaged foods.

Usage (run with -I; keep the dump and the output in their own directories):
  python3 -I tools/food-data/build_ro_foods.py <dump.csv.gz> <out-dir>

Writes <out-dir>/ro_foods.csv (the ODbL-licensed extract to publish), <out-dir>/foods_off.tsv (the same rows in
the format the app bundles: src/GymApp.Services/Resources/foods_off.tsv), <out-dir>/ro_foods.db (SQLite) and report.txt. The output is a derivative of Open Food Facts data:
ODbL 1.0, (c) Open Food Facts contributors, https://openfoodfacts.org. See docs/FUTURE_29_FOOD_DATA.md.
Rules: tagged en:romania only; name, kcal, P, C, F present; no negatives; kcal <= 900;
P+C+F <= 100.5 g; kcal within 25% of 4P+4C+9F (or 10 kcal). Alcohol, gum and sweetener
categories only need kcal in a looser band (they carry kcal the 4/4/9 formula misses).
"""
import csv, gzip, html, os, re, sqlite3, sys, collections

csv.field_size_limit(10**9)
LOOSE = re.compile(r'alcohol|beer|wine|spirit|liquor|cider|chewing|gum|sweetener|polyol|candies', re.I)
LIQ = re.compile(r'\d\s*(ml|cl|dl|l|fl\.?\s*oz)\b', re.I)
TAIL = re.compile(r'[\s,;-]+\d+([.,]\d+)?\s?(kg|g|gr|ml|cl|l|buc)\.?$', re.I)
LEAD_CODE = re.compile(r'^\d{5,}\s+')

def fl(x):
    try: return float(x)
    except (TypeError, ValueError): return None

CEDILLA = str.maketrans('şţŞŢ', 'șțȘȚ')  # Romanian standard is comma-below; OFF has both

def clean_name(n):
    n = n.translate(CEDILLA)
    n = re.sub(r'\s+', ' ', html.unescape(n)).strip()
    n = LEAD_CODE.sub('', n)
    for _ in range(2): n = TAIL.sub('', n)
    n = re.sub(r'\s+(kg|KG)$', '', n)
    if n.isupper(): n = n.capitalize()
    elif n[:1].islower(): n = n[:1].upper() + n[1:]
    return n.strip()

def passes(k, P, C, F, cats):
    if None in (k, P, C, F) or min(k, P, C, F) < 0 or k > 900 or P + C + F > 100.5: return False
    calc = 4*P + 4*C + 9*F
    if abs(k - calc) <= max(0.25*max(calc, k), 10): return True
    return bool(LOOSE.search(cats)) and 0.75*calc <= k <= 1.8*calc + 30

def main():
    src, out = sys.argv[1], sys.argv[2]
    os.makedirs(out, exist_ok=True)
    f = gzip.open(src, 'rt', encoding='utf-8', errors='replace', newline='')
    r = csv.reader(f, delimiter='\t', quoting=csv.QUOTE_NONE)
    ix = {n: i for i, n in enumerate(next(r))}
    g = lambda row, c: row[ix[c]] if c in ix and ix[c] < len(row) else ''
    stats = collections.Counter(); best = {}
    for row in r:
        stats['rows'] += 1
        ro = 'en:romania' in g(row, 'countries_tags')
        name0 = g(row, 'product_name')
        if not ro: continue
        stats['ro'] += 1
        code = g(row, 'code')
        if not re.fullmatch(r'\d{8,14}', code): stats['bad_barcode'] += 1; continue
        k, P, C, F = (fl(g(row, c)) for c in ('energy-kcal_100g', 'proteins_100g', 'carbohydrates_100g', 'fat_100g'))
        if k is None:
            kj = fl(g(row, 'energy-kj_100g'))
            if kj is not None: k = kj / 4.184
        name = clean_name(name0)
        if len(name) < 3 or name.isdigit(): stats['bad_name'] += 1; continue
        if not passes(k, P, C, F, g(row, 'categories_en')): stats['fail_sanity'] += 1; continue
        serv = fl(g(row, 'serving_quantity')); serv = serv if serv and serv > 0 else None
        brand = g(row, 'brands').split(',')[0].strip().translate(CEDILLA)
        stext = re.sub(r'\s+', ' ', g(row, 'serving_size')).strip()[:30]
        liquid = 1 if LIQ.search(g(row, 'quantity')) or LIQ.search(stext) else 0
        rec = (name, brand, code, round(k), round(P, 1), round(C, 1), round(F, 1),
               serv, stext, int(fl(g(row, 'last_modified_t')) or 0), liquid)
        key = (re.sub(r'\W+', '', name.lower()), brand.lower())
        old = best.get(key)
        if old is not None:
            stats['duplicate_dropped'] += 1
            if (rec[7] is not None, rec[9]) <= (old[7] is not None, old[9]): continue
        best[key] = rec
    rows = sorted(best.values(), key=lambda x: (x[0].lower(), x[1].lower()))
    stats['kept'] = len(rows)
    cols = ['name', 'brand', 'barcode', 'kcal', 'protein_g', 'carbs_g', 'fat_g', 'serving_g', 'serving_text']
    with open(os.path.join(out, 'ro_foods.csv'), 'w', newline='', encoding='utf-8') as fh:
        w = csv.writer(fh); w.writerow(cols); w.writerows(x[:9] for x in rows)
    # The app's file: tab separated, no quoting (names never hold a tab). A '#' line is a comment.
    with open(os.path.join(out, 'foods_off.tsv'), 'w', encoding='utf-8', newline='\n') as fh:
        fh.write('# Open Food Facts packaged foods sold in Romania, filtered by tools/food-data/build_ro_foods.py.\n'
                 '# (c) Open Food Facts contributors, https://openfoodfacts.org, Open Database License 1.0 (https://opendatacommons.org/licenses/odbl/1-0/).\n'
                 '# Per 100 g (100 ml when liquid=1). Columns: barcode, name, brand, kcal, protein, carbs, fat, serving_g, serving_text, liquid.\n')
        for x in rows:
            fh.write('\t'.join([x[2], x[0].replace('\t', ' '), x[1].replace('\t', ' '), str(x[3]), f'{x[4]:g}', f'{x[5]:g}', f'{x[6]:g}',
                                '' if x[7] is None else f'{x[7]:g}', x[8].replace('\t', ' '), str(x[10])]) + '\n')
    dbp = os.path.join(out, 'ro_foods.db')
    if os.path.exists(dbp): os.remove(dbp)
    db = sqlite3.connect(dbp)
    db.execute('create table food(id integer primary key, name text, brand text, barcode text, kcal integer, protein_g real, carbs_g real, fat_g real, serving_g real, serving_text text)')
    db.executemany('insert into food values(null,?,?,?,?,?,?,?,?,?)', [x[:9] for x in rows])
    db.execute('create index ix_name on food(name collate nocase)'); db.execute('create index ix_barcode on food(barcode)')
    db.commit(); db.execute('vacuum'); db.close()
    rep = '\n'.join(f'{k}: {v}' for k, v in stats.items()) + f"\ncsv bytes: {os.path.getsize(os.path.join(out,'ro_foods.csv'))}\ndb bytes: {os.path.getsize(dbp)}\n"
    open(os.path.join(out, 'report.txt'), 'w').write(rep); print(rep)

if __name__ == '__main__': main()
