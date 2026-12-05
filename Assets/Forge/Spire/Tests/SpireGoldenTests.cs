// Forge.Spire tests: the port against the web, form by form (see SpireFixtures.cs for what is compared and how closely).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using Forge.Core;
using Forge.Spire;

namespace Forge.Spire.Tests
{
    public class SpireGoldenTests
    {
        static SpireGenome Genome(JsonNode rec) { return SpireGenerator.NewGenome(rec["form"].AsString, rec["seed"].AsDouble, SpireFixtures.Kit); }
        static string Name(JsonNode rec) { return rec["form"].AsString + " " + rec["seed"].AsInt; }

        // ---- the genome: the seeded picks, in the web's order ----
        public static SpireDiff GenomeDiff(string form)
        {
            var d = new SpireDiff();
            foreach (var rec in SpireFixtures.Cases(form))
            {
                var g = Genome(rec);
                d.Tree(Name(rec) + " genome", ForgeJson.Parse(SpireGenomeJson.Write(g)), rec["genome"]);
                // and read back from the web's own JSON it is the same genome
                d.Tree(Name(rec) + " genome read", ForgeJson.Parse(SpireGenomeJson.Write(SpireGenomeJson.From(rec["genome"]))), rec["genome"]);
            }
            return d;
        }

        // ---- the layout: every list, every item ----
        public static SpireDiff LayoutDiff(string form)
        {
            var d = new SpireDiff();
            foreach (var rec in SpireFixtures.Cases(form))
            {
                string n = Name(rec) + " layout "; var w = rec["layout"];
                var L = SpireLayout.Layout(Genome(rec), SpireFixtures.Kit);
                d.Same(n + "items", L.items.Count, w["items"].AsDouble); d.Same(n + "bands", L.bands.Count, w["bands"].AsDouble); d.Same(n + "rails", L.rails.Count, w["rails"].AsDouble);
                d.Same(n + "wraps", L.wraps.Count, w["wraps"].AsDouble); d.Same(n + "drops", L.drops.Count, w["drops"].AsDouble); d.Same(n + "solids", L.solids.Count, w["solids"].AsDouble);
                d.Same(n + "profiles", L.profiles.Count, w["profiles"].AsDouble); d.Same(n + "arches", L.arches.Count, w["arches"].AsDouble); d.Same(n + "planes", L.planes.Count, w["planes"].AsDouble); d.Same(n + "boxes", L.boxes.Count, w["boxes"].AsDouble);
                d.Rel(n + "top", L.top, w["top"].AsDouble); d.Rel(n + "reach", L.reach, w["reach"].AsDouble); d.Rel(n + "crownY", L.crownY, w["crownY"].AsDouble); d.Rel(n + "coreHalf", L.coreHalf, w["coreHalf"].AsDouble);
                if (d.bad > 0) continue;
                for (int i = 0; i < L.items.Count; i++)
                {
                    var it = L.items[i]; string at = n + "item " + i + " ";
                    d.Same(at + "part", it.p.id, w["itemParts"][i].AsString); d.Same(at + "sec", it.sec, w["itemSecs"][i].AsString); d.Same(at + "mirror", it.mirror ? 1 : 0, w["itemMirror"][i].AsDouble);
                    var q = w["itemNums"]; d.Rel(at + "x", it.x, q[i * 5].AsDouble); d.Rel(at + "y", it.y, q[i * 5 + 1].AsDouble); d.Rel(at + "s", it.s, q[i * 5 + 2].AsDouble); d.Rel(at + "rot", it.rot, q[i * 5 + 3].AsDouble); d.Rel(at + "op", it.op, q[i * 5 + 4].AsDouble);
                }
                for (int i = 0; i < L.rails.Count; i++) { var q = w["railNums"]; d.Rel(n + "rail " + i + " y", L.rails[i].y, q[i * 3].AsDouble); d.Rel(n + "rail " + i + " r", L.rails[i].r, q[i * 3 + 1].AsDouble); d.Rel(n + "rail " + i + " w", L.rails[i].w, q[i * 3 + 2].AsDouble); }
                for (int i = 0; i < L.solids.Count; i++) { var q = w["solidNums"]; var s = L.solids[i]; d.Rel(n + "solid " + i + " y0", s.y0, q[i * 4].AsDouble); d.Rel(n + "solid " + i + " y1", s.y1, q[i * 4 + 1].AsDouble); d.Rel(n + "solid " + i + " r0", s.r0, q[i * 4 + 2].AsDouble); d.Rel(n + "solid " + i + " r1", s.r1, q[i * 4 + 3].AsDouble); }
                for (int i = 0; i < L.wraps.Count; i++) { var q = w["wrapNums"]; var s = L.wraps[i]; d.Same(n + "wrap " + i + " part", s.p.id, w["wrapParts"][i].AsString); d.Rel(n + "wrap " + i + " y", s.y, q[i * 3].AsDouble); d.Rel(n + "wrap " + i + " r", s.r, q[i * 3 + 1].AsDouble); d.Rel(n + "wrap " + i + " s", s.s, q[i * 3 + 2].AsDouble); }
                for (int i = 0; i < L.bands.Count; i++)
                {
                    var q = w["bandNums"]; var s = L.bands[i]; d.Same(n + "band " + i + " cornice", s.cornice != null ? s.cornice.id : "", w["bandCornice"][i].AsString);
                    d.Rel(n + "band " + i + " yTop", s.yTop, q[i * 4].AsDouble); d.Rel(n + "band " + i + " yBot", s.yBot, q[i * 4 + 1].AsDouble); d.Rel(n + "band " + i + " half", s.half, q[i * 4 + 2].AsDouble); d.Rel(n + "band " + i + " rOut", double.IsNaN(s.rOut) ? -1 : s.rOut, q[i * 4 + 3].AsDouble);
                }
                var flat = new List<double>(); foreach (var p in L.profiles) { flat.Add(p.k); flat.Add(p.w); flat.Add(p.pts.Length / 2); flat.AddRange(p.pts); }
                d.Same(n + "profile numbers", flat.Count, w["profileNums"].Count); if (flat.Count == w["profileNums"].Count) for (int i = 0; i < flat.Count; i++) d.Rel(n + "profile number " + i, flat[i], w["profileNums"][i].AsDouble);
                flat.Clear(); foreach (var a in L.arches) { flat.Add(a.r); flat.Add(a.n); flat.Add(a.w); flat.Add(a.pts.Length / 2); flat.AddRange(a.pts); }
                d.Same(n + "arch numbers", flat.Count, w["archNums"].Count); if (flat.Count == w["archNums"].Count) for (int i = 0; i < flat.Count; i++) d.Rel(n + "arch number " + i, flat[i], w["archNums"][i].AsDouble);
            }
            return d;
        }

