// Forge.Kit.Bake: Delaunator 5 (https://github.com/mapbox/delaunator, ISC licence, Vladimir Agafonkin) ported line for line,
// with the adaptive-precision orient2d of robust-predicates (https://github.com/mourner/robust-predicates, Unlicense,
// after Jonathan Shewchuk's public-domain predicates). PartSolid uses an unconstrained Delaunay triangulation and keeps the
// triangles whose centroids lie inside the outline (the outline's own points are vertices), so no constrained variant is needed.
// The port keeps every operation in the same order as the JS, so the same points give the same triangles in the same order.
using System;

namespace Forge.Kit.Bake
{
    public static class RobustPredicates
    {
        const double Epsilon = 1.1102230246251565e-16;
        const double Splitter = 134217729;
        static readonly double ResultErrBound = (3 + 8 * Epsilon) * Epsilon;
        static readonly double CcwErrBoundA = (3 + 16 * Epsilon) * Epsilon;
        static readonly double CcwErrBoundB = (2 + 12 * Epsilon) * Epsilon;
        static readonly double CcwErrBoundC = (9 + 64 * Epsilon) * Epsilon * Epsilon;

        // one spare slot each: the JS reads one past the end of an expansion (as undefined) and never uses it
        [ThreadStatic] static double[] _B, _C1, _C2, _D, _u;

        static double Estimate(int elen, double[] e) { double Q = e[0]; for (int i = 1; i < elen; i++) Q += e[i]; return Q; }

        // fast_expansion_sum_zeroelim
        static int Sum(int elen, double[] e, int flen, double[] f, double[] h)
        {
            double Q, Qnew, hh, bvirt;
            double enow = e[0], fnow = f[0];
            int eindex = 0, findex = 0;
            if ((fnow > enow) == (fnow > -enow)) { Q = enow; enow = e[++eindex]; }
            else { Q = fnow; fnow = f[++findex]; }
            int hindex = 0;
            if (eindex < elen && findex < flen)
            {
                if ((fnow > enow) == (fnow > -enow)) { Qnew = enow + Q; hh = Q - (Qnew - enow); enow = e[++eindex]; }
                else { Qnew = fnow + Q; hh = Q - (Qnew - fnow); fnow = f[++findex]; }
                Q = Qnew;
                if (hh != 0) h[hindex++] = hh;
                while (eindex < elen && findex < flen)
                {
                    if ((fnow > enow) == (fnow > -enow)) { Qnew = Q + enow; bvirt = Qnew - Q; hh = Q - (Qnew - bvirt) + (enow - bvirt); enow = e[++eindex]; }
                    else { Qnew = Q + fnow; bvirt = Qnew - Q; hh = Q - (Qnew - bvirt) + (fnow - bvirt); fnow = f[++findex]; }
                    Q = Qnew;
                    if (hh != 0) h[hindex++] = hh;
                }
            }
            while (eindex < elen) { Qnew = Q + enow; bvirt = Qnew - Q; hh = Q - (Qnew - bvirt) + (enow - bvirt); enow = e[++eindex]; Q = Qnew; if (hh != 0) h[hindex++] = hh; }
            while (findex < flen) { Qnew = Q + fnow; bvirt = Qnew - Q; hh = Q - (Qnew - bvirt) + (fnow - bvirt); fnow = f[++findex]; Q = Qnew; if (hh != 0) h[hindex++] = hh; }
            if (Q != 0 || hindex == 0) h[hindex++] = Q;
            return hindex;
        }

        // the exact product a*b as (s1, s0) and the two-diff of two such products, written out as the JS does
        static void TwoTwoDiff(double a, double b, double c2, double d, double[] o)
        {
            double s1, s0, t1, t0, c, ahi, alo, bhi, blo, _i, _j, _0, bvirt, u3;
            s1 = a * b;
            c = Splitter * a; ahi = c - (c - a); alo = a - ahi;
            c = Splitter * b; bhi = c - (c - b); blo = b - bhi;
            s0 = alo * blo - (s1 - ahi * bhi - alo * bhi - ahi * blo);
            t1 = c2 * d;
            c = Splitter * c2; ahi = c - (c - c2); alo = c2 - ahi;
            c = Splitter * d; bhi = c - (c - d); blo = d - bhi;
            t0 = alo * blo - (t1 - ahi * bhi - alo * bhi - ahi * blo);
            _i = s0 - t0; bvirt = s0 - _i;
            o[0] = s0 - (_i + bvirt) + (bvirt - t0);
            _j = s1 + _i; bvirt = _j - s1;
            _0 = s1 - (_j - bvirt) + (_i - bvirt);
            _i = _0 - t1; bvirt = _0 - _i;
            o[1] = _0 - (_i + bvirt) + (bvirt - t1);
            u3 = _j + _i; bvirt = u3 - _j;
            o[2] = _j - (u3 - bvirt) + (_i - bvirt);
            o[3] = u3;
        }

