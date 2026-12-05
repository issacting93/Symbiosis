// Forge.Walkers: turning a drawn limb into bones. A port of packages/parts/limb-art.js as far as a walker needs it:
// sliceSpine, segmentArt, medialSpine, jointAndTip. (flattenD is not needed: the polylines come from WalkerKit. guidedSpine and
// parseForgeSVG, the Bestiary's importer, are not ported.)
//
// Coordinates are 2D sheet units. A polyline is a flat array x0, y0, x1, y1 ... A cut drawing (LimbCut) holds, for each bone, line
// segments as [along, across, along, across] from that bone's start, in the drawing's units; L is the drawing's leg length
// (the spine's length, or 100 for one drawing a bone). A look lays them along whatever bone the IK gives it.
//
// Kept from the web so the numbers match: the order of every sum, V8's Math.hypot (JsMath.Hypot), and its "|| 1" guards.
// Pure C#: no UnityEngine.
using System;
using System.Collections.Generic;
using Forge.Kit.Bake;

namespace Forge.Walkers
{
    public sealed class LimbCut
    {
        /// <summary>artObj.L: the leg's length in the drawing's units.</summary>
        public double L;
        /// <summary>Per bone: segments as along0, across0, along1, across1, ... (four numbers a segment), from the bone's start.</summary>
        public double[][] bones;
        // artObj.src: what it was cut from (SkinLeg bakes its solid from the same)
        public double[][] polys;
        /// <summary>The spine, joint .. tip: x, y per point.</summary>
        public double[] spine;
        /// <summary>One drawing per bone (segmentArt), or null.</summary>
        public double[][][] parts;
        public double[] fracs;

        public int Segments { get { int n = 0; foreach (var b in bones) n += b.Length / 4; return n; } }

        /// <summary>Where each bone starts along the leg, in the drawing's units (the same as SkinLegBake.starts).</summary>
        public double[] Starts()
        {
            var o = new double[fracs.Length]; double acc = 0;
            if (parts != null) { for (int i = 0; i < o.Length; i++) { o[i] = acc * 100; acc += fracs[i]; } }
            else { for (int i = 0; i < o.Length; i++) { o[i] = acc * L; acc += fracs[i]; } }
            return o;
        }

        /// <summary>The drawing as SkinLeg.Bake reads it.</summary>
        public LegSource ToLegSource()
        {
            var s = new LegSource { fracs = fracs, L = L };
            if (parts != null)
            {
                s.parts = new List<List<double[]>>();
                foreach (var p in parts) s.parts.Add(new List<double[]>(p));
            }
            else
            {
                s.polys = new List<double[]>(polys);
                s.spine = new List<P2>();
                for (int i = 0; i + 1 < spine.Length; i += 2) s.spine.Add(new P2(spine[i], spine[i + 1]));
            }
            return s;
        }
    }

    public static class LimbArt
    {
        /// <summary>LimbArt.SLICE: edges kept by measuring on one spine segment, and edges still dropped (a check reads these).</summary>
        public static int Mended, Dropped;

        /// <summary>The joint is the outline point furthest right, the tip the point furthest from it; len the distance between.</summary>
        public static void JointAndTip(double[][] polys, out double jx, out double jy, out double tx, out double ty, out double len)
        {
            bool has = false; jx = 0; jy = 0;
            foreach (var pl in polys) for (int i = 0; i < pl.Length; i += 2) if (!has || pl[i] > jx) { jx = pl[i]; jy = pl[i + 1]; has = true; }
            tx = jx; ty = jy; double bd = -1;
            foreach (var pl in polys) for (int i = 0; i < pl.Length; i += 2) { double d = JsMath.Hypot(pl[i] - jx, pl[i + 1] - jy); if (d > bd) { bd = d; tx = pl[i]; ty = pl[i + 1]; } }
            len = bd;
        }

        /// <summary>A curved spine through the middle of a drawn limb: centroids of the outline's points in slabs along joint -> tip. Returns x, y per point.</summary>
        public static double[] MedialSpine(double[][] polys, double jx, double jy, double tx, double ty, int n = 10)
        {
            double L = JsMath.Hypot(tx - jx, ty - jy); if (L == 0 || double.IsNaN(L)) L = 1;
            double ux = (tx - jx) / L, uy = (ty - jy) / L;
            var sx = new double[n + 1]; var sy = new double[n + 1]; var sc = new int[n + 1];
            double half = L / n / 1.4;
            foreach (var pl in polys) for (int j = 0; j < pl.Length; j += 2)
            {
                double t = (pl[j] - jx) * ux + (pl[j + 1] - jy) * uy;
                for (int i = 1; i < n; i++) if (Math.Abs(t - (L * i) / n) < half) { sx[i] += pl[j]; sy[i] += pl[j + 1]; sc[i]++; }
            }
            var sp = new List<double> { jx, jy };
            for (int i = 1; i < n; i++) if (sc[i] != 0) { sp.Add(sx[i] / sc[i]); sp.Add(sy[i] / sc[i]); }
            sp.Add(tx); sp.Add(ty);
            return sp.ToArray();
        }