        static void Lines(SpireDiff d, string n, SpireDef def, JsonNode w, bool body)
        {
            d.Same(n + "segments", def.Segments, w["segments"].AsDouble);
            d.Rel(n + "top", def.top, w["top"].AsDouble); d.Rel(n + "reach", def.reach, w["reach"].AsDouble); d.Rel(n + "crownY", def.crownY, w["crownY"].AsDouble);
            if (def.Segments != w["segments"].AsInt) return;
            d.Sum(n + "sum of points", SpireDiff.SumAbs(def.linePositions), w["sumAbs"].AsDouble); d.Sum(n + "sum of colours", SpireDiff.SumAbs(def.lineColors), w["sumCol"].AsDouble);
            d.Sampled(n + "point", def.linePositions, 6, w["pos"], true); d.Sampled(n + "colour", def.lineColors, 6, w["col"], false);
            if (!body) return;
            var b = w["body"]; var B = def.body;
            d.Same(n + "body vertices", B.positions.Length / 3, b["verts"].AsDouble); d.Same(n + "body indices", B.indices.Length, b["indices"].AsDouble);
            if (B.positions.Length / 3 != b["verts"].AsInt || B.indices.Length != b["indices"].AsInt) return;
            d.Same(n + "body index checksum", SpireDiff.SumInt(B.indices), b["indexSum"].AsDouble);
            d.Sum(n + "body sum", SpireDiff.SumAbs(B.positions), b["sumAbs"].AsDouble); d.Sum(n + "body wall sum", SpireDiff.SumAbs(B.uv), b["sumUv"].AsDouble);
            d.Sampled(n + "body point", B.positions, 3, b["pos"], true); d.Sampled(n + "body normal", B.normals, 3, b["nrm"], false); d.Sampled(n + "body wall", B.uv, 2, b["uv"], true);
        }

