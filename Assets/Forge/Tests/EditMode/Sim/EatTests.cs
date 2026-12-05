// Forge.Sim.Eat against engine/src/eat.rs. eat-golden.json: 24 random worlds of 28 creatures and 6 species, across
// every mode and switch of io[IO_EAT] (ask the page, menus alone, the diet off / on / with the body web / with its
// fears / fearing the one played by hand, an unknown mode 3), two rule sets and two tank sizes. For each world every
// ordered pair's edible (f eats o: edible[f*N+o]) and fears (prey f runs from hunter h: fears[f*N+h]), as Y, N or
// ? (ask the host), from eat.rs edible() and fears() (cargo test gen_eat; see Fixtures/~gen/gen.rs).
using Forge.Core.Tests;
using NUnit.Framework;

namespace Forge.Sim.Tests
{
    public class EatGoldenTests
    {
        static char C(Answer a) => a == Answer.Yes ? 'Y' : a == Answer.No ? 'N' : '?';

        internal static void Build(J w, out CreatureRows rows, out SpeciesTable sp, out EatRules rules)
        {
            var rowsJ = w["rows"];
            int n = rowsJ.Count;
            var sl = w["speciesLen"];
            sp = new SpeciesTable(sl.Count);
            for (int s = 0; s < sl.Count; s++) sp.Length[s] = sl[s].D;
            string menu = w["menu"].Str;
            for (int i = 0; i < menu.Length; i++) sp.Menu[i] = (byte)(menu[i] == '1' ? 1 : 0);
            rows = new CreatureRows(n) { Count = n };
            for (int s = 0; s < n; s++)
            {
                var r = rowsJ[s];
                double len = r["length"].D;
                var body = Body.Of(r["kind"].I, len);   // the weight as the page writes it: length cubed
                rows.Species[s] = r["sp"].I; rows.Kind[s] = r["kind"].I; rows.Weight[s] = body.Weight;
                rows.Jaw[s] = r["jaw"].D; rows.Tier[s] = r["tier"].I; rows.Flags[s] = r["flags"].U;
                rows.Scale[s] = r["scale"].D; rows.Depth[s] = r["depth"].D; rows.Z[s] = r["z"].D;
                rows.Vx[s] = r["vx"].D; rows.Vy[s] = r["vy"].D; rows.Puff[s] = r["puff"].D;
            }
            rules = new EatRules
            {
                Packed = w["mode"].U, Wisp = w["wisp"].I, TankSize = w["size"].D,
                Web = new WebRules(w["band"][0].D, w["band"][1].D, w["plate"].D, w["claw"].D),
            };
        }

        [Test]
        public void EveryPairInEveryWorld()
        {
            var worlds = J.Load("eat-golden.json")["worlds"];
            Assert.AreEqual(24, worlds.Count);
            var sb = new System.Text.StringBuilder();
            int bad = 0;
            for (int k = 0; k < worlds.Count; k++)
            {
                var w = worlds[k];
                Build(w, out var rows, out var sp, out var rules);
                var v = EatView.Of(rows, sp, rules);
                int n = rows.Count;
                string ed = w["edible"].Str, fe = w["fears"].Str;
                for (int a = 0; a < n; a++)
                    for (int b = 0; b < n; b++)
                    {
                        char e = C(Eat.Edible(v, a, b)), f = C(Eat.Fears(v, a, b));
                        if (e != ed[a * n + b]) { bad++; if (sb.Length < 600) sb.Append($"world {k} mode {rules.Packed} edible({a},{b}) = {e}, want {ed[a * n + b]}\n"); }
                        if (f != fe[a * n + b]) { bad++; if (sb.Length < 600) sb.Append($"world {k} mode {rules.Packed} fears({a},{b}) = {f}, want {fe[a * n + b]}\n"); }
                    }
            }
            Assert.AreEqual(0, bad, sb.ToString());
        }

        // ---- eat.rs the_menu_then_the_body, case for case (the bite half of that file is not ported yet) ----

        [Test]
        public void TheMenuThenTheBody()
        {
            // two creatures: a hunter (species 0, slot 1) and its prey (species 1, slot 0), with the diet's rules
            var sp = new SpeciesTable(2);
            sp.Length[0] = 1.0; sp.Length[1] = 1.0;
            sp.Menu[1] = 1;   // species 0 eats species 1
            var rows = new CreatureRows(2) { Count = 2 };
            rows.Species[1] = 0; rows.Species[0] = 1;
            int[] slot = { 1, 0 }, kinds = { 0, 1 }, tiers = { 1, 0 };
            double[] lens = { 2.0, 1.0 };
            for (int k = 0; k < 2; k++)
            {
                int s = slot[k], kind = kinds[k], tier = tiers[k]; double len = lens[k];
                rows.Scale[s] = 1.0; rows.Depth[s] = 1.0;
                rows.Kind[s] = kind; rows.Weight[s] = len * len * len; rows.Tier[s] = tier;
                rows.Flags[s] = EatFlags.Diet | EatFlags.Hunts;
            }
            var rules = new EatRules { Packed = EatRules.ModeDiet | EatRules.On | EatRules.Body, Wisp = -1, Web = WebRules.Default, TankSize = 40.0 };

            Assert.AreEqual(Answer.Yes, Eat.Edible(EatView.Of(rows, sp, rules), 1, 0));          // on its menu, a tier at or below its own
            rows.Tier[0] = 2;
            Assert.AreEqual(Answer.No, Eat.Edible(EatView.Of(rows, sp, rules), 1, 0));           // the prey grows a tier above it
            rows.Tier[0] = 0;
            sp.Menu[1] = 0;
            Assert.AreEqual(Answer.Yes, Eat.Edible(EatView.Of(rows, sp, rules), 1, 0));          // off its menu, it hunts: by the bodies (8 times heavier)
            rows.Weight[1] = 1.5;
            Assert.AreEqual(Answer.No, Eat.Edible(EatView.Of(rows, sp, rules), 1, 0));           // too near its own weight
            rows.Weight[1] = 8.0;
            Assert.AreEqual(Answer.AskHost, Eat.Fears(EatView.Of(rows, sp, rules), 0, 1), "the host's say on fear is not the diet's");
            rules.Packed += EatRules.Fears;
            Assert.AreEqual(Answer.Yes, Eat.Fears(EatView.Of(rows, sp, rules), 0, 1));
            rules.Packed = EatRules.ModeMenus;
            Assert.AreEqual(Answer.No, Eat.Edible(EatView.Of(rows, sp, rules), 1, 0));           // menus alone (no hooks)
        }

        [Test]
        public void RowsGrowAndKeepWhatIsThere()
        {
            var rows = new CreatureRows(4);
            Assert.AreEqual(256, rows.Capacity);
            rows.Weight[255] = 3.0; rows.Flags[7] = EatFlags.Sting;
            rows.Reserve(300);
            Assert.AreEqual(512, rows.Capacity);
            Assert.AreEqual(512, rows.Weight.Length);
            Assert.AreEqual(3.0, rows.Weight[255]);
            Assert.AreEqual(EatFlags.Sting, rows.Flags[7]);
        }
    }
}
