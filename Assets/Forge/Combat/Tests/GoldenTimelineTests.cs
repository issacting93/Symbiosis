// The patterns against the web page's own. Fixtures/combat-golden.json is games/the-maw/combat/index.html run headless (Chrome,
// Tools~/golden.py): its tick(1/60) called 900 to 1500 times per run with the Maw replaced by a scripted walker (a figure of
// eight at the Maw's pace, standing, or a line) and Math.random fixed at 0.5; 31 runs over the first thirteen patterns (and 15 over
// the four laid out in depth, in combat-golden-depth.json: see CheckDepth), three
// paces, three sizes and five chase styles. Recorded: every change of the pattern's state (q.st) with its tick, the tick of every
// hit, and where the pattern's creature is every fifth tick.
//
// Here the same walker walks, the same pattern runs on a DryStage with its chance fixed at 0.5, and all three must agree: the
// states in the same order at the same ticks, the hits at the same ticks, the creature within Near of where the page had it.
//
// Tolerance. On the machine the fixtures were made on, every state change and every hit falls on the same tick and the creature
// is within 0.01 tank units (the fixture's rounding) for the whole of every run. sin, cos and atan2 can round a last bit another
// way on another machine, and a chase carries that forward until some threshold is crossed a tick apart; so an event may be up to
// EventSlack ticks off, and from the first event that is off at all the creature's place is only held to Far.
using System;
using System.Collections.Generic;
using Forge.Core;
using NUnit.Framework;

namespace Forge.Combat.Tests
{
    public class GoldenTimelineTests
    {
        public const int EventSlack = 2;
        /// <summary>Tank units (the player is 181 long): while every event has been on its tick; and after one was not.</summary>
        public const double Near = 0.05, Far = 60.0;

        static void Check(string id)
        {
            var fx = CombatFixtures.Load("combat-golden.json");
            int runs = 0;
            foreach (var run in fx["runs"].Items)
            {
                if (run["id"].AsString != id) continue;
                runs++;
                string name = id + " / " + run["scen"].AsString + " / pace " + run["pace"].AsDouble + " / size " + run["size"].AsDouble + " / " + run["move"].AsString;
                var b = new Bout(run["scen"].AsString, run["pace"].AsDouble, run["size"].AsDouble, CombatFixtures.Style(run["move"].AsString));
                Assert.AreEqual(run["len"].AsDouble, b.Len, 1e-9, name + ": the player's length");
                b.Start(id);
                Assert.AreEqual(run["u0"].AsDouble, b.S.U0, 1e-12, name + ": u0");
                Assert.AreEqual(run["arena"].AsDouble, b.S.Arena, 1e-9, name + ": the arena");
                int ticks = run["ticks"].AsInt, every = run["every"].AsInt;
                bool webStates = run["sts"].Count > 1 || run["sts"][0][1].AsString.Length > 0;
                var states = new List<KeyValuePair<int, string>>();
                string last = null; bool exact = true; double worst = 0;
                var hits = run["hits"]; int hitAt = 0;
                for (int n = 0; n < ticks; n++)
                {
                    b.Step();
                    string st = b.R.Phase.Id;
                    if (st != last) { states.Add(new KeyValuePair<int, string>(n, st)); last = st; }
                    // a hit that is off its tick loosens the hold on the creature's place from here on
                    while (hitAt < hits.Count && hits[hitAt].AsInt < n) hitAt++;
                    if (b.HitTicks.Count > 0 && b.HitTicks[b.HitTicks.Count - 1] == n && !(hitAt < hits.Count && hits[hitAt].AsInt == n)) exact = false;
                    if (webStates && states.Count <= run["sts"].Count && states[states.Count - 1].Key == n && run["sts"][states.Count - 1][0].AsInt != n) exact = false;
                    if (n % every == 0)
                    {
                        var e = run["b"][n / every];
                        double d = Math.Sqrt(Math.Pow(e[0].AsDouble - b.R.B.X, 2) + Math.Pow(e[1].AsDouble - b.R.B.Y, 2));
                        if (d > worst) worst = d;
                        Assert.LessOrEqual(d, exact ? Near : Far, name + ": the creature at tick " + n + " is " + d.ToString("0.000") + " from where the page has it");
                        if (exact) Assert.AreEqual(run["extra"][n / every].AsInt, b.R.Extra.Count + b.R.Behaviour.InFlight, name + ": how many more creatures (and rings, globs) it keeps, at tick " + n);
                    }
                }
                Assert.AreEqual(hits.Count, b.HitTicks.Count, name + ": hits");
                for (int i = 0; i < hits.Count; i++) Assert.LessOrEqual(Math.Abs(hits[i].AsInt - b.HitTicks[i]), EventSlack, name + ": hit " + i + " at tick " + b.HitTicks[i] + ", the page's at " + hits[i].AsInt);
                if (webStates)
                {
                    var sts = run["sts"];
                    Assert.AreEqual(sts.Count, states.Count, name + ": changes of state");
                    for (int i = 0; i < sts.Count; i++)
                    {
                        Assert.AreEqual(sts[i][1].AsString, states[i].Value, name + ": state " + i);
                        Assert.LessOrEqual(Math.Abs(sts[i][0].AsInt - states[i].Key), EventSlack, name + ": state " + i + " (" + states[i].Value + ") at tick " + states[i].Key + ", the page's at " + sts[i][0].AsInt);
                    }
                }
            }
            Assert.GreaterOrEqual(runs, 2, id + ": golden runs in the fixture");
        }

