// Forge.Kit.Bake: the fields PartSolid samples, on a grid over the drawing (port of grid / edt / poisson / sample in part-solid.js).
//   d    signed distance to the outline (positive inside), drawing units
//   di   signed distance to the inner shapes (even-odd), inside the outline only
//   l    distance to the nearest inner line (strokes and inner shapes' edges)
//   p    the belly's inflation: h = sqrt(2u) where lap(u) = -1 inside, u = 0 on the rim (Teddy / Repoussé)
// Stored as float (the JS keeps them in Float32Array) and computed in double, so values match the browser's bit for bit.
using System;
using System.Collections.Generic;

namespace Forge.Kit.Bake
{
    public sealed class PartGrid
    {
        public int W, H, N;
        public double cs, x0, y0, dmax;
        public byte[] mask;
        public float[] d, di, l, p;

        /// <summary>Exact squared distance to the nearest set cell, in cells (Felzenszwalb and Huttenlocher), in place.</summary>
        public static void Edt(double[] f, int W, int H)
        {
            int n = Math.Max(W, H);
            var v = new int[n]; var z = new double[n + 1]; var g = new double[n];
            const double INF = 1e20;
            Action<int, int, int> pass = (off, step, len) =>
            {
                int k = 0; v[0] = 0; z[0] = -INF; z[1] = INF;
                for (int q = 0; q < len; q++) g[q] = f[off + q * step];
                for (int q = 1; q < len; q++)
                {
                    double s;
                    do
                    {
                        int pp = v[k];
                        s = ((g[q] + (double)q * q) - (g[pp] + (double)pp * pp)) / (2.0 * q - 2.0 * pp);
                    } while (s <= z[k] && --k >= 0);
                    k++; v[k] = q; z[k] = s; z[k + 1] = INF;
                }
                k = 0;
                for (int q = 0; q < len; q++)
                {
                    while (z[k + 1] < q) k++;
                    int pp = v[k];
                    f[off + q * step] = (double)(q - pp) * (q - pp) + g[pp];
                }
            };
            for (int x = 0; x < W; x++) pass(x, W, H);
            for (int y = 0; y < H; y++) pass(y * W, 1, W);
        }

        static byte[] Fill(List<Poly> polys, byte[] into, int W, int H, double x0, double y0, double cs)
        {
            var xs = new List<double>();
            for (int r = 0; r < H; r++)
            {
                double y = y0 + (r + 0.5) * cs; xs.Clear();
                foreach (var p in polys)
                {
                    int n = p.pts.Count;
                    for (int i = 0, j = n - 1; i < n; j = i++)
                    {
                        var a = p.pts[i]; var c = p.pts[j];
                        if ((a.y > y) != (c.y > y)) xs.Add((c.x - a.x) * (y - a.y) / (c.y - a.y) + a.x);
                    }
                }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                {
                    int c0 = (int)Math.Max(0, Math.Ceiling((xs[k] - x0) / cs - 0.5)), c1 = (int)Math.Min(W - 1, Math.Floor((xs[k + 1] - x0) / cs - 0.5));
                    for (int c = c0; c <= c1; c++) into[r * W + c] ^= 1;
                }
            }
            return into;
        }

        float[] Dist(byte[] m)
        {
            int len = W * H;
            var a = new double[len]; var c = new double[len]; var o = new float[len];
            for (int i = 0; i < len; i++) { a[i] = m[i] != 0 ? 1e20 : 0; c[i] = m[i] != 0 ? 0 : 1e20; }
            Edt(a, W, H); Edt(c, W, H);
            for (int i = 0; i < len; i++) o[i] = (float)((m[i] != 0 ? Math.Sqrt(a[i]) - 0.5 : -(Math.Sqrt(c[i]) - 0.5)) * cs);
            return o;
        }

