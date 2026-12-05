// The framework round the patterns: stacking, size, the chase styles, the fight's chance, the score and its moment of safety,
// the impact's clock, the autopilot, the stand-in lunge, how a guest's spine is laid, and the stubs.
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Forge.Combat.Tests
{
    public class FrameworkTests
    {
        // ---- stacking ----

        [Test]
        public void Stack_UpToThree_EachEntersFurtherRound()
        {
            var b = new Bout("still").Start("charge", "slam", "blink");
            Assert.AreEqual(3, b.S.Act.Count, "three patterns in play");
            Assert.AreEqual(3, b.S.Field.Count, "three creatures");
            double c = b.S.Centre, a0 = Math.Atan2(b.S.P.Y - c, b.S.P.X - c) + Math.PI;
            for (int n = 0; n < 3; n++)
            {
                var q = b.S.Act[n].B; double a = a0 + n * CombatSession.StackTurn;
                Assert.AreEqual(c + Math.Cos(a) * b.S.Arena * CombatSession.EnterAt, q.X, 1e-9, "pattern " + n + " enters 0.8 arenas out, 2.1 rad on from the last (x)");
                Assert.AreEqual(c + Math.Sin(a) * b.S.Arena * CombatSession.EnterAt, q.Y, 1e-9, "(y)");
            }
            b.Seconds(20);
            Assert.IsTrue(b.S.Act[0].Timeline.Count > 2 && b.S.Act[1].Timeline.Count > 2 && b.S.Act[2].Timeline.Count > 2, "all three run their phases");
            Assert.IsTrue(b.S.Say.Contains(" + "), "the readout joins what each says: " + b.S.Say);
            var four = new Bout("still").Start("charge", "slam", "blink", "rage");
            Assert.AreEqual(3, four.S.Act.Count, "never more than three");
        }

        [Test]
        public void Pick_AloneReplaces_WithMixAddsAndDrops()
        {
            var b = new Bout("still"); var s = b.S;
            int charge = Patterns.IndexOf("charge"), slam = Patterns.IndexOf("slam"), rage = Patterns.IndexOf("rage"), gaze = Patterns.IndexOf("gaze");
            s.Pick(charge); s.Pick(slam);
            Assert.AreEqual(1, s.Act.Count, "Mix off: one at a time"); Assert.AreEqual("slam", s.Act[0].Def.Id, "the one picked");
            s.Mix = true;
            s.Pick(charge); s.Pick(rage);
            Assert.AreEqual(3, s.Act.Count, "Mix on: picking adds");
            s.Pick(gaze);
            Assert.AreEqual(3, s.Act.Count, "a fourth pushes the oldest out");
            Assert.AreEqual("charge", s.Act[0].Def.Id, "slam went"); Assert.AreEqual("gaze", s.Act[2].Def.Id, "gaze came");
            s.Pick(rage);
            Assert.AreEqual(2, s.Act.Count, "picking one in play drops it");
            s.Pick(charge); s.Pick(gaze);
            Assert.AreEqual(1, s.Act.Count, "the last cannot be dropped"); Assert.AreEqual("gaze", s.Act[0].Def.Id, "gaze stays");
            Assert.AreEqual(1, s.Field.Count, "and only its creature is left in the field");
        }

        [Test]
        public void Start_WipesTheFieldAndTheScore()
        {
            var b = new Bout("still").Start("pack").Seconds(10);
            Assert.Greater(b.S.Player.Hits, 0, "hits before");
            var old = new List<Guest>(b.S.Field);
            b.Start("charge");
            foreach (var g in old) Assert.IsTrue(g.Dead, "the pack left");
            Assert.AreEqual(1, b.S.Field.Count, "one creature");
            Assert.AreEqual(0, b.S.Player.Hits, "the score is wiped"); Assert.AreEqual(CombatPlayer.SafeAtStart, b.S.Player.Safe, 0, "1.2 s of safety");
        }

        // ---- size: reach and wind-ups scale by the square root ----

        [Test]
        public void Size_ReachAndWindUpsScaleBySqrt_BodiesByTheSize()
        {
            foreach (double size in CombatSession.Sizes)
            {
                double g = Math.Sqrt(size);
                var b = new Bout("still", CombatSession.ClipPace, size).Start("charge"); var d = b.R.Def; double u0 = b.S.U0;
                Assert.AreEqual(150 * u0 * g, b.S.Arena, 1e-9, size + "x: the arena");
                Assert.AreEqual(d.Size * u0 * size, b.R.B.BodyLen, 1e-9, size + "x: the creature is the Size times as long");
                Assert.IsTrue(b.Until("lock"), "it locks"); int t0 = b.Tick; b.Step();
                Assert.AreEqual(d.Reach * u0 * g, b.S.Marks.Items[0].B, 1e-9, size + "x: the lane's length (the reach) by sqrt");
                Assert.AreEqual(d.N("laneHalf") * u0 * g, b.S.Marks.Items[0].C, 1e-9, size + "x: and its width");
                Assert.IsTrue(b.Until("charge"), "it charges");
                Assert.AreEqual(d.D("lock") * g, (b.Tick - t0) * Bout.Dt, Bout.Dt * 1.01, size + "x: the wind-up lasts sqrt longer in the tank's seconds");
                b.Step();
                Assert.AreEqual(d.N("speed") * u0 * g, b.R.B.Sp, 1e-9, size + "x: its speed in the pattern's clock (so the same in the tank's: u up by sqrt, the clock down by sqrt)");
                Assert.AreEqual((0.6 * g / 1.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), b.S.Secs(0.6), size + "x: the rule's seconds");
            }
        }

        [Test]
        public void Size_FoodKeepsItsSize()
        {
            foreach (double size in CombatSession.Sizes)
            {
                var b = new Bout("still", CombatSession.ClipPace, size).Start("bait");
                Assert.AreEqual(b.R.Def.N("wispSize") * b.S.U0, b.R.Extra[0].BodyLen, 1e-9, size + "x: the wisp is 13 px whatever the Size");
                Assert.AreEqual(b.R.Def.Size * b.S.U0 * size, b.R.B.BodyLen, 1e-9, size + "x: the angler takes the Size");
            }
        }

        // ---- the six chase styles ----

        static void Goal(ChaseStyle style, Action<Bout, Guest> setup, out double x, out double y, out double k, out Bout bout, double mt = 0.0)
        {
            var b = new Bout("still", CombatSession.ClipPace, 1.0, style).Start("charge");
            var q = b.R.B; q.Mt = mt;
            if (setup != null) setup(b, q);
            Chase.Goal(b.R, q, 0.0, out x, out y, out k);
            bout = b;
        }

        // a player walking +x at the walking pace, for long enough that its walk is known
        static void Walking(Bout b)
        {
            b.S.End();
            for (int i = 0; i < 240; i++) { b.W.X += b.W.Speed * Bout.Dt; b.S.ReadPlayer(b.W.X, b.W.Y, b.Len, 1, 0, Bout.Dt); }
            b.Start("charge");
        }

        [Test]
        public void Chase_Rush_GoesStraightAtThePlayer()
        {
            double x, y, k; Bout b; Goal(ChaseStyle.Rush, null, out x, out y, out k, out b);
            Assert.AreEqual(b.S.P.X, x, 0, "x"); Assert.AreEqual(b.S.P.Y, y, 0, "y"); Assert.AreEqual(1.0, k, 0, "at its own speed");
            Assert.AreEqual(0, b.S.Marks.Count, "no mark");
        }

        [Test]
        public void Chase_Predict_LeadsTheWalkBy06s()
        {
            var b = new Bout("still", CombatSession.FastPace, 1.0, ChaseStyle.Predict); Walking(b);
            double x, y, k; Chase.Goal(b.R, b.R.B, 0.0, out x, out y, out k);
            Assert.AreEqual(b.S.P.X + b.S.P.Walk * 0.6 * b.S.G / b.S.Pace, x, 1e-6, "0.6 s of the pattern's clock ahead, at the pace the player walks");
            Assert.AreEqual(b.S.P.Y, y, 1e-6, "y"); Assert.AreEqual(1.0, k, 0, "speed");
            Assert.AreEqual(2, b.S.Marks.CountOf(MarkTint.Amber, false), "an amber cross on the spot");
            // a player who stands is not led
            double sx, sy, sk; Bout st; Goal(ChaseStyle.Predict, null, out sx, out sy, out sk, out st);
            Assert.AreEqual(st.S.P.X, sx, 0, "standing: the player itself");
        }

        [Test]
        public void Chase_Zigzag_WeavesAcrossTheLine()
        {
            double x, y, k; Bout b; Goal(ChaseStyle.Zigzag, null, out x, out y, out k, out b, Math.PI / 10);   // sin(5 t) = 1
            var q = b.R.B; double u = b.S.U0, a = Math.Atan2(b.S.P.Y - q.Y, b.S.P.X - q.X);
            Assert.AreEqual(b.S.P.X - Math.Sin(a) * 55 * u, x, 1e-6, "55 px to the side at the top of the weave (x)");
            Assert.AreEqual(b.S.P.Y + Math.Cos(a) * 55 * u, y, 1e-6, "(y)");
            Assert.AreEqual(1.15, k, 0, "15% faster");
        }

        [Test]
        public void Chase_Burst_CreepsThenBursts()
        {
            double x, y, k; Bout b; Goal(ChaseStyle.Burst, null, out x, out y, out k, out b, 0.3);
            Assert.AreEqual(0.1, k, 0, "creeping for the first 0.7 of each second");
            Goal(ChaseStyle.Burst, null, out x, out y, out k, out b, 0.85);
            Assert.AreEqual(3.1, k, 0, "then 3.1 times its speed");
            Assert.AreEqual(b.S.P.X, x, 0, "straight at the player");
        }

        [Test]
        public void Chase_KeepDistance_SwingsRoundWhenClose()
        {
            double x, y, k; Bout b; Goal(ChaseStyle.KeepDistance, null, out x, out y, out k, out b);
            Assert.AreEqual(b.S.P.X, x, 0, "far off: straight at the player");
            Goal(ChaseStyle.KeepDistance, (bt, q) => { q.X = bt.S.P.X - 50 * bt.S.U0; q.Y = bt.S.P.Y; }, out x, out y, out k, out b);
            double u = b.S.U0, ta = 0 + Math.PI + 1 * 0.9;   // chance 0.5 is not under 0.5: the +1 side
            Assert.AreEqual(1, b.R.B.Side, "it picked a side");
            Assert.AreEqual(b.S.P.X + Math.Cos(ta) * 70 * u, x, 1e-6, "inside 91 px: a point 70 px off the player, round to its side (x)");
            Assert.AreEqual(b.S.P.Y + Math.Sin(ta) * 70 * u, y, 1e-6, "(y)");
        }

        [Test]
        public void Chase_CutOff_HeadsForWhereThePlayerIsGoing()
        {
            var b = new Bout("still", CombatSession.FastPace, 1.0, ChaseStyle.CutOff); Walking(b);
            double x, y, k; Chase.Goal(b.R, b.R.B, 0.0, out x, out y, out k);
            Assert.AreEqual(b.S.P.X + 90 * b.S.U0, x, 1e-6, "90 px ahead of the walk"); Assert.AreEqual(1.15, k, 0, "15% faster");
            b.R.B.X = x + 5 * b.S.U0; b.R.B.Y = y;
            Chase.Goal(b.R, b.R.B, 0.0, out x, out y, out k);
            Assert.AreEqual(b.S.P.X, x, 0, "once there (within 14 px), it turns in on the player"); Assert.AreEqual(1.0, k, 0, "at its own speed");
        }

        [Test]
        public void Chase_TheSameAttackOnADifferentApproach()
        {
            // the style changes how the Lance closes, not what it then does
            foreach (ChaseStyle style in new[] { ChaseStyle.Rush, ChaseStyle.Predict, ChaseStyle.Zigzag, ChaseStyle.Burst, ChaseStyle.KeepDistance, ChaseStyle.CutOff })
            {
                var b = new Bout("eight", CombatSession.ClipPace, 1.0, style).Start("charge").Seconds(15); var d = b.R.Def;
                Assert.GreaterOrEqual(b.Entered("charge"), 0, style + ": it still locks and charges");
                int lockAt = b.Entered("lock"), chargeAt = b.Entered("charge");
                Assert.AreEqual(d.D("lock"), (chargeAt - lockAt) * Bout.Dt, Bout.Dt * 1.01, style + ": the lock lasts the same");
            }
        }

        // ---- chance ----

        [Test]
        public void Chance_IsTheSeedsAndNothingElse()
        {
            Func<uint, string> run = seed =>
            {
                var b = new Bout("eight", CombatSession.ClipPace, 1.0, ChaseStyle.KeepDistance, seed, false).Start("slam", "dead", "thief").Seconds(30);
                var sb = new System.Text.StringBuilder();
                foreach (var g in b.S.Field) sb.Append(g.X.ToString("R")).Append(',').Append(g.Y.ToString("R")).Append(';');
                foreach (int h in b.HitTicks) sb.Append(h).Append(' ');
                return sb.ToString();
            };
            string a = run(7), again = run(7), other = run(8);
            Assert.AreEqual(a, again, "the same seed: the same fight, to the bit");
            Assert.IsTrue(a != other, "another seed: another fight");
            var s = new CombatSession(new DryStage(), 3);
            for (int i = 0; i < 100; i++) { double v = s.Random(); Assert.IsTrue(v >= 0 && v < 1, "chance in 0..1"); }
        }

        // ---- the score ----

        [Test]
        public void Hurt_OnceAHit_ThenSafeFor08s()
        {
            var b = new Bout("still").Start("gaze"); var pl = b.S.Player;
            Assert.IsFalse(b.S.Player.Hurt(), "nothing hurts in the first 1.2 s");
            b.Seconds(1.3);
            Assert.IsTrue(pl.Hurt(), "a hit"); Assert.AreEqual(1, pl.Hits, "counted"); Assert.AreEqual(pl.MaxHealth - 1, pl.Health, "a point of health");
            Assert.IsFalse(pl.Hurt(), "a second at once does not count"); Assert.AreEqual(1, pl.Hits, "still one");
            Assert.AreEqual(0.0, pl.Clean, 0, "the clean clock starts again");
            b.Seconds(0.75); Assert.IsFalse(pl.Hurt(), "nor after 0.75 s");
            b.Seconds(0.1); Assert.IsTrue(pl.Hurt(), "after 0.8 s it does"); Assert.AreEqual(2, pl.Hits, "two");
            Assert.AreEqual(0.0, pl.Clean, 1e-9, "clean again from that hit");
            b.Seconds(2); Assert.AreEqual(2.0, pl.Clean, 0.02, "two seconds clean");
        }

        [Test]
        public void Hit_SaysWhichWayTheBlowWent()
        {
            var b = new Bout("still").Start("gaze");
            b.Seconds(1.5);
            HitInfo got = new HitInfo(); int n = 0; b.S.Hit += h => { got = h; n++; };
            Assert.IsTrue(b.S.HurtNow(), "a hit");
            Assert.AreEqual(1, n, "the event, once");
            var q = b.R.B; double dx = b.S.P.X - q.X, dy = b.S.P.Y - q.Y, d = Math.Sqrt(dx * dx + dy * dy);
            Assert.AreEqual(dx / d, got.Ax, 1e-12, "from the nearest creature to the player (x)"); Assert.AreEqual(dy / d, got.Ay, 1e-12, "(y)");
        }

        [Test]
        public void Health_AtNothing_TheFightStartsAgain()
        {
            var b = new Bout("still"); b.S.RestartOnFall = true; b.S.Player.MaxHealth = 3; b.Start("rage");
            Assert.AreEqual(3, b.S.Player.Health, "three to start");
            var first = b.R;
            for (int i = 0; i < 6000 && b.S.Player.Falls == 0; i++) b.Step();
            Assert.AreEqual(1, b.S.Player.Falls, "it fell");
            Assert.AreEqual(3, b.HitTicks.Count, "after three hits");
            Assert.AreEqual(3, b.S.Player.Health, "the bar is full again"); Assert.AreEqual(0, b.S.Player.Hits, "the score wiped");
            Assert.IsFalse(ReferenceEquals(first, b.R), "a new fight"); Assert.IsTrue(first.B.Dead, "the old hunter left");
            Assert.AreEqual(1, b.S.Field.Count, "one hunter");
        }

        // ---- the impact ----

        [Test]
        public void Impact_StopFramesLinesKnock()
        {
            var im = new ImpactState();
            Assert.IsFalse(im.Advance(0.016), "nothing before a blow"); Assert.AreEqual(0, im.Frame, "no frame");
            im.Start(1, 0, 3.0);
            Assert.AreEqual(0.11, im.StopLeft, 0, "hitstop 0.11 s");
            double held = 0; int f1 = 0, f2 = 0; const double dt = 1.0 / 120;
            for (int i = 0; i < 120; i++)
            {
                if (im.Frame == 1) f1++; else if (im.Frame == 2) f2++;
                double kx, ky; im.Knock(3.63, out kx, out ky);
                if (im.T > ImpactState.KnockEnd) { Assert.AreEqual(0.0, kx, 0, "no knock after 0.38 s"); Assert.AreEqual(0.0, ky, 0, "no knock after 0.38 s"); }
                else if (im.T > 0.03 && im.T < 0.1) Assert.Greater(kx, 0, "pushed along the blow, away from the attacker");
                Assert.AreEqual(im.T <= ImpactState.LinesEnd, im.LinesOn, "speed lines until 0.42 s");
                if (im.Advance(dt)) held += dt;
            }
            Assert.AreEqual(0.11, held, dt * 1.01, "the world held for 0.11 s");
            Assert.IsTrue(f1 >= 6 && f1 <= 7, "the negative: 0.05 s (" + f1 + " of 120 a second)"); Assert.IsTrue(f2 >= 5 && f2 <= 7, "the bleached frame: 0.05 s more (" + f2 + ")");
            Assert.AreEqual(0.0, im.Edge, 0, "the red frame has faded");
            double ang, near, far, w; im.T = 0.2; im.Line(5, out ang, out near, out far, out w);
            Assert.IsTrue(Math.Abs(ang) <= 1.3 && near > 0 && far > near && w >= 0 && w < 1, "a speed line: within 1.3 rad of the blow's side, starting off the player");
        }

        [Test]
        public void Impact_ReducedMotion_OnlyTheRedFrame()
        {
            var im = new ImpactState { ReducedMotion = true };
            im.Start(0, 1, 1.0);
            Assert.AreEqual(0.0, im.StopLeft, 0, "no hitstop"); Assert.IsFalse(im.Advance(0.01), "the world runs on");
            Assert.AreEqual(0, im.Frame, "no impact frames"); Assert.IsFalse(im.LinesOn, "no speed lines");
            double kx, ky; im.Knock(3.63, out kx, out ky); Assert.AreEqual(0.0, kx, 0, "no knock"); Assert.AreEqual(0.0, ky, 0, "no knock");
            Assert.Greater(im.Edge, 0.9, "the red frame is still shown");
        }

        // ---- Maw: Auto ----

        [Test]
        public void Autopilot_WalksTheFigureOfEight_InsideTheArena()
        {
            var b = new Bout("still").Start("charge"); var s = b.S;
            double minX = 1e9, maxX = -1e9, minY = 1e9, maxY = -1e9; int crossings = 0; double lastSide = 0;
            b.W.Own = (w, t, dt) =>
            {
                double mx = 0, my = 0; s.Steer(true, dt, ref mx, ref my);
                if (mx != 0 || my != 0) { w.Hx = mx; w.Hy = my; w.X += mx * w.Speed * dt; w.Y += my * w.Speed * dt; }
                return true;
            };
            for (int i = 0; i < 60 * 90; i++)
            {
                b.Step();
                minX = Math.Min(minX, b.W.X); maxX = Math.Max(maxX, b.W.X); minY = Math.Min(minY, b.W.Y); maxY = Math.Max(maxY, b.W.Y);
                double side = Math.Sign(b.W.X - s.Centre); if (side != 0 && side != lastSide) { crossings++; lastSide = side; }
                Assert.LessOrEqual(Math.Sqrt(Math.Pow(b.W.X - s.Centre, 2) + Math.Pow(b.W.Y - s.Centre, 2)), s.Arena * 1.05, "inside the arena");
            }
            double A = AutoPilot.FigureOfEight * s.U0;
            Assert.IsTrue(maxX - s.Centre > A * 0.6 && s.Centre - minX > A * 0.6, "it goes out both ways (" + ((maxX - s.Centre) / s.U0).ToString("0") + ", " + ((s.Centre - minX) / s.U0).ToString("0") + " px)");
            Assert.IsTrue(maxY - minY < maxX - minX, "wider than it is tall");
            Assert.GreaterOrEqual(crossings, 4, "and crosses the middle again and again");
        }

        [Test]
        public void ArenaEdge_TurnsAWalkerBack_AndTheLungeRootsIt()
        {
            var b = new Bout("still").Start("gaze"); var s = b.S;
            s.ReadPlayer(s.Centre + s.Arena + 10, s.Centre, b.Len, 1, 0, Bout.Dt);
            double mx = 1, my = 0; s.Steer(false, Bout.Dt, ref mx, ref my);
            Assert.AreEqual(-1.0, mx, 1e-12, "past the edge and heading out: turned back to the middle");
            mx = -1; my = 0; s.Steer(false, Bout.Dt, ref mx, ref my);
            Assert.AreEqual(-1.0, mx, 0, "heading in: left alone");
            s.Player.State = LungeState.Coil; mx = 0; my = 1; s.Steer(false, Bout.Dt, ref mx, ref my);
            Assert.AreEqual(0.0, my, 0, "coiled: it stands");
        }

        // ---- the stand-in lunge ----

        [Test]
        public void Lunge_CoilReachCooldown()
        {
            var b = new Bout("still").Start("gaze"); var pl = b.S.Player; double neck = b.Len * CombatPlayer.NeckOfLen;
            Assert.AreEqual(63.29683451215596, neck, 1e-9, "the neck, at the web Maw's length");
            b.Lunge = true; b.Seconds(0.1); b.Lunge = false; b.Step();
            Assert.AreEqual(LungeState.Walk.ToString(), pl.State.ToString(), "a tap (under 0.16 of the coil) does nothing");
            Assert.AreEqual(0.0, pl.CoolT, 0, "and costs nothing");
            b.Lunge = true; b.Seconds(0.425);
            Assert.AreEqual(0.5, pl.Charge, 0.03, "half coiled after 0.425 s"); Assert.IsTrue(pl.Rooted, "it stands while coiled");
            Assert.AreEqual(neck * (1.7 + 1.7 * pl.Charge), pl.Reach, 1e-9, "reach: the neck x (1.7 + 1.7 x charge)");
            b.Seconds(1.0);
            Assert.AreEqual(1.0, pl.Charge, 0, "full after 0.85 s"); Assert.AreEqual(neck * 3.4, pl.Reach, 1e-9, "full reach");
            b.Lunge = false; b.Step();
            Assert.AreEqual(LungeState.Strike.ToString(), pl.State.ToString(), "let go: it strikes");
            Assert.AreEqual(2.5, pl.CoolT, 0, "2.5 s before the next");
            b.Seconds(0.14); Assert.AreEqual(pl.Reach, pl.Ext, 1e-9, "thrown out in 0.13 s");
            b.Seconds(0.2); Assert.AreEqual(LungeState.Miss.ToString(), pl.State.ToString(), "nothing there: a miss");
            b.Lunge = true; b.Seconds(1.0);
            Assert.AreEqual(LungeState.Walk.ToString(), pl.State.ToString(), "the key held: nothing until the cooldown is over");
            b.Seconds(1.6);
            Assert.AreEqual(LungeState.Coil.ToString(), pl.State.ToString(), "then it coils again");
        }

        [Test]
        public void Lunge_TakesFood_HoldsItASecond_ThenItIsGone()
        {
            var b = new Bout("still").Start("bait"); var pl = b.S.Player; var wisp = b.R.Extra[0];
            b.Step();   // the wisp is set at the angler's mouth
            double d = b.R.DistP(wisp.X, wisp.Y);
            Assert.IsTrue(d < b.Len * CombatPlayer.NeckOfLen * 3.4, "the wisp is inside a full lunge: " + d.ToString("0"));
            b.Lunge = true; b.Seconds(0.9); b.Lunge = false;
            int let = b.Tick; while (pl.State == LungeState.Coil || pl.State == LungeState.Strike) b.Step();
            Assert.AreEqual(LungeState.Hold.ToString(), pl.State.ToString(), "the jaw holds it");
            Assert.IsTrue(ReferenceEquals(wisp, pl.Held) && wisp.Caught && !wisp.Dead, "the wisp is held, alive");
            Assert.IsTrue(b.S.Player.Rooted, "it stands while it holds");
            int caught = b.Tick;
            while (pl.State == LungeState.Hold) b.Step();
            Assert.AreEqual(CombatPlayer.Struggle, (b.Tick - caught) * Bout.Dt, Bout.Dt * 2.01, "held one second");
            Assert.IsTrue(wisp.Dead, "then swallowed"); Assert.AreEqual(1, pl.Eaten, "one eaten"); Assert.IsNull(pl.Held, "the jaw is empty");
            b.Step(); Assert.IsFalse(b.S.Field.Contains(wisp), "and it is out of the field");
            // only food: the angler itself, well inside reach, is not taken
            var c = new Bout("still").Start("gaze"); c.W.X = c.R.B.X + 100; c.W.Y = c.R.B.Y;
            c.Lunge = true; c.Seconds(0.9); c.Lunge = false; c.Seconds(0.5);
            Assert.AreEqual(LungeState.Miss.ToString(), c.S.Player.State.ToString(), "a pattern's own creature is not food");
        }

        // ---- guests ----

        [Test]
        public void Guest_SpineIsLaidStraightThenDragged_NoLinkBentPast042()
        {
            var b = new Bout("eight", CombatSession.ClipPace).Start("rage"); var q = b.R.B; const int K = Guest.K;
            double L = q.BodyLen / (K - 1);
            for (int i = 0; i < K; i++)
            {
                Assert.AreEqual(q.X - Math.Cos(q.Ang) * L * i, q.Chain[i * 2], 1e-3, "entered laid straight behind its head (x) " + i);
                Assert.AreEqual(q.Y - Math.Sin(q.Ang) * L * i, q.Chain[i * 2 + 1], 1e-3, "(y) " + i);
            }
            for (int n = 0; n < 900; n++)
            {
                b.Step();
                Assert.AreEqual(q.X, q.Chain[0], 1e-3, "the head is where the pattern put it");
                double prev = q.Ang + Math.PI;
                for (int i = 1; i < K; i++)
                {
                    double dx = q.Chain[i * 2] - q.Chain[i * 2 - 2], dy = q.Chain[i * 2 + 1] - q.Chain[i * 2 - 1];
                    Assert.AreEqual(L, Math.Sqrt(dx * dx + dy * dy), 2e-3, "every link keeps its length");
                    double a = Math.Atan2(dy, dx);
                    Assert.LessOrEqual(Math.Abs(PatternRunner.Wrap(a - prev)), CombatSession.MaxBend + 1e-4, "no link bent more than 0.42 rad from the last");
                    prev = a;
                }
            }
            // a wheel turns about its middle
            var s = new Bout("still").Start("sweep"); s.Step(); var star = s.R.B;
            Assert.AreEqual(star.X, (star.Chain[0] + star.Chain[(K - 1) * 2]) / 2, 1e-3, "the Glass Star's middle is where the pattern put it (x)");
            Assert.AreEqual(star.Y, (star.Chain[1] + star.Chain[(K - 1) * 2 + 1]) / 2, 1e-3, "(y)");
        }

        [Test]
        public void Guests_AreHeldInsideTheArenasEdge()
        {
            var b = new Bout("still", CombatSession.ClipPace).Start("charge");
            // a player far outside: the Lance charges at it and is held at 1.25 arenas
            b.W.Own = (w, t, dt) => { w.X = b.S.Centre + 4000; w.Y = b.S.Centre; return true; };
            b.Seconds(20);
            for (int i = 0; i < 300; i++) { b.Step(); Assert.LessOrEqual(Math.Sqrt(Math.Pow(b.R.B.X - b.S.Centre, 2) + Math.Pow(b.R.B.Y - b.S.Centre, 2)), b.S.Arena * CombatSession.EdgeOfArena + 1e-6, "inside 1.25 arenas"); }
        }

        // ---- what is not there ----

        [Test]
        public void NothingIsAStub_AndAPatternWithNoBehaviourWouldBePassedOver()
        {
            foreach (var d in Patterns.All) { Assert.IsTrue(d.Ported, d.Id + " is ported"); Assert.IsNull(d.Needs, d.Id + " waits for nothing"); }
            foreach (string id in new[] { "under", "plant", "drop", "cloak" })
            {
                var b = new Bout("still").Start(id);
                Assert.AreEqual(1, b.S.Act.Count, id + " starts"); Assert.AreEqual(1, b.S.Field.Count, id + " puts its creature in the tank");
            }
            var mixed = new Bout("still").Start("charge", "drop", "gaze");
            Assert.AreEqual(3, mixed.S.Act.Count, "and stacks with the others");
            // a pattern with no behaviour (what a stub is: PatternDef.Make null) is passed over, in a stack too
            var drop = Patterns.Get("drop"); var make = drop.Make;
            try
            {
                drop.Make = null; drop.Needs = "a tower";
                Assert.IsFalse(drop.Ported, "a stub is not ported");
                var b = new Bout("still").Start("drop");
                Assert.AreEqual(0, b.S.Act.Count, "a stub does not start"); Assert.AreEqual(0, b.S.Field.Count, "and puts nothing in the tank");
                Assert.IsFalse(b.S.TowerUp, "nor the tower");
                b.S.ReadPlayer(b.W.X, b.W.Y, b.Len, 1, 0, Bout.Dt); b.S.Tick(Bout.Dt);   // and a tick with nothing in play is no trouble
                Assert.AreEqual(1, b.S.Sel.Count, "it is still what was picked");
                Assert.AreEqual(2, new Bout("still").Start("charge", "drop", "gaze").S.Act.Count, "a stub in a stack is passed over");
            }
            finally { drop.Make = make; drop.Needs = null; }
        }

        [Test]
        public void ASpeciesTheTankDoesNotHave_IsPassedOver()
        {
            var b = new Bout("still"); b.Stage.Missing = "strike-lance";
            b.Start("charge", "gaze");
            Assert.AreEqual(1, b.S.Act.Count, "the Charge has no Strike Lance to carry it"); Assert.AreEqual("gaze", b.S.Act[0].Def.Id, "the Gaze plays");
            var c = new Bout("still"); c.Stage.Missing = "leech";
            c.Start("adds").Seconds(10);
            Assert.AreEqual(0, c.R.Extra.Count, "no leeches to bud: the jelly drifts on"); Assert.AreEqual(1, c.S.Field.Count, "alone");
        }

        // ---- the player as the patterns read it ----

        [Test]
        public void Player_MovingAndTheLead()
        {
            var p = new PlayerState(); p.Reset(1000, 1000, Bout.WebLen);
            Assert.AreEqual(Bout.WebLen / 50, p.U0, 1e-12, "u0: a fiftieth of its length"); Assert.AreEqual(Bout.WebLen * 0.22, p.R, 1e-12, "its circle: 0.22 of its length");
            Assert.IsFalse(p.Moving, "at rest");
            double x = 1000;
            for (int i = 0; i < 120; i++) { x += 185.0 / 60; p.Read(x, 1000, Bout.WebLen, 1, 0, 1.0 / 60); }
            Assert.IsTrue(p.Moving, "walking"); Assert.AreEqual(185.0, p.Spd, 0.01, "its speed"); Assert.AreEqual(1.0, p.Vx, 1e-6, "its way");
            Assert.AreEqual(185.0, p.Walk, 185 * 0.06, "its walk, over the last second or so");
            int ticks = 0; while (p.Moving) { p.Read(x, 1000, Bout.WebLen, 1, 0, 1.0 / 60); ticks++; }
            Assert.IsTrue(ticks > 5 && ticks < 20, "standing still reads as still in about a fifth of a second (" + ticks + " ticks)");
            // a player half as long: the threshold is half as fast
            var small = new PlayerState(); small.Reset(0, 0, Bout.WebLen / 2); double sx = 0;
            for (int i = 0; i < 120; i++) { sx += 30.0 / 60; small.Read(sx, 0, Bout.WebLen / 2, 1, 0, 1.0 / 60); }
            Assert.IsTrue(small.Moving, "30 a second is moving for a player half the Maw's length (the page's 40, halved)");
        }

        // ---- marks above the floor ----

        [Test]
        public void Marks_Lift_RaisesWhatIsDrawnWhileItIsSet_AndADomeIsRingsAndRibs()
        {
            var m = new MarkList();
            m.Ring(MarkTint.Ink, 0, 0, 10);
            m.Lift = 7; m.Ring(MarkTint.Amber, 0, 0, 10); m.Disc(MarkTint.Red, 0, 0, 5); m.Seg3(MarkTint.Ink, 0, 0, 1, 2, 2, 3);
            m.Lift = 0; m.Seg(MarkTint.Ink, 0, 0, 1, 1);
            Assert.AreEqual(0.0, m.Items[0].H, 0, "on the floor"); Assert.AreEqual(7.0, m.Items[1].H, 0, "raised"); Assert.AreEqual(7.0, m.Items[2].H, 0, "a fill too");
            Assert.AreEqual(0.0, m.Items[3].H, 0, "a Seg3 carries its own two heights"); Assert.AreEqual(1.0, m.Items[3].C, 0, "(the first)"); Assert.AreEqual(3.0, m.Items[3].D, 0, "(the second)");
            Assert.AreEqual(0.0, m.Items[4].H, 0, "and back on the floor");
            m.Lift = 5; m.Clear();
            Assert.AreEqual(0.0, m.Lift, 0, "a new tick starts on the floor");
            m.Dome(MarkTint.Amber, 100, 200, 40, 12);
            Assert.AreEqual(4, m.CountOf(MarkShape.Arc), "four rings"); Assert.AreEqual(24, m.CountOf(MarkShape.Seg3), "six ribs of four");
            for (int i = 0; i < 4; i++)
            {
                double a = i / 4.0 * Math.PI / 2.0;
                Assert.AreEqual(12 * Math.Sin(a), m.Items[i].H, 1e-12, "ring " + i + " stands so high"); Assert.AreEqual(40 * Math.Cos(a), m.Items[i].A, 1e-12, "and is so wide");
            }
            Assert.AreEqual(0.0, m.Lift, 0, "the lift is put back");
            MarkCmd rib = m.Items[4 + 3];
            Assert.AreEqual(12 * Math.Sin(3 / 4.0 * Math.PI / 2), rib.C, 1e-12, "a rib's last piece starts at the top ring"); Assert.AreEqual(12.0, rib.D, 1e-12, "and ends at the dome's top");
            Assert.AreEqual(100.0, rib.A, 1e-9, "over its middle (x)"); Assert.AreEqual(200.0, rib.B, 1e-9, "(y)");
        }

        [Test]
        public void Marks_Expand_IsThePagesLines()
        {
            var m = new MarkList(); int n = 0, faint = 0; double high = 0;
            MarkList.Line line = (t, f, x0, y0, h0, x1, y1, h1) => { n++; if (f) faint++; high += h0 + h1; };
            m.Ring(MarkTint.Ink, 0, 0, 10); m.Expand(line);
            Assert.AreEqual(70, n, "a ring is 70 pieces (one every 0.09 rad)");
            m.Clear(); n = 0; m.Ring(MarkTint.Ink, 0, 0, 10, true); m.Expand(line);
            Assert.AreEqual(35, n, "dashed: every other one");
            m.Clear(); n = 0; m.Arc(MarkTint.Amber, 0, 0, 10, 0, 0.1); m.Expand(line);
            Assert.AreEqual(4, n, "an arc is never fewer than four");
            m.Clear(); n = 0; faint = 0; m.Lane(MarkTint.Amber, 0, 0, 0, 100, 10); m.Expand(line);
            Assert.AreEqual(3 + 6, n, "a lane: two sides, the far end, and a hatch every 1.6 half-widths"); Assert.AreEqual(6, faint, "the hatching in the faint colour");
            m.Clear(); n = 0; faint = 0; m.Lane(MarkTint.Ink, 0, 0, 0, 100, 10); m.Expand(line);
            Assert.AreEqual(3, n, "ink has no faint twin: no hatching");
            m.Clear(); n = 0; faint = 0; m.Disc(MarkTint.Red, 0, 0, 10); m.Expand(line);
            Assert.AreEqual(15, n, "a disc is fifteen lines"); Assert.AreEqual(15, faint, "all faint");
            m.Clear(); n = 0; m.Fan(MarkTint.Red, 0, 0, 10, 0, 1, 16); m.Thick(MarkTint.Red, 0, 0, 5, 5, 1); m.Head(MarkTint.Red, 0, 0, 0, 3); m.Cross(MarkTint.Amber, 0, 0, 2); m.Expand(line);
            Assert.AreEqual(17 + 3 + 2 + 2, n, "a fan of n is n + 1 spokes, a thick line three, an arrow head two, a cross two");
            m.Clear(); n = 0; high = 0; m.Lift = 4; m.Ring(MarkTint.Ink, 0, 0, 10); m.Seg3(MarkTint.Ink, 0, 0, 1, 1, 1, 2); m.Expand(line);
            Assert.AreEqual(70 * 8 + 3, high, 1e-9, "every end at its height: the lift for a ring, its own two for a Seg3");
        }

        // ---- a hanging chain ----

        [Test]
        public void Hang3_AChainOfLinksItsOwnLength_FallsToTheFloorAndNoFurther()
        {
            var b = new Bout("still").Start("drop"); var r = b.R; var q = r.B; double td = b.Stage.TankDepth, Ls = q.BodyLen / (Guest.K - 1), floor = PatternRunner.ZB * td;
            // held by its head just above the floor, it hangs straight down to it and the rest lies along the floor
            for (int i = 0; i < 200; i++) r.Hang3(q, 500, 600, floor - 3 * Ls, 700, 1 / 60.0);
            Assert.AreEqual(500.0, q.X, 0, "the guest is where its head is"); Assert.AreEqual(600.0, q.Y, 0, "(y)");
            Assert.AreEqual((floor - 3 * Ls) / td, q.Pts[2], 1e-6, "the head's depth as a share of the tank's");
            for (int i = 1; i < Guest.K; i++)
            {
                double dx = (double)q.P3[i * 3] - q.P3[i * 3 - 3], dy = (double)q.P3[i * 3 + 1] - q.P3[i * 3 - 2], dz = (double)q.P3[i * 3 + 2] - q.P3[i * 3 - 1];
                Assert.LessOrEqual(Math.Sqrt(dx * dx + dy * dy + dz * dz), Ls + 1e-3, "link " + i + " is no longer than a link");
                Assert.LessOrEqual(q.P3[i * 3 + 2], floor + 1e-3, "point " + i + " is not through the floor");
            }
            Assert.AreEqual(floor, q.P3[5 * 3 + 2], 0.1, "a few links down it reaches the floor");
            Assert.AreEqual(floor, q.P3[(Guest.K - 1) * 3 + 2], 1e-2, "and its tail lies on it");
            // a wind blows the tail more than the head
            double x1 = q.P3[3], xT = q.P3[(Guest.K - 1) * 3];
            for (int i = 0; i < 30; i++) r.Hang3(q, 500, 600, floor - 12 * Ls, 0, 1 / 60.0, 900, 0);
            Assert.Greater(q.P3[(Guest.K - 1) * 3] - xT, q.P3[3] - x1, "the wind carries the tail further than the neck");
        }

        // ---- plants ----

        [Test]
        public void Plants_AreStoodByRole_OneDrawOfChanceEach_AndGoWithTheFight()
        {
            var b = new Bout("still"); var S = b.S; int draws = 0; S.Random = () => { draws++; return 0.25; };
            S.Start(Patterns.IndexOf("gaze"));
            Assert.AreEqual(0, S.Plants.Count, "the Gaze stands no plants");
            int v0 = S.PlantsVersion; draws = 0;
            var p = S.PlantAt("fern", 4, 1000, 900);
            Assert.AreEqual(1, draws, "one draw: how tall");
            Assert.AreEqual(40 * S.U0 * (0.85 + 0.3 * 0.25), p.Tall, 1e-9, "a fern is 40 px, 0.85 to 1.15 of it");
            Assert.AreEqual("grown-swordfern", p.Role.Preset, "grown from the sword fern recipe"); Assert.AreEqual(4 % 3, p.Seed, "the fourth of three seeds is the second");
            Assert.AreEqual(1 + 101, PlantRole.SeedOf(1), "the page's seed for a role's second recipe");
            Assert.AreEqual((1000 * 0.013 + 900 * 0.007) % 6.283, p.Phase, 1e-12, "its sway starts where the page's does");
            Assert.AreEqual(0, p.Index, "its place in the list"); Assert.AreNotEqual(v0, S.PlantsVersion, "the list has changed");
            Assert.IsNull(S.PlantAt("oak", 0, 0, 0), "no such role");
            Assert.AreEqual(6, PlantRole.All.Length, "the page's six roles");
            int v1 = S.PlantsVersion;
            S.Start(Patterns.IndexOf("gaze"));
            Assert.AreEqual(0, S.Plants.Count, "a new fight clears them"); Assert.AreNotEqual(v1, S.PlantsVersion, "and says so");
        }

        [Test]
        public void Plants_APushBendsOne_AndItSpringsBack_AndWhatPassesWashesIt()
        {
            var b = new Bout("still").Start("gaze"); var S = b.S;
            var far = S.PlantAt("grass", 0, S.Centre - 600, S.Centre - 600);     // out of everything's reach
            far.Push(2400 / 60.0, 0);
            double most = 0;
            for (int i = 0; i < 30; i++) { b.Step(); most = Math.Max(most, far.Bx); }
            Assert.Greater(most, 3, "a push bends it over (" + most.ToString("0.0") + " thousandths of its height)");
            Assert.AreEqual(0.0, far.By, 1e-9, "the way it was pushed");
            bool back = false; for (int i = 0; i < 120; i++) { b.Step(); if (far.Bx < 0) back = true; }
            Assert.IsTrue(back, "it swings back past upright");
            b.Seconds(6);
            Assert.Less(Math.Abs(far.Bx), 0.05, "and comes to rest");
            // the wash of a walker: a plant beside its path leans the way it walks
            var c = new Bout("line").Start("gaze"); var near = c.S.PlantAt("fern", 0, c.S.Centre, c.S.Centre + 40);
            double lean = 0; for (int i = 0; i < 200; i++) { c.Step(); if (Math.Abs(near.Bx) > Math.Abs(lean)) lean = near.Bx; }
            Assert.Greater(lean, 1, "it leans along the walker's way as it passes (+x)");
            Assert.Less(Math.Abs(c.S.PlantAt("fern", 0, c.S.Centre, c.S.Centre + 900).Bx), 1e-9, "one far from the path does not");
        }
    }
}
