// Forge.Core: a small JSON reader for what Unity's JsonUtility cannot read (a free-form object, a dictionary, arrays of arrays).
// No UnityEngine and no packages, so it compiles in Forge.Core (noEngineReferences) and in a plain console harness.
//
//   JsonNode n = ForgeJson.Parse(text);
//   n["beh"]["dash"]["every"][0].AsDouble     n.Has("lure")     n.Keys     n.Count     n.TryGet("x", out var v)
//
// Numbers are read as double (invariant culture). A missing key or index returns JsonNode.Missing (Kind None), so chains do
// not throw; check IsNone / Has where it matters. Parse throws FormatException on malformed text, with the position.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Forge.Core
{
    public enum JsonKind { None, Null, Bool, Number, String, Array, Object }

    public sealed class JsonNode
    {
        public static readonly JsonNode Missing = new JsonNode(JsonKind.None);

        public readonly JsonKind Kind;
        bool b;
        double num;
        string str;
        List<JsonNode> arr;
        Dictionary<string, JsonNode> obj;
        List<string> order;   // keys in the order they were written

        JsonNode(JsonKind kind) { Kind = kind; }

        public static JsonNode Null() { return new JsonNode(JsonKind.Null); }
        public static JsonNode Bool(bool v) { var n = new JsonNode(JsonKind.Bool); n.b = v; return n; }
        public static JsonNode Number(double v) { var n = new JsonNode(JsonKind.Number); n.num = v; return n; }
        public static JsonNode String(string v) { var n = new JsonNode(JsonKind.String); n.str = v ?? ""; return n; }
        public static JsonNode NewArray() { var n = new JsonNode(JsonKind.Array); n.arr = new List<JsonNode>(); return n; }
        public static JsonNode NewObject() { var n = new JsonNode(JsonKind.Object); n.obj = new Dictionary<string, JsonNode>(StringComparer.Ordinal); n.order = new List<string>(); return n; }

        public bool IsNone { get { return Kind == JsonKind.None; } }
        public bool IsNull { get { return Kind == JsonKind.Null || Kind == JsonKind.None; } }
        public int Count { get { return Kind == JsonKind.Array ? arr.Count : Kind == JsonKind.Object ? obj.Count : 0; } }
        public IReadOnlyList<string> Keys { get { return Kind == JsonKind.Object ? (IReadOnlyList<string>)order : Array.Empty<string>(); } }
        public IReadOnlyList<JsonNode> Items { get { return Kind == JsonKind.Array ? (IReadOnlyList<JsonNode>)arr : Array.Empty<JsonNode>(); } }

        public JsonNode this[string key]
        {
            get { JsonNode v; return Kind == JsonKind.Object && key != null && obj.TryGetValue(key, out v) ? v : Missing; }
        }
        public JsonNode this[int index]
        {
            get { return Kind == JsonKind.Array && index >= 0 && index < arr.Count ? arr[index] : Missing; }
        }
        public bool Has(string key) { return Kind == JsonKind.Object && key != null && obj.ContainsKey(key); }
        public bool TryGet(string key, out JsonNode value)
        {
            value = Missing;
            return Kind == JsonKind.Object && key != null && obj.TryGetValue(key, out value);
        }

        public bool AsBool { get { return Kind == JsonKind.Bool ? b : Kind == JsonKind.Number && num != 0; } }
        public double AsDouble { get { return Kind == JsonKind.Number ? num : Kind == JsonKind.Bool ? (b ? 1 : 0) : 0; } }
        public float AsFloat { get { return (float)AsDouble; } }
        public int AsInt { get { return (int)Math.Round(AsDouble); } }
        public string AsString
        {
            get
            {
                switch (Kind)
                {
                    case JsonKind.String: return str;
                    case JsonKind.Number: return num.ToString("R", CultureInfo.InvariantCulture);
                    case JsonKind.Bool: return b ? "true" : "false";
                    default: return "";
                }
            }
        }
        public double GetDouble(string key, double fallback) { var v = this[key]; return v.Kind == JsonKind.Number ? v.num : fallback; }
        public string GetString(string key, string fallback) { var v = this[key]; return v.Kind == JsonKind.String ? v.str : fallback; }
        public bool GetBool(string key, bool fallback) { var v = this[key]; return v.Kind == JsonKind.Bool ? v.b : fallback; }

        public float[] ToFloatArray()
        {
            if (Kind != JsonKind.Array) return Array.Empty<float>();
            var r = new float[arr.Count];
            for (int i = 0; i < r.Length; i++) r[i] = arr[i].AsFloat;
            return r;
        }
        public string[] ToStringArray()
        {
            if (Kind != JsonKind.Array) return Array.Empty<string>();
            var r = new string[arr.Count];
            for (int i = 0; i < r.Length; i++) r[i] = arr[i].AsString;
            return r;
        }

        internal void Add(JsonNode v) { arr.Add(v); }
        internal void Set(string k, JsonNode v) { if (!obj.ContainsKey(k)) order.Add(k); obj[k] = v; }

        public override string ToString() { var sb = new StringBuilder(); ForgeJson.Write(this, sb); return sb.ToString(); }
    }

    public static class ForgeJson
    {
        public static JsonNode Parse(string text)
        {
            if (text == null) throw new ArgumentNullException("text");
            int i = 0;
            SkipWs(text, ref i);
            var v = ReadValue(text, ref i, 0);
            SkipWs(text, ref i);
            if (i != text.Length) throw Fail(text, i, "text after the value");
            return v;
        }

        public static bool TryParse(string text, out JsonNode node, out string error)
        {
            try { node = Parse(text); error = null; return true; }
            catch (FormatException e) { node = JsonNode.Missing; error = e.Message; return false; }
        }

        const int MaxDepth = 256;

        static JsonNode ReadValue(string s, ref int i, int depth)
        {
            if (depth > MaxDepth) throw Fail(s, i, "nested too deep");
            if (i >= s.Length) throw Fail(s, i, "unexpected end");
            char c = s[i];
            switch (c)
            {
                case '{': return ReadObject(s, ref i, depth);
                case '[': return ReadArray(s, ref i, depth);
                case '"': return JsonNode.String(ReadString(s, ref i));
                case 't': Expect(s, ref i, "true"); return JsonNode.Bool(true);
                case 'f': Expect(s, ref i, "false"); return JsonNode.Bool(false);
                case 'n': Expect(s, ref i, "null"); return JsonNode.Null();
                default:
                    if (c == '-' || (c >= '0' && c <= '9')) return JsonNode.Number(ReadNumber(s, ref i));
                    throw Fail(s, i, "unexpected '" + c + "'");
            }
        }

        static JsonNode ReadObject(string s, ref int i, int depth)
        {
            var o = JsonNode.NewObject();
            i++; SkipWs(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return o; }
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != '"') throw Fail(s, i, "expected a key");
                string k = ReadString(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') throw Fail(s, i, "expected ':'");
                i++; SkipWs(s, ref i);
                o.Set(k, ReadValue(s, ref i, depth + 1));
                SkipWs(s, ref i);
                if (i >= s.Length) throw Fail(s, i, "unexpected end in an object");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return o; }
                throw Fail(s, i, "expected ',' or '}'");
            }
        }

        static JsonNode ReadArray(string s, ref int i, int depth)
        {
            var a = JsonNode.NewArray();
            i++; SkipWs(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return a; }
            while (true)
            {
                SkipWs(s, ref i);
                a.Add(ReadValue(s, ref i, depth + 1));
                SkipWs(s, ref i);
                if (i >= s.Length) throw Fail(s, i, "unexpected end in an array");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return a; }
                throw Fail(s, i, "expected ',' or ']'");
            }
        }

        static string ReadString(string s, ref int i)
        {
            i++; // opening quote
            StringBuilder sb = null;
            int start = i;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"')
                {
                    string r = sb == null ? s.Substring(start, i - start) : sb.Append(s, start, i - start).ToString();
                    i++;
                    return r;
                }
                if (c == '\\')
                {
                    if (sb == null) sb = new StringBuilder();
                    sb.Append(s, start, i - start);
                    i++;
                    if (i >= s.Length) break;
                    char e = s[i++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 > s.Length) throw Fail(s, i, "short \\u escape");
                            int code;
                            if (!int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code)) throw Fail(s, i, "bad \\u escape");
                            sb.Append((char)code); i += 4; break;
                        default: throw Fail(s, i - 1, "bad escape");
                    }
                    start = i;
                    continue;
                }
                if (c < ' ') throw Fail(s, i, "control character in a string");
                i++;
            }
            throw Fail(s, i, "unterminated string");
        }

        static double ReadNumber(string s, ref int i)
        {
            int start = i;
            if (s[i] == '-') i++;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            if (i < s.Length && s[i] == '.') { i++; while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++; }
            if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
            {
                i++;
                if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
                while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            }
            double v;
            if (!double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) throw Fail(s, start, "bad number");
            return v;
        }

        static void Expect(string s, ref int i, string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) throw Fail(s, i, "expected " + word);
            i += word.Length;
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\n' || c == '\r') i++;
                else if (c == '﻿' && i == 0) i++;
                else break;
            }
        }

        static FormatException Fail(string s, int i, string what)
        {
            int line = 1, col = 1;
            for (int k = 0; k < i && k < s.Length; k++) { if (s[k] == '\n') { line++; col = 1; } else col++; }
            return new FormatException("JSON: " + what + " at line " + line + ", column " + col);
        }

        // ---- writing (for logs and round trips) ----
        public static void Write(JsonNode n, StringBuilder sb)
        {
            switch (n.Kind)
            {
                case JsonKind.None:
                case JsonKind.Null: sb.Append("null"); break;
                case JsonKind.Bool: sb.Append(n.AsBool ? "true" : "false"); break;
                case JsonKind.Number:
                    double d = n.AsDouble;
                    if (double.IsNaN(d) || double.IsInfinity(d)) sb.Append("null");
                    else sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case JsonKind.String: WriteString(n.AsString, sb); break;
                case JsonKind.Array:
                    sb.Append('[');
                    for (int i = 0; i < n.Count; i++) { if (i > 0) sb.Append(','); Write(n[i], sb); }
                    sb.Append(']');
                    break;
                case JsonKind.Object:
                    sb.Append('{');
                    bool first = true;
                    foreach (var k in n.Keys) { if (!first) sb.Append(','); first = false; WriteString(k, sb); sb.Append(':'); Write(n[k], sb); }
                    sb.Append('}');
                    break;
            }
        }

        static void WriteString(string s, StringBuilder sb)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
