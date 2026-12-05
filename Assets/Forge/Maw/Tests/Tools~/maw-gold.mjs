// Forge.Maw: golden data from the web's own ecology-maw.js run in Node.
//
//   node maw-gold.mjs <interactions_library repo> <Assets/Forge/Maw/Tests/Fixtures>
//
// The real ecology-maw.js (and the motion code under it) is loaded as the page loads it. The tank is a stand-in: a "sim" that holds
// the Maw's hidden creature and a few dummy prey (a chain of points each), with the tank's scale at 1 so tank units are walker units.
// The struggle of a catch is counted here as the tank counts it (struggleT down, then the meal hook). Nothing in the repo is changed.
import fs from "node:fs"; import vm from "node:vm"; import path from "node:path"; import { pathToFileURL } from "node:url";
const REPO = process.argv[2], OUT = process.argv[3];
globalThis.window = globalThis;
globalThis.localStorage = { getItem: () => null, setItem() {} };
const run = (f) => vm.runInThisContext(fs.readFileSync(path.join(REPO, f), "utf8"), { filename: f });
run("packages/core/vendor/delaunator.min.js");
for (const f of ["packages/motion/ik.js", "packages/motion/gaits.js", "packages/parts/limb-art.js", "packages/parts/part-lib.js", "packages/motion/species-rig.js", "packages/motion/skeleton.js",
  "packages/core/surface.js", "packages/motion/creature-body.js", "packages/parts/part-solid.js", "packages/motion/skin-leg.js", "packages/ecology/ecology-walkers.js", "packages/maw/ecology-maw.js"]) run(f);
const { KitLook } = await import(pathToFileURL(path.join(REPO, "packages/motion/looks.js")).href);
const all = JSON.parse(fs.readFileSync(path.join(REPO, "packages/kit/data/creature-parts.json"), "utf8"));
PartLib.add(all);
const E = EcologyMaw, K = 8, FLOOR = 0.97, TD = 1;

// ---- the stand-in tank ----
window.EcologySim = {
  K, bodyLen: (sim, f) => f.len,
  add: (sim) => { const g = { sp: 0, x: 0, y: 0, z: 0, vx: 0, vy: 0, len: 1, scale: 1, diet: null, dead: false, caught: null }; sim.fish.push(g); return g; },
  nearestFish: (sim, x, y, r, pred) => { let b = null, bd = r; for (const o of sim.fish) { if (!pred(o)) continue; const d = Math.hypot(o.x - x, o.y - y); if (d < bd) { bd = d; b = o; } } return b; },
  grab: (sim, f, o) => { if (o.noGrab) return false; o.caught = f; f.holding = o; return true; },
  kill: (sim, o) => { o.dead = true; if (o.caught) { o.caught.holding = null; o.caught = null; } },
};
window.WorldGen = { rng: () => () => 0 };

