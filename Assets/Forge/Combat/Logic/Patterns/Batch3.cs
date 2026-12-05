// Forge.Combat.Logic: the last four — Under the Floor, False Plant, Hanging Drop, Cloak Stalk. The page's RUN[id] and SETUP[id]
// line for line, as Batch1.cs; these are the ones whose body is laid out in depth (Guest.Pts: the page's q.pts), and that need the
// tower and the plants.
//
// SINGLE PRECISION. The page keeps q.pts, q.p3, q.path and q.poly in Float32Arrays and reads them back for its tests (the head of
// a breaching wyrm, the tip of a falling one); the same arrays are floats here so the same numbers come back.
using System;
using System.Collections.Generic;

namespace Forge.Combat
{
    public static partial class Patterns
    {
        // ---- 08 Under the floor: the Clawed Centiwyrm. Only its ripple shows until it comes up. ----
        static PatternDef UnderTheFloor()
        {
            var d = Def("under", "Under the Floor", "pearl-clawed-hundred-worm", "Clawed Centiwyrm", 70,
                T => "Travels under the ground as a ripple for <b>" + T(2.4) + " s</b>, then the ground swells and cracks for <b>" + T(0.9) + " s</b> and it breaches in a curve toward you.",
                "The furrow shows where it is and the cracks where it comes up. Stop or turn back, and stay off the line it leaps along.");
            d.Phases = new[] { Ph("under", PhaseKind.Tell, 2.4), Ph("rise", PhaseKind.WindUp, 0.9), Ph("breach", PhaseKind.Strike, 0.95), Ph("up", PhaseKind.Recover, 1.7), Ph("dive", PhaseKind.Recover, 0.95) };
            d.Reach = 28;
            d.With("speed", 170).With("turn", 4).With("lead", 0.6).With("slide", 80).With("hit", 9).With("edge", 1.15).With("slideShare", 0.42).With("leap", 30).With("bend", 0.7)
             .With("hop", 0.32).With("below", 0.985).With("breachSpeed", 200).With("upSpeed0", 25).With("upSpeed1", 75).With("upTurn0", 1.5).With("upTurn1", 2).With("upEase", 0.6).With("diveSpeed", 120)
             .With("holeClose", 2).With("holeWait", 1.2).With("furrowStep", 7).With("furrowMost", 14);
            d.Marks = new[] { "under: a furrow of chevrons behind it (amber near the head) and two amber arcs at its nose", "rise: a ring 28 px (amber, then red and filling), a dome swelling over it, then cracks",
                "breach: spray off the hole, the ring in red for the first half", "dive: spray, and a small dome sinking where it goes in", "a hole it has used: two ink rings closing over 2 s" };
            d.Make = () => new UnderRun();
            return d;
        }

        sealed class UnderRun : PatternBehaviour
        {
            const int K = Guest.K, N = 48;
            struct Hole { public double X, Y, T; }
            struct Mark3 { public double X, Y, A; }
            readonly List<Hole> holes = new List<Hole>();
            readonly List<Mark3> tr = new List<Mark3>();
            readonly float[] path = new float[N * 2], poly = new float[K * 2];
            double seed, sx, sy, gx, gy, hx, hy, S, a1;
            /// <summary>Holes still closing, for tests.</summary>
            public override int InFlight { get { return 0; } }
            public override string First { get { return "under"; } }

            void Furrow(PatternRunner r, Guest q)
            {
                var D = r.Def; var M = r.Marks; double u = r.U;
                if (tr.Count == 0 || PatternRunner.Hypot(q.X - tr[0].X, q.Y - tr[0].Y) > D.N("furrowStep") * u)
                {
                    tr.Insert(0, new Mark3 { X = q.X, Y = q.Y, A = q.Ang });
                    if (tr.Count > (int)D.N("furrowMost")) tr.RemoveAt(tr.Count - 1);
                }
                for (int n = 0; n < tr.Count; n++)
                {
                    double x = tr[n].X, y = tr[n].Y, a = tr[n].A, sz = (9 - n * 0.5) * u; MarkTint c = n < 4 ? MarkTint.Amber : MarkTint.Ink;
                    M.Seg(c, x, y, x - Math.Cos(a - 0.7) * sz, y - Math.Sin(a - 0.7) * sz); M.Seg(c, x, y, x - Math.Cos(a + 0.7) * sz, y - Math.Sin(a + 0.7) * sz);
                }
            }

