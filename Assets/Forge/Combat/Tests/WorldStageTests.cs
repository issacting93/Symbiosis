// The patterns in a real tank: a Forge.Sim World made from the project's own data (Assets/Forge/Data: the food web and the
// species files), stepped as TankView steps it, with the patterns' guests in it. These need the data: the environment variable
// FORGE_DATA if set, else Assets/Forge/Data under the working directory; without it they are skipped.
//
// What they hold: a guest is a real creature of the right species and length; after every tick its row is exactly what the
// pattern said, whatever the tank's own steering made of it in the step before (so a fight in a tank is the same fight as on a
// DryStage, hit for hit); nothing in the tank bites on its own; everything a fight put in leaves with it; and the player's
// creature stands when let go.
using System;
using System.Collections.Generic;
using System.IO;
using Forge.Sim;
using NUnit.Framework;

namespace Forge.Combat.Tests
{
    public class WorldStageTests
    {
        static EcologyData data;

        static EcologyData Data()
        {
            if (data != null) return data;
            string dir = Environment.GetEnvironmentVariable("FORGE_DATA");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine("Assets", "Forge", "Data");
            string web = Path.Combine(Path.Combine(dir, "ecology"), "foodweb.json");
            if (!File.Exists(web)) Assert.Ignore("the tank's data is not at " + Path.GetFullPath(dir) + " (set FORGE_DATA)");
            data = EcologyData.FromJson(File.ReadAllText(web), key => File.ReadAllText(Path.Combine(Path.Combine(dir, "species"), key + ".json")));
            return data;
        }

        const int K = Guest.K;

        sealed class Tank
        {
            public World W; public WorldStage Stage; public CombatSession S; public Walker Walk; public int Tick;
            public readonly List<int> HitTicks = new List<int>();
            public Tank(string walker, double pace = CombatSession.MawPace, double size = 1.0, bool fixedRandom = true)
            {
                var d = Data();
                W = new World(d, TankConfig.Combat(560), 7);
                Stage = new WorldStage(W, d.Keys); Stage.NoBitesOfItsOwn();
                S = new CombatSession(Stage, 1) { Pace = pace, Size = size, RestartOnFall = false };
                if (fixedRandom) S.Random = () => 0.5;
                Walk = new Walker(walker, W.Config.W / 2, Bout.WebLen / 50.0);
                S.P.Reset(Walk.X, Walk.Y, Bout.WebLen, 1, 0);
                S.Hit += h => HitTicks.Add(Tick);
            }
            public Tank Start(params string[] ids) { var sel = new List<int>(); foreach (string id in ids) sel.Add(Patterns.IndexOf(id)); S.Start(sel); return this; }
            public void Step()
            {
                Walk.Step(Bout.Dt);
                W.Step(Bout.Dt);
                S.ReadPlayer(Walk.X, Walk.Y, Bout.WebLen, Walk.Hx, Walk.Hy, Bout.Dt);
                S.Tick(Bout.Dt);
                Tick++;
            }
            public Tank Seconds(double s) { int n = (int)Math.Round(s / Bout.Dt); for (int i = 0; i < n; i++) Step(); return this; }
        }

        [Test]
        public void AGuestIsACreatureOfTheTank_TheRightKindAndLength()
        {
            var t = new Tank("still").Start("charge"); var q = t.S.Act[0].B; var w = t.W; var r = w.R;
            Assert.AreEqual(1, w.N, "one creature in the tank");
            Assert.IsTrue(w.IsAlive(q.Slot, q.Id), "the guest is alive in it");
            Assert.AreEqual("strike-lance", Data().Keys[r.Species[q.Slot]], "a Strike Lance");
            Assert.AreEqual(50 * t.S.U0, w.BodyLength(q.Slot), 1e-6, "50 px long");
            Assert.AreEqual(q.BodyLen, w.BodyLength(q.Slot), 1e-9, "the guest knows its length");
            Assert.AreEqual(1, (int)r.NoRespawn[q.Slot], "not born again"); Assert.AreEqual(1.0, r.DarkRoll[q.Slot], 0, "never a shadow fish");
            Assert.IsTrue((r.Cf[q.Slot] & CreatureFlags.Guest) != 0, "flagged a guest");
            Assert.AreEqual(0, w.CatchMode, "the tank's own bites are off");
            var big = new Tank("still", CombatSession.MawPace, 2.5).Start("charge");
            Assert.AreEqual(50 * big.S.U0 * 2.5, big.W.BodyLength(big.S.Act[0].B.Slot), 1e-6, "at 2.5x it is 2.5 times as long");
        }

