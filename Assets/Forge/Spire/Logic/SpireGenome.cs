// Forge.Spire (logic): a tower's genome, and the nine forms that make one (port of packages/city/spire-generator.js newGenome).
//
// A genome is numbers for the massing (terraces, shaft, balconies, drums, neck, crown, buttresses) and part ids for the dressing, with a
// small rule table for the bays (family.level.position). SpireGenerator.NewGenome(form, seed, kit) draws one from the seeded stream
// exactly as the web does: the same picks in the same order, so a form and a seed give the web's own tower.
//
// A number the web leaves out of a genome (undefined) is NaN here; a part id it leaves empty is null. SpireGenomeJson reads and writes
// the web's own JSON, so a design saved in Spire Forge can be stood up here.
// No UnityEngine.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Forge.Core;
using Forge.Kit.Bake;

namespace Forge.Spire
{
    public sealed class SpireBase { public int n; public double half, h, step; public string[] frieze = new string[0]; public string hook; }
    public sealed class SpireShaft
    {
        public double h; public string core; public string[] segs = new string[0]; public bool ribs; public string rib, ribHook;
        /// <summary>The shaft's body: its foot as a share of the terrace under it. NaN: no wall (a stalk of segments).</summary>
        public double wall = double.NaN, taper = double.NaN, lancets = double.NaN, steps = double.NaN, arcade = double.NaN; public bool pinnacles;
    }
    public sealed class SpireBalc { public int n; public double half, taper; public string frieze, bead, hook; public bool roof, top; }
    public sealed class SpireDrums { public int n; public double half, h; public string frieze; }
    public sealed class SpireGate { public bool on; public double span, h, post, beams = double.NaN; public string frieze; }
    public sealed class SpireFan { public string part; public int n; public double r, from, to, spin, scale; }
    public sealed class SpireCrown
    {
        public double R; public string halo, bead; public int beads; public string lamp; public int n; public SpireFan[] fans = new SpireFan[0];
        public bool spire; public string spirePart; public bool beams; public double needle = double.NaN;
    }
    public sealed class SpireButt { public bool on; public string part; public double scale; }
    public sealed class SpireDome { public bool on; public double rise, shells = double.NaN; public string bead; }
    public sealed class SpireRule { public string part; public double scale = double.NaN; }
    public sealed class SpireBays
    {
        public bool on; public double width, size;
        public readonly List<string> keys = new List<string>();
        public readonly Dictionary<string, SpireRule> rules = new Dictionary<string, SpireRule>(StringComparer.Ordinal);
        public void Set(string key, SpireRule r) { if (!rules.ContainsKey(key)) keys.Add(key); rules[key] = r; }
        public SpireRule Get(string key) { SpireRule r; return rules.TryGetValue(key, out r) ? r : null; }
    }

    public sealed class SpireGenome
    {
        public string tpl; public double seed;
        public SpireDome dome; public SpireBase @base = new SpireBase(); public SpireShaft shaft = new SpireShaft(); public SpireBalc balc = new SpireBalc();
        public SpireDrums drums = new SpireDrums(); public string[] neck = new string[0]; public SpireGate gate; public SpireCrown crown = new SpireCrown();
        public SpireButt butt; public SpireBays bays;
    }

    public static class SpireGenerator
    {
        /// <summary>The nine forms, in the Spire Forge page's order.</summary>
        public static readonly string[] Forms = { "lighthouse", "spire", "hive", "shrine", "rotunda", "pagoda", "gothic", "hall", "gate" };

        /// <summary>Rule keys, most specific to most general (spire-generator.js RULES).</summary>
        public static readonly string[] RuleKeys =
        {
            "base.ground.center", "base.ground.end", "base.ground.side", "base.center", "base.end", "base.side",
            "drum.center", "drum.end", "drum.side", "base.pilaster", "drum.pilaster",
        };

