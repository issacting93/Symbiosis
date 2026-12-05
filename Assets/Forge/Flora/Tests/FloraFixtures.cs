// Forge.Flora tests: the golden fixtures (the web's own JavaScript, run in Node, recorded: Tools~/generate-fixtures.mjs) and the
// comparison of one grown plant against its record. No UnityEngine: the same file compiles in a console harness.
//
// Where things are: the fixtures in FORGE_FLORA_FIXTURES if set, else Assets/Forge/Flora/Tests/Fixtures under the working directory
// (the Unity project root, where the editor's test runner runs); the data in FORGE_FLORA_DATA if set, else Assets/Forge/Data/flora.
//
// What is compared, and how closely. The fixtures were made on x86 in V8; the tests run under Unity's Mono on whatever machine.
//   exactly      every count: lines, segments, points, leaf lines, limb lines, limbs, limb points, fills, and the geometry sizes at
//                each level of detail. These come from the random stream and from + - * / and square roots, the same everywhere.
//   within 1     a line's points (whole thousandths of the plant's height): a value on a rounding edge may fall either way when
//                sin, cos, atan2, acos, exp or pow differ from V8's in the last bit
//   within 2e-3  a line's plane origin and a limb's points (thousandths, kept as 32-bit floats); within 2e-5 a plane's directions
// No number is compared by its bits and no NaN is compared at all (a NaN in a result fails the test).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Forge.Core;
using Forge.Flora;

namespace Forge.Flora.Tests
{
    public static class FloraFixtures
    {
        static string Dir(string env, params string[] rel)
        {
            string dir = Environment.GetEnvironmentVariable(env);
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(rel);
            return dir;
        }
        static JsonNode _golden; static FloraLibrary _lib;
        public static JsonNode Golden
        {
            get
            {
                if (_golden != null) return _golden;
                string path = Path.Combine(Dir("FORGE_FLORA_FIXTURES", "Assets", "Forge", "Flora", "Tests", "Fixtures"), "flora_golden.json");
                if (!File.Exists(path)) throw new FileNotFoundException("Flora fixture not found: " + Path.GetFullPath(path) + " (set FORGE_FLORA_FIXTURES, or run from the Unity project root)");
                return _golden = ForgeJson.Parse(File.ReadAllText(path, Encoding.UTF8));
            }
        }
        public static FloraLibrary Library
        {
            get
            {
                if (_lib != null) return _lib;
                string path = Path.Combine(Dir("FORGE_FLORA_DATA", "Assets", "Forge", "Data", "flora"), "flora.json");
                if (!File.Exists(path)) throw new FileNotFoundException("flora.json not found: " + Path.GetFullPath(path) + " (set FORGE_FLORA_DATA, or run from the Unity project root)");
                return _lib = FloraLibrary.Parse(File.ReadAllText(path, Encoding.UTF8));
            }
        }

        /// <summary>The recipe a record was grown from: the preset, with the record's seed (and, for a short run, its few points and long steps).</summary>
        public static FloraValue Recipe(JsonNode rec)
        {
            var p = Library.Preset(rec["key"].AsString); if (p == null) throw new ArgumentException("no preset " + rec["key"].AsString);
            var r = p.Clone(); r.Set("seed", rec["seed"].AsDouble);
            if (rec["points40"].AsBool) { r.Set("points", 40); r.Set("step", 0.06); r.Set("kill", 0.09); }
            return r;
        }
    }

    /// <summary>What one comparison found: counts that differ (must be none), and the largest difference of each kind of number.</summary>
    public sealed class FloraDiff
    {
        public int countsBad, nan, compared;
        public double maxPoint, maxOrigin, maxDir, maxLimb, maxBound, maxSum;
        public int pointsOff;      // line points one unit off (a rounding edge)
        public readonly List<string> notes = new List<string>();

        public const double PointTol = 1, OriginTol = 2e-3, DirTol = 2e-5, LimbTol = 2e-3, BoundTol = 1.01;

