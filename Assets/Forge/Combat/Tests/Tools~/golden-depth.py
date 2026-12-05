#!/usr/bin/env python3
# Forge.Combat tests: the golden timelines of the four patterns whose body is laid out in depth (Under the Floor, False Plant,
# Hanging Drop, Cloak Stalk). golden.py's recording, and more: the tank's depth and clock, the tower, every plant the pattern
# stood, and every fifth tick the head and tail of the body with their depths (the page's q.pts), whether it is hidden, and what
# the tick drew: how many line segments in each colour and how far above the floor they stand in all (the page's LIFT and seg3).
#
#   cd <repo> && python3 -m http.server 8797 &          (the interactions_library repo; any free port: pass it as the first argument)
#   python3 golden-depth.py [port] [out.json]            (needs playwright and /usr/bin/google-chrome; writes the fixture itself)
#
# In the page, as golden.py: Math.random is fixed at 0.5; EcologyMaw.view is replaced by a scripted walker; requestAnimationFrame is
# stopped; then tick(1/60) is called `ticks` times.
import asyncio, sys, json
from playwright.async_api import async_playwright
PORT = sys.argv[1] if len(sys.argv) > 1 else '8797'
OUT = sys.argv[2] if len(sys.argv) > 2 else '../Fixtures/combat-golden-depth.json'
BASE = 'http://127.0.0.1:%s/games/the-maw/combat/index.html' % PORT
RUN = """
([id, scen, ticks, pace, size, move]) => {
  window.requestAnimationFrame = () => 1;
  const C = sim.bounds.w / 2, L = P.len, dt = 1 / 60;
  Math.random = () => 0.5;
  let sx = C, sy = C, hx = 1, hy = 0, autoT = 0;
  if (scen === 'still') { sx = C + 30 * u0; }
  if (scen === 'line') { sx = C - 100 * u0; }
  EcologyMaw.view = () => ({ x: sx, y: sy, len: L, hd: [hx, hy] });
  UI.drive = 'hand'; UI.pace = pace; UI.size = size; UI.move = move; UI.mix = 'off';
  readMaw(); P.px = P.x; P.py = P.y; P.spd = 0; P.walk = 0; P.vx = 1; P.vy = 0;
  const t0 = sim.time;
  const i = PATTERNS.findIndex((p) => p.id === id); start([i]);
  const r3 = (v) => Math.round(v * 1e3) / 1e3, r4 = (v) => Math.round(v * 1e4) / 1e4;
  const q0 = act[0].B, bodyLen = EcologySim.bodyLen(sim, q0.f);
  const plants = flora ? flora.plants.map((p) => [r4(p.x), r4(p.y), r4(p.scale * p.def.eco.height * S.size), p.def.key]) : null;
  const ptsOf = (q) => q.pts ? [r3(q.pts[0]), r3(q.pts[1]), r4(q.pts[2]), r3(q.pts[57]), r3(q.pts[58]), r4(q.pts[59])] : null;
  const pts0 = ptsOf(q0);
  // what a tick drew: segments by colour, and the sum of every end's height above the floor
  const drew = () => { const n = { ink: 0, amb: 0, red: 0, ambf: 0, redf: 0 }, h = { ink: 0, amb: 0, red: 0, ambf: 0, redf: 0 };
    const eat = (out, names) => { if (!out) return; for (const b of out.batches) { const c = b.color, k = c[0] > 0.99 ? names[2] : c[0] > 0.9 ? names[1] : names[0]; n[k] += b.count / 2;
      for (let v = b.start; v < b.start + b.count; v++) h[k] += floorZ(out.data[v * 4], out.data[v * 4 + 1]) - out.data[v * 4 + 2]; } };
    eat(lastMarks, ['ink', 'amb', 'red']); eat(lastFill, ['ink', 'ambf', 'redf']);
    return [n.ink - 35, n.amb, n.red, n.ambf, n.redf, r3(h.ink), r3(h.amb), r3(h.red)]; };   // less the 35 dashes of the ring round the Maw
  const rows = [], sts = []; let lastSt = null, dir = 1, t1 = null;
  const stepPlayer = () => { const v = 51 * u0;
    if (scen === 'eight') { const A = 105 * u0, tx = C + A * Math.sin(autoT), ty = C + A * 0.55 * Math.sin(autoT * 2), d = Math.hypot(tx - sx, ty - sy); if (d < 34 * u0) autoT += dt * 1.6; if (d > 1) { hx = (tx - sx) / d; hy = (ty - sy) / d; sx += hx * v * dt; sy += hy * v * dt; } }
    else if (scen === 'line') { if (sx > C + 100 * u0) dir = -1; if (sx < C - 100 * u0) dir = 1; hx = dir; hy = 0; sx += dir * v * dt; } };
  for (let n = 0; n < ticks; n++) { stepPlayer(); tick(dt); if (t1 === null) t1 = sim.time;
    const a = act[0], q = a.B, st = String(q.st || '');
    if (st !== lastSt) { sts.push([n, st]); lastSt = st; }
    rows.push([r4(sx), r4(sy), r4(q.x), r4(q.y), score.hits, n % 5 === 0 ? ptsOf(q) : 0, q.f.hidden ? 1 : 0, n % 5 === 0 ? drew() : 0]); }
  return { id, scen, pace, size, move, dt, len: L, u0, C, arena: ARENA(), td: TD(), t0, t1, bodyLen, twr: [TWR.x, TWR.y, TWR.r, TWR.zTop], floor: FLOOR, plants, pts0, rows, sts, hits: score.hits };
}
"""
JOBS = []
for id in ['under', 'plant', 'drop', 'cloak']:
    JOBS.append((id, 'eight', 1500, 0.47, 1, 'own')); JOBS.append((id, 'still', 900, 1, 1, 'own'))
