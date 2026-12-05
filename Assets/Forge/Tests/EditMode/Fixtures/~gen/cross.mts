// Regenerates Forge test fixtures (Unity ignores this ~gen folder). REPO: the interactions_library checkout.
//   node --experimental-transform-types golden.mts <Fixtures>/core-golden.json
//   (cargo test gen_ in a copy of games/the-maw/engine with gen.rs added as '#[cfg(test)] mod gen;', then) node --experimental-transform-types cross.mts <Fixtures>
import { body, ratio, eats, fears, refusal } from "../../../../../../../../interactions_library/games/the-maw/src/core/web.ts";
import { readFileSync, writeFileSync } from "node:fs";
const dir = process.argv[2];
const ts = JSON.parse(readFileSync(dir + "/core-golden.json", "utf8")), rs = JSON.parse(readFileSync("/tmp/gen/rust-core.json", "utf8"));
let bad = 0; const eq = (a: any, b: any, what: string) => { if (JSON.stringify(a) !== JSON.stringify(b)) { bad++; if (bad < 10) console.log("DIFF", what, JSON.stringify(a).slice(0, 80), JSON.stringify(b).slice(0, 80)); } };
ts.next.forEach((n: any, i: number) => { eq(n.u, rs.next[i].u, "next " + n.seed); eq(n.stateAfter, rs.next[i].stateAfter, "state " + n.seed); });
ts.fork.forEach((f: any, i: number) => { eq(f.state, rs.fork[i].state, "fork state"); eq(f.first, rs.fork[i].first, "fork draws"); });
ts.seedOf.forEach((s: any, i: number) => eq(s.seed, rs.seedOf[i], "seedOf " + s.words));
ts.clock.forEach((c: any, i: number) => c.steps.forEach((s: any, j: number) => eq([s.dt, s.t, s.steps], rs.clock[i][j], "clock " + i + ":" + j)));
console.log("core TS vs Rust differences:", bad);
const bits = (x: number) => { const b = Buffer.alloc(8); b.writeDoubleBE(x); return b.toString("hex"); };
const W = JSON.parse(readFileSync("/tmp/gen/rust-web.json", "utf8")); let wb = 0;
const fromBits = (h: string) => Buffer.from(h, "hex").readDoubleBE(0);
const V = ["", "own kind", "too big", "too small"];
for (const c of W.cases) {
  const R = W.rules[c.rules], mk = (x: any) => { const b = body({ ...x, kind: x.kind, length: x.length }); b.weight = fromBits(x.weight); return b; };
  const a = mk(c.a), b = mk(c.b);
  const r = { ratio: bits(ratio(a, b, R)), eats: eats(a, b, R), fearsBA: fears(b, a, R), refusal: refusal(a, b, R) };
  if (r.ratio !== c.ratio || r.eats !== c.eats || r.fearsBA !== c.fearsBA || r.refusal !== V[c.verdict]) { wb++; console.log("WEB DIFF", JSON.stringify(c), JSON.stringify(r)); }
  c.refusal = r.refusal;
}
console.log("web TS vs Rust differences:", wb, "of", W.cases.length);
W.source = "cases and ratio/verdict/eats/fears from engine/src/web.rs; refusal and a re-check of every field from src/core/web.ts (Node)";
writeFileSync(dir + "/web-golden.json", JSON.stringify(W));
const E = JSON.parse(readFileSync("/tmp/gen/rust-eat.json", "utf8"));
E.source = "engine/src/eat.rs edible()/fears() over random rows (cargo test gen_eat); edible[f*N+o], fears[prey*N+hunter]; Y yes, N no, ? ask the page";
writeFileSync(dir + "/eat-golden.json", JSON.stringify(E));
