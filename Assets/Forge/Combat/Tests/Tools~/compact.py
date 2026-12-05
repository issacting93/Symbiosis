# Forge.Combat tests: golden.py's raw recording (/tmp/combat/web/combat-golden.json) cut down to the fixture. See golden.py.
import json, sys
d = json.load(open('/tmp/combat/web/combat-golden.json'))
out = {'about': 'games/the-maw/combat/index.html run headless (Chrome, playwright): tick(1/60) with the Maw replaced by a scripted walker and Math.random fixed at 0.5. See Tools~/golden.py.', 'runs': []}
for k, r in d.items():
    rows = r['rows']; hits = []; last = 0
    for n, row in enumerate(rows):
        if row[5] != last: hits.append(n); last = row[5]
    out['runs'].append({'id': r['id'], 'scen': r['scen'], 'pace': r['pace'], 'size': r['size'], 'move': r['move'], 'len': r['len'], 'u0': r['u0'], 'c': r['C'], 'arena': r['arena'], 'neck': r['neck'],
        'ticks': len(rows), 'sts': r['sts'], 'hits': hits, 'every': 5,
        'b': [[round(rows[n][2], 2), round(rows[n][3], 2)] for n in range(0, len(rows), 5)],
        'extra': [rows[n][6] for n in range(0, len(rows), 5)],
        'p': [[round(rows[n][0], 2), round(rows[n][1], 2)] for n in range(0, len(rows), 50)]})
json.dump(out, open(sys.argv[1], 'w'), separators=(',', ':'))
