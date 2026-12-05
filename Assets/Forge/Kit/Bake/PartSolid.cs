// Forge.Kit.Bake: PartSolid. A kit part's flat drawing made into a solid, by rule (port of PartSolid.build in packages/parts/part-solid.js).
//
//   the outline   is the edge of the solid, kept exactly: its points are the rim's vertices, so the silhouette from the front is the drawing
//   how it rises  plate  a bevel up to a flat top (armour, a carapace)
//                 blade  a straight slope up to a ridge along the middle of the shape (a fin, a claw, a horn)
//                 belly  rounded, as far out as the shape is wide at that place (Teddy / Repoussé inflation: h = sqrt(2u), lap(u) = -1)
//   shapes inside closed shapes drawn inside the outline are a second layer, raised (inner > 0) or sunk (inner < 0); even-odd
//   lines inside  every inner line, and the edge of every inner shape, is a crease pressed into the surface (crease)
//   both faces    the back is the front mirrored, with a wall between them at the rim (edge: how thick the rim is)
//
// Output: positions (y up, centred on the drawing's box; z off the drawing's plane, front +), indices, per-vertex ao (crease shading,
// 1 open .. 0.35 deep in a crease), the drawing's lines lying on the surface, and the numbers the JS returns.
// A vertex's drawing point is (cx + x, cy - y).
//
// The triangulation is an unconstrained Delaunay of (rim points, inner-line points, a hex grid), keeping the triangles whose centroid is
// inside the outline, exactly as the JS. Every step keeps the JS's operation order and float32 storage, so output matches the browser.
using System;
using System.Collections.Generic;

namespace Forge.Kit.Bake
{
    public enum RiseMode { Belly, Blade, Plate }

    [Serializable]
    public sealed class SolidOptions
    {
        public RiseMode mode = RiseMode.Belly;
        /// <summary>How high it rises, as a share of the shape's widest half-width. JS default 1; the tank uses 0.7 (range 0.05..3).</summary>
        public double thick = 1;
        /// <summary>-1..1: inner shapes sunk .. raised. JS default 0.35; the tank uses 0.2.</summary>
        public double inner = 0.35;
        /// <summary>0..1: how deep the inner lines press. JS default 0.5; the tank uses 0.3.</summary>
        public double crease = 0.5;
        /// <summary>The rim's thickness, as a share of the widest half-width. JS default 0.04; the tank uses 0.05 (range 0..0.5).</summary>
        public double edge = 0.04;
        /// <summary>Mesh points along the longer side. JS default 64; the tank uses round(40 * res multiplier), at least 8. 0 means 64.</summary>
        public double res = 64;
        /// <summary>Cells along the longer side of the distance and height fields (48..224, default 224). The solve costs its square.</summary>
        public double grid = 224;
        /// <summary>Holes: 0 off; otherwise the least size (share of the part) of an inner closed shape that is cut through. JS `true` = 0.07.</summary>
        public double holes = 0;
        /// <summary>Also lay the drawing's lines on the surface (SolidResult.lines). Cheap; on by default as in the JS.</summary>
        public bool lines = true;

        public const double HolesDefault = 0.07;

        public SolidOptions Clone() { return (SolidOptions)MemberwiseClone(); }

        /// <summary>The tank's defaults (tools/kit3d/shapes.mjs, ecology-render computeCore): belly, thick 0.7, inner 0.2, crease 0.3, edge 0.05, res 40.</summary>
        public static SolidOptions Tank()
        {
            return new SolidOptions { mode = RiseMode.Belly, thick = 0.7, inner = 0.2, crease = 0.3, edge = 0.05, res = 40 };
        }

        public static RiseMode ParseMode(string s)
        {
            switch ((s ?? "belly").ToLowerInvariant()) { case "plate": return RiseMode.Plate; case "blade": return RiseMode.Blade; default: return RiseMode.Belly; }
        }
    }

    public sealed class SolidResult
    {
        /// <summary>x, y, z per vertex: n front vertices then n back vertices.</summary>
        public float[] positions;
        public int[] indices;
        /// <summary>Segment pairs (x, y, z, x, y, z) of the drawing lying on both faces.</summary>
        public float[] lines;
        /// <summary>Per vertex: 1 open .. 0.35 deep in a crease or hollow.</summary>
        public float[] ao;
        /// <summary>Per front vertex (length n): it is on the outline.</summary>
        public bool[] rim;
        /// <summary>The front-face triangles the holes took out (for a pane behind them).</summary>
        public int[] cutIndices;
        public double cx, cy, edge, size, height;
        public int tris, verts, holes;
        public Box box;
        public bool empty;
        /// <summary>Front vertex count; vertex i and n + i are the same drawing point on the front and back.</summary>
        public int frontCount;
    }