// a dummy: K points trailing its head along -dir, at height y; len long; moving at (vx, vz) walker units a second
function dummy(d) {
  const o = { sp: 1, len: d.len, vx: d.vx || 0, vy: d.vz || 0, chain: new Float64Array(K * 2), cz: new Float64Array(K), diet: { traits: [] }, dead: false, caught: null, noGrab: !!d.noGrab, crew: null, def: d };
  const dl = Math.hypot(d.dx, d.dz) || 1, ux = d.dx / dl, uz = d.dz / dl;
  for (let k = 0; k < K; k++) { const s = d.len * k / (K - 1); o.chain[k * 2] = d.x - ux * s; o.chain[k * 2 + 1] = d.z - uz * s; o.cz[k] = FLOOR * TD - d.y; }
  o.x = o.chain[0]; o.y = o.chain[1]; o.z = o.cz[0] / TD; return o;
}
function world(dums) {
  const sim = { fish: [], speciesRT: [{ name: "The Maw", key: "maw", swim: { len: 1 }, beh: {} }, { name: "Dummy", key: "dummy", swim: { len: 1 }, beh: {} }], isPredator: [], hooks: {}, web: null, cfg: { seed: 0 } };
  const host = { W: { H: () => 0, nav: { random: () => [0, 0] } }, ks: 1, tw: 0, th: 0, td: TD };
  const maw = E.create({ parts: all, KitLook, design: false });
  const g = E.attach(maw, { sim, diet: null, walkers: host }); if (!g) throw new Error("attach failed");
  const prey = dums.map(dummy); for (const o of prey) sim.fish.push(o);
  return { sim, host, maw, g, prey, meals: 0 };
}
// the tank's side of a frame: dummies drift; a catch struggles, then is eaten (finishCatch -> the meal hook)
function tank(Wd, dt) {
  const { sim, g } = Wd;
  for (const o of Wd.prey) { if (o.dead) continue;
    if (o.caught === g) { o.struggleT -= dt; if (o.struggleT <= 0) { o.dead = true; o.caught = null; g.holding = null; Wd.meals++; sim.hooks.onMeal(g, o); } continue; }
    const dx = o.vx * dt, dy = o.vy * dt; for (let k = 0; k < K; k++) { o.chain[k * 2] += dx; o.chain[k * 2 + 1] += dy; } o.x += dx; o.y += dy; }
}
const STATES = ["walk", "coil", "lunge", "hold", "chew", "miss"], FX = ["", "hit", "miss", "stung", "infect"];
function record(Wd, full) {
  const m = Wd.maw, b = m.body, C = b.chunks, ia = m.ia, sk = b.skel, v = E.view(m), mo = E._test.mouthAt(m), idx = (q) => (q ? Wd.prey.indexOf(q) : -1), T = m.strikeTo;
  const sh = C[ia].p, tl = C[C.length - 1].p, hp = sk.chunks[0].p;
  const r = { s: [STATES.indexOf(m.state), idx(m.lock), m.lockAt && m.lock && m.lockAt.hit ? 1 : 0, idx(m.target), idx(m.held && !m.held.dead ? m.held : null), m.fx ? m.fx.n : 0, m.fx ? FX.indexOf(m.fx.kind) : 0, idx(m.refuseQ), idx(m.nearOut), (m.eatenSp.dummy || 0), m.xp, m.lvls, m.owed],
    n: [m.charge, m.ext, m.m, Math.max(0, m.cool), m.st, m.hsp || 0, m.surge || 0, m.bendSide || 1, b.hdir.x, b.hdir.z, mo.x, mo.y, mo.z,
      v.x, v.y, FLOOR * TD - v.z, v.vel[0], v.vel[1], v.len, v.wall, v.aim[0], v.aim[1], hp.x, hp.y, hp.z, sh.x, sh.y, sh.z, tl.x, tl.y, tl.z,
      m.reachMax, T ? T.x : 0, T ? T.y : 0, T ? T.z : 0, m.wph || 0, m.Rmax, m.neckLen] };
  if (full) { r.c = []; for (const c of C) r.c.push(c.p.x, c.p.y, c.p.z); const g0 = sk.segs[0]; r.g = [g0.o.x, g0.o.y, g0.o.z, g0.x.x, g0.x.y, g0.x.z, g0.y.x, g0.y.y, g0.y.z, g0.z.x, g0.z.y, g0.z.z];
    r.f = b.legs.map((L) => (L.stepping ? 1 : 0)); r.p = Wd.prey.map((o) => [o.chain[0], o.chain[1], FLOOR * TD - o.cz[0], o.dead ? 1 : 0]); }
  return r;
}
// a script: [{ n: frames, move: [x, z] | null, aim: [x, z] | null, hold: bool, sweep: [a0, a1] (the aim's angle, eased over the span) }]
function play(name, dums, script, dt = 1 / 60) {
  const Wd = world(dums), frames = []; let f = 0;
  for (const sp of script) for (let i = 0; i < sp.n; i++, f++) {
    let aim = sp.aim || null; if (sp.sweep) { const a = sp.sweep[0] + (sp.sweep[1] - sp.sweep[0]) * (i / Math.max(1, sp.n - 1)); aim = [Math.cos(a), Math.sin(a)]; }
    tank(Wd, dt); E.input(Wd.maw, { move: sp.move || null, aim, hold: !!sp.hold }); E.step(Wd.maw, dt);
    frames.push(record(Wd, f % 5 === 0));
  }
  return { name, dt, dummies: dums, script, frames };
}

// ---- what the body is ----
const W0 = world([]), M0 = W0.maw, B0 = M0.body;
const slim = (def) => JSON.parse(JSON.stringify(def, (k, v) => (k === "artObj" || k === "row" || k === "artPolys" || k === "polys" || k === "arch" ? undefined : v)));
const meta = { def: slim(M0.def), ia: M0.ia, U: M0.U, Rmax: M0.Rmax, headHalf: M0.def.segs[0].half, rest0: Array.from(B0.rest0), speed: M0.def.speed, stride: M0.def.stride, Lm: M0.def.Lm, cadence: M0.def.cadence,
  chunks0: B0.chunks.map((c) => [c.p.x, c.p.y, c.p.z]), legs: B0.legs.length, K, FLOOR, TD, RULES: JSON.parse(JSON.stringify(E.RULES)), HEAVY: E.HEAVY, TORSO: E.TORSO };
