// Forge.Motion: a creature's body as physics, after Rain World. A port of packages/motion/creature-body.js, line for line
// (the JavaScript path: games/the-maw/engine/src/body.rs is the same arithmetic again in Rust).
//
// The body is a few round masses (chunks) joined by springs. Nothing poses it: the AI pushes on the chunks, the legs hold them
// up where they stand on the ground, and everything else is gravity, momentum and the joints between them.
//
//   chunks    one round mass per body piece; a body drawn in one piece gets three (head, middle, tail end) held nearly straight
//   legs      each foot plants and holds; while a chunk's feet are down they carry it at standing height and grip the ground, so
//             it is pushed along; lift too many and it sags, knock it off its feet and it falls until they find the ground again.
//             Feet step on the shared gait rules (Gaits) and are solved with IK
//   steering  the AI's only handle: a heading and a speed. It pulls the head chunk; the rest follows through the joints
//   water     swim mode: no gravity, the body floats at its cruising height, water drags across the body far more than along it,
//             a wave runs down the chunks and the legs fold back and paddle
//
// It draws nothing. Each Step it writes `skel` (Skeleton) and any look draws that.
//
//   var body = new CreatureBody(def, new BodyOptions { H = ground, surface = world, startX = 0, startZ = 0, yaw = 0 });
//   body.target = new V3(x, y, z); body.SetMode(MoveMode.Walk);
//   body.Step(dt);                          // fixed substeps inside (K.hz a second); then read body.skel
//   body.Poke(chunk, impulse);              // an impulse, in world units a second
//   body.steer = new BodySteer { on = true, x = .., z = .. };   // a hand on it: the velocity the whole body is sent at
//   body.Lift(dy);                          // pick it up and let it drop
//   body.SetRun(Gaits.Cat);                 // opt in to running gaits: above the set's slowAt leg lengths a second its feet go on a clock
//
// Kept from the web so the numbers match: every constant, the order of every sum, the reuse of last substep's values where the
// web reuses them. Changed: the web's objects are arrays of structs here (chunks, legs, arms; joints, bone lengths and leg
// weights in flat arrays beside them), nothing is allocated after the constructor, and there is no randomness anywhere in it.
using System;

namespace Forge.Motion
{
    /// <summary>How the body is tuned; per unit of mass (every chunk weighs the same). The web's K.</summary>
    public static class BodyK
    {
        public const double hz = 120;          // substeps a second
        public const double g = 9.8;           // gravity
        public const double hold = 260, holdD = 34;   // a planted foot's push toward standing height, and its damping
        public const double drive = 9;         // how hard gripping feet push the body toward the speed it wants
        public const double climb = 1.5;       // more of it, in proportion, while any part of the body is tilted off level
        public const double turn = 26;         // the twist about the middle when turning in place
        public const double air = 0.25;        // drag in the air
        public const double waterAlong = 0.9, waterAcross = 6, waterUp = 3, waterFloat = 9, waterFloatD = 6, waterThrust = 7, waterWave = 7;
        public const double bendStiff = 1, bendSoft = 0.12;
    }

    /// <summary>The live settings a page turns (the web's S): shared by reference, read every substep.</summary>
    public sealed class BodySettings
    {
        public double speed = 1, stride = 1, lift = 1, height = 1;
        public StepGait gait = StepGait.Alt;
    }

    public sealed class BodyOptions
    {
        /// <summary>The ground height. Null: flat at 0.</summary>
        public IHeightField H;
        /// <summary>The world it stands on (ground, towers, walls). Null: the ground H alone.</summary>
        public Surface surface;
        /// <summary>Null: as the def says (def.climb).</summary>
        public bool? climb;
        /// <summary>A long climber also holds on with its underside.</summary>
        public bool belly;
        public BodySettings S;
        public double startX, startZ, yaw;
        /// <summary>Fly mode: the highest thing below (x, z); the body is held above it. Null: the ground.</summary>
        public IHeightField ceil;
    }

    /// <summary>A hand on the body: the velocity the whole body is sent at. k: how much of it, per chunk (null: all of it).
    /// grip: the least each chunk counts as gripping while it is held.</summary>
    public struct BodySteer
    {
        public bool on;
        public double x, y, z, grip;
        public double[] k;
    }

    public struct Chunk
    {
        public int seg;
        public double lz;
        public V3 p, prev, f, n;
        public double sup, legW, r, d, grip;
    }

    public struct Leg
    {
        public int seg, side, i, src, group;
        public V3 hipLocal, restLocal, foot, from, to, home, plane;
        public double len, u, extra, err;
        public bool stepping, planted, ran;
        /// <summary>Bone count; where its bone lengths are in legLens, its joints (bones + 1) in legJ, its chunk weights in legWt.</summary>
        public int bones, lens0, j0, w0;
        public bool hasPole;
        public double poleF, poleU;
    }

    public struct Arm
    {
        public int seg, side, src;
        public V3 mount, restDir, plane;
        public bool planeSet;
        public int bones, lens0, j0;
        public double rate, phase, ground;
    }

    public sealed class CreatureBody
    {
        public readonly WalkerDef def;
        public readonly IHeightField H;
        public readonly IHeightField ceil;
        public readonly Surface world, surf;
        public readonly bool climb, belly, rigid;
        public readonly BodySettings S;

        public MoveMode mode = MoveMode.Walk;
        public double t, acc, alt;
        public V3 target, hdir;
        public double vWant, pace, wavePh, cling, grip, runBob;
        bool gripSet;
        public BodySteer steer;

        public readonly double len0;
        public readonly double[] segZ;
        public readonly int[] segChunk;
        public readonly double[] rest;
        public readonly double[] slope;

        public readonly Chunk[] chunks;
        public readonly Leg[] legs;
        public readonly Arm[] arms;
        /// <summary>Flat beside the legs: bone lengths, joints, and each leg's share of each chunk (legs x chunks).</summary>
        public readonly double[] legLens; public readonly V3[] legJ; public readonly double[] legWt;
        /// <summary>Flat beside the arms: bone lengths, joints, and each bone's beat (degrees) and lag (turns).</summary>
        public readonly double[] armLens; public readonly V3[] armJ; public readonly double[] armAmps, armLags;

        public readonly Skeleton skel;

        // running: the gait set, how eager (at), the gait it is in (0 none, 1 slow, 2 fast) and where in the stride
        RunSet runSet; double runAt; int runGait; double runPhase; bool runPhaseSet;
        public RunSet Run { get { return runSet; } }
        /// <summary>0 not running, 1 the set's slow gait, 2 its fast one.</summary>
        public int RunGaitNow { get { return runSet == null ? 0 : runGait; } }
        public double RunPhase { get { return runPhase; } }