            void Spray(PatternRunner r, double x, double y, double k, int n)
            {
                double u = r.U;
                for (int i = 0; i < n; i++)
                {
                    double a = i * 2.4 + seed, r0 = (5 + 34 * k) * u, r1 = r0 + (5 + 5 * ((i * 7) % 3)) * u, h = (12 + 6 * ((i * 5) % 3)) * u * Math.Sin(Math.PI * Math.Min(1.0, k * 1.15));
                    r.Marks.Seg3(i % 2 != 0 ? MarkTint.Amber : MarkTint.Ink, x + Math.Cos(a) * r0, y + Math.Sin(a) * r0, h, x + Math.Cos(a) * r1, y + Math.Sin(a) * r1, h * 0.8);
                }
            }

            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; var M = r.Marks;
                double u = r.U, len = q.BodyLen, Ls = len / (K - 1), FL = D.N("below"), RING = D.Reach * u; const double TAU = PatternRunner.Tau, ZB = PatternRunner.ZB;
                r.T += dt;
                // a hole it has used closes over
                for (int i = 0; i < holes.Count; i++)
                {
                    var h = holes[i]; h.T += dt; holes[i] = h;
                    double k = 1 - h.T / D.N("holeClose");
                    if (k <= 0) { holes.RemoveAt(i--); continue; }
                    if (k > 1) continue;
                    M.Arc(MarkTint.Ink, h.X, h.Y, 7 * u * k, 0, TAU); M.Arc(MarkTint.Ink, h.X, h.Y, 4 * u * k, 0, TAU);
                }
                if (r.In("under"))
                {
                    q.Hidden = true; q.Pts = null;
                    double tx, ty; r.LeadT(D.N("lead"), out tx, out ty);
                    PatternRunner.Seek(q, tx, ty, D.N("speed") * u, D.N("turn"), dt); Furrow(r, q);
                    M.Arc(MarkTint.Amber, q.X, q.Y, 6 * u, q.Ang - 1.6, q.Ang + 1.6); M.Arc(MarkTint.Amber, q.X, q.Y, 9 * u, q.Ang - 1.2, q.Ang + 1.2); r.State("Under the floor", "tell");
                    if (r.T >= D.D("under"))
                    {
                        r.Go("rise"); seed = r.Rand() * 6; sx = q.X; sy = q.Y;
                        bool near = PatternRunner.Hypot(tx - q.X, ty - q.Y) < D.N("slide") * u;
                        gx = near ? tx : q.X; gy = near ? ty : q.Y;
                        double C = r.C, o = PatternRunner.Hypot(gx - C, gy - C), m = r.Arena * D.N("edge");
                        if (o > m) { gx = C + (gx - C) * m / o; gy = C + (gy - C) * m / o; }
                    }
                }
                else if (r.In("rise"))
                {
                    // it slides the last stretch to where it will come up, the ground swelling over it; then the swelling cracks
                    q.Hidden = true;
                    double share = D.N("slideShare"), k = r.T / D.D("rise"), sl = PatternRunner.Ease(Math.Min(1.0, k / share)), late = Math.Max(0.0, (k - share) / (1 - share));
                    q.Sp = 0;
                    q.X = sx + (gx - sx) * sl; q.Y = sy + (gy - sy) * sl;
                    if (sl < 1 && PatternRunner.Hypot(gx - sx, gy - sy) > 1) { q.Ang = Math.Atan2(gy - sy, gx - sx); Furrow(r, q); }
                    MarkTint c = late > 0 ? MarkTint.Red : MarkTint.Amber;
                    M.Arc(c, gx, gy, RING, 0, TAU); if (late > 0) M.Disc(MarkTint.Red, gx, gy, RING * late);
                    M.Dome(c, q.X, q.Y, RING * (0.3 + 0.35 * k), 13 * u * k * k);
                    if (late > 0.25)
                        for (int i = 0; i < 7; i++)
                        {
                            double a = i * TAU / 7 + seed, x = q.X, y = q.Y;
                            for (int j = 0; j < 4; j++)
                            {
                                double rr = RING * 0.27 * (late - 0.25) / 0.75, a2 = a + Math.Sin(i * 3.1 + j * 1.7 + seed) * 0.7, nx = x + Math.Cos(a2) * rr, ny = y + Math.Sin(a2) * rr;
                                M.Seg(MarkTint.Red, x, y, nx, ny); x = nx; y = ny;
                            }
                        }
                    if (late > 0) r.State("Erupting " + r.Secs(D.D("rise") - r.T), "hurt"); else r.State("Closing in", "tell");
                    if (r.T >= D.D("rise"))
                    {
                        r.Go("breach"); tr.Clear(); q.Hidden = false; q.Fade = 1; hx = q.X; hy = q.Y; q.Pts = new float[K * 3];
                        holes.Add(new Hole { X = q.X, Y = q.Y, T = -D.N("holeWait") });
                        // the line of the leap: toward you, curving the way you are walking
                        double a0 = Math.Atan2(P.Y - q.Y, P.X - q.X), side = Math.Cos(a0) * P.Vy - Math.Sin(a0) * P.Vx, bend = (P.Moving ? Math.Sign(side) : 0) * D.N("bend");
                        S = len + D.N("leap") * u;
                        double x = q.X, y = q.Y;
                        for (int j = 0; j < N; j++)
                        {
                            path[j * 2] = (float)x; path[j * 2 + 1] = (float)y;
                            double a = a0 + bend * j / (N - 1); x += Math.Cos(a) * S / (N - 1); y += Math.Sin(a) * S / (N - 1);
                        }
                        a1 = a0 + bend;
                        if (r.DistP(q.X, q.Y) < RING + P.R * 0.6) r.Hurt();
                    }
                }
                else if (r.In("breach"))
                {
                    // head first out of the hole, up and over along the curve, the body following through the same hole
                    double k = Math.Min(1.0, r.T / D.D("breach")), sH = PatternRunner.Ease(k) * S, span = len * 0.85, hop = D.N("hop"); var pts = q.Pts;
                    for (int i = 0; i < K; i++)
                    {
                        double sd = Math.Max(0.0, sH - i * Ls), fj = sd / S * (N - 1); int j0 = Math.Min(N - 2, (int)Math.Floor(fj));
                        double fr = fj - j0, up = PatternRunner.Ease(Math.Min(1.0, sd / (span * 0.2)));
                        pts[i * 3] = (float)(path[j0 * 2] + ((double)path[j0 * 2 + 2] - path[j0 * 2]) * fr); pts[i * 3 + 1] = (float)(path[j0 * 2 + 1] + ((double)path[j0 * 2 + 3] - path[j0 * 2 + 1]) * fr);
                        pts[i * 3 + 2] = (float)(sd <= 0 ? FL : FL - (FL - ZB) * up - hop * Math.Pow(Math.Sin(Math.PI * Math.Min(1.0, sd / span)), 1.3));
                    }
                    q.Alert = 1 - k; q.Sp = D.N("breachSpeed") * u; q.Ang = a1; Spray(r, hx, hy, k, 12);
                    if (k < 0.5) M.Arc(MarkTint.Red, hx, hy, RING, 0, TAU);
                    r.State("Breach", "hurt");
                    if (r.DistP(pts[0], pts[1]) < P.R + D.N("hit") * u) r.Hurt();
                    if (k >= 1) { r.Go("up"); q.X = pts[0]; q.Y = pts[1]; q.Pts = null; }
                }
                else if (r.In("up"))
                {
                    double e = Math.Max(0.0, 1 - r.T / D.N("upEase"));
                    r.Hunt(q, (D.N("upSpeed0") + D.N("upSpeed1") * e) * u, D.N("upTurn0") + D.N("upTurn1") * e, dt); r.State("Out of the ground");
                    if (r.T >= D.D("up")) { r.Go("dive"); seed = r.Rand() * 6; Array.Copy(q.Chain, poly, K * 2); q.Pts = new float[K * 3]; hx = q.X; hy = q.Y; }
                }
                else
                {
                    // back down: the head lifts, goes in where it stands, and the body slides along its own line into the same hole
                    double k = Math.Min(1.0, r.T / D.D("dive")), sh = PatternRunner.Ease(k) * (K - 1) * 1.02; var pts = q.Pts;
                    for (int i = 0; i < K; i++)
                    {
                        double j = i - sh;
                        if (j <= 0) { pts[i * 3] = (float)hx; pts[i * 3 + 1] = (float)hy; pts[i * 3 + 2] = (float)FL; continue; }
                        int j0 = Math.Min(K - 1, (int)Math.Floor(j)), j1 = Math.Min(K - 1, j0 + 1); double fr = j - j0, near = Math.Max(0.0, 1 - j / 3.5);
                        pts[i * 3] = (float)(poly[j0 * 2] + ((double)poly[j1 * 2] - poly[j0 * 2]) * fr); pts[i * 3 + 1] = (float)(poly[j0 * 2 + 1] + ((double)poly[j1 * 2 + 1] - poly[j0 * 2 + 1]) * fr);
                        pts[i * 3 + 2] = (float)(ZB + (FL - ZB) * PatternRunner.Ease(near) - 0.13 * Math.Sin(Math.PI * Math.Min(1.0, j / 3.5)) * Math.Min(1.0, k * 4));
                    }
                    q.Sp = D.N("diveSpeed") * u; if (k > 0.05) Spray(r, hx, hy, k, 8);
                    M.Dome(MarkTint.Ink, hx, hy, 9 * u, 4 * u * (1 - k)); r.State("Going under");
                    if (k >= 1) { r.Go("under"); q.X = hx; q.Y = hy; q.Pts = null; q.Hidden = true; holes.Add(new Hole { X = hx, Y = hy, T = 0 }); }
                }
                if (r.In("under") || r.In("up")) r.KeepIn(q);
            }
        }

