// Forge.Combat.Logic: the first six patterns — Charge, Rage Speed-Up, Shockwave Slam, Orbit and Spit, Pack Cut-Off, Teleport
// Strike. Each is the page's RUN[id] (and SETUP[id]) line for line (games/the-maw/combat/index.html): the same states, the same
// order of operations within a tick, the same numbers, here named in the PatternDef. Distances are x u (r.U), clocks the
// pattern's own.
using System;
using System.Collections.Generic;

namespace Forge.Combat
{
    public static partial class Patterns
    {
        // ---- 01 Charge: the Strike Lance. Its tank dash, given a lock that can be read. ----
        static PatternDef Charge()
        {
            var d = Def("charge", "Charge", "strike-lance", "Strike Lance", 50,
                T => "Locks on for <b>" + T(0.6) + " s</b>, then charges <b>" + T(0.4) + " s</b> in a straight line.",
                "Step off the line once it stops turning. It cannot steer in the charge, and it drifts for a second after.");
            d.Phases = new[] { Ph("stalk", PhaseKind.Idle), Ph("lock", PhaseKind.Tell, 0.6), Ph("charge", PhaseKind.Strike, 0.4), Ph("rest", PhaseKind.Recover, 1.0) };
            d.Reach = 128;
            d.With("stalkSpeed", 62).With("stalkTurn", 2.6).With("lockRange", 135).With("lockAfter", 0.5).With("lockAnyway", 3)
             .With("track", 0.42).With("trackTurn", 7).With("laneHalf", 9).With("speed", 320).With("hit", 10).With("drift", 120);
            d.Marks = new[] { "lock: the lane of the charge, amber while it still turns (0.42 s), red once it has stopped" };
            d.Make = () => new ChargeRun();
            return d;
        }

        sealed class ChargeRun : PatternBehaviour
        {
            public override string First { get { return "stalk"; } }
            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; double u = r.U, d = r.DistP(q.X, q.Y);
                r.T += dt;
                if (r.In("stalk"))
                {
                    r.Hunt(q, D.N("stalkSpeed") * u, D.N("stalkTurn"), dt); r.State("Stalking");
                    if ((d < D.N("lockRange") * u && r.T > D.N("lockAfter")) || r.T > D.N("lockAnyway")) r.Go("lock");
                }
                else if (r.In("lock"))
                {
                    q.Sp = 0; bool tracking = r.T < D.N("track");
                    if (tracking) { double m = D.N("trackTurn") * dt; q.Ang = PatternRunner.Wrap(q.Ang + PatternRunner.Clamp(PatternRunner.Wrap(Math.Atan2(P.Y - q.Y, P.X - q.X) - q.Ang), -m, m)); }
                    q.Alert = 1; q.Tuck = 1;
                    r.Marks.Lane(tracking ? MarkTint.Amber : MarkTint.Red, q.X, q.Y, q.Ang, D.Reach * u, D.N("laneHalf") * u);
                    r.State("Lock " + r.Secs(D.D("lock") - r.T), "tell");
                    if (r.T >= D.D("lock")) r.Go("charge");
                }
                else if (r.In("charge"))
                {
                    q.Sp = D.N("speed") * u; PatternRunner.Forward(q, dt); q.Alert = 1; q.Tuck = 1; r.State("Charge", "hurt");
                    if (d < P.R + D.N("hit") * u) r.Hurt();
                    if (r.T >= D.D("charge")) r.Go("rest");
                }
                else
                {
                    q.Sp = Math.Max(0.0, D.N("drift") * u * (1.0 - r.T)); PatternRunner.Forward(q, dt); r.State("Spent");
                    if (r.T >= D.D("rest")) r.Go("stalk");
                }
                r.KeepIn(q);
            }
        }

        // ---- 05 Rage: the Blade Hunter. Hunger as speed: it resets when it feeds (on you). ----
        static PatternDef Rage()
        {
            var d = Def("rage", "Rage Speed-Up", "hunter", "Blade Hunter", 55,
                T => "Chases without rest and gains speed every second it has not fed. Its colour is its hunger: steel, then amber, then red. A bite cools it.",
                "It turns no faster as it speeds up. Cut inside its circle and it overshoots.");
            d.Phases = new[] { Ph("hunt", PhaseKind.Strike), Ph("fed", PhaseKind.Recover, 1.0) };
            d.Reach = 9;
            d.With("speed0", 50).With("gain", 30).With("speedMax", 360).With("turn", 2.9).With("hit", 9).With("brake", 300).With("cool", 1.6).With("heatSpan", 250);
            d.Marks = new[] { "none on the floor: its colour is the tell (PatternRunner.Heat: 0 steel, 0.5 amber, 1 its own red)" };
            d.Make = () => new RageRun();
            return d;
        }

