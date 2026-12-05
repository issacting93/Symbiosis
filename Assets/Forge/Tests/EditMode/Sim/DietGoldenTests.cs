// Forge.Sim.Diet against the web's own diet (packages/ecology/ecology-diet.js with ecology-sim.js, run in Node from a
// seed by Fixtures/~gen/diet-gold.js). See DietGolden.cs for the fixtures.
//
// Two kinds of comparison, for the same reason as the tank's own (SimGoldenTests.cs): sin, cos and atan2 round
// differently from one machine to the next, and the tank is chaotic.
//
//   the rules alone   diet-rules.json: no tank steps, so nothing can drift. Every record after every operation, the
//                     random stream after every one, every event. Held everywhere, tightly (what is counted or chosen
//                     exactly; numbers that pass through sin and cos within 1e-9).
//   free run          diet-arena.json, diet-mixed220.json: tank and diet stepped together from the seed. The start is
//                     held draw for draw (the first 30 steps, records and numbers within 1e-9), and what the run adds
//                     up to (creatures, tiers, traits, meals, mass) loosely. How long the run stayed in step with the
//                     web's (the random stream at the same draw after every step), and how many of its events and
//                     snapshots were met on the way, is printed. A snapshot is met twice over: its records (what is
//                     counted or chosen: guts, tiers, frames, traits, offers, parasites, lines, pods, row flags) and
//                     its numbers within 1e-5. The fixtures' sin and cos are V8's, whose last digit is not any other
//                     libm's, so positions drift apart as the run goes on (1e-15 at the first step, about 1e-9 after
//                     500 to 900 steps, 1e-2 and more by the end) while everything counted stays the web's. With
//                     FORGE_SIM_STRICT=1 that is held too: in step to the end, every event in order, every
//                     snapshot's records (true of Mono on x86-64 Linux).
using System;
using System.Collections.Generic;
using System.Text;
using Forge.Core.Tests;
using Forge.Sim.Diet;
using NUnit.Framework;

namespace Forge.Sim.Tests
{
    public class DietGoldenTests
    {
        const double Dt = 1.0 / 60.0;

