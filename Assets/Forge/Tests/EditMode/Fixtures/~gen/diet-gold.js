// Golden fixtures for the Unity port's diet layer (Assets/Forge/Sim/Diet): the web's own ecology-sim.js and ecology-diet.js run in Node
// from a seed (EcoCore.reseed), with the Rust engine on (eco-engine.js), and what the diet holds dumped on the way.
//   node diet-gold.js <interactions_library> <out dir>      -> diet-arena.json, diet-mixed220.json, diet-rules.json
// Creatures are named by uid: the order they were made in (1, 2, ...), which is the id the C# World gives them.
'use strict';
const fs = require('fs'), vm = require('vm');
const root = process.argv[2].replace(/\/?$/, '/'), outDir = process.argv[3].replace(/\/?$/, '/');
const ARENA = { hunter: 5, rogue: 3, dragon: 3, eel: 2, angler: 2, pincer: 6, jelly: 3, siphon: 2, koi: 16, swift: 8, puffer: 6, moth: 5, leech: 4, serpent: 6, wisp: 10, worm: 3, 'chain-colony': 2, 'carapace-strider': 4, 'plated-scavenger': 3, 'strike-lance': 4, 'frond-serpent': 3 };
// a number that is neither whole nor small is written as its 64 bits in hex ("#3ff8..."), as the tank's own fixtures do, so no parser's rounding stands between the web and the test
const F64 = new Float64Array(1), U64 = new BigUint64Array(F64.buffer);
const num = (v) => { if (v === undefined || v === null) return null; if (typeof v === 'boolean') return v ? 1 : 0; if (v !== v) return 'nan'; if (v === Infinity) return 'inf'; if (v === -Infinity) return '-inf';
  if (Number.isInteger(v) && Math.abs(v) < 2 ** 31) return Object.is(v, -0) ? '#8000000000000000' : v; F64[0] = v; return '#' + U64[0].toString(16).padStart(16, '0'); };

