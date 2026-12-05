// Forge.Maw.Logic: the Maw, ported from packages/maw/ecology-maw.js (the web's EcologyMaw).
//
// A mouth on a neck. It walks on a CreatureBody (Forge.Motion) under the hand, and it has one ability, the lunge: hold to coil (it stops,
// rears its head and opens its mouth), release and the neck throws the head at what is in front of it, then draws it back. The body
// stays where it stands. It only eats in a lunge.
//
//   var maw = new Maw(def, headHalf, bodyOptions);    // def: the Maw's body as a walker def (Forge.Walkers.WalkerRigBuilder "maw")
//   maw.field = field;                                // what it hunts (IMawField), or null: nothing
//   maw.Input(moveX, moveZ, hasMove, aimX, aimZ, hasAim, hold);
//   maw.Step(dt);                                     // after the field's own step
//   maw.body.skel                                     // drawn from this: the neck's pieces raised, as the web draws them
//   maw.View(out view)                                // what a camera needs
//
// What is here, as on the web, number for number: step() for the walking form (the lunge's states, the walk under the hand on the level
// and on walls), neck(), showLift(), heavy(), torso(), lockOn(), strikeAt(), missBy(), mouthAt(), holdAt(), swallow(), ate(), view().
// What is not: the swimming form and the cocoon, growth (rows, tusks: RmaxT stays 50), tiers, abilities, the diet's energy and upkeep,
// being caught by a hunter (pin's carry), the notes for the log, and RULES.prey (a field answers Evades instead).
//
// Axes: the body's own (Forge.Motion's): y up; an angle here, as on the web, is atan2(z, x) on the ground.
// Deterministic; nothing is allocated after the constructor. Doubles, and the web's order of every sum and product.
using System;
using Forge.Motion;

namespace Forge.Maw
{
    public enum MawState : byte { Walk = 0, Coil = 1, Lunge = 2, Hold = 3, Chew = 4, Miss = 5 }
    /// <summary>What the last strike was (the web's maw.fx.kind), for the feel of it: a hit stops time and punches the camera.</summary>
    public enum MawFx : byte { None = 0, Hit = 1, Miss = 2, Stung = 3 }

    /// <summary>Where the head goes to take a creature (the web's strikeAt), and where the open mouth will be then.</summary>
    public struct MawStrike
    {
        public double x, y, z;
        /// <summary>Whether the open mouth, swept from where it rests (ax, az) to there (mx, my, mz), touches the creature's body.</summary>
        public bool hit;
        public double ax, az, mx, my, mz;
    }

    /// <summary>The web's view(): where a camera should look, in walker space.</summary>
    public struct MawView
    {
        /// <summary>The torso's middle (it turns about this, so a turn does not swing the camera).</summary>
        public double x, y, z;
        /// <summary>The body's length (the sum of its rest lengths).</summary>
        public double len;
        /// <summary>How fast the torso goes along the ground, units a second.</summary>
        public double velX, velZ;
        /// <summary>The normal of the surface under the shoulders, and how far off level it is (0 on the ground, 1 on a wall).</summary>
        public double nx, ny, nz, wall;
        /// <summary>The aim and the body's heading, on the ground (unit).</summary>
        public double aimX, aimZ, hdX, hdZ;
        /// <summary>The charge while coiled, else 0.</summary>
        public double coil;
        /// <summary>The head is out.</summary>
        public bool strikeOut;
        /// <summary>The creature the strike is going for (coiled: the locked one; thrown: its target), and where its middle is.</summary>
        public bool hasLock; public double lockX, lockY, lockZ;
        /// <summary>Coiled, and the strike as it stands would take the locked one.</summary>
        public bool hit;
        public int fxN; public MawFx fx;
    }

    public sealed partial class Maw
    {
        public readonly CreatureBody body;
        public readonly WalkerDef def;
        /// <summary>The shoulders: the first piece with legs. The pieces ahead of it are the neck and the head.</summary>
        public readonly int ia;
        /// <summary>Walker units per design unit, and the head piece's half-width (def.segs[0].half on the web).</summary>
        public readonly double U, headHalf;
        /// <summary>The body's rest lengths as it was built (the neck's are changed every step).</summary>
        public readonly double[] rest0;
        /// <summary>How far each neck piece is raised off the shoulders' surface for the drawing.</summary>
        public readonly double[] lift;