        [Test]
        public void TheRulesAloneAreTheWebs()
        {
            var fx = J.Load("diet-rules.json");
            World w; var diet = DietGold.Seeded(fx, out w);
            var floor = fx["floor"];
            for (int k = 0; k < floor.Count; k++) w.R.Z[DietGold.Slot(w, floor[k].U)] = 0.9;
            DietGold.Pods(diet, fx["pods"]);
            Assert.IsTrue(w.SenseNow(), "the grid");
            var df = new DietGold.Diff();
            DietGold.Whole(diet, w, fx["start"], 1e-12, df, "start");
            Assert.AreEqual(0, df.Bad, df.Text.ToString());
            Assert.AreEqual(fx["start"]["rng"].U, w.Rng.State, "the random stream after the tank was filled and the records begun");
            var ops = fx["ops"]; int streamOff = -1, ticks = 0;
            for (int k = 0; k < ops.Count; k++)
            {
                var rec = ops[k]; var a = rec["a"]; string at = "op " + (k + 1) + " " + a["op"].Str;
                int ret = DietGold.Act(diet, w, a);
                if (a["op"].Str == "tick") ticks += a["n"].I;
                if (rec["ret"].Type != J.T.Null) df.Int(at + " returned", rec["ret"].I, ret);
                if (rec.Has("all")) DietGold.Whole(diet, w, rec["all"], 1e-9, df, at);
                else for (int i = 0; i < rec["f"].Count; i++) DietGold.Creature(diet, w, rec["f"][i], 1e-9, df, at);
                if (streamOff < 0 && rec["rng"].U != w.Rng.State) { streamOff = k + 1; df.No(at + ": the random stream is not the web's from here"); }
                if (df.Bad > 0) break;
            }
            var want = DietGold.WebEvents(fx["events"]); var got = DietGold.WebEvents(diet);
            int same = 0; while (same < want.Count && same < got.Count && want[same] == got[same]) same++;
            Console.WriteLine($"[diet] diet-rules.json: {w.N} creatures, {ops.Count} operations ({ticks} of the diet's own steps among them), {df.Compared} numbers compared, largest difference {df.Worst:E2} ({df.WorstWhat}), events {got.Count} (the web's {want.Count}, the same to {same}), stream {(streamOff < 0 ? "the web's throughout" : "off at op " + streamOff)}");
            Assert.AreEqual(0, df.Bad, df.Text.ToString());
            Assert.AreEqual(want.Count, got.Count, "events");
            Assert.AreEqual(want.Count, same, "events in the web's order: first other at " + same + (same < want.Count && same < got.Count ? " (" + got[same] + ", want " + want[same] + ")" : ""));
        }

        [TestCase("diet-arena.json")]
        [TestCase("diet-mixed220.json")]
        public void SeededTankAndRecordsAreTheWebs(string name)
        {
            var fx = J.Load(name);
            World w; var diet = DietGold.Seeded(fx, out w);
            DietGold.Pods(diet, fx["pods"]);
            var df = new DietGold.Diff();
            DietGold.Whole(diet, w, fx["snaps"][0], 1e-12, df, "start");
            Console.WriteLine($"[diet] {name} seeded: {w.N} creatures, {df.Compared} numbers, largest difference {df.Worst:E2} ({df.WorstWhat})");
            Assert.AreEqual(0, df.Bad, df.Text.ToString());
            Assert.AreEqual(fx["snaps"][0]["rng"].U, w.Rng.State, "the random stream after the tank was filled and the records begun");
        }

        [TestCase("diet-arena.json")]
        [TestCase("diet-mixed220.json")]
        public void FreeRunAddsUpToTheWebs(string name)
        {
            var fx = J.Load(name);
            bool strict = Environment.GetEnvironmentVariable("FORGE_SIM_STRICT") == "1";
            World w; var diet = DietGold.Seeded(fx, out w);
            DietGold.Pods(diet, fx["pods"]);
            var actions = fx["actions"]; var rng = fx["rng"]; var counts = fx["counts"]; var snaps = fx["snaps"];
            int steps = fx["steps"].I, inStep = steps, snapAt = 1, snapsMet = 0, recordsMet = 0, snapsSeen = 0, bad30 = 0; double worst = 0; string worstWhat = "";
            var sb = new StringBuilder();
            int worldMeals = 0;
            for (int i = 1; i <= steps; i++)
            {
                for (int k = 0; k < actions.Count; k++) if (actions[k]["step"].I == i) DietGold.Act(diet, w, actions[k]);
                w.ClearEvents();
                w.Step(Dt); diet.Step(Dt);
                for (int k = 0; k < w.EventCount; k++) if (w.Events[k].Kind == EcoEventKind.Swallow || w.Events[k].Kind == EcoEventKind.Eaten) worldMeals++;
                bool same = rng[i - 1].U == w.Rng.State && counts[i - 1][0].I == w.N;
                if (!same && inStep == steps) { inStep = i - 1; if (i <= 30) { bad30++; sb.Append("step " + i + ": the random stream or the count is not the web's\n"); } }
                while (snapAt < snaps.Count && snaps[snapAt]["step"].I < i) snapAt++;
                if (snapAt < snaps.Count && snaps[snapAt]["step"].I == i && inStep == steps)
                {
                    var df = new DietGold.Diff(); var loose = new DietGold.Diff();
                    DietGold.Whole(diet, w, snaps[snapAt], i <= 30 ? 1e-9 : 1e-5, df, "step " + i);
                    DietGold.Whole(diet, w, snaps[snapAt], 1e9, loose, "step " + i);   // what is counted or chosen, whatever the drift
                    snapsSeen++;
                    if (df.Bad == 0) snapsMet++;
                    if (loose.Bad == 0) recordsMet++; else if (sb.Length < 1500) sb.Append(loose.Text);
                    if (loose.Worst > worst) { worst = loose.Worst; worstWhat = loose.WorstWhat; }
                    if (i <= 30) bad30 += df.Bad;
                }
            }
            // what the run adds up to
            var last = counts[steps - 1]; var st = diet.ReadStats();
            int traits = 0, meals = 0; double mass = 0;
            for (int p = 0; p < w.N; p++) { int s = w.Ord[p]; traits += diet.TraitN[s]; meals += diet.Meals[s]; mass += diet.Mass[s]; }
            var want = DietGold.WebEvents(fx["events"]); var got = DietGold.WebEvents(diet);
            int ev = 0; while (ev < want.Count && ev < got.Count && want[ev] == got[ev]) ev++;
            int webMeals = 0; for (int k = 0; k < fx["tally"].Count; k++) webMeals += fx["tally"][k][0].I;
            int gotMeals = 0; for (int k = 0; k < w.Species.Count; k++) gotMeals += w.Tally[k * 4 + World.TallyEaten];
            Console.WriteLine($"[diet] {name} free run of {steps} steps: {(inStep == steps ? "in step with the web's to the end" : "in step with the web's for " + inStep + " steps")}; snapshots while in step: records the web's {recordsMet}/{snapsSeen}, numbers within 1e-5 {snapsMet}/{snapsSeen} (largest drift {worst:E2} {worstWhat}); events {got.Count} (the web's {want.Count}, the same to {ev}); creatures {w.N} (web {last[0].I}); tiers {st.Tier0}/{st.Tier1}/{st.Tier2} (web {last[4].I}/{last[5].I}/{last[6].I}); traits {traits} (web {last[7].I}); diet meals {meals} (web {last[8].I}); tank meals {gotMeals} (web {webMeals}); parasites {st.Parasites} (web {last[3].I}); mass {mass:F0} (web {DietGold.N(last[9]):F0})");
            Assert.AreEqual(0, bad30, "the first 30 steps are the web's: " + sb);
            Assert.IsTrue(inStep >= 30, "in step for 30 steps at least (was " + inStep + ")");
            Assert.IsTrue(Math.Abs(w.N - last[0].I) <= Math.Max(4, last[0].I / 10), "creatures " + w.N + ", the web's " + last[0].I);
            Assert.IsTrue(Math.Abs(gotMeals - webMeals) <= Math.Max(8, webMeals), "tank meals " + gotMeals + ", the web's " + webMeals);
            Assert.IsTrue(Math.Abs(mass - DietGold.N(last[9])) <= 0.25 * DietGold.N(last[9]), "mass " + mass + ", the web's " + DietGold.N(last[9]));
            Assert.IsTrue(Math.Abs(st.Tier0 - last[4].I) <= Math.Max(6, w.N / 8) && Math.Abs(st.Tier2 - last[6].I) <= Math.Max(6, w.N / 8), "tiers");
            Assert.IsTrue(Math.Abs(traits - last[7].I) <= Math.Max(8, last[7].I), "traits " + traits + ", the web's " + last[7].I);
            if (strict)
            {
                Assert.AreEqual(steps, inStep, "in step to the end");
                Assert.AreEqual(snapsSeen, recordsMet, sb.ToString());
                Assert.AreEqual(want.Count, ev, "every event the web's, in order");
                Assert.AreEqual(want.Count, got.Count, "events");
            }
        }
    }
}