        /// <summary>The depth of a spine point as a share of the tank's (the fixture rounds it to four places); a spine point's place and a mark's height, tank units.</summary>
        public const double NearDepth = 2e-4, NearPoint = 0.02, NearLift = 0.05;

        // The four whose body is laid out in depth (Fixtures/combat-golden-depth.json, Tools~/golden-depth.py): as Check, and more.
        // Before the fight: the tank's depth, the tower, every plant the pattern stood (where, how tall, which recipe). Every fifth
        // tick while every event has been on its tick: the head and the tail of the body with their depths (the page's q.pts, or
        // that it has none), whether it is hidden, and what the tick drew: how many line segments in ink, amber, red and the two
        // faint colours, and the sum of every line end's height above the floor in ink, amber and red (the raised marks: the dome,
        // the spray, the line down from the tower). The page's clock had already run when the fight began (t0): the wyrm's sway and
        // the vampire's read it.
        static void CheckDepth(string id)
        {
            var fx = CombatFixtures.Load("combat-golden-depth.json");
            int runs = 0, ptsSeen = 0, liftedSeen = 0;
            foreach (var run in fx["runs"].Items)
            {
                if (run["id"].AsString != id) continue;
                runs++;
                string name = id + " / " + run["scen"].AsString + " / pace " + run["pace"].AsDouble + " / size " + run["size"].AsDouble + " / " + run["move"].AsString;
                var b = new Bout(run["scen"].AsString, run["pace"].AsDouble, run["size"].AsDouble, CombatFixtures.Style(run["move"].AsString));
                b.Stage.Advance(run["t0"].AsDouble);
                Assert.AreEqual(run["td"].AsDouble, b.Stage.TankDepth, 1e-9, name + ": the tank's depth");
                b.Start(id);
                Assert.AreEqual(run["u0"].AsDouble, b.S.U0, 1e-12, name + ": u0");
                Assert.AreEqual(run["bodyLen"].AsDouble, b.R.B.BodyLen, 1e-9, name + ": the creature's length");
                Assert.AreEqual(run["twr"][0].AsDouble, b.S.TowerX, 1e-9, name + ": the tower (x)"); Assert.AreEqual(run["twr"][1].AsDouble, b.S.TowerY, 1e-9, name + ": the tower (y)");
                Assert.AreEqual(run["twr"][2].AsDouble, CombatSession.TowerRadius, 0, name + ": the tower's radius"); Assert.AreEqual(run["twr"][3].AsDouble, CombatSession.TowerTop, 0, name + ": the tower's top");
                var plants = run["plants"];
                Assert.AreEqual(plants.Count, b.S.Plants.Count, name + ": plants stood");
                for (int i = 0; i < plants.Count; i++)
                {
                    var p = b.S.Plants[i];
                    Assert.AreEqual(plants[i][0].AsDouble, p.X, 1e-3, name + ": plant " + i + " (x)"); Assert.AreEqual(plants[i][1].AsDouble, p.Y, 1e-3, name + ": plant " + i + " (y)");
                    Assert.AreEqual(plants[i][2].AsDouble, p.Tall, 1e-3, name + ": plant " + i + " is so tall");
                    Assert.AreEqual(plants[i][3].AsString, p.Role.Preset + "-" + p.Seed, name + ": plant " + i + " is this recipe");
                }
                Pts(run["pts0"], b.R.B, name + ": as it enters");
                int ticks = run["ticks"].AsInt, every = run["every"].AsInt;
                var states = new List<KeyValuePair<int, string>>();
                string last = null; bool exact = true;
                var hits = run["hits"]; int hitAt = 0;
                var seg = new int[5]; var lift = new double[3];
                MarkList.Line count = (t, faint, x0, y0, h0, x1, y1, h1) =>
                {
                    if (faint) { if (t != MarkTint.Ink) seg[t == MarkTint.Amber ? 3 : 4]++; return; }
                    seg[(int)t]++; lift[(int)t] += h0 + h1;
                };
                for (int n = 0; n < ticks; n++)
                {
                    b.Step();
                    string st = b.R.Phase.Id;
                    if (st != last) { states.Add(new KeyValuePair<int, string>(n, st)); last = st; }
                    while (hitAt < hits.Count && hits[hitAt].AsInt < n) hitAt++;
                    if (b.HitTicks.Count > 0 && b.HitTicks[b.HitTicks.Count - 1] == n && !(hitAt < hits.Count && hits[hitAt].AsInt == n)) exact = false;
                    if (states.Count <= run["sts"].Count && states[states.Count - 1].Key == n && run["sts"][states.Count - 1][0].AsInt != n) exact = false;
                    if (n % every != 0) continue;
                    int at = n / every; string when = name + ": tick " + n + " (" + st + ")";
                    var e = run["b"][at];
                    double d = Math.Sqrt(Math.Pow(e[0].AsDouble - b.R.B.X, 2) + Math.Pow(e[1].AsDouble - b.R.B.Y, 2));
                    Assert.LessOrEqual(d, exact ? Near : Far, when + ": the creature is " + d.ToString("0.000") + " from where the page has it");
                    if (!exact) continue;
                    if (Pts(run["pts"][at], b.R.B, when)) ptsSeen++;
                    Assert.AreEqual(run["hidden"][at].AsInt != 0, b.R.B.Hidden, when + ": hidden");
                    Array.Clear(seg, 0, 5); Array.Clear(lift, 0, 3);
                    b.S.Marks.Expand(count);
                    var drew = run["drew"][at];
                    string[] colour = { "ink", "amber", "red", "faint amber", "faint red" };
                    for (int c = 0; c < 5; c++) Assert.AreEqual(drew[c].AsInt, seg[c], when + ": line segments drawn in " + colour[c]);
                    for (int c = 0; c < 3; c++) Assert.AreEqual(drew[5 + c].AsDouble, lift[c], NearLift, when + ": how far above the floor the " + colour[c] + " marks stand, in all");
                    if (lift[0] + lift[1] + lift[2] > 1.0) liftedSeen++;
                }
                Assert.AreEqual(hits.Count, b.HitTicks.Count, name + ": hits");
                for (int i = 0; i < hits.Count; i++) Assert.LessOrEqual(Math.Abs(hits[i].AsInt - b.HitTicks[i]), EventSlack, name + ": hit " + i + " at tick " + b.HitTicks[i] + ", the page's at " + hits[i].AsInt);
                var sts = run["sts"];
                Assert.AreEqual(sts.Count, states.Count, name + ": changes of state");
                for (int i = 0; i < sts.Count; i++)
                {
                    Assert.AreEqual(sts[i][1].AsString, states[i].Value, name + ": state " + i);
                    Assert.LessOrEqual(Math.Abs(sts[i][0].AsInt - states[i].Key), EventSlack, name + ": state " + i + " (" + states[i].Value + ") at tick " + states[i].Key + ", the page's at " + sts[i][0].AsInt);
                }
            }
            Assert.GreaterOrEqual(runs, 3, id + ": golden runs in the fixture");
            if (id != "cloak") Assert.Greater(ptsSeen, 20, id + ": samples of a body laid out in depth that were compared");
            if (id == "under" || id == "drop") Assert.Greater(liftedSeen, 5, id + ": samples with marks raised off the floor that were compared");
        }

