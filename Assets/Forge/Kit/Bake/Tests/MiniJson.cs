// A small JSON reader for the golden fixtures (objects -> Dictionary<string, object>, arrays -> List<object>, numbers -> double).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Forge.Kit.Bake.Tests
{
    public static class MiniJson
    {
        public static object Parse(string s) { int i = 0; var v = Value(s, ref i); return v; }

        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            char c = s[i];
            if (c == '{')
            {
                var d = new Dictionary<string, object>(); i++; Ws(s, ref i);
                if (s[i] == '}') { i++; return d; }
                while (true)
                {
                    Ws(s, ref i); var k = Str(s, ref i); Ws(s, ref i); i++; // ':'
                    d[k] = Value(s, ref i); Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    i++; return d;
                }
            }
            if (c == '[')
            {
                var l = new List<object>(); i++; Ws(s, ref i);
                if (s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value(s, ref i)); Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    i++; return l;
                }
            }
            if (c == '"') return Str(s, ref i);
            if (s.Substring(i).StartsWith("true")) { i += 4; return true; }
            if (s.Substring(i).StartsWith("false")) { i += 5; return false; }
            if (s.Substring(i).StartsWith("null")) { i += 4; return null; }
            int st = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            return double.Parse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static string Str(string s, ref int i)
        {
            var sb = new StringBuilder(); i++;
            while (s[i] != '"')
            {
                if (s[i] == '\\')
                {
                    i++; char e = s[i];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u': sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; break;
                        default: sb.Append(e); break;
                    }
                    i++;
                }
                else sb.Append(s[i++]);
            }
            i++;
            return sb.ToString();
        }

        // helpers
        public static Dictionary<string, object> Obj(object o, string k) { return (Dictionary<string, object>)((Dictionary<string, object>)o)[k]; }
        public static double Num(object o, string k) { return Convert.ToDouble(((Dictionary<string, object>)o)[k], CultureInfo.InvariantCulture); }
        public static double NumOr(object o, string k, double dflt) { var d = (Dictionary<string, object>)o; object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : dflt; }
        public static bool Has(object o, string k) { return ((Dictionary<string, object>)o).ContainsKey(k); }
        public static string Text(object o, string k) { return (string)((Dictionary<string, object>)o)[k]; }
        public static List<object> Arr(object o, string k) { return (List<object>)((Dictionary<string, object>)o)[k]; }
        public static double[] Nums(object list)
        {
            var l = (List<object>)list; var a = new double[l.Count];
            for (int i = 0; i < l.Count; i++) a[i] = Convert.ToDouble(l[i], CultureInfo.InvariantCulture);
            return a;
        }
    }
}