        // ---- the drawing: every line, and the lathed body ----
        public static SpireDiff LinesDiff(string form)
        {
            var d = new SpireDiff();
            foreach (var rec in SpireFixtures.Cases(form)) Lines(d, Name(rec) + " lines ", SpireBuild.Build(Genome(rec), SpireFixtures.Kit), rec["lines"], true);
            return d;
        }
        public static SpireDiff LightLinesDiff(string form)
        {
            var d = new SpireDiff();
            foreach (var rec in SpireFixtures.Cases(form)) Lines(d, Name(rec) + " lines at detail 3 ", SpireBuild.Build(Genome(rec), SpireFixtures.Kit, new SpireBuildOptions { detail = 3 }), rec["lines3"], false);
            return d;
        }

        // ---- the solids: the kit parts through PartSolid and the same maps ----
        public static SpireDiff SolidDiff(string form, List<string> times = null)
        {
            var d = new SpireDiff();
            foreach (var rec in SpireFixtures.Cases(form))
            {
                var w = rec["solid"]; if (w.IsNull) continue;
                string n = Name(rec) + " solid ";
                var def = SpireBuild.Build(Genome(rec), SpireFixtures.Kit, new SpireBuildOptions { detail = 3, solid = true, solidDetail = 0.6 });
                var m = def.solid; var st = m.stats;
                if (times != null) times.Add(Name(rec).PadRight(20) + def.buildMs.ToString("F0").PadLeft(6) + " ms  (node " + w["ms"].AsDouble.ToString("F0") + ")  " + st.parts + " parts, " + st.bakes + " bakes, " + st.tris + " triangles, " + st.verts + " vertices, " + def.Segments + " + " + m.lines.Length / 6 + " line segments, " + def.groups + " groups");
                d.Same(n + "line segments left", def.Segments, w["segments"].AsDouble); d.Same(n + "parts", st.parts, w["parts"].AsDouble);
                d.Same(n + "triangles", st.tris, w["tris"].AsDouble); d.Same(n + "vertices", st.verts, w["verts"].AsDouble); d.Same(n + "holes", st.holes, w["holes"].AsDouble); d.Same(n + "panes", st.panes, w["panes"].AsDouble);
                d.Same(n + "lines on the solids", m.lines.Length / 6, w["solidLines"].AsDouble);
                foreach (var s in w["bySec"].Items)
                {
                    int[] mine; if (!st.bySec.TryGetValue(s["sec"].AsString, out mine)) mine = new int[2];
                    d.Same(n + s["sec"].AsString + " parts", mine[0], s["parts"].AsDouble); d.Same(n + s["sec"].AsString + " triangles", mine[1], s["tris"].AsDouble);
                }
                if (d.bad > 0) continue;
                d.Same(n + "index checksum", SpireDiff.SumInt(m.indices), w["indexSum"].AsDouble); d.Same(n + "section checksum", SpireDiff.SumInt(m.sec), w["sumSec"].AsDouble);
                int stride = w["triStride"].AsInt, k = 0; var tri = w["tri"];
                for (int i = 0; i < m.indices.Length / 3; i += stride, k += 3) { d.Same(n + "triangle " + i, m.indices[i * 3], tri[k].AsDouble); d.Same(n + "triangle " + i, m.indices[i * 3 + 1], tri[k + 1].AsDouble); d.Same(n + "triangle " + i, m.indices[i * 3 + 2], tri[k + 2].AsDouble); }
                d.Sum(n + "sum of lines left", SpireDiff.SumAbs(def.linePositions), w["lineSum"].AsDouble);
                d.Sum(n + "sum of points", SpireDiff.SumAbs(m.positions), w["sumPos"].AsDouble); d.Sum(n + "sum of ao", SpireDiff.SumAbs(m.ao), w["sumAo"].AsDouble);
                d.Sum(n + "sum of thickness", SpireDiff.SumAbs(m.thin), w["sumThin"].AsDouble); d.Sum(n + "sum of join", SpireDiff.SumAbs(m.join), w["sumJoin"].AsDouble); d.Sum(n + "sum of solid lines", SpireDiff.SumAbs(m.lines), w["solidLineSum"].AsDouble);
                d.Sampled(n + "point", m.positions, 3, w["pos"], true); d.Sampled(n + "normal", m.normals, 3, w["nrm"], false); d.Sampled(n + "ao", m.ao, 1, w["ao"], false);
                d.Sampled(n + "thickness", m.thin, 1, w["thin"], false); d.Sampled(n + "blend", m.blend, 3, w["blend"], false); d.Sampled(n + "join", m.join, 1, w["join"], false);
                d.Sampled(n + "solid line", m.lines, 6, w["lines"], true);
            }
            return d;
        }