        // per-def numbers, resolved once
        readonly double[] segH; readonly double defTurn, defCadence, defCarry;
        readonly double swWaves, swAmp, swAmpPow, swBend, swSpeed, flRise, flFold, flLag;
        readonly V3[] wingLoc;
        static readonly V3 UP = new V3(0, 1, 0);

        public CreatureBody(WalkerDef def, BodyOptions opts = null)
        {
            if (opts == null) opts = new BodyOptions();
            this.def = def; H = opts.H ?? new FlatGround(0);
            // what it stands on: the world's surface, or only its ground when the creature cannot climb
            world = opts.surface ?? Surface.Heightfield(H);
            climb = opts.climb ?? def.climb; belly = opts.belly;
            surf = climb ? world : world.GroundOnly();
            S = opts.S ?? new BodySettings();
            ceil = opts.ceil;
            hdir = new V3(0, 0, 1); Heading = opts.yaw;
            double yaw = Heading, fx = M.Sin(yaw), fz = M.Cos(yaw);
            var segs = def.segs; int ns = segs.Count; rigid = ns == 1;

            defTurn = def.turn != 0 ? def.turn : 1.4; defCadence = def.cadence != 0 ? def.cadence : 1; defCarry = def.carry;
            var FL = def.floatDef; var SW = FL != null ? FL.swim : null;
            swWaves = SW != null && SW.waves.HasValue ? SW.waves.Value : 0.9; swAmp = SW != null && SW.amp.HasValue ? SW.amp.Value : 1;
            swAmpPow = SW != null && SW.ampPow.HasValue ? SW.ampPow.Value : 1.6; swBend = SW != null && SW.bend.HasValue ? SW.bend.Value : 1; swSpeed = SW != null && SW.speed.HasValue ? SW.speed.Value : 1;
            flRise = FL != null && FL.rise.HasValue ? FL.rise.Value : 0.9; flFold = FL != null && FL.fold.HasValue ? FL.fold.Value : 0.45; flLag = FL != null && FL.lag.HasValue ? FL.lag.Value : 0.9;
            segH = new double[ns]; for (int i = 0; i < ns; i++) segH[i] = segs[i].h;

            // ---- the pieces, where they stand along the body (z forward from the head piece's origin) ----
            segZ = new double[ns]; double back = 0;
            for (int i = 0; i < ns; i++) { back -= i != 0 ? segs[i].gap : 0; segZ[i] = back; }
            int nl = 0, nb = 0, na = 0, nab = 0;
            for (int i = 0; i < ns; i++)
            {
                foreach (var l in segs[i].legs) { nl += 2; nb += 2 * l.fracs.Length; }
                foreach (var a in segs[i].arms) if (a.flap != null) { na += 2; nab += 2 * a.fracs.Length; }
            }
            // the middle leg length (the upper one of two)
            if (nl > 0)
            {
                var ll = new double[nl / 2]; int q = 0;
                for (int i = 0; i < ns; i++) foreach (var l in segs[i].legs) ll[q++] = l.len;
                Array.Sort(ll); len0 = ll[ll.Length >> 1];
            }
            else len0 = 1;

            // ---- chunks ----
            int nc = rigid ? 3 : ns;
            chunks = new Chunk[nc];
            if (rigid)
            {
                double zB, zF; Extent(segs[0], out zB, out zF);
                MakeChunk(0, 0, zF * 0.55, opts.startX, opts.startZ, fx, fz); MakeChunk(1, 0, 0, opts.startX, opts.startZ, fx, fz); MakeChunk(2, 0, zB * 0.55, opts.startX, opts.startZ, fx, fz);
                segChunk = new[] { 1 };
            }
            else
            {
                segChunk = new int[ns];
                for (int i = 0; i < ns; i++) { MakeChunk(i, i, 0, opts.startX, opts.startZ, fx, fz); segChunk[i] = i; }
            }
            rest = new double[nc - 1];
            for (int i = 0; i + 1 < nc; i++) rest[i] = chunks[i].p.Dist(chunks[i + 1].p);

            // ---- legs: mirrored pairs, front to back, as the Walker builds them ----
            legs = new Leg[nl]; legLens = new double[nb]; legJ = new V3[nb + nl]; legWt = new double[nl * nc];
            int li = 0, lo = 0, jo = 0, cL = 0, cR = 0;
            for (int si = 0; si < ns; si++)
            {
                var sd = segs[si];
                for (int src = 0; src < sd.legs.Count; src++)
                {
                    var ld = sd.legs[src];
                    for (int sideK = 0; sideK < 2; sideK++)
                    {
                        int side = sideK == 0 ? 1 : -1;
                        double a = ld.ang * M.DEG;
                        var hip = new V3(ld.hip[0] * side, ld.hip[1], ld.hip[2]);
                        var rv = new V3(M.Sin(a) * side, 0, M.Cos(a)); rv.Mul(ld.len * ld.reach);
                        var restL = hip; restL.Add(rv);
                        var L = new Leg
                        {
                            seg = si, side = side, i = side > 0 ? cL++ : cR++, src = src, hipLocal = hip, restLocal = restL, len = ld.len,
                            plane = new V3(1, 0, 0), planted = true, bones = ld.fracs.Length, lens0 = lo, j0 = jo, w0 = li * nc,
                            hasPole = ld.pole != null, poleF = ld.pole != null ? ld.pole[0] : 0, poleU = ld.pole != null ? ld.pole[1] : 0,
                        };
                        for (int k = 0; k < L.bones; k++) legLens[lo + k] = ld.fracs[k] * ld.len;
                        lo += L.bones; jo += L.bones + 1;
                        // which chunks this leg holds up: its own piece's chunk, or (one rigid piece) the chunks either side of its hip
                        if (rigid)
                        {
                            double z = hip.z;
                            if (z >= chunks[0].lz) legWt[L.w0] = 1;
                            else if (z <= chunks[nc - 1].lz) legWt[L.w0 + nc - 1] = 1;
                            else for (int k = 0; k + 1 < nc; k++) if (z <= chunks[k].lz && z >= chunks[k + 1].lz)
                            {
                                double dz = chunks[k].lz - chunks[k + 1].lz; if (dz == 0) dz = 1;
                                double tt = (chunks[k].lz - z) / dz; legWt[L.w0 + k] = 1 - tt; legWt[L.w0 + k + 1] = tt;
                            }
                        }
                        else legWt[L.w0 + si] = 1;
                        for (int k = 0; k < nc; k++) chunks[k].legW += legWt[L.w0 + k];
                        legs[li++] = L;
                    }
                }
            }
            for (int i = 0; i < nl; i++) legs[i].group = (legs[i].i + (legs[i].side > 0 ? 0 : 1)) % 2;

            // wings beat on the same clock as the walker's (forward kinematics, no physics)
            arms = new Arm[na]; armLens = new double[nab]; armJ = new V3[nab + na]; armAmps = new double[nab]; armLags = new double[nab];
            int ai = 0, alo = 0, ajo = 0, maxArm = 0;
            for (int si = 0; si < ns; si++)
            {
                var sd = segs[si];
                for (int src = 0; src < sd.arms.Count; src++)
                {
                    var ad = sd.arms[src]; var F = ad.flap;
                    if (F == null) continue;
                    for (int sideK = 0; sideK < 2; sideK++)
                    {
                        int side = sideK == 0 ? 1 : -1;
                        var rd = new V3((ad.rest[0] - ad.mount[0]) * side, ad.rest[1] - ad.mount[1], ad.rest[2] - ad.mount[2]); rd.Normalize();
                        var A = new Arm
                        {
                            seg = si, side = side, src = src, mount = new V3(ad.mount[0] * side, ad.mount[1], ad.mount[2]), restDir = rd,
                            bones = ad.fracs.Length, lens0 = alo, j0 = ajo, rate = F.rate, phase = F.phase, ground = F.ground.HasValue ? F.ground.Value : 1,
                        };
                        for (int k = 0; k < A.bones; k++)
                        {
                            armLens[alo + k] = ad.fracs[k] * ad.len;
                            // the web: amps = F.amps || [26, 20, 16], then amps[i] ?? 12 (and lags the same way, ?? 0.2)
                            armAmps[alo + k] = F.amps != null ? (k < F.amps.Length ? F.amps[k] : 12) : (k < 3 ? (k == 0 ? 26 : k == 1 ? 20 : 16) : 12);
                            armLags[alo + k] = F.lags != null ? (k < F.lags.Length ? F.lags[k] : 0.2) : (k < 3 ? (k == 0 ? 0 : k == 1 ? 0.1 : 0.22) : 0.2);
                        }
                        alo += A.bones; ajo += A.bones + 1; if (A.bones + 1 > maxArm) maxArm = A.bones + 1;
                        arms[ai++] = A;
                    }
                }
            }
            wingLoc = new V3[maxArm];

            var specs = new LimbSpec[nl + na];
            for (int i = 0; i < nl; i++) specs[i] = new LimbSpec { kind = LimbKind.Leg, seg = legs[i].seg, side = legs[i].side, i = legs[i].i, src = legs[i].src, bones = legs[i].bones };
            for (int i = 0; i < na; i++) specs[nl + i] = new LimbSpec { kind = LimbKind.Wing, seg = arms[i].seg, side = arms[i].side, i = i >> 1, src = arms[i].src, bones = arms[i].bones };
            skel = Skeleton.Create(ns, nc, specs);
            slope = new double[ns];
            Frames();
            for (int i = 0; i < nl; i++) { legs[i].foot = HomeOf(ref legs[i], 0); SolveLeg(ref legs[i]); }
            Write();
        }