        [Test]
        public void ThePatternHasTheLastWord_OnEveryRowEveryTick()
        {
            var t = new Tank("eight").Start("rage"); var q = t.S.Act[0].B; var r = t.W.R; const int K = Guest.K;
            for (int n = 0; n < 600; n++)
            {
                t.Step();
                int s = q.Slot;
                Assert.AreEqual(q.X, r.X[s], 1e-3, "x at tick " + n); Assert.AreEqual(q.Y, r.Y[s], 1e-3, "y"); Assert.AreEqual(q.Ang, r.Ang[s], 0, "heading");
                Assert.AreEqual(Math.Max(1.0, q.Sp * t.S.Pace / t.S.G), Math.Sqrt(r.Vx[s] * r.Vx[s] + r.Vy[s] * r.Vy[s]), 1e-9, "its speed as the tank sees it: the pattern's, at the pattern's clock");
                Assert.AreEqual(-1, r.Target[s], "the tank's own hunt is taken away"); Assert.AreEqual(9.0, r.Cool[s], 0, "and its dash");
                Assert.AreEqual(0.9, r.Z[s], 0, "on the floor the fight is on");
                for (int i = 0; i < K * 2; i++) Assert.AreEqual(q.Chain[i], r.Chain[s * K * 2 + i], 0, "spine " + i);
                Assert.AreEqual((float)(0.9 * t.W.TankDepth), r.Cz[s * K + K - 1], 0, "the spine's depth");
            }
        }

        // the same walker, the same chance: a fight in a tank is the fight on a DryStage
        static void SameAsDry(string id, string walker, double seconds)
        {
            var t = new Tank(walker).Start(id); var b = new Bout(walker).Start(id);
            int n = (int)(seconds / Bout.Dt); double worst = 0;
            for (int i = 0; i < n; i++)
            {
                t.Step(); b.Step();
                var q = t.S.Act[0].B; var e = b.R.B;
                double d = Math.Sqrt((q.X - e.X) * (q.X - e.X) + (q.Y - e.Y) * (q.Y - e.Y)); if (d > worst) worst = d;
                Assert.LessOrEqual(d, 1e-6, id + ": the creature in the tank is where it is with no tank, at tick " + i);
                Assert.AreEqual(b.R.Phase.Id, t.S.Act[0].Phase.Id, id + ": the same phase at tick " + i);
            }
            Assert.AreEqual(b.HitTicks.Count, t.HitTicks.Count, id + ": hits");
            for (int i = 0; i < b.HitTicks.Count; i++) Assert.AreEqual(b.HitTicks[i], t.HitTicks[i], id + ": hit " + i + " on the same tick");
            Assert.AreEqual(b.S.Field.Count, t.S.Field.Count, id + ": creatures in the field");
        }

        [Test] public void InATank_Charge_IsTheSameFight() { SameAsDry("charge", "eight", 25); }
        [Test] public void InATank_Rage_IsTheSameFight() { SameAsDry("rage", "eight", 25); }
        [Test] public void InATank_Slam_IsTheSameFight() { SameAsDry("slam", "eight", 25); }
        [Test] public void InATank_Spit_IsTheSameFight() { SameAsDry("spit", "still", 15); }
        [Test] public void InATank_Pack_IsTheSameFight() { SameAsDry("pack", "eight", 25); }
        [Test] public void InATank_Blink_IsTheSameFight() { SameAsDry("blink", "still", 15); }
        [Test] public void InATank_Sweep_IsTheSameFight() { SameAsDry("sweep", "eight", 25); }
        [Test] public void InATank_Adds_IsTheSameFight() { SameAsDry("adds", "eight", 25); }
        [Test] public void InATank_Dead_IsTheSameFight() { SameAsDry("dead", "eight", 25); }
        [Test] public void InATank_Gaze_IsTheSameFight() { SameAsDry("gaze", "eight", 25); }
        [Test] public void InATank_Bait_IsTheSameFight() { SameAsDry("bait", "eight", 25); }
        [Test] public void InATank_Alarm_IsTheSameFight() { SameAsDry("alarm", "eight", 25); }
        [Test] public void InATank_Thief_IsTheSameFight() { SameAsDry("thief", "eight", 25); }
        [Test] public void InATank_Under_IsTheSameFight() { SameAsDry("under", "eight", 25); }
        [Test] public void InATank_Plant_IsTheSameFight() { SameAsDry("plant", "still", 20); }
        [Test] public void InATank_Drop_IsTheSameFight() { SameAsDry("drop", "still", 20); }
        [Test] public void InATank_Cloak_IsTheSameFight() { SameAsDry("cloak", "eight", 25); }

