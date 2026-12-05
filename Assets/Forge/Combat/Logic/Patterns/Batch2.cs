// Forge.Combat.Logic: the second seven — Spin Sweep, Summon Adds, Playing Dead, Gaze, False Prey, Alarm Chain, Thief. The page's
// RUN[id] and SETUP[id] line for line, as Batch1.cs.
//
// THE RULE FOR AN AREA. Stepping into an area attack's zone never hurts at once: it starts a charge (drawn in amber, the zone
// filling), and the attack lands when the charge is done. The Spin Sweep's dotted ring, the carcass's reach and the wisp's are
// such triggers (PatternDef.AreaTrigger); the Gaze's ring hurts only what keeps moving in it for 0.3 s.
using System;
using System.Collections.Generic;

namespace Forge.Combat
{
    public static partial class Patterns
    {
        // ---- 02 Spin sweep: the Glass Star. A wheel of rays turning about its own centre; one ray, grown long, is the beam. ----
        static PatternDef SpinSweep()
        {
            var d = Def("sweep", "Spin Sweep", "glass-star", "Glass Star", 46,
                T => "Rolls at you slowly. Its dotted ring is a trigger: step inside and it winds up for <b>" + T(0.6) + " s</b>, then one ray sweeps the whole ring in <b>" + T(0.7) + " s</b>.",
                "Stepping in is safe; staying is not. Leave the ring during the wind-up. It is spent for a moment after the sweep.");
            d.Phases = new[] { Ph("roll", PhaseKind.Idle), Ph("wind", PhaseKind.WindUp, 0.6), Ph("sweep", PhaseKind.Strike, 0.7), Ph("spent", PhaseKind.Recover, 1.2) };
            d.Reach = 90; d.AreaTrigger = true;
            d.With("speed", 40).With("armAfter", 0.6).With("stop", 20).With("rayHalf", 2.2);
            d.Marks = new[] { "roll, spent: its ring, dashed ink (a trigger, nothing in it hurts)", "wind: the ring in amber filling with hatching, the ray growing on the far side, an arrow for the way it will turn",
                "sweep: the ring in red, the ray three wide with a red wedge behind it and an amber one ahead" };
            d.Make = () => new SweepRun();
            return d;
        }

