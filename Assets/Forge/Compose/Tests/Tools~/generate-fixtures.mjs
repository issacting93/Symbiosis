// Makes Forge.Compose's golden fixtures: the web's own Compose and bloom code, run in a bare Node context, recorded as JSON.
//   node generate-fixtures.mjs <path to interactions_library> <path to Assets/Forge/Compose/Tests/Fixtures>
// (This folder's name ends in ~ so Unity does not import it.)
//
// What runs here is the web's code as it is: packages/ui/bloom.js, packages/kit/creature-cells.js, creature-catalog.js, mech-slots.js,
// packages/maw/game-ui.js's honeycomb table, and functions lifted by name out of the pages that own them (the Walker Bestiary's
// kitRecipe and breedMutant, Bestiary Forge's shuffleLayout and expand, compose-hex.html's ring). Two things are NOT the web's own
// and are marked MIRROR below: the bloom of blooms dealt on a Compose sheet design (the web deals it on Kit Mechs only), and the
// placements-to-rig manifest (the web's from-kit.mjs does it for a sheet as drawn; here for any placements). Both call the web's
// own Bloom.rank / CreatureCells / buildSpecies underneath.
import vm from "node:vm"; import fs from "node:fs"; import path from "node:path"; import { pathToFileURL } from "node:url";
const REPO = process.argv[2], OUT = process.argv[3];
const PK = path.join(REPO, "packages/");
const ctx = vm.createContext({ console, Math, JSON }); ctx.window = ctx;
const run = (f) => vm.runInContext(fs.readFileSync(PK + f, "utf8"), ctx, { filename: f });
for (const f of ["ui/bloom.js", "kit/creature-catalog.js", "kit/creature-cells.js", "kit/mech-slots.js", "parts/limb-art.js", "parts/part-lib.js"]) run(f);
const parts = JSON.parse(fs.readFileSync(PK + "kit/data/creature-parts.json", "utf8"));
const catalog = JSON.parse(fs.readFileSync(PK + "kit/data/creature-catalog.json", "utf8"));
ctx.fetch = async () => ({ json: async () => catalog });
await vm.runInContext("CreatureCatalog.load('x')", ctx);
const { Bloom, CreatureCells, CreatureCatalog, MechSlots, PartLib } = ctx;
PartLib.add(parts);
const plain = (o) => JSON.parse(JSON.stringify(o));
// a function's source out of a page: from "function name(" at the start of a line to the first line that is just "}"
function lift(file, name) {
  const src = fs.readFileSync(path.join(REPO, file), "utf8").split("\n"), a = src.findIndex((l) => l.startsWith("function " + name + "("));
  if (a < 0) throw new Error(name + " not in " + file);
  if (/\}\s*$/.test(src[a]) && !src[a].trimEnd().endsWith("{")) return src[a];
  const b = src.findIndex((l, i) => i > a && l === "}"); return src.slice(a, b + 1).join("\n");
}
const line = (file, start) => { const l = fs.readFileSync(path.join(REPO, file), "utf8").split("\n").find((x) => x.startsWith(start)); if (!l) throw new Error(start + " not in " + file); return l; };
const WB = "world/forges/walker-bestiary/index.html", BF = "world/forges/bestiary-forge/index.html";
vm.runInContext(lift(WB, "rng"), ctx);
const rng = ctx.rng;

const out = {};
// ---------- the kit as the tests read it ----------
out.parts = parts.map((p) => { const c = catalog.parts[p.id] || {}; return [p.id, p.species, p.side, p.w, p.h, p.ox, p.oy, c.feature || "", c.hidden || "", p.tw, p.bw]; });
out.sheets = Object.entries(catalog.sheets).map(([id, s]) => [id, s.order, s.family, s.hero || "", s.name]);

