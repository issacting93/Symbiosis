//! Golden fixtures for the Unity port: a tank with no page. The engine does everything it can (world.rs steer_all and
//! move_all, eat.rs DataHost, fear.rs); what the page does in the browser (ecology-sim.js spawn, initMood, sync,
//! speciesSync, hunterCache, steerPrep, drainEvents, phUpkeep's deaths and births) is written out here, as it is in the
//! C# World. Not part of the engine.
//!
//! To run it: copy games/the-maw/engine somewhere (do not add this to the repo's engine), put this file there as
//! src/bin/gold.rs, `cargo build --release --bin gold`, make tables.txt with sim-tables.js, then sim-run.py.
//!
//!   gold <tables.txt> <name> <seed> <count> <view> <steps> <mode 1|2> <respawn 0|1> <snap steps, comma separated> > fixture.json
//!   WANT=species:count,...  a tank picked by hand in place of the mixed one;  MAXPAIRS=n  at most n snapshot pairs;
//!   FEATURES=1  a pair too at the first step that shows each of the rarer turns of steering
//!   mode 1: the species' menus, bites done by the engine. mode 2: a made-up diet (eat.rs mode 2 with the body web, its
//!   fears and its sting), so those paths are in a fixture too.
use eco_engine::eat::*;
use eco_engine::fear::Fear;
use eco_engine::math::{atan2, cos, hypot, max, min, sin};
use eco_engine::mover::{Tank, K};
use eco_engine::rng::Rng;
use eco_engine::world::*;
use std::fmt::Write as _;



struct Tables {
    s: usize,
    species: Vec<f64>,
    beh: Vec<f64>,
    prey: Vec<u8>,
    predators: Vec<u8>,
    rest: Vec<f64>,
    ground: Vec<u8>,
    pop: Vec<f64>,
    sting: Vec<f64>,
    tier: Vec<i32>,
}

fn num(t: &str) -> f64 {
    if t == "nan" { f64::NAN } else { t.parse().unwrap() }
}

fn tables(path: &str) -> Tables {
    let text = std::fs::read_to_string(path).unwrap();
    let mut lines = text.lines();
    let s: usize = lines.next().unwrap().trim().parse().unwrap();
    let mut t = Tables { s, species: vec![], beh: vec![], prey: vec![], predators: vec![], rest: vec![], ground: vec![], pop: vec![], sting: vec![], tier: vec![] };
    for _ in 0..s {
        t.species.extend(lines.next().unwrap().split(' ').map(num));
        t.beh.extend(lines.next().unwrap().split(' ').map(num));
        t.prey.extend(lines.next().unwrap().bytes().map(|b| b - b'0'));
        t.predators.extend(lines.next().unwrap().bytes().map(|b| b - b'0'));
        let l: Vec<&str> = lines.next().unwrap().split(' ').collect();
        t.rest.push(num(l[0]));
        t.ground.push(l[1].parse().unwrap());
        t.pop.push(num(l[2]));
        t.sting.push(num(l[3]));
        t.tier.push(l[4].parse().unwrap());
    }
    assert_eq!(t.species.len(), s * SPECIES);
    assert_eq!(t.beh.len(), s * BEH);
    t
}

#[derive(Clone, Copy)]
struct Cfg {
    size: f64,
    speed: f64,
    sep: f64,
    align: f64,
    coh: f64,
    dz: f64,
    flex: f64,
    bank: f64,
    w: f64,
    h: f64,
    mode: u32,
    respawn: bool,
}

struct Page {
    w: Box<World>,
    fear: Box<Fear>,
    rng: Rng,
    cfg: Cfg,
    tab: Tables,
    n: usize,
    free: Vec<usize>,
    slot_top: usize,
    id: Vec<u32>,
    next_id: u32,
    meals: Vec<u32>,
    dark: Vec<f64>,
    pending: Vec<(usize, f64)>,
    pressure: Vec<f64>,
    tally: Vec<[u32; 4]>,
    sim_t: f64,
    hunters: Vec<usize>,
    events: Vec<[i64; 4]>,
    step: i64,
}

/// What the engine still asks of a page, answered with no page: the hunters noted again when they have changed
/// (ecology-sim.js hunterCache), the one random stream, and nothing else.
struct NoPage {
    w: *mut World,
    fear: *mut Fear,
    rng: *mut Rng,
    hunters: *const Vec<usize>,
    sting: *const Vec<f64>,
    r: f64,
}