        // ---- 10 False plant: a Bramble Wyrm standing on its tail among the plants. ----
        static PatternDef FalsePlant()
        {
            var d = Def("plant", "False Plant", "chain-colony", "Bramble Wyrm", 58,
                T => "A Bramble Wyrm stands on its tail among the plants and sways with them. Walk near and it leans back for <b>" + T(0.45) + " s</b>, then falls on you the length of its body. It lies there a moment, then slips off to stand somewhere else.",
                "The amber lane is where it falls: step off it. While it lies flat it is open, and slow to get up.");
            d.Phases = new[] { Ph("still", PhaseKind.Idle), Ph("tell", PhaseKind.Tell, 0.45), Ph("fall", PhaseKind.Strike, 0.26), Ph("down", PhaseKind.Recover, 1.1), Ph("go", PhaseKind.Idle), Ph("rise", PhaseKind.Idle, 0.8) };
            d.Reach = 58; d.AreaTrigger = true;   // it falls its own length
            d.With("armAfter", 1.2).With("trigger", 1.05).With("laneHalf", 9).With("hit", 6).With("goSpeed", 110).With("goTurn", 4).With("lean", 0.32).With("follow", 2.5).With("hitAfter", 1.0)
             .With("flat", 0.04).With("below", 0.985).With("faint", 0.55).With("faintest", 0.12).With("away", 45).With("arrive", 14).With("goMost", 7).With("spot0", 30).With("spot1", 60)
             .With("besideX", 8).With("besideY", 6).With("plants", 8).With("swayX", 7).With("swayY", 5);
            d.Marks = new[] { "tell: the amber lane of its fall, its own length", "fall: the lane in red" };
            d.NeedsPlants = true;
            d.Make = () => new PlantRun();
            return d;
        }