// ---------- Bloom ----------
out.layout = [];
for (const [n, cx, cy, opts] of [[6, 150, 125, { mode: "hex", cell: [96, 84] }], [18, 150, 125, { mode: "hex" }], [4, 20, 30, { mode: "hex", bounds: { w: 300, h: 250, pad: 6 } }],
  [7, 200, 200, {}], [8, 40, 300, { mode: "full", radius: 84, node: 78, bounds: { w: 640, h: 480, pad: 6, node: 84 } }], [5, 100, 100, { mode: "arc", dir: 180 }], [1, 10, 10, { mode: "arc", dir: 90, span: 120 }],
  [12, 320, 240, { mode: "arc", dir: -90, span: 200, node: 48, radius: 60 }], [3, 50, 50, { mode: "full", node: 40 }], [0, 5, 5, {}]])
  out.layout.push({ n, cx, cy, opts, got: plain(Bloom.layout(n, cx, cy, plain(opts))) });
out.rank = [];
{
  const fams = ["a", "b", "c", null];
  for (let k = 0; k < 40; k++) {
    const R = rng(1000 + k), N = 3 + Math.floor(R() * 40);
    const items = []; for (let i = 0; i < N; i++) { const it = { id: "X" + i, w: +(4 + R() * 200).toFixed(1), h: +(4 + R() * 200).toFixed(1) }; if (k % 3) it.ink = +(0.5 + R() * 9).toFixed(3); if (k % 4 > 1) { const f = fams[Math.floor(R() * 4)]; if (f) it.family = f; } items.push(it); }
    if (k % 5 === 4) { items[2].w = items[1].w; items[2].h = items[1].h; items[4].w = items[3].h; items[4].h = items[3].w; }   // ties
    const cur = items[Math.floor(R() * N)], opts = {};
    if (k % 2) opts.limit = 1 + Math.floor(R() * 18);
    if (k % 7 === 3) opts.spread = [0, 0.25, 1][Math.floor(R() * 3)];
    if (k % 6 === 5) opts.keep = [items[Math.floor(R() * N)].id, cur.id, "nope"];
    if (k % 9 === 8) { opts.aspect = 0.5; opts.size = 1; opts.ink = 0.2; opts.family = 1; }
    out.rank.push({ items, cur: cur.id, opts, got: Bloom.rank(items, cur, plain(opts)).map((x) => x.id), d: items.map((x) => Bloom.shapeDistance(cur, x, plain(opts))) });
  }
}
// the honeycomb (packages/maw/game-ui.js): the table and the function, lifted
vm.runInContext(line("packages/maw/game-ui.js", "  const RINGS = ").trim().replace("const ", "var ") + "\n" + line("packages/maw/game-ui.js", "  function honey(").trim(), ctx);
out.honey = [ctx.honey(19, 208, 225), ctx.honey(7)];
// Number.prototype.toFixed, as the page rounds what it saves (+x.toFixed(2), +s.toFixed(3))
out.toFixed = [];
{
  const R = rng(5);
  for (const x of [1.005, 2.675, 0.125, 0.375, 1.0005, 8.345, 0.5, 1.5, 2.5, -1.005, -0.125, 199.995, 200, 0.4, 2.4999999999999996, 123.456, 0.045, 1.255, 310.125, 59.99500000000001])
    for (const d of [2, 3]) out.toFixed.push([x, d, +x.toFixed(d)]);
  for (let i = 0; i < 300; i++) { const x = (R() - 0.2) * 500, y = Math.round(x * 1000) / 1000 + (i % 3 ? 0.0005 : 0.005); for (const d of [2, 3]) { out.toFixed.push([x, d, +x.toFixed(d)]); out.toFixed.push([y, d, +y.toFixed(d)]); } }
}

