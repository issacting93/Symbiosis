// Makes Forge.Motion's golden fixtures: the web's own motion scripts, run in a bare Node context, recorded as JSON.
//   node generate-fixtures.mjs <path to interactions_library> <path to Assets/Forge/Motion/Tests/Fixtures>
// (This folder's name ends in ~ so Unity does not import it.)
import vm from "node:vm"; import fs from "node:fs"; import path from "node:path";
const REPO = process.argv[2], OUT = process.argv[3];
const PK = path.join(REPO, "packages/");
const ctx = vm.createContext({ console, Math }); ctx.window = ctx;
for (const f of ["parts/limb-art.js", "parts/part-lib.js", "motion/ik.js", "motion/gaits.js", "motion/skeleton.js", "core/surface.js", "motion/species-rig.js", "motion/creature-body.js"])
  vm.runInContext(fs.readFileSync(PK + f, "utf8"), ctx, { filename: f });
const { CreatureBody, Surface, Skeleton, Gaits, IK, SpeciesRig, PartLib } = ctx;
const V3 = CreatureBody.V3;
const parts = JSON.parse(fs.readFileSync(PK + "kit/data/creature-parts.json", "utf8"));
PartLib.add(parts);
// mulberry32, as packages/core (and Forge.Core.Rng)
function rng(seed) { let s = seed >>> 0 || 0x9e3779b9; return () => { s = (s + 0x6d2b79f5) >>> 0; let t = s; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; }
const flat = (v) => [v.x, v.y, v.z];
const plain = (o) => JSON.parse(JSON.stringify(o));

// ---------- defs ----------
function rigInput(sheet) { return parts.filter((p) => p.species === sheet).map((p) => ({ id: p.id, species: p.species, side: p.side, polys: PartLib.lines(p) })); }
function stripDef(def) {   // the def as data: no art objects, and part outlines by id (the test takes them from the rig's parts)
  const d = plain(def);
  for (const sg of d.segs) {
    sg.parts.forEach((e, i) => { if (!e.id) { const src = def.segs[d.segs.indexOf(sg)].parts[i].polys, own = parts.find((p) => PartLib.lines(p) === src); if (own) e.id = own.id; } delete e.polys; delete e.dome; });
    for (const l of sg.legs) { delete l.artObj; delete l.keepOwn; }
    for (const a of sg.arms) delete a.artPolys;
  }
  return d;
}
const leg = (z, len, fracs, ang = 70, pole) => ({ ang, hip: [0.14, 0, z], len, reach: 0.8, fracs, pole });
const seg = (h, gap, legs, extra = {}) => ({ h, gap, legs, parts: [], arms: [], ...extra });
const SYN = {   // the engine-body test's bodies: a four-bone leg (FABRIK), a knee pole, wings, a carried neck
  walker: { speed: 1.1, stride: 0.42, lift: 0.12, turn: 1.6, carry: 0.3, cadence: 1.2, segs: [seg(0.34, 0, [leg(0, 0.5, [0.45, 0.45, 0.1])]), seg(0.33, 0.42, [leg(0, 0.52, [0.3, 0.3, 0.3, 0.1], 80, [0.4, 1])]), seg(0.32, 0.42, [leg(0, 0.5, [0.45, 0.45, 0.1], 100)]), seg(0.3, 0.42, [])],
    float: { rise: 0.7, swim: { waves: 1.1, amp: 0.8 } } },
  winged: { speed: 0.9, stride: 0.4, lift: 0.1, segs: [seg(0.4, 0, [leg(0.3, 0.55, [0.45, 0.45, 0.1]), leg(-0.3, 0.55, [0.45, 0.45, 0.1], 110)], { zF: 0.6, zB: -0.6,
    arms: [{ flap: { rate: 5, amps: [30, 20], lags: [0, 0.15] }, len: 0.7, fracs: [0.5, 0.5], mount: [0.1, 0.15, 0.1], rest: [0.7, 0.2, 0.1] }, { len: 0.3, fracs: [1], mount: [0, 0, 0], rest: [0.1, 0, 0] },
           { flap: { rate: 3, phase: 0.4, ground: 0.5 }, len: 0.5, fracs: [0.3, 0.3, 0.2, 0.2], mount: [0.1, 0.1, -0.2], rest: [0.5, 0.3, -0.3] }] })] },
};

// ---------- a run ----------
function groundOf(g) { return g.kind === "sine" ? (x, z) => g.a * Math.sin(x * g.fx) + g.b * Math.cos(z * g.fz) : () => g.y || 0; }
function runCase(name, def, opt, script, steps, dt, every, extra = {}) {
  const H = groundOf(opt.ground);
  const surface = opt.towers || opt.walls ? Surface.world(H, opt.towers || [], { walls: opt.walls || [] }) : undefined;
  const S = { speed: 1, stride: 1, lift: 1, height: 1, gait: "alt", ...(opt.S || {}) };
  const ceilG = opt.ceil ? groundOf(opt.ceil) : null;
  const B = new CreatureBody(plain(def), { H, S, surface, start: { x: opt.start[0], z: opt.start[1] }, yaw: opt.yaw, belly: !!opt.belly, ceil: ceilG, ...(opt.climb != null ? { climb: opt.climb } : {}) });
  const snap = (i) => ({
    i, t: B.t, acc: B.acc, mode: B.mode,
    p: B.chunks.flatMap((c) => flat(c.p)), prev: B.chunks.flatMap((c) => flat(c.prev)), n: B.chunks.flatMap((c) => flat(c.n)), f: B.chunks.flatMap((c) => flat(c.f)),
    d: B.chunks.map((c) => c.d), sup: B.chunks.map((c) => c.sup), grip: B.chunks.map((c) => c.grip ?? 0),
    foot: B.legs.flatMap((L) => flat(L.foot)), planted: B.legs.map((L) => (L.planted ? 1 : 0)), stepping: B.legs.map((L) => (L.stepping ? 1 : 0)), u: B.legs.map((L) => L.u), err: B.legs.map((L) => L.err), extra: B.legs.map((L) => L.extra),
    hdir: flat(B.hdir), pace: B.pace, wavePh: B.wavePh, vWant: B.vWant, cling: B.cling ?? 0, slope: [...B.slope], runBob: B.runBob || 0, runGait: B.run && B.run.gait ? (B.run.gait === B.run.set.slow ? 1 : 2) : 0,
    // the skeleton, as a look reads it
    segs: B.skel.segs.flatMap((g) => [...flat(g.o), ...flat(g.x), ...flat(g.y), ...flat(g.z)]), chunks: B.skel.chunks.flatMap((c) => [...flat(c.p), c.r]),
    joints: B.skel.limbs.flatMap((L) => L.joints.flatMap(flat)), planes: B.skel.limbs.flatMap((L) => flat(L.plane)), limbPlanted: B.skel.limbs.map((L) => (L.planted ? 1 : 0)),
    feel: [B.skel.feel.pace, B.skel.feel.grip, B.skel.feel.air], skelT: B.skel.t, skelMode: B.skel.mode,
  });
  const frames = [snap(-1)]; const byStep = new Map(); for (const e of script) { if (!byStep.has(e.i)) byStep.set(e.i, []); byStep.get(e.i).push(e); }
  let plantedShare = 0, ran = 0, clingMax = 0, airMax = 0, swum = 0;
  for (let i = 0; i < steps; i++) {
    for (const e of byStep.get(i) || []) {
      if (e.op === "target") B.target.set(e.v[0], e.v[1], e.v[2]);
      else if (e.op === "speed") S.speed = e.v;
      else if (e.op === "gait") S.gait = e.v;
      else if (e.op === "poke") B.poke(e.c, { x: e.v[0], y: e.v[1], z: e.v[2] });
      else if (e.op === "lift") B.lift(e.v);
      else if (e.op === "mode") B.setMode(e.v);
      else if (e.op === "alt") B.alt = e.v;
      else if (e.op === "steer") B.steer = e.v ? { x: e.v.x, y: e.v.y, z: e.v.z, ...(e.v.k ? { k: e.v.k } : {}), grip: e.v.grip } : null;
      else if (e.op === "run") B.run = e.v ? { set: Gaits.RUN[e.v.set], at: e.v.at } : null;
      else if (e.op === "teleport") B.teleport(e.v[0], e.v[1]);
      else throw new Error("op " + e.op);
    }
    B.step(Array.isArray(dt) ? dt[i % dt.length] : dt);
    if (B.legs.length) plantedShare += B.legs.filter((L) => L.planted).length / B.legs.length;
    if (B.run && B.run.gait) ran++; clingMax = Math.max(clingMax, B.cling || 0); airMax = Math.max(airMax, B.skel.feel.air); if (B.mode !== "walk") swum++;
    if ((i + 1) % every === 0 || i === steps - 1) frames.push(snap(i));
  }
  const bad = Skeleton.check(B.skel);
  const info = { feetDown: B.legs.length ? plantedShare / steps : 0, ranSteps: ran, clingMax, airMax, swumSteps: swum, head: flat(B.chunks[0].p), check: bad };
  const fx = { name, steps, dt, every, opt, def: stripDef(def), script, info, frames, ...extra };
  fs.writeFileSync(path.join(OUT, `body_${name}.json`), JSON.stringify(fx));
  console.log(name.padEnd(12), "chunks", B.chunks.length, "legs", B.legs.length, "arms", B.arms.length, "feetDown", info.feetDown.toFixed(2), "ran", ran, "cling", clingMax.toFixed(2), "air", airMax.toFixed(2), "swum", swum, "head", info.head.map((v) => v.toFixed(2)).join(","), bad.length ? "CHECK " + bad : "sound", (fs.statSync(path.join(OUT, `body_${name}.json`)).size / 1024).toFixed(0) + " KB");
}

const sine = { kind: "sine", a: 0.2, fx: 0.7, b: 0.15, fz: 0.5 };
const R = rng(20261203);
const rv = (m) => [(R() * 2 - 1) * m, (R() * 2 - 1) * m, (R() * 2 - 1) * m];

// 1. a quadruped in one rigid piece: the kit quad mech. Walks a path, is shoved, dropped, then runs (the cat's lope and bound, on the gait clock)
{
  const def = SpeciesRig.quad(parts, {});
  const ids = ["P024", "P523", "P353", "P619", "P355", "P396", "P183", "P128", "P245", "P187", "P444"];
  const rigParts = parts.filter((p) => ids.includes(p.id)).map((p) => ({ id: p.id, species: p.species, side: p.side, polys: PartLib.lines(p) }));
  const script = [{ i: 0, op: "target", v: [3, 0, 6] }, { i: 120, op: "target", v: [-5, 0, 5] }, { i: 150, op: "poke", c: 1, v: rv(3) }, { i: 240, op: "lift", v: 1.4 }, { i: 300, op: "speed", v: 2.4 },
    { i: 300, op: "target", v: [-9, 0, -14] }, { i: 310, op: "run", v: { set: "cat", at: 2.2 } }, { i: 470, op: "target", v: [14, 0, -10] }, { i: 560, op: "run", v: null }, { i: 570, op: "speed", v: 1 }];
  runCase("quad", def, { ground: sine, start: [0.5, -0.3], yaw: 0.3, S: { gait: "alt" } }, script, 600, 1 / 60, 10, { rig: { kind: "quad", segmented: false } });
}
// 2. many legs on a spine of many pieces: the Pearl-chasing Centiwyrm. Ripples along, is shoved and dropped, swims a stretch (legs fold and paddle) and comes out
{
  const plan = SpeciesRig.PLANS.centiwyrm, def = SpeciesRig.def(plan, parts);
  const script = [{ i: 0, op: "target", v: [-4, 0, 5] }, { i: 100, op: "poke", c: 3, v: rv(2.5) }, { i: 160, op: "target", v: [5, 0, 7] }, { i: 220, op: "lift", v: 0.9 }, { i: 300, op: "speed", v: 1.6 }, { i: 330, op: "gait", v: "wave" },
    { i: 380, op: "mode", v: "swim" }, { i: 380, op: "target", v: [6, 0, -6] }, { i: 500, op: "mode", v: "walk" }, { i: 500, op: "gait", v: "ripple" }, { i: 540, op: "poke", c: 0, v: rv(2) }];
  runCase("centiwyrm", def, { ground: sine, start: [-0.4, 0.2], yaw: -0.5, S: { gait: "ripple" } }, script, 600, 1 / 60, 10, { rig: { kind: "def", plan: "centiwyrm" } });
}
// 3. no legs: the Studded Leech. Slithers on land, is shoved and dropped, swims, is taken by a hand
{
  const plan = SpeciesRig.PLANS.leech, def = SpeciesRig.def(plan, parts);
  const script = [{ i: 0, op: "target", v: [2, 0, 5] }, { i: 120, op: "poke", c: 2, v: rv(2) }, { i: 180, op: "target", v: [-4, 0, 3] }, { i: 250, op: "lift", v: 0.8 }, { i: 330, op: "mode", v: "swim" }, { i: 330, op: "target", v: [-5, 0, -5] },
    { i: 450, op: "mode", v: "walk" }, { i: 500, op: "steer", v: { x: 0.6, y: 0, z: -0.5, grip: 0.4 } }, { i: 560, op: "steer", v: null }];
  runCase("leech", def, { ground: sine, start: [0.2, 0.1], yaw: 0.8 }, script, 600, 1 / 60, 10, { rig: { kind: "def", plan: "leech" } });
}
// 4. a climber: the Pincer Crawler on a world with a tower (a ledge on it) and a wall. Walks to the tower, up it, is shoved on the wall, and is dropped at the start
{
  const plan = SpeciesRig.PLANS.pincer, def = SpeciesRig.def(plan, parts);
  const towers = [{ x: 0, z: 5, profile: [[2.2, -1], [2.2, 3], [1.6, 3], [1.6, 9]] }], walls = [{ x0: -4, z0: 1.5, x1: -1.5, z1: 2.5, t: 0.3, y0: -1, y1: 1.1 }];
  const script = [{ i: 0, op: "target", v: [0, 8, 3.4] }, { i: 20, op: "lift", v: 0.7 }, { i: 330, op: "poke", c: 1, v: rv(1.5) }, { i: 450, op: "speed", v: 1.5 }];
  runCase("pincer_climb", def, { ground: { kind: "sine", a: 0.05, fx: 0.7, b: 0.04, fz: 0.5 }, towers, walls, belly: true, start: [0.3, 0.2], yaw: 0.1 }, script, 600, 1 / 60, 10, { rig: { kind: "def", plan: "pincer" } });
}
// 5. a jointed walker with a four-bone leg (FABRIK), a knee pole, a carried spine and the wave gait, on uneven frame times; it crosses the wall as ground it cannot climb
{
  const script = [{ i: 0, op: "target", v: [2.5, 0, 2] }, { i: 140, op: "poke", c: 1, v: rv(3) }, { i: 200, op: "target", v: [-3, 0, 1] }, { i: 260, op: "lift", v: 1.1 }, { i: 330, op: "teleport", v: [1, -1] }, { i: 331, op: "target", v: [4, 0, -4] },
    { i: 420, op: "steer", v: { x: 0.8, y: 0, z: -0.6, k: [1, 0.7, 0.4, 0], grip: 0.4 } }, { i: 480, op: "steer", v: null }, { i: 500, op: "run", v: { set: "strider", at: 3 } }, { i: 500, op: "speed", v: 2 }];
  runCase("syn_walker", SYN.walker, { ground: sine, walls: [{ x0: 1, z0: 0.5, x1: 2, z1: 1.5, t: 0.2, y0: -1, y1: 0.8 }], start: [0, 0], yaw: 0.3, S: { gait: "wave" } }, script, 600, [1 / 60, 1 / 120, 1 / 48, 0.2], 10);
}
// 6. one rigid piece with wings: walks, flies above a ceiling at an altitude, lands
{
  const script = [{ i: 0, op: "target", v: [2, 0, 3] }, { i: 150, op: "mode", v: "fly" }, { i: 150, op: "alt", v: 0.5 }, { i: 150, op: "target", v: [-4, 0, 4] }, { i: 300, op: "poke", c: 0, v: rv(2) }, { i: 400, op: "mode", v: "walk" }, { i: 480, op: "target", v: [0, 0, -3] }];
  runCase("syn_winged", SYN.winged, { ground: sine, ceil: { kind: "sine", a: 0.2, fx: 0.7, b: 0.55, fz: 0.5 }, start: [0.1, 0.4], yaw: -1.2, S: { gait: "tetrapod" } }, script, 600, 1 / 60, 10);
}

// ---------- the small pieces on their own ----------
{
  const Q = rng(777), q = (m) => (Q() * 2 - 1) * m, v3 = (m) => new V3(q(m), q(m), q(m));
  // IK
  const two = [], fab = [];
  for (let i = 0; i < 60; i++) {
    const root = v3(1), target = v3(i % 5 === 0 ? 4 : 1.2), l1 = 0.2 + Q(), l2 = 0.2 + Q(), pole = i % 7 === 0 ? V3.prototype.clone.call(target).sub(root) : v3(1), knee = new V3(), end = new V3();
    IK.twoBone(root, target, l1, l2, pole, knee, end);
    two.push({ root: flat(root), target: flat(target), l1, l2, pole: flat(pole), knee: flat(knee), end: flat(end) });
  }
  for (let i = 0; i < 40; i++) {
    const n = 1 + (i % 5), lens = Array.from({ length: n }, () => 0.15 + Q() * 0.5), J = Array.from({ length: n + 1 }, () => v3(1)), J0 = J.flatMap(flat);
    const root = v3(1), target = v3(i % 4 === 0 ? 5 : 1), pole = v3(1), bias = i % 3 === 0 ? 0 : 0.12, out = [];
    for (let rep = 0; rep < 3; rep++) { IK.fabrik(J, lens, root, target, pole, bias); out.push(J.flatMap(flat)); }   // it starts from last frame's answer
    fab.push({ lens, J0, root: flat(root), target: flat(target), pole: flat(pole), bias, out });
  }
  // gaits
  const swing = [];
  for (const set of ["horse", "cat", "strider"]) for (const which of ["slow", "fast"]) for (const rows of [1, 2, 3]) for (let row = 0; row <= rows; row++) for (const side of [1, -1]) for (let k = 0; k < 9; k++) {
    const phase = k === 8 ? Q() * 3 - 1 : k / 8; swing.push([set, which, rows, row, side, phase, Gaits.swing(Gaits.RUN[set][which], phase, row, side, rows)]);
  }
  const may = [];
  for (let i = 0; i < 80; i++) {
    const pairs = 2 + (i % 4), legs = []; for (let r = 0; r < pairs; r++) for (const side of [1, -1]) legs.push({ i: r, side, group: (r + (side > 0 ? 0 : 1)) % 2, stepping: Q() < 0.3 });
    for (const gait of ["alt", "tetrapod", "ripple", "wave", "free"]) may.push({ gait, legs: legs.map((L) => [L.i, L.side, L.group, L.stepping ? 1 : 0]), out: legs.map((L) => (Gaits.mayStep(gait, L, legs) ? 1 : 0)) });
  }
  const pick = []; for (const set of ["horse", "cat", "strider"]) for (const v of [0, 1.5, 1.51, 2.2, 2.21, 2.4, 2.5, 3.2, 3.21, 3.6, 3.61, 4, 4.01, 9]) { const g = Gaits.pick(Gaits.RUN[set], v); pick.push([set, v, g ? (g === Gaits.RUN[set].slow ? 1 : 2) : 0]); }
  const sets = {}; for (const set of ["horse", "cat", "strider"]) { const r = Gaits.RUN[set]; sets[set] = { walkBelow: r.walkBelow, fastAbove: r.fastAbove, slowAt: r.slowAt, fastAt: r.fastAt, slow: { ...r.slow, offset: undefined }, fast: { ...r.fast, offset: undefined } }; }
  // surface
  const H = groundOf(sine);
  const towers = [{ x: 0, z: 5, profile: [[2.2, -1], [2.2, 3], [1.6, 3], [1.6, 9]] }, { x: 4, z: 0, profile: [[1.2, -1], [1.1, 2], [0.9, 3.5]] }], walls = [{ x0: -4, z0: 1.5, x1: -1.5, z1: 2.5, t: 0.3, y0: -1, y1: 1.1 }, { x0: 2, z0: 2, x1: 2, z1: 2, t: 0.2, y0: 0, y1: 1 }];
  const worlds = { world: Surface.world(H, towers, { walls }), ground: Surface.heightfield(H), tower: Surface.tower(towers[1]), wall: Surface.wall(walls[0]), groundOnly: Surface.world(H, towers, { walls }).groundOnly(), soft: Surface.world(H, towers, { walls, soft: 0.4, cull: 1.5 }) };
  const pts = [];
  for (let i = 0; i < 400; i++) pts.push([q(6), -1.5 + Q() * 11, q(3) + 3]);
  // on and near edges, on the axis, inside
  pts.push([0, 9, 5], [0, 4, 5], [2.2, 1, 5], [2.2 + 1e-9, 1, 5], [1.9, 3, 5], [1.6, 3, 5], [0, -3, 5], [4, 3.5, 0], [4, 1, 0], [5.15, 0.5, 0], [-2.75, 1.1, 2], [-2.75, 0.5, 2], [-2.75, 1.5, 2], [-4.5, 0.2, 1.2], [2, 0.5, 2], [2.3, 0.5, 2.1], [30, 2, 30]);
  const surf = {};
  for (const [k, W] of Object.entries(worlds)) surf[k] = pts.map((p) => { const s = W.sample(p[0], p[1], p[2], { d: 0, nx: 0, ny: 0, nz: 0 }), s2 = [s.d, s.nx, s.ny, s.nz], o = W.project(p[0], p[1], p[2], { x: 0, y: 0, z: 0 }); return [...s2, o.x, o.y, o.z]; });
  // the skeleton's own helpers
  const sk = Skeleton.create(2, 3, [{ kind: "leg", seg: 0, side: 1, i: 0, src: 0, bones: 3 }, { kind: "wing", seg: 1, side: -1, i: 1, src: 2, bones: 2 }]);
  const g = sk.segs[1]; g.o = { x: 1, y: 2, z: 3 }; g.x = { x: 0, y: 0, z: -1 }; g.y = { x: 0, y: 1, z: 0 }; g.z = { x: 1, y: 0, z: 0 };
  const skel = { matrix: Skeleton.matrix(g), toWorld: flat(Skeleton.toWorld(g, 0.3, -0.2, 0.7)), check0: Skeleton.check(sk) };
  g.x = { x: 0, y: 0.2, z: -1 }; skel.check1 = Skeleton.check(sk); sk.chunks[2].r = 0; sk.limbs[1].joints[1].x = NaN; sk.v = 2; skel.check2 = Skeleton.check(sk);
  fs.writeFileSync(path.join(OUT, "pieces.json"), JSON.stringify({ seed: 777, ik: { two, fab }, gaits: { swing, may, pick, sets }, surface: { ground: sine, towers, walls, soft: { soft: 0.4, cull: 1.5 }, pts, out: surf }, skel }));
  console.log("pieces.json", (fs.statSync(path.join(OUT, "pieces.json")).size / 1024).toFixed(0) + " KB");
}
// ---------- species rigs: the def a sheet stands up as ----------
{
  const out = {};
  for (const key of Object.keys(SpeciesRig.PLANS)) {
    const plan = SpeciesRig.PLANS[key], def = SpeciesRig.def(plan, parts), d = stripDef(def);
    // the lift closure, sampled; the leg art's joint and tip
    const lifts = []; const e0 = def.segs[0].parts[0]; for (let i = 0; i < 12; i++) { const sx = 140 + i * 10, sy = 40 + i * 37; lifts.push([sx, sy, e0.lift(sx, sy)]); }
    out[key] = { def: d, lifts, k: e0.k, partIds: def.segs.map((sg) => sg.parts.map((e) => e.id + (e.mirror ? "*" : ""))) };
  }
  const sheets = [...new Set(Object.values(SpeciesRig.PLANS).map((p) => p.sheet))];
  const quad = { plain: stripDef(SpeciesRig.quad(parts, {})), segmented: stripDef(SpeciesRig.quad(parts, { segmented: true })) };
  const ids = ["P024", "P523", "P353", "P619", "P355", "P396", "P183", "P128", "P245", "P187", "P444"];
  const lib = parts.filter((p) => sheets.includes(p.species) || ids.includes(p.id)).map((p) => ({ id: p.id, species: p.species, side: p.side, polys: PartLib.lines(p) }));
  fs.writeFileSync(path.join(OUT, "species_rig.json"), JSON.stringify({ plans: out, quad, parts: lib }));
  console.log("species_rig.json", (fs.statSync(path.join(OUT, "species_rig.json")).size / 1024).toFixed(0) + " KB", Object.entries(out).map(([k, v]) => k + ":" + v.def.segs.length + "segs/" + v.def.segs.reduce((n, s) => n + s.legs.length, 0) + "legs").join(" "));
}
