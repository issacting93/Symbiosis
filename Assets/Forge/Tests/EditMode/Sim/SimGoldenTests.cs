// Forge.Sim.World against the Rust engine (games/the-maw/engine): sense, fear, steering with the hunt, movement, the
// bite, the struggle and its end, events, deaths and births. See SimGolden.cs for the fixtures.
//
// Three kinds of comparison, because sin, cos, atan2 and pow round differently from one machine to the next (the
// fixtures are made on x86-64 Linux; Unity's Mono on Apple Silicon has another libm):
//
//   seeded     the tank filled from its seed must be the engine's exactly: spawning uses the random stream, sin and
//              cos only (through one multiply), so anything beyond a last digit is a real difference.
//   one step   each snapshot pair: load the engine's state before a step, take the step, compare with the engine's
//              state after it. No drift can build up, so the tolerance is tight (1e-9; 1e-6 for the spine's 32-bit numbers,
//              a few of their last digits), and the random stream must
//              stand where the engine's does (every draw the step made was made here too).
//   free run   the whole run from the seed. Last-digit differences grow as the run goes on (the tank is chaotic), and
//              sooner or later a creature bites a step earlier or a draw falls the other way, as it would between two
//              browsers. So what is held is the start (the first 30 steps draw for draw) and what the run adds up to:
//              how many creatures, how fast, how many bites. How long the run stayed in step with the engine, and how
//              close, is printed. With FORGE_SIM_STRICT=1 in the environment it is also held: in step to the end,
//              every event the engine's, every snapshot on the way within 1e-5 (true of Mono on x86-64 Linux, whose
//              sin and cos already differ from the fixtures' in the last digit).
using System;
using System.Text;
using Forge.Core.Tests;
using NUnit.Framework;

namespace Forge.Sim.Tests
{
    public class SimGoldenTests
    {
        const double Dt = 1.0 / 60.0;

        [TestCase("sim-small.json")]
        [TestCase("sim-mixed60.json")]
        [TestCase("sim-mixed220.json")]
        [TestCase("sim-arena.json")]
        [TestCase("sim-diet.json")]
        public void SeededTankIsTheEngines(string name)
        {
            var fx = J.Load(name);
            var w = Gold.Seeded(fx);
            var d = Gold.Compare(w, fx["snaps"][0], 1e-12, 1e-6);
            Console.WriteLine($"[sim] {name} seeded: {w.N} creatures, {d.Compared} numbers, largest difference {d.MaxRel:E2} ({d.WorstField}), spine {d.MaxSpine:E2}");
            Assert.AreEqual(0, d.Bad, d.Text.ToString());
        }

        [TestCase("sim-small.json")]
        [TestCase("sim-mixed60.json")]
        [TestCase("sim-mixed220.json")]
        [TestCase("sim-arena.json")]
        [TestCase("sim-diet.json")]
        public void OneStepFromEachSnapshot(string name)
        {
            var fx = J.Load(name);
            var snaps = fx["snaps"];
            var sb = new StringBuilder();
            int bad = 0, compared = 0; double worst = 0, worstSpine = 0; string worstField = "";
            for (int k = 0; k + 1 < snaps.Count; k += 2)
            {
                var w = Gold.NewWorld(fx);
                Gold.Load(w, snaps[k]);
                // the engine's own state must load back as itself
                var same = Gold.Compare(w, snaps[k], 0, 0);
                if (same.Bad != 0) { bad += same.Bad; sb.Append("loading step " + snaps[k]["step"].I + ": " + same.Text); continue; }
                w.Step(Dt);
                var d = Gold.Compare(w, snaps[k + 1], 1e-9, 1e-6);
                compared += d.Compared;
                if (d.MaxRel > worst) { worst = d.MaxRel; worstField = d.WorstField; }
                if (d.MaxSpine > worstSpine) worstSpine = d.MaxSpine;
                if (d.Bad != 0) { bad += d.Bad; if (sb.Length < 1500) sb.Append("step " + snaps[k]["step"].I + " -> " + snaps[k + 1]["step"].I + ": " + d.Text); }
            }
            Console.WriteLine($"[sim] {name} one step from each of {snaps.Count / 2} snapshots: {compared} numbers, largest difference {worst:E2} ({worstField}), spine {worstSpine:E2}, {bad} beyond tolerance");
            Assert.AreEqual(0, bad, sb.ToString());
        }

