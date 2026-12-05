// A small JSON reader for the golden fixtures (no UnityEngine, no packages: the same file compiles in a console
// harness). Numbers are kept as their text and parsed on demand, so an exact value can be read as an integer
// (uint seeds, u32 draws) without passing through a double.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Forge.Core.Tests
{
    public sealed class J
    {
        public enum T { Null, Bool, Num, Str, Arr, Obj }
        public T Type;
        public bool B;
        public string S;              // string value, or a number's text
        public List<J> A;
        public Dictionary<string, J> O;

        public J this[string k] => O[k];
        public J this[int i] => A[i];
        public int Count => A != null ? A.Count : O != null ? O.Count : 0;
        public bool Has(string k) => O != null && O.ContainsKey(k);

        public double D => double.Parse(S, NumberStyles.Float, CultureInfo.InvariantCulture);
        public int I => int.Parse(S, NumberStyles.Integer, CultureInfo.InvariantCulture);
        public uint U => uint.Parse(S, NumberStyles.Integer, CultureInfo.InvariantCulture);
        public long L => long.Parse(S, NumberStyles.Integer, CultureInfo.InvariantCulture);
        public string Str => S;
        public bool Bool => B;
        /// <summary>A double given as its IEEE-754 bits in 16 hex digits.</summary>
        public double Bits => BitConverter.Int64BitsToDouble(long.Parse(S, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

        // ---- where the fixtures are ----

        /// <summary>FORGE_FIXTURES if set, else Assets/Forge/Tests/EditMode/Fixtures under the working directory (the Unity project root).</summary>
        public static string FixturePath(string name)
        {
            string dir = Environment.GetEnvironmentVariable("FORGE_FIXTURES");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine("Assets", "Forge", "Tests", "EditMode", "Fixtures");
            return Path.Combine(dir, name);
        }

        static readonly Dictionary<string, J> cache = new Dictionary<string, J>();
        public static J Load(string name)
        {
            lock (cache)
            {
                if (!cache.TryGetValue(name, out var j)) cache[name] = j = Parse(File.ReadAllText(FixturePath(name), Encoding.UTF8));
                return j;
            }
        }

        // ---- the parser ----

        public static J Parse(string s) { int i = 0; var v = Value(s, ref i); Ws(s, ref i); if (i != s.Length) throw new FormatException("trailing text at " + i); return v; }

        static void Ws(string s, ref int i) { while (i < s.Length && (s[i] == ' ' || s[i] == '\n' || s[i] == '\r' || s[i] == '\t')) i++; }

        static J Value(string s, ref int i)
        {
            Ws(s, ref i);
            char c = s[i];
            if (c == '{')
            {
                var o = new Dictionary<string, J>(); i++; Ws(s, ref i);
                if (s[i] == '}') { i++; return new J { Type = T.Obj, O = o }; }
                for (;;)
                {
                    Ws(s, ref i); string k = ReadStr(s, ref i); Ws(s, ref i); Expect(s, ref i, ':');
                    o[k] = Value(s, ref i); Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    Expect(s, ref i, '}'); return new J { Type = T.Obj, O = o };
                }
            }
            if (c == '[')
            {
                var a = new List<J>(); i++; Ws(s, ref i);
                if (s[i] == ']') { i++; return new J { Type = T.Arr, A = a }; }
                for (;;)
                {
                    a.Add(Value(s, ref i)); Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    Expect(s, ref i, ']'); return new J { Type = T.Arr, A = a };
                }
            }
            if (c == '"') return new J { Type = T.Str, S = ReadStr(s, ref i) };
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return new J { Type = T.Bool, B = true }; }
            if (s.Length - i >= 5 && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return new J { Type = T.Bool, B = false }; }
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return new J { Type = T.Null }; }
            int st = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i == st) throw new FormatException("unexpected '" + c + "' at " + i);
            return new J { Type = T.Num, S = s.Substring(st, i - st) };
        }

        static void Expect(string s, ref int i, char c) { if (s[i] != c) throw new FormatException("expected '" + c + "' at " + i); i++; }

        static string ReadStr(string s, ref int i)
        {
            Expect(s, ref i, '"');
            var sb = new StringBuilder();
            for (;;)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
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
                    case 'u': sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); i += 4; break;   // UTF-16 code units, surrogates kept as they come
                    default: throw new FormatException("bad escape at " + i);
                }
            }
        }
    }
}