// the neck's length (rest0 of the pieces ahead of the shoulders) and the reach, to place the dummies by
let neck = 0; for (let i = 0; i < M0.ia; i++) neck += B0.rest0[i];
const R = E.RULES, jaw = M0.Rmax * M0.U, reachFull = neck * (R.strike[0] + R.strike[1]), reachMin = neck * (R.strike[0] + R.strike[1] * R.minCharge);
meta.neckLen = neck; meta.jaw = jaw; meta.reachFull = reachFull;
console.log("neck", neck.toFixed(4), "jaw", jaw.toFixed(4), "reach at full charge", reachFull.toFixed(4), "speed", M0.def.speed.toFixed(4), "stride", M0.def.stride.toFixed(4), "ia", M0.ia, "pieces", B0.chunks.length, "legs", B0.legs.length);

// the Maw starts at the origin facing +z (yaw 0). d: how far ahead of the shoulders, as a share of the furthest a strike takes the mouth
const sh0 = B0.chunks[M0.ia].p, far = neck + reachFull;
const at = (ang, k, o) => Object.assign({ x: sh0.x + Math.cos(ang) * far * k, z: sh0.z + Math.sin(ang) * far * k, y: 0.25, dx: Math.cos(ang + 1.3), dz: Math.sin(ang + 1.3), len: 0.9 }, o || {});
const A = Math.PI / 2, AIM = [0, 1], hold = (n, o) => Object.assign({ n, hold: true, aim: AIM }, o || {}), idle = (n, o) => Object.assign({ n, aim: AIM }, o || {});
const runs = [
  // walk, turn at once, turn about, let go (the stop is measured from here)
  play("walk", [], [{ n: 30 }, { n: 150, move: [0, 1] }, { n: 90, move: [1, 0] }, { n: 60, move: [-1, 0] }, { n: 90, move: [0, 1] }, { n: 120 }]),
  // a long straight walk, then let go: the cruise speed and the stop
  play("stop", [], [{ n: 20 }, { n: 240, move: [0, 1] }, { n: 120 }]),
  // a still dummy well inside reach: coil to full, strike, hold, the struggle, the meal, chewing, walking again
  play("hit", [at(A, 0.62)], [idle(20), hold(70), idle(260)]),
  // nothing there: the strike goes out along the aim, misses, recovers; the key is held again before the lunge has cooled
  play("miss", [], [idle(20), hold(40), idle(70), hold(60), idle(40), hold(60), idle(140)]),
  // one beyond reach (it is marked, not locked), and a tap shorter than the least charge
  play("far", [at(A, 1.25)], [idle(20), hold(6), idle(30), hold(60), idle(120)]),
  // two in the cone: the aim sweeps from one past the other (the lock changes only once the other is clearly the better), then most of the
  // way back: the lock keeps to the one it has, though the first is now nearer the aim, and that is the one struck
  play("stick", [at(A + 0.32, 0.6), at(A - 0.32, 0.6)], [idle(20), { n: 70, hold: true, sweep: [A + 0.3, A - 0.75] }, { n: 40, hold: true, sweep: [A - 0.75, A - 0.05] }, { n: 220, aim: [Math.cos(A - 0.05), Math.sin(A - 0.05)] }]),
  // one crossing slowly: the lead, and the head following it while it is thrown
  play("moving", [at(A + 0.45, 0.66, { vx: 0.9, vz: 0 })], [idle(20), hold(45), idle(240)]),
  // one that will not be held (the tank's grab says no): eaten at once
  play("gulp", [at(A, 0.5, { noGrab: true })], [idle(20), hold(35), idle(150)]),
  // one too big for the mouth, in front: refused (red), the strike passes through it
  play("big", [at(A, 0.55, { len: 3.4 })], [idle(20), hold(50), idle(120)]),
  // off to the side: coiled, the body turns to face the aim where it stands, then strikes
  play("side", [at(A - 1.2, 0.6)], [{ n: 20, aim: AIM }, { n: 75, hold: true, aim: [Math.cos(A - 1.2), Math.sin(A - 1.2)] }, { n: 220, aim: [Math.cos(A - 1.2), Math.sin(A - 1.2)] }]),
  // walking in, then striking on the move (the body stops as it coils)
  play("walk-in", [at(A, 2.2)], [{ n: 20 }, { n: 72, move: [0, 1] }, hold(60), idle(230)]),
];
for (const r of runs) { const S = r.frames.map((f) => STATES[f.s[0]]), seq = S.filter((s, i) => i === 0 || s !== S[i - 1]); console.log(r.name.padEnd(8), r.frames.length, "frames:", seq.join(" > "), "| meals", r.frames[r.frames.length - 1].s[9], "| locks", [...new Set(r.frames.map((f) => f.s[1]))].join(",")); }

// ---- the web's numbers, read out of its source by a regular expression each (MawWebNumbersTests holds the C# constants to these) ----
const SRC = fs.readFileSync(path.join(REPO, "packages/maw/ecology-maw.js"), "utf8"), AI = fs.readFileSync(path.join(REPO, "packages/maw/ecology-maw-ai.js"), "utf8"),
  DIET = fs.readFileSync(path.join(REPO, "packages/ecology/ecology-diet.js"), "utf8"), PAGE = fs.readFileSync(path.join(REPO, "world/forges/fish-tool/Cybernetic Ecology.html"), "utf8");
