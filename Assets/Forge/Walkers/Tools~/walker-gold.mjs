// Forge.Walkers: golden data from the web's own JavaScript run in Node, and the polylines the kit data cannot give back.
//
//   node walker-gold.mjs <interactions_library repo> <Assets/Forge/Data> <gold out dir> [<Assets/Forge/Walkers/Resources/ForgeWalkerPolys.json>]
//
// Writes <gold>/lines.json (PartLib.lines of every kit part) and <gold>/walkers.json (for every walker of the roster: its def, its cut leg
// and wing drawings, its body pieces made solid, and after 150 frames of walking its skeleton, its limb lines and its legs' posed solids),
// which Harness.cs (beside this file) checks the C# against; and, when the fourth argument is given, the overrides file WalkerKit reads.
// Run it again after the kit's drawings or the web's walker code change. Nothing in the repo is changed. No dependencies.
import fs from "node:fs"; import vm from "node:vm"; import path from "node:path"; import { pathToFileURL } from "node:url";
const REPO = process.argv[2], DATA = process.argv[3], OUT = process.argv[4], OVER = process.argv[5];
globalThis.window = globalThis;
globalThis.localStorage = { getItem: () => null, setItem() {} };
const run = (f) => vm.runInThisContext(fs.readFileSync(path.join(REPO, f), "utf8"), { filename: f });
run("packages/core/vendor/delaunator.min.js"); if (!globalThis.Delaunator) throw new Error("no Delaunator");
for (const f of ["packages/motion/ik.js", "packages/motion/gaits.js", "packages/parts/limb-art.js", "packages/parts/part-lib.js", "packages/motion/species-rig.js", "packages/motion/skeleton.js",
  "packages/core/surface.js", "packages/motion/creature-body.js", "packages/parts/part-solid.js", "packages/motion/skin-leg.js", "packages/ecology/ecology-walkers.js", "packages/maw/ecology-maw.js"]) run(f);
const { KitLook } = await import(pathToFileURL(path.join(REPO, "packages/motion/looks.js")).href);
const all = JSON.parse(fs.readFileSync(path.join(REPO, "packages/kit/data/creature-parts.json"), "utf8"));
PartLib.add(all);
const byId = new Map(all.map((p) => [p.id, p]));

// ---- 1. PartLib.lines for every part, and which of them the Unity kit strokes cannot give back ----
const U = new Map(); for (const f of fs.readdirSync(path.join(DATA, "kit/parts"))) { const j = JSON.parse(fs.readFileSync(path.join(DATA, "kit/parts", f), "utf8")); for (const p of j.parts) U.set(p.id, p); }
const r1 = (v) => Math.round(v * 10) / 10, r2 = (v) => Math.round(v * 100) / 100;
// as WalkerKit.FromStrokes does it: back to the sheet point as the svg wrote it (two decimals at most), then PartLib's rounding
const fromStrokes = (u) => { const ox = r1(u.ox), oy = r1(u.oy), out = []; for (const s of u.strokes) { const o = []; for (let i = 0; i + 1 < s.pts.length; i += 2) o.push(r1(r2(r2(s.pts[i]) + ox)), r1(r2(r2(s.pts[i + 1]) + oy))); if (s.closed) o.push(o[0], o[1]); if (o.length >= 4) out.push(o); } return out; };
const same = (a, b) => a.length === b.length && a.every((pl, i) => pl.length === b[i].length && pl.every((v, j) => v === b[i][j]));
const differs = []; let oneDec = 0;
for (const p of all) { const u = U.get(p.id); if (!u || !same(PartLib.lines(p), fromStrokes(u))) differs.push(p.id); if (r1(p.ox) === p.ox && r1(p.oy) === p.oy && r1(p.w) === p.w && r1(p.h) === p.h) oneDec++; }
fs.writeFileSync(path.join(OUT, "lines.json"), JSON.stringify({ parts: all.map((p) => ({ id: p.id, species: p.species, side: p.side, w: p.w, h: p.h, ox: p.ox, oy: p.oy, polys: PartLib.lines(p) })) }));
console.log("parts", all.length, "strokes give PartLib.lines exactly:", all.length - differs.length, "differ:", differs.length, "| w,h,ox,oy with one decimal:", oneDec);