        // ---- a body in depth, the tower, a hidden guest: what reaches the tank's rows ----

        [Test]
        public void ABodyLaidOutPointByPoint_IsWrittenWithADepthForEveryPoint()
        {
            var t = new Tank("still").Start("drop"); var q = t.S.Act[0].B; var w = t.W; var r = w.R; int s = q.Slot; double td = w.TankDepth;
            t.Seconds(1);
            Assert.IsNotNull(q.Pts, "the vampire hangs: laid out point by point");
            for (int i = 0; i < K; i++)
            {
                Assert.AreEqual(q.Pts[i * 3], r.Chain[s * K * 2 + i * 2], 0, "spine " + i + " x"); Assert.AreEqual(q.Pts[i * 3 + 1], r.Chain[s * K * 2 + i * 2 + 1], 0, "spine " + i + " y");
                Assert.AreEqual((float)(q.Pts[i * 3 + 2] * td), r.Cz[s * K + i], 0, "spine " + i + ": its own depth");
            }
            Assert.Greater(r.Cz[s * K + K - 1] - r.Cz[s * K], 0.5 * q.BodyLen, "the tail hangs most of a body's length below the head");
            Assert.AreEqual((double)q.Pts[2], r.Z[s], 0, "the row's depth is its head's"); Assert.AreEqual(r.Z[s], r.ZGoal[s], 0, "and it is not on its way anywhere else");
            Assert.AreEqual((double)q.Pts[0], r.X[s], 0, "the row is where its head is (x)"); Assert.AreEqual((double)q.Pts[1], r.Y[s], 0, "(y)");
            Assert.AreEqual(2.4, r.Tuck[s], 0, "and it looks as the pattern says (wings folded)");
            // a guest with no Pts is laid flat at one depth, as before
            var p = new Tank("still").Start("plant"); var g = p.S.Act[0].B; int ps = g.Slot;
            Assert.AreEqual((float)(0.985 * td), p.W.R.Cz[ps * K + K - 1], 0, "the wyrm's foot on the floor");
            Assert.Less(p.W.R.Cz[ps * K], 0.3 * td, "its head high above it");
            while (!p.S.Act[0].In("go")) p.Step();
            p.Step();
            Assert.IsNull(g.Pts, "slithering: flat");
            for (int i = 0; i < K; i++) Assert.AreEqual((float)(0.9 * td), p.W.R.Cz[ps * K + i], 0, "every point at the depth the fight is on (" + i + ")");
            Assert.AreEqual(0.9, p.W.R.Z[ps], 0, "and the row too");
        }

        [Test]
        public void TheTower_IsASolidOfTheTank_AndCreaturesKeepOutOfIt()
        {
            var t = new Tank("still"); var w = t.W;
            Assert.AreEqual(0, w.NSolids, "an empty combat tank has no solids");
            t.Start("drop");
            Assert.AreEqual(1, w.NSolids, "the tower");
            Assert.AreEqual(t.S.TowerX, w.Solids[0], 0, "x"); Assert.AreEqual(t.S.TowerY, w.Solids[1], 0, "y"); Assert.AreEqual(0.0, w.Solids[6], 0, "a post, not a wall");
            Assert.AreEqual(CombatSession.TowerRadius, w.Solids[7], 0, "55 across"); Assert.AreEqual(CombatSession.TowerTop, w.Solids[8], 0, "its top at depth 0.15");
            // a creature of the tank's own, set down inside it on the floor, is put out
            int sp = Data().IndexOf("dragon"), s = w.Spawn(sp, t.S.TowerX + 5, t.S.TowerY + 3, 0.9);
            for (int i = 0; i < 30; i++) t.Step();
            var r = w.R;
            Assert.GreaterOrEqual(Math.Sqrt(Math.Pow(r.X[s] - t.S.TowerX, 2) + Math.Pow(r.Y[s] - t.S.TowerY, 2)), CombatSession.TowerRadius - 1e-6, "it cannot stand inside the tower");
            w.R.NoRespawn[s] = 1; w.Kill(s);
            t.S.Start(Patterns.IndexOf("gaze"));
            Assert.AreEqual(0, w.NSolids, "the tower goes when no pattern in play hangs from it");
            t.S.TowerAlways = true; t.S.Start(Patterns.IndexOf("gaze"));
            Assert.AreEqual(1, w.NSolids, "and stands through every fight when asked to, as on the page");
            t.S.Close();
            Assert.AreEqual(0, w.NSolids, "closing the fight leaves the tank as it was");
        }