        [TestCase("sim-small.json")]
        [TestCase("sim-mixed60.json")]
        [TestCase("sim-mixed220.json")]
        [TestCase("sim-arena.json")]
        [TestCase("sim-diet.json")]
        public void FreeRunAddsUpToTheEngines(string name)
        {
            var fx = J.Load(name);
            var w = Gold.Seeded(fx);
            int steps = fx["steps"].I;
            var rng = fx["rng"]; var ns = fx["n"]; var msp = fx["meanSpeed"]; var held = fx["held"]; var events = fx["events"]; var snaps = fx["snaps"];
            int inStep = -1;           // the first step after which the random stream stood elsewhere than the engine's (-1: never)
            int[] kinds = new int[9], wantKinds = new int[9];
            for (int e = 0; e < events.Count; e++) wantKinds[events[e][1].I]++;
            double sumSp = 0, wantSumSp = 0; long sumHeld = 0, wantHeld = 0; int ev = 0, evBad = 0;
            double snapWorst = 0; int snapsHeld = 0, snapsSeen = 0; bool early = true;
            var sb = new StringBuilder();
            for (int k = 1; k <= steps; k++)
            {
                w.ClearEvents();
                w.Step(Dt);
                if (inStep < 0 && w.Rng.State != rng[k].U) inStep = k;
                // events, one for one while the two runs are in step
                for (int e = 0; e < w.EventCount; e++)
                {
                    var x = w.Events[e];
                    if ((int)x.Kind > 5) continue;
                    kinds[(int)x.Kind]++;
                    if (inStep < 0)
                    {
                        bool ok = ev < events.Count && events[ev][0].I == k && events[ev][1].I == (int)x.Kind && events[ev][2].U == x.AId && events[ev][3].L == (x.B >= 0 ? (long)x.BId : -1L);
                        if (!ok) { evBad++; if (sb.Length < 600) sb.Append($"step {k}: event {x.Kind} {x.AId}->{x.BId} is not the engine's\n"); }
                        ev++;
                    }
                }
                double sum = 0; int h = 0;
                for (int p = 0; p < w.N; p++) { int s = w.Ord[p]; sum += EcoMath.Hypot(w.R.Vx[s], w.R.Vy[s]); if ((w.R.Skip[s] & SkipBits.Caught) != 0) h++; }
                sumSp += w.N > 0 ? sum / w.N : 0; wantSumSp += msp[k - 1].D; sumHeld += h; wantHeld += held[k - 1].I;
                if (inStep < 0)
                {
                    if (w.N != ns[k].I) { evBad++; if (sb.Length < 600) sb.Append($"step {k}: {w.N} creatures, the engine has {ns[k].I}\n"); }
                    if (k == 30 && evBad != 0) early = false;
                    // a snapshot on the way: while in step, the whole state is the engine's but for drift
                    for (int q = 0; q < snaps.Count; q++)
                        if (snaps[q]["step"].I == k)
                        {
                            var d = Gold.Compare(w, snaps[q], 1e-5, 1e-4);
                            snapsSeen++; if (d.Bad == 0) snapsHeld++;
                            if (d.MaxRel > snapWorst) snapWorst = d.MaxRel;
                            if (d.Bad != 0 && sb.Length < 900) sb.Append($"in step with the engine at step {k}, but: {d.Text}");
                        }
                }
            }
            int nEnd = ns[steps].I;
            Console.WriteLine($"[sim] {name} free run of {steps} steps: " + (inStep < 0 ? "in step with the engine to the end" : $"in step with the engine for {inStep - 1} steps") +
                $"; events not the engine's while in step {evBad}; snapshots met within 1e-5 while in step {snapsHeld}/{snapsSeen} (largest difference {snapWorst:E2}); creatures {w.N} (engine {nEnd}); mean speed {sumSp / steps:F3} (engine {wantSumSp / steps:F3}); " +
                $"held creature-steps {sumHeld} (engine {wantHeld}); swallow/catch/sting/escape/eaten {kinds[1]}/{kinds[2]}/{kinds[3]}/{kinds[4]}/{kinds[5]} (engine {wantKinds[1]}/{wantKinds[2]}/{wantKinds[3]}/{wantKinds[4]}/{wantKinds[5]})");
            // the start is not chaotic yet: whatever the machine, the first steps are the engine's, draw for draw and event for event
            Assert.IsTrue(inStep < 0 || inStep > 30, "out of step with the engine after only " + (inStep - 1) + " steps");
            Assert.IsTrue(early, "in the first 30 steps: " + sb);
            if (Environment.GetEnvironmentVariable("FORGE_SIM_STRICT") == "1")
            {
                Assert.IsTrue(inStep < 0, "strict: out of step with the engine after " + (inStep - 1) + " steps");
                Assert.AreEqual(0, evBad, "strict: " + sb);
                Assert.AreEqual(snapsSeen, snapsHeld, "strict: " + sb);
            }
            // and what the run adds up to, loosely (two machines' runs differ as two seeds do)
            Assert.IsTrue(Math.Abs(w.N - nEnd) <= Math.Max(6, nEnd / 8), $"creatures at the end: {w.N}, engine {nEnd}");
            Assert.IsTrue(Math.Abs(sumSp - wantSumSp) <= 0.15 * wantSumSp, $"mean speed {sumSp / steps}, engine {wantSumSp / steps}");
            int bites = kinds[1] + kinds[2] + kinds[3], wantBites = wantKinds[1] + wantKinds[2] + wantKinds[3];
            Assert.IsTrue(Math.Abs(bites - wantBites) <= Math.Max(8, wantBites), $"bites {bites}, engine {wantBites}");
            Assert.IsTrue(kinds[4] + kinds[5] <= kinds[2], "more struggles ended than began");
        }