        public IMawField field;

        // ---- the lunge ----
        public MawState state;
        /// <summary>Seconds in this state; seconds alive.</summary>
        public double st, t;
        public double charge, cool, ext, reachMax = 1;
        /// <summary>How open the mouth is, 0..1.</summary>
        public double m = 0.08;
        /// <summary>The open mouth's radius in design units, and what it eases to (a wider mouth is grown; not here).</summary>
        public double Rmax = MawRules.Rmax0, RmaxT = MawRules.Rmax0;
        /// <summary>Creatures by their number in the field, -1 none: the lock while coiled, what the lunge is after, one that got out of it,
        /// the one in the jaw, one in front it may not eat, and the nearest it could eat that is out of reach.</summary>
        public int lockQ = -1, target = -1, lost = -1, held = -1, refuseQ = -1, nearOut = -1;
        public bool hasLockAt, hasStrikeTo, hasThrowFrom;
        public MawStrike lockAt, strikeTo;
        public V3 throwFrom;
        public int fxN; public MawFx fx; public double fxSize;
        /// <summary>A hunter has it (set by the field's owner): it cannot walk or coil.</summary>
        public bool caught;
        /// <summary>The Mutate rig's pose: it holds still, its spine straight along its heading (pose()).</summary>
        public bool posed;

        // ---- meals ----
        public int meals, xp, lvls, owed;
        readonly double[] bolusT = new double[8]; readonly bool[] bolusDone = new bool[8]; int bolusN;

        // ---- the person's hand ----
        bool inMove, inAim, inHold; double inMoveX, inMoveZ, inAimX, inAimZ;

        // ---- the neck, the walk ----
        public double neckLen;
        public V3 aimW;
        public double bendSide = 1, hsp, surge, wph, neckT, br;
        bool hasHdirW; double hdirWx, hdirWz;
        bool hasNd; V3 nd; readonly V3[] segD; readonly bool[] segDHas; readonly double[] neckD;
        V3 rh, dir;                                    // the web's _rh, _dir: kept from one call to the next, as there
        readonly bool[] legSw;
        readonly RunSet runSet;
        readonly double[] steerK;
        double gx, gz;                                 // where its creature stands in the tank (pin): the head, after the last step
        readonly int backRow;

        static readonly V3 UP = new V3(0, 1, 0);
        const double TAU = Math.PI * 2;

        /// <summary>The body is built as the web builds it (build()): on the surface given, climbing, with the feet's settings at 1 and the
        /// alternating step gait. def is the Maw's walker def; headHalf the head row's half-width (its part's width x its scale / 2).
        /// The body takes its cadence from def.cadence x HEAVY.cadence from the start (on the web heavy() sets that before the first tick).</summary>
        public Maw(WalkerDef def, double headHalf, BodyOptions opts = null, double u = MawRules.U0)
        {
            this.def = def; this.headHalf = headHalf; U = u;
            var o = opts ?? new BodyOptions();
            var bo = new BodyOptions { H = o.H, surface = o.surface, ceil = o.ceil, climb = true, belly = o.belly, startX = o.startX, startZ = o.startZ, yaw = o.yaw,
                S = new BodySettings { speed = 1, stride = 1, lift = 1, height = 1, gait = StepGait.Alt } };
            double cad0 = def.cadence != 0 ? def.cadence : 1, was = def.cadence;
            def.cadence = cad0 * MawHeavy.Cadence;
            try { body = new CreatureBody(def, bo); } finally { def.cadence = was; }
            int n = body.chunks.Length;
            int first = -1; for (int i = 0; i < def.segs.Count; i++) if (def.segs[i].legs.Count > 0) { first = i; break; }
            ia = Math.Max(1, first);
            if (ia >= n) throw new ArgumentException("the Maw's def needs a piece with legs behind its head");
            rest0 = (double[])body.rest.Clone();
            lift = new double[n]; segD = new V3[n]; segDHas = new bool[n]; neckD = new double[n]; steerK = new double[n];
            legSw = new bool[body.legs.Length];
            int back = 0; for (int l = 0; l < body.legs.Length; l++) back = Math.Max(back, body.legs[l].i); backRow = back;
            // its slow gait only (a lope): a heavy body does not bound about at a walk
            var R0 = Gaits.Cat; var slow = R0.slow; slow.reach = MawHeavy.Reach; slow.lift = MawHeavy.RunLift;
            runSet = new RunSet { name = R0.name, walkBelow = R0.walkBelow, fastAbove = R0.fastAbove, slowAt = MawHeavy.RunAt, fastAt = 1e9, slow = slow, fast = R0.fast };
            neckLen = 0; for (int i = 0; i < ia; i++) neckLen += rest0[i];
            aimW = new V3(body.hdir.x, 0, body.hdir.z);
            gx = body.chunks[0].p.x; gz = body.chunks[0].p.z;
        }