        [Test]
        public void AHiddenGuest_IsSetAsideInTheTank_ButNotInTheFight()
        {
            var t = new Tank("eight").Start("under"); var q = t.S.Act[0].B; var w = t.W; var r = w.R; int s = q.Slot;
            t.Seconds(2);
            Assert.IsTrue(q.Hidden, "under the floor");
            Assert.AreEqual(0.0, r.Fade[s], 0, "drawn at nothing");
            Assert.AreEqual(w.Config.W * WorldStage.ParkAt, r.X[s], 1e-3, "its row waits in a corner of the tank (x)"); Assert.AreEqual(w.Config.H * WorldStage.ParkAt, r.Y[s], 1e-3, "(y)");
            Assert.Less(Math.Sqrt(Math.Pow(q.X - t.S.Centre, 2) + Math.Pow(q.Y - t.S.Centre, 2)), t.S.Arena * 1.3, "while the pattern has it in the arena, under the player");
            Assert.Greater(Math.Sqrt(Math.Pow(r.X[s] - t.S.P.X, 2) + Math.Pow(r.Y[s] - t.S.P.Y, 2)), t.S.Arena, "far from anything it could shove");
            while (!t.S.Act[0].In("breach")) t.Step();
            t.Step();
            Assert.IsFalse(q.Hidden, "it breaches");
            Assert.AreEqual((double)q.Chain[0], r.X[s], 0, "and its row is back where the pattern has it (x)"); Assert.AreEqual((double)q.Chain[1], r.Y[s], 0, "(y)");
            Assert.AreEqual(1.0, r.Fade[s], 0, "at full");
        }

        [Test]
        public void EveryPattern_RunsInATank_AndLeavesNothingBehind()
        {
            foreach (var def in Patterns.All)
            {
                if (!def.Ported) continue;
                foreach (double size in new[] { 1.0, 2.5 })
                {
                    var t = new Tank("eight", CombatSession.ClipPace, size, false).Start(def.Id); var w = t.W; var r = w.R;
                    Assert.AreEqual(1, t.S.Act.Count, def.Id + ": it plays (the tank has a '" + def.SpeciesKey + "')");
                    for (int n = 0; n < 60 * 20; n++)
                    {
                        t.Step();
                        int alive = 0;
                        foreach (var g in t.S.Field) { if (w.IsAlive(g.Slot, g.Id)) alive++; }
                        int living = 0;
                        for (int p = 0; p < w.N; p++) if ((r.Skip[w.Ord[p]] & SkipBits.Dead) == 0) living++;   // one that died this tick leaves the list at the next step
                        Assert.AreEqual(alive, living, def.Id + ": the tank holds the field's creatures and nothing else, at tick " + n);
                        for (int p = 0; p < w.N; p++)
                        {
                            int s = w.Ord[p];
                            Assert.IsFalse(double.IsNaN(r.X[s]) || double.IsNaN(r.Y[s]) || double.IsNaN(r.Ang[s]) || double.IsNaN(r.Vx[s]) || double.IsInfinity(r.X[s]), def.Id + ": a creature's row is a number");
                            Assert.IsFalse((r.Skip[s] & SkipBits.Caught) != 0 || r.Holding[s] != -1, def.Id + ": nothing in the tank has bitten anything");
                        }
                    }
                    for (int i = 0; i < w.EventCount; i++)
                        Assert.IsTrue(w.Events[i].Kind == EcoEventKind.Born || w.Events[i].Kind == EcoEventKind.Died || w.Events[i].Kind == EcoEventKind.Removed, def.Id + ": only births and the patterns' own deaths: " + w.Events[i].Kind);
                    t.S.End();
                    w.Step(Bout.Dt);
                    Assert.AreEqual(0, w.N, def.Id + ": everything it put in the tank has left"); Assert.AreEqual(0, w.NPending, def.Id + ": and nothing waits to be born again");
                }
            }
        }