        public static PartGrid Build(PartDrawing part, int N)
        {
            var b = part.box;
            double cs = Math.Max(b.w, b.h) / N;
            const int pad = 3;
            int W = (int)Math.Ceiling(b.w / cs) + 2 * pad, H = (int)Math.Ceiling(b.h / cs) + 2 * pad;
            double x0 = b.x - pad * cs, y0 = b.y - pad * cs;
            var G = new PartGrid { W = W, H = H, cs = cs, x0 = x0, y0 = y0, N = N };
            int len = W * H;
            var mask = new byte[len];
            foreach (var p in part.outer)
            {
                var m = Fill(new List<Poly> { p }, new byte[len], W, H, x0, y0, cs);
                for (int i = 0; i < len; i++) mask[i] |= m[i];
            }
            var imask = Fill(part.inner, new byte[len], W, H, x0, y0, cs);
            for (int i = 0; i < len; i++) imask[i] &= mask[i];
            G.mask = mask; G.d = G.Dist(mask); G.di = G.Dist(imask);

            var L = new double[len];
            for (int i = 0; i < len; i++) L[i] = 1e20;
            bool any = false;
            var il = new List<Poly>(part.inner); il.AddRange(part.lines);
            foreach (var p in il)
            {
                int n = p.pts.Count, m = p.closed ? n : n - 1;
                for (int i = 0; i < m; i++)
                {
                    var a = p.pts[i]; var c = p.pts[(i + 1) % n];
                    double sl = JsMath.Hypot(c.x - a.x, c.y - a.y);
                    int st = (int)Math.Max(1, Math.Ceiling(sl / (cs * 0.5)));
                    for (int k = 0; k <= st; k++)
                    {
                        double gx = Math.Floor((a.x + (c.x - a.x) * k / st - x0) / cs), gy = Math.Floor((a.y + (c.y - a.y) * k / st - y0) / cs);
                        if (gx >= 0 && gy >= 0 && gx < W && gy < H) { L[(int)gy * W + (int)gx] = 0; any = true; }
                    }
                }
            }
            G.l = new float[len];
            if (any) { Edt(L, W, H); for (int i = 0; i < len; i++) G.l[i] = (float)(Math.Sqrt(L[i]) * cs); }
            else for (int i = 0; i < len; i++) G.l[i] = 1e9f;
            double dm = 0; for (int i = 0; i < len; i++) if (G.d[i] > dm) dm = G.d[i];
            G.dmax = dm;
            return G;
        }

        static void Relax(float[] a, byte[] m, int w, int h, double k, int it, double om)
        {
            for (int n = 0; n < it; n++)
                for (int c = 0; c < 2; c++)
                    for (int y = 1; y < h - 1; y++)
                        for (int x = 1 + ((y + c) & 1); x < w - 1; x += 2)
                        {
                            int i = y * w + x;
                            if (m[i] == 0) continue;
                            a[i] = (float)(a[i] + om * (((double)a[i - 1] + a[i + 1] + a[i - w] + a[i + w] + k) / 4 - a[i]));
                        }
        }

        /// <summary>lap(u) = -1 inside, u = 0 outside: red-black over-relaxation, coarse grid first. Returns h = sqrt(2u), drawing units.</summary>
        public float[] Poisson()
        {
            int len = W * H;
            var u = new float[len];
            int w2 = (W + 1) / 2, h2 = (H + 1) / 2;
            var m2 = new byte[w2 * h2]; var u2 = new float[w2 * h2];
            for (int y = 0; y < h2; y++) for (int x = 0; x < w2; x++) m2[y * w2 + x] = mask[Math.Min(H - 1, y * 2) * W + Math.Min(W - 1, x * 2)];
            Relax(u2, m2, w2, h2, 4, 260, 1.9);
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (mask[y * W + x] != 0) u[y * W + x] = u2[Math.Min(h2 - 1, y >> 1) * w2 + Math.Min(w2 - 1, x >> 1)];
            Relax(u, mask, W, H, 1, 120, 1.7);
            var o = new float[len];
            for (int i = 0; i < len; i++) o[i] = (float)(Math.Sqrt(2 * Math.Max(0, (double)u[i])) * cs);
            return o;
        }

        /// <summary>Bilinear sample of a field at a drawing point (clamped to the grid).</summary>
        public double Sample(float[] f, double x, double y)
        {
            double gx = (x - x0) / cs - 0.5, gy = (y - y0) / cs - 0.5;
            int ix = (int)Math.Max(0, Math.Min(W - 2, Math.Floor(gx))), iy = (int)Math.Max(0, Math.Min(H - 2, Math.Floor(gy)));
            double tx = Math.Max(0, Math.Min(1, gx - ix)), ty = Math.Max(0, Math.Min(1, gy - iy));
            int i = iy * W + ix;
            return ((double)f[i] * (1 - tx) + (double)f[i + 1] * tx) * (1 - ty) + ((double)f[i + W] * (1 - tx) + (double)f[i + W + 1] * tx) * ty;
        }
    }
}