        sealed class SweepRun : PatternBehaviour
        {
            double a0;
            public override string First { get { return "roll"; } }
            static void Ray(PatternRunner r, MarkTint c, Guest q, double a, double k, double len, out double x, out double y)
            {
                x = q.X + Math.Cos(a) * len * k; y = q.Y + Math.Sin(a) * len * k;
                r.Marks.Thick(c, q.X, q.Y, x, y, r.Def.N("rayHalf") * r.U); r.Marks.Ring(c, x, y, 4 * r.U);
            }
            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; var M = r.Marks; double u = r.U, len = D.Reach * u, d = r.DistP(q.X, q.Y); const double TAU = PatternRunner.Tau;
                bool inside = d < len + P.R * 0.5;
                q.Rigid = true; q.Centre = true; r.T += dt; q.Sp = D.N("speed") * u;
                double tx, ty;
                if (r.In("roll"))
                {
                    // its ring is a trigger, not the attack: nothing in it hurts until you step in
                    double gx, gy, gk; Chase.Goal(r, q, dt, out gx, out gy, out gk);
                    double a = Math.Atan2(gy - q.Y, gx - q.X);
                    if (PatternRunner.Hypot(gx - q.X, gy - q.Y) > D.N("stop") * u) { q.X += Math.Cos(a) * D.N("speed") * u * gk * dt; q.Y += Math.Sin(a) * D.N("speed") * u * gk * dt; }
                    q.Ang = PatternRunner.Wrap(q.Ang + TAU / 5 * dt); q.Alert = 0; M.Ring(MarkTint.Ink, q.X, q.Y, len, true); r.State("Rolling");
                    if (inside && r.T > D.N("armAfter")) { r.Go("wind"); a0 = Math.Atan2(P.Y - q.Y, P.X - q.X) + Math.PI; }
                }
                else if (r.In("wind"))
                {
                    // the charge: it spins up, the ring fills, the ray grows out on the far side from you
                    double k = r.T / D.D("wind");
                    q.Ang = PatternRunner.Wrap(q.Ang + TAU * (0.3 + 2.2 * k * k) * dt); q.Alert = k;
                    M.Ring(MarkTint.Amber, q.X, q.Y, len); M.Disc(MarkTint.Amber, q.X, q.Y, len * k); Ray(r, MarkTint.Amber, q, a0, k, len, out tx, out ty);
                    M.Head(MarkTint.Amber, q.X + Math.Cos(a0 + 0.35) * len, q.Y + Math.Sin(a0 + 0.35) * len, a0 + 0.35 + Math.PI / 2, 9 * u); M.Arc(MarkTint.Amber, q.X, q.Y, len, a0, a0 + 0.35);
                    r.State("Winding up " + r.Secs(D.D("wind") - r.T), "tell");
                    if (r.T >= D.D("wind")) r.Go("sweep");
                }
                else if (r.In("sweep"))
                {
                    // the attack: one turn of the ray through the whole ring
                    double k = Math.Min(1.0, r.T / D.D("sweep")), a = a0 + TAU * k;
                    q.Ang = PatternRunner.Wrap(q.Ang + TAU * 2.5 * dt); q.Alert = 1; M.Ring(MarkTint.Red, q.X, q.Y, len);
                    M.Fan(MarkTint.Red, q.X, q.Y, len, a - Math.Min(1.3, TAU * k), a, 16); Ray(r, MarkTint.Red, q, a, 1, len, out tx, out ty); M.Fan(MarkTint.Amber, q.X, q.Y, len, a, a + 0.6, 5);
                    r.State("Sweep", "hurt");
                    if (r.DistSeg(q.X, q.Y, tx, ty) < P.R) r.Hurt();
                    if (k >= 1) r.Go("spent");
                }
                else
                {
                    q.Ang = PatternRunner.Wrap(q.Ang + TAU / 8 * dt); q.Alert = 0; M.Ring(MarkTint.Ink, q.X, q.Y, len, true); r.State("Spent");
                    if (r.T >= D.D("spent")) r.Go("roll");
                }
            }
        }

        // ---- 03 Summon adds: the Bell Jelly drifts round the arena and buds Studded Leeches from its tendrils; the leeches are food. ----
        static PatternDef SummonAdds()
        {
            var d = Def("adds", "Summon Adds", "jelly", "Bell Jelly", 70,
                T => "Drifts round the arena and buds a Studded Leech from its tendrils every <b>" + T(2) + " s</b>. Each one chases you for " + T(8) + " s.",
                "The adds are food: hold Lunge and let go to eat one. Up to five at once.");
            d.Phases = new[] { Ph("drift", PhaseKind.Idle, 1.6), Ph("bud", PhaseKind.Tell, 0.4) };
            d.Reach = 5;
            d.With("orbit", 0.72).With("speed", 35).With("turn", 1.6).With("period", 2).With("most", 5).With("addSize", 16).With("addLife", 8).With("addSpeed", 100).With("addTurn", 3.8).With("hit", 5);
            d.Marks = new[] { "none: the jelly swells for 0.4 s before it buds" };
            d.Make = () => new AddsRun();
            return d;
        }