        /// <summary>The eight it can hide in (the page's kinds), each with a tuft of grass and one of turf beside it.</summary>
        public static readonly string[] FalsePlantKinds = { "horsetail", "sapling", "fern", "horsetail", "sapling", "shrub", "horsetail", "sapling" };

        sealed class PlantRun : PatternBehaviour
        {
            const int K = Guest.K;
            readonly List<CombatPlant> spots = new List<CombatPlant>();
            CombatPlant home;
            double fx, fy, dir, ph, gx, gy;
            public override string First { get { return "still"; } }

            public override void Setup(PatternRunner r, double x, double y, double ang)
            {
                var q = r.B; var D = r.Def; double C = r.C, u = r.U, a0 = r.Rand() * PatternRunner.Tau; var kinds = FalsePlantKinds;
                // the eight it can hide in, with grass between them so they read as a stand of plants, not eight props
                for (int i = 0; i < kinds.Length; i++)
                {
                    double a = a0 + i * PatternRunner.Tau / kinds.Length + (r.Rand() - 0.5) * 0.4, rr = (D.N("spot0") + r.Rand() * D.N("spot1")) * u;
                    var pl = r.PlantAt(kinds[i], i, C + Math.Cos(a) * rr, C + Math.Sin(a) * rr);
                    if (pl != null) spots.Add(pl);
                    for (int j = 0; j < 2; j++)
                    {
                        double b = a + (r.Rand() - 0.5) * 0.5, r2 = rr + (r.Rand() - 0.5) * 34 * u;
                        r.PlantAt(j != 0 ? "turf" : "grass", i + j, C + Math.Cos(b) * r2, C + Math.Sin(b) * r2);
                    }
                }
                home = spots[(int)Math.Floor(r.Rand() * spots.Count)];
                fx = home.X + D.N("besideX") * u; fy = home.Y + D.N("besideY") * u; dir = r.Rand() * PatternRunner.Tau; ph = r.Rand() * 6;
                q.Pts = new float[K * 3]; q.Rigid = q.Stiff = false; q.HoldPhase = ph; q.Fade = D.N("faint");
                Tick(r, 0.0); r.Session.Place(q);
            }