unsafe fn hunter_cache(w: *mut World, fear: *mut Fear, hunters: &[usize], sting: &[f64], r: f64) {
    // nothing else holds the world or the hunters' notes while this runs (steering reads both through pointers, afresh)
    let (w, e) = (&mut *w, &mut *fear);
    w.io[IO_DIRTY] = 0.0;
    let n = hunters.len();
    e.reserve(n);
    let size = w.tank.size;
    for (k, &h) in hunters.iter().enumerate() {
        let row: Vec<f64> = w.f[h * ROW..h * ROW + FIELDS].to_vec();
        let f = |c: usize| row[c];
        let sp = w.sp[h] as usize;
        let bid = f(BID) as usize;
        let hl = size * f(SCALE) * f(DEPTH) * w.species[sp * SPECIES + S_LEN];
        let (st, lure) = (sting[bid], w.beh[bid * BEH + B_LURE]);
        let truthy = |x: f64| x != 0.0 && !x.is_nan();
        let ch: Vec<f32> = w.chain[h * K * 2..(h + 1) * K * 2].to_vec();
        let (kind, a, b);
        if truthy(st) {
            let mut ext = 0.0;
            let mut q = 0;
            while q < K {
                ext = max(ext, hypot(f(X) - f64::from(ch[q * 2]), f(Y) - f64::from(ch[q * 2 + 1])));
                q += 3;
            }
            kind = 1u8;
            a = hl * 0.12 * st + ext;
            b = 0.0;
        } else if truthy(lure) {
            kind = 2;
            a = lure * hl;
            b = hl * 0.35;
        } else {
            kind = 0;
            a = 0.0;
            b = 0.0;
        }
        e.x[k] = f(X);
        e.y[k] = f(Y);
        e.kind[k] = kind;
        e.a[k] = a;
        e.b[k] = b;
        e.sp[k] = sp as i32;
        e.hl[k] = hl;
        e.sting[k] = if truthy(st) { st } else { 0.0 };
        e.lure[k] = if truthy(lure) { lure } else { 0.0 };
        e.ang[k] = f(ANG);
        e.dash_t[k] = f(DASH_T);
        e.alert[k] = f(ALERT);
        e.cloak[k] = f(CLOAK);
        e.mimic[k] = 0;
        let (mut q, mut o) = (0, k * 14);
        while q < K {
            e.body[o] = f64::from(ch[q * 2]);
            e.body[o + 1] = f64::from(ch[q * 2 + 1]);
            q += 3;
            o += 2;
        }
        w.f[h * ROW + HK] = k as f64;
        e.hs[k] = h as i32;
    }
    e.build(n, 3.0 * r);
}

impl Host for NoPage {
    fn edible(&mut self, _: usize, _: usize) -> bool { false }
    fn bite(&mut self, _: usize, _: usize) -> bool { false }
    fn fears(&mut self, _: usize, _: usize) -> bool { false }
    fn mimics(&mut self, _: usize, _: usize) -> bool { false }
    fn fear_prep(&mut self) {
        unsafe { hunter_cache(self.w, self.fear, &*self.hunters, &*self.sting, self.r) }
    }
    fn hunt(&mut self, _: usize) {
        unsafe { (*self.w).io[IO_TARGET] = 0.0 }
    }
    fn host(&mut self, _: usize) {}
    fn lurers(&mut self, _: usize) {}
    fn struggle(&mut self, _: usize) {}
    fn hold(&mut self, _: usize) -> bool { true }
    fn catch_end(&mut self, _: usize, _: bool) {}
    fn dirty(&mut self) {
        unsafe { (*self.w).io[IO_DIRTY] = 1.0 }
    }
    fn rnd(&mut self) -> f64 {
        unsafe { (*self.rng).next() }
    }
}

