// Forge.Compose tests: the bloom of blooms.
//   Kit Mech: the Walker Bestiary's own kitRecipe and breedMutant (lifted out of the page and run in Node) against KitMechBreed.
//   Compose designs: the web does not deal the bloom of blooms on a sheet design, so there is no page function to run. The fixture
//   is the same rule written in JavaScript in the generator (marked MIRROR there) on top of the web's own Bloom.rank and
//   CreatureCells: it checks that the C# and the JavaScript agree draw for draw, not that a web page does this.
using System.Collections.Generic;
using Forge.Core;
using NUnit.Framework;
using F = Forge.Compose.Tests.ComposeFixtures;

namespace Forge.Compose.Tests
{
    public class BreedGoldenTests
    {
        static Dictionary<string, List<string>> Pools(JsonNode j)
        {
            var kit = new Dictionary<string, List<string>>();
            foreach (var k in j.Keys) kit[k] = new List<string>(F.Strings(j[k]));
            return kit;
        }

        static KitRecipe Recipe(JsonNode j)
        {
            var r = new KitRecipe { seed = (long)j["seed"].AsDouble };
            foreach (var k in j["picks"].Keys) r.Set(k, j["picks"][k].AsString);
            r.thigh = j["cells"]["thigh"].AsInt; r.shin = j["cells"]["shin"].AsInt; r.farThigh = j["cells"]["farThigh"].AsInt; r.farShin = j["cells"]["farShin"].AsInt;
            return r;
        }

        static void SameRecipe(JsonNode w, KitRecipe r, string what)
        {
            F.Same(w["picks"].Count, r.picks.Count, what + " slots");
            foreach (var k in w["picks"].Keys) F.Same(w["picks"][k].Kind == JsonKind.String ? w["picks"][k].AsString : null, r.Get(k), what + " " + k);
            F.Same(w["cells"]["thigh"].AsInt, r.thigh, what + " thigh cells"); F.Same(w["cells"]["shin"].AsInt, r.shin, what + " shin cells");
            F.Same(w["cells"]["farThigh"].AsInt, r.farThigh, what + " far thigh cells"); F.Same(w["cells"]["farShin"].AsInt, r.farShin, what + " far shin cells");
        }

        [Test]
        public void Mech_slot_pools_match_the_web()
        {
            var kit = F.Kit(); var m = F.Load("breed.json")["mech"];
            foreach (var slot in m["slotPools"].Keys) F.SameList(m["slotPools"][slot], MechSlots.Pool(slot, kit.Parts), "slot " + slot);
            var pools = MechSlots.KitMechPools(kit.Parts);
            foreach (var slot in m["pools"].Keys) F.SameList(m["pools"][slot], pools[slot], "kit mech " + slot);
        }

        [Test]
        public void Kit_mech_recipes_match_the_web()
        {
            var m = F.Load("breed.json")["mech"]; var kit = Pools(m["pools"]);
            foreach (var w in m["recipes"].Items) SameRecipe(w, KitMechBreed.Recipe((long)w["seed"].AsDouble, kit), "kitRecipe(" + w["seed"].AsDouble + ")");
        }