        void Count(string what, double want, double got) { if (want != got) { countsBad++; if (notes.Count < 8) notes.Add(what + ": web " + want + ", here " + got); } }
        double Num(double want, double got, ref double max, string what)
        {
            compared++;
            if (double.IsNaN(got) || double.IsInfinity(got)) { nan++; if (notes.Count < 8) notes.Add(what + " is " + got); return 0; }
            double d = Math.Abs(want - got); if (d > max) max = d; return d;
        }

        public void Plant(JsonNode rec, PlantDef def, bool geometry = true)
        {
            string id = rec["key"].AsString + " s" + rec["seed"].AsInt;
            int n = def.lines.Length, pts = 0, l1 = 0, l2 = 0; double sx = 0, sy = 0, sa = 0;
            for (int i = 0; i < n; i++)
            {
                var a = def.lines[i]; pts += a.Length / 2;
                for (int j = 0; j + 1 < a.Length; j += 2) { sx += a[j]; sy += a[j + 1]; sa += Math.Abs(a[j]) + Math.Abs(a[j + 1]); }
                if (def.still != null) { if (def.still[i] == 1) l1++; else if (def.still[i] == 2) l2++; }
            }
            Count(id + " flat", rec["flat"].AsBool ? 1 : 0, def.frame == null ? 1 : 0);
            Count(id + " lines", rec["lines"].AsDouble, n); Count(id + " segs", rec["segs"].AsDouble, def.segs); Count(id + " points", rec["points"].AsDouble, pts);
            Count(id + " leaf lines", rec["leafLines"].AsDouble, def.LeafLines); Count(id + " limb lines", rec["limbLines"].AsDouble, l1); Count(id + " frames", rec["frames"].AsDouble, l2);
            Count(id + " limbs", rec["limbs"].AsDouble, def.limbs != null ? def.limbs.Length : 0); Count(id + " limb points", rec["limbPoints"].AsDouble, def.LimbPoints);
            Count(id + " fills", rec["fills"].AsDouble, def.Fills);
            Num(rec["wide"].AsDouble, def.wide, ref maxBound, id + " wide"); Num(rec["tall"].AsDouble, def.tall, ref maxBound, id + " tall");
            var b = def.Bounds; for (int k = 0; k < 6; k++) Num(rec["bounds"][k].AsDouble, b[k], ref maxBound, id + " bounds");
            // the sums move by one for every point that fell the other way at a rounding edge
            Num(rec["sumX"].AsDouble, sx, ref maxSum, id + " sumX"); Num(rec["sumY"].AsDouble, sy, ref maxSum, id + " sumY"); Num(rec["sumAbs"].AsDouble, sa, ref maxSum, id + " sumAbs");
            foreach (var s in rec["sample"].Items)
            {
                int i = s["i"].AsInt; if (i >= n) { countsBad++; continue; }
                var a = def.lines[i]; int m = a.Length / 2;
                Count(id + " line " + i + " points", s["n"].AsDouble, m); if (m != s["n"].AsInt) continue;
                Count(id + " line " + i + " kind", s["still"].AsDouble, def.still != null ? def.still[i] : 0); Count(id + " line " + i + " leaf", s["leaf"].AsDouble, def.leafLine[i]);
                var p = s["pts"];
                for (int j = 0; j < p.Count; j++) { if (Num(p[j].AsDouble, a[j], ref maxPoint, id + " line " + i) != 0) pointsOff++; }
                if (Num(s["last"][0].AsDouble, a[m * 2 - 2], ref maxPoint, id + " line " + i) != 0) pointsOff++;
                if (Num(s["last"][1].AsDouble, a[m * 2 - 1], ref maxPoint, id + " line " + i) != 0) pointsOff++;
                if (def.frame != null && s["frame"].Count == 9)
                    for (int k = 0; k < 9; k++) { if (k < 3) Num(s["frame"][k].AsDouble, def.frame[i * 9 + k], ref maxOrigin, id + " frame " + i); else Num(s["frame"][k].AsDouble, def.frame[i * 9 + k], ref maxDir, id + " frame " + i); }
            }
            foreach (var s in rec["limbSample"].Items)
            {
                int i = s["i"].AsInt; if (def.limbs == null || i >= def.limbs.Length) { countsBad++; continue; }
                var M = def.limbs[i]; Count(id + " limb " + i + " points", s["n"].AsDouble, M.Length / 5); if (M.Length / 5 != s["n"].AsInt) continue;
                var p = s["pts"];
                for (int j = 0; j < p.Count; j++) { if (j % 5 == 4) Num(p[j].AsDouble * 1000, M[j] * 1000.0, ref maxLimb, id + " limb born"); else Num(p[j].AsDouble, M[j], ref maxLimb, id + " limb " + i); }
            }
            if (geometry)
            {
                var g = FloraGeometry.Of(def, false);
                if (rec["levels"].IsNull) Count(id + " geometry (none for a flat plant)", 0, g == null ? 0 : 1);
                else if (g == null) { countsBad++; notes.Add(id + ": no geometry"); }
                else
                    for (int L = 0; L < 3; L++)
                    {
                        var w = rec["levels"][L];
                        Count(id + " level " + L + " line vertices", w["lines"].AsDouble, g[L].LineVerts); Count(id + " level " + L + " fill vertices", w["fills"].AsDouble, g[L].FillVerts);
                        Count(id + " level " + L + " tube vertices", w["tube"].AsDouble, g[L].TubeVerts); Count(id + " level " + L + " tube indices", w["idx"].AsDouble, g[L].idx.Length);
                    }
            }
        }