// ---------- Compose: the page's model (world/forge/web/compose-hex.html), with the page's own expressions ----------
const byId = Object.fromEntries(parts.map((p) => [p.id, p]));
const species = CreatureCatalog.orderSheets([...new Set(parts.map((p) => p.species))]).filter((s) => s !== "sheet-xenoglyph" && (CreatureCatalog.sheet(s) || {}).family !== "marks");
const plans = {}, planOf = (sp) => plans[sp] || (plans[sp] = CreatureCells.plan(parts.filter((p) => p.species === sp), CreatureCatalog));
const pool = { c: [], l: [] };
for (const sp of species) { const pl = planOf(sp); pl.spine.forEach((id) => pool.c.push(byId[id])); pl.sides.forEach(([id]) => pool.l.push(byId[id])); }
out.species = species;
out.pool = { c: pool.c.map((p) => p.id), l: pool.l.map((p) => p.id) };
const origOf = (pl, key) => (key[0] === "s" ? pl.spine[+key.slice(1)] : pl.sides[+key.slice(1)][0]);
// the ring compose-hex.html opens on a cell (openPlace, for a sheet: no hex parts)
function ring(sp, e, key) {
  const pl = planOf(sp), c = CreatureCells.cells(pl, { segs: e.segs }).find((x) => x.key === key); if (!c) return null;
  const cur = byId[e.swap[c.key] || c.id], orig = c.id;
  const kit = Bloom.rank(pool[c.side].filter((q) => q.id !== cur.id), cur, { limit: 18, keep: e.swap[c.key] ? [orig] : [] });
  return [cur.id, ...kit.map((q) => q.id)].slice(0, 19);
}
const pm = (p) => [p.part, p.x, p.y, p.scale, p.side, p.role, p.cell];
out.sheetsCells = {};
for (const sp of species) {
  const pl = planOf(sp), [lo, hi] = CreatureCells.segRange(pl), R = rng(77 + species.indexOf(sp));
  const o = out.sheetsCells[sp] = { plan: plain(pl), segRange: [lo, hi], cells: {}, compose: [] };
  for (const segs of [0, lo, 2, -1, 99]) o.cells[segs] = CreatureCells.cells(pl, { segs }).map((c) => [c.key, c.id, c.side, c.row, c.copy, c.label, c.gx, c.gy]);
  const keys = pl.spine.map((_, i) => "s" + i).concat(pl.sides.map((_, i) => "l" + i));
  const edits = [{ swap: {}, off: {}, segs: 0, details: true }];
  for (let k = 0; k < 3; k++) {
    const e = { swap: {}, off: {}, segs: [1, lo, 3][k], details: k !== 1 };
    for (const key of keys) { if (R() < 0.45) { const r = ring(sp, e, key) || ring(sp, { ...e, segs: 0 }, key); if (r && r.length > 1) e.swap[key] = r[1 + Math.floor(R() * (r.length - 1))]; } if (R() < 0.2) e.off[key] = true; }
    edits.push(e);
  }
  for (const e of edits) {
    const placed = CreatureCells.compose(pl, byId, e);
    o.compose.push({ edits: e, placed: placed.map(pm), layout: CreatureCells.layout(placed), bounds: CreatureCells.bounds(placed, byId) });
  }
  o.rings = [];
  for (const key of keys) { o.rings.push({ key, edits: edits[0], got: ring(sp, edits[0], key) }); if (edits[2].swap[key]) o.rings.push({ key, edits: edits[2], got: ring(sp, edits[2], key) }); }
}