        static double Orient2dAdapt(double ax, double ay, double bx, double by, double cx, double cy, double detsum)
        {
            if (_B == null) { _B = new double[5]; _C1 = new double[9]; _C2 = new double[13]; _D = new double[17]; _u = new double[5]; }
            double[] B = _B, C1 = _C1, C2 = _C2, D = _D, u = _u;
            double acx = ax - cx, bcx = bx - cx, acy = ay - cy, bcy = by - cy;
            TwoTwoDiff(acx, bcy, acy, bcx, B);
            double det = Estimate(4, B);
            double errbound = CcwErrBoundB * detsum;
            if (det >= errbound || -det >= errbound) return det;

            double bvirt;
            bvirt = ax - acx; double acxtail = ax - (acx + bvirt) + (bvirt - cx);
            bvirt = bx - bcx; double bcxtail = bx - (bcx + bvirt) + (bvirt - cx);
            bvirt = ay - acy; double acytail = ay - (acy + bvirt) + (bvirt - cy);
            bvirt = by - bcy; double bcytail = by - (bcy + bvirt) + (bvirt - cy);
            if (acxtail == 0 && acytail == 0 && bcxtail == 0 && bcytail == 0) return det;

            errbound = CcwErrBoundC * detsum + ResultErrBound * Math.Abs(det);
            det += (acx * bcytail + bcy * acxtail) - (acy * bcxtail + bcx * acytail);
            if (det >= errbound || -det >= errbound) return det;

            TwoTwoDiff(acxtail, bcy, acytail, bcx, u);
            int C1len = Sum(4, B, 4, u, C1);
            TwoTwoDiff(acx, bcytail, acy, bcxtail, u);
            int C2len = Sum(C1len, C1, 4, u, C2);
            TwoTwoDiff(acxtail, bcytail, acytail, bcxtail, u);
            int Dlen = Sum(C2len, C2, 4, u, D);
            return D[Dlen - 1];
        }

        /// <summary>Positive when a, b, c turn clockwise (y down), as robust-predicates' orient2d.</summary>
        public static double Orient2d(double ax, double ay, double bx, double by, double cx, double cy)
        {
            double detleft = (ay - cy) * (bx - cx);
            double detright = (ax - cx) * (by - cy);
            double det = detleft - detright;
            double detsum = Math.Abs(detleft + detright);
            if (Math.Abs(det) >= CcwErrBoundA * detsum) return det;
            return -Orient2dAdapt(ax, ay, bx, by, cx, cy, detsum);
        }
    }

    public sealed class Delaunator
    {
        static readonly double EPSILON = Math.Pow(2, -52);
        [ThreadStatic] static uint[] EDGE_STACK;

        public readonly double[] coords;
        /// <summary>Triangle vertex indices, three per triangle, counter-clockwise (in y-up terms).</summary>
        public int[] triangles;
        public int[] halfedges;
        public int[] hull;
        public int trianglesLen;

        readonly uint[] _triangles;
        readonly int[] _halfedges;
        readonly int _hashSize;
        readonly uint[] _hullPrev, _hullNext, _hullTri;
        readonly int[] _hullHash;
        readonly uint[] _ids;
        readonly double[] _dists;
        double _cx, _cy;
        uint _hullStart;

        public Delaunator(double[] coords)
        {
            int n = coords.Length >> 1;
            this.coords = coords;
            int maxTriangles = Math.Max(2 * n - 5, 0);
            _triangles = new uint[maxTriangles * 3];
            _halfedges = new int[maxTriangles * 3];
            _hashSize = (int)Math.Ceiling(Math.Sqrt(n));
            _hullPrev = new uint[n]; _hullNext = new uint[n]; _hullTri = new uint[n];
            _hullHash = new int[_hashSize];
            _ids = new uint[n];
            _dists = new double[n];
            if (EDGE_STACK == null) EDGE_STACK = new uint[512];
            Update();
        }