        /// <summary>Cut a drawn limb into one slab per bone along a spine (joint -> ... -> tip, x, y per point): each point is projected onto the
        /// spine to get (distance along it, offset from it), then clipped into the bones' spans.</summary>
        public static LimbCut SliceSpine(double[][] polys, double[] spine, double[] fracs)
        {
            int np = spine.Length / 2;
            var cum = new double[np]; cum[0] = 0;
            for (int i = 0; i + 1 < np; i++) cum[i + 1] = cum[i] + JsMath.Hypot(spine[(i + 1) * 2] - spine[i * 2], spine[(i + 1) * 2 + 1] - spine[i * 2 + 1]);
            double Ls = cum[np - 1]; if (Ls == 0 || double.IsNaN(Ls)) Ls = 1;
            int last = np - 2;

            int nb = fracs.Length;
            var cuts = new double[nb + 1]; cuts[0] = 0;
            { double acc = 0; for (int i = 0; i < nb; i++) { cuts[i + 1] = (acc + fracs[i]) * Ls; acc = acc + fracs[i]; } }
            var starts = new double[nb]; Array.Copy(cuts, starts, nb);
            cuts[0] = -1e9; cuts[nb] = 1e9;
            var bones = new List<double>[nb]; for (int i = 0; i < nb; i++) bones[i] = new List<double>();

            double pt = 0, pv = 0; int ps = 0;   // proj()'s result: along, across, which spine segment
            foreach (var pl in polys)
            {
                if (pl.Length < 2) continue;
                // split long edges first, so every piece projects cleanly onto a bent spine
                var o = new List<double> { pl[0], pl[1] };
                for (int i = 0; i + 3 < pl.Length; i += 2)
                {
                    int n = Math.Max(1, (int)Math.Ceiling(JsMath.Hypot(pl[i + 2] - pl[i], pl[i + 3] - pl[i + 1]) / 3));
                    for (int q = 1; q <= n; q++) { o.Add(pl[i] + ((pl[i + 2] - pl[i]) * q) / n); o.Add(pl[i + 1] + ((pl[i + 3] - pl[i + 1]) * q) / n); }
                }
                for (int i = 0; i + 3 < o.Count; i += 2)
                {
                    Proj(spine, cum, last, o[i], o[i + 1], -1, ref pt, ref pv, ref ps);
                    double ta = pt, va = pv; int sa = ps;
                    Proj(spine, cum, last, o[i + 2], o[i + 3], -1, ref pt, ref pv, ref ps);
                    double tb = pt, vb = pv; int sb = ps;
                    // an edge whose ends project onto different spine segments can jump (round the inside of a bend): the far end is
                    // measured on the near end's spine segment instead, which keeps the edge whole
                    double el = JsMath.Hypot(o[i + 2] - o[i], o[i + 3] - o[i + 1]);
                    if (sb != sa && (Math.Abs(tb - ta) > 2.5 * el + 4 || Math.Abs(vb - va) > 2.5 * el + 4))
                    {
                        Proj(spine, cum, last, o[i + 2], o[i + 3], sa, ref pt, ref pv, ref ps);
                        tb = pt; vb = pv; Mended++;
                    }
                    if (Math.Abs(tb - ta) > 2.5 * el + 4 || Math.Abs(vb - va) > 2.5 * el + 4) { Dropped++; continue; }
                    for (int kk = 0; kk < nb; kk++)
                    {
                        double lo = cuts[kk], hi = cuts[kk + 1], u0 = 0, u1 = 1;
                        if (ta != tb)
                        {
                            double p0 = (lo - ta) / (tb - ta), p1 = (hi - ta) / (tb - ta);
                            u0 = Math.Max(0, Math.Min(p0, p1)); u1 = Math.Min(1, Math.Max(p0, p1));
                        }
                        else if (ta < lo || ta >= hi) continue;
                        if (u1 <= u0) continue;
                        double b0 = starts[kk]; var B = bones[kk];
                        B.Add(ta + (tb - ta) * u0 - b0); B.Add(va + (vb - va) * u0); B.Add(ta + (tb - ta) * u1 - b0); B.Add(va + (vb - va) * u1);
                    }
                }
            }
            var cut = new LimbCut { L = Ls, bones = new double[nb][], polys = polys, spine = spine, fracs = fracs };
            for (int i = 0; i < nb; i++) cut.bones[i] = bones[i].ToArray();
            return cut;
        }