        /// <summary>The web's rng(seed) (packages/core/kit-utils.js: mulberry32). Forge.Core.Rng is the same stream; it only starts a seed of 0 elsewhere.</summary>
        public struct Stream
        {
            Rng rng; uint zero; bool isZero;
            public Stream(double seed)
            {
                uint s = ToUint32(seed);
                isZero = s == 0; zero = 0; rng = new Rng(isZero ? 1u : s);
            }
            public double Next()
            {
                if (!isZero) return rng.Next();
                unchecked
                {
                    zero += 0x6d2b79f5u; uint t = zero;
                    t = (t ^ (t >> 15)) * (t | 1u);
                    t ^= t + (t ^ (t >> 7)) * (t | 61u);
                    return (t ^ (t >> 14)) / 4294967296.0;
                }
            }
            // JS `seed >>> 0`
            static uint ToUint32(double v)
            {
                if (double.IsNaN(v) || double.IsInfinity(v)) return 0;
                double t = Math.Truncate(v), m = t % 4294967296.0; if (m < 0) m += 4294967296.0;
                return (uint)m;
            }
        }

        /// <summary>JS (+x.toFixed(2)): x to the nearest hundredth, a tie going up, worked on the double's exact value (0 &lt;= x &lt; 4096).</summary>
        public static double Fixed2(double x)
        {
            if (!(x > 0)) return 0;
            long bits = BitConverter.DoubleToInt64Bits(x);
            int e = (int)((bits >> 52) & 0x7ff) - 1075; ulong m = ((ulong)bits & 0xfffffffffffffUL) | 0x10000000000000UL;
            if (e >= 0 || -e > 61 || m > (ulong.MaxValue >> 9)) return JsMath.Round(x * 100) / 100;   // out of the range this is used in
            ulong half = 1UL << (-e - 1), n = (m * 100 + half) >> (-e);
            return n / 100.0;
        }

        sealed class Draw
        {
            public Stream R; public SpireKit kit;
            public double Next() { return R.Next(); }
            public string Pk(string role) { var l = kit.Pool[role]; return l.Count > 0 ? l[(int)Math.Floor(R.Next() * l.Count)].id : null; }
            public double Between(double a, double b) { return a + R.Next() * (b - a); }
            public int Int(double a, double b) { return (int)Math.Floor(Between(a, b + 1)); }
            public static string Pick(List<SpirePart> a, ref Stream R) { return a.Count > 0 ? a[(int)Math.Floor(R.Next() * a.Count)].id : null; }
        }

        // spire-generator.js bayPools: what may stand in a bay (open) and as a pilaster (pil)
        static void BayPools(SpireKit kit, out List<SpirePart> open, out List<SpirePart> pil)
        {
            open = new List<SpirePart>(); pil = new List<SpirePart>();
            var seen = new HashSet<SpirePart>();
            foreach (string r in new[] { "lamp", "bead", "segment" }) foreach (var p in kit.Pool[r]) if (seen.Add(p) && p.side == "center" && Math.Max(p.w, p.h) <= 130) open.Add(p);
            seen.Clear();
            foreach (string r in new[] { "segment", "spire" }) foreach (var p in kit.Pool[r]) if (seen.Add(p) && p.side == "center") pil.Add(p);
            if (open.Count == 0) open = kit.Pool["bead"];
        }

        static SpireRule RuleFor(string key, ref Stream R, List<SpirePart> open, List<SpirePart> pil)
        {
            if (key.EndsWith("pilaster", StringComparison.Ordinal)) return new SpireRule { part = R.Next() < 0.75 ? Draw.Pick(pil, ref R) : null };
            double big = key.EndsWith("center", StringComparison.Ordinal) ? 1.15 : key.EndsWith("end", StringComparison.Ordinal) ? 1.0 : 0.85;
            string part = Draw.Pick(open, ref R);
            return new SpireRule { part = part, scale = Fixed2(big * (0.9 + R.Next() * 0.2)) };
        }

        static SpireBays MakeBays(ref Stream R, SpireKit kit, bool on)
        {
            List<SpirePart> open, pil; BayPools(kit, out open, out pil);
            var b = new SpireBays();
            foreach (string k in RuleKeys) b.Set(k, RuleFor(k, ref R, open, pil));
            foreach (string f in new[] { "base.ground", "base", "drum" })
                if (R.Next() < 0.5) { var side = b.Get(f + ".side"); b.Set(f + ".end", new SpireRule { part = side.part, scale = side.scale * 1.1 }); }
            b.on = on; b.width = JsMath.Round(26 + R.Next() * 22); b.size = Fixed2(0.7 + R.Next() * 0.2);
            return b;
        }