// ---- the roster ----
const P = SpeciesRig.PLANS;
const MAWS = {}; const mawDef = (bodyKey) => { const M = EcologyMaw.create({ parts: all, KitLook, design: false }); EcologyMaw.bodyFrom(M, bodyKey); EcologyMaw.standAlone(M); MAWS[bodyKey] = M; return M.def; };
const ROSTER = [
  ["pincer", () => SpeciesRig.def(P.pincer, all)], ["puffer", () => SpeciesRig.def(P.puffer, all)], ["strider", () => SpeciesRig.def(P.strider, all)],
  ["centiwyrm", () => SpeciesRig.def(P.centiwyrm, all)], ["lancer", () => SpeciesRig.def(P.lancer, all)], ["leech", () => SpeciesRig.def(P.leech, all)],
  ["quad", () => SpeciesRig.quad(all)], ["quad-seg", () => SpeciesRig.quad(all, { segmented: true })],
  ["maw", () => mawDef("serpent")], ["maw-wraith", () => mawDef("wraith")],
];
// the parts a walker of the roster reads (for the overrides file)
const used = new Set();
const sheets = new Set(ROSTER.map(([k]) => P[k] && P[k].sheet).filter(Boolean)); for (const p of all) if (sheets.has(p.species)) used.add(p.id);
for (const id of ["P024", "P523", "P353", "P619", "P355", "P396", "P183", "P128", "P245", "P187", "P444"]) used.add(id);

const samp = (n, k = 16) => { const o = []; for (let j = 0; j < k; j++) o.push(Math.floor(j * (n - 1) / Math.max(1, k - 1))); return [...new Set(o)].filter((i) => i >= 0); };
const sum = (a) => { let s = 0; for (const v of a) s += v; return s; }, asum = (a) => { let s = 0; for (const v of a) s += Math.abs(v); return s; };
const chk = (I) => { let s = 0; for (let i = 0; i < I.length; i++) s += I[i] * ((i % 7) + 1); return s; };
const slim = (def) => JSON.parse(JSON.stringify(def, (k, v) => (k === "artObj" || k === "row" || k === "artPolys" ? undefined : k === "polys" ? { n: v.length, len: v.reduce((s, pl) => s + pl.length, 0), sum: v.reduce((s, pl) => s + sum(pl), 0) } : v)));
const gold = {};
for (const [key, make] of ROSTER) {
  const def = make(), g = (gold[key] = { def: slim(def) });
  for (const sd of def.segs) for (const e of sd.parts || []) if (e.id) used.add(e.id);
  // the art: each leg's cut drawing, each wing's
  g.legs = []; def.segs.forEach((sd, si) => sd.legs.forEach((ld, li) => g.legs.push({ seg: si, src: li, L: ld.artObj.L, bones: ld.artObj.bones, faceUp: !!ld.faceUp, kind: ld.artObj.src.parts ? "parts" : "spine", spine: ld.artObj.src.spine || null })));
  const body = new CreatureBody(def, { H: () => 0, S: { speed: 1, stride: 1, lift: 1, height: 1, gait: "alt" }, start: { x: 0, z: 0 }, yaw: 0 });
  const T = EcologyWalkers.kit.T, look = new KitLook(T, EcologyWalkers.kit.NOWHERE, def, body.skel, {});
  g.wings = look.limbArt.map((A, i) => (A && A.art && body.skel.limbs[i].kind !== "leg" ? { limb: i, L: A.art.L, bones: A.art.bones, len: A.len, faceUp: !!A.faceUp } : null)).filter(Boolean);
  g.pieceLineVerts = look.groups.map((grp) => grp.children[0].geometry.attributes.position.count);
  g.pieceLineSum = look.groups.map((grp) => asum(grp.children[0].geometry.attributes.position.array));
  { const th = look.groups.map((grp) => EcologyWalkers.kit.thin(grp.children[0].geometry.attributes.position.array, 0.005)); g.thinVerts = th.map((a) => a.length / 3); g.thinSum = th.map((a) => asum(a)); }   // as the Specimen page thins them
  // the body pieces made solid
  const S = EcologyWalkers.solidDef(def);
  g.solid = { parts: S.parts, made: S.made, tris: S.tris, segs: S.segs.map((m) => (m ? { n: m.pos.length / 3, idx: m.idx.length, chk: chk(m.idx), posSum: sum(m.pos), posAbs: asum(m.pos), nrmSum: sum(m.nrm), nrmAbs: asum(m.nrm), si: samp(m.pos.length / 3), sp: samp(m.pos.length / 3).map((i) => [m.pos[i * 3], m.pos[i * 3 + 1], m.pos[i * 3 + 2], m.nrm[i * 3], m.nrm[i * 3 + 1], m.nrm[i * 3 + 2]]) } : null)) };
  // walk it: 150 frames toward a point, a shove on the way
  body.target.set(1.5, 0, 4);
  for (let f = 0; f < 150; f++) { if (f === 60) body.poke(0, { x: 1.2, y: 0.8, z: 0 }); body.step(1 / 60); }
  look.update(body.skel);
  const sk = body.skel;
  g.skel = { segs: sk.segs.map((s) => [s.o.x, s.o.y, s.o.z, s.x.x, s.x.y, s.x.z, s.y.x, s.y.y, s.y.z, s.z.x, s.z.y, s.z.z]), limbs: sk.limbs.map((L) => ({ kind: L.kind, seg: L.seg, side: L.side, src: L.src, plane: [L.plane.x, L.plane.y, L.plane.z], joints: L.joints.map((j) => [j.x, j.y, j.z]) })) };
  g.limbLineVerts = look.limbs.geometry.drawRange.count; g.limbLineSum = asum(look.pos.subarray(0, look.limbs.geometry.drawRange.count * 3));
  // the legs, solid: bake and pose
  const holder = {}, posed = []; EcologyWalkers.legSolids(holder, def, sk, (m) => posed.push(m));
  g.bakes = []; let pi = 0;
  sk.limbs.forEach((L, li) => { if (L.kind !== "leg") return; const B = holder.legBakes.get(L.seg + ":" + L.src); if (!B) { g.bakes.push({ limb: li, none: true }); return; }
    const m = posed[pi++], si = samp(B.n, 20);
    g.bakes.push({ limb: li, n: B.n, idx: B.I.length, chk: chk(B.I), starts: B.starts, Ls: B.Ls, L: B.L, hmax: B.hmax, recAbs: asum(B.rec), dnSum: sum(B.dn), wSum: sum(B.w),
      posSum: sum(m.pos), posAbs: asum(m.pos), nrmSum: sum(m.nrm), si, sp: si.map((i) => [m.pos[i * 3], m.pos[i * 3 + 1], m.pos[i * 3 + 2], m.nrm[i * 3], m.nrm[i * 3 + 1], m.nrm[i * 3 + 2]]) }); });
  console.log(key.padEnd(11), "segs", def.segs.length, "legs", body.legs.length, "arms", body.arms.length, "solid", S.made + "/" + S.parts, S.tris + " tris", "bakes", g.bakes.filter((b) => !b.none).length, "line verts", sum(g.pieceLineVerts), "+", g.limbLineVerts);
}
// the Maw reads more parts than its rows (leg donors); take every part it asked PartLib for
for (const k in MAWS) for (const sd of MAWS[k].def.segs) { for (const ld of sd.legs) for (const id of String(ld.part || "").split("+")) if (byId.has(id)) used.add(id); for (const a of sd.arms || []) { const id = String(a.art || "").replace(/^MAW-/, ""); if (byId.has(id)) used.add(id); } }
fs.writeFileSync(path.join(OUT, "walkers.json"), JSON.stringify(gold));

