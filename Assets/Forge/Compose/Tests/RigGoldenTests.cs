// Forge.Compose tests: a composed creature's swimming rig against the web's own buildSpecies (pipeline/lib/rig.mjs), fed the same
// drawings. Which parts sway, which is the head and the tail (the manifest) follows from-kit.mjs; the generator writes that part
// out for placements (marked MIRROR there), then hands it to the web's buildSpecies. Rows are compared within 1e-6 of the length.
using System;
using System.Collections.Generic;
using Forge.Core;
using NUnit.Framework;
using F = Forge.Compose.Tests.ComposeFixtures;

namespace Forge.Compose.Tests
{
    public class RigGoldenTests
    {
        public static double WorstRow;   // the largest difference seen, as a share of the creature's length

        [Test]
        public void Rig_rows_match_the_web()
        {
            var kit = F.Kit(); int ci = 0;
            foreach (var c in F.Load("rig.json").Items)
            {
                string sheet = c["sheet"].AsString; double len = c["len"].AsDouble;
                var d = F.Design(sheet, c["edits"]); var placed = kit.Place(d);
                F.Same(c["placed"].Count, placed.Count, "rig " + ci + " placements");
                var art = new Dictionary<string, IList<ArtStroke>>();
                foreach (var id in c["art"].Keys) { var l = new List<ArtStroke>(); foreach (var poly in c["art"][id].Items) { var pts = new double[poly.Count]; for (int i = 0; i < pts.Length; i++) pts[i] = poly[i].AsDouble; l.Add(new ArtStroke { closed = true, pts = pts }); } art[id] = l; }
                // the web's catalogue feature for each part comes with the fixture's kit; parts with no drawing are not in art
                var plan = ComposeRig.Build("t", placed, kit.Part, id => { IList<ArtStroke> a; return art.TryGetValue(id, out a) ? a : null; }, len, c["y0"].AsDouble);
                string what = "rig " + ci + " (" + sheet + ")";
                F.Same(c["ids"].Count, plan.parts.Count, what + " parts");
                double tol = 1e-6 * len;
                for (int i = 0; i < plan.parts.Count; i++)
                {
                    var r = plan.parts[i]; var t = c["partTex"]; int o = i * 16;
                    F.Same(c["ids"][i].AsString, r.id, what + " id " + i);
                    F.Same(c["rows"][i][0].AsInt, r.placement, what + " placement " + i); F.Same(c["rows"][i][1].AsInt == 1, r.mirrored, what + " mirrored " + i);
                    F.Same(t[o].AsInt, r.group, what + " group " + i); F.Same(t[o + 1].AsInt, r.side, what + " side " + i);
                    double[] want = { t[o + 2].AsDouble, t[o + 3].AsDouble, t[o + 4].AsDouble, t[o + 5].AsDouble, t[o + 11].AsDouble };
                    double[] got = { r.anchorX, r.anchorY, r.rangeLo, r.rangeHi, r.spineY };
                    for (int k = 0; k < 5; k++)
                    {
                        F.Checked++;
                        double diff = Math.Abs(want[k] - got[k]);
                        if (double.IsNaN(diff) || diff > tol) Assert.Fail(what + " part " + i + " value " + k + ": web " + want[k].ToString("R") + ", here " + got[k].ToString("R"));
                        WorstRow = Math.Max(WorstRow, diff / len);
                    }
                    F.Near(t[o + 8].AsDouble, r.beatAmp, what + " beat " + i); F.Near(t[o + 9].AsDouble, r.phase, what + " phase " + i); F.Near(t[o + 10].AsDouble, r.parent, what + " parent " + i);
                }
                for (int k = 0; k < 4; k++)
                {
                    F.Checked++;
                    double diff = Math.Abs(c["bounds"][k].AsDouble - plan.bounds[k]);
                    if (double.IsNaN(diff) || diff > tol) Assert.Fail(what + " bounds " + k + ": web " + c["bounds"][k].AsDouble.ToString("R") + ", here " + plan.bounds[k].ToString("R"));
                    WorstRow = Math.Max(WorstRow, diff / len);
                }
                ci++;
            }
        }
    }
}
