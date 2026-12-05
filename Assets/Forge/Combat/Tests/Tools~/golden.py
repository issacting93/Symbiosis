#!/usr/bin/env python3
# Forge.Combat tests: the golden timelines. Runs the web page's own pattern code headless and records what it does.
#
#   cd <repo> && python3 -m http.server 8791 &          (the interactions_library repo; any free port, set BASE below)
#   python3 golden.py                                    (needs playwright and /usr/bin/google-chrome; writes /tmp/combat/web/combat-golden.json)
#   python3 compact.py ../Fixtures/combat-golden.json    (the fixture: state changes, hit ticks, the creature every fifth tick)
#
# In the page: Math.random is fixed at 0.5; EcologyMaw.view is replaced so the Maw the patterns read is a scripted walker ('eight': the
# page's own Auto figure of eight at 51 px/s; 'still'; 'line'); requestAnimationFrame is stopped; then tick(1/60) is called `ticks` times.
# The Maw's real body still walks about underneath, unread. Tests/CombatFixtures.cs Walker is the same three walkers.
import asyncio, sys, json
from playwright.async_api import async_playwright
BASE='http://127.0.0.1:8791/games/the-maw/combat/index.html'
IDS=['charge','rage','slam','spit','pack','blink','sweep','adds','dead','gaze','bait','alarm','thief']
RUN = """
([id, scen, ticks, pace, size, move]) => {
  window.requestAnimationFrame = () => 1;
  const C = sim.bounds.w / 2, L = P.len, dt = 1 / 60;
  Math.random = () => 0.5;
  let sx = C, sy = C, hx = 1, hy = 0, autoT = 0, tsec = 0;
  if (scen === 'still') { sx = C + 30 * u0; }
  if (scen === 'line') { sx = C - 100 * u0; }
  EcologyMaw.view = () => ({ x: sx, y: sy, len: L, hd: [hx, hy] });
  UI.drive = 'hand'; UI.pace = pace; UI.size = size; UI.move = move; UI.mix = 'off';
  readMaw(); P.px = P.x; P.py = P.y; P.spd = 0; P.walk = 0; P.vx = 1; P.vy = 0;
  const i = PATTERNS.findIndex((p) => p.id === id); start([i]);
  const rows = [], sts = [], says = []; let lastSt = null, lastSay = null, dir = 1;
  const stepPlayer = () => { const v = 51 * u0;
    if (scen === 'eight') { const A = 105 * u0, tx = C + A * Math.sin(autoT), ty = C + A * 0.55 * Math.sin(autoT * 2), d = Math.hypot(tx - sx, ty - sy); if (d < 34 * u0) autoT += dt * 1.6; if (d > 1) { hx = (tx - sx) / d; hy = (ty - sy) / d; sx += hx * v * dt; sy += hy * v * dt; } }
    else if (scen === 'line') { if (sx > C + 100 * u0) dir = -1; if (sx < C - 100 * u0) dir = 1; hx = dir; hy = 0; sx += dir * v * dt; } };
  for (let n = 0; n < ticks; n++) { stepPlayer(); tick(dt); tsec += dt;
    const a = act[0], q = a.B, st = String(q.st || '');
    if (st !== lastSt) { sts.push([n, st]); lastSt = st; }
    if (a.say !== lastSay) { says.push([n, a.say]); lastSay = a.say; }
    const r4 = (v) => Math.round(v * 1e4) / 1e4;
    rows.push([r4(sx), r4(sy), r4(q.x), r4(q.y), r4(q.ang), score.hits, a.extra.length]); }
  return { neck: maw.neckLen / walkers.ks, id, scen, pace, size, move, dt, len: L, u0, C, arena: ARENA(), rows, sts, says, hits: score.hits };
}
"""
async def main():
    out = {}
    async with async_playwright() as p:
        b = await p.chromium.launch(executable_path='/usr/bin/google-chrome', headless=True,
            args=['--use-gl=angle','--use-angle=swiftshader','--enable-unsafe-swiftshader','--ignore-gpu-blocklist','--enable-webgl','--no-sandbox'])
        jobs = []
        for id in IDS:
            jobs.append((id,'eight',1500,0.47,1,'own')); jobs.append((id,'still',900,1,1,'own'))
        jobs += [('charge','line',900,0.7,2.5,'predict'),('rage','eight',900,1,1.5,'zigzag'),('slam','eight',900,1,1,'cutoff'),('blink','eight',900,1,1,'burst'),('rage','still',600,1,1,'orbit')]
        for j in jobs:
            ctx = await b.new_context(viewport={'width':800,'height':600})
            pg = await ctx.new_page(); logs=[]
            pg.on('pageerror', lambda e: logs.append('ERR '+str(e)))
            await pg.route('**/fonts.googleapis.com/**', lambda r: r.abort())
            await pg.goto(BASE, wait_until='load')
            await pg.wait_for_function('window.__arena', timeout=60000)
            try:
                r = await pg.evaluate(RUN, list(j))
                key = '%s-%s-%s-%s-%s' % (j[0], j[1], j[3], j[4], j[5]); out[key] = r
                print(key, 'hits', r['hits'], r['sts'][:8], logs[-2:], flush=True)
            except Exception as e:
                print('FAIL', j, e, logs[-3:], flush=True)
            await ctx.close()
        await b.close()
    json.dump(out, open('/tmp/combat/web/combat-golden.json','w'), separators=(',',':'))
asyncio.run(main())