        // ---- this port's own additions, checked against themselves ----

        /// <summary>
        /// Every placement of a group is the group's first turned about the axis by (turn - first.turn): the rule the runtime draws
        /// repeated ornament by. Lines: point for point. Solids: vertex for vertex for a wall relief; a fin's mirrored twin is its
        /// fin a half turn round with front and back exchanged.
        /// </summary>
        public static double GroupError(SpireDef def, out int checkedGroups, out int instances)
        {
            var first = new Dictionary<int, SpirePlacement>(); double worst = 0; checkedGroups = 0; instances = 0;
            foreach (var p in def.placements)
            {
                SpirePlacement f;
                if (!first.TryGetValue(p.group, out f)) { first[p.group] = p; checkedGroups++; continue; }
                instances++;
                if (p.solid != f.solid || p.lineCount != f.lineCount || p.vertexCount != f.vertexCount || p.indexCount != f.indexCount || p.solidLineCount != f.solidLineCount) return double.PositiveInfinity;
                double t = p.turn - f.turn, c = Math.Cos(t), s = Math.Sin(t);
                Func<float[], int, int, double> at = (arr, a, b) =>
                {
                    double x = arr[a], y = arr[a + 1], z = arr[a + 2];
                    double dx = x * c + z * s - arr[b], dy = y - arr[b + 1], dz = -x * s + z * c - arr[b + 2];
                    return Math.Sqrt(dx * dx + dy * dy + dz * dz);
                };
                for (int i = 0; i < p.lineCount * 2; i++) worst = Math.Max(worst, at(def.linePositions, (f.lineStart * 2 + i) * 3, (p.lineStart * 2 + i) * 3));
                if (!p.solid) continue;
                var m = def.solid; bool twin = p.side != f.side; int half = p.vertexCount / 2;
                for (int i = 0; i < p.vertexCount; i++)
                {
                    int j = twin ? (i + half) % p.vertexCount : i;
                    worst = Math.Max(worst, at(m.positions, (f.vertexStart + i) * 3, (p.vertexStart + j) * 3));
                }
            }
            return worst;
        }

        [TestCase("lighthouse")] [TestCase("spire")] [TestCase("hive")] [TestCase("shrine")] [TestCase("rotunda")] [TestCase("pagoda")] [TestCase("gothic")] [TestCase("hall")] [TestCase("gate")]
        public void Genome_matches_the_web(string form) { GenomeDiff(form).Check(form + " genome"); }

        [TestCase("lighthouse")] [TestCase("spire")] [TestCase("hive")] [TestCase("shrine")] [TestCase("rotunda")] [TestCase("pagoda")] [TestCase("gothic")] [TestCase("hall")] [TestCase("gate")]
        public void Layout_matches_the_web(string form) { LayoutDiff(form).Check(form + " layout"); }

        [TestCase("lighthouse")] [TestCase("spire")] [TestCase("hive")] [TestCase("shrine")] [TestCase("rotunda")] [TestCase("pagoda")] [TestCase("gothic")] [TestCase("hall")] [TestCase("gate")]
        public void Lines_and_body_match_the_web(string form) { LinesDiff(form).Check(form + " lines"); }