    public static class PartSolid
    {
        static long Key(double a, double b) { return ((long)(int)a << 32) ^ (uint)(int)b; }

        // a polyline with no step longer than s, its own corners kept
        static List<P2> Dense(Poly p, double s)
        {
            var o = new List<P2>(); int n = p.pts.Count, m = p.closed ? n : n - 1;
            for (int i = 0; i < m; i++)
            {
                var a = p.pts[i]; var b = p.pts[(i + 1) % n];
                int k = (int)Math.Max(1, Math.Ceiling(JsMath.Hypot(b.x - a.x, b.y - a.y) / s));
                for (int j = 0; j < k; j++) o.Add(new P2(a.x + (b.x - a.x) * j / k, a.y + (b.y - a.y) * j / k));
            }
            if (!p.closed) o.Add(p.pts[n - 1]);
            return o;
        }

        public static SolidResult Build(PartDrawing part, SolidOptions o = null)
        {
            if (o == null) o = new SolidOptions();
            var mode = o.mode; double thick = o.thick, innerK = o.inner, crease = o.crease, res = o.res == 0 || double.IsNaN(o.res) ? 64 : o.res;
            if (part.outer.Count == 0)
                return new SolidResult { positions = new float[0], indices = new int[0], lines = new float[0], ao = new float[0], rim = new bool[0], cutIndices = new int[0], empty = true };

            int GN = (int)Math.Max(48, Math.Min(224, JsMath.Round(o.grid == 0 || double.IsNaN(o.grid) ? 224 : o.grid)));
            if (part.grid == null || part.grid.N != GN) part.grid = PartGrid.Build(part, GN);
            var G = part.grid;
            var b = part.box;
            double size = Math.Max(b.w, b.h), s = size / res, R = G.dmax == 0 ? 1 : G.dmax, edge = o.edge * R;
            if (mode == RiseMode.Belly && G.p == null) G.p = G.Poisson();
            double T = thick * R, gw = Math.Max(1.3 * G.cs, 0.045 * R), bw = Math.Max(2 * G.cs, 0.16 * R);

            // the true distance to the outline (the grid's is good to half a cell, which shows as terraces on a slope)
            if (part.edges == null)
            {
                var e = new List<double>();
                foreach (var p in part.outer)
                {
                    int n = p.pts.Count;
                    for (int i = 0; i < n; i++)
                    {
                        var a = p.pts[i]; var c = p.pts[(i + 1) % n];
                        double l2 = (c.x - a.x) * (c.x - a.x) + (c.y - a.y) * (c.y - a.y); if (l2 == 0) l2 = 1e-12;
                        e.Add(a.x); e.Add(a.y); e.Add(c.x - a.x); e.Add(c.y - a.y); e.Add(l2);
                    }
                }
                part.edges = e.ToArray();
            }
            var E = part.edges;
            Func<double, double, double> toRim = (x, y) =>
            {
                double m = 1e20;
                for (int i = 0; i < E.Length; i += 5)
                {
                    double px = x - E[i], py = y - E[i + 1], t = Math.Max(0, Math.Min(1, (px * E[i + 2] + py * E[i + 3]) / E[i + 4]));
                    double dx = px - t * E[i + 2], dy = py - t * E[i + 3], q = dx * dx + dy * dy;
                    if (q < m) m = q;
                }
                return Math.Sqrt(m);
            };
            bool hasInner = part.inner.Count > 0;
            Func<double, double, double> height = (x, y) =>
            {
                if (G.Sample(G.d, x, y) <= 0) return 0;
                double d = toRim(x, y);
                double h = mode == RiseMode.Plate ? 0.5 * T * JsMath.Smooth01(d / Math.Max(2 * G.cs, 0.3 * R))
                         : mode == RiseMode.Blade ? 0.62 * T * d / R
                         : thick * G.Sample(G.p, x, y);
                if (innerK != 0 && hasInner)
                {
                    double di = G.Sample(G.di, x, y);
                    if (di > 0) h = Math.Max(0.2 * h, h + innerK * 0.3 * T * JsMath.Smooth01(di / bw) * JsMath.Smooth01(d / bw));
                }
                if (crease != 0)
                {
                    double l = G.Sample(G.l, x, y);
                    h *= 1 - 0.55 * crease * Math.Exp(-(l * l) / (gw * gw));
                }
                return h;
            };

            // points: the outline's own (the rim), the inner lines' own, and a hex grid between
            var pts = new List<P2>(); var rim = new List<bool>(); var cell = new Dictionary<long, int>();
            double ks = s * 0.4;
            Func<double, double, bool, int> add = (x, y, isRim) =>
            {
                long k = Key(JsMath.Round(x / ks), JsMath.Round(y / ks));
                int had; if (cell.TryGetValue(k, out had)) return had;
                int i = pts.Count; pts.Add(new P2(x, y)); rim.Add(isRim); cell[k] = i; return i;
            };
            var loops = new List<List<int>>();
            foreach (var p in part.outer)
            {
                var ids = new List<int>();
                foreach (var q in Dense(p, s)) { int i = add(q.x, q.y, true); if (ids.Count == 0 || ids[ids.Count - 1] != i) ids.Add(i); }
                if (ids.Count > 1 && ids[0] == ids[ids.Count - 1]) ids.RemoveAt(ids.Count - 1);
                loops.Add(ids);
            }
            var innerLines = new List<Poly>(part.inner); innerLines.AddRange(part.lines);
            foreach (var p in innerLines) foreach (var q in Dense(p, s)) if (G.Sample(G.d, q.x, q.y) > 0.35 * s) add(q.x, q.y, false);
            Func<double, double, bool> near = (x, y) =>
            {
                double rx = JsMath.Round(x / ks), ry = JsMath.Round(y / ks);
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (cell.ContainsKey(Key(rx + dx, ry + dy))) return true;
                return false;
            };
            {
                int r = 0;
                for (double y = b.y; y <= b.y + b.h; y += s * 0.866, r++)
                    for (double x = b.x + ((r & 1) != 0 ? s / 2 : 0); x <= b.x + b.w; x += s)
                        if (G.Sample(G.d, x, y) > 0.45 * s && !near(x, y)) add(x, y, false);
            }

            // holes: the closed shapes drawn inside the outline are cut through, if they are big enough to read as an opening
            var cut = new List<Poly>();
            if (o.holes > 0)
                foreach (var p in part.inner)
                {
                    var bb = KitPartReader.BoxOf(new[] { p });
                    if (Math.Min(bb.w, bb.h) > o.holes * size && bb.w * bb.h < 0.7 * b.w * b.h) cut.Add(p);
                }
            int cutTris = 0; var gone = new List<int>();

            var flat = new double[pts.Count * 2];
            for (int i = 0; i < pts.Count; i++) { flat[2 * i] = pts[i].x; flat[2 * i + 1] = pts[i].y; }
            var D = new Delaunator(flat); var tri = D.triangles; var keep = new List<int>();
            for (int i = 0; i < tri.Length; i += 3)
            {
                P2 a = pts[tri[i]], c = pts[tri[i + 1]], e = pts[tri[i + 2]];
                double tcx = (a.x + c.x + e.x) / 3, tcy = (a.y + c.y + e.y) / 3, d = G.Sample(G.d, tcx, tcy);
                bool ok = d > 1.5 * G.cs;
                if (!ok && d > -1.5 * G.cs) foreach (var p in part.outer) if (KitPartReader.Inside(p.pts, tcx, tcy)) { ok = true; break; }
                if (!ok) continue;
                if (cut.Count > 0)
                {
                    bool in_ = false; foreach (var p in cut) if (KitPartReader.Inside(p.pts, tcx, tcy)) in_ = !in_;
                    if (in_) { cutTris++; gone.Add(tri[i]); gone.Add(tri[i + 2]); gone.Add(tri[i + 1]); continue; }
                }
                keep.Add(tri[i]); keep.Add(tri[i + 1]); keep.Add(tri[i + 2]);
            }

            // front and back faces (y up, centred), then the wall round the rim
            int nv = pts.Count; double cx = b.x + b.w / 2, cy = b.y + b.h / 2;
            var pos = new float[nv * 6]; var hs = new float[nv]; double top = 0;
            for (int i = 0; i < nv; i++)
            {
                double h = rim[i] ? 0 : height(pts[i].x, pts[i].y); hs[i] = (float)h; top = Math.Max(top, h);
                double z = edge / 2 + h;
                pos[i * 3] = (float)(pts[i].x - cx); pos[i * 3 + 1] = (float)(-(pts[i].y - cy)); pos[i * 3 + 2] = (float)z;
                pos[(nv + i) * 3] = (float)(pts[i].x - cx); pos[(nv + i) * 3 + 1] = (float)(-(pts[i].y - cy)); pos[(nv + i) * 3 + 2] = (float)(-z);
            }
            // crease shading: how far the height field dips below its neighbours around a point
            var ao = new float[nv * 2]; double ar = Math.Max(1.5 * G.cs, 0.07 * R);
            for (int i = 0; i < nv; i++)
            {
                if (rim[i]) { ao[i] = ao[nv + i] = 1; continue; }
                double x = pts[i].x, y = pts[i].y;
                double lap = (height(x + ar, y) + height(x - ar, y) + height(x, y + ar) + height(x, y - ar)) / 4 - hs[i];
                ao[i] = ao[nv + i] = (float)Math.Max(0.35, Math.Min(1, 1 - 2.2 * Math.Max(0, lap) / Math.Max(1e-9, 0.12 * T + 0.5 * edge)));
            }
            var idx = new List<int>();
            for (int i = 0; i < keep.Count; i += 3)
            {
                idx.Add(keep[i]); idx.Add(keep[i + 2]); idx.Add(keep[i + 1]);          // the drawing's y is flipped, so the winding is too
                idx.Add(nv + keep[i]); idx.Add(nv + keep[i + 1]); idx.Add(nv + keep[i + 2]);
            }
            if (edge > 0)
                for (int li = 0; li < loops.Count; li++)
                {
                    var L = loops[li]; int sgn = KitPartReader.Area(part.outer[li].pts) > 0 ? 1 : -1;
                    for (int k = 0; k < L.Count; k++)
                    {
                        int a = L[k], c = L[(k + 1) % L.Count];
                        if (sgn > 0) { idx.Add(a); idx.Add(c); idx.Add(nv + a); idx.Add(c); idx.Add(nv + c); idx.Add(nv + a); }
                        else { idx.Add(a); idx.Add(nv + a); idx.Add(c); idx.Add(c); idx.Add(nv + a); idx.Add(nv + c); }
                    }
                }
            // the wall round each hole: every edge the cut left open that is not the rim's own
            if (cutTris > 0)
            {
                var seen = new Dictionary<long, int[]>(); var order = new List<long>();
                for (int i = 0; i < keep.Count; i += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int p = keep[i + k], q = keep[i + (k + 1) % 3];
                        long key = p < q ? (long)p * nv + q : (long)q * nv + p;
                        if (seen.ContainsKey(key)) seen[key] = null; else { seen[key] = new[] { p, q }; order.Add(key); }
                    }
                foreach (var key in order)
                {
                    var e = seen[key];
                    if (e == null || (rim[e[0]] && rim[e[1]])) continue;
                    int p = e[0], q = e[1];
                    idx.Add(p); idx.Add(q); idx.Add(nv + q); idx.Add(p); idx.Add(nv + q); idx.Add(nv + p);
                }
            }
            // the drawing, lying on both faces: the outline on the rim, the inner lines on the surface
            var seg = new List<float>();
            if (o.lines)
            {
                double lift = 0.004 * size;
                Action<Poly, bool> lay = (p, onRim) =>
                {
                    var d = Dense(p, s * 0.5); if (p.closed) d.Add(d[0]);
                    for (int i = 0; i + 1 < d.Count; i++)
                    {
                        var a = d[i]; var c = d[i + 1];
                        double ha = onRim ? 0 : height(a.x, a.y), hc = onRim ? 0 : height(c.x, c.y);
                        if (!onRim && (G.Sample(G.d, a.x, a.y) <= 0 || G.Sample(G.d, c.x, c.y) <= 0)) continue;
                        for (int sg = 1; sg >= -1; sg -= 2)
                        {
                            seg.Add((float)(a.x - cx)); seg.Add((float)(-(a.y - cy))); seg.Add((float)(sg * (edge / 2 + ha + lift)));
                            seg.Add((float)(c.x - cx)); seg.Add((float)(-(c.y - cy))); seg.Add((float)(sg * (edge / 2 + hc + lift)));
                        }
                    }
                };
                foreach (var p in part.outer) lay(p, true);
                foreach (var p in innerLines) lay(p, false);
            }
            return new SolidResult
            {
                positions = pos, indices = idx.ToArray(), lines = seg.ToArray(), ao = ao, rim = rim.ToArray(), cutIndices = gone.ToArray(),
                cx = cx, cy = cy, edge = edge / 2, size = size, height = top + edge / 2, tris = idx.Count / 3, verts = nv * 2,
                holes = cutTris > 0 ? cut.Count : 0, box = b, frontCount = nv,
            };
        }

        /// <summary>Read and build in one step from an SVG string.</summary>
        public static SolidResult FromSvg(string svg, SolidOptions o = null, ReadOptions ro = null)
        {
            return Build(KitPartReader.ReadSvg(svg, ro), o);
        }
    }
}
