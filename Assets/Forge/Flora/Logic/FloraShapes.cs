// Forge.Flora.Logic: the shapes a recipe draws with, each laid along its own length (a from its root, 0, to its tip, 1; b across).
// Port of flora-grow.js shape(): kit plant parts (window.KitPlantParts, "P704") are turned so their two farthest points lie along a,
// drawn shapes ("D:blade-a") are already so. Lines are kept as 32-bit floats, as the web keeps them in Float32Arrays.
using System;
using System.Collections.Generic;
using Forge.Core;

namespace Forge.Flora
{
    public sealed class FloraShape
    {
        public float[][] lines;
        public bool fit;      // its width is +-1 and is made the stem's thickness
        public bool drawn;
        public int segs;
        public double slim;
    }

    public sealed class FloraShapes
    {
        sealed class KitPart { public string side; public double w, h; public double[][] lines; }
        sealed class Drawn { public bool fit; public double[][] lines; }

        readonly Dictionary<string, KitPart> _kit = new Dictionary<string, KitPart>(StringComparer.Ordinal);
        readonly Dictionary<string, Drawn> _drawn = new Dictionary<string, Drawn>(StringComparer.Ordinal);
        readonly Dictionary<string, FloraShape> _shaped = new Dictionary<string, FloraShape>(StringComparer.Ordinal);
        readonly List<string> _drawnIds = new List<string>(), _kitIds = new List<string>();

        public IList<string> DrawnIds { get { return _drawnIds; } }
        public IList<string> KitIds { get { return _kitIds; } }
        public bool HasDrawn(string id) { return id != null && _drawn.ContainsKey(id); }
        public bool Has(string id) { return id != null && (_drawn.ContainsKey(id) || _kit.ContainsKey(id)); }

        static double[][] Lines(JsonNode n)
        {
            var r = new double[n.Count][];
            for (int i = 0; i < r.Length; i++) { var l = n[i]; r[i] = new double[l.Count]; for (int j = 0; j < r[i].Length; j++) r[i][j] = l[j].AsDouble; }
            return r;
        }

        /// <summary>flora.json's "drawn" and "plantParts".</summary>
        public void Load(JsonNode drawn, JsonNode plantParts)
        {
            foreach (var d in drawn.Items) { string id = d["id"].AsString; if (!_drawn.ContainsKey(id)) _drawnIds.Add(id); _drawn[id] = new Drawn { fit = d["fit"].AsBool, lines = Lines(d["lines"]) }; _shaped.Remove(id); }
            foreach (var p in plantParts.Items) { string id = p["id"].AsString; if (!_kit.ContainsKey(id)) _kitIds.Add(id); _kit[id] = new KitPart { side = p["side"].AsString, w = p["w"].AsDouble, h = p["h"].AsDouble, lines = Lines(p["lines"]) }; _shaped.Remove(id); }
        }

        /// <summary>FloraGrow.part(id, lines): a part drawn by hand, in the shape's own space (0 at the foot, 1 at the tip, across from -0.5 to 0.5);
        /// a closed line fills. null takes it away.</summary>
        public string Part(string id, double[][] lines)
        {
            if (lines != null) { if (!_drawn.ContainsKey(id)) _drawnIds.Add(id); _drawn[id] = new Drawn { lines = lines }; }
            else { _drawn.Remove(id); _drawnIds.Remove(id); }
            _shaped.Remove(id);
            return id;
        }

        public FloraShape Shape(string id)
        {
            FloraShape S;
            if (_shaped.TryGetValue(id, out S)) return S;
            Drawn D;
            if (_drawn.TryGetValue(id, out D))
            {
                var dl = new float[D.lines.Length][]; int ds = 0;
                for (int i = 0; i < dl.Length; i++) { dl[i] = new float[D.lines[i].Length]; for (int j = 0; j < dl[i].Length; j++) dl[i][j] = (float)D.lines[i][j]; ds += dl[i].Length / 2 - 1; }
                return _shaped[id] = new FloraShape { lines = dl, fit = D.fit, drawn = true, segs = ds };
            }
            KitPart P;
            if (id == null || !_kit.TryGetValue(id, out P)) throw new ArgumentException("FloraGrow: no kit part " + id);
            double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9; var pts = new List<double>();
            foreach (var a in P.lines) for (int j = 0; j + 1 < a.Length; j += 2) { pts.Add(a[j]); pts.Add(a[j + 1]); x0 = Math.Min(x0, a[j]); x1 = Math.Max(x1, a[j]); y0 = Math.Min(y0, a[j + 1]); y1 = Math.Max(y1, a[j + 1]); }
            double rx, ry, tx, ty;
            if (P.side == "center") { rx = 0; ry = y1; tx = 0; ty = y0; }       // a centre part grows up from the middle of its foot
            else
            {                                                                   // a side part: its two farthest points; the root is the one nearer the centre line
                double best = -1; int a = 0, b = 0; int n = pts.Count / 2, st = Math.Max(1, n / 160);
                for (int i = 0; i < n; i += st) for (int j = i + st; j < n; j += st)
                    { double ex = pts[i * 2] - pts[j * 2], ey = pts[i * 2 + 1] - pts[j * 2 + 1], d = ex * ex + ey * ey; if (d > best) { best = d; a = i; b = j; } }
                if (pts[a * 2] < pts[b * 2]) { int t = a; a = b; b = t; }
                rx = pts[a * 2]; ry = pts[a * 2 + 1]; tx = pts[b * 2]; ty = pts[b * 2 + 1];
            }
            double len = FloraMath.Hypot(tx - rx, ty - ry); if (len == 0 || double.IsNaN(len)) len = 1;
            double dx = (tx - rx) / len, dy = (ty - ry) / len;
            var lines = new float[P.lines.Length][]; int segs = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                var l = P.lines[i]; var o = new float[l.Length];
                for (int j = 0; j + 1 < l.Length; j += 2) { double px = l[j] - rx, py = l[j + 1] - ry; o[j] = (float)((px * dx + py * dy) / len); o[j + 1] = (float)((px * -dy + py * dx) / len); }
                lines[i] = o; segs += l.Length / 2 - 1;
            }
            return _shaped[id] = new FloraShape { lines = lines, segs = segs, slim = (P.side == "center" ? P.w : Math.Min(P.w, P.h)) / len };
        }
    }
}
