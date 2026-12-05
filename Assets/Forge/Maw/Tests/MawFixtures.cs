// Forge.Maw tests: the golden fixture (the web's own ecology-maw.js run in Node by Tools~/maw-gold.mjs, recorded) and the runner that plays
// the same scripts through the C# port. No UnityEngine: the same file compiles in a console harness.
//
// Where the fixture is: the environment variable FORGE_MAW_FIXTURES if set, else Assets/Forge/Maw/Tests/Fixtures under the working
// directory (the Unity project root, which is where the editor's test runner runs).
//
// Tolerances. The fixture was made on x86 in V8; the tests run under Unity's Mono on whatever machine. sin, cos, atan2 and exp come from
// the machine's libm and can differ in the last bit, and the body feeds every substep into the next. So nothing here asks for equal bits
// and no NaN is compared: numbers are compared within a tolerance, states and the creatures locked and held exactly.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Forge.Core;
using Forge.Motion;

namespace Forge.Maw.Tests
{
    public static class MawFixtures
    {
        public static string Dir()
        {
            string dir = Environment.GetEnvironmentVariable("FORGE_MAW_FIXTURES");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine("Assets", "Forge", "Maw", "Tests", "Fixtures");
            return dir;
        }

        static JsonNode cache;
        public static JsonNode Load()
        {
            if (cache == null)
            {
                string path = Path.Combine(Dir(), "maw.json");
                if (!File.Exists(path)) throw new FileNotFoundException("Maw fixture not found: " + Path.GetFullPath(path) + " (set FORGE_MAW_FIXTURES, or run from the Unity project root)");
                cache = ForgeJson.Parse(File.ReadAllText(path, Encoding.UTF8));
            }
            return cache;
        }

        public static JsonNode Run(string name)
        {
            foreach (var r in Load()["runs"].Items) if (r.GetString("name", "") == name) return r;
            throw new ArgumentException("no run '" + name + "' in the fixture");
        }

        /// <summary>The Maw as the fixture's web one was built: its def read back, standing at the origin facing +z on flat ground.</summary>
        public static Maw NewMaw()
        {
            var meta = Load()["meta"];
            var def = WalkerDefJson.Read(meta["def"]);
            return new Maw(def, meta["headHalf"].AsDouble, new BodyOptions { H = new FlatGround(0), startX = 0, startZ = 0, yaw = 0 }, meta["U"].AsDouble);
        }

        public static MawDummies Dummies(JsonNode run)
        {
            var F = new MawDummies(8);
            foreach (var d in run["dummies"].Items)
                F.Add(d["x"].AsDouble, d["y"].AsDouble, d["z"].AsDouble, d["dx"].AsDouble, d["dz"].AsDouble, d["len"].AsDouble, d["vx"].AsDouble, d["vz"].AsDouble, d["noGrab"].AsBool);
            return F;
        }

        /// <summary>One frame of a run's script.</summary>
        public struct Hand { public bool hasMove, hasAim, hold; public double mx, mz, ax, az; }

        public static List<Hand> Script(JsonNode run)
        {
            var o = new List<Hand>();
            foreach (var sp in run["script"].Items)
            {
                int n = sp["n"].AsInt;
                for (int i = 0; i < n; i++)
                {
                    var h = new Hand { hold = sp["hold"].AsBool };
                    if (sp["move"].Kind == JsonKind.Array) { h.hasMove = true; h.mx = sp["move"][0].AsDouble; h.mz = sp["move"][1].AsDouble; }
                    if (sp["aim"].Kind == JsonKind.Array) { h.hasAim = true; h.ax = sp["aim"][0].AsDouble; h.az = sp["aim"][1].AsDouble; }
                    if (sp["sweep"].Kind == JsonKind.Array)
                    {   // the aim's angle, eased over the span: the cosine and sine come from this machine's libm, as the fixture's came from V8's
                        double a0 = sp["sweep"][0].AsDouble, a1 = sp["sweep"][1].AsDouble, a = a0 + (a1 - a0) * ((double)i / Math.Max(1, n - 1));
                        h.hasAim = true; h.ax = Math.Cos(a); h.az = Math.Sin(a);
                    }
                    o.Add(h);
                }
            }
            return o;
        }

        /// <summary>A frame as the web's page orders it: the tank, the hand, the Maw.</summary>
        public static void Frame(Maw maw, MawDummies F, Hand h, double dt)
        {
            F.Step(dt, maw);
            maw.Input(h.mx, h.mz, h.hasMove, h.ax, h.az, h.hasAim, h.hold);
            maw.Step(dt);
        }
    }
}