            // stood on its tail: the foot on the floor, the head len above it, leant th from upright toward dir; it sways as the plants do
            void Stand(PatternRunner r, double th, double sway)
            {
                var q = r.B; var D = r.Def; var pts = q.Pts;
                double len = q.BodyLen, t = r.TD, FLz = D.N("below"), u = r.U, Ls = len / (K - 1), cx = Math.Cos(dir), cy = Math.Sin(dir), g = r.Time;
                double wx = Math.Sin(g * 0.9 + ph) * D.N("swayX") * u * sway, wy = Math.Cos(g * 0.7 + ph * 1.3) * D.N("swayY") * u * sway;
                for (int i = 0; i < K; i++)
                {
                    double s = (K - 1 - i) * Ls, k = (s / len) * (s / len);
                    pts[i * 3] = (float)(fx + cx * s * Math.Sin(th) + wx * k); pts[i * 3 + 1] = (float)(fy + cy * s * Math.Sin(th) + wy * k); pts[i * 3 + 2] = (float)Math.Min(FLz, (FLz * t - s * Math.Cos(th)) / t);
                }
                q.X = fx; q.Y = fy;
            }

            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; var M = r.Marks; double u = r.U, len = q.BodyLen, flat = Math.PI / 2 - D.N("flat");
                r.T += dt;
                if (r.In("still"))
                {
                    Stand(r, 0, 1); q.Cloak = 0; q.Fade = D.N("faint"); q.Alert = 0; r.State("Something is in the plants");
                    if (r.T > D.N("armAfter") && r.DistP(fx, fy) < len * D.N("trigger")) { r.Go("tell"); dir = Math.Atan2(P.Y - fy, P.X - fx); }
                }
                else if (r.In("tell"))
                {
                    // it leans back from you, still turning to follow, the lane of its fall on the floor
                    double k = Math.Min(1.0, r.T / D.D("tell")), m = D.N("follow") * dt;
                    dir = PatternRunner.Wrap(dir + PatternRunner.Clamp(PatternRunner.Wrap(Math.Atan2(P.Y - fy, P.X - fx) - dir), -m, m));
                    Stand(r, -D.N("lean") * PatternRunner.Ease(k), 1 - k); q.Fade = 1; q.Alert = k;
                    M.Lane(MarkTint.Amber, fx, fy, dir, len, D.N("laneHalf") * u); r.State("It moved " + r.Secs(D.D("tell") - r.T), "tell");
                    if (r.T >= D.D("tell")) r.Go("fall");
                }
                else if (r.In("fall"))
                {
                    // it goes over like a cut stalk, quicker the further it goes
                    double k = Math.Min(1.0, r.T / D.D("fall")), th = -D.N("lean") + (flat + D.N("lean")) * k * k;
                    Stand(r, th, 0); q.Alert = 1; M.Lane(MarkTint.Red, fx, fy, dir, len, D.N("laneHalf") * u); r.State("Falling", "hurt");
                    if (th > D.N("hitAfter") && r.DistSeg(fx, fy, q.Pts[0], q.Pts[1]) < P.R + D.N("hit") * u) r.Hurt();
                    if (k >= 1) r.Go("down");
                }
                else if (r.In("down"))
                {
                    Stand(r, flat, 0); q.Alert = 0; r.State("Down: open");
                    if (r.T >= D.D("down"))
                    {
                        // lie: the body as it fell becomes its spine on the floor
                        for (int i = 0; i < K; i++) { q.Chain[i * 2] = q.Pts[i * 3]; q.Chain[i * 2 + 1] = q.Pts[i * 3 + 1]; }
                        q.X = q.Pts[0]; q.Y = q.Pts[1]; q.Ang = dir; q.Pts = null;
                        r.Go("go");
                        CombatPlant n = null; int rest = 0;
                        for (int i = 0; i < spots.Count; i++) if (!ReferenceEquals(spots[i], home) && PatternRunner.Hypot(spots[i].X - P.X, spots[i].Y - P.Y) > D.N("away") * u) rest++;
                        int pick = (int)Math.Floor(r.Rand() * rest);
                        for (int i = 0, at = 0; i < spots.Count; i++)
                            if (!ReferenceEquals(spots[i], home) && PatternRunner.Hypot(spots[i].X - P.X, spots[i].Y - P.Y) > D.N("away") * u) { if (at == pick) { n = spots[i]; break; } at++; }
                        if (n == null) n = home;
                        home = n; gx = n.X + D.N("besideX") * u; gy = n.Y + D.N("besideY") * u;
                    }
                }
                else if (r.In("go"))
                {
                    // cloaked, it slithers to stand beside another plant
                    q.Cloak = 1; q.Fade = Math.Max(D.N("faintest"), (q.FadeWas != 0 ? q.FadeWas : 1.0) - dt * 3); r.State("Gone again");
                    PatternRunner.Seek(q, gx + Math.Cos(q.Ang) * len, gy + Math.Sin(q.Ang) * len, D.N("goSpeed") * u, D.N("goTurn"), dt);
                    double tx, ty; PatternRunner.Tail(q, out tx, out ty);
                    if (PatternRunner.Hypot(tx - gx, ty - gy) < D.N("arrive") * u || r.T > D.N("goMost"))
                    {
                        // rise: the tail is the foot, the body's line the way it will stand up from
                        // (the page lays nothing this one tick: its new q.pts is all zeros, a body at the tank's corner for a frame. Here it
                        // is laid as it lies; q.X, q.Y stay the head's until the next tick, as the page's do)
                        double wasX = q.X, wasY = q.Y;
                        fx = tx; fy = ty; dir = Math.Atan2(q.Chain[1] - fy, q.Chain[0] - fx); q.Pts = new float[K * 3]; r.Go("rise");
                        Stand(r, flat, 0); q.X = wasX; q.Y = wasY;
                    }
                }
                else
                {
                    double k = Math.Min(1.0, r.T / D.D("rise"));
                    Stand(r, flat * (1 - PatternRunner.Ease(k)), k); q.Cloak = 0; q.Fade = Math.Max(D.N("faintest"), Math.Min(D.N("faint"), q.FadeWas + dt)); r.State("Gone again");
                    if (k >= 1) r.Go("still");
                }
            }
        }

        // ---- 11 Hanging drop: the Drape Vampire, hung from a tower above the floor. ----
        static PatternDef HangingDrop()
        {
            var d = Def("drop", "Hanging Drop", "drape-vampire", "Drape Vampire", 45,
                T => "Hangs by its head from the rim of the tower, body let down the wall. Walk near and it swings back, lets go, and dives on the spot ahead of you after <b>" + T(0.54) + " s</b>.",
                "The amber ring is where it will land. Step out of it. It has to cross the floor and climb the wall again.");
            d.Phases = new[] { Ph("hang", PhaseKind.Idle), Ph("tell", PhaseKind.Tell, 0.3), Ph("fall", PhaseKind.Strike, 0.24), Ph("down", PhaseKind.Recover, 1.4), Ph("climb", PhaseKind.Recover) };
            d.Reach = 28; d.AreaTrigger = true;
            d.With("armAfter", 1.2).With("trigger", 105).With("lead", 0.5).With("climbSpeed", 60).With("rim", 1.14).With("rimOut", 4).With("above", 0.33).With("hangGrav", 520).With("tellGrav", 260).With("swing", 900)
             .With("downGrav", 700).With("fallSpeed", 200).With("wallSpeed", 30).With("climbRate", 0.42).With("foot", 0.9).With("footNear", 4);
            d.Marks = new[] { "tell: an amber ring 28 px, hatched, where it will land, and a line down to it from where it hangs", "fall: the ring in red" };
            d.NeedsTower = true;
            d.Make = () => new DropRun();
            return d;
        }

        sealed class DropRun : PatternBehaviour
        {
            const int K = Guest.K;
            double hx, hy, lx, ly, cx, cy, cz;
            public override string First { get { return "hang"; } }

            public override void Setup(PatternRunner r, double x, double y, double ang)
            {
                var q = r.B; var D = r.Def; var S = r.Session;
                double a = Math.PI / 2, rad = CombatSession.TowerRadius * D.N("rim") + D.N("rimOut"), t = r.TD, Ls = q.BodyLen / (K - 1), top = CombatSession.TowerTop * t;
                hx = S.TowerX + Math.Cos(a) * rad; hy = S.TowerY + Math.Sin(a) * rad; q.Ang = a;
                q.P3 = new float[K * 3]; q.Pts = new float[K * 3]; q.Rigid = q.Stiff = false;
                for (int i = 0; i < K; i++) { q.P3[i * 3] = (float)hx; q.P3[i * 3 + 1] = (float)hy; q.P3[i * 3 + 2] = (float)Math.Min(PatternRunner.ZB * t, top + (i - D.N("above") * (K - 1)) * Ls); }
                r.Hang3(q, hx, hy, top - D.N("above") * (K - 1) * Ls, 0, 0);
                r.Session.Place(q);
            }

            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; var M = r.Marks; var S = r.Session; double u = r.U, t = r.TD, g = r.Time, RING = D.Reach * u;
                // its art starts a third of the way down its chain: the chain's head goes that far above the rim, so what you see hangs from it
                double top = CombatSession.TowerTop * t - D.N("above") * q.BodyLen, low = PatternRunner.ZB * t;
                r.T += dt;
                // it hangs by its head from the rim of the tower's cap, the body let down the wall; the same falling chain carries it through the drop and the climb
                if (r.In("hang"))
                {
                    // let down the wall leaning a little out from it (toward the camera), so its wings lie flat to the view; a slow sway
                    r.Hang3(q, hx, hy, top, D.N("hangGrav"), dt, Math.Sin(g * 1.3 + 1) * 30, 110 + Math.Cos(g * 0.9) * 14);
                    q.Sp = 0; q.Fade = 0.9; q.Tuck = 2.4; q.Alert = 0; r.State("Hanging from the tower");
                    if (r.T > D.N("armAfter") && r.DistP(hx, hy) < D.N("trigger") * u) { r.Go("tell"); r.LeadT(D.N("lead"), out lx, out ly); }
                }
                else if (r.In("tell"))
                {
                    // it swings back from the wall, away from where it is going, before it lets go
                    double a = Math.Atan2(ly - hy, lx - hx);
                    r.Hang3(q, hx, hy, top, D.N("tellGrav"), dt, -Math.Cos(a) * D.N("swing"), -Math.Sin(a) * D.N("swing")); q.Fade = 1; q.Tuck = 0; q.Alert = 1; q.Ang = a;
                    M.Arc(MarkTint.Amber, lx, ly, RING, 0, PatternRunner.Tau); M.Disc(MarkTint.Amber, lx, ly, RING);
                    M.Seg3(MarkTint.Amber, hx, hy, low - top + (CombatSession.FloorAt - PatternRunner.ZB) * t, lx, ly, 0);
                    r.State("Letting go " + r.Secs(D.D("tell") - r.T), "tell");
                    if (r.T >= D.D("tell")) r.Go("fall");
                }
                else if (r.In("fall"))
                {
                    double k = Math.Min(1.0, r.T / D.D("fall")), e = k * k, f = 0.25 * k + 0.75 * e;
                    r.Hang3(q, hx + (lx - hx) * f, hy + (ly - hy) * f, top + (low - top) * e, 0, dt); q.Sp = D.N("fallSpeed") * u; q.Fade = 1; q.Tuck = 0; q.Alert = 1;
                    M.Arc(MarkTint.Red, lx, ly, RING, 0, PatternRunner.Tau); M.Disc(MarkTint.Red, lx, ly, RING); r.State("Drop", "hurt");
                    if (k >= 1) { if (r.DistP(lx, ly) < RING + P.R * 0.6) r.Hurt(); r.Go("down"); cx = lx; cy = ly; }
                }
                else if (r.In("down"))
                {
                    r.Hang3(q, cx, cy, low, D.N("downGrav"), dt); q.Sp = 0; q.Alert = 0; r.State("On the ground");
                    if (r.T >= D.D("down")) { r.Go("climb"); cz = low; }
                }
                else
                {
                    // back along the floor to the tower's foot, then head first up the wall to the rim
                    double fx = S.TowerX + (hx - S.TowerX) * D.N("foot"), fy = S.TowerY + (hy - S.TowerY) * D.N("foot"), d = PatternRunner.Hypot(fx - cx, fy - cy);
                    r.State("Climbing back"); q.Tuck = 0;
                    if (d > D.N("footNear") * r.U0 && cz >= low)
                    {
                        double a = Math.Atan2(fy - cy, fx - cx), st = Math.Min(d, D.N("climbSpeed") * u * dt);
                        cx += Math.Cos(a) * st; cy += Math.Sin(a) * st; q.Ang = a; q.Sp = D.N("climbSpeed") * u;
                    }
                    else
                    {
                        cz -= D.N("climbRate") * t * dt;
                        double k = 1 - Math.Max(0.0, (cz - top) / (low - top));
                        cx = fx + (hx - fx) * k; cy = fy + (hy - fy) * k; q.Sp = D.N("wallSpeed") * u;
                        if (cz <= top) r.Go("hang");
                    }
                    r.Hang3(q, cx, cy, Math.Max(top, cz), D.N("hangGrav"), dt);
                }
            }
        }

        // ---- 17 Cloak stalk: the Cloak Rogue's cloak as the whole fight. What you can read is what it touches. ----
        static PatternDef CloakStalk()
        {
            var d = Def("cloak", "Cloak Stalk", "rogue", "Cloak Rogue", 60,
                T => "Circles in plain sight, then melts away tail first and stalks you unseen. Only the grass and ferns it brushes give it away. It shows itself <b>" + T(0.4) + " s</b> before it bites.",
                "A shake that travels from plant to plant is the Rogue. Keep plants between you, and step off its line when it shows.");
            d.Phases = new[] { Ph("seen", PhaseKind.Idle, 1.6), Ph("melt", PhaseKind.Tell, 0.7), Ph("stalk", PhaseKind.Tell), Ph("show", PhaseKind.WindUp, 0.4), Ph("bite", PhaseKind.Strike, 0.22) };
            d.Reach = 72;
            d.With("circle", 115).With("seenSpeed", 55).With("stalkSpeed", 78).With("rustle", 26).With("showWithin", 52).With("laneHalf", 8).With("speed", 300).With("hit", 9).With("lean", 0.5).With("turn", 2.5)
             .With("meltSpeed", 40).With("unseen", 0.07).With("behind", 40).With("stalkTurn", 2.6).With("brush", 2400).With("wakeEvery", 0.3).With("wakeLife", 0.9).With("showAfter", 1).With("stalkMost", 7)
             .With("showNear", 80).With("face", 0.25).With("plants", 18);
            d.Marks = new[] { "melt: its back in amber, shortening toward the head", "stalk: dashed ink rings where it has been, and round each plant it brushes", "show: the lane of its bite, amber then red" };
            d.NeedsPlants = true;
            d.Make = () => new CloakRun();
            return d;
        }

        /// <summary>What the eighteen are, in turn (the page's list).</summary>
        public static readonly string[] CloakStalkKinds = { "grass", "grass", "fern", "horsetail", "turf" };

        sealed class CloakRun : PatternBehaviour
        {
            const int K = Guest.K;
            struct Wake { public double X, Y, T; }
            readonly List<Wake> wake = new List<Wake>();
            double dir = 1, wt;
            /// <summary>Plants brushed this tick, for tests.</summary>
            public int Brushed;
            public override string First { get { return "seen"; } }

            public override void Setup(PatternRunner r, double x, double y, double ang)
            {
                double C = r.C; int n = (int)r.Def.N("plants");
                for (int i = 0; i < n; i++)
                {
                    double a = i * 2.4 + r.Rand(), rr = (20 + (i * 37) % 115) * r.U0;
                    r.PlantAt(CloakStalkKinds[i % 5], i, C + Math.Cos(a) * rr, C + Math.Sin(a) * rr);
                }
            }

            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; var M = r.Marks; double u = r.U, d = r.DistP(q.X, q.Y); const double TAU = PatternRunner.Tau;
                r.T += dt; Brushed = 0;
                for (int i = 0; i < wake.Count; i++)
                {
                    var w = wake[i]; w.T += dt; wake[i] = w;
                    if (w.T > D.N("wakeLife")) wake.RemoveAt(i--); else M.Arc(MarkTint.Ink, w.X, w.Y, (2 + 5 * w.T) * u, 0, TAU, true);
                }
                if (r.In("seen"))
                {
                    q.Cloak = 0; q.Fade = Math.Min(1.0, q.FadeWas + dt * 2);
                    double a = Math.Atan2(q.Y - P.Y, q.X - P.X) + D.N("lean") * dir;
                    PatternRunner.Seek(q, P.X + Math.Cos(a) * D.N("circle") * u, P.Y + Math.Sin(a) * D.N("circle") * u, D.N("seenSpeed") * u, D.N("turn"), dt); r.State("In plain sight");
                    if (r.T >= D.D("seen")) r.Go("melt");
                }
                else if (r.In("melt"))
                {
                    // tail first: the line of its back shortens toward the head as the body goes
                    double k = Math.Min(1.0, r.T / D.D("melt")), a = Math.Atan2(q.Y - P.Y, q.X - P.X) + D.N("lean") * dir;
                    PatternRunner.Seek(q, P.X + Math.Cos(a) * D.N("circle") * u, P.Y + Math.Sin(a) * D.N("circle") * u, D.N("meltSpeed") * u, D.N("turn"), dt);
                    q.Cloak = k; q.Fade = 1 - (1 - D.N("unseen")) * PatternRunner.Ease(k);
                    var c = q.Chain; int n = (int)Math.Floor((K - 1) * (1 - k) + 0.5);
                    for (int i = 0; i < n; i++) M.Seg(MarkTint.Amber, c[i * 2], c[i * 2 + 1], c[i * 2 + 2], c[i * 2 + 3]);
                    if (n > 0) M.Arc(MarkTint.Amber, c[n * 2], c[n * 2 + 1], 3 * u, 0, TAU);
                    r.State("Melting away", "tell");
                    if (k >= 1) { r.Go("stalk"); wt = 0; }
                }
                else if (r.In("stalk"))
                {
                    q.Cloak = 1; q.Fade = D.N("unseen");
                    PatternRunner.Seek(q, P.X - P.Vx * D.N("behind") * u, P.Y - P.Vy * D.N("behind") * u, D.N("stalkSpeed") * u, D.N("stalkTurn"), dt);
                    // what it brushes shakes: every plant within 26 px is pushed the way it is going
                    var plants = r.Session.Plants;
                    for (int i = 0; i < plants.Count; i++)
                    {
                        var p = plants[i];
                        if (PatternRunner.Hypot(p.X - q.X, p.Y - q.Y) >= D.N("rustle") * u) continue;
                        p.Push(Math.Cos(q.Ang) * D.N("brush") * dt, Math.Sin(q.Ang) * D.N("brush") * dt); M.Arc(MarkTint.Ink, p.X, p.Y, 9 * u, 0, TAU, true); Brushed++;
                    }
                    if ((wt += dt) > D.N("wakeEvery")) { wt = 0; wake.Add(new Wake { X = q.X, Y = q.Y, T = 0 }); }
                    r.State("Cloaked", "tell");
                    if ((d < D.N("showWithin") * u && r.T > D.N("showAfter")) || r.T > D.N("stalkMost")) r.Go(d < D.N("showNear") * u ? "show" : "seen");
                }
                else if (r.In("show"))
                {
                    q.Sp = 0; q.Cloak = 0; q.Fade = Math.Min(1.0, D.N("unseen") + r.T / D.N("face")); q.Alert = 1;
                    if (r.T < D.N("face")) q.Ang = Math.Atan2(P.Y - q.Y, P.X - q.X);
                    M.Lane(r.T < D.N("face") ? MarkTint.Amber : MarkTint.Red, q.X, q.Y, q.Ang, D.Reach * u, D.N("laneHalf") * u); r.State("It shows " + r.Secs(D.D("show") - r.T), "tell");
                    if (r.T >= D.D("show")) r.Go("bite");
                }
                else
                {
                    q.Fade = 1; q.Sp = D.N("speed") * u; q.X += Math.Cos(q.Ang) * q.Sp * dt; q.Y += Math.Sin(q.Ang) * q.Sp * dt; q.Alert = 1; r.State("Bite", "hurt");
                    if (r.DistP(q.X, q.Y) < P.R + D.N("hit") * u) r.Hurt();
                    if (r.T >= D.D("bite")) { r.Go("seen"); dir = -dir; }
                }
            }
        }
    }
}