        [Test]
        public void TablesFromTheExportedDataAreTheWebs()
        {
            // Data/ecology/foodweb.json and Data/species/*.json through EcologyData.FromJson, against the web's own buildSpeciesRuntime and behRow
            string dir = Environment.GetEnvironmentVariable("FORGE_DATA");
            if (string.IsNullOrEmpty(dir)) dir = System.IO.Path.Combine("Assets", "Forge", "Data");
            var got = EcologyData.FromJson(System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "ecology", "foodweb.json")), key => System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "species", key + ".json")));
            var want = Gold.Tables();
            int n = want.Keys.Length, bad = 0; var sb = new StringBuilder();
            Assert.AreEqual(n, got.Keys.Length);
            Action<string> no = m => { bad++; if (sb.Length < 900) sb.Append(m).Append('\n'); };
            for (int i = 0; i < n; i++)
            {
                if (got.Keys[i] != want.Keys[i]) { no("species " + i + " is " + got.Keys[i] + ", want " + want.Keys[i]); continue; }
                var a = got.Species; var b = want.Species; string k = got.Keys[i];
                if (a.Sep[i] != b.Sep[i] || a.Length[i] != b.Length[i] || a.Speed[i] != b.Speed[i] || a.Waves[i] != b.Waves[i] || a.Bend[i] != b.Bend[i] || a.Wing[i] != b.Wing[i]) no(k + ": swim");
                if (a.Pred[i] != b.Pred[i] || a.Preds[i] != b.Preds[i] || a.Hosts[i] != b.Hosts[i] || a.HasPrey[i] != b.HasPrey[i]) no(k + ": hunts/hunted/hosts/has prey " + a.Pred[i] + a.Preds[i] + a.Hosts[i] + a.HasPrey[i] + ", want " + b.Pred[i] + b.Preds[i] + b.Hosts[i] + b.HasPrey[i]);
                for (int o = 0; o < n; o++)
                {
                    if (a.Menu[i * n + o] != b.Menu[i * n + o]) no(k + ": menu " + want.Keys[o]);
                    if (a.Predators[i * n + o] != b.Predators[i * n + o]) no(k + ": predator " + want.Keys[o]);
                }
                for (int c = 0; c < BehaviourTable.Stride; c++)
                {
                    double x = got.Behaviours.B[i * BehaviourTable.Stride + c], y = want.Behaviours.B[i * BehaviourTable.Stride + c];
                    if (!(x == y || (double.IsNaN(x) && double.IsNaN(y)))) no(k + ": behaviour column " + c + " = " + x + ", want " + y);
                }
                if (got.Pop[i] != want.Pop[i]) no(k + ": pop");
                if (got.Tier[i] != want.Tier[i]) no(k + ": tier " + got.Tier[i] + ", want " + want.Tier[i]);
            }
            Assert.AreEqual(0, bad, sb.ToString());
        }
    }
}
