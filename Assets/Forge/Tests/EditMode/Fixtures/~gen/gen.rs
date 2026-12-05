//! Fixture writer for the Unity port (not part of the engine): run with `cargo test gen_ -- --nocapture`.
use crate::clock::Clock;
use crate::eat::*;
use crate::rng::{seed_of, Rng};
use crate::web::*;
use crate::world::*;
use std::fmt::Write as _;

fn bits(x: f64) -> String { format!("\"{:016x}\"", x.to_bits()) }
fn tri(o: Option<bool>) -> char { match o { None => '?', Some(true) => 'Y', Some(false) => 'N' } }

#[test]
fn gen_core() {
    let mut s = String::from("{\"next\":[");
    for (i, seed) in [1u32, 7, 4242, 0].iter().enumerate() {
        let mut r = Rng::new(*seed);
        let u: Vec<String> = (0..1000).map(|_| format!("{}", (r.next() * 4294967296.0) as u64)).collect();
        if i > 0 { s.push(','); }
        write!(s, "{{\"seed\":{},\"u\":[{}],\"stateAfter\":{}}}", seed, u.join(","), r.state()).unwrap();
    }
    s.push_str("],\"fork\":[");
    let mut first = true;
    for seed in [1u32, 7, 4242, 0, 0xffff_ffff] { for salt in [0u32, 1, 2, 3, 17, 40503, 0x9e37_79b9, 0xffff_ffff] {
        let mut r = Rng::new(seed); for _ in 0..3 { r.next(); }
        let mut f = r.fork(salt); let st = f.state();
        let u: Vec<String> = (0..8).map(|_| format!("{}", (f.next() * 4294967296.0) as u64)).collect();
        if !first { s.push(','); } first = false;
        write!(s, "{{\"seed\":{},\"draws\":3,\"salt\":{},\"state\":{},\"first\":[{}]}}", seed, salt, st, u.join(",")).unwrap();
    } }
    s.push_str("],\"seedOf\":[");
    let words = ["", "a", "maw", "The Maw", "forge:world-1", "café", "naïve façade", "群", "Ω≈ç√", "🐙 octopus", "\u{0}\u{ff}", "Symbiosis"];
    for (i, w) in words.iter().enumerate() { if i > 0 { s.push(','); } write!(s, "{}", seed_of(w)).unwrap(); }
    s.push_str("],\"clock\":[");
    let walls = [1.0/60.0, 1.0/60.0, 0.001, 0.004, 1.0/144.0, 1.0/144.0, 1.0/144.0, 0.0333, 5.0, 0.0, -1.0, 1.0/30.0, 1.0/240.0, 1.0/240.0 - 1e-12, 0.0125, 1.0/59.94, 0.1, 0.05];
    for (ci, (q, m)) in [(240.0, 12.0), (60.0, 4.0), (1000.0, 50.0)].iter().enumerate() {
        let mut c = Clock::new(*q, *m); let mut v = vec![];
        for i in 0..300usize {
            if i == 100 { c.scale = 0.5; } if i == 200 { c.scale = 1.0; }
            let fixed = i % 17 == 5; let n = (i % 3 + 1) as f64;
            let dt = if fixed { c.fixed(n) } else { c.advance(walls[i % walls.len()]) };
            v.push(format!("[{},{},{}]", bits(dt), bits(c.t), c.steps));
        }
        if ci > 0 { s.push(','); } write!(s, "[{}]", v.join(",")).unwrap();
    }
    s.push_str("]}");
    std::fs::write("/tmp/gen/rust-core.json", s).unwrap();
}