        void MakeChunk(int ci, int seg, double lz, double sx, double sz, double fx, double fz)
        {
            var sd = def.segs[seg];
            double z = segZ[seg] + lz;
            var p = new V3(sx + fx * z, 0, sz + fz * z); p.y = H.Height(p.x, p.z) + sd.h * S.height;
            double w = WidthAt(sd, lz); if (w == 0) w = 0.12 * len0;
            chunks[ci] = new Chunk { seg = seg, lz = lz, p = p, prev = p, f = new V3(fx, 0, fz), sup = 0, legW = 0, r = M.Clamp(w, 0.05 * len0, 0.6 * len0), n = new V3(0, 1, 0), d = sd.h * S.height };
        }

        // half the body's width at a point along a piece, from its centre parts as drawn
        static double WidthAt(WalkerSeg sd, double z)
        {
            double m = 0;
            foreach (var e in sd.parts)
            {
                if (e.polys == null || e.mirror) continue;
                double k = e.k * (e.s != 0 ? e.s : 1), cx = e.cx != 0 ? e.cx : 200;
                foreach (var pl in e.polys) for (int j = 0; j < pl.Length; j += 2)
                {
                    double lz = (e.cy - pl[j + 1]) * k; if (Math.Abs(lz - z) < 0.12) m = Math.Max(m, Math.Abs(cx - pl[j]) * k);
                }
            }
            return m;
        }

        static void Extent(WalkerSeg sd, out double zB, out double zF)
        {
            if (sd.zF.HasValue) { zB = sd.zB.HasValue ? sd.zB.Value : 0; zF = sd.zF.Value; return; }
            double lo = 1e9, hi = -1e9;
            foreach (var e in sd.parts) if (e.polys != null)
            {
                double k = e.k * (e.s != 0 ? e.s : 1);
                foreach (var pl in e.polys) for (int j = 1; j < pl.Length; j += 2) { double lz = (e.cy - pl[j]) * k; lo = Math.Min(lo, lz); hi = Math.Max(hi, lz); }
            }
            if (lo < hi) { zB = lo; zF = hi; } else { zB = -0.4; zF = 0.4; }
        }

        /// <summary>The heading, as a yaw: only meaningful on level ground (the real heading is the tangent vector hdir).</summary>
        public double Heading
        {
            get { return M.Atan2(hdir.x, hdir.z); }
            set { hdir.Set(M.Sin(value), 0, M.Cos(value)); }
        }

        // how far each chunk is from the surface, and which way is out of it (smoothed, so a corner turns the body over time)
        void Sense(double h)
        {
            bool swim = mode != MoveMode.Walk; double k = Math.Min(1, h * 12);
            var C = chunks; SurfaceSample s;
            for (int i = 0; i < C.Length; i++)
            {
                if (swim) { C[i].d = C[i].p.y - H.Height(C[i].p.x, C[i].p.z); C[i].n.Set(0, 1, 0); continue; }
                surf.Sample(C[i].p.x, C[i].p.y, C[i].p.z, out s); C[i].d = s.d;
                C[i].n.x += (s.nx - C[i].n.x) * k; C[i].n.y += (s.ny - C[i].n.y) * k; C[i].n.z += (s.nz - C[i].n.z) * k; C[i].n.Normalize();
            }
            // how much of the body is off level: 0 on the ground, 1 once a piece of it is on a wall
            double low = 1; for (int i = 0; i < C.Length; i++) low = Math.Min(low, C[i].n.y);
            cling = Math.Max(0, 1 - low);
        }

        public void SetMode(MoveMode m) { mode = m; }

        /// <summary>An impulse on one chunk, in world units a second.</summary>
        public void Poke(int ci, V3 imp)
        {
            int c = ci < 0 ? 0 : ci > chunks.Length - 1 ? chunks.Length - 1 : ci; double h = 1 / BodyK.hz;
            chunks[c].prev.x -= imp.x * h; chunks[c].prev.y -= imp.y * h; chunks[c].prev.z -= imp.z * h;
        }

        /// <summary>Pick it up (and let it drop).</summary>
        public void Lift(double dy) { for (int i = 0; i < chunks.Length; i++) { chunks[i].p.y += dy; chunks[i].prev.y += dy; } }