const N = "([\\d.]+)", rx = (pat, src = SRC) => { const m = new RegExp(pat.replace(/#/g, N)).exec(src); if (!m) throw new Error("not in the source: " + pat); return m.slice(1).map(Number); };
const web = {
  walk: rx("walk: \\{ ahead: #, speed: #, top: #, turn: #, face: #, tail: #, brake: #, hand: \\[#, #\\], grip: # \\}"),
  jaw: rx("jaw: #, feared: true, quiet: #"),
  lunge: rx("coil: #, minCharge: #, strike: \\[#, #\\], out: #, hold: #, back: #, cone: #, rise: #, lead: #, lowland: [\\d.]+, struggle: #, angW: #, stick: #, assist: #, stop: #"),
  miss: rx("miss: #, cost: \\[[\\d., ]+\\], gate: #"),
  neck: rx("neck: \\{ k: \\d+, d: \\d+, rear: #, coilRear: #, flex: #, sway: #, swayHz: #, whip: # \\}"),
  level: rx("level: \\{ base: #, grow: #"),
  size: rx("U0 = #;").concat(rx("Rmax: #, RmaxT: #")),
  capsule: rx("max\\(#, window\\.EcologySim\\.bodyLen\\(maw\\.sim, q\\) \\* h\\.ks \\* #\\)"),
  cool: rx("dash: \\{ dur: [\\d.]+, cool: #", DIET).concat(rx("maw\\.cool = E \\? E\\.RULES\\.dash\\.cool : #;")),
  heavy: rx("const HEAVY = \\{ on: true, legs: #, run: \"cat\", runAt: #, reach: #, runLift: #, stride: #, lift: #, height: #, cadence: #, accel: #, brake: #, surge: #, surgeDecay: #, kick: #, dip: #, shift: #, breathe: # \\}"),
  torso: rx("const TORSO = \\{ go: #, line: #, lineD: #, face: #, faceD: #, loose: #, wave: #, per: #, bend: #, curl: #, turnTo: # \\}"),
  eye: rx("const EYE = \\{ on: true, r: #, fwd: # \\}"),
  speed: rx("speed: # \\* Math\\.pow\\(Lsp, #\\), cadence: #"),
  camRate: rx("third \\? Math\\.min\\(#, # \\+ # \\* mSpd", PAGE),
  camLead: rx("lead = mv\\.len \\* # \\* mv\\.coil \\* \\(1 - cam\\.lockW\\), vl = Math\\.min\\(#, mv\\.len \\* # /", PAGE),
  camLock: rx("if \\(third && mv && mv\\.lock\\) \\{ const w = #;", PAGE).concat(rx("goal\\[2\\]\\) - goal\\[2\\]\\) \\* #; \\}", PAGE), rx("\\(lockW - \\(cam\\.lockW \\|\\| 0\\)\\) \\* Math\\.min\\(1, dt \\* #\\)", PAGE), rx("\\(cam\\.lockSep \\+ cam\\.lockUp \\* #\\) \\* #\\)", PAGE), rx("mv\\.len \\* #\\)\\) \\* cam\\.lockW : 0", PAGE)),
  camTilt: rx("third \\? \\(# \\+ # \\* wallW \\+ # \\* upT", PAGE).concat(rx("\\(mv\\.wall - #\\) / #\\)", PAGE)),
  camKick: rx("amp = \\(mv \\? mv\\.len : 1\\) \\* # \\* kk", PAGE).concat(rx("dist \\*= 1 - # \\* kk", PAGE), rx("mawFx\\.kick \\*= Math\\.exp\\(-dt \\* #\\)", PAGE), rx("else mawFx\\.kick = Math\\.max\\(mawFx\\.kick, #\\)", PAGE), rx("clock\\.scale = mawFx\\.stop > 0 \\? #", PAGE), rx("fov = # \\* DEG", PAGE)),
  ai: rx("catchSp: #, lead: #, giveUp: #, ignore: #, holdMax: #, strikeFrac: #", AI).concat(rx("maxUp: #", AI), rx("S0 = #, S1 = #, minCh = #", AI)),
};
console.log("web numbers read:", Object.values(web).reduce((a, v) => a + v.length, 0));
fs.mkdirSync(OUT, { recursive: true });
fs.writeFileSync(path.join(OUT, "maw.json"), JSON.stringify({ meta, web, runs }));
console.log("wrote", path.join(OUT, "maw.json"), (fs.statSync(path.join(OUT, "maw.json")).size / 1024).toFixed(0) + " KB");