        // the nearest point of the spine (or of one segment of it): distance along, offset across, and the segment
        static void Proj(double[] spine, double[] cum, int last, double x, double y, int only, ref double t, ref double v, ref int seg)
        {
            bool has = false; double bd = 0;
            int i0 = only >= 0 ? only : 0, i1 = only >= 0 ? only : last;
            for (int i = i0; i <= i1; i++)
            {
                double a0 = spine[i * 2], a1 = spine[i * 2 + 1], ax = spine[i * 2 + 2] - a0, ay = spine[i * 2 + 3] - a1;
                double l = JsMath.Hypot(ax, ay); if (l == 0 || double.IsNaN(l)) l = 1;
                double u = ((x - a0) * ax + (y - a1) * ay) / (l * l);
                if (i > 0) u = Math.Max(0, u);
                if (i < last) u = Math.Min(1, u);
                double qx = a0 + ax * u, qy = a1 + ay * u, d2 = (x - qx) * (x - qx) + (y - qy) * (y - qy);
                if (!has || d2 < bd) { has = true; bd = d2; t = cum[i] + u * l; v = ((x - a0) * -ay + (y - a1) * ax) / l; seg = i; }
            }
        }

        /// <summary>One drawing per bone (thigh, shin, foot ...): each part is laid along its own long axis, body end first, and scaled whole
        /// to its bone on a 100-unit leg, so a leg bends between parts, never through one. A bone with nothing drawn on it gets no lines.</summary>
        public static LimbCut SegmentArt(double[][][] parts, double[] fracs)
        {
            const double A = 100;
            var bones = new double[parts.Length][];
            for (int bi = 0; bi < parts.Length; bi++)
            {
                var polys = parts[bi];
                var px = new List<double>(); var py = new List<double>();
                foreach (var pl in polys) for (int i = 0; i + 1 < pl.Length; i += 2) { px.Add(pl[i]); py.Add(pl[i + 1]); }
                if (px.Count == 0) { bones[bi] = new double[0]; continue; }
                int st = Math.Max(1, (int)Math.Floor(px.Count / 200.0));
                var sx = new List<double>(); var sy = new List<double>();
                for (int i = 0; i < px.Count; i++) if (i % st == 0) { sx.Add(px[i]); sy.Add(py[i]); }
                double ax = sx[0], ay = sy[0], bx = sx[0], by = sy[0], best = -1;
                for (int i = 0; i < sx.Count; i++) for (int j = i + 1; j < sx.Count; j++)
                {
                    double ex = sx[i] - sx[j], ey = sy[i] - sy[j], d = ex * ex + ey * ey;
                    if (d > best) { best = d; ax = sx[i]; ay = sy[i]; bx = sx[j]; by = sy[j]; }
                }
                if (ax < bx) { double t = ax; ax = bx; bx = t; t = ay; ay = by; by = t; }   // body end first: the end nearer the axis (larger x on a left limb)
                double Li = Math.Sqrt(best); if (Li == 0 || double.IsNaN(Li)) Li = 1;
                double ux = (bx - ax) / Li, uy = (by - ay) / Li, fr = bi < fracs.Length ? fracs[bi] : 0, s = (fr * A) / Li;
                var o = new List<double>();
                foreach (var pl in polys) for (int i = 0; i + 3 < pl.Length; i += 2)
                {
                    double x = pl[i], y = pl[i + 1];
                    o.Add(((x - ax) * ux + (y - ay) * uy) * s); o.Add(((x - ax) * -uy + (y - ay) * ux) * s);
                    x = pl[i + 2]; y = pl[i + 3];
                    o.Add(((x - ax) * ux + (y - ay) * uy) * s); o.Add(((x - ax) * -uy + (y - ay) * ux) * s);
                }
                bones[bi] = o.ToArray();
            }
            return new LimbCut { L = A, bones = bones, parts = parts, fracs = fracs };
        }
    }
}