        void Update()
        {
            var coords = this.coords; var hullPrev = _hullPrev; var hullNext = _hullNext; var hullTri = _hullTri; var hullHash = _hullHash;
            int n = coords.Length >> 1;
            double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                double x = coords[2 * i], y = coords[2 * i + 1];
                if (x < minX) minX = x; if (y < minY) minY = y; if (x > maxX) maxX = x; if (y > maxY) maxY = y;
                _ids[i] = (uint)i;
            }
            double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
            int i0 = 0, i1 = 0, i2 = 0;
            {
                double minDist = double.PositiveInfinity;
                for (int i = 0; i < n; i++) { double d = Dist(cx, cy, coords[2 * i], coords[2 * i + 1]); if (d < minDist) { i0 = i; minDist = d; } }
            }
            double i0x = coords[2 * i0], i0y = coords[2 * i0 + 1];
            {
                double minDist = double.PositiveInfinity;
                for (int i = 0; i < n; i++) { if (i == i0) continue; double d = Dist(i0x, i0y, coords[2 * i], coords[2 * i + 1]); if (d < minDist && d > 0) { i1 = i; minDist = d; } }
            }
            double i1x = coords[2 * i1], i1y = coords[2 * i1 + 1];
            double minRadius = double.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                if (i == i0 || i == i1) continue;
                double r = Circumradius(i0x, i0y, i1x, i1y, coords[2 * i], coords[2 * i + 1]);
                if (r < minRadius) { i2 = i; minRadius = r; }
            }
            double i2x = coords[2 * i2], i2y = coords[2 * i2 + 1];

            if (double.IsPositiveInfinity(minRadius))
            {
                for (int i = 0; i < n; i++) { double dd = coords[2 * i] - coords[0]; if (dd == 0 || double.IsNaN(dd)) dd = coords[2 * i + 1] - coords[1]; _dists[i] = dd; }
                Quicksort(_ids, _dists, 0, n - 1);
                var h = new int[n]; int j = 0;
                double d0 = double.NegativeInfinity;
                for (int i = 0; i < n; i++) { uint id = _ids[i]; double d = _dists[id]; if (d > d0) { h[j++] = (int)id; d0 = d; } }
                hull = new int[j]; Array.Copy(h, hull, j);
                triangles = new int[0]; halfedges = new int[0]; trianglesLen = 0;
                return;
            }

            if (RobustPredicates.Orient2d(i0x, i0y, i1x, i1y, i2x, i2y) < 0)
            {
                int ti = i1; double tx = i1x, ty = i1y;
                i1 = i2; i1x = i2x; i1y = i2y;
                i2 = ti; i2x = tx; i2y = ty;
            }
            double ccx, ccy; Circumcenter(i0x, i0y, i1x, i1y, i2x, i2y, out ccx, out ccy);
            _cx = ccx; _cy = ccy;
            for (int i = 0; i < n; i++) _dists[i] = Dist(coords[2 * i], coords[2 * i + 1], ccx, ccy);
            Quicksort(_ids, _dists, 0, n - 1);

            _hullStart = (uint)i0;
            int hullSize = 3;
            hullNext[i0] = hullPrev[i2] = (uint)i1;
            hullNext[i1] = hullPrev[i0] = (uint)i2;
            hullNext[i2] = hullPrev[i1] = (uint)i0;
            hullTri[i0] = 0; hullTri[i1] = 1; hullTri[i2] = 2;
            for (int k = 0; k < hullHash.Length; k++) hullHash[k] = -1;
            hullHash[HashKey(i0x, i0y)] = i0;
            hullHash[HashKey(i1x, i1y)] = i1;
            hullHash[HashKey(i2x, i2y)] = i2;

            trianglesLen = 0;
            AddTriangle(i0, i1, i2, -1, -1, -1);

