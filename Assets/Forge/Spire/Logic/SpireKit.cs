// Forge.Spire (logic): the kit a tower is made of.
//
// A port of the three places the web keeps this:
//   packages/kit/creature-arch.js     CreatureArch: the parts a tower can draw (masked and empty ones left out), byId, byRole (archRoles)
//   packages/core/kit-utils.js        ForgeKit: rolesOf, pools: the parts a genome picks from, by role (every part, masked or not)
//   packages/city/creature-spire.js   part(id, role): a part by id, or a deterministic stand-in of the same role
//
// Read from Assets/Forge/Data/spire/spire-kit.json (tools/unity-export/export-spire.mjs): every part's drawing as CreatureArch reads it
// (8 steps a cubic, y down, rounded to 0.001 sheet px), in the kit file's order. The order matters: a seeded pick is an index into a pool.
// No UnityEngine.
using System;
using System.Collections.Generic;
using Forge.Core;
using Forge.Kit.Bake;

namespace Forge.Spire
{
    /// <summary>One polyline of a part's drawing: flat [x0, y0, x1, y1, ...], sheet px, y down, and its stroke colour.</summary>
    public sealed class SpirePoly
    {
        public double[] pts;
        /// <summary>The stroke as written ("#5fd38d"), or "" for none.</summary>
        public string color;
        /// <summary>The stroke as r, g, b in 0..1 (web hexRGB), or null when there is none or it is not 3 or 6 hex digits.</summary>
        public float[] rgb;
        public int Count { get { return pts.Length / 2; } }
    }

    public sealed class SpirePart
    {
        public string id, species, side;
        public double w, h;
        /// <summary>The part's place in the kit file (0 first).</summary>
        public int index;
        /// <summary>CreatureArch leaves it out: it has a mask or clip path, or nothing to draw. It can still be named by a genome (a stand-in is drawn).</summary>
        public bool skip;
        public bool center;
        public SpirePoly[] polys = new SpirePoly[0];

        // caches, as the web hangs them on the part (p._lod, p._solidRead, p._solidCache)
        internal Dictionary<int, SpirePoly[]> lod;
        internal bool solidReadDone; internal PartDrawing solidRead;
        internal Dictionary<string, SolidResult> solidCache;

        public override string ToString() { return id; }
    }

    public sealed class SpireStyle
    {
        public string id, name, kind;
        public int kindIndex;
        public float[] ink, fog, line, warm;
        public float[][] sky;      // top, mid, horizon
        public float bands, curve, roof, steps, light, lineStr, hatch;
    }

    public sealed class SpireKit
    {
        /// <summary>ForgeKit.ROLES: the order a pool is listed in.</summary>
        public static readonly string[] Roles = { "frieze", "hook", "bead", "core", "segment", "rib", "halo", "lamp", "blade", "spire", "buttress" };

        /// <summary>Every part of the kit file, in its order.</summary>
        public readonly List<SpirePart> All = new List<SpirePart>();
        /// <summary>CreatureArch.byId: the parts that can be drawn.</summary>
        public readonly Dictionary<string, SpirePart> ById = new Dictionary<string, SpirePart>(StringComparer.Ordinal);
        /// <summary>CreatureArch.byRole (archRoles over the parts that can be drawn).</summary>
        public readonly Dictionary<string, List<SpirePart>> ByRole = new Dictionary<string, List<SpirePart>>(StringComparer.Ordinal);
        /// <summary>ForgeKit.pools(tagRoles(all parts)): what a genome picks from.</summary>
        public readonly Dictionary<string, List<SpirePart>> Pool = new Dictionary<string, List<SpirePart>>(StringComparer.Ordinal);
        public readonly List<SpireStyle> Styles = new List<SpireStyle>();
        public string[] Forms = new string[0];

        public SpireStyle Style(string id) { foreach (var s in Styles) if (s.id == id) return s; return null; }

        // ---- roles ----