        sealed class AddsRun : PatternBehaviour
        {
            int eaten;
            public override string First { get { return "drift"; } }
            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; double u = r.U, Rr = r.Arena * D.N("orbit");
                r.T += dt; q.W += dt * D.N("speed") * u / Rr;
                PatternRunner.Seek(q, r.C + Math.Cos(q.W) * Rr, r.C + Math.Sin(q.W) * Rr, D.N("speed") * u, D.N("turn"), dt);
                int live = 0;
                for (int i = 0; i < r.Extra.Count; i++) if (!r.Extra[i].Dead) live++;
                bool budding = r.T > D.D("drift");
                q.Puff = budding ? (r.T - D.D("drift")) / D.D("bud") : Math.Max(0.0, q.PuffWas - dt * 3);
                if (budding && r.In("drift")) r.Go("bud", r.T);
                if (r.T >= D.N("period"))
                {
                    r.Go("drift");
                    if (live < (int)D.N("most"))
                    {
                        double tx, ty; PatternRunner.Tail(q, out tx, out ty);
                        var m = r.Enter("leech", tx, ty, q.Ang + Math.PI, D.N("addSize") * u, true);
                        if (m != null) { m.Life = D.N("addLife"); r.Extra.Add(m); }
                    }
                }
                for (int i = 0; i < r.Extra.Count; i++)
                {
                    var m = r.Extra[i];
                    if (m.Dead) { r.Extra.RemoveAt(i--); if (m.Life > 0 && !m.HitMe) eaten++; continue; }
                    if (m.Caught) continue;
                    m.Life -= dt;
                    if (m.Life <= 0) { r.Leave(m); r.Extra.RemoveAt(i--); continue; }
                    r.Hunt(m, D.N("addSpeed") * u, D.N("addTurn"), dt); m.Alert = 1;
                    if (r.DistP(m.X, m.Y) < P.R + D.N("hit") * u && r.Hurt()) { m.HitMe = true; r.Leave(m); r.Extra.RemoveAt(i--); }
                }
                r.State(live + " add" + (live == 1 ? "" : "s") + (eaten > 0 ? " · " + eaten + " eaten" : ""), live > 0 ? "tell" : "");
            }
        }

        // ---- 12 Playing dead: the Fin Puffer, let out of air. ----
        static PatternDef PlayingDead()
        {
            var d = Def("dead", "Playing Dead", "fin-puffer", "Fin Puffer", 30,
                T => "Lies dim and still like a carcass. Come close and it snaps after <b>" + T(0.35) + " s</b>, then drifts off to lie down again.",
                "A real carcass does not breathe: watch it swell and sink. Stay outside the amber ring when it wakes.");
            d.Phases = new[] { Ph("dead", PhaseKind.Idle), Ph("snap", PhaseKind.WindUp, 0.35), Ph("off", PhaseKind.Recover) };
            d.Reach = 48; d.AreaTrigger = true;
            d.With("armAfter", 1.5).With("trigger", 40).With("offSpeed", 90).With("offTurn", 3).With("offMost", 5).With("arrive", 10);
            d.Marks = new[] { "snap: an amber ring 48 px, hatched; red on the tick it lands" };
            d.Make = () => new DeadRun();
            return d;
        }

        sealed class DeadRun : PatternBehaviour
        {
            double lx, ly, ph0;
            public override string First { get { return "dead"; } }
            public override void Setup(PatternRunner r, double x, double y, double ang)
            {
                var q = r.B; double sx, sy; r.Spot(20, 70, out sx, out sy);
                r.Session.Stage.Read(q);
                q.X = sx; q.Y = sy; q.Rigid = q.Stiff = true; ph0 = q.PhaseWas; q.HoldPhase = ph0; r.SnapTo(q);
            }
            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; var M = r.Marks; double u = r.U, R = D.Reach * u;
                r.T += dt;
                if (r.In("dead"))
                {
                    q.Sp = 0; q.HoldPhase = ph0; q.Fade = 0.42; q.Puff = 0.12 + 0.1 * Math.Sin(r.T * 2.2); r.State("A carcass?");
                    if (r.T > D.N("armAfter") && r.DistP(q.X, q.Y) < D.N("trigger") * u) { r.Go("snap"); q.HoldPhase = double.NaN; }
                }
                else if (r.In("snap"))
                {
                    q.Fade = 1; q.Puff = Math.Min(1.0, r.T / D.D("snap")); q.Alert = 1; M.Ring(MarkTint.Amber, q.X, q.Y, R); M.Disc(MarkTint.Amber, q.X, q.Y, R);
                    r.State("Not dead " + r.Secs(D.D("snap") - r.T), "tell");
                    if (r.T >= D.D("snap"))
                    {
                        M.Ring(MarkTint.Red, q.X, q.Y, R);
                        if (r.DistP(q.X, q.Y) < R + P.R * 0.5) r.Hurt();
                        r.Go("off"); r.Spot(30, 120, out lx, out ly);
                    }
                }
                else
                {
                    q.Fade = 1; q.Puff = Math.Max(0.0, q.PuffWas - dt * 2); PatternRunner.Seek(q, lx, ly, D.N("offSpeed") * u, D.N("offTurn"), dt); r.State("Drifting off");
                    if (r.T > D.N("offMost") || PatternRunner.Hypot(lx - q.X, ly - q.Y) < D.N("arrive") * u) { r.Go("dead"); ph0 = q.PhaseWas; }
                }
            }
        }

        // ---- 13 Gaze: the Halo-eyed Seraph. It strikes what moves while its eye is open. ----
        static PatternDef Gaze()
        {
            var d = Def("gaze", "Gaze", "halo-eyed-seraph", "Halo-eyed Seraph", 60,
                T => "Its eye opens for <b>" + T(2.4) + " s</b>, shuts for <b>" + T(2.2) + " s</b>. Anything inside the ring that moves while it is open is struck.",
                "Dashed amber ring: it is about to open, stop. Red ring: hold still. Auto shows the crossing.");
            d.Phases = new[] { Ph("shut", PhaseKind.Idle, 2.2), Ph("open", PhaseKind.Strike, 2.4) };
            d.Reach = 135;
            d.With("warn", 1.7).With("turn", 1.2).With("see", 0.3).With("forget", 2);
            d.Marks = new[] { "shut: its ring dashed, ink, then amber for the last 0.5 s", "open: the ring red; an amber line to the player and a ring closing on it while it is seen moving; a red bolt when it strikes" };
            d.Make = () => new GazeRun();
            return d;
        }

        sealed class GazeRun : PatternBehaviour
        {
            double see;
            public override string First { get { return "shut"; } }
            public override void Setup(PatternRunner r, double x, double y, double ang)
            {
                var q = r.B; q.X = r.C; q.Y = r.C; see = 0; q.Rigid = q.Stiff = true; r.SnapTo(q);
            }
            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; var M = r.Marks; double u = r.U, Rg = D.Reach * u, d = r.DistP(q.X, q.Y), m = D.N("turn") * dt;
                r.T += dt; q.Sp = 0;
                q.Ang = PatternRunner.Wrap(q.Ang + PatternRunner.Clamp(PatternRunner.Wrap(Math.Atan2(P.Y - q.Y, P.X - q.X) - q.Ang), -m, m));
                if (r.In("shut"))
                {
                    q.Alert = 0; q.Fade = 0.6; bool soon = r.T > D.N("warn");
                    M.Ring(soon ? MarkTint.Amber : MarkTint.Ink, q.X, q.Y, Rg, true);
                    if (soon) r.Session.AutoStill = true;
                    r.State(soon ? "Opening " + r.Secs(D.D("shut") - r.T) : "Eye shut: move", soon ? "tell" : "");
                    if (r.T >= D.D("shut")) { r.Go("open"); see = 0; }
                }
                else
                {
                    q.Alert = 1; q.Fade = 1; r.Session.AutoStill = true; M.Ring(MarkTint.Red, q.X, q.Y, Rg);
                    bool seen = d < Rg && P.Moving;
                    see = seen ? see + dt : Math.Max(0.0, see - dt * D.N("forget"));
                    if (seen) { M.Seg(MarkTint.Amber, q.X, q.Y, P.X, P.Y); M.Ring(MarkTint.Amber, P.X, P.Y, P.R * (1.6 - see * 2)); }
                    r.State(seen ? "It sees you" : "Eye open: hold still", "hurt");
                    if (see > D.N("see")) { M.Thick(MarkTint.Red, q.X, q.Y, P.X, P.Y, 2 * u); M.Ring(MarkTint.Red, P.X, P.Y, P.R); r.Hurt(); see = 0; }
                    if (r.T >= D.D("open")) r.Go("shut");
                }
            }
        }

        // ---- 14 False prey: the Halo Angler's light looks like a Lantern Wisp, the easiest meal. ----
        static PatternDef FalsePrey()
        {
            var d = Def("bait", "False Prey", "puffer-plated-angler-25d9", "Halo Angler", 88,
                T => "A cloaked Halo Angler holds a Lantern Wisp in front of its mouth. Touch or eat the wisp and it snaps after <b>" + T(0.3) + " s</b>.",
                "The wisp is real food. Take it at full neck stretch from the far side, outside the snap ring, or leave it.");
            d.Phases = new[] { Ph("wait", PhaseKind.Idle), Ph("snap", PhaseKind.WindUp, 0.3), Ph("move", PhaseKind.Recover) };
            d.Reach = 76; d.AreaTrigger = true;
            d.With("hold", 50).With("touch", 22).With("wispSize", 13).With("moveSpeed", 70).With("moveTurn", 2.5).With("moveMost", 5).With("arrive", 10);
            d.Marks = new[] { "the wisp: an amber halo breathing round it, hatched, with eight rays", "snap: an amber ring 76 px round the angler, hatched; red on the tick it lands" };
            d.Make = () => new BaitRun();
            return d;
        }

        sealed class BaitRun : PatternBehaviour
        {
            double lx, ly;
            public override string First { get { return "wait"; } }
            public override void Setup(PatternRunner r, double x, double y, double ang)
            {
                var q = r.B; double sx, sy; r.Spot(20, 90, out sx, out sy);
                q.X = sx; q.Y = sy; q.Rigid = q.Stiff = true; r.SnapTo(q);
                var n = r.Enter("wisp", sx, sy, 0, r.Def.N("wispSize") * r.U, true);
                if (n != null) r.Extra.Add(n);
            }
            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; var M = r.Marks; double u = r.U; const double TAU = PatternRunner.Tau;
                r.T += dt;
                Guest w = r.Extra.Count > 0 ? r.Extra[0] : null;
                if (w != null && w.Dead) { r.Extra.Remove(w); w = null; if (r.In("wait")) r.Go("snap"); }
                double mx = q.X + Math.Cos(q.Ang) * D.N("hold") * u, my = q.Y + Math.Sin(q.Ang) * D.N("hold") * u, SNAP = D.Reach * u;
                if (w != null && !w.Caught)
                {
                    w.X = mx + Math.Cos(r.T * 2.4) * 5 * u; w.Y = my + Math.Sin(r.T * 3.1) * 5 * u; w.Ang = r.T * 2.4 + Math.PI / 2; w.Sp = 12 * u;
                    // the bait is the brightest thing on the floor: the wisp lit to its full, a halo breathing round it, rays
                    double time = r.Session.Stage.Time;
                    w.Fade = 1; w.Gulp = 1; w.Alarm = 1;
                    double pl = 0.5 + 0.5 * Math.Sin(time * 4.2), hr = (9 + 4 * pl) * u;
                    M.Disc(MarkTint.Amber, w.X, w.Y, hr); M.Ring(MarkTint.Amber, w.X, w.Y, hr); M.Ring(MarkTint.Amber, w.X, w.Y, hr * 0.55);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * TAU / 8 + time * 0.6;
                        M.Seg(MarkTint.Amber, w.X + Math.Cos(a) * hr * 1.2, w.Y + Math.Sin(a) * hr * 1.2, w.X + Math.Cos(a) * hr * (1.55 + 0.35 * pl), w.Y + Math.Sin(a) * hr * (1.55 + 0.35 * pl));
                    }
                }
                if (r.In("wait"))
                {
                    q.Sp = 0; q.Cloak = 1; q.Fade = 0.2; r.State("A wisp, alone");
                    if (w != null && (w.Caught || r.DistP(w.X, w.Y) < D.N("touch") * u)) r.Go("snap");
                }
                else if (r.In("snap"))
                {
                    q.Cloak = 0; q.Fade = 1; q.Alert = 1; M.Ring(MarkTint.Amber, q.X, q.Y, SNAP); M.Disc(MarkTint.Amber, q.X, q.Y, SNAP);
                    r.State("It was bait " + r.Secs(D.D("snap") - r.T), "tell");
                    if (r.T >= D.D("snap"))
                    {
                        M.Ring(MarkTint.Red, q.X, q.Y, SNAP);
                        if (r.DistP(q.X, q.Y) < SNAP + P.R * 0.4) r.Hurt();
                        r.Go("move"); r.Spot(30, 115, out lx, out ly);
                    }
                }
                else
                {
                    q.Cloak = 0; q.Fade = Math.Max(0.2, 1.0 - r.T / 3); PatternRunner.Seek(q, lx, ly, D.N("moveSpeed") * u, D.N("moveTurn"), dt); r.State("Moving its ground");
                    if (r.T > D.N("moveMost") || PatternRunner.Hypot(lx - q.X, ly - q.Y) < D.N("arrive") * u)
                    {
                        r.Go("wait");
                        if (w != null && !w.Dead) { if (r.Session.Player.Held == w) r.Session.Player.Held = null; r.Leave(w); r.Extra.Remove(w); }
                        var n = r.Enter("wisp", q.X, q.Y, 0, D.N("wispSize") * u, true);
                        r.Extra.Clear(); if (n != null) r.Extra.Add(n);
                    }
                }
            }
        }

        // ---- 15 Alarm chain: Lantern Wisps are the eyes, the Blade Hunter is the teeth. ----
        static PatternDef AlarmChain()
        {
            var d = Def("alarm", "Alarm Chain", "hunter", "Blade Hunter", 55,
                T => "Wisps that see you move blink. The blink passes wisp to wisp until it reaches the sleeping Blade Hunter, which comes to where you were seen.",
                "Stand still near a wisp and it does not see you. Or eat a wisp to break the chain.");
            d.Phases = new[] { Ph("doze", PhaseKind.Idle), Ph("come", PhaseKind.Tell), Ph("look", PhaseKind.Tell, 1.6), Ph("chase", PhaseKind.Strike, 5), Ph("home", PhaseKind.Recover) };
            d.Reach = 9;
            d.With("wisps", 8).With("ring", 85).With("wispSize", 9).With("sees", 62).With("blink", 0.9).With("rest", 4.5).With("relay", 0.35).With("pass", 125).With("link", 0.6)
             .With("comeSpeed", 140).With("comeTurn", 3.2).With("wake", 95).With("spin", 2.2).With("chaseSpeed", 125).With("chaseTurn", 3).With("homeSpeed", 90).With("homeTurn", 2.5).With("hit", 9);
            d.Marks = new[] { "a wisp that blinks: an amber ring growing off it", "the blink passing: an amber line wisp to wisp for 0.6 s", "come: an amber cross where the player was seen" };
            d.Make = () => new AlarmRun();
            return d;
        }

        sealed class AlarmRun : PatternBehaviour
        {
            struct Link { public Guest A, B; public double T; }
            readonly List<Link> links = new List<Link>();
            double hx, hy, ox, oy;
            public override string First { get { return "doze"; } }
            public override void Setup(PatternRunner r, double x, double y, double ang)
            {
                var q = r.B; var D = r.Def; double u = r.U; const double TAU = PatternRunner.Tau;
                hx = q.X; hy = q.Y;
                double a0 = Math.Atan2(y - r.C, x - r.C); int n = (int)D.N("wisps");
                for (int i = 0; i < n; i++)
                {
                    double a = a0 + (i + 0.5) * TAU / n, rr = D.N("ring") * u;
                    var m = r.Enter("wisp", r.C + Math.Cos(a) * rr, r.C + Math.Sin(a) * rr, a, D.N("wispSize") * u, true);
                    if (m == null) continue;
                    m.Hx = m.X; m.Hy = m.Y; m.W = i * 1.7; m.Cd = 0; r.Extra.Add(m);
                }
            }
            void Fire(PatternRunner r, Guest m, double x, double y, Guest from)
            {
                var D = r.Def;
                m.Al = D.N("blink"); m.Cd = D.N("rest"); m.Ox = x; m.Oy = y; m.Relay = D.N("relay");
                if (from != null) links.Add(new Link { A = from, B = m, T = D.N("link") });
            }
            static double Far(Guest a, Guest b) { return PatternRunner.Hypot(a.X - b.X, a.Y - b.Y); }
            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; var M = r.Marks; double u = r.U; const double TAU = PatternRunner.Tau;
                r.T += dt;
                for (int i = 0; i < r.Extra.Count; i++)
                {
                    var m = r.Extra[i];
                    if (m.Dead) { r.Extra.RemoveAt(i--); continue; }
                    if (m.Caught) continue;
                    m.W += dt; m.X = m.Hx + Math.Cos(m.W * 0.9) * 6 * u; m.Y = m.Hy + Math.Sin(m.W * 1.3) * 6 * u; m.Ang = m.W * 0.9 + Math.PI / 2; m.Sp = 8 * u;
                    m.Cd = Math.Max(0.0, m.Cd - dt);
                    if (m.Cd <= 0 && P.Moving && r.DistP(m.X, m.Y) < D.N("sees") * u) Fire(r, m, P.X, P.Y, null);
                    if (m.Al > 0)
                    {
                        m.Al -= dt; m.Alarm = 1; M.Ring(MarkTint.Amber, m.X, m.Y, (5 + (D.N("blink") - m.Al) * 28) * u);
                        if (m.Relay > 0 && (m.Relay -= dt) <= 0)
                            for (int j = 0; j < r.Extra.Count; j++) { var n = r.Extra[j]; if (n != m && n.Cd <= 0 && !n.Dead && Far(m, n) < D.N("pass") * u) Fire(r, n, m.Ox, m.Oy, m); }
                        if (r.In("doze") && Far(m, q) < D.N("pass") * u) { r.Go("come"); ox = m.Ox; oy = m.Oy; }
                    }
                }
                for (int i = 0; i < links.Count; i++)
                {
                    var l = links[i]; l.T -= dt;
                    if (l.T <= 0) { links.RemoveAt(i--); continue; }
                    links[i] = l; M.Seg(MarkTint.Amber, l.A.X, l.A.Y, l.B.X, l.B.Y);
                }
                if (r.In("doze")) { q.Sp = 0; q.Fade = 0.5; q.Alert = 0; r.State(r.Extra.Count > 0 ? "Hunter asleep · " + r.Extra.Count + " wisps" : "No eyes left"); }
                else if (r.In("come"))
                {
                    q.Fade = 1; q.Alert = 1; PatternRunner.Seek(q, ox, oy, D.N("comeSpeed") * u, D.N("comeTurn"), dt); M.Cross(MarkTint.Amber, ox, oy, 7 * u); r.State("Hunter called", "tell");
                    if (r.DistP(q.X, q.Y) < D.N("wake") * u) r.Go("chase"); else if (PatternRunner.Hypot(ox - q.X, oy - q.Y) < 12 * u) r.Go("look");
                }
                else if (r.In("look"))
                {
                    q.Sp = 0; q.Ang = PatternRunner.Wrap(q.Ang + D.N("spin") * dt); r.State("Searching", "tell");
                    if (P.Moving && r.DistP(q.X, q.Y) < D.N("wake") * u) r.Go("chase"); else if (r.T >= D.D("look")) r.Go("home");
                }
                else if (r.In("chase"))
                {
                    q.Alert = 1; r.Hunt(q, D.N("chaseSpeed") * u, D.N("chaseTurn"), dt); r.State("Hunted", "hurt");
                    if (r.DistP(q.X, q.Y) < P.R + D.N("hit") * u && r.Hurt()) r.Go("home"); else if (r.T >= D.D("chase")) r.Go("home");
                }
                else
                {
                    q.Alert = 0; PatternRunner.Seek(q, hx, hy, D.N("homeSpeed") * u, D.N("homeTurn"), dt); r.State("Hunter going back");
                    if (PatternRunner.Hypot(hx - q.X, hy - q.Y) < 10 * u) r.Go("doze");
                }
            }
        }

        // ---- 16 Thief: the Ring Scavenger lives off the player's catches. ----
        static PatternDef Thief()
        {
            var d = Def("thief", "Thief", "plated-scavenger", "Ring Scavenger", 34,
                T => "A Ring Scavenger tails you. The moment your jaw shuts on a catch it rushes in (red line) and takes it before you can swallow.",
                "Walk straight at it and it backs right off for a few seconds. Lunge in that window and the catch is yours.");
            d.Phases = new[] { Ph("tail", PhaseKind.Idle), Ph("rush", PhaseKind.Strike), Ph("flee", PhaseKind.Recover) };
            d.Reach = 12;
            d.With("behind", 70).With("tailFar", 90).With("tailFast", 120).With("tailSlow", 45).With("tailTurn", 3).With("shyRange", 95).With("shyDot", 0.75).With("shy", 3.2).With("shyAfterTheft", 1.6)
             .With("rushSpeed", 230).With("rushTurn", 7).With("fleeSpeed", 150).With("fleeTurn", 5).With("fleeFar", 150).With("food", 4).With("foodEvery", 2).With("foodSize", 26);
            d.Marks = new[] { "tail: a dashed ink ring 16 px round the thief; each drifter (food) in a dashed ink ring 9 px", "rush: a red line from the thief to the player" };
            d.Make = () => new ThiefRun();
            return d;
        }

        sealed class ThiefRun : PatternBehaviour
        {
            double food, shy; bool had, took;
            public override string First { get { return "tail"; } }
            public override void Setup(PatternRunner r, double x, double y, double ang) { food = 0; }
            public override void Tick(PatternRunner r, double dt)
            {
                var q = r.B; var D = r.Def; var P = r.P; var M = r.Marks; var pl = r.Session.Player; double u = r.U; const double TAU = PatternRunner.Tau;
                Guest held = pl.Held != null && !pl.Held.Dead ? pl.Held : null;
                double d = r.DistP(q.X, q.Y);
                string got = (pl.Stolen > 0 ? " · " + pl.Stolen + " stolen" : "") + (pl.Kept > 0 ? " · " + pl.Kept + " kept" : "");
                r.T += dt; food -= dt;
                for (int i = 0; i < r.Extra.Count; i++)
                {
                    var m = r.Extra[i];
                    if (m.Dead) { r.Extra.RemoveAt(i--); continue; }
                    if (m.Caught) continue;
                    m.W += dt * 0.25; PatternRunner.Seek(m, m.Hx + Math.Cos(m.W) * 30 * u, m.Hy + Math.Sin(m.W) * 30 * u, 16 * u, 2, dt); M.Ring(MarkTint.Ink, m.X, m.Y, 9 * u, true);
                }
                if (r.Extra.Count < (int)D.N("food") && food <= 0)
                {
                    food = D.N("foodEvery");
                    double x, y; r.Spot(20, 110, out x, out y);
                    var m = r.Enter("comb-drifter", x, y, r.Rand() * TAU, D.N("foodSize") * u, true);
                    if (m != null) { m.Hx = x; m.Hy = y; m.W = r.Rand() * 6; r.Extra.Add(m); }
                }
                // a catch it did not get to in time is yours
                if (had && held == null && !took) pl.Kept++;
                had = held != null; took = false;
                if (r.In("tail"))
                {
                    PatternRunner.Seek(q, P.X - P.Vx * D.N("behind") * u, P.Y - P.Vy * D.N("behind") * u, (d > D.N("tailFar") * u ? D.N("tailFast") : D.N("tailSlow")) * u, D.N("tailTurn"), dt);
                    q.Alert = 0; M.Ring(MarkTint.Ink, q.X, q.Y, 16 * u, true); r.State("Tailing you" + got);
                    // walk at it and it backs right off: that is your window
                    double tx = q.X - P.X, ty = q.Y - P.Y;
                    if (held != null) r.Go("rush");
                    else if (P.Moving && d < D.N("shyRange") * u && (P.Vx * tx + P.Vy * ty) / (d != 0 ? d : 1) > D.N("shyDot")) { r.Go("flee"); shy = D.N("shy"); }
                }
                else if (r.In("rush"))
                {
                    PatternRunner.Seek(q, P.X, P.Y, D.N("rushSpeed") * u, D.N("rushTurn"), dt); q.Alert = 1; M.Seg(MarkTint.Red, q.X, q.Y, P.X, P.Y); r.State("Thief", "hurt");
                    if (held == null) r.Go("tail");
                    else if (d < P.R + D.Reach * u)
                    {
                        pl.Held = null; held.Caught = false; r.Leave(held);
                        took = true; had = false; pl.Stolen++; pl.Safe = 0; r.Hurt();
                        r.Go("flee"); shy = D.N("shyAfterTheft");
                    }
                }
                else
                {
                    double a = Math.Atan2(q.Y - P.Y, q.X - P.X); bool far = d > D.N("fleeFar") * u;
                    if (!far) PatternRunner.Seek(q, q.X + Math.Cos(a) * 60 * u, q.Y + Math.Sin(a) * 60 * u, D.N("fleeSpeed") * u, D.N("fleeTurn"), dt); else q.Sp = 0;
                    q.Alert = 0; r.State((shy > 2 ? "Backed off" : "Running") + got, shy > 2 ? "tell" : "");
                    if (held != null && shy > 2 && r.T > 0.4) r.Go("rush"); else if (r.T >= shy) r.Go("tail");
                }
                r.KeepIn(q);
            }
        }
    }
}
