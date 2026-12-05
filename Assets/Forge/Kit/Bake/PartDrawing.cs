// Forge.Kit.Bake: reading a kit part's flat drawing into a PartDrawing (port of PartSolid.read / paths / join in packages/parts/part-solid.js).
//
// A part is line work: an outline (or a few), and lines inside it. read() sorts it into
//   outer  closed shapes not inside another (the solid is their union)
//   inner  closed shapes inside an outer one (raised or sunk as a second layer, or cut through as holes)
//   lines  open strokes (creases)
// Loose strokes whose ends nearly meet are first joined into closed outlines when the drawing has no big closed shape.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Forge.Kit.Bake
{
    public struct P2
    {
        public double x, y;
        public P2(double x, double y) { this.x = x; this.y = y; }
    }

    public sealed class Poly
    {
        public List<P2> pts;
        public bool closed;
        public Poly(List<P2> pts, bool closed) { this.pts = pts; this.closed = closed; }
    }

    public struct Box
    {
        public double x, y, w, h;
        public Box(double x, double y, double w, double h) { this.x = x; this.y = y; this.w = w; this.h = h; }
    }

    public sealed class PartDrawing
    {
        public List<Poly> outer = new List<Poly>();
        public List<Poly> inner = new List<Poly>();
        public List<Poly> lines = new List<Poly>();
        public Box box;
        /// <summary>How many joins were made between loose strokes.</summary>
        public int joined;
        /// <summary>How many open strokes remain (they become creases).</summary>
        public int loose;

        // caches, as the JS keeps part._grid and part._edges
        internal PartGrid grid;
        internal double[] edges;
    }

    public sealed class ReadOptions
    {
        /// <summary>Join loose strokes into outlines (default true). The tank turns it off for drawings of more than 240 strokes.</summary>
        public bool join = true;
        /// <summary>How near two ends must be to be joined, as a share of the drawing's size (default 0.04).</summary>
        public double joinTol = 0.04;
    }

    public static class KitPartReader
    {
        static readonly Regex Tok = new Regex(@"[MLHVCQZmlhvcqz]|-?[0-9]*\.?[0-9]+(?:e[-+]?[0-9]+)?", RegexOptions.CultureInvariant);
        static readonly Regex PathD = new Regex("<path[^>]*\\sd=\"([^\"]+)\"", RegexOptions.CultureInvariant);
        static readonly Regex Letter = new Regex("^[A-Za-z]$", RegexOptions.CultureInvariant);

        /// <summary>Every subpath of SVG path data as a polyline (M L H V C Q Z, absolute and relative; curves sampled 10 / 8 steps).</summary>
        public static List<Poly> Paths(string d)
        {
            var tok = new List<string>();
            foreach (Match m in Tok.Matches(d)) tok.Add(m.Value);
            var output = new List<Poly>();
            int i = 0; string cmd = ""; double x = 0, y = 0, sx = 0, sy = 0; Poly cur = null;
            Func<double> num = () => i < tok.Count ? double.Parse(tok[i++], NumberStyles.Float, CultureInfo.InvariantCulture) : (i++ >= 0 ? double.NaN : 0);
            Func<bool> isNum = () => i < tok.Count && !Letter.IsMatch(tok[i]);
            Action<double, double> open = (px, py) => { cur = new Poly(new List<P2> { new P2(px, py) }, false); output.Add(cur); sx = px; sy = py; };
            Action<double, double> to = (px, py) => { if (cur == null) open(x, y); cur.pts.Add(new P2(px, py)); };
            while (i < tok.Count)
            {
                if (!isNum()) cmd = tok[i++];
                bool rel = cmd == cmd.ToLowerInvariant() && cmd != "z" && cmd != "Z";
                double ox = rel ? x : 0, oy = rel ? y : 0;
                switch (cmd.ToUpperInvariant())
                {
                    case "M": x = ox + num(); y = oy + num(); open(x, y); cmd = rel ? "l" : "L"; break;
                    case "L": x = ox + num(); y = oy + num(); to(x, y); break;
                    case "H": x = ox + num(); to(x, y); break;
                    case "V": y = oy + num(); to(x, y); break;
                    case "C":
                        {
                            double x1 = ox + num(), y1 = oy + num(), x2 = ox + num(), y2 = oy + num(), x3 = ox + num(), y3 = oy + num();
                            for (int k = 1; k <= 10; k++)
                            {
                                double t = k / 10.0, u = 1 - t;
                                to(u * u * u * x + 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t * x3, u * u * u * y + 3 * u * u * t * y1 + 3 * u * t * t * y2 + t * t * t * y3);
                            }
                            x = x3; y = y3; break;
                        }
                    case "Q":
                        {
                            double x1 = ox + num(), y1 = oy + num(), x2 = ox + num(), y2 = oy + num();
                            for (int k = 1; k <= 8; k++)
                            {
                                double t = k / 8.0, u = 1 - t;
                                to(u * u * x + 2 * u * t * x1 + t * t * x2, u * u * y + 2 * u * t * y1 + t * t * y2);
                            }
                            x = x2; y = y2; break;
                        }
                    case "Z": if (cur != null) cur.closed = true; x = sx; y = sy; cur = null; break;
                    default: i++; break;
                }
            }
            foreach (var p in output)
            {
                var a = p.pts[0]; var b = p.pts[p.pts.Count - 1];
                if (p.pts.Count > 2 && JsMath.Hypot(a.x - b.x, a.y - b.y) < 1e-6) { p.pts.RemoveAt(p.pts.Count - 1); p.closed = true; }
            }
            output.RemoveAll(p => p.pts.Count <= 1);
            return output;
        }

        public static double Area(List<P2> pts)
        {
            double a = 0; int n = pts.Count;
            for (int i = 0; i < n; i++) { var p = pts[i]; var q = pts[(i + 1) % n]; a += p.x * q.y - q.x * p.y; }
            return a / 2;
        }

        /// <summary>Even-odd point in polygon, exactly as the JS (the half-open crossing test).</summary>
        public static bool Inside(List<P2> pts, double x, double y)
        {
            bool c = false; int n = pts.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                var a = pts[i]; var b = pts[j];
                if ((a.y > y) != (b.y > y) && x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x) c = !c;
            }
            return c;
        }

        public static Box BoxOf(IEnumerable<Poly> polys)
        {
            double x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9;
            foreach (var p in polys) foreach (var q in p.pts) { x0 = Math.Min(x0, q.x); x1 = Math.Max(x1, q.x); y0 = Math.Min(y0, q.y); y1 = Math.Max(y1, q.y); }
            return new Box(x0, y0, x1 - x0, y1 - y0);
        }

        /// <summary>Loose strokes whose ends nearly meet, joined end to end; a chain whose own two ends meet is closed.</summary>
        public static List<Poly> Join(List<Poly> polys, double tol, out int joined)
        {
            var open = new List<Poly>(); var done = new List<Poly>();
            foreach (var p in polys) if (!p.closed) open.Add(new Poly(new List<P2>(p.pts), false));
            foreach (var p in polys) if (p.closed) done.Add(p);
            joined = 0;
            while (true)
            {
                bool found = false; int bi = 0, bj = 0, bei = 0, bej = 0; double bd = tol;
                for (int i = 0; i < open.Count; i++)
                    for (int j = i; j < open.Count; j++)
                        for (int ei = 0; ei <= 1; ei++)
                            for (int ej = 0; ej <= 1; ej++)
                            {
                                if (i == j && ei >= ej) continue;
                                var A = open[i].pts; var B = open[j].pts;
                                var a = A[ei == 1 ? A.Count - 1 : 0]; var b = B[ej == 1 ? B.Count - 1 : 0];
                                double d = JsMath.Hypot(a.x - b.x, a.y - b.y);
                                if (d < bd) { bd = d; found = true; bi = i; bj = j; bei = ei; bej = ej; }
                            }
                if (!found) break;
                joined++;
                if (bi == bj) { open[bi].closed = true; done.Add(open[bi]); open.RemoveAt(bi); continue; }
                var Ap = new List<P2>(open[bi].pts); if (bei == 0) Ap.Reverse();
                var Bp = new List<P2>(open[bj].pts); if (bej == 1) Bp.Reverse();
                Ap.AddRange(Bp);
                open[bi] = new Poly(Ap, false); open.RemoveAt(bj);
            }
            done.AddRange(open);
            return done;
        }

        /// <summary>An SVG string: every &lt;path d="..."&gt; is read.</summary>
        public static PartDrawing ReadSvg(string svg, ReadOptions opts = null)
        {
            var ds = new List<string>();
            foreach (Match m in PathD.Matches(svg)) ds.Add(m.Groups[1].Value);
            return ReadPathData(ds, opts);
        }

        /// <summary>A list of SVG path data strings.</summary>
        public static PartDrawing ReadPathData(IList<string> ds, ReadOptions opts = null)
        {
            var all = new List<Poly>();
            foreach (var d in ds) all.AddRange(Paths(d));
            return Classify(all, opts);
        }

        /// <summary>Flat polylines [x0, y0, x1, y1, ...] (PartLib.lines, LimbArt): closed when they end where they start.</summary>
        public static PartDrawing ReadPolylines(IList<double[]> src, ReadOptions opts = null)
        {
            var all = new List<Poly>();
            foreach (var pl in src)
            {
                var pts = new List<P2>();
                for (int i = 0; i + 1 < pl.Length; i += 2) pts.Add(new P2(pl[i], pl[i + 1]));
                if (pts.Count < 2) continue;
                var a = pts[0]; var b = pts[pts.Count - 1];
                bool closed = pts.Count > 2 && JsMath.Hypot(a.x - b.x, a.y - b.y) < 1e-6;
                if (closed) pts.RemoveAt(pts.Count - 1);
                all.Add(new Poly(pts, closed));
            }
            return Classify(all, opts);
        }

        static PartDrawing Classify(List<Poly> all, ReadOptions opts)
        {
            if (opts == null) opts = new ReadOptions();
            var b0 = BoxOf(all);
            double size = Math.Max(Math.Max(b0.w, b0.h), 1e-6);
            int joined = 0;
            if (opts.join && all.Exists(p => !p.closed))
            {
                double bigA = 0;
                foreach (var p in all) if (p.closed) bigA = Math.Max(bigA, Math.Abs(Area(p.pts)));
                if (bigA < 0.05 * b0.w * b0.h)
                {
                    double jt = opts.joinTol; if (jt == 0 || double.IsNaN(jt)) jt = 0.04;
                    all = Join(all, size * jt, out joined);
                }
            }
            var closedL = new List<Poly>(); var loose = new List<Poly>();
            foreach (var p in all) if (p.closed && Math.Abs(Area(p.pts)) > 1e-6 * size * size) closedL.Add(p);
            foreach (var p in all) if (!p.closed) loose.Add(p);
            int nc = closedL.Count;
            var AR = new double[nc]; var BX = new double[nc][];
            for (int i = 0; i < nc; i++)
            {
                AR[i] = Math.Abs(Area(closedL[i].pts));
                double x0 = 1e18, x1 = -1e18, y0 = 1e18, y1 = -1e18;
                foreach (var q in closedL[i].pts) { if (q.x < x0) x0 = q.x; if (q.x > x1) x1 = q.x; if (q.y < y0) y0 = q.y; if (q.y > y1) y1 = q.y; }
                BX[i] = new[] { x0, y0, x1, y1 };
            }
            Func<int, int, bool> within = (pi, qi) =>
            {
                var a = BX[pi]; var b = BX[qi];
                double cx = (a[0] + a[2]) / 2, cy = (a[1] + a[3]) / 2;
                if (cx < b[0] || cx > b[2] || cy < b[1] || cy > b[3]) return false;
                var p = closedL[pi].pts; var q = closedL[qi].pts;
                int st = Math.Max(1, (int)Math.Floor(p.Count / 24.0)), n = 0, k = 0;
                for (int i = 0; i < p.Count; i += st) { n++; if (Inside(q, p[i].x, p[i].y)) k++; }
                return k >= 0.9 * n;
            };
            var part = new PartDrawing();
            for (int i = 0; i < nc; i++)
            {
                int depth = 0;
                for (int j = 0; j < nc; j++) if (j != i && AR[j] > AR[i] && within(i, j)) depth++;
                if (depth == 0) part.outer.Add(closedL[i]); else part.inner.Add(closedL[i]);
            }
            part.lines = loose;
            part.box = BoxOf(part.outer.Count > 0 ? part.outer : all);
            part.joined = joined;
            part.loose = loose.Count;
            return part;
        }
    }
}