impl Page {
    fn new(tab: Tables, cfg: Cfg, seed: u32) -> Page {
        let mut w = Box::new(World::new());
        w.set_species(tab.s);
        w.species.copy_from_slice(&tab.species);
        w.prey.copy_from_slice(&tab.prey);
        w.reserve_tables(tab.s, 0);
        w.beh[..tab.s * BEH].copy_from_slice(&tab.beh);
        let mut fear = Box::new(Fear::new());
        fear.set_species(tab.s);
        fear.predators.copy_from_slice(&tab.predators);
        let s = tab.s;
        Page { w, fear, rng: Rng::new(seed), cfg, tab, n: 0, free: vec![], slot_top: 0, id: vec![], next_id: 1, meals: vec![], dark: vec![], pending: vec![], pressure: vec![0.0; s], tally: vec![[0; 4]; s], sim_t: 0.0, hunters: vec![], events: vec![], step: 0 }
    }
    fn rand(&mut self, a: f64, b: f64) -> f64 {
        a + self.rng.next() * (b - a)
    }
    fn tank_depth(&self) -> f64 {
        max(60.0, min(self.cfg.w, self.cfg.h) * 0.9 * self.cfg.dz)
    }
    fn body_len(&self, s: usize) -> f64 {
        let f = &self.w.f[s * ROW..];
        self.cfg.size * f[SCALE] * f[DEPTH] * self.w.species[(self.w.sp[s] as usize) * SPECIES + S_LEN]
    }
    /// ecology-sim.js spawn, with fishNew, initMood and resetChain: the same draws in the same order.
    fn spawn(&mut self, spi: usize, near: Option<usize>, edge: bool) -> usize {
        let (tw, th) = (self.cfg.w, self.cfg.h);
        let mut ang = match near { Some(o) => self.w.f[o * ROW + ANG] + self.rand(-0.4, 0.4), None => self.rand(0.0, std::f64::consts::PI * 2.0) };
        let mut x = match near { Some(o) => self.w.f[o * ROW + X] + self.rand(-80.0, 80.0), None => self.rand(0.0, tw) };
        let mut y = match near { Some(o) => self.w.f[o * ROW + Y] + self.rand(-80.0, 80.0), None => self.rand(0.0, th * 0.75) };
        if edge {
            let side = (self.rng.next() * 4.0).floor();
            x = if side == 0.0 { -40.0 } else if side == 1.0 { tw + 40.0 } else { self.rand(0.0, tw) };
            y = if side == 2.0 { -40.0 } else if side == 3.0 { th * 0.75 + 40.0 } else { self.rand(0.0, th * 0.7) };
            ang = atan2(th * 0.35 - y, tw / 2.0 - x) + self.rand(-0.6, 0.6);
        }
        // fishNew: a slot, its row unset
        let s = match self.free.pop() { Some(s) => s, None => { self.slot_top += 1; self.slot_top - 1 } };
        self.w.reserve(self.slot_top);
        if self.id.len() < self.w.slots() {
            let n = self.w.slots();
            self.id.resize(n, 0);
            self.meals.resize(n, 0);
            self.dark.resize(n, 0.0);
        }
        self.w.f[s * ROW..(s + 1) * ROW].fill(f64::NAN);
        self.w.skip[s] = 0;
        self.w.croll[s * K..(s + 1) * K].fill(0.0);
        self.id[s] = self.next_id;
        self.next_id += 1;
        self.meals[s] = 0;
        macro_rules! set { ($k:expr, $v:expr) => {{ let v = $v; self.w.f[s * ROW + $k] = v; }}; }
        set!(X, x);
        set!(Y, y);
        set!(FADE, if edge { 0.0 } else { 1.0 });
        set!(VX, cos(ang) * 60.0);
        set!(VY, sin(ang) * 60.0);
        set!(ANG, ang);
        set!(PHASE, self.rand(0.0, 10.0));
        set!(SCALE, self.rand(0.65, 1.3));
        set!(SEED, self.rand(0.0, 100.0));
        set!(WANDER_A, self.rand(0.0, 6.28));
        set!(SIGHT_MUL, self.rand(0.8, 1.25));
        set!(BOLDNESS, self.rand(0.75, 1.3));
        set!(WANDER_MUL, self.rand(0.7, 1.4));
        set!(RING, self.rng.next().sqrt());
        self.w.sp[s] = spi as i32;
        set!(Z, self.rng.next());
        set!(Z_PREF, self.rng.next());
        self.dark[s] = self.rng.next();
        set!(DEPTH, 1.0);
        let czv = (self.w.f[s * ROW + Z] * self.tank_depth()) as f32;
        self.w.cz[s * K..(s + 1) * K].fill(czv);
        // initMood
        set!(DASH_T, 0.0);
        set!(COOL, self.rand(0.0, 3.0));
        set!(NEXT_DASH, self.rand(2.0, 9.0));
        set!(TARGET, -1.0);
        for k in [STALK_T, TUCK, TURN_S, PUFF, ALERT, CLOAK, GLIDE, FULL, GULP, ALARM, FLEE_X, FLEE_Y, SPIN_T, STRUGGLE_T, STRUGGLE_T0, CHASE_T, IGNORE_T, TRY_T] {
            set!(k, 0.0);
        }
        set!(FLAP, 1.0);
        set!(PULSE_T, self.rand(0.0, 2.0));
        set!(NEXT_SPIN, self.rand(6.0, 16.0));
        set!(CAUGHT_BY, -1.0);
        set!(HOLDING, -1.0);
        set!(GROUND, if self.tab.ground[spi] != 0 { 1.0 } else { 0.0 });
        set!(SETTLE_T, self.rand(2.0, 8.0));
        set!(IGNORE, -1.0);
        // resetChain
        let l = self.body_len(s) / (K as f64 - 1.0);
        let (dx, dy) = (-cos(ang), -sin(ang));
        for i in 0..K {
            self.w.chain[s * K * 2 + i * 2] = (x + dx * l * i as f64) as f32;
            self.w.chain[s * K * 2 + i * 2 + 1] = (y + dy * l * i as f64) as f32;
        }
        self.w.reserve_list(self.n + 1, 0);
        self.w.ord[self.n] = s as u32;
        self.n += 1;
        s
    }
    /// ecology-sim.js setCount, filling an empty tank: each species to its number, near its own kind more often than not.
    fn populate(&mut self, want: &[usize]) {
        for i in 0..self.tab.s {
            let mut have = 0;
            while have < want[i] {
                let kin: Vec<usize> = (0..self.n).map(|p| self.w.ord[p] as usize).filter(|&s| self.w.sp[s] as usize == i).collect();
                let near = if !kin.is_empty() && self.rng.next() < 0.7 { Some(kin[(self.rng.next() * kin.len() as f64).floor() as usize]) } else { None };
                self.spawn(i, near, false);
                have += 1;
            }
        }
    }
    /// ecology-sim.js sync: what only the page can say of each creature.
    fn sync(&mut self) {
        let size = self.cfg.size;
        for p in 0..self.n {
            let s = self.w.ord[p] as usize;
            let sp = self.w.sp[s] as usize;
            let o = s * ROW;
            let holding = self.w.f[o + HOLDING];
            let f = &mut self.w.f;
            f[o + BID] = sp as f64;
            f[o + CF] = 0.0;
            f[o + STEER_X] = 0.0;
            f[o + STEER_Y] = 0.0;
            f[o + HOLDS] = if holding >= 0.0 || holding == -2.0 { 1.0 } else { 0.0 };
            f[o + E_REST] = self.tab.rest[sp];
            f[o + E_REST_SP] = self.tab.rest[sp];
            if self.cfg.mode == 2 {
                // a diet with nothing eaten yet, made up for the fixture: every creature by its body, a few species stinging
                let len = size * f[o + SCALE] * self.tab.species[sp * SPECIES + S_LEN];
                let b = &self.tab.beh[sp * BEH..(sp + 1) * BEH];
                let truthy = |x: f64| x != 0.0 && !x.is_nan();
                let grazes = truthy(b[B_GRAZE]) || truthy(b[B_SPIN_CATCH]);
                let schools = b[B_SCHOOL] >= 0.9;
                let hunts = self.tab.species[sp * SPECIES + S_PREY] != 0.0;
                f[o + E_KIND] = sp as f64;
                f[o + E_W] = len * len * len;
                f[o + E_JAW] = 0.0;
                f[o + E_TIER] = f64::from(self.tab.tier[sp]);
                f[o + E_FL] = f64::from(EF_DIET | if hunts { EF_HUNTS } else { 0 } | if grazes { EF_GRAZE | EF_B_SIEVE } else { 0 } | if schools { EF_SCHOOL | EF_B_SCHOOLS } else { 0 } | if sp % 7 == 0 { EF_STING } else { 0 } | if sp % 5 == 3 { EF_B_PLATE } else { 0 } | if sp % 6 == 1 { EF_B_CLAW } else { 0 });
            }
        }
        self.w.io[IO_N] = self.n as f64;
        self.w.io[IO_LURERS] = 0.0;
        if self.cfg.mode == 2 {
            self.w.io[IO_EAT] = f64::from(2 | EAT_ON | EAT_BODY | EAT_FEARS);
            self.w.io[IO_WISP] = -1.0;
            self.w.io[IO_BAND_LO] = 2.0;
            self.w.io[IO_BAND_HI] = 100.0;
            self.w.io[IO_PLATE] = 2.0;
            self.w.io[IO_CLAW] = 0.6;
            self.w.io[IO_CATCH] = 2.0;
        } else {
            self.w.io[IO_EAT] = 1.0;
            self.w.io[IO_CATCH] = 1.0;
        }
    }
    fn drain(&mut self) {
        let ev = std::mem::take(&mut self.w.events);
        for e in ev.chunks(EV) {
            let (kind, a, b) = (e[0], e[1] as usize, e[2]);
            let (asp, bsp) = (self.w.sp[a] as usize, if b >= 0.0 { self.w.sp[b as usize] as usize } else { 0 });
            let hit = |p: &mut Vec<f64>, s: usize| p[s] = min(6.0, p[s] + 1.0);
            if kind == EV_SWALLOW {
                self.meals[a] += 1;
                self.tally[asp][0] += 1;
                self.tally[bsp][1] += 1;
                hit(&mut self.pressure, bsp);
            } else if kind == EV_CATCH {
                self.meals[a] += 1;
            } else if kind == EV_ESCAPE {
                self.tally[asp][2] += 1;
            } else if kind == EV_EATEN {
                self.tally[bsp][0] += 1;
                self.tally[asp][1] += 1;
                hit(&mut self.pressure, asp);
            }
            self.events.push([self.step, kind as i64, i64::from(self.id[a]), if b >= 0.0 { i64::from(self.id[b as usize]) } else { -1 }]);
        }
    }
    fn step(&mut self, dt: f64) {
        self.step += 1;
        let c = self.cfg;
        // phSense
        self.sim_t += dt;
        let body_px = c.size;
        let r = body_px * 1.5 * WORLD_SCALE;
        let (max_sp, margin) = (body_px * 1.6 * c.speed, min(140.0, body_px * 1.5));
        let max_f = max_sp * 2.2;
        self.sync();
        assert!(self.w.sense(self.n, r, true));
        for p in self.pressure.iter_mut() {
            if *p > 0.0 {
                *p = max(0.0, *p - dt * 0.12);
            }
        }
        self.hunters.clear();
        for p in 0..self.n {
            let s = self.w.ord[p] as usize;
            if self.w.species[(self.w.sp[s] as usize) * SPECIES + S_PRED] != 0.0 {
                self.hunters.push(s);
            }
        }
        // phSteer
        let td = self.tank_depth();
        self.w.tank = SteerTank { dt, body_px, r, max_sp, max_f, w: c.w, h: c.h, margin, personal: true, align: c.align, coh: c.coh, sep: c.sep, dz: c.dz, size: c.size, sim_t: self.sim_t, flow_vortex: false, vx0: c.w / 2.0, vy0: c.h / 2.0, vradius: 0.8, swirl: 1.2, ptr_on: false, ptr_x: -1e4, ptr_y: -1e4, ptr_scatter: false, lowland: 0.0, host_fears: c.mode == 2, has_lurers: false, n_vort: 0, n_solids: 0, flex: c.flex, bank: c.bank, td };
        self.w.io[IO_DIRTY] = 1.0;
        let (wp, fp): (*mut World, *mut Fear) = (&mut *self.w, &mut *self.fear);
        let mut page = NoPage { w: wp, fear: fp, rng: &mut self.rng, hunters: &self.hunters, sting: &self.tab.sting, r };
        unsafe { steer_all(wp, fp, &mut DataHost { inner: &mut page, w: wp, fear: fp }) };
        for k in 0..self.tab.s {
            self.tally[k][3] += self.w.gave[k];
            self.w.gave[k] = 0;
        }
        self.drain();
        // phMove
        self.w.move_all(0, dt, &Tank { max_sp, max_f, personal: true, size: c.size, speed: c.speed, bank: c.bank, flex: c.flex, depth: td });
        // phUpkeep: the dead leave (their slots are free at once, and nothing points at them any more), the pending are born
        let mut any = false;
        for p in 0..self.n {
            any |= self.w.skip[self.w.ord[p] as usize] & DEAD != 0;
        }
        if any {
            let mut k = 0;
            for p in 0..self.n {
                let s = self.w.ord[p] as usize;
                if self.w.skip[s] & DEAD == 0 {
                    self.w.ord[k] = s as u32;
                    k += 1;
                    continue;
                }
                let sp = self.w.sp[s] as usize;
                if c.respawn {
                    let t = self.rand(4.0, 10.0) * (1.0 + min(2.5, self.pressure[sp] * 0.5));
                    self.pending.push((sp, t));
                }
                self.free.push(s);
            }
            self.n = k;
            for p in 0..self.n {
                let o = (self.w.ord[p] as usize) * ROW;
                for col in [TARGET, IGNORE, CAUGHT_BY, HOLDING] {
                    let v = self.w.f[o + col];
                    if v >= 0.0 && self.w.skip[v as usize] & DEAD != 0 {
                        self.w.f[o + col] = -1.0;
                        if col == TARGET {
                            self.w.f[o + LS_T] = f64::NAN;
                        }
                    }
                }
            }
        }
        for p in self.pending.iter_mut() {
            p.1 -= dt;
        }
        let born: Vec<usize> = self.pending.iter().filter(|p| p.1 <= 0.0).map(|p| p.0).collect();
        if !born.is_empty() {
            self.pending.retain(|p| p.1 > 0.0);
            for sp in born {
                self.spawn(sp, None, true);
            }
        }
    }
}