        sealed class RageRun : PatternBehaviour
        {
            public override string First { get { return "hunt"; } }
            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; double u = r.U;
                r.T += dt;
                if (double.IsNaN(r.Heat)) r.Heat = 0;
                if (r.In("fed"))
                {
                    q.Sp = Math.Max(0.0, q.Sp - D.N("brake") * u * dt); PatternRunner.Forward(q, dt); q.Alert = 0;
                    r.Heat = Math.Max(0.0, r.Heat - dt * D.N("cool")); r.State("Fed");
                    if (r.T >= D.D("fed")) r.Go("hunt");
                }
                else
                {
                    double sp = Math.Min(D.N("speedMax") * u, (D.N("speed0") + D.N("gain") * r.T) * u);
                    r.Hunt(q, sp, D.N("turn"), dt);
                    r.Heat = PatternRunner.Clamp((sp / u - D.N("speed0")) / D.N("heatSpan"), 0, 1);
                    q.Alert = r.Heat > 0.8 ? (r.Heat - 0.8) * 5.0 : 0.0;
                    r.State((sp * r.Session.Pace / r.Session.G / (51.0 * r.U0)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "× your pace", r.Heat > 0.66 ? "hurt" : r.Heat > 0.3 ? "tell" : "");
                    if (r.DistP(q.X, q.Y) < P.R + D.N("hit") * u && r.Hurt()) r.Go("fed");
                }
                r.KeepIn(q);
            }
            public override void End(PatternRunner r) { r.Heat = double.NaN; }
        }

        // ---- 06 Shockwave slam: the Blade Puffer. Its defensive puff, let go as a ring with a gap between each pair of blades. ----
        static PatternDef ShockwaveSlam()
        {
            var d = Def("slam", "Shockwave Slam", "puffer", "Blade Puffer", 30,
                T => "Every <b>" + T(2) + " s</b> it stops, swells for <b>" + T(0.5) + " s</b> and bursts a ring.",
                "The ring has three gaps, ticked in amber while it swells. Stand in one.");
            d.Phases = new[] { Ph("walk", PhaseKind.Idle, 1.5), Ph("swell", PhaseKind.WindUp, 0.5) };
            d.Reach = 150;
            d.With("speed", 45).With("turn", 3).With("gap", 0.44).With("gaps", 3).With("ringStart", 14).With("ringSpeed", 170).With("ringThick", 4);
            d.Marks = new[] { "swell: each of the three gaps as an amber arc at the ring's reach with its two sides ticked", "ring: two red arcs (4 px apart) between the gaps, growing 170 px/s to 150 px" };
            d.Make = () => new SlamRun();
            return d;
        }

