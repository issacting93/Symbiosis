// Regenerates Forge test fixtures (Unity ignores this ~gen folder). REPO: the interactions_library checkout.
//   node --experimental-transform-types golden.mts <Fixtures>/core-golden.json
//   (cargo test gen_ in a copy of games/the-maw/engine with gen.rs added as '#[cfg(test)] mod gen;', then) node --experimental-transform-types cross.mts <Fixtures>
import { Rng, seedOf } from "../../../../../../../../interactions_library/games/the-maw/src/core/rng.ts";
import { Clock } from "../../../../../../../../interactions_library/games/the-maw/src/core/clock.ts";
import { writeFileSync } from "node:fs";
const bits = (x: number) => { const b = Buffer.alloc(8); b.writeDoubleBE(x); return b.toString("hex"); };
const U = (x: number) => x * 4294967296; // exact: next() is u/2^32
const out: any = { source: "games/the-maw/src/core/rng.ts + clock.ts (Node " + process.version + ")", next: [], fork: [], seedOf: [], draws: [], clock: [] };
for (const seed of [1, 7, 4242, 0]) {
  const r = new Rng(seed) as any; const u: number[] = [];
  for (let i = 0; i < 1000; i++) u.push(U(r.next()));
  out.next.push({ seed, u, stateAfter: r.s >>> 0 });
}
out.fork = [];
for (const seed of [1, 7, 4242, 0, 0xffffffff]) for (const salt of [0, 1, 2, 3, 17, 40503, 0x9e3779b9, 0xffffffff]) {
  const r = new Rng(seed) as any; for (let i = 0; i < 3; i++) r.next();
  const f = r.fork(salt) as any; const state = f.s >>> 0; const u: number[] = []; for (let i = 0; i < 8; i++) u.push(U(f.next()));
  out.fork.push({ seed, draws: 3, salt, state, first: u });
}
for (const w of ["", "a", "maw", "The Maw", "forge:world-1", "café", "naïve façade", "群", "Ω≈ç√", "🐙 octopus", "\u0000ÿ", "Symbiosis"]) out.seedOf.push({ words: w, seed: seedOf(w) });
{ const r = new Rng(4242); const seq: any[] = [];
  for (let i = 0; i < 200; i++) { const k = i % 4;
    if (k === 0) seq.push({ op: "range", a: -3.5, b: 12.25, bits: bits(r.range(-3.5, 12.25)) });
    else if (k === 1) seq.push({ op: "int", a: 2, b: 5, v: r.int(2, 5) });
    else if (k === 2) seq.push({ op: "int", a: -10, b: 10, v: r.int(-10, 10) });
    else seq.push({ op: "chance", p: 0.3, v: r.chance(0.3) }); }
  out.draws.push({ seed: 4242, seq }); }
const walls = [1/60, 1/60, 0.001, 0.004, 1/144, 1/144, 1/144, 0.0333, 5, 0, -1, 1/30, 1/240, 1/240 - 1e-12, 0.0125, 1/59.94, 0.1, 0.05];
for (const [quanta, maxQ] of [[240, 12], [60, 4], [1000, 50]]) {
  const c = new Clock(quanta, maxQ); const steps: any[] = [];
  for (let i = 0; i < 300; i++) {
    if (i === 100) c.scale = 0.5; if (i === 200) c.scale = 1;
    const fixed = i % 17 === 5; const n = (i % 3) + 1; const w = walls[i % walls.length];
    const dt = fixed ? c.fixed(n) : c.advance(w);
    steps.push(fixed ? { op: "fixed", n, dt: bits(dt), t: bits(c.t), steps: c.steps } : { op: "advance", wallBits: bits(w), wall: w, dt: bits(dt), t: bits(c.t), steps: c.steps });
  }
  out.clock.push({ quanta, maxQ, scaleAt: { "100": 0.5, "200": 1 }, steps });
}
writeFileSync(process.argv[2], JSON.stringify(out));
console.log("ok", out.next.map((n: any) => n.u.slice(0, 2)), out.seedOf.slice(0, 3));