        static SpireFan[] Fans(Draw d, int n)
        {
            var a = new SpireFan { part = d.Pk("blade"), n = n, r = 0.62, from = -165, to = -25 }; a.spin = d.Between(-50, 10); a.scale = d.Between(0.8, 1.1);
            var b = new SpireFan { part = d.Pk("blade"), n = Math.Max(2, n - 2), r = 0.95, from = -150, to = -35 }; b.spin = d.Between(-45, -10); b.scale = d.Between(0.7, 1);
            return new[] { a, b };
        }

        static string[] Compact(params string[] a) { var o = new List<string>(); foreach (string s in a) if (!string.IsNullOrEmpty(s)) o.Add(s); return o.ToArray(); }

        public static bool IsForm(string tpl) { return Array.IndexOf(Forms, tpl) >= 0; }

        /// <summary>
        /// spire-generator.js newGenome(tpl, seed, pool). Every field is filled in the order the web's object literals are evaluated, because
        /// each pick and each number is one draw from the stream.
        /// </summary>
        public static SpireGenome NewGenome(string tpl, double seed, SpireKit kit)
        {
            if (!IsForm(tpl)) throw new ArgumentException("SpireGenerator: no form '" + tpl + "'");
            var d = new Draw { R = new Stream(seed), kit = kit };
            var g = new SpireGenome { tpl = tpl, seed = seed };

            string seg0 = d.Pk("segment"), seg1 = d.Next() < 0.5 ? d.Pk("segment") : null;
            string[] segs = Compact(seg0, seg1);
            string[] baseFrieze = { d.Pk("frieze"), d.Pk("frieze"), d.Pk("frieze") }; string baseHook = d.Pk("hook");
            g.dome = new SpireDome { on = false, rise = 0.8, shells = 2, bead = d.Pk("bead") };

            SpireBase B = g.@base; SpireShaft S = g.shaft; SpireBalc L = g.balc; SpireDrums D = g.drums; SpireCrown C = g.crown; SpireButt U = g.butt = new SpireButt();
            switch (tpl)
            {
                case "lighthouse":
                    B.n = 3; B.half = d.Between(150, 190); B.h = d.Between(34, 46); B.step = d.Between(0.76, 0.84);
                    S.h = d.Between(330, 420); S.core = d.Next() < 0.7 ? d.Pk("core") : null; S.segs = segs; S.ribs = true; S.rib = d.Pk("rib"); S.ribHook = d.Pk("hook");
                    L.n = 3; L.half = d.Between(95, 125); L.taper = d.Between(0.15, 0.3); L.frieze = d.Pk("frieze"); L.bead = d.Pk("bead"); L.hook = d.Pk("hook");
                    D.n = 0; D.half = 70; D.h = 40; D.frieze = d.Pk("frieze");
                    { string a = d.Pk("lamp"), b = d.Pk("frieze"); g.neck = new[] { a, b }; }
                    C.R = d.Between(95, 125); C.halo = d.Pk("halo"); C.bead = d.Pk("bead"); C.beads = d.Int(7, 11); C.lamp = d.Pk("lamp"); C.n = d.Int(5, 7); C.fans = Fans(d, d.Int(5, 7)); C.spire = true; C.spirePart = d.Pk("spire"); C.beams = true;
                    U.on = true; U.part = d.Pk("buttress"); U.scale = d.Between(0.65, 0.85);
                    break;
                case "spire":
                    B.n = 2; B.half = d.Between(80, 120); B.h = d.Between(26, 36); B.step = d.Between(0.78, 0.9);
                    S.h = d.Between(480, 600); S.core = null; S.segs = segs; S.ribs = d.Next() < 0.6; S.rib = d.Pk("rib"); S.ribHook = d.Pk("hook");
                    L.n = d.Int(4, 6); L.half = d.Between(60, 90); L.taper = d.Between(0.3, 0.5); L.frieze = d.Pk("frieze"); L.bead = d.Pk("bead"); L.hook = d.Pk("hook");
                    D.n = 0; D.half = 50; D.h = 30; D.frieze = d.Pk("frieze");
                    g.neck = new[] { d.Pk("lamp") };
                    C.R = d.Next() < 0.4 ? d.Between(50, 70) : 0; C.halo = d.Pk("halo"); C.bead = d.Pk("bead"); C.beads = d.Int(0, 6); C.lamp = d.Pk("lamp"); C.n = d.Int(3, 5); C.fans = Fans(d, d.Int(3, 5)); C.spire = true; C.spirePart = d.Pk("spire"); C.beams = false;
                    U.on = d.Next() < 0.5; U.part = d.Pk("buttress"); U.scale = d.Between(0.55, 0.75);
                    break;
                case "hive":
                    B.n = 1; B.half = d.Between(160, 200); B.h = d.Between(30, 40); B.step = 0.8;
                    S.h = d.Between(60, 120); S.core = null; S.segs = segs; S.ribs = false; S.rib = d.Pk("rib"); S.ribHook = d.Pk("hook");
                    L.n = 0; L.half = 100; L.taper = 0.2; L.frieze = d.Pk("frieze"); L.bead = d.Pk("bead"); L.hook = d.Pk("hook");
                    D.n = d.Int(3, 5); D.half = d.Between(120, 160); D.h = d.Between(55, 75); D.frieze = d.Pk("frieze");
                    g.neck = new[] { d.Pk("segment") };
                    C.R = d.Between(55, 85); C.halo = d.Pk("halo"); C.bead = d.Pk("bead"); C.beads = d.Int(6, 10); C.lamp = d.Pk("lamp"); C.n = d.Int(4, 6); C.fans = Fans(d, d.Int(4, 6)); C.spire = d.Next() < 0.6; C.spirePart = d.Pk("spire"); C.beams = false;
                    U.on = d.Next() < 0.7; U.part = d.Pk("buttress"); U.scale = d.Between(0.6, 0.85);
                    break;
                case "shrine":
                    B.n = d.Int(3, 4); B.half = d.Between(200, 240); B.h = d.Between(22, 30); B.step = d.Between(0.84, 0.9);
                    S.h = d.Between(90, 170); S.core = null; S.segs = segs; S.ribs = true; S.rib = d.Pk("rib"); S.ribHook = d.Pk("hook");
                    L.n = 1; L.half = d.Between(110, 140); L.taper = 0; L.frieze = d.Pk("frieze"); L.bead = d.Pk("bead"); L.hook = d.Pk("hook");
                    D.n = 0; D.half = 60; D.h = 30; D.frieze = d.Pk("frieze");
                    { string a = d.Pk("lamp"), b = d.Pk("segment"); g.neck = new[] { a, b }; }
                    C.R = d.Between(160, 200); C.halo = d.Pk("halo"); C.bead = d.Pk("bead"); C.beads = d.Int(10, 16); C.lamp = d.Pk("lamp"); C.n = d.Int(7, 10); C.fans = Fans(d, d.Int(7, 10)); C.spire = d.Next() < 0.5; C.spirePart = d.Pk("spire"); C.beams = d.Next() < 0.5;
                    U.on = true; U.part = d.Pk("buttress"); U.scale = d.Between(0.7, 0.95);
                    break;
                case "rotunda":
                    B.n = 2; B.half = d.Between(190, 230); B.h = d.Between(30, 40); B.step = d.Between(0.9, 0.95);
                    S.h = 0; S.core = null; S.segs = segs; S.ribs = false; S.rib = d.Pk("rib"); S.ribHook = d.Pk("hook");
                    L.n = 0; L.half = 140; L.taper = 0; L.frieze = d.Pk("frieze"); L.bead = d.Pk("bead"); L.hook = d.Pk("hook");
                    D.n = 2; D.half = d.Between(150, 175); D.h = d.Between(80, 100); D.frieze = d.Pk("frieze");
                    g.neck = new string[0];
                    C.R = 0; C.halo = d.Pk("halo"); C.bead = d.Pk("bead"); C.beads = 0; C.lamp = d.Pk("lamp"); C.n = d.Int(2, 4); C.fans = Fans(d, d.Int(2, 4)); C.spire = true; C.spirePart = d.Pk("spire"); C.beams = false;
                    U.on = false; U.part = d.Pk("buttress"); U.scale = 0.6;
                    g.dome = new SpireDome { on = true }; g.dome.rise = d.Between(0.62, 0.9); g.dome.shells = d.Int(1, 3); g.dome.bead = d.Pk("bead");
                    break;
                case "pagoda":
                    B.n = 2; B.half = d.Between(130, 170); B.h = d.Between(26, 34); B.step = d.Between(0.82, 0.9);
                    S.h = d.Between(380, 480); S.core = null; S.segs = new string[0]; S.ribs = false; S.rib = d.Pk("rib"); S.ribHook = d.Pk("hook"); S.wall = 0.5; S.taper = 0.55;
                    L.n = d.Int(4, 6); L.half = d.Between(120, 150); L.taper = d.Between(0.4, 0.55); L.frieze = d.Pk("frieze"); L.bead = d.Pk("bead"); L.hook = d.Pk("hook"); L.roof = true;
                    D.n = 0; D.half = 50; D.h = 30; D.frieze = d.Pk("frieze");
                    g.neck = new[] { d.Pk("lamp") };
                    C.R = 0; C.halo = d.Pk("halo"); C.bead = d.Pk("bead"); C.beads = 0; C.lamp = d.Pk("lamp"); C.n = d.Int(2, 3); C.fans = Fans(d, d.Int(2, 3)); C.spire = true; C.spirePart = d.Pk("spire"); C.beams = false;
                    U.on = false; U.part = d.Pk("buttress"); U.scale = 0.6;
                    break;
                case "gothic":
                    B.n = 2; B.half = d.Between(110, 140); B.h = d.Between(30, 40); B.step = d.Between(0.84, 0.9);
                    S.h = d.Between(400, 500); S.core = null; S.segs = new string[0]; S.ribs = false; S.rib = d.Pk("rib"); S.ribHook = d.Pk("hook"); S.wall = 0.62; S.taper = 0.82; S.lancets = d.Int(3, 4); S.pinnacles = true; S.steps = d.Int(2, 3);
                    L.n = 1; L.half = d.Between(80, 95); L.taper = 0; L.frieze = d.Pk("frieze"); L.bead = d.Pk("bead"); L.hook = d.Pk("hook");
                    D.n = 0; D.half = 50; D.h = 30; D.frieze = d.Pk("frieze");
                    g.neck = new string[0];
                    C.R = 0; C.halo = d.Pk("halo"); C.bead = d.Pk("bead"); C.beads = 0; C.lamp = null; C.n = 0; C.fans = Fans(d, 2); C.spire = true; C.spirePart = d.Pk("spire"); C.beams = false; C.needle = d.Between(0.9, 1.4);
                    U.on = false; U.part = d.Pk("buttress"); U.scale = 0.6;
                    break;
                case "hall":
                    B.n = 2; B.half = d.Between(210, 250); B.h = d.Between(22, 28); B.step = d.Between(0.92, 0.96);
                    S.h = d.Between(120, 160); S.core = null; S.segs = new string[0]; S.ribs = false; S.rib = d.Pk("rib"); S.ribHook = d.Pk("hook"); S.wall = 0.9; S.taper = 0.96; S.lancets = 1; S.arcade = d.Int(5, 9);
                    L.n = 1; L.half = d.Between(215, 255); L.taper = 0; L.frieze = d.Pk("frieze"); L.bead = d.Pk("bead"); L.hook = d.Pk("hook"); L.roof = true; L.top = true;
                    D.n = 0; D.half = 50; D.h = 30; D.frieze = d.Pk("frieze");
                    g.neck = new string[0];
                    C.R = 0; C.halo = d.Pk("halo"); C.bead = d.Pk("bead"); C.beads = 0; C.lamp = d.Pk("lamp"); C.n = 0; C.fans = Fans(d, 2); C.spire = d.Next() < 0.6; C.spirePart = d.Pk("spire"); C.beams = false;
                    U.on = d.Next() < 0.5; U.part = d.Pk("buttress"); U.scale = d.Between(0.5, 0.7);
                    break;
                default: // gate
                    B.n = 1; B.half = d.Between(190, 230); B.h = d.Between(18, 24); B.step = 0.9;
                    S.h = 0; S.core = null; S.segs = new string[0]; S.ribs = false; S.rib = d.Pk("rib"); S.ribHook = d.Pk("hook");
                    L.n = 0; L.half = 100; L.taper = 0; L.frieze = d.Pk("frieze"); L.bead = d.Pk("bead"); L.hook = d.Pk("hook");
                    D.n = 0; D.half = 50; D.h = 30; D.frieze = d.Pk("frieze");
                    g.neck = new string[0];
                    g.gate = new SpireGate { on = true }; g.gate.span = d.Between(0.52, 0.66); g.gate.h = d.Between(300, 380); g.gate.post = d.Between(16, 22); g.gate.beams = 2; g.gate.frieze = d.Pk("frieze");
                    C.R = 0; C.halo = d.Pk("halo"); C.bead = d.Pk("bead"); C.beads = 0; C.lamp = d.Pk("lamp"); C.n = 0; C.fans = Fans(d, 2); C.spire = d.Next() < 0.4; C.spirePart = d.Pk("spire"); C.beams = false;
                    U.on = false; U.part = d.Pk("buttress"); U.scale = 0.6;
                    break;
            }
            B.frieze = baseFrieze; B.hook = baseHook;

            g.bays = MakeBays(ref d.R, kit, tpl != "spire");
            // the older templates gain a body
            double body = tpl == "lighthouse" ? 0.5 : tpl == "spire" ? 0.42 : tpl == "hive" ? 0.5 : tpl == "shrine" ? 0.3 : 0;
            if (body > 0 && S.h > 10) { S.wall = body; S.taper = tpl == "hive" ? 1 : 0.8; }
            if (tpl == "gate" || tpl == "gothic" || tpl == "pagoda") g.bays.on = tpl != "gate";
            if (tpl == "rotunda")
            {
                g.bays.Set("drum.center", new SpireRule { part = d.Pk("lamp"), scale = 1.1 });
                g.bays.Set("drum.side", new SpireRule { part = d.Pk("bead"), scale = 1 });
                g.bays.Set("drum.end", new SpireRule { part = d.Pk("bead"), scale = 1 });
                g.bays.width = 34;
            }
            return g;
        }
    }

