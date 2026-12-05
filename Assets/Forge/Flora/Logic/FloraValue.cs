// Forge.Flora.Logic: a recipe is data, as on the web ({ method, seed, ...numbers, levels: [...], force: {...} }). FloraValue is that
// data in C#: a number, a string, a flag, a list or an object, which can be copied and changed (Forge.Core's JsonNode cannot be
// changed, and a planting or a wood changes a preset's seed, key, crown and leaf parts before growing it).
//
// The two readers follow the two ways the web reads a recipe, which differ when a value is 0:
//   Num(key, d)    JavaScript's  o.key ?? d : d only when the key is missing or null
//   NumOr(key, d)  JavaScript's  o.key || d : d when the key is missing, null, 0 or NaN
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Forge.Core;

namespace Forge.Flora
{
    public enum FloraKind { Null, Bool, Number, String, List, Object }

    public sealed class FloraValue
    {
        public static readonly FloraValue None = new FloraValue(FloraKind.Null);

        public readonly FloraKind Kind;
        readonly bool b;
        readonly double num;
        readonly string str;
        readonly List<FloraValue> list;
        readonly Dictionary<string, FloraValue> map;
        readonly List<string> order;

        FloraValue(FloraKind k) { Kind = k; }
        FloraValue(bool v) { Kind = FloraKind.Bool; b = v; }
        FloraValue(double v) { Kind = FloraKind.Number; num = v; }
        FloraValue(string v) { Kind = FloraKind.String; str = v ?? ""; }
        FloraValue(List<FloraValue> v) { Kind = FloraKind.List; list = v; }
        FloraValue(Dictionary<string, FloraValue> m, List<string> o) { Kind = FloraKind.Object; map = m; order = o; }

        public static FloraValue Of(double v) { return new FloraValue(v); }
        public static FloraValue Of(string v) { return new FloraValue(v); }
        public static FloraValue Of(bool v) { return new FloraValue(v); }
        public static FloraValue NewList() { return new FloraValue(new List<FloraValue>()); }
        public static FloraValue NewObject() { return new FloraValue(new Dictionary<string, FloraValue>(StringComparer.Ordinal), new List<string>()); }
        public static FloraValue ListOf(params double[] v) { var l = NewList(); foreach (double x in v) l.list.Add(Of(x)); return l; }

        public bool IsNull { get { return Kind == FloraKind.Null; } }
        public bool IsList { get { return Kind == FloraKind.List; } }
        public bool IsObject { get { return Kind == FloraKind.Object; } }
        public bool IsString { get { return Kind == FloraKind.String; } }
        public bool IsNumber { get { return Kind == FloraKind.Number; } }
        public int Count { get { return Kind == FloraKind.List ? list.Count : Kind == FloraKind.Object ? map.Count : 0; } }
        public IList<string> Keys { get { return Kind == FloraKind.Object ? (IList<string>)order : new string[0]; } }

        public FloraValue this[string key] { get { FloraValue v; return Kind == FloraKind.Object && key != null && map.TryGetValue(key, out v) ? v : None; } }
        public FloraValue this[int i] { get { return Kind == FloraKind.List && i >= 0 && i < list.Count ? list[i] : None; } }
        public bool Has(string key) { return Kind == FloraKind.Object && map.ContainsKey(key) && map[key].Kind != FloraKind.Null; }

        /// <summary>JavaScript truthiness: null, false, 0, NaN and "" are false.</summary>
        public bool Truthy
        {
            get
            {
                switch (Kind)
                {
                    case FloraKind.Null: return false;
                    case FloraKind.Bool: return b;
                    case FloraKind.Number: return num != 0 && !double.IsNaN(num);
                    case FloraKind.String: return str.Length > 0;
                    default: return true;
                }
            }
        }
        public double AsNumber { get { return Kind == FloraKind.Number ? num : Kind == FloraKind.Bool ? (b ? 1 : 0) : double.NaN; } }
        public string AsString { get { return Kind == FloraKind.String ? str : Kind == FloraKind.Number ? num.ToString("R", CultureInfo.InvariantCulture) : ""; } }
        public bool AsBool { get { return Truthy; } }

