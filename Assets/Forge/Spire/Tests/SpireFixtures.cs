// Forge.Spire tests: the golden fixtures (the web's own JavaScript run in Node, recorded: Tools~/generate-fixtures.mjs) and the
// comparisons. No UnityEngine: the same file compiles in a console harness.
//
// Where things are: the fixtures in FORGE_SPIRE_FIXTURES if set, else Assets/Forge/Spire/Tests/Fixtures under the working directory (the
// Unity project root, where the editor's test runner runs); the kit in FORGE_SPIRE_DATA if set, else Assets/Forge/Data/spire.
//
// What is compared, and how closely. The fixtures were made on x86 in V8; the tests run under Unity's Mono on whatever machine.
//   exactly      the genome's part ids, flags and whole numbers; every count (items, rails, segments, vertices, indices, parts, holes,
//                panes, triangles by section); every sampled triangle's indices and the index checksums; a vertex's section
//   within 1e-9  (relative) the genome's and the layout's numbers: they come from the seeded stream and + - * /, and a few sin / cos
//   within 2e-4  metres: line points, body and solid vertices (32-bit floats; sin, cos and atan2 may differ from V8's in the last bit)
//   within 2e-3  normals, ao, thickness, join weights, colours
//   within 1e-5  (relative) the sums over whole arrays
// No number is compared by its bits and no NaN is compared at all (a NaN in a result fails the test).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Forge.Core;
using Forge.Spire;

namespace Forge.Spire.Tests
{
    public static class SpireFixtures
    {
        static string Dir(string env, params string[] rel)
        {
            string dir = Environment.GetEnvironmentVariable(env);
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(rel);
            return dir;
        }
        static JsonNode _golden; static SpireKit _kit;
        public static JsonNode Golden
        {
            get
            {
                if (_golden != null) return _golden;
                string path = Path.Combine(Dir("FORGE_SPIRE_FIXTURES", "Assets", "Forge", "Spire", "Tests", "Fixtures"), "spire_golden.json");
                if (!File.Exists(path)) throw new FileNotFoundException("Spire fixture not found: " + Path.GetFullPath(path) + " (set FORGE_SPIRE_FIXTURES, or run from the Unity project root)");
                return _golden = ForgeJson.Parse(File.ReadAllText(path, Encoding.UTF8));
            }
        }
        public static SpireKit Kit
        {
            get
            {
                if (_kit != null) return _kit;
                string path = Path.Combine(Dir("FORGE_SPIRE_DATA", "Assets", "Forge", "Data", "spire"), "spire-kit.json");
                if (!File.Exists(path)) throw new FileNotFoundException("spire-kit.json not found: " + Path.GetFullPath(path) + " (set FORGE_SPIRE_DATA, or run from the Unity project root)");
                return _kit = SpireKit.Parse(File.ReadAllText(path, Encoding.UTF8));
            }
        }
        public static IEnumerable<JsonNode> Cases(string form) { foreach (var c in Golden["cases"].Items) if (c["form"].AsString == form) yield return c; }
    }

    /// <summary>What a run of comparisons found: counts that differ (must be none), and the largest difference of each kind of number.</summary>
    public sealed class SpireDiff
    {
        public int bad, nan, compared;
        public double maxPos, maxUnit, maxRel, maxSum;
        public readonly List<string> notes = new List<string>();