            double xp = 0, yp = 0;
            for (int k = 0; k < _ids.Length; k++)
            {
                int i = (int)_ids[k];
                double x = coords[2 * i], y = coords[2 * i + 1];
                if (k > 0 && Math.Abs(x - xp) <= EPSILON && Math.Abs(y - yp) <= EPSILON) continue;
                xp = x; yp = y;
                if (i == i0 || i == i1 || i == i2) continue;

                int start = 0;
                for (int j = 0, key = HashKey(x, y); j < _hashSize; j++)
                {
                    start = hullHash[(key + j) % _hashSize];
                    if (start != -1 && start != (int)hullNext[start]) break;
                }
                start = (int)hullPrev[start];
                int e = start, q;
                while (true)
                {
                    q = (int)hullNext[e];
                    if (!(RobustPredicates.Orient2d(x, y, coords[2 * e], coords[2 * e + 1], coords[2 * q], coords[2 * q + 1]) >= 0)) break;
                    e = q;
                    if (e == start) { e = -1; break; }
                }
                if (e == -1) continue;

                int t = AddTriangle(e, i, (int)hullNext[e], -1, -1, (int)hullTri[e]);
                hullTri[i] = (uint)Legalize(t + 2);
                hullTri[e] = (uint)t;
                hullSize++;

                int nn = (int)hullNext[e];
                while (true)
                {
                    q = (int)hullNext[nn];
                    if (!(RobustPredicates.Orient2d(x, y, coords[2 * nn], coords[2 * nn + 1], coords[2 * q], coords[2 * q + 1]) < 0)) break;
                    t = AddTriangle(nn, i, q, (int)hullTri[i], -1, (int)hullTri[nn]);
                    hullTri[i] = (uint)Legalize(t + 2);
                    hullNext[nn] = (uint)nn;
                    hullSize--;
                    nn = q;
                }
                if (e == start)
                {
                    while (true)
                    {
                        q = (int)hullPrev[e];
                        if (!(RobustPredicates.Orient2d(x, y, coords[2 * q], coords[2 * q + 1], coords[2 * e], coords[2 * e + 1]) < 0)) break;
                        t = AddTriangle(q, i, e, -1, (int)hullTri[e], (int)hullTri[q]);
                        Legalize(t + 2);
                        hullTri[q] = (uint)t;
                        hullNext[e] = (uint)e;
                        hullSize--;
                        e = q;
                    }
                }
                _hullStart = hullPrev[i] = (uint)e;
                hullNext[e] = hullPrev[nn] = (uint)i;
                hullNext[i] = (uint)nn;
                hullHash[HashKey(x, y)] = i;
                hullHash[HashKey(coords[2 * e], coords[2 * e + 1])] = e;
            }

