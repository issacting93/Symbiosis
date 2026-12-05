#!/usr/bin/env node
// Golden fixtures for Forge.Spire.Logic: the web's own tower code, run in Node, recorded.
//
//   node generate-fixtures.mjs --repo <interactions_library> [--data <Assets/Forge/Data>] [--out <Fixtures dir>]
//
// Loads, unchanged: packages/core/vendor/delaunator.min.js, packages/core/kit-utils.js, packages/kit/creature-arch.js,
// packages/parts/part-solid.js, packages/city/spire-generator.js, packages/city/creature-spire.js, packages/city/spire-solid.js.
// The kit is the one Unity reads (Data/spire/spire-kit.json, written by tools/unity-export/export-spire.mjs): each part's polylines are
// handed to CreatureArch.load as an svg of M / L paths, so the web code and the C# port start from the very same numbers (the export
// rounds the drawings to 0.001 sheet px).
//
// For each of the nine forms and each seed: the genome (SpireGenerator.newGenome over ForgeKit.pools of every part), the layout
// (CreatureSpire.layout: every list's size, every item), the line build (buildSpireGL2: segment count, sums, sampled segments, the
// lathed body), the same at detail 3, and for the solid seeds the solid build (SpireSolid.sink({ detail: 0.6 }) with line detail 3, as
// World Scene builds its solid towers): counts, sums, sampled vertices and triangles.
// Writes spire_golden.json. Numbers from Float32Arrays are written to 9 significant digits.
import fs from "node:fs";
import path from "node:path";
import vm from "node:vm";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const flag = (n, d) => { const i = args.indexOf(n); return i < 0 ? d : args[i + 1]; };
const repo = path.resolve(flag("--repo", path.join(here, "../../../../../../../interactions_library")));
const data = path.resolve(flag("--data", path.join(here, "../../../Data")));
const out = path.resolve(flag("--out", path.join(here, "../Fixtures")));

const kit = JSON.parse(fs.readFileSync(path.join(data, "spire", "spire-kit.json"), "utf8"));
// every part as creature-parts.json would carry it; a skipped part keeps a mask so CreatureArch skips it again
const list = kit.parts.map((p) => ({ id: p.id, species: p.species, side: p.side, w: p.w, h: p.h, defs: p.skip ? "<mask/>" : "",
  svg: '<g transform="translate(0 0)">' + p.polys.map((pl) => '<path d="' + "M" + pl.pts.map((v, i) => (i && i % 2 === 0 ? "L" : " ") + v).join("") + '"' + (pl.color ? ' stroke="' + pl.color + '"' : "") + "/>").join("") + "</g>" }));

globalThis.window = globalThis;
globalThis.fetch = async () => ({ json: async () => list });
const quietLog = console.log; console.log = () => {};
for (const f of ["packages/core/vendor/delaunator.min.js", "packages/core/kit-utils.js", "packages/kit/creature-arch.js", "packages/parts/part-solid.js", "packages/city/spire-generator.js", "packages/city/creature-spire.js", "packages/city/spire-solid.js"])
  vm.runInThisContext(fs.readFileSync(path.join(repo, f), "utf8"), { filename: f });
await CreatureArch.load("x");
console.log = quietLog;

// the svg round trip must give back the kit's own numbers
{ let bad = 0, n = 0;
  for (const p of kit.parts) { if (p.skip) continue; const q = CreatureArch.byId[p.id]; if (!q || q.polys.length !== p.polys.length) { bad++; continue; }
    p.polys.forEach((pl, i) => { const a = q.polys[i]; if (a.length * 2 !== pl.pts.length || (a.color || "") !== pl.color) { bad++; return; } for (let k = 0; k < a.length; k++) { n++; if (a[k][0] !== pl.pts[k * 2] || a[k][1] !== pl.pts[k * 2 + 1]) bad++; } }); }
  if (bad) throw new Error("generate-fixtures: " + bad + " kit numbers did not survive the svg round trip");
  console.log("kit: " + CreatureArch.parts.length + " parts drawn, " + n + " points identical to spire-kit.json"); }

const pool = ForgeKit.pools(ForgeKit.tagRoles(list));
const FORMS = kit.forms, SEEDS = [1, 7, 20261204], SOLID_SEEDS = [1, 7];
const f9 = (v) => +Math.fround(v).toPrecision(9);
const sample = (arr, width, want) => { const n = arr.length / width, stride = Math.max(1, Math.floor(n / want)), o = []; for (let i = 0; i < n; i += stride) for (let k = 0; k < width; k++) o.push(f9(arr[i * width + k])); return { stride, v: o }; };
const sumAbs = (arr) => { let s = 0; for (let i = 0; i < arr.length; i++) s += Math.abs(arr[i]); return s; };
const sumInt = (arr) => { let s = 0; for (let i = 0; i < arr.length; i++) s = (s + arr[i] * ((i % 7) + 1)) % 1000000007; return s; };

function linesOf(b) {
  const L = b.lines, O = b.occluder;
  return { segments: L.positions.length / 6, sumAbs: sumAbs(L.positions), sumCol: sumAbs(L.colors), pos: sample(L.positions, 6, 160), col: sample(L.colors, 6, 160),
    top: b.top, reach: b.reach, crownY: b.crownY, stats: b.stats,
    body: { verts: O.positions.length / 3, indices: O.indices.length, indexSum: sumInt(O.indices), sumAbs: sumAbs(O.positions), sumUv: sumAbs(O.uv), pos: sample(O.positions, 3, 120), nrm: sample(O.normals, 3, 120), uv: sample(O.uv, 2, 120) } };
}