#[test]
fn gen_web() {
    let mut r = Rng::new(seed_of("forge-web-fixture"));
    let lens = |r: &mut Rng| f64::from(r.int(4, 256)) / 32.0;
    let mut cases = vec![];
    let rules = [WEB, WebRules { band: [1.5, 50.0], plate: 3.0, claw: 0.5 }];
    // hand cases at the band's edges (2 and 100 times exactly: weights 2 and 1, 100 and 1), and zero lengths
    let mut push = |a: Body, b: Body, ri: usize, cases: &mut Vec<String>| {
        let ru = &rules[ri];
        let mk = |x: &Body| format!("{{\"kind\":{},\"length\":{:?},\"weight\":{},\"plate\":{},\"claw\":{},\"jaw\":{:?},\"sieve\":{},\"schools\":{},\"hunts\":{}}}", x.kind, x.length, bits(x.weight), x.plate, x.claw, x.jaw, x.sieve, x.schools, x.hunts);
        cases.push(format!("{{\"rules\":{},\"a\":{},\"b\":{},\"ratio\":{},\"verdict\":{},\"eats\":{},\"fearsBA\":{}}}", ri, mk(&a), mk(&b), bits(ratio(&a, &b, ru)), verdict(&a, &b, ru) as u32, eats(&a, &b, ru), crate::web::fears(&b, &a, ru)));
    };
    let wb = |k: u32, w: f64| { let mut b = Body::new(k, 1.0); b.weight = w; b };
    for ri in 0..2 { for (wa, wbb) in [(2.0, 1.0), (100.0, 1.0), (1.999, 1.0), (100.001, 1.0), (1.0, 0.0), (0.0, 0.0), (0.0, 1.0)] {
        for hunts in [false, true] { let mut a = wb(1, wa); a.hunts = hunts; push(a, wb(2, wbb), ri, &mut cases); }
    } }
    for i in 0..600 {
        let ri = if i % 5 == 4 { 1 } else { 0 };
        let mut a = Body::new(r.int(0, 3) as u32, lens(&mut r));
        let mut b = Body::new(r.int(0, 3) as u32, lens(&mut r));
        for x in [&mut a, &mut b] {
            x.plate = r.chance(0.25); x.claw = r.chance(0.25);
            x.jaw = [0.0, 0.0, 0.0, 0.35, 0.5, 0.8, 1.5][r.int(0, 6) as usize];
            x.sieve = r.chance(0.15); x.schools = r.chance(0.2); x.hunts = r.chance(0.6);
        }
        push(a, b, ri, &mut cases);
    }
    let s = format!("{{\"rules\":[{{\"band\":[2,100],\"plate\":2,\"claw\":0.6}},{{\"band\":[1.5,50],\"plate\":3,\"claw\":0.5}}],\"cases\":[{}]}}", cases.join(","));
    std::fs::write("/tmp/gen/rust-web.json", s).unwrap();
}

