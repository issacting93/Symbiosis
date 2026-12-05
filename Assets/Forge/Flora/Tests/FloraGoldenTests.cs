// Forge.Flora.Logic against the web: every preset of FloraGrow grown with three seeds, the plantings and the woods, compared with
// what packages/flora's own JavaScript produced in Node (Fixtures/flora_golden.json). See FloraFixtures.cs for what is compared
// exactly and what within a tolerance.
using System;
using NUnit.Framework;
using Forge.Core;
using Forge.Flora;

namespace Forge.Flora.Tests
{
    public class FloraGoldenTests
    {
        /// <summary>Every fixture plant grown by one method.</summary>
        public static FloraDiff Method(string method, out int grown)
        {
            var d = new FloraDiff(); grown = 0;
            foreach (var rec in FloraFixtures.Golden["plants"].Items)
            {
                if (rec["method"].AsString != method) continue;
                d.Plant(rec, FloraGrow.Grow(FloraFixtures.Recipe(rec), FloraFixtures.Library.Shapes)); grown++;
            }
            return d;
        }

        [TestCase("lsystem", 15)]
        [TestCase("colonize", 12)]
        [TestCase("phyllotaxis", 9)]
        [TestCase("branching", 42)]
        [TestCase("tuft", 15)]
        public void MethodMatchesTheWeb(string method, int count)
        {
            int grown; var d = Method(method, out grown);
            Assert.IsTrue(grown == count && d.PlantsOk, d.Summary(method + " (" + grown + " plants)"));
        }

        [Test]
        public void EveryPresetIsInTheFixtures()
        {
            var lib = FloraFixtures.Library; int found = 0;
            foreach (var p in lib.Presets) { bool has = false; foreach (var rec in FloraFixtures.Golden["plants"].Items) if (rec["key"].AsString == p.Str("key", "")) { has = true; break; } if (has) found++; }
            Assert.IsTrue(lib.Presets.Count == 31 && found == 31, "presets " + lib.Presets.Count + ", in the fixtures " + found);
        }

        /// <summary>Colonised trees with few points and long steps. Growth is the one place where a difference could feed on itself (which
        /// branch end is nearest decides where the next one grows); it uses only + - * / and square roots, so it must match exactly: the
        /// tolerance on the wood lines here is the rounding edge only.</summary>
        [Test]
        public void ShortColonisedRunsMatch()
        {
            var d = new FloraDiff(); int n = 0;
            foreach (var rec in FloraFixtures.Golden["short"].Items) { d.Plant(rec, FloraGrow.Grow(FloraFixtures.Recipe(rec), FloraFixtures.Library.Shapes)); n++; }
            Assert.IsTrue(n == 8 && d.PlantsOk, d.Summary("short colonised runs"));
        }

        [Test]
        public void PlantingsStandAsOnTheWeb()
        {
            var lib = FloraFixtures.Library; var d = new FloraDiff(); int n = 0;
            foreach (var rec in FloraFixtures.Golden["plantings"].Items)
            {
                var P = lib.Planting(rec["id"].AsString); Assert.IsTrue(P != null, "no planting " + rec["id"].AsString);
                d.Stood(rec, new FloraPlanting(lib).Stand(P, rec["W"].AsDouble, rec["H"].AsDouble, rec["U"].AsDouble), rec["id"].AsString); n++;
            }
            Assert.IsTrue(n == 4 && d.countsBad == 0 && d.nan == 0 && d.maxPoint <= 1e-9 && d.maxDir <= 1e-6 && d.maxSum <= 1e-6, d.Summary("plantings"));
        }

        [Test]
        public void ForestsStandAsOnTheWeb()
        {
            var lib = FloraFixtures.Library; var d = new FloraDiff(); int n = 0;
            foreach (var rec in FloraFixtures.Golden["forests"].Items)
            {
                var s = FloraForest.Compose(lib, rec["kind"].AsString, new FloraForestOptions { W = rec["W"].AsDouble, H = rec["H"].AsDouble, U = rec["U"].AsDouble, seed = rec["seed"].AsInt, trees = rec["trees"].AsInt, under = rec["under"].AsInt });
                string id = rec["kind"].AsString + " seed " + rec["seed"].AsInt;
                d.Stood(rec, s, id);
                if (s.trees.Count != rec["treeCount"].AsInt || s.first.key != rec["first"].AsString) { d.countsBad++; d.notes.Add(id + ": trees " + s.trees.Count + " (web " + rec["treeCount"].AsInt + "), first " + s.first.key); }
                n++;
            }
            Assert.IsTrue(n == 3 && d.countsBad == 0 && d.nan == 0 && d.maxPoint <= 1e-9 && d.maxDir <= 1e-6 && d.maxSum <= 1e-6, d.Summary("forests"));
        }

        [Test]
        public void SameRecipeAndSeedGrowTheSamePlantTwice()
        {
            var lib = FloraFixtures.Library; var a = lib.Grow("wood-tree", 4); var b = lib.Grow("wood-tree", 4); bool same = a.lines.Length == b.lines.Length && a.segs == b.segs;
            for (int i = 0; same && i < a.lines.Length; i++) { same = a.lines[i].Length == b.lines[i].Length; for (int j = 0; same && j < a.lines[i].Length; j++) same = a.lines[i][j] == b.lines[i][j]; }
            Assert.IsTrue(same, "a recipe grown twice with one seed gave two plants");
        }

        [Test]
        public void SwapPutsAPartInEveryLeafPlace()
        {
            var lib = FloraFixtures.Library; var r = FloraGrow.Swap(lib.Preset("wood-shrub"), "D:heart"); r.Set("seed", 1);
            var def = FloraGrow.Grow(r, lib.Shapes); var plain = lib.Grow("wood-shrub", 1);
            Assert.IsTrue(r["levels"][1].Str("leaf", "") == "D:heart" && r["levels"][0].Str("stem", "") == "D:twig" && def.LeafLines > 0 && def.lines.Length != plain.lines.Length,
                "swap: leaf " + r["levels"][1].Str("leaf", "") + ", lines " + def.lines.Length + " against " + plain.lines.Length);
        }
    }
}