// ---------- the Kit Mech's bloom of blooms (world/forges/walker-bestiary/index.html), the page's own functions ----------
{
  const KIT = {};
  Object.assign(KIT, MechSlots.pools(["thigh", "shin", "foot", "hull", "visor", "turret", "base"], parts, null));
  KIT.pod = MechSlots.pool("sidePod", parts, null);
  const PARTS = {};
  for (const id of Object.values(KIT).flat()) if (!PARTS[id]) PARTS[id] = { side: byId[id].side, family: byId[id].species, polys: PartLib.lines(byId[id]) };
  Object.assign(ctx, { KIT, PARTS });
  vm.runInContext([line(WB, "const bbOf = "), line(WB, "const BREED = ").replace("const ", "var "), line(WB, "const BSLOTS = "), line(WB, "const partBox = "), lift(WB, "kitRecipe"), lift(WB, "breedMutant")].join("\n")
    .replace("const bbOf", "var bbOf").replace("const BSLOTS", "var BSLOTS").replace("const partBox", "var partBox"), ctx);
  out.mech = { pools: KIT, slotPools: MechSlots.pools(MechSlots.SLOTS, parts, null), boxes: Object.fromEntries(Object.keys(PARTS).map((id) => { const b = ctx.partBox(id); return [id, [b.w, b.h, b.ink, b.family]]; })), recipes: [], mutants: [], petals: [] };
  for (const seed of [1, 2, 3, 7, 12, 99, 1234, 65535, 400000, 3000000]) out.mech.recipes.push(plain(ctx.kitRecipe(seed)));
  const B = ctx.BREED;
  for (const [seed, roll, trail, wild, locks] of [[1, 1, 0, false, []], [1, 2, 0, false, []], [1, 1, 3, true, []], [7, 5, 1, false, ["hull", "thigh"]], [12, 1, 0, true, ["shin"]], [99, 9, 2, false, ["hull", "visor", "turret", "base", "pod", "foot"]], [1234, 3, 7, true, ["thigh", "shin"]], [2, 1, 0, false, ["foot"]]]) {
    const base = ctx.kitRecipe(seed); B.roll = roll; B.trail = new Array(trail).fill(0); B.wild = wild; B.locks = new Set(locks);
    const got = []; for (let n = 0; n < 24; n++) { const m = ctx.breedMutant(base, n); got.push(m ? { picks: m.recipe.picks, cells: m.recipe.cells, changes: m.changes.map((c) => [c.slot, c.id || ""]) } : null); }
    out.mech.mutants.push({ base: plain(base), roll, trail, wild, locks, got: plain(got) });
    // the four part petals renderBreed deals (its own loop, copied): the first four different mutants of n = 0..59
    const seen = new Set([JSON.stringify(base.picks) + JSON.stringify(base.cells)]), petals = [];
    for (let n = 0; petals.length < 4 && n < 60; n++) { const m = ctx.breedMutant(base, n); if (!m) continue; const k = JSON.stringify(m.recipe.picks) + JSON.stringify(m.recipe.cells); if (seen.has(k)) continue; seen.add(k); petals.push(n); }
    out.mech.petals.push(petals);
  }
}

// ---------- Bestiary Forge: Shuffle and the fan expansion (world/forges/bestiary-forge/index.html), the page's own functions ----------
{
  ctx.state = { partsById: byId };
  vm.runInContext([line(BF, "const clamp = ").replace("const ", "var "), lift(BF, "shuffleLayout"), lift(BF, "expand")].join("\n"), ctx);
  out.shuffle = [];
  const POOL_MAX = 120;   // poolFor()
  const poolFor = (ids) => { let p = parts.filter((q) => ids.includes(q.species)); if (p.length > POOL_MAX) p = [...p].sort((a, b) => b.w * b.h - a.w * a.h).slice(0, POOL_MAX).sort((a, b) => a.id.localeCompare(b.id)); return p; };
  for (const [sheets, seed] of [[["sheet-koi"], 1], [["sheet-koi", "sheet-butterfly-worm"], 2], [species.slice(0, 6), 123456789], [["sheet-blade-puffer"], 0], [species.slice(10, 13), 999999999], [[species[20]], 31337], [species.slice(3, 9), 42]])
    out.shuffle.push({ sheets, seed, pool: poolFor(sheets).map((p) => p.id), got: plain(ctx.shuffleLayout(poolFor(sheets), seed)) });
  const kc = JSON.parse(fs.readFileSync(PK + "kit/data/kit-creatures.json", "utf8")).creatures;
  out.expand = kc.map((c) => ({ key: c.key, parts: c.parts.filter((p) => !p.ring), got: plain(ctx.expand(c.parts.filter((p) => !p.ring))) }));
}