/// A 64-bit number, exactly: whole numbers as they print, the rest
/// as their bits in hex ("#..."), so no parser's rounding comes between the engine and the test. NaN is null.
/// Which of the rarer turns of steering showed in this step: each creature's row before the step against its row now.
fn feature_hits(before: &[(usize, u32, Vec<f64>)], p: &Page) -> Vec<(&'static str, bool)> {
    let mut h = [false; 16];
    for (sl, id, a) in before {
        if p.id[*sl] != *id {
            continue;
        }
        let b = &p.w.f[sl * ROW..sl * ROW + FIELDS];
        let beh = &p.w.beh[(a[BID].max(0.0) as usize) * BEH..];
        let rose = b[DASH_T] > a[DASH_T] + 0.05;
        h[0] |= rose && beh[B_FLEE] == 1.0 && b[TARGET] < 0.0;
        h[1] |= rose && beh[B_FLEE] == 2.0;
        h[2] |= rose && beh[B_DASH] == 2.0 && a[TARGET] >= 0.0;
        h[3] |= beh[B_DASH] == 1.0 && b[NEXT_DASH] > a[NEXT_DASH];
        h[4] |= a[TARGET] < 0.0 && b[TARGET] >= 0.0;
        h[5] |= a[TARGET] >= 0.0 && b[TARGET] < 0.0 && b[HOLDING] < 0.0 && b[FULL] <= 0.0;
        h[6] |= a[IGNORE] < 0.0 && b[IGNORE] >= 0.0 && b[IGNORE_T] == 8.0;
        h[7] |= a[LS_T].is_nan() && !b[LS_T].is_nan();
        h[8] |= !a[LS_T].is_nan() && b[LS_T].is_nan() && b[TARGET] < 0.0;
        h[9] |= !(a[SPIN_T] > 0.0) && b[SPIN_T] > 0.0;
        h[10] |= beh[B_AMPHI] != 0.0 && (a[GROUND] > 0.5) != (b[GROUND] > 0.5);
        h[11] |= beh[B_FLEE] == 3.0 && b[HIDE] == 1.0 && a[HIDE] != 1.0;
        h[12] |= a[PUFF] < 0.3 && b[PUFF] >= 0.3;
        h[13] |= a[CLOAK] < 0.5 && b[CLOAK] >= 0.5;
        h[14] |= a[STALK_T] == 0.0 && b[STALK_T] > 0.0;
        h[15] |= beh[B_CONTAGION] > 0.0 && a[ALARM] < 0.05 && b[ALARM] > 0.2 && b[W_THREAT] < 0.05;
    }
    let names = ["bolt", "scatter", "lunge", "periodic-dash", "target-found", "target-lost", "gave-up", "last-seen", "search-over", "spin", "walk-swim", "hide", "puff", "cloak", "stalk", "contagion"];
    names.iter().zip(h.iter()).map(|(n, v)| (*n, *v)).collect()
}