function boot(seed, view) {
  const win = { ECO_ENGINE: 'rust', performance, console }; win.window = win; win.globalThis = win;
  const ctx = vm.createContext(win);
  for (const f of ['packages/core/eco-core.js', 'packages/ecology/eco-engine.js', 'packages/kit/ecology-species.js', 'packages/ecology/ecology-sim.js', 'packages/ecology/ecology-diet.js'])
    vm.runInContext(fs.readFileSync(root + f, 'utf8'), ctx, { filename: f });
  if (!win.EcoEngine.on) throw new Error('the engine is not on');
  const cfg = { size: 75, speed: 1, beh: 'on', sep: 2.4, align: 1, coh: 0.8, flow: 'free', vradius: 0.8, swirl: 1.2, ptr: 'ignore', dz: 0.143, wiggle: 1, flex: 18, bank: 0.6, species: 'mixed', count: 0 };
  win.EcoCore.reseed(seed);
  const ES = win.EcologySim, sim = ES.create(cfg); ES.resize(sim, view, view);
  return { win, ES, ED: win.EcologyDiet, sim, cfg, RND: () => win.EcoCore.random(), state: () => win.EcoEngine.state() >>> 0 };
}
// the tank filled, the diet on it, every creature given its uid
function fill(B, sc) {
  const { ES, sim, RND } = B, W = sc.view * 4, H = sc.view * 4;
  if (sc.count) { sim.cfg.count = sc.count; ES.setCount(sim); }
  else for (const k in sc.want) for (let i = 0; i < sc.want[k]; i++) { const x = RND() * W, y = RND() * H * 0.75, z = RND(); ES.spawnAt(sim, k, x, y, z); }
  let uid = 0; for (const f of sim.fish) f.uid = ++uid;
  const diet = B.ED.create(sim, { species: B.win.EcologySpecies });
  const os = sim.hooks.onSpawn; sim.hooks.onSpawn = (f) => { f.uid = ++uid; os(f); };
  B.diet = diet; B.events = [];
  const push = diet.events.push.bind(diet.events);
  diet.events.push = (e) => { B.events.push([B.step | 0, e.kind, e.f ? e.f.uid : 0, e.text]); return push(e); };
  return diet;
}
const BEH = ['school', 'speedMul', 'glide', 'stopgo', 'wander', 'minSp', 'puff', 'cloak', 'chase', 'sight', 'stalk', 'graze', 'spinCatch', 'catch'];
function creature(B, f, full) {
  const d = f.diet, sp = B.sim.speciesRT[f.sp], b = f.beh || sp.beh, row = new Float64Array(80);
  B.sim.hooks.dataOf.row(f, row, 0);
  const o = { uid: f.uid, sp: f.sp, gut: d.gut.slice(), mass: num(d.mass), tier: d.tier, native: d.native, frame: d.frame, nativeFrame: d.nativeFrame, traits: d.traits.slice(), energy: num(d.energy), meals: d.meals,
    scale0: num(d.scale0), wait: num(d.wait), passed: d.passed === d.gut.join() && d.gut.length ? 1 : 0, offers: d.offers ? [d.offers.offerFrames, d.offers.offerTraits] : null,
    para: d.para ? [num(d.para.t), d.para.meals, d.para.shake || 0] : null, fx: d.fx ? [d.fx.kind, num(d.fx.t)] : null, hCool: num(d.hCool), aim: num(d.aim), teth: d.teth ? [d.teth.o.uid, num(d.teth.t)] : null,
    host: d.host && !d.host.dead ? d.host.uid : 0, upkeep: num(B.ED.describe(B.diet, f).upkeep),
    own: f.beh ? 1 : 0, hunter: f.hunter ? 1 : 0, escMul: num(f.escMul), sightMul: num(f.sightMul), scale: num(f.scale), full: num(f.full), simMeals: f.meals || 0,
    beh: BEH.map((k) => num(b[k])).concat([num(b.z[0]), num(b.z[1]), b.amphi ? (b.amphi.home === 'ground' ? 2 : b.amphi.home === 'water' ? 1 : 3) : 0, b.dash ? (b.dash.mode === 'chase' ? 2 : b.dash.mode === 'periodic' ? 1 : 3) : 0, b.dash ? num(b.dash.range) : null, b.dash ? num(b.dash.mult) : null, b.dash ? num(b.dash.dur) : null, b.dash ? num(b.dash.cool) : null]),
    row: [row[70], num(row[71]), row[72], row[73], row[74]] };
  if (full) Object.assign(o, { x: num(f.x), y: num(f.y), z: num(f.z), vx: num(f.vx), vy: num(f.vy), puff: num(f.puff), fade: num(f.fade), alarm: num(f.alarm), gulp: num(f.gulp), dead: f.dead ? 1 : 0, caught: f.caught ? 1 : 0, tuckGoal: num(f.tuckGoal) });
  return o;
}
function whole(B, full, lite) {
  const { sim, diet } = B, st = B.ED.stats(diet);
  return { step: B.step | 0, rng: B.state(), n: sim.fish.length, pending: sim.pending.map((p) => [p.sp, num(p.t)]), carcasses: sim.carcasses.map((c) => [num(c.x), num(c.y), num(c.z), num(c.life)]),
    pods: diet.pods.map((p) => [p.open ? 1 : 0, num(p.work), num(p.reseal)]), spores: diet.spores.map((s) => [num(s.x), num(s.y), num(s.z), num(s.vx), num(s.vy), num(s.life)]),
    lurers: sim.hooks.lurers.map((f) => f.uid), harps: [...diet.harps].map((f) => f.uid), hitchers: [...diet.hitchers].map((f) => f.uid), tethers: diet.tethers.map((t) => [t.a.uid, t.b.uid, t.aim ? 1 : 0]),
    mine: diet.mine ? diet.mine.uid : 0, stats: { tiers: st.tiers, para: st.para, changed: st.changed, open: st.open },
    atlas: [...diet.atlas].map(([k, e]) => [k, e.score, e.f.uid, e.traits]), run: diet.run ? [diet.run.state, num(diet.run.t), diet.run.why] : null,
    fish: lite ? null : sim.fish.map((f) => creature(B, f, full)) };
}
const byUid = (B, u) => B.sim.fish.find((f) => f.uid === u);
function act(B, a) {
  const { ED, diet, sim } = B, f = a.uid ? byUid(B, a.uid) : null;
  switch (a.op) {
    case 'mine': diet.mine = f || null; break;
    case 'infest': if (f) ED.infest(diet, f, 'a test'); break;
    case 'dash': return ED.dash(diet);
    case 'steer': ED.steer(diet, a.x, a.y, !!a.keep); break;
    case 'depth': ED.depth(diet, a.dir); break;
    case 'take': return f ? ED.take(diet, f, a.kind, a.key, a.replace) : false;
    case 'drop': if (f) ED.drop(diet, f, a.key); break;
    case 'pass': if (f) ED.pass(diet, f); break;
    case 'mass': if (f) ED.setMass(diet, f, a.mass); break;
    case 'energy': if (f) f.diet.energy = a.energy; break;
    case 'meals': if (f) f.meals = a.meals; break;
    case 'meal': { const p = byUid(B, a.prey); if (f && p) sim.hooks.onMeal(f, p); break; }
    case 'on': ED.setOn(diet, !!a.on); break;
    case 'adapt': diet.adapt = !!a.on; break;
    case 'run': if (f) ED.startRun(diet, f); break;
    case 'tick': for (let i = 0; i < (a.n || 1); i++) ED.step(diet, 1 / 60); break;
  }
}
// ---- a seeded run: the tank and the diet stepped together, as a page does (EcologySim.step, then EcologyDiet.step) ----
function run(name, sc) {
  const B = boot(sc.seed, sc.view), diet = fill(B, sc), W = sc.view * 4;
  let pods = sc.pods.map(([a, b]) => ({ x: W * a, y: W * b }));
  for (const u of sc.podsAt || []) { const f = byUid(B, u); pods.push({ x: f.x, y: f.y }); }
  B.ED.setPods(diet, pods);
  const out = { name, seed: sc.seed, view: sc.view, cfg: B.cfg, want: sc.count ? B.ES.desired(B.sim) : null, count: sc.count || 0, spawn: sc.count ? null : Object.entries(sc.want).map(([k, n]) => [B.sim.speciesRT.findIndex((s) => s.key === k), n]),
    pods: diet.pods.map((p) => [num(p.x), num(p.y), p.z]), steps: sc.steps, actions: sc.actions || [], rng: [], counts: [], snaps: [], events: null };
  B.step = 0; out.snaps.push(whole(B, true));
  const t0 = performance.now();
  for (let i = 1; i <= sc.steps; i++) {
    B.step = i;
    for (const a of out.actions) if (a.step === i) act(B, a);
    B.ES.step(B.sim, 1 / 60); B.ED.step(diet, 1 / 60);
    out.rng.push(B.state());
    const st = B.ED.stats(diet); let mass = 0, energy = 0, traits = 0, meals = 0; for (const f of B.sim.fish) { mass += f.diet.mass; energy += f.diet.energy; traits += f.diet.traits.length; meals += f.diet.meals; }
    out.counts.push([B.sim.fish.length, B.sim.pending.length, diet.spores.length, st.para, st.tiers[0], st.tiers[1], st.tiers[2], traits, meals, num(mass), num(energy), B.sim.carcasses.length]);
    if (i % sc.snap === 0 || i <= 3) out.snaps.push(whole(B, true));
  }
  out.ms = (performance.now() - t0) / sc.steps;
  out.events = B.events; out.tally = B.sim.tally.map((t) => [t.eaten, t.lost, t.escaped, t.gaveUp]);
  fs.writeFileSync(outDir + name + '.json', JSON.stringify(out));
  const kinds = {}; for (const e of B.events) kinds[e[1]] = (kinds[e[1]] || 0) + 1;
  console.log(name, B.sim.fish.length, 'creatures', sc.steps, 'steps', out.ms.toFixed(2), 'ms/step (Node)', JSON.stringify(kinds), 'eaten', B.sim.tally.reduce((t, x) => t + x.eaten, 0), 'size', fs.statSync(outDir + name + '.json').size);
}
// ---- the rules alone: the tank filled and sensed once, never stepped; a script of meals, takes, drops, parasites, and the diet's own ticks ----
function rules(name, seed) {
  const sc = { seed, view: 330, want: ARENA }, B = boot(seed, sc.view), diet = fill(B, sc), fish = B.sim.fish, n = fish.length, SP = B.sim.speciesRT;
  const crawl = fish.filter((f) => ['pincer', 'carapace-strider', 'plated-scavenger'].includes(SP[f.sp].key)).slice(0, 3);
  for (const f of crawl) f.z = 0.9;
  B.ED.setPods(diet, crawl.map((f) => ({ x: f.x + 5, y: f.y })).concat([{ x: 100, y: 100 }]));
  B.ES.phase(B.sim, 'sense', 1 / 60);
  const out = { name, seed, view: sc.view, cfg: B.cfg, spawn: Object.entries(sc.want).map(([k, c]) => [SP.findIndex((s) => s.key === k), c]), floor: crawl.map((f) => f.uid), pods: diet.pods.map((p) => [num(p.x), num(p.y), p.z]), start: null, ops: [] };
  B.step = 0; out.start = whole(B, true);
  let q = 12345; const r = (m) => { q = (Math.imul(q, 1103515245) + 12345) >>> 0; return (q >>> 8) % m; };   // the script's own numbers, not the tank's stream
  const TR = Object.keys(B.ED.TRAITS), FR = Object.keys(B.ED.FRAMES);
  const ops = [];
  // every hunter fed its own menu and others', then offers taken, dropped and passed, parasites, sizes, and ticks between
  for (let k = 0; k < 900; k++) {
    const m = r(100), u = 1 + r(n);
    if (m < 62) ops.push({ op: 'meal', uid: u, prey: 1 + r(n) });
    else if (m < 70) ops.push({ op: 'take', uid: u, kind: 'trait', key: TR[r(TR.length)], replace: r(2) ? TR[r(TR.length)] : undefined });
    else if (m < 75) ops.push({ op: 'take', uid: u, kind: 'frame', key: FR[r(FR.length)] });
    else if (m < 78) ops.push({ op: 'drop', uid: u, key: TR[r(TR.length)] });
    else if (m < 80) ops.push({ op: 'pass', uid: u });
    else if (m < 84) ops.push({ op: 'infest', uid: u });
    else if (m < 87) ops.push({ op: 'mass', uid: u, mass: r(46) });
    else if (m < 90) ops.push({ op: 'energy', uid: u, energy: r(5) * 0.01 });
    else if (m < 91) ops.push({ op: 'mine', uid: u });
    else if (m < 93) ops.push({ op: 'dash' });
    else if (m < 94) ops.push({ op: 'adapt', on: r(4) ? 1 : 0 });
    else ops.push({ op: 'tick', n: 1 + r(40) });
  }
  ops.push({ op: 'on', on: 0 }, { op: 'tick', n: 3 }, { op: 'on', on: 1 }, { op: 'tick', n: 30 });
  let k = 0, ticks = 0;
  for (const a of ops) {
    B.step = ++k; const ret = act(B, a);
    const rec = { a, ret: ret === undefined ? null : ret === true ? 1 : ret === false ? 0 : ret, rng: B.state() };
    if (a.op === 'tick') { ticks++; rec.all = whole(B, true, ticks % 3 !== 0); }
    else if (a.op === 'on' || k === ops.length) rec.all = whole(B, true);
    else { rec.f = []; for (const u of [a.uid, a.prey]) { const f = u && byUid(B, u); if (f) rec.f.push(creature(B, f, false)); } if (a.op === 'dash' && diet.mine) rec.f.push(creature(B, diet.mine, true)); }
    out.ops.push(rec);
  }
  out.events = B.events;
  fs.writeFileSync(outDir + name + '.json', JSON.stringify(out));
  const kinds = {}; for (const e of B.events) kinds[e[1]] = (kinds[e[1]] || 0) + 1;
  console.log(name, n, 'creatures', ops.length, 'ops', JSON.stringify(kinds), 'stats', JSON.stringify(B.ED.stats(diet)), 'size', fs.statSync(outDir + name + '.json').size);
}
const only = process.argv[4];
if (!only || only === 'rules') rules('diet-rules', 77);
if (!only || only === 'arena') run('diet-arena', { seed: 2024, view: 330, want: ARENA, pods: [[0.3, 0.35], [0.7, 0.35], [0.3, 0.7], [0.7, 0.7]], podsAt: [16, 87, 91], steps: 1500, snap: 100,
  // a script that brings every rule into the run: traits and frames given by hand, a starved hunter, evolutions (a wisp, a koi, a hunter at the end of its chain), one played by hand with a run, parasites and dashes
  actions: [{ step: 4, op: 'meal', uid: 9, prey: 94 }, { step: 4, op: 'meal', uid: 9, prey: 94 }, { step: 4, op: 'meal', uid: 9, prey: 94 }, { step: 4, op: 'meal', uid: 16, prey: 94 }, { step: 4, op: 'meal', uid: 16, prey: 94 }, { step: 4, op: 'meal', uid: 16, prey: 94 }, { step: 4, op: 'meal', uid: 62, prey: 63 }, { step: 4, op: 'meal', uid: 62, prey: 63 },
    { step: 4, op: 'meal', uid: 27, prey: 22 }, { step: 4, op: 'meal', uid: 27, prey: 22 }, { step: 4, op: 'meal', uid: 28, prey: 22 }, { step: 4, op: 'meal', uid: 28, prey: 22 }, { step: 4, op: 'meal', uid: 29, prey: 22 }, { step: 4, op: 'meal', uid: 29, prey: 22 }, { step: 4, op: 'meal', uid: 44, prey: 22 }, { step: 4, op: 'meal', uid: 44, prey: 22 }, { step: 4, op: 'meal', uid: 45, prey: 22 }, { step: 4, op: 'meal', uid: 45, prey: 22 },
    { step: 4, op: 'meal', uid: 51, prey: 91 }, { step: 4, op: 'meal', uid: 51, prey: 91 }, { step: 4, op: 'meal', uid: 66, prey: 98 }, { step: 4, op: 'meal', uid: 66, prey: 98 }, { step: 4, op: 'meal', uid: 43, prey: 57 }, { step: 4, op: 'meal', uid: 43, prey: 57 }, { step: 4, op: 'meal', uid: 31, prey: 51 }, { step: 4, op: 'meal', uid: 31, prey: 51 },
    { step: 5, op: 'take', uid: 9, kind: 'trait', key: 'harpoon' }, { step: 5, op: 'take', uid: 16, kind: 'trait', key: 'harpoon' }, { step: 5, op: 'take', uid: 62, kind: 'trait', key: 'hitch' },
    { step: 6, op: 'take', uid: 27, kind: 'trait', key: 'sting' }, { step: 6, op: 'take', uid: 28, kind: 'trait', key: 'sting' }, { step: 6, op: 'take', uid: 29, kind: 'trait', key: 'sting' }, { step: 6, op: 'take', uid: 44, kind: 'trait', key: 'sting' }, { step: 6, op: 'take', uid: 45, kind: 'trait', key: 'sting' },
    { step: 7, op: 'take', uid: 51, kind: 'trait', key: 'plate' }, { step: 7, op: 'take', uid: 66, kind: 'trait', key: 'cloak' }, { step: 7, op: 'take', uid: 43, kind: 'trait', key: 'lure' }, { step: 7, op: 'take', uid: 31, kind: 'trait', key: 'puff' },
    { step: 8, op: 'take', uid: 10, kind: 'frame', key: 'claw' }, { step: 8, op: 'take', uid: 67, kind: 'frame', key: 'leg' }, { step: 8, op: 'take', uid: 33, kind: 'frame', key: 'wing' },
    { step: 30, op: 'energy', uid: 2, energy: 0.01 }, { step: 31, op: 'energy', uid: 12, energy: 0.01 }, { step: 40, op: 'meals', uid: 72, meals: 1 }, { step: 41, op: 'meals', uid: 30, meals: 12 }, { step: 45, op: 'meals', uid: 4, meals: 8 },
    { step: 60, op: 'mine', uid: 3 }, { step: 62, op: 'run', uid: 3 }, { step: 100, op: 'steer', x: 1, y: 0.2 }, { step: 130, op: 'depth', dir: 1 }, { step: 160, op: 'steer', x: 0, y: 0 },
    { step: 200, op: 'infest', uid: 40 }, { step: 200, op: 'infest', uid: 3 }, { step: 260, op: 'dash' }, { step: 420, op: 'dash' }, { step: 600, op: 'dash' }, { step: 700, op: 'mine', uid: 0 }, { step: 800, op: 'infest', uid: 37 },
    { step: 900, op: 'meals', uid: 13, meals: 10 }, { step: 1000, op: 'energy', uid: 6, energy: 0.01 }] });
if (!only || only === 'mixed') run('diet-mixed220', { seed: 4242, view: 900, count: 220, pods: [[0.3, 0.35], [0.7, 0.35], [0.3, 0.7], [0.7, 0.7]], steps: 900, snap: 150 });