        /// <summary>Put the body somewhere else, with no speed. As on the web, to the letter: the web measures every chunk's offset from the
        /// head's position while it is moving the head, so only the head lands at (x, ground + 0.6, z); the other chunks keep their places
        /// (to rounding) and the joints draw the body after the head over the next substeps. Kept, so a teleport here replays the web's.</summary>
        public void Teleport(double x, double z)
        {
            double y = H.Height(x, z) + 0.6;
            for (int i = 0; i < chunks.Length; i++)
            {
                double dx = chunks[i].p.x - chunks[0].p.x, dy = chunks[i].p.y - chunks[0].p.y, dz = chunks[i].p.z - chunks[0].p.z;   // chunks[0].p: already moved, after the first
                chunks[i].p.Set(x + dx, y + dy, z + dz); chunks[i].prev = chunks[i].p;
            }
            target.Set(x, y, z);
        }

        /// <summary>Opt in to running gaits (Gaits.Cat and the like); at: how eager (1: at the set's own speeds).</summary>
        public void SetRun(RunSet set, double at = 1) { runSet = set; runAt = at != 0 ? at : 1; runGait = 0; runPhase = 0; runPhaseSet = false; }
        /// <summary>As the web's `body.run = null`: feet a run left in the air finish their swing as steps.</summary>
        public void ClearRun() { runSet = null; runGait = 0; runPhase = 0; runPhaseSet = false; }

        // the frame of each body piece, from its chunks; tilted sideways by the ground its feet stand on
        void Frames()
        {
            var C = chunks; var sk = skel; int ns = def.segs.Count, n = C.Length;
            V3 f, a, b, c;
            for (int i = 0; i < ns; i++)
            {
                int ci = segChunk[i], ia, ib;
                if (rigid) { ia = 0; ib = n - 1; }
                else { ia = Math.Max(0, i - 1); ib = Math.Min(n - 1, i + 1); }
                f = V3.Sub(C[ia].p, C[ib].p); if (f.LengthSq() < 1e-10) f = hdir; f.Normalize();
                // up: the surface's under the piece, leaned across the slope under its feet, then squared to forward
                V3 nm = C[ci].n;
                c = V3.Cross(nm, f); if (c.LengthSq() < 1e-8) c = V3.Cross(UP, f); if (c.LengthSq() < 1e-8) c.Set(1, 0, 0); c.Normalize();   // side
                a = nm; a.AddScaled(c, -slope[i]); a.Normalize();
                b = V3.Cross(a, f); b.Normalize();                         // x = y cross z
                a = V3.Cross(f, b); a.Normalize();                         // y = z cross x
                sk.segs[i].x = b; sk.segs[i].y = a; sk.segs[i].z = f;
                // the piece's origin: its chunk, or for one rigid piece the line through its chunks at z = 0
                sk.segs[i].o = rigid ? C[1].p : C[ci].p;
            }
            // each chunk's own forward, level: toward the chunk ahead of it (the head: away from the one behind)
            for (int i = 0; i < n; i++)
            {
                if (n < 2) { C[i].f = hdir; continue; }
                f = V3.Sub(i != 0 ? C[i - 1].p : C[0].p, i != 0 ? C[i].p : C[1].p); f.AddScaled(C[i].n, -f.Dot(C[i].n));
                if (f.LengthSq() > 1e-10) { f.Normalize(); C[i].f = f; }
            }
        }

        V3 Local(int seg, V3 v) { return Skeleton.ToWorld(ref skel.segs[seg], v.x, v.y, v.z); }

        /// <summary>Where the leg's foot wants to be: its rest point beside the piece, `lead` seconds ahead at the piece's speed, on the surface.</summary>
        public V3 HomeOf(ref Leg L, double lead)
        {
            int h0 = segChunk[L.seg]; V3 nm = chunks[h0].n, r = L.restLocal; V3 gz = skel.segs[L.seg].z, go = skel.segs[L.seg].o;
            // the rest point, level: along the piece's forward and side, flattened into the tangent plane...
            double fx = gz.x, fy = gz.y, fz = gz.z; double k = fx * nm.x + fy * nm.y + fz * nm.z; fx -= nm.x * k; fy -= nm.y * k; fz -= nm.z * k;
            double fl = M.Hypot(fx, fy, fz); if (fl == 0) fl = 1; fx /= fl; fy /= fl; fz /= fl;
            double sx = nm.y * fz - nm.z * fy, sy = nm.z * fx - nm.x * fz, sz = nm.x * fy - nm.y * fx;     // side = normal x forward
            var o = new V3(go.x + sx * r.x + fx * r.z, go.y + sy * r.x + fy * r.z, go.z + sz * r.x + fz * r.z);
            if (lead != 0)
            {
                V3 v = Vel(ref chunks[h0]); double vn = v.x * nm.x + v.y * nm.y + v.z * nm.z;
                o.x += (v.x - nm.x * vn) * lead; o.y += (v.y - nm.y * vn) * lead; o.z += (v.z - nm.z * vn) * lead;
            }
            // ...then onto the surface nearest it: the ground, or a wall the foot has reached
            V3 p; surf.Project(o.x, o.y, o.z, out p); return p;
        }

        double DistOf(V3 p) { SurfaceSample s; surf.Sample(p.x, p.y, p.z, out s); return s.d; }
        static V3 Vel(ref Chunk c) { V3 v = V3.Sub(c.p, c.prev); v.Mul(BodyK.hz); return v; }

        /// <summary>Move the body on by dt seconds (at most 0.1): whole substeps of 1 / K.hz, the remainder carried over. Then the skeleton is written.</summary>
        public void Step(double dt)
        {
            dt = Math.Min(dt, 0.1); acc += dt;
            double h = 1 / BodyK.hz;
            while (acc >= h) { acc -= h; t += h; Tick(h); }
            Write();
        }