        [Test]
        public void Kit_mech_variations_match_the_web()
        {
            var m = F.Load("breed.json")["mech"]; var kit = Pools(m["pools"]);
            var boxes = new Dictionary<string, BloomBox>();
            foreach (var id in m["boxes"].Keys) { var b = m["boxes"][id]; boxes[id] = new BloomBox(b[0].AsDouble, b[1].AsDouble, b[2].AsDouble, b[3].AsString); }
            int ci = 0;
            foreach (var c in m["mutants"].Items)
            {
                var bas = Recipe(c["base"]); var st = new BreedState { roll = c["roll"].AsInt, trail = c["trail"].AsInt, wild = c["wild"].AsBool };
                foreach (var k in F.Strings(c["locks"])) st.locks.Add(k);
                for (int n = 0; n < c["got"].Count; n++)
                {
                    var w = c["got"][n]; var got = KitMechBreed.Mutant(bas, n, st, kit, id => boxes[id], id => boxes.ContainsKey(id));
                    string what = "mech case " + ci + " n=" + n;
                    if (w.Kind != JsonKind.Object) { F.Same(true, got == null, what + " is no change"); continue; }
                    Assert.IsTrue(got != null, what + ": the web made a variation, here none");
                    SameRecipe(w, got.recipe, what);
                    F.Same(w["changes"].Count, got.changes.Count, what + " changes");
                    for (int i = 0; i < got.changes.Count; i++) { F.Same(w["changes"][i][0].AsString, got.changes[i].slot, what + " change slot"); F.Same(w["changes"][i][1].AsString, got.changes[i].id ?? "", what + " change part"); }
                }
                // the four part petals the page deals: the first four different variations of n = 0..59
                var seen = new HashSet<string> { KitMechBreed.Key(bas) }; var petals = new List<int>();
                for (int n = 0; petals.Count < 4 && n < 60; n++) { var g = KitMechBreed.Mutant(bas, n, st, kit, id => boxes[id], id => boxes.ContainsKey(id)); if (g == null || !seen.Add(KitMechBreed.Key(g.recipe))) continue; petals.Add(n); }
                F.Same(m["petals"][ci].Count, petals.Count, "mech case " + ci + " petals");
                for (int i = 0; i < petals.Count; i++) F.Same(m["petals"][ci][i].AsInt, petals[i], "mech case " + ci + " petal " + i);
                ci++;
            }
        }

        static void SameSheet(JsonNode w, List<Variation> got, string what)
        {
            F.Same(w.Count, got.Count, what + " variations");
            for (int i = 0; i < got.Count; i++)
            {
                var x = w[i]; var v = got[i]; string at = what + " #" + i;
                F.Same(x["from"].AsInt, v.from, at + " parent"); F.Same(x["n"].AsInt, v.n, at + " n");
                F.Same((int)x["edits"]["segs"].AsDouble, v.design.segs, at + " segs");
                F.Same(x["edits"]["swap"].Count, v.design.swap.Count, at + " swaps");
                foreach (var k in x["edits"]["swap"].Keys) F.Same(x["edits"]["swap"][k].AsString, v.design.SwapOf(k), at + " cell " + k);
                F.Same(x["changes"].Count, v.changes.Count, at + " changes");
                for (int k = 0; k < v.changes.Count; k++) { F.Same(x["changes"][k][0].AsString, v.changes[k].slot, at + " change cell"); F.Same(x["changes"][k][1].AsString, v.changes[k].id ?? "", at + " change part"); }
            }
        }

        [Test]
        public void Compose_bloom_sheets_match_the_JavaScript_mirror()
        {
            var kit = F.Kit(); int ci = 0;
            foreach (var c in F.Load("breed.json")["composeBloom"].Items)
            {
                string sheet = c["sheet"].AsString; long seed = (long)c["seed"].AsDouble;
                var st = new BreedState { roll = c["roll"].AsInt, trail = c["trail"].AsInt, wild = c["wild"].AsBool };
                foreach (var k in F.Strings(c["locks"])) st.locks.Add(k);
                var bas = new ComposeDesign { sheet = sheet, seed = seed };
                var first = ComposeBreed.Sheet(kit, new[] { bas }, 12, st);
                SameSheet(c["first"], first, "bloom " + ci + " (" + sheet + ")");
                // bloom again from kept
                var kept = new List<ComposeDesign>();
                foreach (var e in c["kept"].Items) kept.Add(F.Design(sheet, e, seed));
                if (kept.Count > 0) SameSheet(c["again"], ComposeBreed.Sheet(kit, kept, 12, st.Next()), "bloom again " + ci + " (" + sheet + ")");
                // locked cells never change
                foreach (var v in first) foreach (var ch in v.changes) Assert.IsTrue(!st.locks.Contains(ch.slot), "bloom " + ci + ": a locked cell changed (" + ch.slot + ")");
                ci++;
            }
        }
    }
}