        /// <summary>The web's reset(): a new run on the same body (the lunge, the mouth and the meals; the body stands where it is).</summary>
        public void Reset()
        {
            state = MawState.Walk; st = 0; t = 0; charge = 0; cool = 0; ext = 0; reachMax = 1; m = 0.08; Rmax = RmaxT = MawRules.Rmax0;
            lockQ = target = lost = held = refuseQ = nearOut = -1; hasLockAt = hasStrikeTo = hasThrowFrom = false;
            fxN = 0; fx = MawFx.None; fxSize = 0; meals = xp = lvls = owed = 0; bolusN = 0;
        }

        /// <summary>The web's input(): a heading to walk and one to aim along, on the ground (any length; nothing when has is false or it is
        /// shorter than 1e-9), and whether the lunge key is down.</summary>
        public void Input(double moveX, double moveZ, bool hasMove, double aimX, double aimZ, bool hasAim, bool hold)
        {
            if (posed) { inMove = false; inHold = false; return; }
            inHold = hold;
            double l = hasMove ? M.Hypot(moveX, moveZ) : 0;
            if (l > 1e-9) { inMove = true; inMoveX = moveX / l; inMoveZ = moveZ / l; } else inMove = false;
            l = hasAim ? M.Hypot(aimX, aimZ) : 0;
            if (l > 1e-9) { inAim = true; inAimX = aimX / l; inAimZ = aimZ / l; } else inAim = false;
        }

        /// <summary>The meal hook (the web's ate()): the field calls this when the struggle of the one in the jaw ends in a meal.</summary>
        public void Ate(int i)
        {
            if (bolusN < bolusT.Length) { bolusT[bolusN] = 0; bolusDone[bolusN] = false; bolusN++; }
            state = MawState.Chew; st = 0; meals++;
            if (held == i) held = -1;
        }

        /// <summary>The web's setPose().</summary>
        public void SetPose(bool on) { posed = on; if (on) { inMove = false; inHold = false; if (state == MawState.Coil) state = MawState.Walk; } }

        /// <summary>Meals to the next level (need()).</summary>
        public int Need { get { return MawRules.LevelBase + MawRules.LevelGrow * lvls; } }
        /// <summary>The open mouth's radius, and the capsule's half-width (jawW), in walker units.</summary>
        public double JawW { get { return Rmax * U; } }
        /// <summary>How far a strike at this charge throws the head, from where it rests.</summary>
        public double ReachAt(double ch) { return neckLen * (MawRules.Strike0 + MawRules.Strike1 * ch); }

        static double Wrap(double a) { return ((a + Math.PI) % TAU + TAU) % TAU - Math.PI; }
        static double Clamp(double x, double a, double b) { return x < a ? a : x > b ? b : x; }
        static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        static V3 Vel(ref Chunk c) { V3 v = V3.Sub(c.p, c.prev); v.Mul(BodyK.hz); return v; }

        // may it eat that one (edible()): alive, in no jaw, on the field's menu, and it fits the mouth (fits())
        public bool Edible(int q)
        {
            var F = field; if (F == null || q < 0 || q >= F.Count) return false;
            if (!F.Alive(q) || F.Held(q) || !F.Food(q)) return false;
            return Fits(q);
        }
        public bool Fits(int q) { return field.Length(q) <= 2 * (Rmax * U) * MawRules.Gate; }