// ---------- MIRROR: the bloom of blooms dealt on a Compose sheet design ----------
// breedMutant's own seed, counts and odds, with a cell where the Kit Mech has a slot and the body's length where it has leg cells.
function designKey(e) { return (e.segs | 0) + "|" + Object.keys(e.swap).sort().map((k) => k + "=" + e.swap[k]).join(";"); }
function composeMutant(base, n, st) {
  const R = rng((st.roll * 7919 + n * 104729 + st.trail * 31 + (base.seed || 0)) >>> 0), pick = (a) => a[Math.floor(R() * a.length)];
  const pl = planOf(base.sheet), e = plain(base.edits), changes = [], locks = new Set(st.locks);
  const keys = pl.spine.map((_, i) => "s" + i).concat(pl.sides.map((_, i) => "l" + i));
  const free = keys.filter((k) => !locks.has(k) && pool[k[0] === "s" ? "c" : "l"].length > 1);
  const segsFree = !locks.has("segs"), [lo, hi] = CreatureCells.segRange(pl);
  const count = st.wild ? 2 + Math.floor(R() * 2) : R() < 0.25 ? 2 : 1;
  for (let c = 0; c < count; c++) {
    if (segsFree && R() < 0.18) {
      const d = R() < 0.5 ? -1 : 1, v = Math.min(hi, Math.max(lo, (e.segs | 0) + d));
      if (v !== e.segs) { e.segs = v; changes.push({ slot: "segs" }); }
      continue;
    }
    const slot = pick(free); if (!slot || changes.some((x) => x.slot === slot)) continue;
    const orig = origOf(pl, slot), cur = byId[e.swap[slot] || orig], side = slot[0] === "s" ? "c" : "l";
    const near = Bloom.rank(pool[side].filter((q) => q.id !== cur.id), cur, { limit: st.wild ? 12 : 5 });
    const q = pick(near); if (!q) continue;
    if (q.id === orig) delete e.swap[slot]; else e.swap[slot] = q.id;
    changes.push({ slot, id: q.id });
  }
  return changes.length ? { edits: e, changes } : null;
}
function composeSheet(bases, N, st) {
  const seen = new Set(bases.map((b) => designKey(b.edits))), outv = [], next = bases.map(() => 0);
  for (let t = 0; outv.length < N && t < N * 15; t++) {
    const bi = t % bases.length, n = next[bi]++, m = composeMutant(bases[bi], n, st); if (!m) continue;
    const k = designKey(m.edits); if (seen.has(k)) continue; seen.add(k);
    outv.push({ from: bi, n, edits: m.edits, changes: m.changes.map((c) => [c.slot, c.id || ""]) });
  }
  return outv;
}
out.composeBloom = [];
{
  const E0 = () => ({ swap: {}, off: {}, segs: 0, details: true });
  const cases = [["sheet-butterfly-worm", 1, 1, 0, false, []], ["sheet-butterfly-worm", 1, 2, 0, false, []], ["sheet-koi", 1, 1, 0, true, []], ["sheet-koi", 7, 3, 2, false, ["s0", "segs"]], [species[5], 42, 1, 1, false, ["l0", "l1"]], [species[12], 0, 1, 0, true, ["segs"]], [species[30], 99, 4, 5, false, []]];
  for (const [sheet, seed, roll, trail, wild, locks] of cases) {
    const st = { roll, trail, wild, locks }, base = { sheet, seed, edits: E0() };
    const first = composeSheet([base], 12, st);
    // bloom again from kept: two of the sheet become the parents, one generation on
    const kept = [first[1], first[4]].filter(Boolean).map((v) => ({ sheet, seed, edits: v.edits }));
    const again = kept.length ? composeSheet(kept, 12, { ...st, trail: trail + 1 }) : [];
    out.composeBloom.push({ sheet, seed, roll, trail, wild, locks, first, kept: kept.map((k) => k.edits), again });
  }
}