        void Tick(double h)
        {
            var C = chunks; var D = def; bool swim = mode != MoveMode.Walk; int n = C.Length, nLegs = legs.Length;
            Sense(h);
            // ---- the AI's handle: a heading and a speed, in the tangent plane of the surface under the head ----
            V3 n0 = C[0].n; V3 a, c, g;
            hdir.AddScaled(n0, -hdir.Dot(n0)); if (hdir.LengthSq() < 1e-8) hdir = V3.Cross(n0, new V3(1, 0, 0)); hdir.Normalize();   // keep it tangent as the surface turns under it
            c = V3.Sub(target, C[0].p); c.AddScaled(n0, -c.Dot(n0));
            double tdist = c.Length();
            // how far it has to go: along the surface for a creature on the ground; for a climber the whole way to the target,
            // measured from the surface under its head (a target on a roof is behind the wall it is climbing: nearly all of it is "out")
            double dist = tdist;
            if (climb && !swim) { V3 pp; surf.Project(C[0].p.x, C[0].p.y, C[0].p.z, out pp); dist = M.Hypot(target.x - pp.x, target.y - pp.y, target.z - pp.z); }
            a = V3.Cross(hdir, c); double err = tdist > 1e-9 ? M.Atan2(n0.x * a.x + n0.y * a.y + n0.z * a.z, hdir.Dot(c)) : 0;
            double turnRate = defTurn * (0.4 + S.speed) * (swim ? 1.2 : 1);
            if (dist > D.stride * 0.9 || Math.Abs(err) > 0.3)
            {
                double rot = M.Sign(err) * Math.Min(Math.Abs(err), turnRate * h), cs = M.Cos(rot), sn = M.Sin(rot);
                a = V3.Cross(n0, hdir); hdir.Mul(cs); hdir.AddScaled(a, sn); hdir.Normalize();
            }
            double v = dist > D.stride * 0.9 ? D.speed * S.speed * Math.Min(1, dist / (D.stride * 3)) * (swim ? 1.3 : 1) : 0;
            v *= 0.25 + 0.75 * Math.Max(0, tdist > 1e-9 ? hdir.Dot(c) / tdist : 1);
            vWant = v;
            V3 hd = hdir;

            // ---- support: how much of each chunk is held by planted feet ----
            for (int i = 0; i < n; i++) C[i].sup = 0;
            double sd0 = segH[0] * S.height;
            int planted = 0;
            for (int l = 0; l < nLegs; l++) if (legs[l].planted) { planted++; int w0 = legs[l].w0; for (int k = 0; k < n; k++) C[k].sup += legWt[w0 + k]; }
            for (int i = 0; i < n; i++) C[i].sup = C[i].legW > 0 ? Math.Min(1, C[i].sup / C[i].legW) : 0;
            // a long climber (belly) also holds on with its underside: every piece near the surface is carried, legs or not,
            // so the length of it follows the head up a wall instead of hanging from four pairs of feet
            if (belly && !swim) for (int i = 0; i < n; i++) if (C[i].d < sd0 * 2.2) C[i].sup = Math.Max(C[i].sup, 0.85);
            // what grips the ground: planted feet, or (a body with no legs) the belly where it lies on it
            for (int i = 0; i < n; i++) C[i].grip = nLegs != 0 ? C[i].sup : C[i].d < C[i].r * 0.6 ? 0.7 : 0;
            grip = nLegs != 0 ? (double)planted / nLegs : 0; gripSet = true;
            // a legless piece between legged ones is carried by its neighbours through the spine
            for (int i = 0; i < n; i++) if (C[i].legW == 0)
            {
                bool ha = i - 1 >= 0, hb = i + 1 < n; int cnt = (ha ? 1 : 0) + (hb ? 1 : 0);
                C[i].sup = ((ha ? C[i - 1].sup : 0) + (hb ? C[i + 1].sup : 0)) / (cnt != 0 ? cnt : 1) * (nLegs != 0 ? 0.85 : 0);
            }
            // def.carry (0..1): a long neck and tail held up off the ground: every piece is held at its own height with at least this
            // much support all the time, whether or not the feet are down at this instant, as muscle holds a neck
            if (defCarry != 0 && nLegs != 0) for (int i = 0; i < n; i++) C[i].sup = Math.Max(C[i].sup, defCarry);   // the legged pieces too, or the held neck lifts the chest off its feet

            // ---- forces, then Verlet ----
            if (swim || nLegs == 0) wavePh += h * (3 + 6 * Math.Min(1, pace)) * Math.Sqrt(swSpeed);
            BodySteer st = steer;
            for (int i = 0; i < n; i++)
            {
                double sdh = segH[C[i].seg]; V3 vel = Vel(ref C[i]), nm = C[i].n, cf = C[i].f, cp = C[i].p;
                double ax = 0, ay = 0, az = 0;
                V3 fwd = i == 0 ? hd : cf;
                if (!swim)
                {
                    ay -= BodyK.g;
                    // planted feet carry the chunk's weight (wherever the normal points: a wall is a floor on its side), push it
                    // toward standing height along the normal, and damp it
                    double ty = sdh * S.height * (1 + runBob), s = C[i].sup;
                    if (s > 0)
                    {
                        double vn = vel.x * nm.x + vel.y * nm.y + vel.z * nm.z, push = s * (BodyK.hold * (ty - C[i].d) - BodyK.holdD * vn);
                        ay += s * BodyK.g; ax += push * nm.x; ay += push * nm.y; az += push * nm.z;
                    }
                    // steered by a hand (steer, a velocity): the body goes where it is sent first and its feet come after. Each piece is
                    // driven to that velocity in place of "forward along my own length" (k: how much of it, per piece), and it is driven
                    // whether or not its feet are down at this instant (grip: the least it counts as gripping)
                    double sk = st.on ? (st.k != null ? (i < st.k.Length ? st.k[i] : 1) : 1) : 0, gr = st.on ? Math.Max(C[i].grip, st.grip) : C[i].grip;
                    if (gr > 0)
                    {   // gripping: its velocity along the surface goes toward the one it wants
                        double vn = vel.x * nm.x + vel.y * nm.y + vel.z * nm.z, kg = gr * BodyK.drive * (1 + BodyK.climb * cling);
                        double wx = sk != 0 ? fwd.x * v * (1 - sk) + st.x * sk : fwd.x * v, wy = sk != 0 ? fwd.y * v * (1 - sk) + st.y * sk : fwd.y * v, wz = sk != 0 ? fwd.z * v * (1 - sk) + st.z * sk : fwd.z * v;
                        ax += kg * (wx - (vel.x - nm.x * vn)); ay += kg * (wy - (vel.y - nm.y * vn)); az += kg * (wz - (vel.z - nm.z * vn));
                    }
                    if (nLegs == 0 && n > 1)
                    {   // no legs: it slithers, a wave running down it as it goes
                        double tt = (double)i / (n - 1), lat = 0.5 * BodyK.waterWave * swAmp * (0.2 + 0.8 * tt) * len0 * M.Sin(wavePh - Math.PI * 2 * swWaves * tt) * Math.Min(1, pace + 0.3);
                        ax -= (nm.y * cf.z - nm.z * cf.y) * lat; ay -= (nm.z * cf.x - nm.x * cf.z) * lat; az -= (nm.x * cf.y - nm.y * cf.x) * lat;
                    }
                    ax -= vel.x * BodyK.air; ay -= vel.y * BodyK.air; az -= vel.z * BodyK.air;
                }
                else
                {
                    // water: the body floats at its cruising height; drag is far stronger across the body than along it
                    double rise = flRise * len0 + (mode != MoveMode.Walk ? alt : 0), ground = mode == MoveMode.Fly && ceil != null ? ceil.Height(cp.x, cp.z) : H.Height(cp.x, cp.z);
                    double ty = ground + sdh + rise + 0.05 * len0 * M.Sin(wavePh * 0.5 - i * 0.6);
                    ay += BodyK.waterFloat * (ty - cp.y) - BodyK.waterFloatD * vel.y;
                    double along = vel.x * cf.x + vel.z * cf.z, ax0 = vel.x - cf.x * along, az0 = vel.z - cf.z * along;
                    ax -= cf.x * along * BodyK.waterAlong + ax0 * BodyK.waterAcross; az -= cf.z * along * BodyK.waterAlong + az0 * BodyK.waterAcross;
                    // the wave: a sideways push down the body, bigger toward the tail (the ecology's swim numbers)
                    double tt = n > 1 ? (double)i / (n - 1) : 0, A = BodyK.waterWave * swAmp * swBend * (0.12 + 0.88 * M.Pow(tt, swAmpPow)) * len0;
                    double lat = A * M.Sin(wavePh - Math.PI * 2 * swWaves * tt);
                    ax += -cf.z * lat; az += cf.x * lat;
                    // the head pulls toward the heading at the speed it wants
                    if (i == 0) { double along0 = vel.x * hd.x + vel.z * hd.z; ax += hd.x * BodyK.waterThrust * (v - along0); az += hd.z * BodyK.waterThrust * (v - along0); }
                }
                // turning in place: the head is pushed round toward the heading, the tail the other way. A turn of
                // positive yaw is toward the body's left, which is (f.z, 0, -f.x) for a forward f
                if (n > 1 && (i == 0 || i == n - 1))
                {
                    V3 f0 = V3.Sub(C[0].p, C[n - 1].p); f0.AddScaled(nm, -f0.Dot(nm)); f0.Normalize();
                    g = V3.Cross(f0, hd); double tw = nm.x * g.x + nm.y * g.y + nm.z * g.z;      // sin of the angle from the body's line to the heading
                    double k = BodyK.turn * (swim ? 0.6 : 0.3 + 0.7 * (C[0].grip + C[n - 1].grip) / 2) * (i == 0 ? 1 : -1);
                    g = V3.Cross(nm, f0); ax += g.x * tw * k; ay += g.y * tw * k; az += g.z * tw * k;   // the side the body turns toward
                }
                // Verlet
                double nx = cp.x + (cp.x - C[i].prev.x) + ax * h * h, ny = cp.y + (cp.y - C[i].prev.y) + ay * h * h, nz = cp.z + (cp.z - C[i].prev.z) + az * h * h;
                C[i].prev = cp; C[i].p.Set(nx, ny, nz);
            }

            // ---- joints between chunks ----
            for (int it = 0; it < 6; it++)
            {
                for (int i = 0; i + 1 < n; i++) Keep(i, i + 1, rest[i], 1);
                if (rigid && n == 3) Keep(0, 2, rest[0] + rest[1], 1);
                else for (int i = 1; i + 1 < n; i++)
                {
                    // a spine resists sagging between its legs (height only), and folding back on itself
                    double k = swim ? 0.02 : BodyK.bendSoft; V3 ap = C[i - 1].p, bp = C[i + 1].p, cn = C[i].n;
                    double sg = k * (((ap.x + bp.x) / 2 - C[i].p.x) * cn.x + ((ap.y + bp.y) / 2 - C[i].p.y) * cn.y + ((ap.z + bp.z) / 2 - C[i].p.z) * cn.z);
                    C[i].p.x += sg * cn.x; C[i].p.y += sg * cn.y; C[i].p.z += sg * cn.z;
                    double d = ap.Dist(bp), min = 0.75 * (rest[i - 1] + rest[i]);
                    if (d < min) Keep(i - 1, i + 1, min, 0.5);
                }
            }

            // ---- the ground ----
            for (int i = 0; i < n; i++)
            {
                SurfaceSample s; surf.Sample(C[i].p.x, C[i].p.y, C[i].p.z, out s);
                double lo = C[i].r * 0.35;
                if (!swim && s.d < lo)
                {
                    // pushed back out along the normal; what ran along the surface drags
                    double push = lo - s.d; C[i].p.x += s.nx * push; C[i].p.y += s.ny * push; C[i].p.z += s.nz * push;
                    double vx = C[i].p.x - C[i].prev.x, vy = C[i].p.y - C[i].prev.y, vz = C[i].p.z - C[i].prev.z, vn = vx * s.nx + vy * s.ny + vz * s.nz, keep = Math.Min(0, vn);   // as it always was: motion out of the surface stops, motion into it carries on
                    C[i].prev.x = C[i].p.x - ((vx - s.nx * vn) * 0.6 + s.nx * keep); C[i].prev.y = C[i].p.y - ((vy - s.ny * vn) * 0.6 + s.ny * keep); C[i].prev.z = C[i].p.z - ((vz - s.nz * vn) * 0.6 + s.nz * keep);
                }
                else if (swim)
                {
                    double gy = H.Height(C[i].p.x, C[i].p.z) + C[i].r * 0.35;
                    if (C[i].p.y < gy) { C[i].p.y = gy; if (C[i].prev.y < gy) C[i].prev.y = gy; double vx = C[i].p.x - C[i].prev.x, vz = C[i].p.z - C[i].prev.z; C[i].prev.x = C[i].p.x - vx * 0.6; C[i].prev.z = C[i].p.z - vz * 0.6; }
                }
            }
            Frames();
            Feet(h);
            V3 hv = Vel(ref C[0]); pace += (Math.Min(1.5, M.Hypot(hv.x, hv.z) / Math.Max(1e-3, D.speed * S.speed)) - pace) * Math.Min(1, h * 4);
        }