fn jn(s: &mut String, x: f64) {
    if x.is_nan() {
        s.push_str("null");
    } else if x.is_infinite() {
        s.push_str(if x > 0.0 { "\"inf\"" } else { "\"-inf\"" });
    } else if x == x.trunc() && x.abs() < 1e15 {
        write!(s, "{}", x).unwrap();
    } else {
        write!(s, "\"#{:016x}\"", x.to_bits()).unwrap();
    }
}

/// The whole state: what a step reads. One array per creature in the list's order: slot, species, skip, id, meals,
/// darkRoll, the 70 named fields, the spine (40), its depth (20) and roll (20).
fn snap(p: &Page) -> String {
    let mut s = String::new();
    write!(s, "{{\"step\":{},\"simT\":", p.step).unwrap();
    jn(&mut s, p.sim_t);
    write!(s, ",\"rng\":{},\"n\":{},\"slotTop\":{},\"nextId\":{},\"free\":[", p.rng.state(), p.n, p.slot_top, p.next_id).unwrap();
    s.push_str(&p.free.iter().map(|v| v.to_string()).collect::<Vec<_>>().join(","));
    s.push_str("],\"pending\":[");
    for (i, q) in p.pending.iter().enumerate() {
        if i > 0 { s.push(','); }
        write!(s, "[{},", q.0).unwrap();
        jn(&mut s, q.1);
        s.push(']');
    }
    s.push_str("],\"pressure\":[");
    for (i, q) in p.pressure.iter().enumerate() {
        if i > 0 { s.push(','); }
        jn(&mut s, *q);
    }
    s.push_str("],\"tally\":[");
    s.push_str(&p.tally.iter().map(|t| format!("[{},{},{},{}]", t[0], t[1], t[2], t[3])).collect::<Vec<_>>().join(","));
    s.push_str("],\"rows\":[");
    for i in 0..p.n {
        let sl = p.w.ord[i] as usize;
        if i > 0 { s.push(','); }
        write!(s, "[{},{},{},{},{},", sl, p.w.sp[sl], p.w.skip[sl], p.id[sl], p.meals[sl]).unwrap();
        jn(&mut s, p.dark[sl]);
        for k in 0..FIELDS {
            s.push(',');
            jn(&mut s, p.w.f[sl * ROW + k]);
        }
        // the spine's numbers are 32-bit: as they print (the shortest that reads back as the same 32-bit number)
        for v in p.w.chain[sl * K * 2..(sl + 1) * K * 2].iter().chain(&p.w.cz[sl * K..(sl + 1) * K]).chain(&p.w.croll[sl * K..(sl + 1) * K]) {
            write!(s, ",{}", v).unwrap();
        }
        s.push(']');
    }
    s.push_str("]}");
    s
}