// ---------- the rig: placements -> the tank's species rows, through the web's own buildSpecies (pipeline/lib/rig.mjs) ----------
// MIRROR of pipeline/from-kit.mjs's manifest (its roles, slots and scaling), for placements in place of a sheet as drawn.
{
  const { buildSpecies } = await import(pathToFileURL(path.join(REPO, "world/forges/fish-tool/pipeline/lib/rig.mjs")).href);
  const { flattenPath } = await import(pathToFileURL(path.join(REPO, "world/forges/fish-tool/pipeline/lib/svg-extract.mjs")).href);
  const CX = 200, SWAY = new Set(["wing", "fin", "claw", "frond", "blade"]);
  const dOf = (p) => [...p.svg.matchAll(/ d="([^"]+)"/g)].map((m) => m[1]).join(" ");
  out.rig = [];
  for (const [sheet, ei, LEN, y0s] of [["sheet-butterfly-worm", 0, 7364.3, 150], ["sheet-butterfly-worm", 2, 5000, 0], ["sheet-koi", 1, 7364.3, 150], [species[8], 3, 3000, -40]]) {
    const pl = planOf(sheet), edits = out.sheetsCells[sheet].compose[ei].edits, placed = CreatureCells.compose(pl, byId, edits);
    const used = placed.map((p, i) => { const q = byId[p.part]; return { i, p, q, d: dOf(q), feature: (catalog.parts[q.id] || {}).feature || "body", y0: p.y - q.h * p.scale / 2, y1: p.y + q.h * p.scale / 2 }; }).filter((u) => u.d);
    const Y0 = Math.min(...used.map((u) => u.y0)), Y1 = Math.max(...used.map((u) => u.y1)), s = LEN / (Y1 - Y0), oy = y0s - Y0 * s;
    const centre = used.filter((u) => u.p.side === "c"), top = centre.length ? centre.reduce((a, b) => (a.y0 < b.y0 ? a : b)) : null, low = centre.length > 1 ? centre.reduce((a, b) => (a.y1 > b.y1 ? a : b)) : null;
    const slots = [...new Set(used.filter((u) => u.p.side !== "c" && SWAY.has(u.feature)).sort((a, b) => a.p.y - b.p.y).map((u) => u.q.id))];
    const manifest = [], rows = [];
    for (const u of used) {
      const side = u.p.side === "c" ? 0 : -1, sway = side && SWAY.has(u.feature), role = sway ? "fin" : u === top ? "head" : u === low ? "tail" : "plate", slot = sway ? slots.indexOf(u.q.id) : undefined, k = u.p.scale;
      // the part's paths are in sheet coordinates: back to its own frame (-ox, -oy), scaled, to the placement, then to species units
      const m = (sx) => [sx * s * k, 0, 0, s * k, sx * s * (u.p.x - CX - k * u.q.ox), s * (u.p.y - k * u.q.oy) + oy];
      manifest.push({ id: u.q.id, role, side, phaseSlot: slot, inline: { d: u.d, matrix: m(1) } }); rows.push([u.i, 0]);
      if (side) { manifest.push({ id: u.q.id + "r", role, side: 1, phaseSlot: slot, inline: { d: u.d, matrix: m(-1) } }); rows.push([u.i, 1]); }
    }
    const sp = buildSpecies({ key: "t", name: "t", partsManifest: manifest }, ".");
    // the drawings the rig was built from, in each part's own frame (so the test feeds the port the same points)
    const art = {}; for (const u of used) if (!art[u.q.id]) art[u.q.id] = flattenPath(u.d).subpaths.map((poly) => poly.flatMap(([x, y]) => [x - u.q.ox, y - u.q.oy]));
    out.rig.push({ sheet, edits, len: LEN, y0: y0s, placed: placed.map(pm), features: Object.fromEntries(used.map((u) => [u.q.id, u.feature])), art, rows, ids: sp.ids, partTex: sp.partTex, bounds: sp.bounds, lineVerts: sp.counts.lineVerts });
  }
}

fs.mkdirSync(OUT, { recursive: true });
const w = (name, o) => { const s = JSON.stringify(o); fs.writeFileSync(path.join(OUT, name), s); console.log(name, (s.length / 1024).toFixed(0) + " KB"); };
w("kit.json", { parts: out.parts, sheets: out.sheets, species: out.species, pool: out.pool, honey: out.honey });
w("bloom.json", { layout: out.layout, rank: out.rank, toFixed: out.toFixed });
w("cells.json", out.sheetsCells);
w("breed.json", { mech: out.mech, composeBloom: out.composeBloom });
w("shuffle.json", { shuffle: out.shuffle, expand: out.expand });
w("rig.json", out.rig);