    /// <summary>A genome as the web's JSON (what Spire Forge saves and what a Forge building carries as spec.spire), both ways.</summary>
    public static class SpireGenomeJson
    {
        static void Str(StringBuilder sb, string s)
        {
            if (s == null) { sb.Append("null"); return; }
            sb.Append('"'); foreach (char c in s) { if (c == '"' || c == '\\') sb.Append('\\'); sb.Append(c); } sb.Append('"');
        }
        static void Num(StringBuilder sb, double v) { sb.Append(v.ToString("R", CultureInfo.InvariantCulture)); }
        sealed class Obj
        {
            readonly StringBuilder sb; bool first = true;
            public Obj(StringBuilder sb) { this.sb = sb; sb.Append('{'); }
            void Key(string k) { if (!first) sb.Append(','); first = false; Str(sb, k); sb.Append(':'); }
            public Obj S(string k, string v) { Key(k); Str(sb, v); return this; }
            public Obj N(string k, double v) { Key(k); Num(sb, v); return this; }
            /// <summary>A number the web may leave out: written only when it is one.</summary>
            public Obj O(string k, double v) { if (!double.IsNaN(v)) N(k, v); return this; }
            public Obj B(string k, bool v) { Key(k); sb.Append(v ? "true" : "false"); return this; }
            /// <summary>A flag the web only ever writes as true.</summary>
            public Obj T(string k, bool v) { if (v) B(k, true); return this; }
            public Obj A(string k, string[] v) { Key(k); sb.Append('['); for (int i = 0; i < v.Length; i++) { if (i > 0) sb.Append(','); Str(sb, v[i]); } sb.Append(']'); return this; }
            public Obj Raw(string k) { Key(k); return this; }
            public void End() { sb.Append('}'); }
        }

