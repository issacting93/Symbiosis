// The PatternDefs against the numbers in the web page's code. Fixtures/web-numbers.json is read out of
// games/the-maw/combat/index.html by Tools~/web-numbers.py (a regular expression per number, matched in that pattern's RUN
// source): 161 durations, speeds, turns, ranges and sizes over the thirteen ported patterns, and 19 of the shell round them
// (the pace, the hitstop, the impact's frames, the arena, the autopilot's figure of eight).
using System;
using Forge.Core;
using NUnit.Framework;

namespace Forge.Combat.Tests
{
    public class WebNumbersTests
    {
        [Test]
        public void EveryPatternNumberIsThePages()
        {
            var fx = CombatFixtures.Load("web-numbers.json")["patterns"];
            int n = 0;
            foreach (string id in fx.Keys)
            {
                var def = Patterns.Get(id);
                Assert.IsTrue(def.Ported, id + " is ported");
                foreach (string key in fx[id].Keys)
                {
                    double web = fx[id][key].AsDouble, mine;
                    if (key == "Reach") mine = def.Reach;
                    else if (key == "Size") mine = def.Size;
                    else if (key.StartsWith("D.")) mine = def.D(key.Substring(2));
                    else if (key.StartsWith("N.")) mine = def.N(key.Substring(2));
                    else { Assert.Fail("fixture key " + key); return; }
                    Assert.AreEqual(web, mine, 1e-12, id + " " + key);
                    n++;
                }
            }
            Assert.GreaterOrEqual(n, 260, "numbers checked");
        }

        [Test]
        public void EveryPortedPatternIsInTheFixture()
        {
            var fx = CombatFixtures.Load("web-numbers.json")["patterns"];
            foreach (var d in Patterns.All) if (d.Ported) Assert.IsTrue(fx.Has(d.Id), d.Id + " has numbers in the fixture");
        }

        [Test]
        public void TheShellsNumbersAreThePages()
        {
            var s = CombatFixtures.Load("web-numbers.json")["shell"];
            Assert.AreEqual(s["MawPace"].AsDouble, CombatSession.MawPace, 0, "the Maw's pace");
            Assert.AreEqual(s["Hitstop"].AsDouble, ImpactState.Stop, 0, "hitstop");
            Assert.AreEqual(s["Safe"].AsDouble, CombatPlayer.SafeAfterHit, 0, "safe after a hit");
            Assert.AreEqual(s["SafeAtStart"].AsDouble, CombatPlayer.SafeAtStart, 0, "safe at the start");
            Assert.AreEqual(s["Arena"].AsDouble, CombatSession.ArenaPx, 0, "the arena");
            Assert.AreEqual(s["ArenaEdge"].AsDouble, CombatSession.EdgeOfArena, 0, "the arena's edge");
            Assert.AreEqual(s["EnterAt"].AsDouble, CombatSession.EnterAt, 0, "where a creature enters");
            Assert.AreEqual(s["StackTurn"].AsDouble, CombatSession.StackTurn, 0, "the turn between stacked patterns");
            Assert.AreEqual(s["MaxBend"].AsDouble, CombatSession.MaxBend, 0, "a spine's bend");
            Assert.AreEqual(s["PlayerR"].AsDouble, PlayerState.RadiusOfLen, 0, "the player's circle");
            Assert.AreEqual(s["Frame1"].AsDouble, ImpactState.Frame1, 0, "the first impact frame");
            Assert.AreEqual(s["Frame2"].AsDouble, ImpactState.Frame2, 0, "the second impact frame");
            Assert.AreEqual(s["LinesEnd"].AsDouble, ImpactState.LinesEnd, 0, "the speed lines");
            Assert.AreEqual(s["KnockEnd"].AsDouble, ImpactState.KnockEnd, 0, "the knock");
            Assert.AreEqual(s["Push"].AsDouble, ImpactState.Push, 0, "the push");
            Assert.AreEqual(s["Shake"].AsDouble, ImpactState.Shake, 0, "the shake");
            Assert.AreEqual((int)s["Lines"].AsDouble, ImpactState.Lines, "how many speed lines");
            Assert.AreEqual(s["AutoA"].AsDouble, AutoPilot.FigureOfEight, 0, "the autopilot's figure of eight");
            Assert.AreEqual(s["AutoNear"].AsDouble, AutoPilot.Near, 0, "the autopilot's reach");
            Assert.AreEqual(s["TowerUp"].AsDouble, CombatSession.TowerUpTank, 0, "the tower: how far up the tank from its middle");
            Assert.AreEqual(s["TowerR"].AsDouble, CombatSession.TowerRadius, 0, "the tower's radius");
            Assert.AreEqual(s["TowerTop"].AsDouble, CombatSession.TowerTop, 0, "the tower's top, as a depth");
            Assert.AreEqual(s["Floor"].AsDouble, CombatSession.FloorAt, 0, "the floor the marks are drawn on");
            Assert.AreEqual(s["FloraAlpha"].AsDouble, CombatSession.FloraAlpha, 0, "how dim the plants are drawn");
        }

        [Test]
        public void SeventeenInThePagesOrder()
        {
            string[] order = { "charge", "sweep", "adds", "blink", "rage", "slam", "pack", "under", "spit", "plant", "drop", "dead", "gaze", "bait", "alarm", "thief", "cloak" };
            var all = Patterns.All;
            Assert.AreEqual(17, all.Length, "patterns");
            int ported = 0;
            for (int i = 0; i < all.Length; i++)
            {
                Assert.AreEqual(order[i], all[i].Id, "pattern " + (i + 1));
                Assert.AreEqual(i + 1, all[i].Number, all[i].Id + ": its number");
                Assert.IsTrue(all[i].Phases.Length > 0 && all[i].Counter.Length > 0 && all[i].Rule(x => x.ToString()).Length > 0, all[i].Id + ": phases, counter, rule");
                if (all[i].Ported) ported++;
                else { Assert.IsNull(all[i].Make, all[i].Id + " is a stub: no behaviour"); Assert.IsTrue(all[i].Needs != null && all[i].Needs.Length > 20, all[i].Id + " says what it needs"); }
            }
            Assert.AreEqual(17, ported, "ported patterns: all of them");
        }
    }
}
