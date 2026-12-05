// Forge.Compose tests: the golden fixtures (the web's own JavaScript, run in Node, recorded: Tools~/generate-fixtures.mjs) and
// what the tests share. No UnityEngine: the same files compile in a console harness.
//
// Where the fixtures are: the environment variable FORGE_COMPOSE_FIXTURES if set, else Assets/Forge/Compose/Tests/Fixtures under
// the working directory (the Unity project root, which is where the editor's test runner runs).
//
// Tolerances. The fixtures were made on x86 in V8; the tests run under Unity's Mono on whatever machine. Which part sits in which
// cell, every ring, every variation: compared exactly (strings and whole numbers). Positions that come from + - * / alone: within
// 1e-9. Anything through sin, cos, atan2 or log: within 1e-9 too, never by bits. No NaN is ever compared.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Forge.Core;
using NUnit.Framework;

namespace Forge.Compose.Tests
{
    public static class ComposeFixtures
    {
        public static int Checked;   // how many values the tests compared (the console harness prints it)

        public static string Dir()
        {
            string dir = Environment.GetEnvironmentVariable("FORGE_COMPOSE_FIXTURES");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine("Assets", "Forge", "Compose", "Tests", "Fixtures");
            return dir;
        }

        static readonly Dictionary<string, JsonNode> cache = new Dictionary<string, JsonNode>();
        public static JsonNode Load(string name)
        {
            lock (cache)
            {
                JsonNode j;
                if (!cache.TryGetValue(name, out j))
                {
                    string path = Path.Combine(Dir(), name);
                    if (!File.Exists(path)) throw new FileNotFoundException("Compose fixture not found: " + Path.GetFullPath(path) + " (set FORGE_COMPOSE_FIXTURES, or run from the Unity project root)");
                    cache[name] = j = ForgeJson.Parse(File.ReadAllText(path, Encoding.UTF8));
                }
                return j;
            }
        }

        static ComposeKit kit;
        /// <summary>The kit as the web has it (kit.json: every part's box, side, feature and hidden flag; the catalogue's sheets).</summary>
        public static ComposeKit Kit()
        {
            lock (cache)
            {
                if (kit != null) return kit;
                var j = Load("kit.json");
                var parts = new List<ComposePart>();
                foreach (var p in j["parts"].Items)
                    parts.Add(new ComposePart { id = p[0].AsString, sheet = p[1].AsString, side = p[2].AsString, w = p[3].AsDouble, h = p[4].AsDouble, ox = p[5].AsDouble, oy = p[6].AsDouble, feature = p[7].AsString, hidden = p[8].AsString, tw = p[9].AsDouble, bw = p[10].AsDouble });
                parts.Reverse();   // the kit puts them back in order itself
                var sheets = new List<SheetInfo>();
                foreach (var s in j["sheets"].Items) sheets.Add(new SheetInfo { id = s[0].AsString, order = s[1].AsDouble, family = s[2].AsString, hero = s[3].AsString, name = s[4].AsString });
                return kit = new ComposeKit(parts, sheets);
            }
        }

        public static ComposeDesign Design(string sheet, JsonNode edits, long seed = 0)
        {
            var d = new ComposeDesign { sheet = sheet, seed = seed };
            foreach (var k in edits["swap"].Keys) d.SetSwap(k, edits["swap"][k].AsString);
            foreach (var k in edits["off"].Keys) if (edits["off"][k].AsBool) d.off.Add(k);
            d.segs = (int)edits["segs"].AsDouble; d.details = edits.GetBool("details", true);
            return d;
        }

        public static string[] Strings(JsonNode a) { var o = new string[a.Count]; for (int i = 0; i < o.Length; i++) o[i] = a[i].Kind == JsonKind.String ? a[i].AsString : null; return o; }

        public static void Same(string want, string got, string what)
        {
            Checked++;
            if (want != got) Assert.Fail(what + ": web \"" + want + "\", here \"" + got + "\"");
        }
        public static void Same(long want, long got, string what)
        {
            Checked++;
            if (want != got) Assert.Fail(what + ": web " + want + ", here " + got);
        }
        public static void Same(bool want, bool got, string what)
        {
            Checked++;
            if (want != got) Assert.Fail(what + ": web " + want + ", here " + got);
        }
        public static void Near(double want, double got, string what, double tol = 1e-9)
        {
            Checked++;
            if (double.IsNaN(want) || double.IsNaN(got)) Assert.Fail(what + ": not a number (web " + want + ", here " + got + ")");
            if (Math.Abs(want - got) > tol * Math.Max(1, Math.Abs(want))) Assert.Fail(what + ": web " + want.ToString("R") + ", here " + got.ToString("R"));
        }
        public static void SameList(JsonNode want, IList<string> got, string what)
        {
            Same(want.Count, got.Count, what + " count");
            for (int i = 0; i < got.Count; i++) Same(want[i].AsString, got[i], what + "[" + i + "]");
        }
    }
}