        /// <summary>ForgeKit.rolesOf (packages/core/kit-utils.js): Spire Forge's own reading. Letters and dial parts are never ornament.</summary>
        public static List<string> RolesOf(SpirePart p)
        {
            var r = new List<string>();
            if (p.species == "sheet-xenoglyph") { r.Add("glyph"); return r; }
            if (p.species == "sheet-spine-dial") { r.Add("dial"); return r; }
            double w = p.w, h = p.h, m = Math.Max(w, h); bool C = p.side == "center";
            if (m < 14) return r;
            if (w >= 24 && w <= 95 && h >= 12 && h <= 52 && w >= h * 1.1) r.Add("frieze");
            if (!C && m >= 18 && m <= 60) r.Add("hook");
            if (C && Math.Abs(w - h) < 0.22 * w && m >= 20 && m <= 60) r.Add("bead");
            if (C && h >= 250 && w <= 230) r.Add("core");
            if (C && h >= 25 && h <= 95 && w <= 64 && h >= 1.25 * w) r.Add("segment");
            if (!C && h >= 40 && h <= 140 && h >= 1.9 * w) r.Add("rib");
            if (C && w >= 100 && w <= 250 && Math.Abs(w - h) < 0.16 * w) r.Add("halo");
            if (C && w >= 24 && w <= 100 && h >= 30 && h <= 130) r.Add("lamp");
            if (!C && m >= 22 && m <= 130) r.Add("blade");
            if (C && h >= 60 && w <= 38 && h >= 2.4 * w) r.Add("spire");
            if (!C && m >= 90 && m <= 240) r.Add("buttress");
            return r;
        }

        /// <summary>CreatureArch.archRoles (packages/kit/creature-arch.js): the same thresholds, with no species left out.</summary>
        public static List<string> ArchRoles(SpirePart p)
        {
            var r = new List<string>();
            double w = p.w, h = p.h, mx = Math.Max(w, h); bool C = p.side == "center";
            if (mx < 14) return r;
            if (w >= 24 && w <= 95 && h >= 12 && h <= 52 && w >= h * 1.1) r.Add("frieze");
            if (!C && mx >= 18 && mx <= 60) r.Add("hook");
            if (C && Math.Abs(w - h) < 0.22 * w && mx >= 20 && mx <= 60) r.Add("bead");
            if (C && h >= 250 && w <= 230) r.Add("core");
            if (C && h >= 25 && h <= 95 && w <= 64 && h >= 1.25 * w) r.Add("segment");
            if (C && w >= 24 && w <= 100 && h >= 30 && h <= 130) r.Add("lamp");
            if (!C && mx >= 22 && mx <= 130) r.Add("blade");
            if (C && h >= 60 && w <= 38 && h >= 2.4 * w) r.Add("spire");
            if (!C && h >= 40 && h <= 140 && h >= 1.9 * w) r.Add("rib");
            if (C && w >= 100 && w <= 250 && Math.Abs(w - h) < 0.16 * w) r.Add("halo");
            if (!C && mx >= 90 && mx <= 240) r.Add("buttress");
            return r;
        }

        void Index(SpirePart p)
        {
            p.index = All.Count; p.center = p.side == "center";
            All.Add(p);
            foreach (string role in RolesOf(p)) { List<SpirePart> l; if (Pool.TryGetValue(role, out l)) l.Add(p); }
            if (p.skip) return;
            ById[p.id] = p;
            foreach (string role in ArchRoles(p))
            {
                List<SpirePart> l; if (!ByRole.TryGetValue(role, out l)) ByRole[role] = l = new List<SpirePart>();
                l.Add(p);
            }
        }

        public SpireKit() { foreach (string r in Roles) Pool[r] = new List<SpirePart>(); }