        public void Stood(JsonNode rec, FloraStood s, string id)
        {
            Count(id + " plants", rec["count"].AsDouble, s.list.Count); Count(id + " recipes", rec["kinds"].AsDouble, s.kinds);
            double sx = 0, sy = 0, ss = 0; foreach (var p in s.list) { sx += p.x; sy += p.y; ss += p.size; }
            Num(rec["sums"]["x"].AsDouble, sx, ref maxSum, id); Num(rec["sums"]["y"].AsDouble, sy, ref maxSum, id); Num(rec["sums"]["size"].AsDouble * 1000, ss * 1000, ref maxSum, id);
            foreach (var w in rec["sample"].Items)
            {
                int i = w["i"].AsInt; if (i >= s.list.Count) { countsBad++; continue; }
                var p = s.list[i];
                if (p.def.key != w["key"].AsString) { countsBad++; if (notes.Count < 8) notes.Add(id + " plant " + i + ": web " + w["key"].AsString + ", here " + p.def.key); }
                Num(w["x"].AsDouble, p.x, ref maxPoint, id); Num(w["y"].AsDouble, p.y, ref maxPoint, id); Num(w["size"].AsDouble, p.size, ref maxPoint, id); Num(w["yaw"].AsDouble, p.yaw, ref maxPoint, id);
                Num(w["phase"].AsDouble, p.phase, ref maxPoint, id); Num(w["delay"].AsDouble, p.delay, ref maxPoint, id); Num(w["sway"].AsDouble, p.sway, ref maxPoint, id);
                Num(w["tint"][0].AsDouble, p.r, ref maxDir, id); Num(w["tint"][1].AsDouble, p.g, ref maxDir, id); Num(w["tint"][2].AsDouble, p.b, ref maxDir, id);
            }
        }

        public bool PlantsOk { get { return countsBad == 0 && nan == 0 && maxPoint <= PointTol && maxOrigin <= OriginTol && maxDir <= DirTol && maxLimb <= LimbTol && maxBound <= BoundTol; } }
        public string Summary(string what)
        {
            return what + ": " + compared + " numbers; counts that differ " + countsBad + "; NaN " + nan + "; largest differences: line point " + maxPoint + " (" + pointsOff + " off by one), plane origin " + maxOrigin.ToString("E1") +
                ", plane direction " + maxDir.ToString("E1") + ", limb " + maxLimb.ToString("E1") + ", bounds " + maxBound.ToString("E1") + ", sums " + maxSum.ToString("E1") + (notes.Count > 0 ? " | " + string.Join("; ", notes.ToArray()) : "");
        }
    }
}
