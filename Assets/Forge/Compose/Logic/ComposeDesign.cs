// Forge.Compose: a design made in Compose, and the JSON the web keeps it as.
//
// On the web (world/forge/web/compose.html and compose-hex.html) a design is a sheet species plus its edits:
//   edits = { swap: { cellKey: partId }, off: { cellKey: true }, segs: int, details: bool, look: id }
// "Save to world" writes it as a species record in the world file (world/forge/web/forge-world.js; "Export" downloads the
// whole world as forge-<name>.forge.json):
//   { id, type: "species", name, recipe: { kind: "composed", sheet, edits, layout: [...], placements: [...] }, refs: ["part:P001", ...], svg, source }
// ToRecordJson writes that record; FromJson reads a record, a bare recipe, or a whole world file (its first composed species, or
// the one with the given id). The web's Compose reopens a record from recipe.sheet and recipe.edits alone; layout and placements
// are for the tools that read a composed creature without Compose (Bestiary Forge reads layout).
//
// Unity-only fields ride inside edits, where the web's Compose carries them through a reopen and a save untouched and ignores them:
//   edits.ext      { cellKey: { rot, flip, scale, hide } }   a cell turned, flipped, resized or cleared
//   edits.symmetry false: side cells are not mirrored
//   edits.locks    [cellKey | "segs"]   what bloom may not change
// and beside them in the recipe: seed, generation (how many blooms deep), parent (the design it was bloomed from).
using System;
using System.Collections.Generic;
using System.Globalization;
using Forge.Core;

namespace Forge.Compose
{
    /// <summary>A Unity-only tweak of one cell.</summary>
    public sealed class CellTweak
    {
        public double rot;        // degrees
        public bool flip, hide;
        public double scale = 1;  // times the cell's own scale
        public bool IsDefault { get { return rot == 0 && !flip && !hide && scale == 1; } }
        public CellTweak Clone() { return (CellTweak)MemberwiseClone(); }
    }

    /// <summary>A JSON object being written: keys in the order they were set (Forge.Core's JsonNode is read-only). Values: string, double, bool, null, JObj, List&lt;object&gt;.</summary>
    public sealed class JObj
    {
        readonly List<string> keys = new List<string>();
        readonly Dictionary<string, object> vals = new Dictionary<string, object>(StringComparer.Ordinal);
        public void Set(string k, object v) { if (!vals.ContainsKey(k)) keys.Add(k); vals[k] = v; }
        public bool Has(string k) { return vals.ContainsKey(k); }
        public object Get(string k) { object v; return vals.TryGetValue(k, out v) ? v : null; }
        public override string ToString() { var sb = new System.Text.StringBuilder(); Write(this, sb); return sb.ToString(); }