        void Keep(int ia, int ib, double len, double stiff)
        {
            V3 f = V3.Sub(chunks[ib].p, chunks[ia].p); double d = f.Length(); if (d == 0) d = 1e-6; double k = ((d - len) / d) * 0.5 * stiff;
            chunks[ia].p.AddScaled(f, k); chunks[ib].p.AddScaled(f, -k);
        }

        // running: the feet on a clock (Gaits.Swing), when a run set is given and it goes fast enough for one of its gaits. True when it ran them
        bool RunFeet(double h)
        {
            int nLegs = legs.Length; if (runSet == null || mode != MoveMode.Walk || nLegs == 0) return false;
            int h0 = segChunk[legs[0].seg]; V3 v = Vel(ref chunks[h0]), nm = chunks[h0].n; double vn = v.x * nm.x + v.y * nm.y + v.z * nm.z;
            double sp = M.Hypot(v.x - nm.x * vn, v.y - nm.y * vn, v.z - nm.z * vn), Ll = 0;
            for (int l = 0; l < nLegs; l++) Ll += legs[l].len;
            Ll /= nLegs; double lps = sp / Math.Max(1e-6, Ll);
            int want = Gaits.Pick(runSet, lps * runAt);
            // it keeps running a little below where it began to (so it does not flicker between the two at the edge)
            int gi = want != 0 ? want : (runGait != 0 && lps > runSet.slowAt * 0.8 ? runGait : 0);
            if (gi == 0)
            {
                if (runGait != 0) { runGait = 0; runBob = 0; for (int l = 0; l < nLegs; l++) if (legs[l].stepping && legs[l].ran) { legs[l].stepping = false; legs[l].ran = false; } }
                return false;
            }
            if (runGait != gi) { runGait = gi; if (!runPhaseSet) { runPhase = 0; runPhaseSet = true; } }
            RunGait gt = gi == 1 ? runSet.slow : runSet.fast;
            double cyc = Math.Max(0.25, gt.reach * Ll / Math.Max(1e-3, sp));                    // seconds a stride
            runPhase = (runPhase + h / cyc) % 1;
            int rows = 1; for (int l = 0; l < nLegs; l++) if (legs[l].i > rows) rows = legs[l].i;
            V3 p; SurfaceSample s;
            for (int l = 0; l < nLegs; l++)
            {
                double sw = Gaits.Swing(ref gt, runPhase, legs[l].i, legs[l].side, rows);
                if (sw < 0)
                {
                    if (legs[l].stepping) { legs[l].stepping = false; legs[l].ran = false; surf.Project(legs[l].foot.x, legs[l].foot.y, legs[l].foot.z, out p); legs[l].foot = p; }
                }
                else
                {
                    if (!legs[l].stepping) { legs[l].stepping = true; legs[l].ran = true; legs[l].u = 0; legs[l].from = legs[l].foot; }
                    legs[l].u = sw; double left = (1 - sw) * (1 - gt.duty) * cyc;                               // seconds until it lands
                    legs[l].to = HomeOf(ref legs[l], left + gt.duty * cyc * 0.5);                                 // it lands ahead of its home by half a stance, so it is under the hip mid-stance
                    legs[l].foot = V3.Lerp(legs[l].from, legs[l].to, M.Ease(sw));
                    surf.Project(legs[l].foot.x, legs[l].foot.y, legs[l].foot.z, out p); surf.Sample(p.x, p.y, p.z, out s);
                    double lift = Math.Max(def.lift * S.lift, gt.lift * legs[l].len) * M.Sin(Math.PI * sw);
                    legs[l].foot.Set(p.x + s.nx * lift, p.y + s.ny * lift, p.z + s.nz * lift);
                }
                legs[l].planted = !legs[l].stepping;
            }
            runBob = gt.bounce * M.Cos(2 * Math.PI * runPhase * gt.beats);                   // the body bounds with the stride
            for (int l = 0; l < nLegs; l++) SolveLeg(ref legs[l]);
            for (int k = 0; k < arms.Length; k++) SolveWing(ref arms[k]);
            return true;
        }

