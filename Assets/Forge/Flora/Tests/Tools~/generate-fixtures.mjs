#!/usr/bin/env node
// Golden fixtures for Forge.Flora.Logic: the web's own scripts (packages/flora/flora-grow.js, flora-gpu.js, flora-planting.js,
// flora-forest.js), run in Node as they are, and what they produce written down for the C# port to match.
//
//   node "Assets/Forge/Flora/Tests/Tools~/generate-fixtures.mjs" --repo <interactions_library root> [--out <Fixtures dir>]
//
// flora_golden.json
//   plants[]     every preset x seeds 1, 2, 7: the counts (lines, segments, leaf lines, limb lines, frames, limbs, limb points, fills),
//                wide, tall, the bounds, whole-plant sums of the line points, a sample of the lines (points, plane, kind) and of the
//                limbs, and at each level of detail the sizes of the geometry FloraGPU builds
//   short[]      colonize presets with few points and few steps (growth is the one place a difference could feed on itself): same record
//   plantings[]  FloraPlanting.stand of the four starting plantings: how many stand, how many recipes, a sample of the records
//   forests[]    FloraForest.compose of the wood and the redwood forest at the page's numbers: the same
import fs from "node:fs";
import path from "node:path";
import vm from "node:vm";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const flag = (n, d) => { const i = args.indexOf(n); return i < 0 ? d : args[i + 1]; };
const repo = path.resolve(flag("--repo", path.join(here, "..", "..", "..", "..", "..", "..", "interactions_library")));
const out = path.resolve(flag("--out", path.join(here, "..", "Fixtures")));

const window = {};
const ctx = vm.createContext({ window, console, Math, JSON, Float32Array, Uint8Array, Uint32Array, Array, Object, Set, Map, Number, String, performance });
for (const f of ["packages/kit/data/kit-plant-parts.js", "packages/flora/flora-grow.js", "packages/flora/flora-gpu.js", "packages/flora/flora-planting.js", "packages/flora/flora-forest.js"])
  vm.runInContext(fs.readFileSync(path.join(repo, f), "utf8"), ctx, { filename: f });
const FG = window.FloraGrow, GPU = window.FloraGPU, FP = window.FloraPlanting, FF = window.FloraForest;

const point = (def, i, j) => { const a = def.lines[i], u = a[j * 2], w = a[j * 2 + 1], F = def.frame, q = i * 9; return F ? [F[q] + u * F[q + 3] + w * F[q + 6], F[q + 1] + u * F[q + 4] + w * F[q + 7], F[q + 2] + u * F[q + 5] + w * F[q + 8]] : [u, w, 0]; };
function record(recipe, extra) {
  const t0 = performance.now(), def = FG.grow(recipe), ms = performance.now() - t0, n = def.lines.length;
  const b = [1e9, 1e9, 1e9, -1e9, -1e9, -1e9]; let sx = 0, sy = 0, sa = 0, pts = 0, fills = 0;
  for (let i = 0; i < n; i++) { const a = def.lines[i], m = a.length / 2;
    for (let j = 0; j < m; j++) { const p = point(def, i, j); for (let k = 0; k < 3; k++) { b[k] = Math.min(b[k], p[k]); b[k + 3] = Math.max(b[k + 3], p[k]); } sx += a[j * 2]; sy += a[j * 2 + 1]; sa += Math.abs(a[j * 2]) + Math.abs(a[j * 2 + 1]); pts++; }
    if (def.leafLine[i] && m >= 4) { const p0 = point(def, i, 0), p1 = point(def, i, m - 1); if (Math.hypot(p0[0] - p1[0], p0[1] - p1[1], p0[2] - p1[2]) < 3) fills++; } }
  for (const M of def.limbs || []) for (let j = 0; j + 4 < M.length; j += 5) for (let k = 0; k < 3; k++) { b[k] = Math.min(b[k], M[j + k]); b[k + 3] = Math.max(b[k + 3], M[j + k]); }
  const stride = Math.max(1, Math.floor(n / 24)), lines = [];
  for (let i = 0; i < n; i += stride) { const a = def.lines[i], m = a.length / 2, head = Math.min(m, 12);
    lines.push({ i, n: m, pts: a.slice(0, head * 2), last: [a[m * 2 - 2], a[m * 2 - 1]], frame: def.frame ? Array.from(def.frame.subarray(i * 9, i * 9 + 9)) : null, still: def.still ? def.still[i] : 0, leaf: def.leafLine[i] }); }
  const L = def.limbs || [], limbs = [];
  for (const i of [...new Set([0, Math.floor(L.length / 2), L.length - 1])]) if (i >= 0 && i < L.length) limbs.push({ i, n: L[i].length / 5, pts: Array.from(L[i].subarray(0, Math.min(L[i].length, 60))) });
  const geo = GPU.geometry(def), levels = geo ? geo.map((g) => ({ lines: g.lines.length / 9, fills: g.fills.length / 9, tube: g.tube.length / 7, idx: g.idx.length })) : null;
  const still = def.still ? Array.from(def.still) : [];
  return Object.assign({ key: recipe.key, seed: recipe.seed, method: recipe.method, ms: +ms.toFixed(2), flat: !def.frame,
    lines: n, segs: def.segs, points: pts, leafLines: def.leafLine.reduce((s, v) => s + v, 0), limbLines: still.filter((v) => v === 1).length, frames: still.filter((v) => v === 2).length,
    limbs: L.length, limbPoints: L.reduce((s, m) => s + m.length / 5, 0), fills, wide: def.wide, tall: def.tall, bounds: b, sumX: sx, sumY: sy, sumAbs: sa, sample: lines, limbSample: limbs, levels }, extra || {});
}
const clone = (o) => JSON.parse(JSON.stringify(o));