        public static void Write(object v, System.Text.StringBuilder sb)
        {
            if (v == null) sb.Append("null");
            else if (v is bool) sb.Append((bool)v ? "true" : "false");
            else if (v is string) Str((string)v, sb);
            else if (v is JObj)
            {
                var o = (JObj)v; sb.Append('{');
                for (int i = 0; i < o.keys.Count; i++) { if (i > 0) sb.Append(','); Str(o.keys[i], sb); sb.Append(':'); Write(o.vals[o.keys[i]], sb); }
                sb.Append('}');
            }
            else if (v is List<object>)
            {
                var a = (List<object>)v; sb.Append('[');
                for (int i = 0; i < a.Count; i++) { if (i > 0) sb.Append(','); Write(a[i], sb); }
                sb.Append(']');
            }
            else
            {
                double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d)) sb.Append("null");
                else if (d == Math.Floor(d) && Math.Abs(d) < 1e15) sb.Append(((long)d).ToString(CultureInfo.InvariantCulture));
                else sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
            }
        }

        static void Str(string s, System.Text.StringBuilder sb)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            sb.Append('"');
        }
    }

    public sealed class ComposeDesign
    {
        public string name = "";
        public string id = "";             // the web record's id, when it came from one
        public string sheet = "";
        // edits, as the web keeps them
        public readonly List<string> swapOrder = new List<string>();   // the order the swaps were made in (a JavaScript object keeps it)
        public readonly Dictionary<string, string> swap = new Dictionary<string, string>(StringComparer.Ordinal);
        public readonly List<string> off = new List<string>();
        public int segs;
        public bool details = true;
        public string look = "";
        // Unity-only
        public readonly Dictionary<string, CellTweak> ext = new Dictionary<string, CellTweak>(StringComparer.Ordinal);
        public bool symmetry = true;
        public readonly List<string> locks = new List<string>();
        public long seed;
        public int generation;
        public string parent = "";

        public void SetSwap(string key, string partId)
        {
            if (string.IsNullOrEmpty(partId)) { ClearSwap(key); return; }
            if (!swap.ContainsKey(key)) swapOrder.Add(key);
            swap[key] = partId;
        }
        public void ClearSwap(string key) { if (swap.Remove(key)) swapOrder.Remove(key); }
        public string SwapOf(string key) { string v; return swap.TryGetValue(key, out v) ? v : null; }
        public bool IsLocked(string key) { return locks.Contains(key); }
        public void SetLocked(string key, bool on) { if (on) { if (!locks.Contains(key)) locks.Add(key); } else locks.Remove(key); }
        public CellTweak TweakOf(string key, bool create = false)
        {
            CellTweak t;
            if (ext.TryGetValue(key, out t)) return t;
            if (!create) return null;
            ext[key] = t = new CellTweak();
            return t;
        }

        public ComposeDesign Clone()
        {
            var d = new ComposeDesign { name = name, id = id, sheet = sheet, segs = segs, details = details, look = look, symmetry = symmetry, seed = seed, generation = generation, parent = parent };
            foreach (var k in swapOrder) d.SetSwap(k, swap[k]);
            d.off.AddRange(off); d.locks.AddRange(locks);
            foreach (var kv in ext) d.ext[kv.Key] = kv.Value.Clone();
            return d;
        }

        /// <summary>What two designs must share to be the same creature: the sheet, the swaps, the length (not the name, look or locks).</summary>
        public string Key()
        {
            var keys = new List<string>(swap.Keys); keys.Sort(string.CompareOrdinal);
            var sb = new System.Text.StringBuilder();
            sb.Append(segs.ToString(CultureInfo.InvariantCulture)).Append('|');
            for (int i = 0; i < keys.Count; i++) { if (i > 0) sb.Append(';'); sb.Append(keys[i]).Append('=').Append(swap[keys[i]]); }
            return sb.ToString();
        }

        // ---- JSON -----------------------------------------------------------------------------------------------------------

        /// <summary>JavaScript's (+x.toFixed(d)): the decimal nearest x, a tie going away from zero, decided on the double's exact value.</summary>
        public static double ToFixed(double x, int d)
        {
            if (double.IsNaN(x) || double.IsInfinity(x) || x == 0) return x;
            double ax = Math.Abs(x), p = Math.Pow(10, d), fl = Math.Floor(ax * p);
            long bits = BitConverter.DoubleToInt64Bits(ax); int e = (int)((bits >> 52) & 0x7ff); long m = bits & 0xfffffffffffffL;
            if (e == 0) e = 1; else m |= 1L << 52;
            int sh = 1075 - e;   // ax = m / 2^sh
            double n;
            if (sh < 0 || sh > 64 || fl > 1e8) n = Math.Round(ax * p, MidpointRounding.AwayFromZero);
            else
            {
                // is ax * p >= fl + 1/2 ?  <=>  m * 2p >= (2 fl + 1) * 2^sh, in whole numbers
                decimal left = (decimal)m * 2m * (decimal)p, right = (2m * (decimal)fl + 1m);
                for (int i = 0; i < sh; i++) right *= 2m;
                // floor itself can be one off when ax * p rounded up to a whole number: step back if so
                decimal whole = (decimal)fl; for (int i = 0; i < sh; i++) whole *= 2m;
                if ((decimal)m * (decimal)p < whole) { fl -= 1; right = 2m * (decimal)fl + 1m; for (int i = 0; i < sh; i++) right *= 2m; }
                n = left >= right ? fl + 1 : fl;
            }
            double v = n / p;
            return x < 0 ? -v : v;
        }

        static object Num(double v) { return v; }

        JObj EditsJson()
        {
            var e = new JObj();
            var sw = new JObj(); foreach (var k in swapOrder) Set(sw, k, swap[k]);
            var of = new JObj(); foreach (var k in off) Set(of, k, true);
            Set(e, "swap", sw); Set(e, "off", of); Set(e, "segs", Num(segs)); Set(e, "details", details);
            if (!string.IsNullOrEmpty(look)) Set(e, "look", look);
            var x = new JObj(); bool any = false;
            var keys = new List<string>(ext.Keys); keys.Sort(string.CompareOrdinal);
            foreach (var k in keys)
            {
                var t = ext[k]; if (t == null || t.IsDefault) continue;
                var o = new JObj();
                if (t.rot != 0) Set(o, "rot", Num(t.rot));
                if (t.flip) Set(o, "flip", true);
                if (t.scale != 1) Set(o, "scale", Num(t.scale));
                if (t.hide) Set(o, "hide", true);
                Set(x, k, o); any = true;
            }
            if (any) Set(e, "ext", x);
            if (!symmetry) Set(e, "symmetry", false);
            if (locks.Count > 0) { var a = new List<object>(); foreach (var k in locks) Add(a, k); Set(e, "locks", a); }
            return e;
        }

        /// <summary>The recipe as the web's Compose saves it. placed: the design's placements (ComposeKit.Place), or null to leave layout and placements out.</summary>
        public JObj RecipeJson(IList<Placed> placed)
        {
            var r = new JObj();
            Set(r, "kind", "composed"); Set(r, "sheet", sheet); Set(r, "edits", EditsJson());
            if (placed != null)
            {
                var layout = new List<object>(); var pls = new List<object>();
                foreach (var p in placed)
                {
                    var l = new JObj();
                    Set(l, "part", p.part); Set(l, "x", Num(ToFixed(p.x, 2))); Set(l, "y", Num(ToFixed(p.y, 2))); Set(l, "scale", Num(ToFixed(p.scale, 3)));
                    if (p.rot != 0) Set(l, "rotate", Num(p.rot));
                    Add(layout, l);
                    var q = new JObj();
                    Set(q, "part", p.part); Set(q, "x", Num(ToFixed(p.x, 2))); Set(q, "y", Num(ToFixed(p.y, 2))); Set(q, "scale", Num(ToFixed(p.scale, 3)));
                    Set(q, "mirrored", (p.side == "l" && !p.free)); Set(q, "role", p.role);
                    if (p.rot != 0) Set(q, "rot", Num(p.rot));
                    if (p.flip) Set(q, "flip", true);
                    Add(pls, q);
                }
                Set(r, "layout", layout); Set(r, "placements", pls);
            }
            if (seed != 0) Set(r, "seed", Num(seed));
            if (generation != 0) Set(r, "generation", Num(generation));
            if (!string.IsNullOrEmpty(parent)) Set(r, "parent", parent);
            return r;
        }

        /// <summary>A species record for the web's world file (what world.put() is handed, plus the id when there is one).</summary>
        public JObj RecordJson(IList<Placed> placed, string svg = null)
        {
            var o = new JObj();
            if (!string.IsNullOrEmpty(id)) Set(o, "id", id);
            Set(o, "type", "species");
            Set(o, "name", string.IsNullOrEmpty(name) ? sheet + " remix" : name);
            Set(o, "recipe", RecipeJson(placed));
            var refs = new List<object>(); var seen = new HashSet<string>(StringComparer.Ordinal);
            if (placed != null) foreach (var p in placed) if (seen.Add(p.part)) Add(refs, "part:" + p.part);
            Set(o, "refs", refs);
            Set(o, "svg", svg);
            var src = new JObj(); Set(src, "tool", "Forge Compose (Unity)"); Set(o, "source", src);
            return o;
        }

        public string ToRecordJson(IList<Placed> placed, string svg = null) { return RecordJson(placed, svg).ToString(); }

        /// <summary>A world file holding these records, importable by the web's Forge ("Import world").</summary>
        public static string WorldFileJson(string worldName, IList<JObj> records)
        {
            var o = new JObj();
            Set(o, "format", "forge-world"); Set(o, "version", Num(1));
            var w = new JObj(); Set(w, "id", "unity"); Set(w, "name", worldName ?? "From Unity"); Set(o, "world", w);
            var arr = new List<object>(); int n = 0;
            foreach (var r in records)
            {
                // a world file's objects carry an id and a version (forge-world.js importWorld keeps them as they are)
                if (!r.Has("id")) Set(r, "id", "species_unity-compose-" + (++n));
                if (!r.Has("version")) Set(r, "version", Num(1));
                Add(arr, r);
            }
            Set(o, "objects", arr);
            return o.ToString();
        }

        /// <summary>Read a design from a record, a bare recipe, or a world file (objectId: which record; empty: the first composed one). Null when there is none.</summary>
        public static ComposeDesign FromJson(string json, string objectId = null)
        {
            JsonNode n; string err;
            if (!ForgeJson.TryParse(json, out n, out err)) throw new FormatException("Not JSON: " + err);
            return FromNode(n, objectId);
        }

        /// <summary>Every composed design in a world file (or the one design of a record or recipe).</summary>
        public static List<ComposeDesign> AllFromJson(string json)
        {
            JsonNode n; string err;
            if (!ForgeJson.TryParse(json, out n, out err)) throw new FormatException("Not JSON: " + err);
            var o = new List<ComposeDesign>();
            if (n["objects"].Kind == JsonKind.Array) { foreach (var rec in n["objects"].Items) { var d = FromNode(rec, null); if (d != null) o.Add(d); } }
            else { var d = FromNode(n, null); if (d != null) o.Add(d); }
            return o;
        }

        static ComposeDesign FromNode(JsonNode n, string objectId)
        {
            if (n["objects"].Kind == JsonKind.Array)
            {
                foreach (var rec in n["objects"].Items)
                {
                    if (!string.IsNullOrEmpty(objectId) && rec.GetString("id", "") != objectId) continue;
                    var d = FromNode(rec, null); if (d != null) return d;
                }
                return null;
            }
            JsonNode r = n["recipe"].Kind == JsonKind.Object ? n["recipe"] : n;
            if (r.GetString("kind", "") != "composed" || string.IsNullOrEmpty(r.GetString("sheet", ""))) return null;
            var o = new ComposeDesign { sheet = r.GetString("sheet", ""), name = n.GetString("name", ""), id = n.GetString("id", "") };
            var e = r["edits"];
            foreach (var k in e["swap"].Keys) { string v = e["swap"][k].AsString; if (!string.IsNullOrEmpty(v)) o.SetSwap(k, v); }
            foreach (var k in e["off"].Keys) if (e["off"][k].AsBool) o.off.Add(k);
            o.segs = e["segs"].Kind == JsonKind.Number ? (int)e["segs"].AsDouble : 0;   // JavaScript's (s | 0) truncates
            o.details = e.GetBool("details", true);
            o.look = e.GetString("look", "");
            foreach (var k in e["ext"].Keys)
            {
                var t = e["ext"][k];
                var c = new CellTweak { rot = t.GetDouble("rot", 0), flip = t.GetBool("flip", false), scale = t.GetDouble("scale", 1), hide = t.GetBool("hide", false) };
                if (!c.IsDefault) o.ext[k] = c;
            }
            o.symmetry = e.GetBool("symmetry", true);
            if (e["locks"].Kind == JsonKind.Array) foreach (var k in e["locks"].Items) if (k.Kind == JsonKind.String) o.locks.Add(k.AsString);
            o.seed = (long)r.GetDouble("seed", 0);
            o.generation = (int)r.GetDouble("generation", 0);
            o.parent = r.GetString("parent", "");
            return o;
        }

        static void Set(JObj o, string k, object v) { o.Set(k, v); }
        static void Add(List<object> a, object v) { a.Add(v); }
    }
}