        /// <summary>o.key ?? d</summary>
        public double Num(string key, double d) { var v = this[key]; return v.Kind == FloraKind.Number ? v.num : v.Kind == FloraKind.Bool ? (v.b ? 1 : 0) : d; }
        /// <summary>o.key || d</summary>
        public double NumOr(string key, double d) { var v = this[key]; return v.Truthy ? v.AsNumber : d; }
        public string Str(string key, string d) { var v = this[key]; return v.Kind == FloraKind.String ? v.str : d; }

        // ---- changing ----
        public FloraValue Set(string key, FloraValue v)
        {
            if (Kind != FloraKind.Object) throw new InvalidOperationException("FloraValue.Set: not an object");
            if (!map.ContainsKey(key)) order.Add(key);
            map[key] = v ?? None;
            return this;
        }
        public FloraValue Set(string key, double v) { return Set(key, Of(v)); }
        public FloraValue Set(string key, string v) { return Set(key, Of(v)); }
        public FloraValue Add(FloraValue v) { if (Kind != FloraKind.List) throw new InvalidOperationException("FloraValue.Add: not a list"); list.Add(v ?? None); return this; }
        /// <summary>Set by a path as the page's knobs name them: "levels.1.count", "force.strength", "lean.1".</summary>
        public bool SetPath(string path, double v)
        {
            var ks = path.Split('.'); FloraValue at = this;
            for (int i = 0; i + 1 < ks.Length; i++) { int n; at = int.TryParse(ks[i], out n) ? at[n] : at[ks[i]]; if (at.IsNull) return false; }
            string last = ks[ks.Length - 1]; int idx;
            if (at.Kind == FloraKind.List && int.TryParse(last, out idx)) { if (idx < 0 || idx >= at.list.Count) return false; at.list[idx] = Of(v); return true; }
            if (at.Kind != FloraKind.Object) return false;
            at.Set(last, v); return true;
        }
        public FloraValue GetPath(string path)
        {
            FloraValue at = this;
            foreach (string k in path.Split('.')) { int n; at = int.TryParse(k, out n) && at.Kind == FloraKind.List ? at[n] : at[k]; if (at.IsNull) return None; }
            return at;
        }

        /// <summary>A deep copy (the web's JSON.parse(JSON.stringify(recipe))).</summary>
        public FloraValue Clone()
        {
            switch (Kind)
            {
                case FloraKind.List: { var l = NewList(); foreach (var v in list) l.list.Add(v.Clone()); return l; }
                case FloraKind.Object: { var o = NewObject(); foreach (string k in order) o.Set(k, map[k].Clone()); return o; }
                default: return this;   // numbers, strings and flags never change
            }
        }

        // ---- to and from JSON ----
        public static FloraValue From(JsonNode n)
        {
            switch (n.Kind)
            {
                case JsonKind.Bool: return Of(n.AsBool);
                case JsonKind.Number: return Of(n.AsDouble);
                case JsonKind.String: return Of(n.AsString);
                case JsonKind.Array: { var l = NewList(); foreach (var v in n.Items) l.list.Add(From(v)); return l; }
                case JsonKind.Object: { var o = NewObject(); foreach (string k in n.Keys) o.Set(k, From(n[k])); return o; }
                default: return None;
            }
        }
        public static FloraValue Parse(string json) { return From(ForgeJson.Parse(json)); }

        public override string ToString() { var sb = new StringBuilder(); Write(sb); return sb.ToString(); }
        void Write(StringBuilder sb)
        {
            switch (Kind)
            {
                case FloraKind.Null: sb.Append("null"); break;
                case FloraKind.Bool: sb.Append(b ? "true" : "false"); break;
                case FloraKind.Number: sb.Append(num.ToString("R", CultureInfo.InvariantCulture)); break;
                case FloraKind.String:
                    sb.Append('"');
                    foreach (char c in str) { if (c == '"' || c == '\\') sb.Append('\\').Append(c); else if (c == '\n') sb.Append("\\n"); else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c); }
                    sb.Append('"'); break;
                case FloraKind.List:
                    sb.Append('[');
                    for (int i = 0; i < list.Count; i++) { if (i > 0) sb.Append(','); list[i].Write(sb); }
                    sb.Append(']'); break;
                case FloraKind.Object:
                    sb.Append('{');
                    for (int i = 0; i < order.Count; i++) { if (i > 0) sb.Append(','); sb.Append('"').Append(order[i]).Append("\":"); map[order[i]].Write(sb); }
                    sb.Append('}'); break;
            }
        }
    }
}