const plants = [];
for (const p of FG.PRESETS) for (const seed of [1, 2, 7]) { const r = clone(p); r.seed = seed; plants.push(record(r)); }
// short runs of the colonised trees: few points, big steps
const short = [];
for (const key of ["grown-oak", "grown-umbrella", "grown-cypress", "wood-tree"]) for (const seed of [1, 3]) { const r = clone(FG.PRESETS.find((p) => p.key === key)); r.seed = seed; r.points = 40; r.step = 0.06; r.kill = 0.09; short.push(record(r, { points40: true })); }

const standRec = (s) => ({ key: s.def.key, x: s.x, y: s.y, size: s.size, yaw: s.yaw, phase: s.phase, delay: s.delay, sway: s.sway, dz: s.dz || 0, tint: s.tint });
const sampleList = (list) => { const st = Math.max(1, Math.floor(list.length / 40)), o = []; for (let i = 0; i < list.length; i += st) o.push(Object.assign({ i }, standRec(list[i]))); return o; };
const sums = (list) => ({ x: list.reduce((s, p) => s + p.x, 0), y: list.reduce((s, p) => s + p.y, 0), size: list.reduce((s, p) => s + p.size, 0) });
const plantings = FP.PRESETS.map((P) => { const s = FP.stand(P, { W: 520, H: 400, U: 75 }); return { id: P.id, W: 520, H: 400, U: 75, count: s.count, kinds: s.kinds, sums: sums(s.list), sample: sampleList(s.list) }; });
const forests = [["wood", 7], ["redwood", 7], ["wood", 3]].map(([kind, seed]) => { const s = FF.compose(kind, { W: 520, H: 400, U: 75, seed, trees: 46, under: 160 });
  return { kind, seed, W: 520, H: 400, U: 75, trees: 46, under: 160, count: s.list.length, treeCount: s.trees.length, kinds: s.kinds, first: s.first.key, sums: sums(s.list), sample: sampleList(s.list) }; });

fs.mkdirSync(out, { recursive: true });
const text = JSON.stringify({ version: 1, kind: "flora-golden", made: "node " + process.version + " " + process.arch, plants, short, plantings, forests });
fs.writeFileSync(path.join(out, "flora_golden.json"), text + "\n");
console.log("flora_golden.json  " + (text.length / 1024).toFixed(0) + " KB: " + plants.length + " plants, " + short.length + " short runs, " + plantings.length + " plantings, " + forests.length + " forests");
const by = {}; for (const p of plants) (by[p.method] = by[p.method] || []).push(p.ms);
for (const m of Object.keys(by)) console.log("  " + m.padEnd(12) + by[m].length + " grown, " + (by[m].reduce((a, b) => a + b, 0) / by[m].length).toFixed(1) + " ms each in Node (max " + Math.max(...by[m]).toFixed(1) + ")");
