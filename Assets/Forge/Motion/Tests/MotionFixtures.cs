// Forge.Motion tests: the golden fixtures (the web's own JavaScript, run in Node, recorded) and the runner that plays the same
// script through the C# port. No UnityEngine: the same file compiles in a console harness.
//
// Where the fixtures are: the environment variable FORGE_MOTION_FIXTURES if set, else Assets/Forge/Motion/Tests/Fixtures under
// the working directory (the Unity project root, which is where the editor's test runner runs).
//
// Tolerances. The fixtures were made on x86 in V8; the tests run under Unity's Mono on whatever machine. Arithmetic (+ - * /
// sqrt) is the same everywhere, so most of the port is exact; sin, cos, atan2, acos, exp and pow come from the machine's libm
// and can differ in the last bit, and a body feeds every substep into the next. So nothing here asks for equal bits, and no
// NaN is ever compared: numbers are compared within a tolerance, flags (planted, stepping, gait, mode) exactly.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Forge.Core;
using Forge.Motion;

namespace Forge.Motion.Tests
{
    public sealed class SineGround : IHeightField
    {
        public double a, fx, b, fz;
        public double Height(double x, double z) { return a * Math.Sin(x * fx) + b * Math.Cos(z * fz); }
    }

    public static class MotionFixtures
    {
        public static string Dir()
        {
            string dir = Environment.GetEnvironmentVariable("FORGE_MOTION_FIXTURES");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine("Assets", "Forge", "Motion", "Tests", "Fixtures");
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
                    if (!File.Exists(path)) throw new FileNotFoundException("Motion fixture not found: " + Path.GetFullPath(path) + " (set FORGE_MOTION_FIXTURES, or run from the Unity project root)");
                    cache[name] = j = ForgeJson.Parse(File.ReadAllText(path, Encoding.UTF8));
                }
                return j;
            }
        }

        public static IHeightField Ground(JsonNode g)
        {
            if (g.Kind != JsonKind.Object) return null;
            if (g.GetString("kind", "") == "sine") return new SineGround { a = g["a"].AsDouble, fx = g["fx"].AsDouble, b = g["b"].AsDouble, fz = g["fz"].AsDouble };
            return new FlatGround(g["y"].AsDouble);
        }

        public static List<TowerSpec> Towers(JsonNode n)
        {
            var o = new List<TowerSpec>();
            foreach (var t in n.Items)
            {
                var pr = new double[t["profile"].Count * 2];
                for (int i = 0; i < t["profile"].Count; i++) { pr[i * 2] = t["profile"][i][0].AsDouble; pr[i * 2 + 1] = t["profile"][i][1].AsDouble; }
                o.Add(new TowerSpec { x = t["x"].AsDouble, z = t["z"].AsDouble, profile = pr });
            }
            return o;
        }

        public static List<WallSpec> Walls(JsonNode n)
        {
            var o = new List<WallSpec>();
            foreach (var w in n.Items) o.Add(new WallSpec { x0 = w["x0"].AsDouble, z0 = w["z0"].AsDouble, x1 = w["x1"].AsDouble, z1 = w["z1"].AsDouble, t = w["t"].AsDouble, y0 = w["y0"].AsDouble, y1 = w["y1"].AsDouble });
            return o;
        }

        /// <summary>The kit parts the rig fixtures carry (outlines as PartLib.lines gives them).</summary>
        public static List<RigPart> RigParts()
        {
            var o = new List<RigPart>();
            foreach (var p in Load("species_rig.json")["parts"].Items)
                o.Add(new RigPart { id = p["id"].AsString, species = p["species"].AsString, side = p["side"].AsString, polys = WalkerDefJson.Polys(p["polys"]) });
            return o;
        }

        /// <summary>A fixture's def (stored without its outlines) with each part's outlines put back from the kit parts.</summary>
        public static WalkerDef DefOf(JsonNode defNode, List<RigPart> lib)
        {
            var def = WalkerDefJson.Read(defNode);
            foreach (var sg in def.segs) foreach (var e in sg.parts)
                if (e.polys == null && lib != null) foreach (var p in lib) if (p.id == e.id) { e.polys = p.polys; break; }
            return def;
        }
    }

    /// <summary>How a comparison went: the largest difference, where it was, and any flag that differed.</summary>
    public sealed class Compare
    {
        public double max; public string where = "";
        public int numbers, flagsBad; public string firstFlag = "";
        public readonly List<string> notes = new List<string>();

        public void Num(double want, double got, string at)
        {
            numbers++;
            if (double.IsNaN(want) || double.IsNaN(got) || double.IsInfinity(want) || double.IsInfinity(got)) { flagsBad++; if (firstFlag == "") firstFlag = at + ": not finite (want " + want + ", got " + got + ")"; return; }
            double d = Math.Abs(want - got);
            if (d > max) { max = d; where = at + " want " + want.ToString("R") + " got " + got.ToString("R"); }
        }
        public void Nums(JsonNode want, int i, V3 got, string at) { Num(want[i * 3].AsDouble, got.x, at + ".x"); Num(want[i * 3 + 1].AsDouble, got.y, at + ".y"); Num(want[i * 3 + 2].AsDouble, got.z, at + ".z"); }
        public void Flag(bool want, bool got, string at) { if (want != got) { flagsBad++; if (firstFlag == "") firstFlag = at + ": want " + want + " got " + got; } }
        public void Int(int want, int got, string at) { if (want != got) { flagsBad++; if (firstFlag == "") firstFlag = at + ": want " + want + " got " + got; } }

        public string Summary(string name) { return name + ": " + numbers + " numbers, max diff " + max.ToString("E2") + (max > 0 ? " at " + where : "") + (flagsBad > 0 ? "; " + flagsBad + " flags differ, first " + firstFlag : "; flags equal"); }
    }

    public static class BodyGolden
    {
        public static JsonNode NumNode(JsonNode n) { if (n.Kind != JsonKind.Number) throw new FormatException("fixture holds a value that is not a number (" + n.Kind + ")"); return n; }

        /// <summary>Build the body a fixture describes. fromRig: stand the def up with the C# SpeciesRig from the kit parts, in place of reading the web's def.</summary>
        public static CreatureBody Build(JsonNode fx, bool fromRig, out BodySettings S)
        {
            var opt = fx["opt"]; var lib = fx["rig"].Kind == JsonKind.Object ? MotionFixtures.RigParts() : null;
            WalkerDef def;
            if (fromRig)
            {
                var rig = fx["rig"];
                if (rig.GetString("kind", "") == "quad") def = SpeciesRig.Quad(lib, rig["segmented"].AsBool);
                else def = SpeciesRig.Def(SpeciesRig.Plans()[rig["plan"].AsString], lib).def;
            }
            else def = MotionFixtures.DefOf(fx["def"], lib);
            var H = MotionFixtures.Ground(opt["ground"]);
            Surface surface = null;
            if (opt["towers"].Kind == JsonKind.Array || opt["walls"].Kind == JsonKind.Array) surface = Surface.World(H, MotionFixtures.Towers(opt["towers"]), MotionFixtures.Walls(opt["walls"]));
            S = new BodySettings();
            var s = opt["S"];
            if (s.Kind == JsonKind.Object) { S.speed = s.GetDouble("speed", 1); S.stride = s.GetDouble("stride", 1); S.lift = s.GetDouble("lift", 1); S.height = s.GetDouble("height", 1); S.gait = Gaits.StepGaitOf(s.GetString("gait", "alt")); }
            return new CreatureBody(def, new BodyOptions
            {
                H = H, surface = surface, S = S, startX = opt["start"][0].AsDouble, startZ = opt["start"][1].AsDouble, yaw = opt["yaw"].AsDouble, belly = opt["belly"].AsBool,
                ceil = MotionFixtures.Ground(opt["ceil"]), climb = opt["climb"].Kind == JsonKind.Bool ? (bool?)opt["climb"].AsBool : null,
            });
        }

        static MoveMode ModeOf(string m) { return m == "swim" ? MoveMode.Swim : m == "fly" ? MoveMode.Fly : MoveMode.Walk; }

        public static void Apply(CreatureBody B, BodySettings S, JsonNode e)
        {
            string op = e["op"].AsString; var v = e["v"];
            switch (op)
            {
                case "target": B.target = new V3(v[0].AsDouble, v[1].AsDouble, v[2].AsDouble); break;
                case "speed": S.speed = v.AsDouble; break;
                case "gait": S.gait = Gaits.StepGaitOf(v.AsString); break;
                case "poke": B.Poke(e["c"].AsInt, new V3(v[0].AsDouble, v[1].AsDouble, v[2].AsDouble)); break;
                case "lift": B.Lift(v.AsDouble); break;
                case "mode": B.SetMode(ModeOf(v.AsString)); break;
                case "alt": B.alt = v.AsDouble; break;
                case "steer":
                    if (v.Kind != JsonKind.Object) B.steer = new BodySteer();
                    else B.steer = new BodySteer { on = true, x = v["x"].AsDouble, y = v["y"].AsDouble, z = v["z"].AsDouble, grip = v["grip"].AsDouble, k = v["k"].Kind == JsonKind.Array ? WalkerDefJson.Nums(v["k"]) : null };
                    break;
                case "run": if (v.Kind != JsonKind.Object) B.ClearRun(); else B.SetRun(Gaits.ByName(v["set"].AsString), v.GetDouble("at", 1)); break;
                case "teleport": B.Teleport(v[0].AsDouble, v[1].AsDouble); break;
                default: throw new FormatException("fixture op " + op);
            }
        }

        static void Snap(CreatureBody B, JsonNode f, Compare cmp, string at)
        {
            var C = B.chunks; var sk = B.skel;
            cmp.Num(f["t"].AsDouble, B.t, at + " t"); cmp.Num(f["acc"].AsDouble, B.acc, at + " acc");
            cmp.Int((int)ModeOf(f["mode"].AsString), (int)B.mode, at + " mode");
            for (int i = 0; i < C.Length; i++)
            {
                cmp.Nums(f["p"], i, C[i].p, at + " chunk" + i + ".p"); cmp.Nums(f["prev"], i, C[i].prev, at + " chunk" + i + ".prev");
                cmp.Nums(f["n"], i, C[i].n, at + " chunk" + i + ".n"); cmp.Nums(f["f"], i, C[i].f, at + " chunk" + i + ".f");
                cmp.Num(NumNode(f["d"][i]).AsDouble, C[i].d, at + " chunk" + i + ".d"); cmp.Num(NumNode(f["sup"][i]).AsDouble, C[i].sup, at + " chunk" + i + ".sup"); cmp.Num(NumNode(f["grip"][i]).AsDouble, C[i].grip, at + " chunk" + i + ".grip");
            }
            cmp.Int(f["planted"].Count, B.legs.Length, at + " leg count");
            for (int l = 0; l < B.legs.Length; l++)
            {
                cmp.Nums(f["foot"], l, B.legs[l].foot, at + " leg" + l + ".foot");
                cmp.Flag(f["planted"][l].AsInt != 0, B.legs[l].planted, at + " leg" + l + ".planted"); cmp.Flag(f["stepping"][l].AsInt != 0, B.legs[l].stepping, at + " leg" + l + ".stepping");
                cmp.Num(NumNode(f["u"][l]).AsDouble, B.legs[l].u, at + " leg" + l + ".u"); cmp.Num(NumNode(f["err"][l]).AsDouble, B.legs[l].err, at + " leg" + l + ".err"); cmp.Num(NumNode(f["extra"][l]).AsDouble, B.legs[l].extra, at + " leg" + l + ".extra");
            }
            cmp.Nums(f["hdir"], 0, B.hdir, at + " hdir");
            cmp.Num(f["pace"].AsDouble, B.pace, at + " pace"); cmp.Num(f["wavePh"].AsDouble, B.wavePh, at + " wavePh"); cmp.Num(f["vWant"].AsDouble, B.vWant, at + " vWant");
            cmp.Num(f["cling"].AsDouble, B.cling, at + " cling"); cmp.Num(f["runBob"].AsDouble, B.runBob, at + " runBob"); cmp.Int(f["runGait"].AsInt, B.RunGaitNow, at + " runGait");
            for (int i = 0; i < B.slope.Length; i++) cmp.Num(NumNode(f["slope"][i]).AsDouble, B.slope[i], at + " slope" + i);
            // the skeleton, as a look reads it
            cmp.Int(f["segs"].Count, sk.segs.Length * 12, at + " seg count"); cmp.Int(f["joints"].Count, sk.joints.Length * 3, at + " joint count"); cmp.Int(f["limbPlanted"].Count, sk.limbs.Length, at + " limb count");
            for (int i = 0; i < sk.segs.Length; i++)
            {
                cmp.Nums(f["segs"], i * 4, sk.segs[i].o, at + " seg" + i + ".o"); cmp.Nums(f["segs"], i * 4 + 1, sk.segs[i].x, at + " seg" + i + ".x");
                cmp.Nums(f["segs"], i * 4 + 2, sk.segs[i].y, at + " seg" + i + ".y"); cmp.Nums(f["segs"], i * 4 + 3, sk.segs[i].z, at + " seg" + i + ".z");
            }
            for (int i = 0; i < sk.chunks.Length; i++)
            {
                cmp.Num(f["chunks"][i * 4].AsDouble, sk.chunks[i].p.x, at + " skel.chunk" + i + ".x"); cmp.Num(f["chunks"][i * 4 + 1].AsDouble, sk.chunks[i].p.y, at + " skel.chunk" + i + ".y");
                cmp.Num(f["chunks"][i * 4 + 2].AsDouble, sk.chunks[i].p.z, at + " skel.chunk" + i + ".z"); cmp.Num(f["chunks"][i * 4 + 3].AsDouble, sk.chunks[i].r, at + " skel.chunk" + i + ".r");
            }
            for (int j = 0; j < sk.joints.Length; j++) cmp.Nums(f["joints"], j, sk.joints[j], at + " joint" + j);
            for (int l = 0; l < sk.limbs.Length; l++) { cmp.Nums(f["planes"], l, sk.limbs[l].plane, at + " limb" + l + ".plane"); cmp.Flag(f["limbPlanted"][l].AsInt != 0, sk.limbs[l].planted, at + " limb" + l + ".planted"); }
            cmp.Num(f["feel"][0].AsDouble, sk.feel.pace, at + " feel.pace"); cmp.Num(f["feel"][1].AsDouble, sk.feel.grip, at + " feel.grip"); cmp.Num(f["feel"][2].AsDouble, sk.feel.air, at + " feel.air");
            cmp.Num(f["skelT"].AsDouble, sk.t, at + " skel.t"); cmp.Int((int)ModeOf(f["skelMode"].AsString), (int)sk.mode, at + " skel.mode");
        }

        /// <summary>Play the fixture's script through the C# body and compare every recorded frame up to step `upTo` (0: all of them).</summary>
        public static Compare Run(string name, bool fromRig, int upTo = 0)
        {
            var fx = MotionFixtures.Load("body_" + name + ".json");
            BodySettings S; var B = Build(fx, fromRig, out S);
            var cmp = new Compare();
            int steps = fx["steps"].AsInt; var frames = fx["frames"]; var script = fx["script"]; var dtN = fx["dt"];
            if (upTo > 0 && upTo < steps) steps = upTo;
            int fi = 0, si = 0;
            Snap(B, frames[fi++], cmp, "start");
            for (int i = 0; i < steps; i++)
            {
                for (; si < script.Count && script[si]["i"].AsInt <= i; si++) if (script[si]["i"].AsInt == i) Apply(B, S, script[si]);
                B.Step(dtN.Kind == JsonKind.Array ? dtN[i % dtN.Count].AsDouble : dtN.AsDouble);
                if (fi < frames.Count && frames[fi]["i"].AsInt == i) Snap(B, frames[fi++], cmp, "step " + i);
            }
            var bad = B.skel.Check();
            if (bad.Count > 0) { cmp.flagsBad++; if (cmp.firstFlag == "") cmp.firstFlag = "Skeleton.Check: " + string.Join(", ", bad.ToArray()); }
            cmp.notes.Add("frames " + fi + ", steps " + steps + ", t " + B.t.ToString("0.###") + " s");
            return cmp;
        }
    }
}