        /// <summary>The page's q.pts sample (head x, y, depth; tail x, y, depth), or null when the body is laid flat. True: there was one, and it agrees.</summary>
        static bool Pts(JsonNode web, Guest q, string when)
        {
            if (web.IsNull) { Assert.IsNull(q.Pts, when + ": the body is laid flat (no depth per point)"); return false; }
            Assert.IsNotNull(q.Pts, when + ": the body is laid out point by point");
            // the one tick the False Plant starts to rise, the page's new q.pts is still all zeros (a body at the tank's corner for a
            // frame); the port lays it as it lies instead (Batch3.cs PlantRun). The only place the two are meant to differ.
            if (web[0].AsDouble == 0 && web[1].AsDouble == 0 && web[3].AsDouble == 0 && web[4].AsDouble == 0) return false;
            const int T = (Guest.K - 1) * 3;
            Assert.AreEqual(web[0].AsDouble, q.Pts[0], NearPoint, when + ": head x"); Assert.AreEqual(web[1].AsDouble, q.Pts[1], NearPoint, when + ": head y"); Assert.AreEqual(web[2].AsDouble, q.Pts[2], NearDepth, when + ": the head's depth");
            Assert.AreEqual(web[3].AsDouble, q.Pts[T], NearPoint, when + ": tail x"); Assert.AreEqual(web[4].AsDouble, q.Pts[T + 1], NearPoint, when + ": tail y"); Assert.AreEqual(web[5].AsDouble, q.Pts[T + 2], NearDepth, when + ": the tail's depth");
            return true;
        }

        [Test] public void UnderTheFloor() { CheckDepth("under"); }
        [Test] public void FalsePlant() { CheckDepth("plant"); }
        [Test] public void HangingDrop() { CheckDepth("drop"); }
        [Test] public void CloakStalk() { CheckDepth("cloak"); }

        [Test] public void Charge() { Check("charge"); }
        [Test] public void Rage() { Check("rage"); }
        [Test] public void ShockwaveSlam() { Check("slam"); }
        [Test] public void OrbitAndSpit() { Check("spit"); }
        [Test] public void PackCutOff() { Check("pack"); }
        [Test] public void TeleportStrike() { Check("blink"); }
        [Test] public void SpinSweep() { Check("sweep"); }
        [Test] public void SummonAdds() { Check("adds"); }
        [Test] public void PlayingDead() { Check("dead"); }
        [Test] public void Gaze() { Check("gaze"); }
        [Test] public void FalsePrey() { Check("bait"); }
        [Test] public void AlarmChain() { Check("alarm"); }
        [Test] public void Thief() { Check("thief"); }
    }
}