        /// <summary>The web's step(maw, dt): after the field's own step.</summary>
        public void Step(double dt)
        {
            if (dt <= 0) return;
            var F = field; var b = body; var C = b.chunks; int N = C.Length;
            t += dt; if (cool > 0) cool -= dt;
            neckLen = 0; for (int i = 0; i < ia; i++) neckLen += rest0[i];
            bool hasAimT = inAim || inMove; double aimTx = inAim ? inAimX : inMoveX, aimTz = inAim ? inAimZ : inMoveZ;
            double fwdA = M.Atan2(b.hdir.z, b.hdir.x), aimA = hasAimT ? M.Atan2(aimTz, aimTx) : fwdA;
            aimW.Set(M.Cos(aimA), 0, M.Sin(aimA));
            // ---- the lunge: the body holds, the neck throws the head ----
            bool move = false; double mvx = 0, mvz = 0;
            if (state == MawState.Walk)
            {
                if (!caught && inMove) { move = true; mvx = inMoveX; mvz = inMoveZ; }
                // the mouth opens a little as food comes near
                double near = 1e9, r6 = Rmax * U * 6;
                if (F != null)
                {
                    double bd = r6; int o = -1;
                    for (int q = 0, nq = F.Count; q < nq; q++) { if (!Edible(q)) continue; V3 p = F.Point(q, 0); double d = M.Hypot(p.x - gx, p.z - gz); if (d < bd) { bd = d; o = q; } }
                    if (o >= 0) near = bd / r6;
                }
                double want0 = 0.07 + 0.03 * M.Sin(t * 1.7) + (near < 1 ? 0.16 * (1 - near) : 0); m += (want0 - m) * Math.Min(1, 5 * dt);
                if (inHold && cool <= 0 && !caught) { state = MawState.Coil; charge = 0; }
            }
            else if (state == MawState.Coil)
            {
                charge = Math.Min(1, charge + dt / MawRules.Coil);
                { double rc = ReachAt(charge); lockQ = LockOn(rc, aimA); hasLockAt = lockQ >= 0; if (hasLockAt) lockAt = StrikeAt(lockQ, rc); }
                m += ((0.22 + 0.5 * charge) - m) * Math.Min(1, 9 * dt);
                if (caught) state = MawState.Walk;
                else if (!inHold)
                {
                    if (charge < MawRules.MinCharge) state = MawState.Walk;
                    else
                    {
                        double ch = charge, reach = ReachAt(ch);
                        int best = lockQ >= 0 && Edible(lockQ) ? lockQ : LockOn(reach, aimA);   // what the indicator showed is what it strikes
                        RestHead(aimW, out rh);
                        if (best >= 0) strikeTo = StrikeAt(best, reach);
                        else { strikeTo = default(MawStrike); strikeTo.x = rh.x + aimW.x * reach; strikeTo.y = rh.y - neckLen * 0.15; strikeTo.z = rh.z + aimW.z * reach; }
                        hasStrikeTo = true;
                        target = best; reachMax = reach; lost = best >= 0 && F.Evades(best, ch) ? best : -1;
                        cool = MawRules.Cool;
                        throwFrom = MouthAt(); hasThrowFrom = true;   // the capsule starts where the jaw rests
                        state = MawState.Lunge; st = 0; ext = 1e-4;
                    }
                }
            }
            else if (state == MawState.Lunge)
            {
                st += dt; m += (1 - m) * Math.Min(1, 30 * dt);
                if (target >= 0 && target != lost && F.Alive(target) && !F.Held(target)) { strikeTo = StrikeAt(target, reachMax); hasStrikeTo = true; }   // the head follows what it is after while it is thrown
                double u = Math.Min(1, st / MawRules.Out); ext = Math.Max(1e-4, reachMax * (1 - (1 - u) * (1 - u)));
                if (st > MawRules.Out + MawRules.Hold) { state = MawState.Miss; st = 0; fxN++; fx = MawFx.Miss; fxSize = 0; }
            }
            else if (state == MawState.Hold)
            {   // the catch thrashes in the jaw; the neck draws it back
                st += dt; m += (0.42 + 0.14 * M.Sin(st * 31) - m) * Math.Min(1, 20 * dt);
                int o = held;
                if (o < 0 || F == null || !F.Alive(o) || !F.HeldByMaw(o)) { held = -1; state = MawState.Miss; st = 0; }   // gone without a meal (a meal sets chew)
                else if (st > MawRules.Struggle + 0.8) F.Kill(o);   // a safety: it is eaten
            }
            else if (state == MawState.Chew)
            {
                st += dt; double tt = st; m = tt < 0.07 ? Lerp(m, 0, 0.6) : 0.02 + 0.16 * Math.Max(0, M.Sin((tt - 0.1) * 17)) * Math.Max(0, 1 - tt / 0.75);
                if (tt > 0.8) state = MawState.Walk;
            }
            else if (state == MawState.Miss)
            {
                st += dt; m += (0 - m) * Math.Min(1, 30 * dt);
                if (st > MawRules.Back + MawRules.Miss) state = MawState.Walk;
            }
            if (state != MawState.Lunge && state != MawState.Coil && ext > 0)
            {
                ext = Math.Max(0, ext - reachMax * dt / (state == MawState.Hold ? MawRules.Struggle * 1.1 : MawRules.Back));
                if (ext <= 0) { hasStrikeTo = false; target = -1; }
            }
            // ---- the person is its brain: somewhere to walk, or nowhere; coiled, it turns to face the aim where it stands ----
            // the target is on the surface under the head, so "close" means close along it (a head up in the air is not far from it)
            V3 hd = C[0].p, sp0; b.surf.Project(hd.x, hd.y, hd.z, out sp0); double sx = sp0.x, sy = sp0.y, sz = sp0.z;
            V3 nS = C[ia].n; bool flat = nS.y > 0.8; double sp = def.speed, strd = def.stride * 0.5;
            bool hasWant = false; double wantX = 0, wantZ = 0;
            if (state == MawState.Coil && flat)
            {   // coiled, it turns to face the aim where it stands
                double to = move ? M.Atan2(mvz, mvx) : aimA, d = Wrap(to - M.Atan2(b.hdir.z, b.hdir.x)), r = M.Sign(d) * Math.Min(Math.Abs(d), 5 * dt), a0 = M.Atan2(b.hdir.z, b.hdir.x) + r;
                b.hdir.Set(M.Cos(a0), 0, M.Sin(a0));
            }
            b.S.speed = MawRules.WalkSpeed;
            if (move)
            {
                // on the level it is driven as the Walker Bestiary drives its creatures: a destination well ahead ...
                if (flat)
                {
                    b.target.Set(sx + mvx * strd * MawRules.WalkAhead, sy, sz + mvz * strd * MawRules.WalkAhead);
                    // ... and the hand is felt at once: the body swings to the new heading and is driven to its speed from the shoulders,
                    // slower while it is still turning, so it plants and turns instead of sliding on the way it was going
                    if (state != MawState.Coil)
                    {
                        double a0 = M.Atan2(b.hdir.z, b.hdir.x), d = Wrap(M.Atan2(mvz, mvx) - a0), a1 = a0 + M.Sign(d) * Math.Min(Math.Abs(d), MawRules.WalkTurn * dt);
                        b.hdir.Set(M.Cos(a1), 0, M.Sin(a1));
                        double v = sp * MawRules.WalkSpeed * MawRules.WalkTop * (MawRules.WalkFace + (1 - MawRules.WalkFace) * Math.Max(0, M.Cos(Wrap(M.Atan2(mvz, mvx) - a1))));
                        hasWant = true; wantX = mvx * v; wantZ = mvz * v;
                    }
                }
                else { hasWant = true; wantX = mvx * sp; wantZ = mvz * sp; }
                if (!flat)
                {   // on a wall: the heading along it, and up it for what points into it
                    double wn = mvx * nS.x + mvz * nS.z; double tx = mvx - nS.x * wn, ty = -nS.y * wn, tz = mvz - nS.z * wn;
                    { double ux = -nS.x * nS.y, uy = 1 - nS.y * nS.y, uz = -nS.z * nS.y, ul = M.Hypot(ux, uy, uz); if (ul == 0) ul = 1; tx -= ux / ul * wn; ty -= uy / ul * wn; tz -= uz / ul * wn; }
                    double tl = M.Hypot(tx, ty, tz);
                    if (tl > 0.05)
                    {
                        tx /= tl; ty /= tl; tz /= tl;
                        // turn the heading toward that, about the wall's normal, at up to 5 rad/s
                        double hx = b.hdir.x, hy = b.hdir.y, hz = b.hdir.z, cs = hx * tx + hy * ty + hz * tz, cx = hy * tz - hz * ty, cy = hz * tx - hx * tz, cz = hx * ty - hy * tx;
                        double ang = M.Atan2(cx * nS.x + cy * nS.y + cz * nS.z, cs); if (Math.Abs(ang) > Math.PI - 0.05) ang = Math.PI;
                        double r = M.Sign(ang != 0 ? ang : 1) * Math.Min(Math.Abs(ang), 5 * dt), co = M.Cos(r), si = M.Sin(r), ndt = nS.x * hx + nS.y * hy + nS.z * hz;
                        b.hdir.Set(hx * co + (nS.y * hz - nS.z * hy) * si + nS.x * ndt * (1 - co), hy * co + (nS.z * hx - nS.x * hz) * si + nS.y * ndt * (1 - co), hz * co + (nS.x * hy - nS.y * hx) * si + nS.z * ndt * (1 - co));
                        double hn = nS.x * b.hdir.x + nS.y * b.hdir.y + nS.z * b.hdir.z; b.hdir.x -= nS.x * hn; b.hdir.y -= nS.y * hn; b.hdir.z -= nS.z * hn;
                        if (b.hdir.Length() < 1e-4) b.hdir.Set(tx, ty, tz);
                        b.hdir.Normalize();
                    }
                    b.target.Set(sx + b.hdir.x * strd * 0.6, sy + b.hdir.y * strd * 0.6, sz + b.hdir.z * strd * 0.6);
                }
            }
            else if (state == MawState.Coil) b.target.Set(sx + aimW.x * strd, sy, sz + aimW.z * strd);
            else b.target.Set(sx + b.hdir.x * strd * 0.6, sy + b.hdir.y * strd * 0.6, sz + b.hdir.z * strd * 0.6);   // somewhere it is already facing, and close: it stands
            Heavy(dt, ref hasWant, ref wantX, ref wantZ, move, flat);
            // ---- the body, a tick at a time, with the neck's pushes between ----
            int n = (int)Clamp(Math.Floor(dt * 120 + 0.5), 1, 12); double hs = dt / n;
            double gain = 1; if (!hasWant && flat && !move) { hasWant = true; wantX = 0; wantZ = 0; gain = MawRules.WalkBrake; }   // let go (or coiled) on level ground: it stops where it stands
            // free: walking on the level under the person's hand; the wave's phase goes round once a stride
            bool free = move && flat && state != MawState.Coil;
            if (free) { V3 v = Vel(ref C[ia]); double pv = M.Hypot(v.x, v.z); wph = (wph + dt * TAU * pv / Math.Max(1e-3, def.stride * 2)) % (TAU * 64); }
            // body first, feet after: under the hand on the level the body itself is sent at the wanted velocity (CreatureBody.steer)
            if (hasWant && flat)
            {
                for (int i = 0; i < N; i++) steerK[i] = i < ia ? 0 : MawRules.WalkHand0 + (MawRules.WalkHand1 - MawRules.WalkHand0) * (i - ia) / Math.Max(1, N - 1 - ia);
                b.steer = new BodySteer { on = true, x = wantX, y = 0, z = wantZ, grip = MawRules.WalkGrip, k = steerK };
            }
            else b.steer = default(BodySteer);
            for (int i = 0; i < n; i++) { Neck(hs); Torso(hs, hasWant, wantX, wantZ, free, gain); b.Step(hs); }
            if (posed) Pose(dt);
            if (state != MawState.Coil) { lockQ = -1; hasLockAt = false; nearOut = -1; refuseQ = -1; }
            ShowLift();
            // ---- whatever the open mouth meets, while it is thrown ----
            if (state == MawState.Lunge && st > 0)
            {   // not on the frame it lets go: the head is seen thrown before the jaw shuts
                V3 mo = MouthAt(), A = hasThrowFrom ? throwFrom : mo; int got = -1;
                if (target >= 0 && target != lost && Edible(target) && MissBy(target, A, mo, MawRules.Assist) <= 0) got = target;   // the locked prey: the wider (assist) ring
                if (got < 0 && F != null) for (int q = 0, nq = F.Count; q < nq; q++) { if (q == lost || !Edible(q)) continue; if (MissBy(q, A, mo, 0) <= 0) { got = q; break; } }
                if (got >= 0)
                {
                    fxN++; fxSize = F.Length(got);
                    var r = F.Grab(got);
                    if (r == MawGrab.Held) { held = got; state = MawState.Hold; st = 0; fx = MawFx.Hit; }
                    else if (r == MawGrab.Swallowed) { Ate(got); fx = MawFx.Hit; }
                    else { fx = MawFx.Stung; state = MawState.Miss; st = 0; }
                }
            }
            else if (state != MawState.Lunge) hasThrowFrom = false;
            if (held >= 0 && F != null && F.Alive(held) && F.HeldByMaw(held)) HoldAt(held);
            // ---- a meal travels down, then counts ----
            Rmax += (RmaxT - Rmax) * Math.Min(1, 2.2 * dt);
            for (int i = 0; i < bolusN; i++) { bolusT[i] += dt; if (!bolusDone[i] && bolusT[i] > 0.5) { bolusDone[i] = true; Eaten(); } }
            { int w = 0; for (int i = 0; i < bolusN; i++) if (bolusT[i] < 1.1) { bolusT[w] = bolusT[i]; bolusDone[w] = bolusDone[i]; w++; } bolusN = w; }
            gx = C[0].p.x; gz = C[0].p.z;   // pin: its creature stands where the head is
        }