        /// <summary>A kit from parts made in code (tests, a kit of your own). Parts are indexed in the order given.</summary>
        public static SpireKit FromParts(IEnumerable<SpirePart> parts)
        {
            var kit = new SpireKit();
            foreach (var p in parts) { foreach (var pl in p.polys) if (pl.rgb == null) pl.rgb = HexRgb(pl.color); kit.Index(p); }
            return kit;
        }

        public static SpireKit Parse(string json)
        {
            var root = ForgeJson.Parse(json);
            if (root["kind"].AsString != "spire-kit") throw new FormatException("SpireKit: not a spire-kit.json (kind '" + root["kind"].AsString + "')");
            var kit = new SpireKit();
            foreach (var n in root["parts"].Items)
            {
                var p = new SpirePart { id = n["id"].AsString, species = n["species"].AsString, side = n["side"].AsString, w = n["w"].AsDouble, h = n["h"].AsDouble, skip = n["skip"].AsBool };
                var polys = n["polys"].Items; p.polys = new SpirePoly[polys.Count];
                for (int i = 0; i < polys.Count; i++)
                {
                    var src = polys[i]["pts"].Items; var pts = new double[src.Count];
                    for (int k = 0; k < pts.Length; k++) pts[k] = src[k].AsDouble;
                    string c = polys[i]["color"].AsString ?? "";
                    p.polys[i] = new SpirePoly { pts = pts, color = c, rgb = HexRgb(c) };
                }
                kit.Index(p);
            }
            foreach (var s in root["styles"].Items)
            {
                var st = new SpireStyle
                {
                    id = s["id"].AsString, name = s["name"].AsString, kind = s["kind"].AsString, kindIndex = s["kindIndex"].AsInt,
                    ink = F3(s["ink"]), fog = F3(s["fog"]), line = F3(s["line"]), warm = F3(s["warm"]),
                    sky = new[] { F3(s["sky"][0]), F3(s["sky"][1]), F3(s["sky"][2]) },
                    bands = s["bands"].AsFloat, curve = s["curve"].AsFloat, roof = s["roof"].AsFloat, steps = s["steps"].AsFloat, light = s["light"].AsFloat, lineStr = s["lineStr"].AsFloat, hatch = s["hatch"].AsFloat,
                };
                kit.Styles.Add(st);
            }
            kit.Forms = root["forms"].ToStringArray();
            return kit;
        }
        static float[] F3(JsonNode n) { return new[] { n[0].AsFloat, n[1].AsFloat, n[2].AsFloat }; }

        // ---- lookups ----

        /// <summary>FNV-1a over the string's UTF-16 code units (creature-spire.js hash).</summary>
        public static uint Hash(string s)
        {
            unchecked { uint h = 2166136261u; for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619u; } return h; }
        }

        /// <summary>
        /// creature-spire.js part(id, role): the part of that id if it can be drawn; if not (it is missing, or masked), a part of the same
        /// role chosen by the id's hash, so the tower never loses a section. null when the role has no parts.
        /// </summary>
        public SpirePart Part(string id, string role)
        {
            SpirePart p;
            if (!string.IsNullOrEmpty(id) && ById.TryGetValue(id, out p)) return p;
            List<SpirePart> list;
            if (string.IsNullOrEmpty(role) || !ByRole.TryGetValue(role, out list) || list.Count == 0) return null;
            return list[(int)(Hash(string.IsNullOrEmpty(id) ? role : id) % (uint)list.Count)];
        }