#[test]
fn gen_eat() {
    let mut r = Rng::new(seed_of("forge-eat-fixture"));
    let modes: [u32; 9] = [0, 1, 2, 2 | EAT_ON, 2 | EAT_ON | EAT_BODY, 2 | EAT_ON | EAT_BODY | EAT_FEARS, 2 | EAT_ON | EAT_BODY | EAT_FEARS | EAT_FEAR_MINE, 2 | EAT_BODY | EAT_FEARS, 3 | EAT_ON | EAT_BODY | EAT_FEARS];
    let flag_p: [(u32, f64); 14] = [(EF_DIET, 0.85), (EF_GUEST, 0.08), (EF_MINE, 0.05), (EF_HUNTS, 0.5), (EF_CLOAK, 0.12), (EF_HARPOON, 0.12), (EF_LEG, 0.12), (EF_GRAZE, 0.12), (EF_SCHOOL, 0.15), (EF_B_PLATE, 0.2), (EF_B_CLAW, 0.2), (EF_B_SIEVE, 0.12), (EF_B_SCHOOLS, 0.15), (EF_STING, 0.1)];
    let mut worlds = vec![];
    for wi in 0..24 {
        let (ns, n) = (6usize, 28usize);
        let mut w = World::new();
        w.reserve(n); w.reserve_list(n, 0); w.set_species(ns); w.reserve_tables(1, 0);
        let mut slen = vec![]; let mut menu = String::new();
        for s in 0..ns { let l = f64::from(r.int(8, 48)) / 16.0; w.species[s * SPECIES + S_LEN] = l; slen.push(format!("{:?}", l)); }
        for a in 0..ns { for b in 0..ns { let v = a != b && r.chance(0.3); w.prey[a * ns + b] = v as u8; menu.push(if v { '1' } else { '0' }); } }
        let mode = modes[wi % modes.len()];
        let alt = wi % 4 == 3;
        let (lo, hi, pl, cl) = if alt { (1.5, 50.0, 3.0, 0.5) } else { (2.0, 100.0, 2.0, 0.6) };
        let wisp: f64 = if wi % 3 == 0 { -1.0 } else { f64::from(r.int(0, ns as i32 - 1)) };
        let size = if wi % 2 == 0 { 40.0 } else { 12.0 };
        w.tank.size = size;
        w.io[IO_EAT] = f64::from(mode); w.io[IO_WISP] = wisp; w.io[IO_BAND_LO] = lo; w.io[IO_BAND_HI] = hi; w.io[IO_PLATE] = pl; w.io[IO_CLAW] = cl;
        let mut rows = vec![];
        for s in 0..n {
            let sp = r.int(0, ns as i32 - 1);
            let kind = if r.chance(0.06) { -1.0 } else { f64::from(sp) };
            let len = f64::from(r.int(8, 128)) / 32.0;
            let jaw = [0.0, 0.0, 0.0, 0.0, 0.35, 0.5][r.int(0, 5) as usize];
            let tier = f64::from(r.int(0, 2));
            let mut fl = 0u32; for (b, p) in flag_p { if r.chance(p) { fl |= b; } }
            let scale = [0.5, 1.0, 1.0, 1.25, 1.5][r.int(0, 4) as usize];
            let depth = [0.75, 1.0, 1.0, 1.25][r.int(0, 3) as usize];
            let z = f64::from(r.int(0, 8)) / 8.0;
            let vx = f64::from(r.int(-48, 48)) / 4.0; let vy = f64::from(r.int(-48, 48)) / 4.0;
            let puff = [0.0, 0.0, 0.0, 0.75, 0.5][r.int(0, 4) as usize];
            w.sp[s] = sp;
            let o = s * ROW;
            w.f[o + SCALE] = scale; w.f[o + DEPTH] = depth; w.f[o + Z] = z; w.f[o + VX] = vx; w.f[o + VY] = vy; w.f[o + PUFF] = puff;
            w.f[o + E_KIND] = kind; w.f[o + E_W] = len * len * len; w.f[o + E_JAW] = jaw; w.f[o + E_TIER] = tier; w.f[o + E_FL] = f64::from(fl);
            rows.push(format!("{{\"sp\":{},\"kind\":{},\"length\":{:?},\"jaw\":{:?},\"tier\":{},\"flags\":{},\"scale\":{:?},\"depth\":{:?},\"z\":{:?},\"vx\":{:?},\"vy\":{:?},\"puff\":{:?}}}", sp, kind, len, jaw, tier, fl, scale, depth, z, vx, vy, puff));
        }
        let (mut ed, mut fe) = (String::new(), String::new());
        for a in 0..n { for b in 0..n { ed.push(tri(edible(&w, a, b))); fe.push(tri(crate::eat::fears(&w, a, b))); } }
        worlds.push(format!("{{\"mode\":{},\"wisp\":{},\"band\":[{:?},{:?}],\"plate\":{:?},\"claw\":{:?},\"size\":{:?},\"speciesLen\":[{}],\"menu\":\"{}\",\"rows\":[{}],\"edible\":\"{}\",\"fears\":\"{}\"}}",
            mode, wisp, lo, hi, pl, cl, size, slen.join(","), menu, rows.join(","), ed, fe));
    }
    std::fs::write("/tmp/gen/rust-eat.json", format!("{{\"worlds\":[{}]}}", worlds.join(","))).unwrap();
}