        [TestCase("lighthouse")] [TestCase("spire")] [TestCase("hive")] [TestCase("shrine")] [TestCase("rotunda")] [TestCase("pagoda")] [TestCase("gothic")] [TestCase("hall")] [TestCase("gate")]
        public void Light_lines_match_the_web(string form) { LightLinesDiff(form).Check(form + " lines at detail 3"); }

        [TestCase("lighthouse")] [TestCase("spire")] [TestCase("hive")] [TestCase("shrine")] [TestCase("rotunda")] [TestCase("pagoda")] [TestCase("gothic")] [TestCase("hall")] [TestCase("gate")]
        public void Solids_match_the_web(string form) { SolidDiff(form).Check(form + " solids"); }

        [Test]
        public void Fixed2_is_the_webs_toFixed()
        {
            var f = SpireFixtures.Golden["fixed2"]; int bad = 0; string first = null;
            for (int i = 0; i + 1 < f.Count; i += 2) { double got = SpireGenerator.Fixed2(f[i].AsDouble), want = f[i + 1].AsDouble; if (got != want) { bad++; if (first == null) first = f[i].AsDouble.ToString("R") + " -> " + got + ", web " + want; } }
            Assert.IsTrue(bad == 0, bad + " of " + f.Count / 2 + " differ; first: " + first);
        }

        [Test]
        public void Seed_zero_is_the_webs_stream()
        {
            var z = SpireFixtures.Golden["zero"]; var R = new SpireGenerator.Stream(0);
            for (int i = 0; i < z.Count; i++) { double got = R.Next(); Assert.IsTrue(got == z[i].AsDouble, "draw " + i + ": " + got + ", web " + z[i].AsDouble); }
        }

        [TestCase("lighthouse")] [TestCase("spire")] [TestCase("hive")] [TestCase("shrine")] [TestCase("rotunda")] [TestCase("pagoda")] [TestCase("gothic")] [TestCase("hall")] [TestCase("gate")]
        public void A_group_is_its_first_placement_turned(string form)
        {
            var kit = SpireFixtures.Kit; var g = SpireGenerator.NewGenome(form, 1, kit); int groups, inst;
            double e = GroupError(SpireBuild.Build(g, kit), out groups, out inst);
            Assert.IsTrue(e < 1e-4, form + " lines: a placement is " + e + " m from its group's first, turned");
            e = GroupError(SpireBuild.Build(g, kit, new SpireBuildOptions { detail = 3, solid = true }), out groups, out inst);
            Assert.IsTrue(e < 1e-4, form + " solids: a placement is " + e + " m from its group's first, turned");
        }

        [TestCase("lighthouse")] [TestCase("spire")] [TestCase("hive")] [TestCase("shrine")] [TestCase("rotunda")] [TestCase("pagoda")] [TestCase("gothic")] [TestCase("hall")] [TestCase("gate")]
        public void Tiers_and_climb_profile_are_sound(string form)
        {
            var kit = SpireFixtures.Kit; var def = SpireBuild.Build(SpireGenerator.NewGenome(form, 7, kit), kit);
            var pr = def.climbProfile;
            Assert.IsTrue(pr.Length >= 4 && pr.Length % 2 == 0, "a profile needs two points");
            for (int i = 0; i < pr.Length; i += 2)
            {
                Assert.IsTrue(!double.IsNaN(pr[i]) && pr[i] > 0 && pr[i] <= def.reach + 1e-6, "radius " + pr[i] + " at point " + i / 2 + " (reach " + def.reach + ")");
                Assert.IsTrue(pr[i + 1] >= -1e-9 && pr[i + 1] <= def.top + 1e-6, "height " + pr[i + 1]);
                if (i >= 2) Assert.IsTrue(pr[i + 1] >= pr[i - 1] - 1e-9, "the profile goes down at point " + i / 2);
            }
            Assert.IsTrue(Math.Abs(pr[1]) < 1e-9, "the profile starts on the ground");
            Assert.IsTrue(def.layout.tiers.Count >= 2, "tiers");
            foreach (var p in def.placements) Assert.IsTrue(p.tier >= 0 && p.tier < def.layout.tiers.Count && p.sector >= 0 && p.sector < p.around, "a placement without a tier or sector: " + p.sec + " " + p.part.id);
        }
    }
}