        public static string Write(SpireGenome g)
        {
            var sb = new StringBuilder();
            var o = new Obj(sb).S("tpl", g.tpl).N("seed", g.seed);
            if (g.dome != null) { o.Raw("dome"); new Obj(sb).B("on", g.dome.on).N("rise", g.dome.rise).O("shells", g.dome.shells).S("bead", g.dome.bead).End(); }
            o.Raw("base"); new Obj(sb).N("n", g.@base.n).N("half", g.@base.half).N("h", g.@base.h).N("step", g.@base.step).A("frieze", g.@base.frieze).S("hook", g.@base.hook).End();
            var s = g.shaft;
            o.Raw("shaft"); new Obj(sb).N("h", s.h).S("core", s.core).A("segs", s.segs).B("ribs", s.ribs).S("rib", s.rib).S("ribHook", s.ribHook).O("wall", s.wall).O("taper", s.taper).O("lancets", s.lancets).T("pinnacles", s.pinnacles).O("steps", s.steps).O("arcade", s.arcade).End();
            var b = g.balc;
            o.Raw("balc"); new Obj(sb).N("n", b.n).N("half", b.half).N("taper", b.taper).S("frieze", b.frieze).S("bead", b.bead).S("hook", b.hook).T("roof", b.roof).T("top", b.top).End();
            o.Raw("drums"); new Obj(sb).N("n", g.drums.n).N("half", g.drums.half).N("h", g.drums.h).S("frieze", g.drums.frieze).End();
            o.A("neck", g.neck);
            if (g.gate != null) { o.Raw("gate"); new Obj(sb).B("on", g.gate.on).N("span", g.gate.span).N("h", g.gate.h).N("post", g.gate.post).O("beams", g.gate.beams).S("frieze", g.gate.frieze).End(); }
            var c = g.crown;
            o.Raw("crown"); var co = new Obj(sb).N("R", c.R).S("halo", c.halo).S("bead", c.bead).N("beads", c.beads).S("lamp", c.lamp).N("n", c.n);
            co.Raw("fans"); sb.Append('[');
            for (int i = 0; i < c.fans.Length; i++) { if (i > 0) sb.Append(','); var f = c.fans[i]; new Obj(sb).S("part", f.part).N("n", f.n).N("r", f.r).N("from", f.from).N("to", f.to).N("spin", f.spin).N("scale", f.scale).End(); }
            sb.Append(']');
            co.B("spire", c.spire).S("spirePart", c.spirePart).B("beams", c.beams).O("needle", c.needle).End();
            if (g.butt != null) { o.Raw("butt"); new Obj(sb).B("on", g.butt.on).S("part", g.butt.part).N("scale", g.butt.scale).End(); }
            if (g.bays != null)
            {
                o.Raw("bays"); var bo = new Obj(sb).B("on", g.bays.on).N("width", g.bays.width).N("size", g.bays.size);
                bo.Raw("rules"); var ro = new Obj(sb);
                foreach (string k in g.bays.keys) { ro.Raw(k); new Obj(sb).S("part", g.bays.rules[k].part).O("scale", g.bays.rules[k].scale).End(); }
                ro.End(); bo.End();
            }
            o.End();
            return sb.ToString();
        }