        // eaten(): a meal counts toward a level; at a level the person may pick a part (owed). The picking is not here
        void Eaten()
        {
            xp++;
            if (xp >= Need) { xp -= Need; lvls++; owed++; }
        }

        /// <summary>Bolus timers still travelling down the neck (for a drawing of the swallow): how many, and each one's age in seconds.</summary>
        public int Boluses { get { return bolusN; } }
        public double BolusAge(int i) { return bolusT[i]; }

        /// <summary>The web's view().</summary>
        public void View(out MawView v)
        {
            v = default(MawView); var C = body.chunks; int N = C.Length;
            double wx = 0, wy = 0, wz = 0; for (int i = ia; i < N; i++) { wx += C[i].p.x; wy += C[i].p.y; wz += C[i].p.z; }
            { double k = 1.0 / (N - ia); wx *= k; wy *= k; wz *= k; }
            v.x = wx; v.y = wy; v.z = wz;
            double len = 0; for (int i = 0; i < rest0.Length; i++) len += rest0[i]; v.len = len;
            V3 nm = C[ia].n; double vx = 0, vz = 0; for (int i = ia; i < N; i++) { vx += C[i].p.x - C[i].prev.x; vz += C[i].p.z - C[i].prev.z; }
            double kv = BodyK.hz / (N - ia);
            v.velX = vx * kv; v.velZ = vz * kv; v.nx = nm.x; v.ny = nm.y; v.nz = nm.z; v.wall = Clamp(1 - nm.y, 0, 1);
            v.aimX = aimW.x; v.aimZ = aimW.z; v.hdX = body.hdir.x; v.hdZ = body.hdir.z;
            v.coil = state == MawState.Coil ? charge : 0; v.strikeOut = ext > 0; v.fxN = fxN; v.fx = fx;
            int q = state == MawState.Coil ? lockQ : state == MawState.Lunge ? target : -1;
            if (q >= 0 && field != null && field.Alive(q)) { V3 p = field.Point(q, field.Points(q) >> 1); v.hasLock = true; v.lockX = p.x; v.lockY = p.y; v.lockZ = p.z; }
            v.hit = hasLockAt && lockQ >= 0 && lockAt.hit;
        }

        // pose(): posed, the spine is drawn straight along its heading, head to tail, each piece at its rest length from the torso's middle
        void Pose(double dt)
        {
            var b = body; var C = b.chunks; int N = C.Length; double hx = b.hdir.x, hz = b.hdir.z, k = Math.Min(1, dt * 5);
            double mx = 0, mz = 0; for (int i = 0; i < N; i++) { mx += C[i].p.x; mz += C[i].p.z; } mx /= N; mz /= N;
            double tot = 0; for (int i = 0; i < N - 1; i++) tot += rest0[i]; double s0 = tot / 2;
            for (int i = 0; i < N; i++)
            {
                double tx = mx + hx * s0, tz = mz + hz * s0, dx = (tx - C[i].p.x) * k, dz = (tz - C[i].p.z) * k;
                C[i].p.x += dx; C[i].p.z += dz; C[i].prev.x += dx; C[i].prev.z += dz; C[i].prev.x += (C[i].p.x - C[i].prev.x) * k; C[i].prev.z += (C[i].p.z - C[i].prev.z) * k;
                if (i < N - 1) s0 -= rest0[i];
            }
        }
    }
}