        void Note(string s) { bad++; if (notes.Count < 12) notes.Add(s); }
        public void Same(string what, double got, double want) { compared++; if (got != want) Note(what + ": " + got + ", web " + want); }
        public void Same(string what, string got, string want) { compared++; if ((got ?? "") != (want ?? "")) Note(what + ": '" + got + "', web '" + want + "'"); }
        bool Num(string what, double got) { if (double.IsNaN(got) || double.IsInfinity(got)) { nan++; Note(what + " is not a number"); return false; } return true; }
        /// <summary>A number from + - * / and the seeded stream: relative 1e-9.</summary>
        public void Rel(string what, double got, double want)
        {
            compared++; if (!Num(what, got)) return;
            double d = Math.Abs(got - want) / Math.Max(1, Math.Abs(want)); if (d > maxRel) maxRel = d;
            if (d > 1e-9) Note(what + ": " + got.ToString("R") + ", web " + want.ToString("R"));
        }
        /// <summary>A whole array's sum: relative 1e-5.</summary>
        public void Sum(string what, double got, double want)
        {
            compared++; if (!Num(what, got)) return;
            double d = Math.Abs(got - want) / Math.Max(1, Math.Abs(want)); if (d > maxSum) maxSum = d;
            if (d > 1e-5) Note(what + ": " + got.ToString("R") + ", web " + want.ToString("R"));
        }
        /// <summary>Sampled values of an array (every stride-th element of `width` numbers) against the fixture's. pos: metres (2e-4); else unit values (2e-3).</summary>
        public void Sampled(string what, float[] arr, int width, JsonNode rec, bool pos)
        {
            int stride = rec["stride"].AsInt; var v = rec["v"].Items; int n = arr.Length / width, k = 0; double tol = pos ? 2e-4 : 2e-3;
            for (int i = 0; i < n; i += stride)
                for (int j = 0; j < width; j++, k++)
                {
                    if (k >= v.Count) { Note(what + ": more samples than the web's " + v.Count); return; }
                    double got = arr[i * width + j], want = v[k].AsDouble; compared++;
                    if (!Num(what, got)) continue;
                    double d = Math.Abs(got - want);
                    if (pos) { if (d > maxPos) maxPos = d; } else if (d > maxUnit) maxUnit = d;
                    if (d > tol) Note(what + "[" + i + "." + j + "]: " + got + ", web " + want);
                }
            if (k != v.Count) Note(what + ": " + k + " samples, web " + v.Count);
        }
        public static double SumAbs(float[] a) { double s = 0; for (int i = 0; i < a.Length; i++) s += Math.Abs((double)a[i]); return s; }
        public static double SumInt(int[] a) { double s = 0; for (int i = 0; i < a.Length; i++) s = (s + (double)a[i] * ((i % 7) + 1)) % 1000000007; return s; }
        public static double SumInt(byte[] a) { double s = 0; for (int i = 0; i < a.Length; i++) s = (s + (double)a[i] * ((i % 7) + 1)) % 1000000007; return s; }

        /// <summary>Two JSON trees: the same keys, strings and flags; numbers within 1e-9 relative. A key holding null on one side may be missing on the other.</summary>
        public void Tree(string at, JsonNode got, JsonNode want)
        {
            if (want.Kind == JsonKind.Object || got.Kind == JsonKind.Object)
            {
                if (want.Kind != JsonKind.Object || got.Kind != JsonKind.Object) { Note(at + ": " + got.Kind + ", web " + want.Kind); return; }
                foreach (string k in want.Keys) { if (!got.Has(k)) { if (!want[k].IsNull) Note(at + "." + k + " missing"); continue; } Tree(at + "." + k, got[k], want[k]); }
                foreach (string k in got.Keys) if (!want.Has(k) && !got[k].IsNull) Note(at + "." + k + " is not in the web's");
                return;
            }
            if (want.Kind == JsonKind.Array || got.Kind == JsonKind.Array)
            {
                if (want.Kind != got.Kind || want.Count != got.Count) { Note(at + ": " + got.Count + " entries, web " + want.Count); return; }
                for (int i = 0; i < want.Count; i++) Tree(at + "[" + i + "]", got[i], want[i]);
                return;
            }
            if (want.IsNull || got.IsNull) { compared++; if (want.IsNull != got.IsNull) Note(at + ": " + got + ", web " + want); return; }
            if (want.Kind == JsonKind.Number && got.Kind == JsonKind.Number) { Rel(at, got.AsDouble, want.AsDouble); return; }
            if (want.Kind == JsonKind.Bool && got.Kind == JsonKind.Bool) { Same(at, got.AsBool ? 1 : 0, want.AsBool ? 1 : 0); return; }
            if (want.Kind == JsonKind.String && got.Kind == JsonKind.String) { Same(at, got.AsString, want.AsString); return; }
            Note(at + ": " + got.Kind + ", web " + want.Kind);
        }

        public string Summary(string name)
        {
            return name + ": " + compared + " compared, " + bad + " differ, " + nan + " not numbers; largest: point " + maxPos.ToString("E1") + " m, unit value " + maxUnit.ToString("E1") + ", layout " + maxRel.ToString("E1") + " rel, sum " + maxSum.ToString("E1") + " rel";
        }
        public void Check(string name)
        {
            if (bad > 0 || nan > 0) NUnit.Framework.Assert.Fail(Summary(name) + "\n  " + string.Join("\n  ", notes));
        }
    }
}
