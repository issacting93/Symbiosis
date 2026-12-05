// Each ported pattern on its own: its phases last what its PatternDef says, a player who does nothing about it is hit, and a
// player who does what the page's counter text says is not. The players are scripted walkers (60 ticks a second, the web Maw's
// length and walking pace) on a DryStage with the fight's chance fixed at 0.5, so every run is the same run.
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Forge.Combat.Tests
{
    public class PatternLogicTests
    {
        // ---- helpers ----

        /// <summary>The first whole stay in a phase lasted `seconds` of the pattern's clock (to within a tick).</summary>
        static void Lasts(Bout b, string phase, double seconds, int nth = 0)
        {
            double bdt = Bout.Dt * b.S.Pace / b.S.G;
            int seen = 0;
            for (int i = 0; i + 1 < b.Phases.Count; i++)
            {
                if (b.Phases[i].Value != phase) continue;
                if (seen++ < nth) continue;
                int ticks = b.Phases[i + 1].Key - b.Phases[i].Key;
                Assert.AreEqual(seconds, ticks * bdt, bdt * 1.01, b.R.Def.Id + ": phase '" + phase + "' lasted " + ticks + " ticks");
                return;
            }
            Assert.Fail(b.R.Def.Id + ": never saw a whole '" + phase + "' (" + Describe(b) + ")");
        }

        static string Describe(Bout b)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var p in b.Phases) sb.Append(p.Key).Append(':').Append(p.Value).Append(' ');
            return sb.ToString();
        }

        /// <summary>The phases came in this order (from the first), each directly after the last.</summary>
        static void Order(Bout b, params string[] phases)
        {
            Assert.GreaterOrEqual(b.Phases.Count, phases.Length, b.R.Def.Id + ": phases seen (" + Describe(b) + ")");
            for (int i = 0; i < phases.Length; i++) Assert.AreEqual(phases[i], b.Phases[i].Value, b.R.Def.Id + ": phase " + i + " (" + Describe(b) + ")");
        }

        static void Away(Walker w, double fromX, double fromY, double dt, double k = 1.0)
        {
            double dx = w.X - fromX, dy = w.Y - fromY, d = Math.Sqrt(dx * dx + dy * dy);
            if (d < 1e-6) { dx = 1; dy = 0; d = 1; }
            w.Toward(w.X + dx / d * 1000.0, w.Y + dy / d * 1000.0, dt, k);
        }

        static void Sideways(Walker w, double ang, double dt, double side = 1.0)
        {
            w.Toward(w.X - Math.Sin(ang) * 1000.0 * side, w.Y + Math.Cos(ang) * 1000.0 * side, dt);
        }

        // ---- 01 Charge ----

        [Test]
        public void Charge_Timeline()
        {
            var b = new Bout("still").Start("charge"); var d = b.R.Def;
            b.Seconds(20);
            Order(b, "stalk", "lock", "charge", "rest", "stalk", "lock");
            Lasts(b, "lock", d.D("lock")); Lasts(b, "charge", d.D("charge")); Lasts(b, "rest", d.D("rest"));
        }

        [Test]
        public void Charge_LockTurnsThenStops_AmberThenRed()
        {
            var b = new Bout("eight").Start("charge");
            Assert.IsTrue(b.Until("lock"), "it locks");
            b.Step();
            Assert.AreEqual(1, b.S.Marks.CountOf(MarkTint.Amber, false), "one amber lane while it still turns");
            Assert.AreEqual(MarkShape.Lane.ToString(), b.S.Marks.Items[0].Shape.ToString(), "the mark is a lane");
            Assert.AreEqual(b.R.Def.Reach * b.S.U0, b.S.Marks.Items[0].B, 1e-9, "the lane is the reach long");
            double a0 = b.R.B.Ang;
            while (b.R.In("lock") && b.R.T < b.R.Def.N("track")) b.Step();
            double a1 = b.R.B.Ang;
            Assert.AreNotEqual(a0, a1, "it turned to follow the walker while tracking");
            b.Step(); b.Step();
            Assert.AreEqual(a1, b.R.B.Ang, 1e-12, "after 0.42 s it turns no more");
            Assert.AreEqual(1, b.S.Marks.CountOf(MarkTint.Red, false), "the lane is red once it has stopped turning");
            Assert.AreEqual("tell", b.S.Tone, "tone");
        }

        [Test]
        public void Charge_StandingStill_IsHit()
        {
            var b = new Bout("still").Start("charge").Seconds(20);
            Assert.GreaterOrEqual(b.HitTicks.Count, 2, "hits on a player who stands");
            Assert.AreEqual("charge", PhaseAt(b, b.HitTicks[0] - 1), "the hit lands in the charge");
        }

        [Test]
        public void Charge_SteppingOffTheLine_IsNotHit()
        {
            var b = new Bout("still").Start("charge");
            b.W.Own = (w, t, dt) =>
            {
                var r = b.R;
                // once it stops turning, step off the line; keep going while it charges
                if ((r.In("lock") && r.T >= r.Def.N("track")) || r.In("charge")) Sideways(w, r.B.Ang, dt);
                return true;
            };
            b.Seconds(40);
            Assert.GreaterOrEqual(b.Entered("charge"), 0, "it charged");
            Assert.AreEqual(0, b.HitTicks.Count, "hits on a player who steps off the line");
        }

        static string PhaseAt(Bout b, int tick)
        {
            string ph = null;
            foreach (var p in b.Phases) if (p.Key <= tick) ph = p.Value;
            return ph;
        }

        // ---- 05 Rage ----

        [Test]
        public void Rage_GainsSpeedUntilItFeeds()
        {
            var b = new Bout("eight", CombatSession.ClipPace).Start("rage"); var d = b.R.Def; double u = b.S.U0;
            b.Seconds(1.0);
            Assert.AreEqual((d.N("speed0") + d.N("gain") * b.R.T) * u, b.R.B.Sp, 1e-6, "speed after a second: 50 + 30 t");
            Assert.AreEqual((b.R.B.Sp / u - d.N("speed0")) / d.N("heatSpan"), b.R.Heat, 1e-9, "its heat is its speed");
            double sp1 = b.R.B.Sp;
            b.Seconds(1.0);
            if (b.R.In("hunt")) Assert.Greater(b.R.B.Sp, sp1, "faster a second later");
            // run it hot against a player it cannot catch (never there): the cap
            var c = new Bout("still", CombatSession.ClipPace).Start("rage");
            c.W.Own = (w, t, dt) => { w.X = c.R.B.X + Math.Cos(c.R.B.Ang) * 800; w.Y = c.R.B.Y + Math.Sin(c.R.B.Ang) * 800; return true; };
            c.Seconds(14);
            Assert.AreEqual(d.N("speedMax") * u, c.R.B.Sp, 1e-9, "capped at 360");
            Assert.AreEqual(1.0, c.R.Heat, 1e-12, "full heat");
        }

        [Test]
        public void Rage_ABiteCoolsIt()
        {
            var b = new Bout("still").Start("rage").Seconds(30);
            Assert.GreaterOrEqual(b.HitTicks.Count, 2, "hits on a player who stands");
            Order(b, "hunt", "fed", "hunt");
            Lasts(b, "fed", b.R.Def.D("fed"));
            Assert.AreEqual(b.HitTicks[0], b.Entered("fed"), "fed on the tick it bit");
        }

        [Test]
        public void Rage_OvershootsAPlayerWhoCutsInside()
        {
            // it turns no faster as it speeds up: sidestep across its nose when it is close and fast, and it goes by
            var still = new Bout("still").Start("rage").Seconds(60);
            var b = new Bout("still").Start("rage");
            b.W.Own = (w, t, dt) =>
            {
                var q = b.R.B; double u = b.S.U0, d = Math.Sqrt((q.X - w.X) * (q.X - w.X) + (q.Y - w.Y) * (q.Y - w.Y));
                double circle = q.Sp / b.R.Def.N("turn");   // the radius of the tightest circle it can turn at the speed it has
                if (!b.R.In("hunt")) return true;
                // slow, it turns tighter than you can dodge: keep away. Fast, step inside its circle, to the side you are already on
                if (circle < 45 * u) Away(w, q.X, q.Y, dt);
                else if (d < circle * 2.5) { double side = Math.Cos(q.Ang) * (w.Y - q.Y) - Math.Sin(q.Ang) * (w.X - q.X) > 0 ? 1 : -1; Sideways(w, q.Ang, dt, side); }
                return true;
            };
            b.Seconds(60);
            Assert.Less(b.HitTicks.Count, still.HitTicks.Count, "fewer hits cutting across it (" + b.HitTicks.Count + ") than standing (" + still.HitTicks.Count + ")");
        }

        // ---- 06 Shockwave Slam ----

        [Test]
        public void Slam_Timeline_AndTheRingsThreeGaps()
        {
            var b = new Bout("still").Start("slam"); var d = b.R.Def; double u = b.S.U0;
            b.Seconds(12);
            Order(b, "walk", "swell", "walk", "swell");
            Lasts(b, "walk", d.D("walk"), 1); Lasts(b, "swell", d.D("swell"));
            var c = new Bout("still").Start("slam");
            Assert.IsTrue(c.Until("swell"), "it swells"); c.Step();
            int arcs = 0, ticks = 0;
            for (int i = 0; i < c.S.Marks.Count; i++) { var m = c.S.Marks.Items[i]; if (m.Tint != MarkTint.Amber) continue; if (m.Shape == MarkShape.Arc) { arcs++; Assert.AreEqual(d.Reach * u, m.A, 1e-9, "a gap's arc is at the ring's reach"); Assert.AreEqual(2 * d.N("gap"), m.C - m.B, 1e-9, "a gap is 0.88 rad wide"); } else if (m.Shape == MarkShape.Seg) ticks++; }
            Assert.AreEqual(3, arcs, "three gaps ticked in amber while it swells");
            Assert.AreEqual(6, ticks, "each gap's two sides");
            Assert.IsTrue(c.Until("walk"), "it bursts"); c.Step();
            Assert.AreEqual(1, c.R.Behaviour.InFlight, "one ring in flight");
            Assert.AreEqual(6, c.S.Marks.CountOf(MarkTint.Red, false), "the ring: two red arcs between each pair of gaps");
        }

        // where the gap nearest the walker is, as seen from the puffer: the page's rot is chance x TAU = PI here
        static double NearestGap(Bout b, double from, out double off)
        {
            double best = 0; off = 1e9;
            for (int k = 0; k < 3; k++)
            {
                double a = Math.PI + k * PatternRunner.Tau / 3, d = Math.Abs(PatternRunner.Wrap(from - a));
                if (d < off) { off = d; best = a; }
            }
            return best;
        }

        [Test]
        public void Slam_BetweenTheGaps_IsHit()
        {
            var b = new Bout("still").Start("slam");
            double gx = 0, gy = 0; bool set = false;
            b.W.Own = (w, t, dt) =>
            {
                var q = b.R.B;
                if (b.R.In("swell") && !set)
                {
                    double off, a = NearestGap(b, Math.Atan2(w.Y - q.Y, w.X - q.X), out off) + Math.PI / 3, dist = 60 * b.S.U0;   // the middle of a stretch of ring
                    gx = q.X + Math.Cos(a) * dist; gy = q.Y + Math.Sin(a) * dist; set = true;
                }
                if (b.R.In("walk") && b.R.Behaviour.InFlight == 0) set = false;
                if (set) w.Toward(gx, gy, dt, 3);
                return true;
            };
            b.Seconds(25);
            Assert.GreaterOrEqual(b.HitTicks.Count, 3, "hits on a player who stands between the gaps");
        }

        [Test]
        public void Slam_StandingInAGap_IsNotHit()
        {
            var b = new Bout("still").Start("slam");
            double gx = 0, gy = 0; bool set = false;
            b.W.Own = (w, t, dt) =>
            {
                var q = b.R.B;
                if (b.R.In("swell") && !set)
                {
                    double off, a = NearestGap(b, Math.Atan2(w.Y - q.Y, w.X - q.X), out off), dist = Math.Max(50 * b.S.U0, Math.Sqrt((w.X - q.X) * (w.X - q.X) + (w.Y - q.Y) * (w.Y - q.Y)));
                    gx = q.X + Math.Cos(a) * dist; gy = q.Y + Math.Sin(a) * dist; set = true;
                }
                if (b.R.In("walk") && b.R.Behaviour.InFlight == 0) set = false;
                if (set) w.Toward(gx, gy, dt);
                return true;
            };
            b.Seconds(40);
            Assert.GreaterOrEqual(b.Entered("swell", 600), 0, "it kept slamming");
            Assert.AreEqual(0, b.HitTicks.Count, "hits on a player who stands in a gap");
        }

        // ---- 09 Orbit and Spit ----

        [Test]
        public void Spit_Timeline_AndKeepsItsRange()
        {
            var b = new Bout("still").Start("spit"); var d = b.R.Def; double u = b.S.U0;
            b.Seconds(20);
            Order(b, "circle", "aim", "circle", "aim");
            Lasts(b, "circle", d.D("circle")); Lasts(b, "aim", d.N("period") - d.D("circle"));
            double dist = b.R.DistP(b.R.B.X, b.R.B.Y);
            Assert.IsTrue(dist > d.N("near") * u * 0.8 && dist < d.N("far") * u * 1.3, "it holds between 88 and 125 px of a standing player: " + (dist / u).ToString("0"));
        }

        [Test]
        public void Spit_StandingStill_IsHit()
        {
            var b = new Bout("still").Start("spit").Seconds(20);
            Assert.GreaterOrEqual(b.HitTicks.Count, 4, "a glob every 1.6 s finds a player who stands");
        }

        [Test]
        public void Spit_ChangingDirectionAfterItSpits_IsNotHit()
        {
            var b = new Bout("still").Start("spit");
            b.W.Own = (w, t, dt) =>
            {
                // a glob is in the air (it was aimed where the player then was): step aside, across its line
                if (b.R.Behaviour.InFlight > 0) Sideways(w, Math.Atan2(w.Y - b.R.B.Y, w.X - b.R.B.X), dt);
                return true;
            };
            b.Seconds(40);
            Assert.AreEqual(0, b.HitTicks.Count, "hits on a player who steps aside once the glob is in the air");
        }

        // ---- 07 Pack Cut-Off ----

        [Test]
        public void Pack_FiveSwifts_OneDrivesFourCutOff()
        {
            var b = new Bout("eight").Start("pack"); var d = b.R.Def; double u = b.S.U0;
            Assert.AreEqual(5, b.R.Extra.Count, "five swifts"); Assert.AreEqual(5, b.S.Field.Count, "and nothing else in the field");
            Assert.IsTrue(ReferenceEquals(b.R.B, b.R.Extra[0]), "the pattern's creature is the first");
            b.Seconds(2);
            Assert.AreEqual(d.N("driver") * u, b.R.Extra[0].Sp, 1e-9, "the driver's speed");
            Assert.AreEqual(d.N("flank") * u, b.R.Extra[3].Sp, 1e-9, "a flanker's speed");
            int crosses = 0;
            for (int i = 0; i < b.S.Marks.Count; i++) if (b.S.Marks.Items[i].Tint == MarkTint.Amber && b.S.Marks.Items[i].Shape == MarkShape.Seg) crosses++;
            Assert.AreEqual(2, crosses, "one amber cross where they are going");
            double lx, ly; b.R.Lead(d.Reach, out lx, out ly);
            Assert.AreEqual(d.Reach * u, Math.Sqrt((lx - b.S.P.X) * (lx - b.S.P.X) + (ly - b.S.P.Y) * (ly - b.S.P.Y)), 1e-6, "the trap is set 90 px ahead of the walk");
        }

        [Test]
        public void Pack_AHitScattersThem()
        {
            var b = new Bout("still").Start("pack").Seconds(20);
            Assert.GreaterOrEqual(b.HitTicks.Count, 2, "hits on a player who stands");
            int hit = b.HitTicks[0], scat = b.Entered("scatter");
            Assert.AreEqual(hit + 1, scat, "scattered from the tick after the hit");
            Lasts(b, "scatter", b.R.Def.D("scatter"));
            foreach (int h in b.HitTicks) Assert.AreEqual("herd", PhaseAt(b, h - 1), "no hit while they are scattered");
        }

        [Test]
        public void Pack_TurningBackBeforeTheyArrive_EmptiesTheTrap()
        {
            // the walker keeps a straight line: the four set the trap ahead and it walks into it
            var straight = new Bout("line", CombatSession.FastPace).Start("pack").Seconds(60);
            // the same line, but it turns back whenever a flanker is nearly at the cross
            var b = new Bout("line", CombatSession.FastPace).Start("pack");
            double dir = 1;
            b.W.Own = (w, t, dt) =>
            {
                double lx, ly; b.R.Lead(b.R.Def.Reach, out lx, out ly);
                bool near = false;
                for (int i = 1; i < b.R.Extra.Count; i++) { var m = b.R.Extra[i]; if (Math.Sqrt((m.X - lx) * (m.X - lx) + (m.Y - ly) * (m.Y - ly)) < 45 * b.S.U0) near = true; }
                if (near && b.S.P.Moving) dir = -dir;
                if (w.X > w.C + 130 * w.U0) dir = -1; if (w.X < w.C - 130 * w.U0) dir = 1;
                w.Hx = dir; w.Hy = 0; w.X += dir * w.Speed * dt;
                return true;
            };
            b.Seconds(60);
            Assert.GreaterOrEqual(straight.HitTicks.Count, 3, "hits on the straight walker");
            Assert.Less(b.HitTicks.Count, straight.HitTicks.Count, "fewer hits turning back (" + b.HitTicks.Count + ") than walking on (" + straight.HitTicks.Count + ")");
        }

        // ---- 04 Teleport Strike ----

        [Test]
        public void Blink_Timeline_AndItLandsBehind()
        {
            var b = new Bout("still").Start("blink"); var d = b.R.Def; double u = b.S.U0;
            b.Seconds(12);
            Order(b, "stalk", "fade", "gone", "show", "bite", "stalk");
            Lasts(b, "fade", d.D("fade")); Lasts(b, "gone", d.D("gone")); Lasts(b, "show", d.D("show")); Lasts(b, "bite", d.D("bite"));
            Lasts(b, "stalk", d.D("stalk") - d.N("restart"), 1);   // it comes back into the stalk 0.18 s in
            var c = new Bout("still").Start("blink");
            Assert.IsTrue(c.Until("gone"), "it goes"); c.Step();
            Assert.IsTrue(c.R.B.Hidden, "hidden while gone");
            Assert.AreEqual(1, c.S.Marks.CountOf(MarkTint.Amber, false), "an amber ring where it lands");
            var ring = c.S.Marks.Items[0];
            Assert.AreEqual(c.S.P.X - c.S.P.Hx * d.N("behind") * u, ring.X, 1e-9, "60 px behind the player (x)");
            Assert.AreEqual(c.S.P.Y - c.S.P.Hy * d.N("behind") * u, ring.Y, 1e-9, "60 px behind the player (y)");
            Assert.IsTrue(c.Until("show"), "it shows"); c.Step();
            Assert.IsFalse(c.R.B.Hidden, "seen again");
            Assert.AreEqual(ring.X, c.R.B.X, 1e-9, "it is where the ring was");
            Assert.AreEqual(1, c.S.Marks.CountOf(MarkTint.Red, false), "the red lane of its bite");
        }

        [Test]
        public void Blink_StandingStill_IsHit()
        {
            var b = new Bout("still").Start("blink").Seconds(25);
            Assert.GreaterOrEqual(b.HitTicks.Count, 4, "a bite a cycle on a player who stands");
            foreach (int h in b.HitTicks) Assert.AreEqual("bite", PhaseAt(b, h - 1), "the hit lands in the bite");
        }

        [Test]
        public void Blink_SidesteppingBeforeTheBite_IsNotHit()
        {
            var b = new Bout("still").Start("blink");
            b.W.Own = (w, t, dt) =>
            {
                if (b.R.In("show") || b.R.In("bite")) Sideways(w, b.R.B.Ang, dt);
                return true;
            };
            b.Seconds(40);
            Assert.GreaterOrEqual(b.Entered("bite", 1200), 0, "it kept biting");
            Assert.AreEqual(0, b.HitTicks.Count, "hits on a player who sidesteps when it shows");
        }

        // ---- 02 Spin Sweep ----

        [Test]
        public void Sweep_Timeline()
        {
            var b = new Bout("still").Start("sweep"); var d = b.R.Def;
            b.Seconds(20);
            Order(b, "roll", "wind", "sweep", "spent", "roll");
            Lasts(b, "wind", d.D("wind")); Lasts(b, "sweep", d.D("sweep")); Lasts(b, "spent", d.D("spent"));
        }

        [Test]
        public void Sweep_SteppingInIsSafe_StayingIsNot()
        {
            var b = new Bout("still").Start("sweep"); var d = b.R.Def; double u = b.S.U0;
            // rolling: the ring is a trigger, drawn in ink, and nothing in it is red
            while (b.R.In("roll")) { Assert.AreEqual(0, b.S.Marks.CountOf(MarkTint.Red, false) + b.S.Marks.CountOf(MarkTint.Red, true), "nothing red while it rolls"); b.Step(); }
            int stepped = b.Tick;
            Assert.LessOrEqual(b.R.DistP(b.R.B.X, b.R.B.Y), d.Reach * u + b.S.P.R * 0.5 + 1, "the wind-up starts when the player is inside the ring");
            Assert.AreEqual(0, b.HitTicks.Count, "stepping in does not hurt");
            for (b.Step(); b.R.In("wind"); b.Step()) { Assert.AreEqual(0, b.S.Marks.CountOf(MarkTint.Red, false), "the wind-up is all amber"); Assert.Greater(b.S.Marks.CountOf(MarkTint.Amber, true), 0, "and the ring fills"); }
            Assert.AreEqual(0, b.HitTicks.Count, "nor does the wind-up");
            b.Seconds(4);
            Assert.GreaterOrEqual(b.HitTicks.Count, 1, "the sweep finds a player who stays");
            double wind = (b.HitTicks[0] - stepped) * Bout.Dt * b.S.Pace;
            Assert.GreaterOrEqual(wind, d.D("wind") - 0.01, "the first hit comes no sooner than the wind-up after stepping in");
            Assert.AreEqual("sweep", PhaseAt(b, b.HitTicks[0] - 1), "and in the sweep");
        }

        [Test]
        public void Sweep_LeavingTheRingDuringTheWindUp_IsNotHit()
        {
            var b = new Bout("still").Start("sweep");
            b.W.Own = (w, t, dt) =>
            {
                if (b.R.In("wind") || b.R.In("sweep")) Away(w, b.R.B.X, b.R.B.Y, dt);
                return true;
            };
            b.Seconds(60);
            Assert.GreaterOrEqual(b.Entered("sweep", 1500), 0, "it kept sweeping");
            Assert.AreEqual(0, b.HitTicks.Count, "hits on a player who leaves the ring during the wind-up");
        }

        // ---- 03 Summon Adds ----

        [Test]
        public void Adds_BudsALeechEveryTwoSeconds_UpToFive_EachForEight()
        {
            // a player far out of the leeches' reach: they live out their eight seconds
            var b = new Bout("still", CombatSession.ClipPace).Start("adds"); var d = b.R.Def;
            b.W.Own = (w, t, dt) => { w.X = b.R.B.X + 1e6; w.Y = b.R.B.Y; return true; };
            b.Seconds(1.9); Assert.AreEqual(0, b.R.Extra.Count, "none before two seconds");
            b.Seconds(0.2); Assert.AreEqual(1, b.R.Extra.Count, "one at two");
            Assert.IsTrue(b.R.Extra[0].Add, "the leech is food");
            Assert.AreEqual(d.N("addSize") * b.S.U0, b.R.Extra[0].BodyLen, 1e-9, "16 px long");
            b.Seconds(6.0); Assert.AreEqual(4, b.R.Extra.Count, "four at eight");
            b.Seconds(4.0); Assert.AreEqual(4, b.R.Extra.Count, "the first have lived their eight seconds: four at a time when nothing eats them");
            Lasts(b, "drift", d.D("drift")); Lasts(b, "bud", d.D("bud"));
            // five is the most: leeches that cannot die (their clocks held)
            var c = new Bout("still", CombatSession.ClipPace).Start("adds");
            c.W.Own = (w, t, dt) => { w.X = c.R.B.X + 1e6; w.Y = c.R.B.Y; foreach (var m in c.R.Extra) m.Life = 8; return true; };
            c.Seconds(20);
            Assert.AreEqual((int)d.N("most"), c.R.Extra.Count, "never more than five");
        }

        [Test]
        public void Adds_StandingStill_IsHit()
        {
            var b = new Bout("still").Start("adds").Seconds(30);
            Assert.GreaterOrEqual(b.HitTicks.Count, 3, "the leeches reach a player who stands");
            Assert.AreEqual(0, b.S.Player.Eaten, "nothing eaten");
        }

        [Test]
        public void Adds_EatingThem_IsTheCounter()
        {
            var still = new Bout("still").Start("adds").Seconds(60);
            var b = new Bout("still").Start("adds");
            b.W.Own = (w, t, dt) =>
            {
                var pl = b.S.Player; Guest near = null; double best = 1e18;
                foreach (var m in b.R.Extra) { if (m.Dead || m.Caught) continue; double dd = Math.Sqrt((m.X - w.X) * (m.X - w.X) + (m.Y - w.Y) * (m.Y - w.Y)); if (dd < best) { best = dd; near = m; } }
                // coil when one is coming; let go when it is inside the strike's reach
                if (pl.State == LungeState.Walk) b.Lunge = near != null && best < 700 && pl.CoolT <= 0;
                else if (pl.State == LungeState.Coil) b.Lunge = !(near != null && best < pl.Reach * 0.85 && pl.Charge > 0.3);
                else b.Lunge = false;
                return true;
            };
            b.Seconds(60);
            Assert.GreaterOrEqual(b.S.Player.Eaten, 4, "leeches eaten");
            Assert.Less(b.HitTicks.Count, still.HitTicks.Count, "fewer hits eating them (" + b.HitTicks.Count + ") than standing (" + still.HitTicks.Count + ")");
        }

        // ---- 12 Playing Dead ----

        [Test]
        public void Dead_LiesStillAndBreathes_UntilSomethingComesClose()
        {
            var b = new Bout("still").Start("dead"); var d = b.R.Def;
            double x = b.R.B.X, y = b.R.B.Y;
            Assert.IsTrue(b.R.B.Stiff, "laid out stiff");
            double lo = 9, hi = -9;
            for (int i = 0; i < 600; i++) { b.Step(); lo = Math.Min(lo, b.R.B.PuffWas); hi = Math.Max(hi, b.R.B.PuffWas); }
            Assert.IsTrue(b.R.In("dead"), "still a carcass with the player 80 px off");
            Assert.AreEqual(x, b.R.B.X, 0, "it has not moved"); Assert.AreEqual(y, b.R.B.Y, 0, "it has not moved");
            Assert.AreEqual(0, b.S.Marks.Count, "and draws nothing");
            Assert.IsTrue(lo < 0.05 && hi > 0.2, "but it breathes: swells and sinks (" + lo.ToString("0.00") + " .. " + hi.ToString("0.00") + ")");
            Assert.AreEqual(0.42, b.R.B.FadeWas, 1e-12, "dim");
        }

        [Test]
        public void Dead_ComingCloseAndStaying_IsHit_AfterTheSnap()
        {
            var b = new Bout("still").Start("dead"); var d = b.R.Def; double u = b.S.U0;
            b.W.Own = (w, t, dt) => { if (b.R.In("dead") && b.R.DistP(b.R.B.X, b.R.B.Y) > 30 * u) w.Toward(b.R.B.X, b.R.B.Y, dt); return true; };
            Assert.IsTrue(b.Until("snap"), "it wakes when the player comes within 40 px");
            int woke = b.Tick;
            Assert.AreEqual(0, b.HitTicks.Count, "coming close does not hurt at once");
            b.Step();
            Assert.AreEqual(1, b.S.Marks.CountOf(MarkTint.Amber, false), "the amber ring"); Assert.AreEqual(1, b.S.Marks.CountOf(MarkTint.Amber, true), "hatched");
            Assert.AreEqual(d.Reach * u, b.S.Marks.Items[0].A, 1e-9, "48 px");
            b.Seconds(2);
            Assert.AreEqual(1, b.HitTicks.Count, "the snap hits a player who stays");
            Assert.AreEqual(d.D("snap"), (b.HitTicks[0] - woke + 1) * Bout.Dt * b.S.Pace, Bout.Dt * 1.01, "0.35 s after it woke");
            Lasts(b, "snap", d.D("snap"));
        }

        [Test]
        public void Dead_BackingOutOfTheRing_IsNotHit()
        {
            var b = new Bout("still").Start("dead"); double u = b.S.U0;
            b.W.Own = (w, t, dt) =>
            {
                if (b.R.In("snap")) Away(w, b.R.B.X, b.R.B.Y, dt);
                else if (b.R.In("dead") && b.R.DistP(b.R.B.X, b.R.B.Y) > 39 * u) w.Toward(b.R.B.X, b.R.B.Y, dt);
                return true;
            };
            b.Seconds(60);
            Assert.GreaterOrEqual(b.Entered("snap", b.Entered("off")), 0, "it snapped more than once");
            Assert.AreEqual(0, b.HitTicks.Count, "hits on a player who backs out when it wakes");
        }

        // ---- 13 Gaze ----

        [Test]
        public void Gaze_Timeline_AndItsWarning()
        {
            var b = new Bout("still").Start("gaze"); var d = b.R.Def;
            Assert.AreEqual(b.S.Centre, b.R.B.X, 0, "it sits in the middle");
            b.Seconds(25);
            Order(b, "shut", "open", "shut", "open");
            Lasts(b, "shut", d.D("shut"), 1); Lasts(b, "open", d.D("open"));
            var c = new Bout("still").Start("gaze");
            c.Step();
            Assert.AreEqual(1, c.S.Marks.CountOf(MarkTint.Ink, false), "shut: its ring in ink"); Assert.IsFalse(c.S.AutoStill, "the autopilot may walk");
            while (c.R.T <= d.N("warn")) c.Step();
            Assert.AreEqual(1, c.S.Marks.CountOf(MarkTint.Amber, false), "about to open: the ring in amber"); Assert.IsTrue(c.S.Marks.Items[0].Dash, "dashed"); Assert.IsTrue(c.S.AutoStill, "the autopilot is asked to stand");
            Assert.IsTrue(c.Until("open"), "it opens"); c.Step();
            Assert.AreEqual(1, c.S.Marks.CountOf(MarkTint.Red, false), "open: the ring in red");
        }

        [Test]
        public void Gaze_MovingWhileItIsOpen_IsStruck()
        {
            var b = new Bout("eight").Start("gaze").Seconds(30);
            Assert.GreaterOrEqual(b.HitTicks.Count, 4, "a walker who never stops is struck");
            foreach (int h in b.HitTicks) Assert.AreEqual("open", PhaseAt(b, h - 1), "only while the eye is open");
        }

        [Test]
        public void Gaze_HoldingStillWhileItIsOpen_IsNotStruck_AndStillCrosses()
        {
            // the page's Auto: walk the figure of eight, stand whenever the pattern asks
            var b = new Bout("still").Start("gaze"); double walked = 0;
            b.W.Own = (w, t, dt) =>
            {
                double mx, my; b.S.Auto.Move(b.S.P, b.S.Centre, b.S.U0, dt, b.S.AutoStill, out mx, out my);
                if (mx != 0 || my != 0) { w.Hx = mx; w.Hy = my; w.X += mx * w.Speed * dt; w.Y += my * w.Speed * dt; walked += w.Speed * dt; }
                return true;
            };
            b.Seconds(60);
            Assert.AreEqual(0, b.HitTicks.Count, "hits on a walker who stops for the eye");
            Assert.Greater(walked, 2000, "and it still got round (walked " + walked.ToString("0") + ")");
        }

        // ---- 14 False Prey ----

        [Test]
        public void Bait_TheWispIsHeldAtItsMouth_AndTheAnglerIsCloaked()
        {
            var b = new Bout("still").Start("bait"); var d = b.R.Def; double u = b.S.U0;
            b.Seconds(3);
            Assert.IsTrue(b.R.In("wait"), "it waits");
            Assert.AreEqual(1, b.R.Extra.Count, "one wisp"); var w = b.R.Extra[0]; var q = b.R.B;
            Assert.IsTrue(w.Add, "the wisp is real food");
            double mx = q.X + Math.Cos(q.Ang) * d.N("hold") * u, my = q.Y + Math.Sin(q.Ang) * d.N("hold") * u;
            Assert.LessOrEqual(Math.Sqrt((w.X - mx) * (w.X - mx) + (w.Y - my) * (w.Y - my)), 5 * u * 1.5, "50 px in front of its mouth, bobbing 5 px");
            Assert.AreEqual(0.2, q.FadeWas, 1e-12, "the angler is nearly unseen");
            Assert.AreEqual(0, b.S.Marks.CountOf(MarkTint.Red, false), "nothing red");
            Assert.Greater(b.S.Marks.CountOf(MarkTint.Amber, false), 8, "the wisp's halo and rays");
        }

        [Test]
        public void Bait_TouchingTheWispAndStaying_IsHit_AfterTheSnap()
        {
            var b = new Bout("still").Start("bait"); var d = b.R.Def; double u = b.S.U0;
            b.W.Own = (w, t, dt) => { if (t > 2.0 && b.R.In("wait") && b.R.Extra.Count > 0) w.Toward(b.R.Extra[0].X, b.R.Extra[0].Y, dt); return true; };   // (the first 1.2 s of a fight nothing can hurt)
            Assert.IsTrue(b.Until("snap"), "touching the wisp springs it");
            int sprung = b.Tick;
            Assert.AreEqual(0, b.HitTicks.Count, "touching it does not hurt at once");
            b.Seconds(2);
            Assert.AreEqual(1, b.HitTicks.Count, "the snap hits a player who stays");
            Assert.AreEqual(d.D("snap"), (b.HitTicks[0] - sprung + 1) * Bout.Dt * b.S.Pace, Bout.Dt * 1.01, "0.3 s after it was sprung");
        }

        [Test]
        public void Bait_TakingTheWispAtFullStretchFromOutsideTheRing_IsNotHit()
        {
            var b = new Bout("still").Start("bait"); var d = b.R.Def; double u = b.S.U0;
            double snap = d.Reach * u + b.S.P.R * 0.4;
            b.W.Own = (w, t, dt) =>
            {
                var pl = b.S.Player;
                if (b.R.In("wait") && b.R.Extra.Count > 0 && pl.State == LungeState.Walk && pl.Eaten == 0)
                {
                    // stand on the far side of the wisp from the angler, just outside the snap ring
                    var q = b.R.B; double tx = q.X + Math.Cos(q.Ang) * (snap + 12), ty = q.Y + Math.Sin(q.Ang) * (snap + 12);
                    if (w.Toward(tx, ty, dt)) b.Lunge = pl.CoolT <= 0;
                }
                else if (pl.State == LungeState.Coil) b.Lunge = pl.Charge < 1.0;   // the full neck
                else b.Lunge = false;
                return true;
            };
            b.Seconds(20);
            Assert.AreEqual(1, b.S.Player.Eaten, "the wisp was eaten");
            Assert.GreaterOrEqual(b.Entered("snap"), 0, "and the angler snapped at it");
            Assert.AreEqual(0, b.HitTicks.Count, "hits on a player who takes it from outside the ring");
        }

        // ---- 15 Alarm Chain ----

        [Test]
        public void Alarm_EightWispsAndASleepingHunter()
        {
            var b = new Bout("still").Start("alarm"); var d = b.R.Def; double u = b.S.U0;
            Assert.AreEqual(8, b.R.Extra.Count, "eight wisps");
            foreach (var w in b.R.Extra) { Assert.IsTrue(w.Add, "food"); Assert.AreEqual(d.N("ring") * u, Math.Sqrt((w.Hx - b.S.Centre) * (w.Hx - b.S.Centre) + (w.Hy - b.S.Centre) * (w.Hy - b.S.Centre)), 1e-6, "on a ring 85 px out"); }
            b.Seconds(20);
            Assert.IsTrue(b.R.In("doze"), "nothing wakes it while the player stands");
            Assert.AreEqual(0, b.HitTicks.Count, "no hits");
            Assert.AreEqual(0.5, b.R.B.FadeWas, 1e-12, "the hunter is dim while it sleeps");
        }

        [Test]
        public void Alarm_WalkingPastAWisp_CallsTheHunter()
        {
            var b = new Bout("eight").Start("alarm"); var d = b.R.Def;
            b.Seconds(30);
            Order(b, "doze", "come");
            Assert.GreaterOrEqual(b.Entered("chase"), 0, "it found the walker");
            Assert.GreaterOrEqual(b.HitTicks.Count, 1, "and bit it");
            Assert.AreEqual("chase", PhaseAt(b, b.HitTicks[0] - 1), "in the chase");
        }

        [Test]
        public void Alarm_TheBlinkPassesWispToWisp()
        {
            var b = new Bout("eight").Start("alarm"); var d = b.R.Def;
            int lit = 0, links = 0, first = -1;
            for (int n = 0; n < 400 && links == 0; n++)
            {
                b.Step(); lit = 0;
                foreach (var w in b.R.Extra) if (w.Al > 0) lit++;
                if (lit > 0 && first < 0) first = b.Tick;
                for (int i = 0; i < b.S.Marks.Count; i++)
                {
                    var m = b.S.Marks.Items[i]; bool from = false, to = false;
                    if (m.Shape != MarkShape.Seg || m.Tint != MarkTint.Amber) continue;
                    foreach (var w in b.R.Extra) { if (Math.Abs(w.X - m.X) + Math.Abs(w.Y - m.Y) < 1e-6) from = true; if (Math.Abs(w.X - m.A) + Math.Abs(w.Y - m.B) < 1e-6) to = true; }
                    if (from && to) links++;
                }
            }
            Assert.GreaterOrEqual(first, 0, "a wisp saw the walker");
            Assert.Greater(links, 0, "and passed the blink on (an amber line wisp to wisp)");
            Assert.AreEqual(d.N("relay"), (b.Tick - first) * Bout.Dt * b.S.Pace, Bout.Dt * 1.01, "0.35 s after the first blinked");
            Assert.GreaterOrEqual(lit, 2, "two wisps lit");
        }

        [Test]
        public void Alarm_CreepingPast_IsNotSeen()
        {
            // under the page's "moving" (40 tank units a second) a wisp does not see you: a fifth of the walking pace
            var b = new Bout("still").Start("alarm");
            var target = b.R.Extra[0];
            b.W.Own = (w, t, dt) => { w.Toward(target.Hx, target.Hy, dt, 0.2); return true; };
            b.Seconds(40);
            Assert.Less(b.R.DistP(target.X, target.Y), 30 * b.S.U0, "the walker reached the wisp");
            Assert.IsTrue(b.R.In("doze"), "the hunter sleeps on");
            Assert.AreEqual(1, b.Phases.Count, "and never woke");
            Assert.AreEqual(0, b.HitTicks.Count, "no hits");
        }

        [Test]
        public void Alarm_EatingTheWisps_LeavesItNoEyes()
        {
            var b = new Bout("still").Start("alarm");
            foreach (var w in new List<Guest>(b.R.Extra)) b.Stage.Leave(w);
            b.Seconds(1);
            Assert.AreEqual(0, b.R.Extra.Count, "no wisps");
            b.W.Own = null;
            var c = b; var walker = new Walker("eight", Bout.WebC, Bout.WebLen / 50.0);
            c.W.Own = (w, t, dt) => { walker.Step(dt); w.X = walker.X; w.Y = walker.Y; w.Hx = walker.Hx; w.Hy = walker.Hy; return true; };
            c.Seconds(30);
            Assert.IsTrue(c.R.In("doze"), "with no eyes the hunter never wakes");
            Assert.AreEqual("No eyes left", c.R.Say, "and the readout says so");
        }

        // ---- 16 Thief ----

        static Guest Nearest(Bout b, Walker w)
        {
            Guest near = null; double best = 1e18;
            foreach (var m in b.R.Extra) { if (m.Dead || m.Caught) continue; double dd = Math.Sqrt((m.X - w.X) * (m.X - w.X) + (m.Y - w.Y) * (m.Y - w.Y)); if (dd < best) { best = dd; near = m; } }
            return near;
        }

        // stand a lunge away from the nearest drifter; coil and strike when `go` says so
        static void TakeADrifter(Bout b, Walker w, double dt, bool go)
        {
            var pl = b.S.Player; var m = Nearest(b, w);
            if (pl.State == LungeState.Coil) { b.Lunge = pl.Charge < 1.0; return; }
            b.Lunge = false;
            if (pl.State != LungeState.Walk || m == null) return;
            double dd = Math.Sqrt((m.X - w.X) * (m.X - w.X) + (m.Y - w.Y) * (m.Y - w.Y)), want = 150;
            if (dd > want + 20) w.Toward(m.X, m.Y, dt);
            else if (go && pl.CoolT <= 0) b.Lunge = true;
        }

        [Test]
        public void Thief_SetsDownFood_AndTails()
        {
            var b = new Bout("still").Start("thief"); var d = b.R.Def;
            b.Seconds(25);
            Assert.AreEqual((int)d.N("food"), b.R.Extra.Count, "four drifters, one every two seconds");
            foreach (var m in b.R.Extra) Assert.IsTrue(m.Add, "food");
            Assert.IsTrue(b.R.In("tail"), "it tails a player who stands");
            Assert.AreEqual(0, b.HitTicks.Count, "and never hurts on its own");
        }

        [Test]
        public void Thief_ACatchWithItAtYourBack_IsStolen()
        {
            var b = new Bout("still").Start("thief");
            b.W.Own = (w, t, dt) =>
            {
                // lunge whenever the jaw is ready and the thief is tailing close
                TakeADrifter(b, w, dt, b.R.In("tail") && b.R.DistP(b.R.B.X, b.R.B.Y) < 100 * b.S.U0);
                return true;
            };
            b.Seconds(60);
            Assert.GreaterOrEqual(b.S.Player.Stolen, 1, "catches stolen");
            Assert.AreEqual(b.S.Player.Stolen, b.HitTicks.Count, "each theft is a hit");
            Assert.GreaterOrEqual(b.Entered("rush"), 0, "it rushed in");
            Assert.AreEqual(0, b.S.Player.Eaten, "nothing swallowed");
        }

        [Test]
        public void Thief_WalkingAtItFirst_KeepsTheCatch()
        {
            var b = new Bout("still").Start("thief"); double u = b.S.U0;
            b.W.Own = (w, t, dt) =>
            {
                var q = b.R.B; var pl = b.S.Player; double far = b.R.DistP(q.X, q.Y);
                if (pl.State != LungeState.Walk) { TakeADrifter(b, w, dt, false); return true; }
                // it tails: walk straight at it until it backs off; then, while it keeps its distance, take a drifter
                if (b.R.In("tail") && b.R.Extra.Count > 0) { b.Lunge = false; w.Toward(q.X, q.Y, dt); }
                else TakeADrifter(b, w, dt, b.R.In("flee") && far > 140 * u);
                return true;
            };
            b.Seconds(90);
            Assert.GreaterOrEqual(b.S.Player.Kept, 1, "catches kept");
            Assert.GreaterOrEqual(b.S.Player.Eaten, 1, "and swallowed");
            Assert.AreEqual(0, b.S.Player.Stolen, "none stolen");
            Assert.AreEqual(0, b.HitTicks.Count, "no hits");
        }

        // ---- the four laid out in depth: what the stage shows of a guest ----

        const int K = Guest.K;
        static double Depth(Guest q, int i) { return q.Pts[i * 3 + 2]; }
        /// <summary>The longest and shortest link of a body laid out point by point, in tank units (depth and all).</summary>
        static void Links(Bout b, Guest q, out double shortest, out double longest)
        {
            double td = b.Stage.TankDepth; shortest = 1e9; longest = 0;
            for (int i = 1; i < K; i++)
            {
                double dx = q.Pts[i * 3] - q.Pts[i * 3 - 3], dy = q.Pts[i * 3 + 1] - q.Pts[i * 3 - 2], dz = (q.Pts[i * 3 + 2] - q.Pts[i * 3 - 1]) * td, d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                shortest = Math.Min(shortest, d); longest = Math.Max(longest, d);
            }
        }
        static int Raised(MarkList m) { int n = 0; for (int i = 0; i < m.Count; i++) if (m.Items[i].H > 0 || (m.Items[i].Shape == MarkShape.Seg3 && (m.Items[i].C > 0 || m.Items[i].D > 0))) n++; return n; }

        // ---- 08 Under the Floor ----

        [Test]
        public void Under_Timeline()
        {
            var b = new Bout("still").Start("under"); var d = b.R.Def;
            b.Seconds(40);
            Order(b, "under", "rise", "breach", "up", "dive", "under", "rise");
            Lasts(b, "under", d.D("under")); Lasts(b, "rise", d.D("rise")); Lasts(b, "breach", d.D("breach")); Lasts(b, "up", d.D("up")); Lasts(b, "dive", d.D("dive"));
        }

        [Test]
        public void Under_OnlyItsRippleShows_ThenTheGroundSwellsCracksAndItLeapsOutOfTheFloor()
        {
            var b = new Bout("eight").Start("under"); var q = b.R.B; var d = b.R.Def; var M = b.S.Marks; double u = b.S.U0;
            b.Seconds(2);
            Assert.IsTrue(q.Hidden, "under the floor it is not drawn"); Assert.IsNull(q.Pts, "and its body is laid flat");
            Assert.AreEqual("tell", b.S.Tone, "the furrow is a tell");
            Assert.AreEqual(2, M.CountOf(MarkShape.Arc), "two arcs at its nose");
            Assert.GreaterOrEqual(M.CountOf(MarkShape.Seg), 2 * 8, "a furrow of chevrons behind it"); Assert.LessOrEqual(M.CountOf(MarkShape.Seg), 2 * (int)d.N("furrowMost"), "of at most fourteen");
            Assert.AreEqual(0, Raised(M), "nothing stands off the floor yet");
            // the ground swells: a ring where it will come up, a dome over it that grows
            Assert.IsTrue(b.Until("rise"), "it rises"); b.Step(); b.Step();
            Assert.IsTrue(q.Hidden, "still unseen");
            Assert.AreEqual(24, M.CountOf(MarkShape.Seg3), "the dome's six ribs of four");
            int lifted = 0; double top = 0; for (int i = 0; i < M.Count; i++) if (M.Items[i].Shape == MarkShape.Arc && M.Items[i].H > 0) { lifted++; top = Math.Max(top, M.Items[i].H); }
            Assert.AreEqual(3, lifted, "and three of its four rings raised off the floor");
            double k = b.R.T / d.D("rise");
            Assert.AreEqual(13 * u * k * k * Math.Sin(3 / 4.0 * Math.PI / 2), top, 1e-9, "the dome is 13 px high when full, growing as the square");
            Assert.AreEqual(0, M.CountOf(MarkTint.Red, false), "amber while it closes in");
            while (b.R.In("rise") && b.R.T / d.D("rise") < 0.8) b.Step();
            b.Step();
            Assert.AreEqual("hurt", b.S.Tone, "then it erupts");
            Assert.AreEqual(1, M.CountOf(MarkTint.Red, true), "the ring fills in red");
            int cracks = 0; for (int i = 0; i < M.Count; i++) if (M.Items[i].Shape == MarkShape.Seg && M.Items[i].Tint == MarkTint.Red) cracks++;
            Assert.AreEqual(7 * 4, cracks, "seven cracks of four pieces");
            // it leaps: head first out of the hole, the rest still under the floor
            Assert.IsTrue(b.Until("breach"), "it breaches"); b.Step();
            Assert.IsFalse(q.Hidden, "now it is seen"); Assert.IsNotNull(q.Pts, "its body laid out point by point");
            Assert.AreEqual((float)d.N("below"), q.Pts[(K - 1) * 3 + 2], 0, "the tail is still below the floor (0.985)");
            Assert.Less(Depth(q, 0), d.N("below"), "the head is coming out");
            double highest = 1; int hx0 = (int)q.Pts[(K - 1) * 3], hy0 = (int)q.Pts[(K - 1) * 3 + 1];
            while (b.R.In("breach")) { for (int i = 0; i < K; i++) highest = Math.Min(highest, Depth(q, i)); Assert.AreEqual(12, M.CountOf(MarkShape.Seg3), "spray off the hole"); b.Step(); }
            Assert.Less(highest, PatternRunner.ZB - 0.25, "it arcs well above the floor the fight is on (depth " + highest.ToString("0.00") + ")");
            Assert.IsNull(q.Pts, "out of the ground it walks the floor again");
            // the hole it came out of closes over: two ink rings, shrinking
            // (it waits 1.2 s of the pattern's clock from the breach before it begins to close: a quarter of a second after the leap is over)
            b.Seconds(1);
            double r0 = 0; for (int i = 0; i < M.Count; i++) if (M.Items[i].Shape == MarkShape.Arc && M.Items[i].Tint == MarkTint.Ink && !M.Items[i].Dash) r0 = Math.Max(r0, M.Items[i].A);
            Assert.Greater(r0, 0, "the hole is ringed in ink"); Assert.LessOrEqual(r0, 7 * u, "at most 7 px across");
            b.Seconds(1);
            double r1 = 0; for (int i = 0; i < M.Count; i++) if (M.Items[i].Shape == MarkShape.Arc && M.Items[i].Tint == MarkTint.Ink && !M.Items[i].Dash) r1 = Math.Max(r1, M.Items[i].A);
            Assert.Less(r1, r0, "and closes");
            // back down through one hole: a small dome sinks where it goes in
            Assert.IsTrue(b.Until("dive"), "it dives"); b.Step(); b.Step();
            Assert.IsNotNull(q.Pts, "laid out in depth again"); Assert.AreEqual((float)d.N("below"), q.Pts[2], 0, "the head goes in first");
            Assert.AreEqual(24, M.CountOf(MarkShape.Seg3) - (b.R.T / d.D("dive") > 0.05 ? 8 : 0), "the dome over the hole");
            Assert.IsTrue(b.Until("under"), "and it is gone"); b.Step();
            Assert.IsTrue(q.Hidden, "under the floor again");
        }

        [Test]
        public void Under_StandingStill_IsHit()
        {
            var b = new Bout("still").Start("under").Seconds(40);
            Assert.GreaterOrEqual(b.HitTicks.Count, 2, "an eruption a cycle under a player who stands");
            foreach (int h in b.HitTicks) { string ph = PhaseAt(b, h); Assert.IsTrue(ph == "breach", "the hit lands as it breaches (" + ph + ")"); }
        }

        [Test]
        public void Under_TurningBackAndStayingOffItsLine_IsNotHit()
        {
            // "The furrow shows where it is and the cracks where it comes up. Stop or turn back, and stay off the line it leaps along."
            var b = new Bout("line").Start("under"); double side = 1;
            b.W.Own = (w, t, dt) =>
            {
                var r = b.R; var q = r.B;
                if (r.In("under")) { if (w.X > w.C + 100 * w.U0) side = -1; if (w.X < w.C - 100 * w.U0) side = 1; w.Toward(w.X + side * 1000, w.Y, dt); }   // walking a line
                else if (r.In("rise")) Away(w, q.X, q.Y, dt);                                                          // the ground swells: away from it
                else if (r.In("breach")) Sideways(w, Math.Atan2(w.Y - q.Y, w.X - q.X), dt);                            // it leaps at you: off its line
                else Away(w, q.X, q.Y, dt, 0.6);
                if (Math.Sqrt((w.X - w.C) * (w.X - w.C) + (w.Y - w.C) * (w.Y - w.C)) > 140 * w.U0) w.Toward(w.C, w.C, dt * 2);
                return true;
            };
            b.Seconds(60);
            Assert.GreaterOrEqual(b.Entered("breach", 1500), 0, "it kept breaching");
            Assert.AreEqual(0, b.HitTicks.Count, "hits on a player who turns back from the swelling and steps off the leap");
        }

        // ---- 10 False Plant ----

        [Test]
        public void Plant_Timeline()
        {
            var b = new Bout("still").Start("plant"); var d = b.R.Def;
            b.Seconds(25);
            Order(b, "still", "tell", "fall", "down", "go", "rise", "still");
            Lasts(b, "tell", d.D("tell")); Lasts(b, "fall", d.D("fall")); Lasts(b, "down", d.D("down")); Lasts(b, "rise", d.D("rise"));
        }

        [Test]
        public void Plant_StandsOnItsTailAmongEightPlantsWithGrass_AndFallsItsOwnLength()
        {
            var b = new Bout("still").Start("plant"); var q = b.R.B; var d = b.R.Def; var S = b.S; double u = S.U0, td = b.Stage.TankDepth, len = q.BodyLen;
            Assert.AreEqual(24, S.Plants.Count, "eight plants, each with a tuft of grass and one of turf");
            for (int i = 0; i < 8; i++)
            {
                Assert.AreEqual(Patterns.FalsePlantKinds[i], S.Plants[i * 3].Role.Id, "plant " + i);
                Assert.AreEqual("grass", S.Plants[i * 3 + 1].Role.Id, "its grass"); Assert.AreEqual("turf", S.Plants[i * 3 + 2].Role.Id, "its turf");
                double rr = Math.Sqrt(Math.Pow(S.Plants[i * 3].X - S.Centre, 2) + Math.Pow(S.Plants[i * 3].Y - S.Centre, 2));
                Assert.IsTrue(rr >= d.N("spot0") * u - 1e-6 && rr <= (d.N("spot0") + d.N("spot1")) * u + 1e-6, "30 to 90 px from the middle");
            }
            Assert.IsTrue(b.R.Def.NeedsPlants, "the pattern says it needs plants");
            // stood upright: the foot on the floor, the head its own length above it, swaying a little
            Assert.IsNotNull(q.Pts, "laid out point by point");
            Assert.AreEqual((float)d.N("below"), q.Pts[(K - 1) * 3 + 2], 0, "its foot is on the floor");
            Assert.AreEqual((d.N("below") * td - len) / td, Depth(q, 0), 1e-6, "its head is its own length above its foot");
            Assert.LessOrEqual(Math.Sqrt(Math.Pow(q.Pts[0] - q.Pts[(K - 1) * 3], 2) + Math.Pow(q.Pts[1] - q.Pts[(K - 1) * 3 + 1], 2)), 9 * u, "upright: the head over the foot, give or take its sway");
            double sh, lo; Links(b, q, out sh, out lo);
            Assert.AreEqual(len / (K - 1), lo, len * 0.01, "its links are their own length");
            Assert.AreEqual(d.N("faint"), q.Fade, 0, "drawn as dim as the plants (0.55)");
            double hx0 = q.Pts[0]; b.Seconds(0.5);
            Assert.AreNotEqual(hx0, (double)q.Pts[0], "and it sways with them");
            Assert.AreEqual(0, S.Marks.Count, "nothing gives it away");
            // it leans back, the lane of its fall on the floor
            Assert.IsTrue(b.Until("tell"), "walk near and it moves");
            while (b.R.In("tell") && b.R.T < d.D("tell") * 0.85) b.Step();
            Assert.AreEqual(1, S.Marks.CountOf(MarkTint.Amber, false), "one amber lane"); Assert.AreEqual(MarkShape.Lane.ToString(), S.Marks.Items[0].Shape.ToString(), "a lane");
            Assert.AreEqual(len, S.Marks.Items[0].B, 1e-9, "as long as its body"); Assert.AreEqual(d.N("laneHalf") * u, S.Marks.Items[0].C, 1e-9, "9 px to each side");
            double toP = Math.Atan2(S.P.Y - q.Y, S.P.X - q.X), lean = (q.Pts[0] - q.Pts[(K - 1) * 3]) * Math.Cos(toP) + (q.Pts[1] - q.Pts[(K - 1) * 3 + 1]) * Math.Sin(toP);
            Assert.Less(lean, 0, "its head leans back, away from you");
            Assert.IsTrue(b.Until("fall"), "then it falls"); b.Step();
            Assert.AreEqual(1, S.Marks.CountOf(MarkTint.Red, false), "the lane in red");
            Assert.IsTrue(b.Until("down"), "and lies flat"); b.Step();
            Assert.AreEqual(d.N("below") - len * Math.Cos(Math.PI / 2 - d.N("flat")) / td, Depth(q, 0), 1e-6, "its head on the floor");
            Assert.AreEqual(len * Math.Sin(Math.PI / 2 - d.N("flat")), Math.Sqrt(Math.Pow(q.Pts[0] - q.Pts[(K - 1) * 3], 2) + Math.Pow(q.Pts[1] - q.Pts[(K - 1) * 3 + 1], 2)), 1e-3, "its own length from its foot");
            // cloaked, it slithers to another plant and stands up there
            double f0x = q.Pts[(K - 1) * 3], f0y = q.Pts[(K - 1) * 3 + 1];
            Assert.IsTrue(b.Until("go"), "it slips off"); b.Step();
            Assert.IsNull(q.Pts, "on the floor: laid flat"); Assert.AreEqual(1.0, q.Cloak, 0, "cloaked");
            Assert.IsTrue(b.Until("rise"), "to stand somewhere else"); b.Step();
            Assert.IsNotNull(q.Pts, "it stands up");
            Assert.IsTrue(b.Until("still"), "and is a plant again"); b.Step();
            double f1x = q.Pts[(K - 1) * 3], f1y = q.Pts[(K - 1) * 3 + 1], best = 1e9; int beside = -1;
            for (int i = 0; i < 8; i++) { double dd = Math.Sqrt(Math.Pow(S.Plants[i * 3].X + d.N("besideX") * u - f1x, 2) + Math.Pow(S.Plants[i * 3].Y + d.N("besideY") * u - f1y, 2)); if (dd < best) { best = dd; beside = i; } }
            Assert.LessOrEqual(best, d.N("arrive") * u + 1e-6, "beside one of the eight (plant " + beside + ")");
            Assert.Greater(Math.Sqrt((f1x - f0x) * (f1x - f0x) + (f1y - f0y) * (f1y - f0y)), 20 * u, "not the one it fell from");
        }

        [Test]
        public void Plant_WalkingNear_IsHit()
        {
            var b = new Bout("still").Start("plant").Seconds(25);
            Assert.GreaterOrEqual(b.HitTicks.Count, 2, "it falls on a player who stands near");
            foreach (int h in b.HitTicks) Assert.AreEqual("fall", PhaseAt(b, h - 1), "the hit lands in the fall");
        }

        [Test]
        public void Plant_SteppingOffTheLane_IsNotHit()
        {
            // "The amber lane is where it falls: step off it."
            var b = new Bout("still").Start("plant"); double sx = 0, sy = 0; bool stepping = false;
            b.W.Own = (w, t, dt) =>
            {
                var r = b.R; var q = r.B; double dx = w.X - q.X, dy = w.Y - q.Y, far = Math.Sqrt(dx * dx + dy * dy);
                if (r.In("tell") || r.In("fall"))
                {
                    // it moved: off the lane, sideways, and keep going until it is down
                    if (!stepping) { stepping = true; sx = -dy / far; sy = dx / far; }
                    w.Toward(w.X + sx * 1000, w.Y + sy * 1000, dt);
                }
                else
                {
                    stepping = false;
                    if (r.In("still") && far > 40 * w.U0) w.Toward(q.X, q.Y, dt);   // walk up to whatever stands there, to a body's length or so
                }
                return true;
            };
            b.Seconds(60);
            Assert.GreaterOrEqual(b.Entered("fall", 1200), 0, "it kept falling");
            Assert.AreEqual(0, b.HitTicks.Count, "hits on a player who steps off the lane");
        }

        // ---- 11 Hanging Drop ----

        [Test]
        public void Drop_Timeline()
        {
            var b = new Bout("still").Start("drop"); var d = b.R.Def;
            b.Seconds(30);
            Order(b, "hang", "tell", "fall", "down", "climb", "hang");
            Lasts(b, "tell", d.D("tell")); Lasts(b, "fall", d.D("fall")); Lasts(b, "down", d.D("down"));
        }

        [Test]
        public void Drop_HangsByItsHeadFromTheRimOfTheTower_DivesAndClimbsBack()
        {
            var b = new Bout("still").Start("drop"); var q = b.R.B; var d = b.R.Def; var S = b.S; double u = S.U0, td = b.Stage.TankDepth, len = q.BodyLen;
            Assert.IsTrue(S.TowerUp, "the tower stands"); Assert.IsTrue(b.Stage.Tower, "a solid of the tank");
            Assert.AreEqual(S.Centre, b.Stage.TowerX, 0, "in the middle across"); Assert.AreEqual(S.Centre - 400, b.Stage.TowerY, 0, "400 up the tank"); Assert.AreEqual(55.0, b.Stage.TowerR, 0, "55 across"); Assert.AreEqual(0.15, b.Stage.TowerTop, 0, "its top at depth 0.15");
            double rim = CombatSession.TowerRadius * d.N("rim") + d.N("rimOut");
            b.Seconds(1);
            Assert.IsNotNull(q.Pts, "laid out point by point");
            Assert.AreEqual(S.TowerX, q.Pts[0], 1e-3, "its head at the rim of the cap (x)"); Assert.AreEqual(S.TowerY + rim, q.Pts[1], 1e-3, "(y: the side toward the camera)");
            Assert.AreEqual(CombatSession.TowerTop - d.N("above") * len / td, Depth(q, 0), 1e-6, "a third of its length above the rim, so what is drawn hangs from it");
            for (int i = 1; i < K; i++) Assert.GreaterOrEqual(Depth(q, i), Depth(q, i - 1) - 1e-6, "each point hangs below the one before (" + i + ")");
            Assert.LessOrEqual(Depth(q, K - 1), PatternRunner.ZB + 1e-6, "never through the floor");
            double sh, lo; Links(b, q, out sh, out lo);
            Assert.AreEqual(len / (K - 1), lo, len * 0.002, "a chain of links their own length"); Assert.AreEqual(len / (K - 1), sh, len * 0.002, "(the shortest too)");
            Assert.AreEqual(2.4, q.Tuck, 0, "wings folded"); Assert.AreEqual(0.9, q.Fade, 0, "a little dim");
            Assert.AreEqual(0, S.Marks.Count, "nothing on the floor while it hangs");
            // the tell: a ring where it will land, hatched, and a line down to it from where it hangs
            Assert.IsTrue(b.Until("tell"), "walk near and it lets go"); b.Step();
            Assert.AreEqual(1, S.Marks.CountOf(MarkShape.Arc), "the ring"); Assert.AreEqual(1, S.Marks.CountOf(MarkTint.Amber, true), "hatched"); Assert.AreEqual(1, S.Marks.CountOf(MarkShape.Seg3), "and the line from the tower");
            MarkCmd ring = S.Marks.Items[0], line = S.Marks.Items[2];
            Assert.AreEqual(d.Reach * u, ring.A, 1e-9, "28 px"); Assert.AreEqual(S.P.X, ring.X, 1e-6, "on a player who stands (x)"); Assert.AreEqual(S.P.Y, ring.Y, 1e-6, "(y)");
            Assert.Greater(line.C, 0.5 * S.TowerHeight, "the line starts high up the tower"); Assert.AreEqual(0.0, line.D, 0, "and ends on the floor");
            Assert.IsTrue(b.Until("fall"), "it dives"); b.Step();
            Assert.AreEqual(1, S.Marks.CountOf(MarkTint.Red, false), "the ring in red");
            Assert.IsTrue(b.Until("down"), "it lands"); b.Seconds(0.5);
            Assert.AreEqual(ring.X, q.X, 1e-6, "where the ring was (x)"); Assert.AreEqual(ring.Y, q.Y, 1e-6, "(y)");
            Assert.AreEqual(PatternRunner.ZB, Depth(q, 0), 1e-6, "on the floor");
            // it has to cross the floor and climb the wall again
            Assert.IsTrue(b.Until("climb"), "it goes back"); b.Step();
            double depthWas = 1; bool climbed = false;
            while (b.R.In("climb")) { if (Depth(q, 0) < PatternRunner.ZB - 0.01) climbed = true; depthWas = Depth(q, 0); b.Step(); }
            Assert.IsTrue(climbed, "head first up the wall");
            Assert.IsTrue(b.R.In("hang"), "to hang again"); b.Step();
            Assert.AreEqual(S.TowerX, q.X, 1e-6, "from the same place (x)"); Assert.AreEqual(S.TowerY + rim, q.Y, 1e-6, "(y)");
            // the tower leaves with the fight unless it always stands
            S.Start(Patterns.IndexOf("charge"));
            Assert.IsFalse(S.TowerUp, "another pattern: no tower"); Assert.IsFalse(b.Stage.Tower, "and no solid");
            S.TowerAlways = true; S.Start(Patterns.IndexOf("charge"));
            Assert.IsTrue(S.TowerUp, "unless the tower always stands, as on the page"); Assert.IsTrue(b.Stage.Tower, "a solid again");
            S.Close();
            Assert.IsFalse(b.Stage.Tower, "closing the fight takes it away");
        }

        [Test]
        public void Drop_StandingWhereItLands_IsHit()
        {
            var b = new Bout("still").Start("drop").Seconds(30);
            Assert.GreaterOrEqual(b.HitTicks.Count, 2, "it lands on a player who stands");
            foreach (int h in b.HitTicks) Assert.AreEqual("fall", PhaseAt(b, h - 1), "the hit lands at the end of the fall");
        }

        [Test]
        public void Drop_SteppingOutOfTheRing_IsNotHit()
        {
            // "The amber ring is where it will land. Step out of it."
            var b = new Bout("still").Start("drop"); double hx = b.W.X, hy = b.W.Y;
            b.W.Own = (w, t, dt) =>
            {
                var r = b.R; var M = b.S.Marks;
                if ((r.In("tell") || r.In("fall")) && M.Count > 0 && M.Items[0].Shape == MarkShape.Arc) Away(w, M.Items[0].X + 1e-3, M.Items[0].Y, dt);   // out of the ring it has drawn
                else if (r.In("hang")) w.Toward(hx, hy, dt);                                                                                              // and back under it
                return true;
            };
            b.Seconds(60);
            Assert.GreaterOrEqual(b.Entered("fall", 1200), 0, "it kept diving");
            Assert.AreEqual(0, b.HitTicks.Count, "hits on a player who steps out of the ring");
        }

        // ---- 17 Cloak Stalk ----

        [Test]
        public void Cloak_Timeline()
        {
            var b = new Bout("still").Start("cloak"); var d = b.R.Def;
            b.Seconds(25);
            Order(b, "seen", "melt", "stalk", "show", "bite", "seen", "melt");
            Lasts(b, "seen", d.D("seen")); Lasts(b, "melt", d.D("melt")); Lasts(b, "show", d.D("show")); Lasts(b, "bite", d.D("bite"));
        }

        [Test]
        public void Cloak_MeltsAwayTailFirst_AndOnlyThePlantsItBrushesGiveItAway()
        {
            var b = new Bout("still").Start("cloak"); var q = b.R.B; var d = b.R.Def; var S = b.S; double u = S.U0;
            Assert.AreEqual(18, S.Plants.Count, "eighteen plants");
            for (int i = 0; i < 18; i++)
            {
                Assert.AreEqual(Patterns.CloakStalkKinds[i % 5], S.Plants[i].Role.Id, "plant " + i);
                Assert.AreEqual((20 + (i * 37) % 115) * u, Math.Sqrt(Math.Pow(S.Plants[i].X - S.Centre, 2) + Math.Pow(S.Plants[i].Y - S.Centre, 2)), 1e-6, "plant " + i + " is so far from the middle");
            }
            // melting: the line of its back in amber, shortening toward the head
            Assert.IsTrue(b.Until("melt"), "it melts away"); b.Step();
            int back0 = S.Marks.CountOf(MarkTint.Amber, false);
            Assert.AreEqual(K - 1 + 1, back0, "its whole back and a ring at the end of it");
            while (b.R.In("melt") && b.R.T < d.D("melt") * 0.6) b.Step();
            int back1 = S.Marks.CountOf(MarkTint.Amber, false);
            Assert.Less(back1, back0, "shorter"); Assert.Greater(back1, 0, "but not gone");
            Assert.AreEqual(1 - (1 - d.N("unseen")) * PatternRunner.Ease(b.R.T / d.D("melt")), q.Fade, 1e-9, "fading as it goes");
            // stalking: all but unseen; what it brushes shakes
            Assert.IsTrue(b.Until("stalk"), "it stalks"); b.Step();
            Assert.AreEqual(d.N("unseen"), q.Fade, 0, "drawn at 0.07"); Assert.AreEqual(1.0, q.Cloak, 0, "cloaked"); Assert.IsFalse(q.Hidden, "there, not hidden");
            int brushed = 0, rings = 0; var shaken = new HashSet<int>();
            while (b.R.In("stalk"))
            {
                b.Step();
                if (!b.R.In("stalk")) break;
                int near = 0;
                for (int i = 0; i < 18; i++) if (Math.Sqrt(Math.Pow(S.Plants[i].X - q.X, 2) + Math.Pow(S.Plants[i].Y - q.Y, 2)) < d.N("rustle") * u) { near++; shaken.Add(i); }
                int dashed = 0; for (int i = 0; i < S.Marks.Count; i++) if (S.Marks.Items[i].Shape == MarkShape.Arc && S.Marks.Items[i].Dash && S.Marks.Items[i].A == 9 * u) dashed++;
                Assert.AreEqual(near, dashed, "a dashed ink ring round each plant within 26 px of it");
                brushed += near; rings += dashed;
            }
            Assert.Greater(brushed, 10, "it brushed plants on its way");
            foreach (int i in shaken) Assert.Greater(Math.Abs(S.Plants[i].Bx) + Math.Abs(S.Plants[i].By), 1.0, "plant " + i + " is pushed over");
            for (int i = 0; i < 18; i++) if (!shaken.Contains(i) && Math.Sqrt(Math.Pow(S.Plants[i].X - q.X, 2) + Math.Pow(S.Plants[i].Y - q.Y, 2)) > 400)
                    Assert.Less(Math.Abs(S.Plants[i].Bx) + Math.Abs(S.Plants[i].By), 1.0, "a plant far from it and from the player stands still (" + i + ")");
            // it shows: the lane of its bite, amber then red
            Assert.IsTrue(b.R.In("show"), "then it shows itself"); b.Step();
            Assert.AreEqual(1, S.Marks.CountOf(MarkTint.Amber, false), "an amber lane"); Assert.AreEqual(d.Reach * u, S.Marks.Items[S.Marks.Count - 1].B, 1e-9, "72 px");
            while (b.R.In("show") && b.R.T < d.N("face")) b.Step();
            b.Step();
            Assert.AreEqual(1, S.Marks.CountOf(MarkTint.Red, false), "red once it has stopped turning");
        }

        [Test]
        public void Cloak_StandingStill_IsBitten()
        {
            var b = new Bout("still").Start("cloak").Seconds(25);
            Assert.GreaterOrEqual(b.HitTicks.Count, 3, "a bite a cycle on a player who stands");
            foreach (int h in b.HitTicks) Assert.AreEqual("bite", PhaseAt(b, h - 1), "the hit lands in the bite");
        }

        [Test]
        public void Cloak_SteppingOffItsLineWhenItShows_IsNotHit()
        {
            // "step off its line when it shows"
            var b = new Bout("still").Start("cloak"); double hx = b.W.X, hy = b.W.Y;
            b.W.Own = (w, t, dt) =>
            {
                var r = b.R;
                if (r.In("show") || r.In("bite")) Sideways(w, r.B.Ang, dt);
                else if (r.In("seen")) w.Toward(hx, hy, dt);
                return true;
            };
            b.Seconds(60);
            Assert.GreaterOrEqual(b.Entered("bite", 1200), 0, "it kept biting");
            Assert.AreEqual(0, b.HitTicks.Count, "hits on a player who steps off its line when it shows");
        }
    }
}