        void Feet(double h)
        {
            if (RunFeet(h)) return;
            var D = def; bool swim = mode != MoveMode.Walk; int nLegs = legs.Length;
            double thr = D.stride * S.stride * 0.5, stepT = 0.24 * M.Pow(D.stride / 0.4, 0.45) / defCadence;   // cadence: a faster walker swings its feet faster
            V3 b, f, p; SurfaceSample s;
            for (int l = 0; l < nLegs; l++)
            {
                V3 hip = Local(legs[l].seg, legs[l].hipLocal); double fd = swim ? 0 : DistOf(legs[l].foot);     // how far the foot is from the surface
                if (swim)
                {
                    // paddle: folded back from where it stood, beating, the pairs one after another
                    double ox = legs[l].restLocal.x - legs[l].hipLocal.x, oz = legs[l].restLocal.z - legs[l].hipLocal.z;
                    double a0 = Math.Abs(M.Atan2(ox, oz)), back = a0 + (Math.PI - a0) * flFold;
                    double ph = wavePh * 1.6, beat = 0.42 * M.Sin(ph - legs[l].i * flLag), th = Math.Min(Math.PI * 0.97, back + beat);
                    f = new V3(M.Sin(th) * legs[l].side, -0.12 + 0.1 * M.Cos(ph - legs[l].i * 0.9), M.Cos(th)); f.Normalize(); f.Mul(legs[l].len * 0.94);
                    int sg = legs[l].seg;
                    b = hip; b.AddScaled(skel.segs[sg].x, f.x); b.AddScaled(skel.segs[sg].y, f.y); b.AddScaled(skel.segs[sg].z, f.z);
                    legs[l].foot.LerpTo(b, Math.Min(1, h * 7)); legs[l].stepping = false; legs[l].planted = false;
                    continue;
                }
                legs[l].home = HomeOf(ref legs[l], 0);
                V3 nm = chunks[segChunk[legs[l].seg]].n;
                f = V3.Sub(legs[l].foot, legs[l].home); f.AddScaled(nm, -f.Dot(nm)); legs[l].err = f.Length();   // how far it is behind its home, along the surface
                double reach = hip.Dist(legs[l].foot); bool stretched = reach > legs[l].len * 0.99;
                // off its feet (knocked over, dropped, or just out of the water): feet hang, then reach for the surface
                bool high = DistOf(hip) > legs[l].len * 0.98;
                if (!legs[l].stepping && (fd > 0.02 * legs[l].len || high))
                {
                    if (high) { b = legs[l].home; b.y = hip.y - legs[l].len * 0.85; legs[l].foot.LerpTo(b, Math.Min(1, h * 6)); legs[l].planted = false; continue; }
                    legs[l].foot.LerpTo(legs[l].home, Math.Min(1, h * 10));
                    if (Math.Abs(DistOf(legs[l].foot)) < 0.03 * legs[l].len) { surf.Project(legs[l].foot.x, legs[l].foot.y, legs[l].foot.z, out p); legs[l].foot = p; }
                }
                if (!legs[l].stepping)
                {
                    bool may = Gaits.MayStep(S.gait, l, legs, nLegs);
                    if ((legs[l].err > thr && may) || legs[l].err > thr * 2.6 || (stretched && legs[l].err > thr * 0.4))
                    {
                        legs[l].stepping = true; legs[l].u = 0; legs[l].from = legs[l].foot; legs[l].to = HomeOf(ref legs[l], stepT * 0.6);
                        // how far a bump between the two places rises above both, along the surface's normal
                        V3 fr = legs[l].from, to = legs[l].to;
                        double top = Math.Max(fr.x * nm.x + fr.y * nm.y + fr.z * nm.z, to.x * nm.x + to.y * nm.y + to.z * nm.z), bas = top;
                        for (int k = 1; k < 6; k++)
                        {
                            double tt = k / 6.0; surf.Project(fr.x + (to.x - fr.x) * tt, fr.y + (to.y - fr.y) * tt, fr.z + (to.z - fr.z) * tt, out p);
                            top = Math.Max(top, p.x * nm.x + p.y * nm.y + p.z * nm.z);
                        }
                        legs[l].extra = top - bas;
                    }
                }
                if (legs[l].stepping)
                {
                    legs[l].u = Math.Min(1, legs[l].u + h / stepT);
                    legs[l].to = HomeOf(ref legs[l], stepT * 0.6);
                    legs[l].foot = V3.Lerp(legs[l].from, legs[l].to, M.Ease(legs[l].u));
                    // onto the surface under the swing, then lifted off it along its normal
                    surf.Project(legs[l].foot.x, legs[l].foot.y, legs[l].foot.z, out p); surf.Sample(p.x, p.y, p.z, out s);
                    double lift = (D.lift * S.lift + legs[l].extra * 1.15) * M.Sin(Math.PI * legs[l].u);
                    legs[l].foot.Set(p.x + s.nx * lift, p.y + s.ny * lift, p.z + s.nz * lift);
                    if (legs[l].u >= 1) { legs[l].stepping = false; legs[l].foot = p; }
                }
                legs[l].planted = !legs[l].stepping && Math.Abs(DistOf(legs[l].foot)) < 0.03 * legs[l].len && hip.Dist(legs[l].foot) < legs[l].len * 1.02;
            }
            // the slope under each piece's feet, across it (for the frame's roll)
            int ns = D.segs.Count;
            for (int sI = 0; sI < ns; sI++)
            {
                double lsum = 0, rsum = 0; int nl = 0, nr = 0, first = -1; V3 nm = chunks[segChunk[sI]].n, o = skel.segs[sI].o;
                for (int l = 0; l < nLegs; l++)
                {
                    if (legs[l].seg != sI) continue;
                    if (first < 0) first = l;
                    if (!legs[l].planted) continue;
                    V3 ft = legs[l].foot; double hgt = (ft.x - o.x) * nm.x + (ft.y - o.y) * nm.y + (ft.z - o.z) * nm.z;       // height above the piece's own plane
                    if (legs[l].side > 0) { lsum += hgt; nl++; } else { rsum += hgt; nr++; }
                }
                double want = 0;
                if (nl != 0 && nr != 0) { double w = Math.Max(0.2, 2 * Math.Abs(legs[first].restLocal.x)); want = M.Clamp((lsum / nl - rsum / nr) / w, -0.5, 0.5); }
                slope[sI] += (want - slope[sI]) * Math.Min(1, h * 5);
            }
            for (int l = 0; l < nLegs; l++) SolveLeg(ref legs[l]);
            for (int k = 0; k < arms.Length; k++) SolveWing(ref arms[k]);
        }