        // the hand on the player's creature, as Forge.Tank.TankPlayer.Hand writes it at the start of each step
        sealed class Hand : NoHost
        {
            public int Slot; public double X, Y;
            public override void Sync(World world) { var r = world.R; r.Cf[Slot] |= CreatureFlags.Steer; r.Cf[Slot] &= ~CreatureFlags.Keep; r.SteerX[Slot] = X; r.SteerY[Slot] = Y; }
        }

        // CombatArena's own loop, without Unity: the stick is filtered (the autopilot, the arena's edge, the lunge's root), the tank steps
        // with the hand on the player's creature, the creature is kept on the floor and read, the patterns tick
        static string Loop(string id, double seconds, out int hits, out double walked, out CombatSession session)
        {
            var d = Data();
            var w = new World(d, TankConfig.Combat(560), 7); var stage = new WorldStage(w, d.Keys); stage.NoBitesOfItsOwn();
            var hand = new Hand(); w.Host = hand;
            int slot = w.Spawn(d.IndexOf("dragon"), w.Config.W / 2, w.Config.H / 2, 0.5);
            hand.Slot = slot; stage.TakeInHand(slot, Bout.WebLen); stage.KeepOnFloor(slot);
            var s = new CombatSession(stage, 11) { RestartOnFall = false };
            var r = w.R;
            s.P.Reset(r.X[slot], r.Y[slot], w.BodyLength(slot), Math.Cos(r.Ang[slot]), Math.Sin(r.Ang[slot]));
            s.Start(Patterns.IndexOf(id));
            hits = 0; walked = 0; int n = (int)(seconds / Bout.Dt); string trouble = null;
            double px = r.X[slot], py = r.Y[slot];
            for (int i = 0; i < n; i++)
            {
                double mx = 0, my = 0; s.Steer(true, Bout.Dt, ref mx, ref my);
                hand.X = mx; hand.Y = my;
                w.Step(Bout.Dt);
                stage.KeepOnFloor(slot);
                s.ReadPlayer(r.X[slot], r.Y[slot], w.BodyLength(slot), Math.Cos(r.Ang[slot]), Math.Sin(r.Ang[slot]), Bout.Dt);
                s.Tick(Bout.Dt);
                walked += Math.Sqrt((r.X[slot] - px) * (r.X[slot] - px) + (r.Y[slot] - py) * (r.Y[slot] - py)); px = r.X[slot]; py = r.Y[slot];
                if (double.IsNaN(px) || double.IsNaN(py)) { trouble = "the player's place is not a number at tick " + i; break; }
                if (!w.IsAlive(slot, r.Id[slot])) { trouble = "the player's creature died at tick " + i; break; }
                if (Math.Sqrt((px - s.Centre) * (px - s.Centre) + (py - s.Centre) * (py - s.Centre)) > s.Arena * 1.3) { trouble = "the autopilot left the arena at tick " + i; break; }
            }
            hits = s.Player.Hits; session = s;
            return trouble;
        }

        [Test]
        public void TheArenasLoop_AutopilotInARealTank_EveryPattern()
        {
            foreach (var def in Patterns.All)
            {
                if (!def.Ported) continue;
                int hits; double walked; CombatSession s;
                string trouble = Loop(def.Id, 60, out hits, out walked, out s);
                Assert.IsNull(trouble, def.Id + ": " + trouble);
                Assert.AreEqual(1, s.Act.Count, def.Id + ": it plays");
                Assert.Greater(walked, 1500, def.Id + ": the autopilot walked (" + walked.ToString("0") + " tank units in a minute)");
                Assert.Greater(s.Act[0].Timeline.Count + s.Act[0].Hits + s.Act[0].Extra.Count, 1, def.Id + ": and the pattern did something");
            }
        }