            hull = new int[hullSize];
            for (int i = 0, e = (int)_hullStart; i < hullSize; i++) { hull[i] = e; e = (int)hullNext[e]; }
            triangles = new int[trianglesLen];
            halfedges = new int[trianglesLen];
            for (int i = 0; i < trianglesLen; i++) { triangles[i] = (int)_triangles[i]; halfedges[i] = _halfedges[i]; }
        }

        int HashKey(double x, double y)
        {
            // JS: Math.floor(pseudoAngle * hashSize) % hashSize (a NaN angle becomes 0 when used as an index)
            double v = Math.Floor(PseudoAngle(x - _cx, y - _cy) * _hashSize) % _hashSize;
            if (double.IsNaN(v)) return 0;
            return (int)v;
        }

        int Legalize(int a)
        {
            var triangles = _triangles; var halfedges = _halfedges; var coords = this.coords;
            int i = 0, ar = 0;
            while (true)
            {
                int b = halfedges[a];
                int a0 = a - a % 3;
                ar = a0 + (a + 2) % 3;
                if (b == -1)
                {
                    if (i == 0) break;
                    a = (int)EDGE_STACK[--i];
                    continue;
                }
                int b0 = b - b % 3;
                int al = a0 + (a + 1) % 3;
                int bl = b0 + (b + 2) % 3;
                uint p0 = triangles[ar], pr = triangles[a], pl = triangles[al], p1 = triangles[bl];
                bool illegal = InCircle(
                    coords[2 * p0], coords[2 * p0 + 1],
                    coords[2 * pr], coords[2 * pr + 1],
                    coords[2 * pl], coords[2 * pl + 1],
                    coords[2 * p1], coords[2 * p1 + 1]);
                if (illegal)
                {
                    triangles[a] = p1;
                    triangles[b] = p0;
                    int hbl = halfedges[bl];
                    if (hbl == -1)
                    {
                        uint e = _hullStart;
                        do
                        {
                            if (_hullTri[e] == (uint)bl) { _hullTri[e] = (uint)a; break; }
                            e = _hullPrev[e];
                        } while (e != _hullStart);
                    }
                    Link(a, hbl);
                    Link(b, halfedges[ar]);
                    Link(ar, bl);
                    int br = b0 + (b + 1) % 3;
                    if (i < EDGE_STACK.Length) EDGE_STACK[i++] = (uint)br;
                }
                else
                {
                    if (i == 0) break;
                    a = (int)EDGE_STACK[--i];
                }
            }
            return ar;
        }

        void Link(int a, int b)
        {
            _halfedges[a] = b;
            if (b != -1) _halfedges[b] = a;
        }

        int AddTriangle(int i0, int i1, int i2, int a, int b, int c)
        {
            int t = trianglesLen;
            _triangles[t] = (uint)i0; _triangles[t + 1] = (uint)i1; _triangles[t + 2] = (uint)i2;
            Link(t, a); Link(t + 1, b); Link(t + 2, c);
            trianglesLen += 3;
            return t;
        }

        static double PseudoAngle(double dx, double dy)
        {
            double p = dx / (Math.Abs(dx) + Math.Abs(dy));
            return (dy > 0 ? 3 - p : 1 + p) / 4;
        }

        static double Dist(double ax, double ay, double bx, double by) { double dx = ax - bx, dy = ay - by; return dx * dx + dy * dy; }

        static bool InCircle(double ax, double ay, double bx, double by, double cx, double cy, double px, double py)
        {
            double dx = ax - px, dy = ay - py, ex = bx - px, ey = by - py, fx = cx - px, fy = cy - py;
            double ap = dx * dx + dy * dy, bp = ex * ex + ey * ey, cp = fx * fx + fy * fy;
            return dx * (ey * cp - bp * fy) - dy * (ex * cp - bp * fx) + ap * (ex * fy - ey * fx) < 0;
        }

        static double Circumradius(double ax, double ay, double bx, double by, double cx, double cy)
        {
            double dx = bx - ax, dy = by - ay, ex = cx - ax, ey = cy - ay;
            double bl = dx * dx + dy * dy, cl = ex * ex + ey * ey;
            double d = 0.5 / (dx * ey - dy * ex);
            double x = (ey * bl - dy * cl) * d, y = (dx * cl - ex * bl) * d;
            double r = x * x + y * y;
            return double.IsNaN(r) ? double.PositiveInfinity : r;   // JS: NaN < minRadius is false, so a NaN radius is never picked
        }

        static void Circumcenter(double ax, double ay, double bx, double by, double cx, double cy, out double x, out double y)
        {
            double dx = bx - ax, dy = by - ay, ex = cx - ax, ey = cy - ay;
            double bl = dx * dx + dy * dy, cl = ex * ex + ey * ey;
            double d = 0.5 / (dx * ey - dy * ex);
            x = ax + (ey * bl - dy * cl) * d;
            y = ay + (dx * cl - ex * bl) * d;
        }

        static void Quicksort(uint[] ids, double[] dists, int left, int right)
        {
            if (right - left <= 20)
            {
                for (int i = left + 1; i <= right; i++)
                {
                    uint temp = ids[i]; double tempDist = dists[temp];
                    int j = i - 1;
                    while (j >= left && dists[ids[j]] > tempDist) { ids[j + 1] = ids[j]; j--; }
                    ids[j + 1] = temp;
                }
            }
            else
            {
                int median = (left + right) >> 1;
                int i = left + 1, j = right;
                Swap(ids, median, i);
                if (dists[ids[left]] > dists[ids[right]]) Swap(ids, left, right);
                if (dists[ids[i]] > dists[ids[right]]) Swap(ids, i, right);
                if (dists[ids[left]] > dists[ids[i]]) Swap(ids, left, i);
                uint temp = ids[i]; double tempDist = dists[temp];
                while (true)
                {
                    do i++; while (dists[ids[i]] < tempDist);
                    do j--; while (dists[ids[j]] > tempDist);
                    if (j < i) break;
                    Swap(ids, i, j);
                }
                ids[left + 1] = ids[j];
                ids[j] = temp;
                if (right - i + 1 >= j - left) { Quicksort(ids, dists, i, right); Quicksort(ids, dists, left, j - 1); }
                else { Quicksort(ids, dists, left, j - 1); Quicksort(ids, dists, i, right); }
            }
        }

        static void Swap(uint[] arr, int i, int j) { uint t = arr[i]; arr[i] = arr[j]; arr[j] = t; }
    }
}