JOBS += [('under', 'line', 900, 0.7, 1.5, 'own'), ('under', 'eight', 900, 1, 1, 'zigzag'), ('plant', 'eight', 1200, 1, 1.5, 'own'), ('drop', 'eight', 1200, 0.7, 2.5, 'own'), ('drop', 'line', 900, 1, 1, 'own'), ('cloak', 'line', 1200, 1, 1, 'own'), ('cloak', 'eight', 900, 0.7, 1.5, 'own')]
async def main():
    out = {'about': 'games/the-maw/combat/index.html run headless (Chrome, playwright): tick(1/60) with the Maw replaced by a scripted walker and Math.random fixed at 0.5. See Tools~/golden-depth.py.', 'runs': []}
    async with async_playwright() as p:
        b = await p.chromium.launch(executable_path='/usr/bin/google-chrome', headless=True,
            args=['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist', '--enable-webgl', '--no-sandbox'])
        for j in JOBS:
            ctx = await b.new_context(viewport={'width': 800, 'height': 600})
            pg = await ctx.new_page(); logs = []
            pg.on('pageerror', lambda e: logs.append('ERR ' + str(e)))
            await pg.route('**/fonts.googleapis.com/**', lambda r: r.abort())
            await pg.goto(BASE, wait_until='load')
            await pg.wait_for_function('window.__arena', timeout=60000)
            try:
                r = await pg.evaluate(RUN, list(j))
            except Exception as e:
                print('FAIL', j, e, logs[-3:], flush=True); await ctx.close(); continue
            rows = r['rows']; hits = []; last = 0
            for n, row in enumerate(rows):
                if row[4] != last: hits.append(n); last = row[4]
            print(j, 'hits', hits, r['sts'][:10], 'plants', len(r['plants'] or []), logs[-2:], flush=True)
            out['runs'].append({'id': r['id'], 'scen': r['scen'], 'pace': r['pace'], 'size': r['size'], 'move': r['move'], 'len': r['len'], 'u0': r['u0'], 'c': r['C'], 'arena': r['arena'],
                'td': r['td'], 't0': r['t0'], 't1': r['t1'], 'bodyLen': r['bodyLen'], 'twr': r['twr'], 'floor': r['floor'], 'plants': r['plants'], 'pts0': r['pts0'],
                'ticks': len(rows), 'sts': r['sts'], 'hits': hits, 'every': 5,
                'b': [[round(rows[n][2], 2), round(rows[n][3], 2)] for n in range(0, len(rows), 5)],
                'pts': [rows[n][5] for n in range(0, len(rows), 5)],
                'hidden': [rows[n][6] for n in range(0, len(rows), 5)],
                'drew': [rows[n][7] for n in range(0, len(rows), 5)]})
            await ctx.close()
        await b.close()
    json.dump(out, open(OUT, 'w'), separators=(',', ':'))
asyncio.run(main())