        [Test]
        public void TheArenasLoop_TheAutopilotAnswersTheGaze()
        {
            // "Auto shows the crossing": with a real creature under the hand (it takes a moment to stop) the eye still never catches it
            int hits; double walked; CombatSession s;
            Assert.IsNull(Loop("gaze", 120, out hits, out walked, out s), "no trouble");
            Assert.AreEqual(0, hits, "hits on the autopilot in two minutes of the Gaze");
            Assert.Greater(walked, 3000, "and it kept crossing");
        }

        [Test]
        public void Food_LosesItsDodge_AndAHiddenGuestIsNotDrawn()
        {
            var t = new Tank("still").Start("adds"); var w = t.W; var r = w.R;
            t.Seconds(6);
            var leech = t.S.Act[0].Extra[0]; int sp = r.Species[leech.Slot];
            Assert.AreEqual("leech", Data().Keys[sp], "a Studded Leech");
            Assert.IsTrue(r.Bid[leech.Slot] != sp, "it has a behaviour of its own");
            Assert.AreEqual(0.0, w.Beh[r.Bid[leech.Slot], BehaviourTable.Flee], 0, "with no dodge");
            Assert.AreEqual(16 * t.S.U0, w.BodyLength(leech.Slot), 1e-6, "16 px long");
            Assert.AreEqual(1.0, r.Alert[leech.Slot], 0, "and it looks as the pattern says (alert)");
            var b = new Tank("still").Start("blink"); var q = b.S.Act[0].B;
            while (!b.S.Act[0].In("gone")) b.Step();
            b.Step();
            Assert.IsTrue(q.Hidden, "the Rogue is gone"); Assert.AreEqual(0.0, b.W.R.Fade[q.Slot], 0, "and drawn at nothing");
            while (!b.S.Act[0].In("bite")) b.Step();
            b.Step();
            Assert.AreEqual(1.0, b.W.R.Fade[q.Slot], 0, "back at full when it bites");
        }

        [Test]
        public void ThePlayersCreature_WalksWhenSent_StandsWhenLetGo_OnTheFloor()
        {
            var d = Data();
            foreach (string key in new[] { "dragon", "hunter", "koi" })
            {
                var w = new World(d, TankConfig.Combat(560), 7); var stage = new WorldStage(w, d.Keys); var r = w.R;
                int s = w.Spawn(d.IndexOf(key), 1120, 1120, 0.5);
                stage.TakeInHand(s, Bout.WebLen);
                Assert.AreEqual(Bout.WebLen, w.BodyLength(s), 1e-6, key + ": as long as the web's Maw");
                var p = new PlayerState(); p.Reset(r.X[s], r.Y[s], w.BodyLength(s));
                double x0 = 0;
                for (int i = 0; i < 240; i++)
                {
                    r.Cf[s] |= CreatureFlags.Steer; r.SteerX[s] = 1; r.SteerY[s] = 0;
                    if (i == 120) x0 = r.X[s];
                    w.Step(Bout.Dt); stage.KeepOnFloor(s); p.Read(r.X[s], r.Y[s], w.BodyLength(s), Math.Cos(r.Ang[s]), Math.Sin(r.Ang[s]), Bout.Dt);
                }
                double speed = (r.X[s] - x0) / 2.0;
                Assert.IsTrue(speed > 51 * p.U0 * 0.7 && speed < 51 * p.U0 * 1.1, key + ": sent, it walks near the web Maw's pace of 51 px/s: " + (speed / p.U0).ToString("0.0") + " px/s");
                Assert.IsTrue(p.Moving, key + ": and reads as moving");
                Assert.AreEqual(0.9, r.Z[s], 0, key + ": on the floor");
                int still = -1;
                for (int i = 0; i < 180; i++)
                {
                    r.Cf[s] |= CreatureFlags.Steer; r.SteerX[s] = 0; r.SteerY[s] = 0;
                    w.Step(Bout.Dt); stage.KeepOnFloor(s); p.Read(r.X[s], r.Y[s], w.BodyLength(s), Math.Cos(r.Ang[s]), Math.Sin(r.Ang[s]), Bout.Dt);
                    if (still < 0 && !p.Moving) still = i;
                }
                Assert.IsTrue(still >= 0 && still < 60, key + ": let go, it reads as standing within a second (" + still + " ticks): the Gaze can be answered");
                Assert.Less(Math.Sqrt(r.Vx[s] * r.Vx[s] + r.Vy[s] * r.Vy[s]), 1.0, key + ": and after three it has stopped");
            }
        }
    }
}