fn main() {
    let a: Vec<String> = std::env::args().collect();
    let tab = tables(&a[1]);
    let (name, seed, count, view, steps, mode, respawn) = (&a[2], a[3].parse::<u32>().unwrap(), a[4].parse::<f64>().unwrap(), a[5].parse::<f64>().unwrap(), a[6].parse::<usize>().unwrap(), a[7].parse::<u32>().unwrap(), a[8] == "1");
    let fixed: Vec<usize> = a[9].split(',').filter(|t| !t.is_empty()).map(|t| t.parse().unwrap()).collect();
    // the combat page's tank (games/the-maw/combat/index.html S), resized to `view`
    let cfg = Cfg { size: 75.0, speed: 1.0, sep: 2.4, align: 1.0, coh: 0.8, dz: 0.143, flex: 18.0, bank: 0.6, w: view * WORLD_SCALE, h: view * WORLD_SCALE, mode, respawn };
    // ecology-sim.js desired(): each species' share of the count by its population
    let pop_total: f64 = tab.pop.iter().sum();
    let mut want: Vec<usize> = tab.pop.iter().map(|p| (p * count / pop_total).round() as usize).collect();
    // WANT=species:count,... a tank picked by hand in place of the mixed one
    if let Ok(w) = std::env::var("WANT") {
        want.iter_mut().for_each(|v| *v = 0);
        for t in w.split(',') {
            let (a, b) = t.split_once(':').unwrap();
            want[a.parse::<usize>().unwrap()] = b.parse().unwrap();
        }
    }
    let max_pairs: usize = std::env::var("MAXPAIRS").ok().and_then(|v| v.parse().ok()).unwrap_or(99);
    let dt = 1.0 / 60.0;
    let mut p = Page::new(tab, cfg, seed);
    p.populate(&want);
    let mut out = String::new();
    write!(out, "{{\"name\":\"{}\",\"seed\":{},\"steps\":{},\"dt\":{},\"mode\":{},\"respawn\":{},\"cfg\":{{\"size\":{},\"speed\":{},\"sep\":{},\"align\":{},\"coh\":{},\"dz\":{},\"flex\":{},\"bank\":{},\"w\":{},\"h\":{}}},\"want\":[{}],", name, seed, steps, dt, mode, respawn, cfg.size, cfg.speed, cfg.sep, cfg.align, cfg.coh, cfg.dz, cfg.flex, cfg.bank, cfg.w, cfg.h, want.iter().map(|v| v.to_string()).collect::<Vec<_>>().join(",")).unwrap();
    let (mut rngs, mut ns, mut msp, mut held) = (vec![p.rng.state()], vec![p.n], Vec::<f64>::new(), Vec::<usize>::new());
    let mut snaps: Vec<String> = vec![];
    let mut seen = [false; 8];
    let mut births_seen = false;
    let features = std::env::var("FEATURES").is_ok();
    let (mut feats, mut feat_log): (Vec<&'static str>, Vec<String>) = (vec![], vec![]);
    for k in 0..steps {
        let before = snap(&p);
        let rows0: Vec<(usize, u32, Vec<f64>)> = if features { (0..p.n).map(|i| { let sl = p.w.ord[i] as usize; (sl, p.id[sl], p.w.f[sl * ROW..sl * ROW + FIELDS].to_vec()) }).collect() } else { vec![] };
        let (ev0, id0) = (p.events.len(), p.next_id);
        p.step(dt);
        // a pair is kept where asked, and at the first step that shows each kind of event and the first birth
        let mut keep = fixed.contains(&k);
        for e in &p.events[ev0..] {
            let kind = e[1] as usize;
            if !seen[kind] {
                seen[kind] = true;
                keep = true;
            }
        }
        if p.next_id != id0 && !births_seen {
            births_seen = true;
            keep = true;
        }
        // FEATURES=1: also the first step that shows each of the rarer turns steering takes (a bolt, a scatter, a lunge, a target
        // found or lost, a hunt given up, a spin, a walker settling ...), seen as a change in some creature's row across the step
        if features {
            for (name, hit) in feature_hits(&rows0, &p) {
                if hit && !feats.contains(&name) {
                    feats.push(name);
                    feat_log.push(format!("{}@{}", name, k));
                    keep = true;
                }
            }
        }
        if keep && snaps.len() < max_pairs * 2 {
            snaps.push(before);
            snaps.push(snap(&p));
        }
        rngs.push(p.rng.state());
        ns.push(p.n);
        let (mut sum, mut h) = (0.0, 0);
        for i in 0..p.n {
            let o = (p.w.ord[i] as usize) * ROW;
            sum += hypot(p.w.f[o + VX], p.w.f[o + VY]);
            if p.w.skip[p.w.ord[i] as usize] & CAUGHT != 0 {
                h += 1;
            }
        }
        msp.push(if p.n > 0 { sum / p.n as f64 } else { 0.0 });
        held.push(h);
    }
    write!(out, "\"rng\":[{}],\"n\":[{}],\"meanSpeed\":[{}],\"held\":[{}],", rngs.iter().map(|v| v.to_string()).collect::<Vec<_>>().join(","), ns.iter().map(|v| v.to_string()).collect::<Vec<_>>().join(","), msp.iter().map(|v| v.to_string()).collect::<Vec<_>>().join(","), held.iter().map(|v| v.to_string()).collect::<Vec<_>>().join(",")).unwrap();
    write!(out, "\"events\":[{}],", p.events.iter().map(|e| format!("[{},{},{},{}]", e[0], e[1], e[2], e[3])).collect::<Vec<_>>().join(",")).unwrap();
    write!(out, "\"final\":{},\"snaps\":[{}]}}", snap(&p), snaps.join(",")).unwrap();
    println!("{}", out);
    let mut kinds = [0; 8];
    for e in &p.events {
        kinds[e[1] as usize] += 1;
    }
    if features {
        eprintln!("   features: {}", feat_log.join(" "));
    }
    eprintln!("{}: {} creatures at the start, {} at the end, {} snaps, events swallow {} catch {} sting {} escape {} eaten {}, births {}", name, ns[0], p.n, snaps.len(), kinds[1], kinds[2], kinds[3], kinds[4], kinds[5], p.next_id as usize - 1 - ns[0]);
}
