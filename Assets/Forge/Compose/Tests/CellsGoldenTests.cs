// Forge.Compose tests: Compose's data model (packages/kit/creature-cells.js and the page's own pools and rings) against the web,
// for every sheet Compose offers.
using System.Collections.Generic;
using Forge.Core;
using NUnit.Framework;
using F = Forge.Compose.Tests.ComposeFixtures;

namespace Forge.Compose.Tests
{
    public class CellsGoldenTests
    {
        [Test]
        public void Species_list_and_pools_match_the_web()
        {
            var kit = F.Kit(); var j = F.Load("kit.json");
            F.SameList(j["species"], kit.Species, "species");
            F.SameList(j["pool"]["c"], kit.PoolC, "pool c");
            F.SameList(j["pool"]["l"], kit.PoolL, "pool l");
        }

        [Test]
        public void Body_plans_match_the_web()
        {
            var kit = F.Kit(); var all = F.Load("cells.json");
            foreach (var sheet in all.Keys)
            {
                var w = all[sheet]["plan"]; var pl = kit.Plan(sheet);
                F.SameList(w["spine"], pl.spine, sheet + " spine"); F.SameList(w["halo"], pl.halo, sheet + " halo"); F.SameList(w["body"], pl.body, sheet + " body");
                F.Same(w["sides"].Count, pl.sides.Count, sheet + " sides");
                for (int i = 0; i < pl.sides.Count; i++) { F.Same(w["sides"][i][0].AsString, pl.sides[i].Key, sheet + " side " + i); F.Same(w["sides"][i][1].AsInt, pl.sides[i].Value, sheet + " side row " + i); }
                F.Same(w["det"].Count, pl.det.Count, sheet + " det");
                foreach (var k in w["det"].Keys) { List<string> l; Assert.IsTrue(pl.det.TryGetValue(k, out l), sheet + ": no details list for " + k); F.SameList(w["det"][k], l, sheet + " det " + k); }
                int lo, hi; CreatureCells.SegRange(pl, out lo, out hi);
                F.Same(all[sheet]["segRange"][0].AsInt, lo, sheet + " segs lo"); F.Same(all[sheet]["segRange"][1].AsInt, hi, sheet + " segs hi");
            }
        }

        [Test]
        public void Grid_cells_match_the_web()
        {
            var kit = F.Kit(); var all = F.Load("cells.json");
            foreach (var sheet in all.Keys)
                foreach (var segsKey in all[sheet]["cells"].Keys)
                {
                    var w = all[sheet]["cells"][segsKey]; var cells = CreatureCells.Cells(kit.Plan(sheet), int.Parse(segsKey));
                    string what = sheet + " segs " + segsKey;
                    F.Same(w.Count, cells.Count, what + " cells");
                    for (int i = 0; i < cells.Count; i++)
                    {
                        var c = cells[i]; var x = w[i];
                        F.Same(x[0].AsString, c.key, what + " key " + i); F.Same(x[1].AsString, c.id, what + " id " + i); F.Same(x[2].AsString, c.side, what + " side " + i);
                        F.Same(x[3].AsInt, c.row, what + " row " + i); F.Same(x[4].AsInt, c.copy, what + " copy " + i); F.Same(x[5].AsString, c.label, what + " label " + i);
                        F.Near(x[6].AsDouble, c.gx, what + " gx " + i); F.Near(x[7].AsDouble, c.gy, what + " gy " + i);
                    }
                }
        }

        [Test]
        public void Composed_creatures_match_the_web()
        {
            var kit = F.Kit(); var all = F.Load("cells.json");
            foreach (var sheet in all.Keys)
            {
                int n = 0;
                foreach (var c in all[sheet]["compose"].Items)
                {
                    var d = F.Design(sheet, c["edits"]); var placed = kit.Place(d); var w = c["placed"];
                    string what = sheet + " design " + n++;
                    F.Same(w.Count, placed.Count, what + " placements");
                    for (int i = 0; i < placed.Count; i++)
                    {
                        var p = placed[i]; var x = w[i];
                        F.Same(x[0].AsString, p.part, what + " part " + i); F.Near(x[1].AsDouble, p.x, what + " x " + i); F.Near(x[2].AsDouble, p.y, what + " y " + i);
                        F.Near(x[3].AsDouble, p.scale, what + " scale " + i); F.Same(x[4].AsString, p.side, what + " side " + i); F.Same(x[5].AsString, p.role, what + " role " + i); F.Same(x[6].AsString, p.cell, what + " cell " + i);
                        // the layout the page saves: rounded as JavaScript rounds it, so compared exactly
                        var l = c["layout"][i];
                        F.Checked += 3;
                        if (l["x"].AsDouble != ComposeDesign.ToFixed(p.x, 2) || l["y"].AsDouble != ComposeDesign.ToFixed(p.y, 2) || l["scale"].AsDouble != ComposeDesign.ToFixed(p.scale, 3))
                            Assert.Fail(what + " saved layout " + i + ": web " + l + ", here " + ComposeDesign.ToFixed(p.x, 2) + " " + ComposeDesign.ToFixed(p.y, 2) + " " + ComposeDesign.ToFixed(p.scale, 3));
                    }
                    var b = kit.Bounds(placed);
                    if (placed.Count > 0) for (int i = 0; i < 4; i++) F.Near(c["bounds"][i].AsDouble, b[i], what + " bounds " + i);
                }
            }
        }

        [Test]
        public void Cell_rings_match_the_web()
        {
            var kit = F.Kit(); var all = F.Load("cells.json");
            foreach (var sheet in all.Keys)
                foreach (var c in all[sheet]["rings"].Items)
                {
                    var d = F.Design(sheet, c["edits"]); var ring = kit.Ring(d, c["key"].AsString);
                    if (c["got"].Kind != JsonKind.Array) { F.Same(true, ring == null, sheet + " ring " + c["key"].AsString + " is none"); continue; }
                    Assert.IsTrue(ring != null, sheet + ": no ring for " + c["key"].AsString);
                    F.SameList(c["got"], ring, sheet + " ring " + c["key"].AsString);
                }
        }
    }
}