        // a leg's joints from hip to foot: the knee bends up, the last bone stands nearly upright
        void SolveLeg(ref Leg L)
        {
            V3 gx = skel.segs[L.seg].x, up = skel.segs[L.seg].y, gz = skel.segs[L.seg].z; int n = L.bones, j0 = L.j0;
            V3 root = Local(L.seg, L.hipLocal);
            V3 d = V3.Sub(L.foot, root); d.AddScaled(up, -d.Dot(up));
            if (d.LengthSq() < 1e-8) { d = gx; d.Mul(L.side); }
            d.Normalize();
            L.plane = V3.Cross(d, up); L.plane.Normalize();
            double Lt = legLens[L.lens0 + n - 1]; V3 tars = d; tars.Mul(0.28); tars.AddScaled(up, -1); tars.Normalize();
            V3 wrist = L.foot; wrist.AddScaled(tars, -Lt);
            // pole [forward, up]: where the knee points instead of straight up; an insect's knee juts forward on the front legs and back on the
            // hind, so a leg seen from above still reads as bent (a knee bent straight up lines up with the leg in a top view)
            V3 pole = up; if (L.hasPole) { pole.Mul(L.poleU); pole.AddScaled(gz, L.poleF); }
            if (n == 3) { legJ[j0] = root; IK.TwoBone(root, wrist, legLens[L.lens0], legLens[L.lens0 + 1], pole, out legJ[j0 + 1], out legJ[j0 + 2]); }
            else { V3 bp = up; bp.AddScaled(d, 0.25); bp.Normalize(); IK.Fabrik(legJ, j0, legLens, L.lens0, n - 1, root, wrist, bp, 0.12); }
            V3 e = legJ[j0 + n - 1]; e.AddScaled(tars, Lt); legJ[j0 + n] = e;
        }

        // a wing beats about the body's forward axis, each bone a little after the one inside it (as the walker's)
        void SolveWing(ref Arm A)
        {
            bool swim = mode != MoveMode.Walk;
            double ph = t * A.rate * (0.5 + Math.Min(1, pace)) + A.phase, k = (0.3 + 0.7 * Math.Min(1, pace)) * A.ground * (swim ? 0 : 1) + (swim ? 1.25 : 0);
            var loc = wingLoc; loc[0] = A.mount; double cum = 0;
            for (int i = 0; i < A.bones; i++)
            {
                cum += armAmps[A.lens0 + i] * k * M.Sin(ph - armLags[A.lens0 + i] * Math.PI * 2) * M.DEG * A.side;
                double c = M.Cos(cum), s = M.Sin(cum), len = armLens[A.lens0 + i]; V3 r = A.restDir;
                loc[i + 1].Set(loc[i].x + len * (r.x * c - r.y * s), loc[i].y + len * (r.x * s + r.y * c), loc[i].z + len * r.z);
            }
            for (int i = 0; i <= A.bones; i++) armJ[A.j0 + i] = Local(A.seg, loc[i]);
            A.plane = skel.segs[A.seg].z; A.planeSet = true;
        }

        // ---- the skeleton, for the looks ----
        void Write()
        {
            var sk = skel; var C = chunks;
            sk.t = t; sk.mode = mode;
            for (int i = 0; i < C.Length; i++) { sk.chunks[i].p = C[i].p; sk.chunks[i].r = C[i].r; }
            int li = 0;
            for (int l = 0; l < legs.Length; l++, li++)
            {
                int js = sk.limbs[li].jointStart;
                for (int k = 0; k <= legs[l].bones; k++) sk.joints[js + k] = legJ[legs[l].j0 + k];
                sk.limbs[li].plane = legs[l].plane; sk.limbs[li].planted = legs[l].planted;
            }
            for (int a = 0; a < arms.Length; a++, li++)
            {
                if (!arms[a].planeSet) SolveWing(ref arms[a]);
                int js = sk.limbs[li].jointStart;
                for (int k = 0; k <= arms[a].bones; k++) sk.joints[js + k] = armJ[arms[a].j0 + k];
                sk.limbs[li].plane = arms[a].plane; sk.limbs[li].planted = false;
            }
            sk.feel.pace = Math.Min(1, pace); sk.feel.grip = gripSet ? grip : 1;
            sk.feel.air = M.Clamp((C[0].d - segH[0]) / Math.Max(0.2, len0), 0, 1);
        }
    }
}