// ---- the overrides: PartLib.lines of the roster's parts that the kit strokes cannot give back (drawn with curves: the kit samples them 10 steps, PartLib 8) ----
const over = [...used].filter((id) => differs.includes(id)).sort(), seen = new Map(), rows = [];
for (const id of over) { const polys = PartLib.lines(byId.get(id)), key = JSON.stringify(polys); if (seen.has(key)) rows.push({ id, same: seen.get(key) }); else { seen.set(key, id); rows.push({ id, polys }); } }
const approx = differs.filter((id) => !used.has(id)).sort();
const text = JSON.stringify({ version: 1, kind: "walker-polys", source: "packages/parts/part-lib.js (PartLib.lines) over packages/kit/data/creature-parts.json",
  about: "PartLib.lines(part) for the walker roster's parts that are drawn with curves. The kit data (Data/kit/parts) samples a curve in 10 steps, PartLib in 8, so these cannot be rebuilt from its strokes. 'same': the polys of another id here. 'approx': other parts with curves, not held here: their lines from the kit strokes are close, not equal.",
  parts: rows, approx });
if (OVER) fs.writeFileSync(OVER, text);
console.log("roster reads", used.size, "parts; overrides", rows.length, "(" + rows.filter((r) => r.polys).length + " drawings,", Math.round(text.length / 1024) + " KB); other parts with curves:", approx.length);