const cases = [];
for (const form of FORMS) for (const seed of SEEDS) {
  const g = SpireGenerator.newGenome(form, seed, pool);
  const L = CreatureSpire.layout(g);
  const rec = { form, seed, genome: JSON.parse(JSON.stringify(g)) };
  rec.layout = { items: L.items.length, bands: L.bands.length, rails: L.rails.length, wraps: L.wraps.length, drops: L.drops.length, solids: L.solids.length, profiles: L.profiles.length, arches: L.arches.length, planes: L.planes.length, boxes: L.boxes.length,
    top: L.top, reach: L.reach, crownY: L.crownY, coreHalf: L.coreHalf,
    itemParts: L.items.map((it) => it.p.id), itemSecs: L.items.map((it) => it.sec), itemMirror: L.items.map((it) => (it.mirror ? 1 : 0)),
    itemNums: L.items.flatMap((it) => [it.x, it.y, it.s, it.rot, it.op]),
    railNums: L.rails.flatMap((r) => [r.y, r.r, r.w]), solidNums: L.solids.flatMap((s) => [s.y0, s.y1, s.r0, s.r1]),
    wrapParts: L.wraps.map((w) => w.p.id), wrapNums: L.wraps.flatMap((w) => [w.y, w.r, w.s]),
    bandNums: L.bands.flatMap((b) => [b.yTop, b.yBot, b.half, b.rOut == null ? -1 : b.rOut]), bandCornice: L.bands.map((b) => (b.cornice ? b.cornice.id : "")),
    profileNums: L.profiles.flatMap((p) => [p.k, p.w, p.pts.length, ...p.pts.flat()]), archNums: L.arches.flatMap((a) => [a.r, a.n, a.w, a.pts.length, ...a.pts.flat()]) };
  let t0 = performance.now();
  rec.lines = linesOf(CreatureSpire.buildSpireGL2(g, {})); rec.lines.ms = +(performance.now() - t0).toFixed(2);
  rec.lines3 = linesOf(CreatureSpire.buildSpireGL2(g, { detail: 3 })); delete rec.lines3.body;
  if (SOLID_SEEDS.includes(seed)) {
    t0 = performance.now();
    const b = CreatureSpire.buildSpireGL2(g, { detail: 3, solid: SpireSolid.sink({ detail: 0.6 }) }), m = b.solid, ms = performance.now() - t0;
    const tri = []; const nt = m.indices.length / 3, st = Math.max(1, Math.floor(nt / 200)); for (let i = 0; i < nt; i += st) tri.push(m.indices[i * 3], m.indices[i * 3 + 1], m.indices[i * 3 + 2]);
    rec.solid = { ms: +ms.toFixed(1), segments: b.lines.positions.length / 6, lineSum: sumAbs(b.lines.positions),
      parts: m.stats.parts, bakes: m.stats.bakes, tris: m.stats.tris, verts: m.stats.verts, holes: m.stats.holes, panes: m.stats.panes,
      bySec: Object.keys(m.stats.bySec).map((k) => ({ sec: k, parts: m.stats.bySec[k].parts, tris: m.stats.bySec[k].tris })),
      indexSum: sumInt(m.indices), triStride: st, tri,
      sumPos: sumAbs(m.positions), sumAo: sumAbs(m.ao), sumThin: sumAbs(m.thin), sumJoin: sumAbs(m.join), sumSec: sumInt(m.sec),
      pos: sample(m.positions, 3, 240), nrm: sample(m.normals, 3, 240), ao: sample(m.ao, 1, 240), thin: sample(m.thin, 1, 240), blend: sample(m.blend, 3, 240), join: sample(m.join, 1, 240),
      solidLines: m.lines.length / 6, solidLineSum: sumAbs(m.lines), lines: sample(m.lines, 6, 160) };
  }
  cases.push(rec);
  console.log(form.padEnd(11) + String(seed).padStart(9) + "  items " + String(L.items.length).padStart(3) + "  segments " + String(rec.lines.segments).padStart(6) + " (detail 3: " + String(rec.lines3.segments).padStart(6) + ")  " + rec.lines.ms + " ms" +
    (rec.solid ? "  solid: " + rec.solid.parts + " parts, " + rec.solid.bakes + " bakes, " + rec.solid.tris + " tris, " + rec.solid.ms + " ms" : ""));
}

// Fixed2 (JS +x.toFixed(2)) on awkward values, and the seed-0 stream
const fixed2 = []; { const R = ForgeKit.rng(99); for (let i = 0; i < 400; i++) { const x = i < 200 ? R() * 1.5 : Math.round(R() * 150) / 100 + (i % 2 ? 0.005 : -0.005); fixed2.push(x, +x.toFixed(2)); } }
const zero = []; { const R = ForgeKit.rng(0); for (let i = 0; i < 8; i++) zero.push(R()); }

fs.mkdirSync(out, { recursive: true });
const text = JSON.stringify({ version: 1, about: "Forge.Spire golden fixtures: the web's creature-spire.js / spire-generator.js / spire-solid.js run in Node " + process.version + " (" + process.arch + ") over Data/spire/spire-kit.json", forms: FORMS, seeds: SEEDS, solidSeeds: SOLID_SEEDS, fixed2, zero, cases });
fs.writeFileSync(path.join(out, "spire_golden.json"), text + "\n");
console.log("spire_golden.json  " + (text.length / 1024).toFixed(0) + " KB, " + cases.length + " cases");