        sealed class SlamRun : PatternBehaviour
        {
            struct Wave { public double X, Y, R, Rot; }
            readonly List<Wave> waves = new List<Wave>();
            double rot;
            public override string First { get { return "walk"; } }
            public override int InFlight { get { return waves.Count; } }
            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; double u = r.U, Rm = D.Reach * u, GAP = D.N("gap"); const double TAU = PatternRunner.Tau;
                var M = r.Marks;
                r.T += dt;
                if (r.In("walk"))
                {
                    r.Hunt(q, D.N("speed") * u, D.N("turn"), dt); q.Puff = Math.Max(0.0, q.PuffWas - dt * 2.5); r.State("Closing");
                    if (r.T >= D.D("walk")) { r.Go("swell"); rot = r.Rand() * TAU; }
                }
                else
                {
                    q.Sp = 0; q.Puff = Math.Min(1.0, r.T / D.D("swell"));
                    for (int k = 0; k < 3; k++)
                    {
                        double a = rot + k * TAU / 3;
                        M.Arc(MarkTint.Amber, q.X, q.Y, Rm, a - GAP, a + GAP);
                        M.Seg(MarkTint.Amber, q.X + Math.Cos(a - GAP) * Rm * 0.25, q.Y + Math.Sin(a - GAP) * Rm * 0.25, q.X + Math.Cos(a - GAP) * Rm, q.Y + Math.Sin(a - GAP) * Rm);
                        M.Seg(MarkTint.Amber, q.X + Math.Cos(a + GAP) * Rm * 0.25, q.Y + Math.Sin(a + GAP) * Rm * 0.25, q.X + Math.Cos(a + GAP) * Rm, q.Y + Math.Sin(a + GAP) * Rm);
                    }
                    r.State("Swelling " + r.Secs(D.D("swell") - r.T), "tell");
                    if (r.T >= D.D("swell")) { waves.Add(new Wave { X = q.X, Y = q.Y, R = D.N("ringStart") * u, Rot = rot }); r.Go("walk"); }
                }
                for (int i = 0; i < waves.Count; i++)
                {
                    var w = waves[i]; double r0 = w.R; w.R += D.N("ringSpeed") * u * dt;
                    if (w.R > Rm) { waves.RemoveAt(i--); continue; }
                    waves[i] = w;
                    for (int k = 0; k < 3; k++)
                    {
                        double a = w.Rot + k * TAU / 3;
                        M.Arc(MarkTint.Red, w.X, w.Y, w.R, a + GAP, a + TAU / 3 - GAP);
                        M.Arc(MarkTint.Red, w.X, w.Y, Math.Max(0.0, w.R - D.N("ringThick") * u), a + GAP, a + TAU / 3 - GAP);
                    }
                    double d = r.DistP(w.X, w.Y), ang = Math.Atan2(P.Y - w.Y, P.X - w.X); bool inGap = false;
                    for (int k = 0; k < 3; k++) if (Math.Abs(PatternRunner.Wrap(ang - (w.Rot + k * TAU / 3))) < GAP) inGap = true;
                    if (!inGap && d + P.R * 0.5 >= r0 && d - P.R * 0.5 <= w.R) r.Hurt();
                    r.State("Ring", "hurt");
                }
                r.KeepIn(q);
            }
        }

        // ---- 09 Orbit and spit: the Lattice Eel. It never closes; you have to. ----
        static PatternDef OrbitAndSpit()
        {
            var d = Def("spit", "Orbit and Spit", "eel", "Lattice Eel", 75,
                T => "Holds its range, circles you, and spits a glob every <b>" + T(1.6) + " s</b> at where you will be.",
                "The globs lead your walk, so change pace or direction. It backs off when you close in: corner it at the arena edge.");
            d.Phases = new[] { Ph("circle", PhaseKind.Idle, 1.15), Ph("aim", PhaseKind.Tell, 0.45) };
            d.Reach = 300;   // a glob flies 200 px/s for 1.5 s
            d.With("near", 88).With("far", 125).With("speed", 60).With("backSpeed", 80).With("turn", 3.2).With("period", 1.6).With("globSpeed", 200).With("globLife", 1.5).With("globR", 4).With("leadMax", 120);
            d.Marks = new[] { "aim (the last 0.45 s before a spit): an amber line to an amber cross where the glob is going", "glob: a red hatched disc 4 px across with a short red tail" };
            d.Make = () => new SpitRun();
            return d;
        }

        sealed class SpitRun : PatternBehaviour
        {
            struct Glob { public double X, Y, Vx, Vy, Life; }
            readonly List<Glob> globs = new List<Glob>();
            int dir = 1;
            public override string First { get { return "circle"; } }
            public override int InFlight { get { return globs.Count; } }
            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; var S = r.Session; var M = r.Marks; double u = r.U;
                double d = r.DistP(q.X, q.Y), a = Math.Atan2(P.Y - q.Y, P.X - q.X), near = D.N("near") * u;
                r.T += dt;
                if (PatternRunner.Hypot(q.X - r.C, q.Y - r.C) > r.Arena * 1.2) dir = -dir;
                double ta = d > D.N("far") * u ? a : d < near ? a + Math.PI : a + Math.PI / 2 * dir;
                PatternRunner.Seek(q, q.X + Math.Cos(ta) * 50 * u, q.Y + Math.Sin(ta) * 50 * u, d < near ? D.N("backSpeed") * u : D.N("speed") * u, D.N("turn"), dt);
                double gs = D.N("globSpeed") * u, fly = d * S.G / (gs * S.Pace), k = P.Moving ? Math.Min(P.Walk * fly, D.N("leadMax") * u) : 0.0, tx = P.X + P.Vx * k, ty = P.Y + P.Vy * k;
                bool aiming = r.T > D.D("circle");
                if (aiming) { M.Seg(MarkTint.Amber, q.X, q.Y, tx, ty); M.Cross(MarkTint.Amber, tx, ty, 5 * u); q.Alert = 1; if (r.In("circle")) r.Go("aim", r.T); }
                if (r.T >= D.N("period"))
                {
                    r.Go("circle");
                    double ga = Math.Atan2(ty - q.Y, tx - q.X);
                    globs.Add(new Glob { X = q.X, Y = q.Y, Vx = Math.Cos(ga) * gs, Vy = Math.Sin(ga) * gs, Life = D.N("globLife") });
                }
                double gr = D.N("globR") * u;
                for (int i = 0; i < globs.Count; i++)
                {
                    var g = globs[i]; g.X += g.Vx * dt; g.Y += g.Vy * dt; g.Life -= dt; globs[i] = g;
                    M.Ring(MarkTint.Red, g.X, g.Y, gr); M.Disc(MarkTint.Red, g.X, g.Y, gr); M.Thick(MarkTint.Red, g.X, g.Y, g.X - g.Vx * 0.07, g.Y - g.Vy * 0.07, 1.2 * u);
                    if (g.Life <= 0) globs.RemoveAt(i--);
                    else if (r.DistP(g.X, g.Y) < P.R * 0.8 + gr && r.Hurt()) globs.RemoveAt(i--);
                }
                r.State(d < near ? "Backing off" : "Circling", r.T > D.D("circle") ? "tell" : "");
                r.KeepIn(q);
            }
        }

        // ---- 07 Pack cut-off: Sickle Swifts. The school splits: one drives, four go where you are going. ----
        static PatternDef PackCutOff()
        {
            var d = Def("pack", "Pack Cut-Off", "swift", "Sickle Swift", 18,
                T => "One swift rushes you. The other four run to the spot you are heading for, then turn in.",
                "The cross is where they are going. Change direction before they get there and the trap is empty.");
            d.Count = 5;
            d.Phases = new[] { Ph("herd", PhaseKind.Tell), Ph("scatter", PhaseKind.Recover, 1.4) };
            d.Reach = 90;   // how far ahead of the player the trap is set
            d.With("driver", 100).With("flank", 125).With("scatterSpeed", 130).With("turn", 5).With("spread", 22).With("arrive", 14).With("turnIn", 1.2).With("hit", 5);
            d.Marks = new[] { "herd: an amber cross 90 px ahead of the player's walk, where the four are going" };
            d.Make = () => new PackRun();
            return d;
        }

        sealed class PackRun : PatternBehaviour
        {
            double scat;
            public override string First { get { return "herd"; } }
            public override bool EntersItself { get { return true; } }
            public override void Setup(PatternRunner r, double x, double y, double ang)
            {
                double u = r.U;
                for (int i = 0; i < r.Def.Count; i++)
                {
                    var m = r.Enter(r.Def.SpeciesKey, x + Math.Cos(i * 1.3) * 20 * u, y + Math.Sin(i * 1.3) * 20 * u, ang, r.Def.Size * u);
                    if (m != null) r.Extra.Add(m);
                }
                r.B = r.Extra.Count > 0 ? r.Extra[0] : null;
                scat = 0;
            }
            public override void Tick(PatternRunner r, double dt)
            {
                var D = r.Def; var P = r.P; double u = r.U, ax, ay;
                r.Lead(D.Reach, out ax, out ay);
                bool scattered = scat > 0;
                if (scattered) scat -= dt; else r.Marks.Cross(MarkTint.Amber, ax, ay, 7 * u);
                if (scattered != r.In("scatter")) r.Go(scattered ? "scatter" : "herd");
                r.T += dt;
                for (int i = 0; i < r.Extra.Count; i++)
                {
                    var m = r.Extra[i]; double tx, ty, sp;
                    m.Turn = Math.Max(0.0, m.Turn - dt);
                    if (scattered) { tx = m.X + (m.X - P.X); ty = m.Y + (m.Y - P.Y); sp = D.N("scatterSpeed") * u; }
                    else if (i == 0 || m.Turn > 0) { tx = P.X; ty = P.Y; sp = (i == 0 ? D.N("driver") : D.N("flank")) * u; }
                    else
                    {
                        double o = (i - 2.5) * D.N("spread") * u; tx = ax - P.Vy * o; ty = ay + P.Vx * o; sp = D.N("flank") * u;
                        if (PatternRunner.Hypot(tx - m.X, ty - m.Y) < D.N("arrive") * u) m.Turn = D.N("turnIn");
                    }
                    PatternRunner.Seek(m, tx, ty, sp, D.N("turn"), dt); m.Alert = scattered ? 0 : 1; r.KeepIn(m);
                    if (!scattered && r.DistP(m.X, m.Y) < P.R + D.N("hit") * u && r.Hurt()) scat = D.D("scatter");
                }
                r.State(scattered ? "Scattered" : "Herding", scattered ? "" : "tell");
            }
        }

        // ---- 04 Teleport strike: the Cloak Rogue. Its stalking cloak, used to change places. ----
        static PatternDef TeleportStrike()
        {
            var d = Def("blink", "Teleport Strike", "rogue", "Cloak Rogue", 60,
                T => "Every <b>" + T(2) + " s</b> it cloaks, comes back behind you and bites forward.",
                "Keep moving: the mark shows where it lands. Turn or sidestep before the bite.");
            d.Phases = new[] { Ph("stalk", PhaseKind.Idle, 1.05), Ph("fade", PhaseKind.Tell, 0.3), Ph("gone", PhaseKind.Tell, 0.25), Ph("show", PhaseKind.WindUp, 0.3), Ph("bite", PhaseKind.Strike, 0.22) };
            d.Reach = 70;
            d.With("stalkSpeed", 30).With("stalkTurn", 2.2).With("behind", 60).With("landR", 12).With("face", 0.2).With("laneHalf", 8).With("speed", 300).With("hit", 9).With("restart", 0.18);
            d.Marks = new[] { "gone, show: an amber ring 12 px where it lands, 60 px behind the player", "show: the red lane of its bite, 70 px" };
            d.Make = () => new BlinkRun();
            return d;
        }

        sealed class BlinkRun : PatternBehaviour
        {
            double lx, ly;
            public override string First { get { return "stalk"; } }
            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; var M = r.Marks; double u = r.U;
                r.T += dt;
                if (r.In("stalk"))
                {
                    r.Hunt(q, D.N("stalkSpeed") * u, D.N("stalkTurn"), dt); q.Cloak = 0; r.State("Stalking");
                    if (r.T >= D.D("stalk")) r.Go("fade");
                }
                else if (r.In("fade"))
                {
                    q.Sp = 0; q.Cloak = 1; q.Fade = Math.Max(0.0, 1.0 - r.T / D.D("fade")); r.State("Cloaking", "tell");
                    if (r.T >= D.D("fade")) { r.Go("gone"); q.Hidden = true; lx = P.X - P.Hx * D.N("behind") * u; ly = P.Y - P.Hy * D.N("behind") * u; }
                }
                else if (r.In("gone"))
                {
                    M.Ring(MarkTint.Amber, lx, ly, D.N("landR") * u); r.State("Gone", "tell");
                    if (r.T >= D.D("gone")) { r.Go("show"); q.Hidden = false; q.X = lx; q.Y = ly; q.Ang = Math.Atan2(P.Y - q.Y, P.X - q.X); r.SnapTo(q); }
                }
                else if (r.In("show"))
                {
                    q.Sp = 0; q.Cloak = 0; q.Fade = Math.Min(1.0, r.T / D.N("face")); q.Alert = 1;
                    if (r.T < D.N("face")) q.Ang = Math.Atan2(P.Y - q.Y, P.X - q.X);
                    M.Lane(MarkTint.Red, q.X, q.Y, q.Ang, D.Reach * u, D.N("laneHalf") * u); M.Ring(MarkTint.Amber, lx, ly, D.N("landR") * u); r.State("Behind you", "tell");
                    if (r.T >= D.D("show")) r.Go("bite");
                }
                else
                {
                    q.Fade = 1; q.Sp = D.N("speed") * u; PatternRunner.Forward(q, dt); q.Alert = 1; r.State("Bite", "hurt");
                    if (r.DistP(q.X, q.Y) < P.R + D.N("hit") * u) r.Hurt();
                    if (r.T >= D.D("bite")) r.Go("stalk", D.N("restart"));
                }
                r.KeepIn(q);
            }
        }
    }
}