        static string S(JsonNode n, string k) { var v = n[k]; return v.Kind == JsonKind.String ? v.AsString : null; }
        static double N(JsonNode n, string k, double fallback) { var v = n[k]; return v.Kind == JsonKind.Number ? v.AsDouble : v.Kind == JsonKind.Bool ? (v.AsBool ? 1 : 0) : fallback; }
        static double O(JsonNode n, string k) { return N(n, k, double.NaN); }
        static bool B(JsonNode n, string k) { var v = n[k]; return v.Kind == JsonKind.Bool ? v.AsBool : v.Kind == JsonKind.Number ? v.AsDouble != 0 : v.Kind == JsonKind.String && v.AsString.Length > 0; }
        static string[] A(JsonNode n, string k) { var v = n[k]; var o = new string[v.Count]; for (int i = 0; i < o.Length; i++) o[i] = v[i].Kind == JsonKind.String ? v[i].AsString : null; return o; }

        /// <summary>Reads a genome saved by the web (Spire Forge's export, a Forge building's spec.spire). Fields it does not carry keep the web's defaults.</summary>
        public static SpireGenome Parse(string json) { return From(ForgeJson.Parse(json)); }

        public static SpireGenome From(JsonNode r)
        {
            var g = new SpireGenome { tpl = S(r, "tpl"), seed = N(r, "seed", 0) };
            var n = r["dome"]; if (n.Kind == JsonKind.Object) g.dome = new SpireDome { on = B(n, "on"), rise = N(n, "rise", 0.8), shells = O(n, "shells"), bead = S(n, "bead") };
            n = r["base"]; g.@base = new SpireBase { n = (int)N(n, "n", 0), half = N(n, "half", 0), h = N(n, "h", 0), step = N(n, "step", 1), frieze = A(n, "frieze"), hook = S(n, "hook") };
            n = r["shaft"]; g.shaft = new SpireShaft { h = N(n, "h", 0), core = S(n, "core"), segs = A(n, "segs"), ribs = B(n, "ribs"), rib = S(n, "rib"), ribHook = S(n, "ribHook"), wall = O(n, "wall"), taper = O(n, "taper"), lancets = O(n, "lancets"), pinnacles = B(n, "pinnacles"), steps = O(n, "steps"), arcade = O(n, "arcade") };
            n = r["balc"]; g.balc = new SpireBalc { n = (int)N(n, "n", 0), half = N(n, "half", 0), taper = N(n, "taper", 0), frieze = S(n, "frieze"), bead = S(n, "bead"), hook = S(n, "hook"), roof = B(n, "roof"), top = B(n, "top") };
            n = r["drums"]; g.drums = new SpireDrums { n = (int)N(n, "n", 0), half = N(n, "half", 0), h = N(n, "h", 0), frieze = S(n, "frieze") };
            g.neck = A(r, "neck");
            n = r["gate"]; if (n.Kind == JsonKind.Object) g.gate = new SpireGate { on = B(n, "on"), span = N(n, "span", 0.6), h = N(n, "h", 300), post = N(n, "post", 18), beams = O(n, "beams"), frieze = S(n, "frieze") };
            n = r["crown"];
            g.crown = new SpireCrown { R = N(n, "R", 0), halo = S(n, "halo"), bead = S(n, "bead"), beads = (int)N(n, "beads", 0), lamp = S(n, "lamp"), n = (int)N(n, "n", 0), spire = B(n, "spire"), spirePart = S(n, "spirePart"), beams = B(n, "beams"), needle = O(n, "needle") };
            var fans = n["fans"]; g.crown.fans = new SpireFan[fans.Count];
            for (int i = 0; i < fans.Count; i++) { var f = fans[i]; g.crown.fans[i] = new SpireFan { part = S(f, "part"), n = (int)N(f, "n", 0), r = N(f, "r", 0), from = N(f, "from", 0), to = N(f, "to", 0), spin = N(f, "spin", 0), scale = N(f, "scale", 1) }; }
            n = r["butt"]; if (n.Kind == JsonKind.Object) g.butt = new SpireButt { on = B(n, "on"), part = S(n, "part"), scale = N(n, "scale", 0.6) };
            n = r["bays"];
            if (n.Kind == JsonKind.Object)
            {
                g.bays = new SpireBays { on = B(n, "on"), width = N(n, "width", 30), size = N(n, "size", 0.8) };
                var rules = n["rules"]; foreach (string k in rules.Keys) g.bays.Set(k, new SpireRule { part = S(rules[k], "part"), scale = O(rules[k], "scale") });
            }
            return g;
        }
    }
}