        /// <summary>creature-spire.js hexRGB: "#abc" or "#aabbcc" as r, g, b in 0..1; anything else null.</summary>
        public static float[] HexRgb(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return null;
            string s = hex.Replace("#", "");
            if (s.Length == 3) s = "" + s[0] + s[0] + s[1] + s[1] + s[2] + s[2];
            if (s.Length != 6) return null;
            int v = 0;
            for (int i = 0; i < 6; i++)
            {
                char c = s[i]; int d = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
                if (d < 0) return null;
                v = v * 16 + d;
            }
            return new[] { ((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f };
        }

        // 2^(key / 2) as V8's Math.pow(2, key / 2) gives it. A whole power of two is exact everywhere. For an odd key V8's pow is one step
        // below the nearest double (2^1.5 = 2.82842712474619, not ...1903), except 2^0.5 itself; other maths libraries round it properly.
        // The tolerance is compared with distances between points on a 0.001 grid, which land on it exactly (2 px across and 2 px up is
        // 8 = t squared at key 3), so the last bit decides whether a point is kept. Checked against Node for keys -9 .. 41.
        static double HalfOctave(int key)
        {
            int n = (key % 2 == 0) ? key / 2 : (key - 1) / 2;
            double p2 = 1; for (int i = 0; i < n; i++) p2 *= 2; for (int i = 0; i > n; i--) p2 /= 2;
            if (key % 2 == 0) return p2;
            double root = Math.Sqrt(2.0);
            if (key != 1) root = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(root) - 1);
            return root * p2;
        }

        /// <summary>
        /// creature-spire.js simplified(p, tol): each polyline reduced to a tolerance (Douglas-Peucker), strokes smaller than it dropped.
        /// tol is in the part's own units; it is bucketed (half octaves) so parts stood at nearly the same scale share one result.
        /// </summary>
        public static SpirePoly[] Simplified(SpirePart p, double tol)
        {
            int key = (int)JsMath.Round(Math.Log(Math.Max(tol, 0.05), 2.0) * 2);
            if (p.lod == null) p.lod = new Dictionary<int, SpirePoly[]>();
            SpirePoly[] hit; if (p.lod.TryGetValue(key, out hit)) return hit;
            double t = HalfOctave(key), t2 = t * t; var o = new List<SpirePoly>();
            var stack = new List<int>();
            foreach (var pl in p.polys)
            {
                int n = pl.Count; if (n < 2) continue;
                var q = pl.pts;
                double x0 = double.PositiveInfinity, x1 = double.NegativeInfinity, y0 = double.PositiveInfinity, y1 = double.NegativeInfinity;
                for (int i = 0; i < n; i++) { double x = q[i * 2], y = q[i * 2 + 1]; if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
                if (x1 - x0 < t && y1 - y0 < t) continue;
                var keep = new bool[n]; keep[0] = keep[n - 1] = true;
                stack.Clear(); stack.Add(0); stack.Add(n - 1);
                while (stack.Count > 0)
                {
                    int b = stack[stack.Count - 1], a = stack[stack.Count - 2]; stack.RemoveRange(stack.Count - 2, 2);
                    if (b - a < 2) continue;
                    double ax = q[a * 2], ay = q[a * 2 + 1], dx = q[b * 2] - ax, dy = q[b * 2 + 1] - ay, len2 = dx * dx + dy * dy;
                    double worst = -1; int wi = -1;
                    for (int i = a + 1; i < b; i++)
                    {
                        double px = q[i * 2] - ax, py = q[i * 2 + 1] - ay, d2;
                        if (len2 < 1e-9) d2 = px * px + py * py;
                        else { double u = Math.Max(0, Math.Min(1, (px * dx + py * dy) / len2)), ex = px - u * dx, ey = py - u * dy; d2 = ex * ex + ey * ey; }
                        if (d2 > worst) { worst = d2; wi = i; }
                    }
                    if (worst > t2) { keep[wi] = true; stack.Add(a); stack.Add(wi); stack.Add(wi); stack.Add(b); }
                }
                int m = 0; for (int i = 0; i < n; i++) if (keep[i]) m++;
                var r = new double[m * 2]; int w = 0;
                for (int i = 0; i < n; i++) if (keep[i]) { r[w++] = q[i * 2]; r[w++] = q[i * 2 + 1]; }
                o.Add(new SpirePoly { pts = r, color = pl.color, rgb = pl.rgb });
            }
            return p.lod[key] = o.ToArray();
        }
    }
}
