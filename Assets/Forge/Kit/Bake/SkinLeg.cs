// Forge.Kit.Bake: SkinLeg. A walker's leg as one solid that bends at the knee, with the drawing's detail carried on its surface
// (port of packages/motion/skin-leg.js).
//
// Two solids are made from the same leg drawing, once, in the rest pose (PartSolid; same points, only heights differ):
//   shape    a rounded solid ("belly"): the leg's mass. Every vertex rides its own bone, and within knee * leg length (default 10%) of a
//            joint it is shared with the next bone (at most 2 bones; half and half at the joint itself), so the knee bends through the solid.
//   detail   a carved solid ("blade", with creases): only its normals are kept, in the leg's frame (along the bone, across, off the plane),
//            like a normal map baked from a detailed model onto a smooth one. They fade out at joints: mix = detail * (1 - 2 * weight).
//
// The leg drawing is either one drawing per bone (LimbArt.segmentArt: parts + fracs, laid end to end on a 100-unit leg, with an oval knee
// drawn across each joint so the pieces make one outline) or one drawing cut along its spine (LimbArt.sliceSpine: polys + spine + fracs).
//
//   var B = SkinLeg.Bake(src, opts)            once per leg drawing (both legs of a pair can share it); null if it cannot be made
//   SkinLeg.Pose(B, limb, leg, pos, nrm)       CPU pose, exactly as the web does per frame (positions mixed per weight, normals recomputed
//                                              and the detail blended in)
//   SkinLeg.ToMeshData(B)                      the rest-pose mesh for a SkinnedMeshRenderer: positions in the leg frame (t along +x, v +y,
//                                              h +z), Bone0/Bone1/Weight1, rest normals with the detail blended in, DetailNormals + DetailFade
//                                              for a shader that re-blends after skinning; bone b's bind origin is (starts[b], 0, 0)
using System;
using System.Collections.Generic;

namespace Forge.Kit.Bake
{
    [Serializable]
    public struct V3d
    {
        public double x, y, z;
        public V3d(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
    }

    /// <summary>A leg's drawing (artObj.src in the JS) and its length in drawing units (artObj.L).</summary>
    public sealed class LegSource
    {
        /// <summary>segmentArt: one list of flat polylines per bone.</summary>
        public List<List<double[]>> parts;
        /// <summary>sliceSpine: the whole leg's flat polylines, and its spine (joint .. tip) as points.</summary>
        public List<double[]> polys;
        public List<P2> spine;
        /// <summary>Each bone's share of the leg.</summary>
        public double[] fracs;
        /// <summary>artObj.L: the drawing's leg length (100 for segmentArt).</summary>
        public double L = 100;
    }

    [Serializable]
    public sealed class SkinLegOptions
    {
        public double thick = 0.55;
        /// <summary>0..1: how much of the carved detail's normals show (none at a joint).</summary>
        public double detail = 0.75;
        /// <summary>The share of the leg length either side of a joint where vertices are shared by two bones.</summary>
        public double knee = 0.1;
        public double res = 36;
    }

    public sealed class SkinLegBake
    {
        public int n;
        public int[] I;
        /// <summary>Rest positions in the leg frame: t (along the leg from the hip), v (across), h (off the drawing's plane).</summary>
        public float[] rec;
        /// <summary>Detail normals in the leg frame, facing out of the face they lie on.</summary>
        public float[] dn;
        public int[] b0, b1;
        /// <summary>The weight of b1 (0..0.5); b0 has 1 - w.</summary>
        public float[] w;
        /// <summary>PartSolid's crease shading of the shape solid, per vertex.</summary>
        public float[] ao;
        public double[] starts;
        public double Ls, L, detail, hmax;
    }

    /// <summary>A skeleton limb (the JS limb): joints hip .. tip, the leg's plane normal, and its side (+1 / -1).</summary>
    public sealed class Limb
    {
        public V3d[] joints;
        public V3d plane;
        public double side = 1;
    }

    /// <summary>The walker's leg definition fields pose() reads.</summary>
    public sealed class LegDef
    {
        public double len;
        public double[] fracs;
        public bool faceUp;
        /// <summary>0: off. Otherwise the drawing stands in the leg's plane, scaled by this.</summary>
        public double upright;
    }

    public struct BoneFrame
    {
        public double ax, ay, az, dx, dy, dz, px, py, pz, nx, ny, nz, ks, k;
    }

    public static class SkinLeg
    {
        sealed class Twin { public SolidResult a, b; }

        static Twin MakeTwin(List<double[]> polys, SkinLegOptions o)
        {
            if (polys == null || polys.Count == 0) return null;
            PartDrawing part;
            try { part = KitPartReader.ReadPolylines(polys, new ReadOptions { join = polys.Count <= 240 }); } catch (Exception) { return null; }
            if (part.outer.Count == 0) return null;
            SolidResult a, b;
            try
            {
                a = PartSolid.Build(part, new SolidOptions { mode = RiseMode.Belly, thick = o.thick, inner = 0.15, crease = 0.1, edge = 0.05, res = o.res });
                b = PartSolid.Build(part, new SolidOptions { mode = RiseMode.Blade, thick = o.thick, inner = 0.45, crease = 0.8, edge = 0.05, res = o.res });
            }
            catch (Exception) { return null; }
            if (a == null || a.empty || b == null || b.positions.Length != a.positions.Length) return null;
            return new Twin { a = a, b = b };
        }

        public static SkinLegBake Bake(LegSource src, SkinLegOptions opts = null)
        {
            var o = opts ?? new SkinLegOptions();
            if (src == null) return null;
            SolidResult pa = null, pb = null; Func<double, double, double[]> map = null;
            List<SolidResult> det = null;
            double Ls; double[] starts;
            if (src.parts != null)
            {
                const double A = 100; var fr = src.fracs; var st = new List<double>(); double acc = 0;
                for (int bi0 = 0; bi0 < fr.Length; bi0++) { st.Add(acc * A); acc += fr[bi0]; }
                Ls = acc * A; starts = st.ToArray();
                var laid = new List<double[]>[fr.Length]; var halfW = new double[fr.Length][];
                for (int bi = 0; bi < src.parts.Count; bi++)
                {
                    var polys = src.parts[bi];
                    var pts = new List<P2>();
                    foreach (var pl in polys) for (int i = 0; i + 1 < pl.Length; i += 2) pts.Add(new P2(pl[i], pl[i + 1]));
                    if (pts.Count == 0) continue;
                    int stp = Math.Max(1, (int)Math.Floor(pts.Count / 200.0));
                    var sm = new List<P2>(); for (int i = 0; i < pts.Count; i++) if (i % stp == 0) sm.Add(pts[i]);
                    P2 p = sm[0], q = sm[0]; double best = -1;
                    for (int i = 0; i < sm.Count; i++) for (int j = i + 1; j < sm.Count; j++)
                    {
                        double ddx = sm[i].x - sm[j].x, ddy = sm[i].y - sm[j].y, d = ddx * ddx + ddy * ddy;
                        if (d > best) { best = d; p = sm[i]; q = sm[j]; }
                    }
                    if (p.x < q.x) { var t = p; p = q; q = t; }
                    double Li = Math.Sqrt(best); if (Li == 0 || double.IsNaN(Li)) Li = 1;
                    double ux = (q.x - p.x) / Li, uy = (q.y - p.y) / Li, frb = bi < fr.Length ? fr[bi] : 0, sc = (frb * A) / Li, s0 = starts[bi];
                    var L = new List<double[]>();
                    foreach (var pl in polys)
                    {
                        var o2 = new double[pl.Length];
                        for (int i = 0; i + 1 < pl.Length; i += 2)
                        {
                            double x = pl[i], y = pl[i + 1];
                            o2[i] = s0 + ((x - p.x) * ux + (y - p.y) * uy) * sc;
                            o2[i + 1] = ((x - p.x) * -uy + (y - p.y) * ux) * sc;
                        }
                        L.Add(o2);
                    }
                    Func<double, double> end = t0 =>
                    {
                        double ww = 0;
                        foreach (var pl in L) for (int i = 0; i + 1 < pl.Length; i += 2) if (Math.Abs(pl[i] - t0) < 0.12 * frb * A) ww = Math.Max(ww, Math.Abs(pl[i + 1]));
                        return ww;
                    };
                    laid[bi] = L; halfW[bi] = new[] { end(s0), end(s0 + frb * A) };
                }
                var all = new List<double[]>();
                foreach (var L in laid) if (L != null) all.AddRange(L);
                for (int b = 1; b < fr.Length; b++)
                {
                    if (laid[b] == null || laid[b - 1] == null) continue;
                    double h0 = halfW[b - 1][1] == 0 ? 3 : halfW[b - 1][1], h1 = halfW[b][0] == 0 ? 3 : halfW[b][0];
                    double r = Math.Max(1.2, 0.85 * Math.Min(h0, h1)), rl = Math.Max(r * 1.4, 0.06 * A), c = starts[b];
                    var K = new double[50];
                    for (int i = 0; i <= 24; i++) { double an = (i / 24.0) * Math.PI * 2; K[i * 2] = c + Math.Cos(an) * rl; K[i * 2 + 1] = Math.Sin(an) * r; }
                    all.Add(K);
                }
                var shape = MakeTwin(all, o); if (shape == null) return null;
                det = new List<SolidResult>();
                foreach (var L in laid) { if (L == null) continue; var tw = MakeTwin(L, o); if (tw != null) det.Add(tw.b); }
                pa = shape.a; pb = shape.a; map = (x, y) => new[] { x, y };
            }
            else if (src.polys != null && src.spine != null)
            {
                var spine = src.spine; var cum = new List<double> { 0 };
                for (int i = 0; i + 1 < spine.Count; i++) cum.Add(cum[i] + JsMath.Hypot(spine[i + 1].x - spine[i].x, spine[i + 1].y - spine[i].y));
                Ls = cum[cum.Count - 1]; if (Ls == 0) Ls = 1;
                var st = new List<double> { 0 }; double acc = 0;
                foreach (var f in src.fracs) { st.Add((acc + f) * Ls); acc += f; }
                st.RemoveAt(st.Count - 1); starts = st.ToArray();
                int last = spine.Count - 2;
                map = (x, y) =>
                {
                    double[] best = null;
                    for (int i = 0; i <= last; i++)
                    {
                        P2 a = spine[i], b = spine[i + 1]; double ax = b.x - a.x, ay = b.y - a.y, l = JsMath.Hypot(ax, ay); if (l == 0) l = 1;
                        double u = ((x - a.x) * ax + (y - a.y) * ay) / (l * l); if (i > 0) u = Math.Max(0, u); if (i < last) u = Math.Min(1, u);
                        double qx = a.x + ax * u, qy = a.y + ay * u, d2 = (x - qx) * (x - qx) + (y - qy) * (y - qy);
                        if (best == null || d2 < best[2]) best = new[] { cum[i] + u * l, ((x - a.x) * -ay + (y - a.y) * ax) / l, d2 };
                    }
                    return new[] { best[0], best[1] };
                };
                var tw = MakeTwin(src.polys, o);
                if (tw != null) { pa = tw.a; pb = tw.b; }
            }
            else return null;
            if (pa == null) return null;

            int nb = starts.Length;
            Func<double, int> boneAt = t => { int bb = 0; while (bb + 1 < nb && t >= starts[bb + 1]) bb++; return bb; };
            int n = pa.positions.Length / 3;
            var rec = new float[n * 3]; var drec = new float[n * 3]; var b0 = new int[n]; var b1 = new int[n]; var w = new float[n];
            double Z = o.knee * Ls;
            {
                float[] Ap = pa.positions, Dp = pb.positions;
                for (int i = 0; i < n; i++)
                {
                    double sx = pa.cx + Ap[i * 3], sy = pa.cy - Ap[i * 3 + 1];
                    var tv = map(sx, sy); double t = tv[0], v = tv[1];
                    rec[i * 3] = (float)t; rec[i * 3 + 1] = (float)v; rec[i * 3 + 2] = Ap[i * 3 + 2];
                    drec[i * 3] = (float)t; drec[i * 3 + 1] = (float)v; drec[i * 3 + 2] = Dp[i * 3 + 2];
                    int b = boneAt(t); b0[i] = b; b1[i] = b; w[i] = 0;
                    double dPrev = b > 0 ? t - starts[b] : double.PositiveInfinity, dNext = b + 1 < nb ? starts[b + 1] - t : double.PositiveInfinity;
                    if (dPrev < dNext && dPrev < Z) { b1[i] = b - 1; w[i] = (float)(0.5 * (1 - JsMath.Smooth(0, Z, Math.Max(0, dPrev)))); }
                    else if (dNext < Z) { b1[i] = b + 1; w[i] = (float)(0.5 * (1 - JsMath.Smooth(0, Z, Math.Max(0, dNext)))); }
                }
            }
            var I = (int[])pa.indices.Clone();
            var dn = MeshNormals.ComputeF32(drec, I);
            for (int i = 0; i < n; i++) if (dn[i * 3 + 2] * drec[i * 3 + 2] < 0) { dn[i * 3] = -dn[i * 3]; dn[i * 3 + 1] = -dn[i * 3 + 1]; dn[i * 3 + 2] = -dn[i * 3 + 2]; }
            if (det != null)
            {
                // the detail from the parts, carved one by one: nearest point on the same face, within a few units, else none (the knee)
                var pts = new List<float>(); var nrm = new List<float>(); const double cell = 2.5; var H = new Dictionary<long, List<int>>();
                Func<double, double, long> key = (x, y) => ((long)(int)Math.Floor(x / cell) << 32) ^ (uint)(int)Math.Floor(y / cell);
                foreach (var so in det)
                {
                    var P = so.positions; int m = P.Length / 3; var R2 = new float[P.Length];
                    for (int i = 0; i < m; i++) { R2[i * 3] = (float)(so.cx + P[i * 3]); R2[i * 3 + 1] = (float)(so.cy - P[i * 3 + 1]); R2[i * 3 + 2] = P[i * 3 + 2]; }
                    var N = MeshNormals.ComputeF32(R2, so.indices);
                    for (int i = 0; i < m; i++)
                    {
                        if (N[i * 3 + 2] * R2[i * 3 + 2] < 0) { N[i * 3] = -N[i * 3]; N[i * 3 + 1] = -N[i * 3 + 1]; N[i * 3 + 2] = -N[i * 3 + 2]; }
                        int j = pts.Count / 3; pts.Add(R2[i * 3]); pts.Add(R2[i * 3 + 1]); pts.Add(R2[i * 3 + 2]); nrm.Add(N[i * 3]); nrm.Add(N[i * 3 + 1]); nrm.Add(N[i * 3 + 2]);
                        long k2 = key(R2[i * 3], R2[i * 3 + 1]); List<int> l; if (!H.TryGetValue(k2, out l)) H[k2] = l = new List<int>(); l.Add(j);
                    }
                }
                for (int i = 0; i < n; i++)
                {
                    double x = rec[i * 3], y = rec[i * 3 + 1], z = rec[i * 3 + 2];
                    int cx = (int)Math.Floor(x / cell), cy = (int)Math.Floor(y / cell); int best = -1; double bd = 9 * cell * cell;
                    for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++)
                    {
                        List<int> l; if (!H.TryGetValue(((long)(cx + dx) << 32) ^ (uint)(cy + dy), out l)) continue;
                        foreach (int j in l)
                        {
                            if (pts[j * 3 + 2] * z < 0) continue;
                            double ex = pts[j * 3] - x, ey = pts[j * 3 + 1] - y, d = ex * ex + ey * ey;
                            if (d < bd) { bd = d; best = j; }
                        }
                    }
                    if (best >= 0) { dn[i * 3] = nrm[best * 3]; dn[i * 3 + 1] = nrm[best * 3 + 1]; dn[i * 3 + 2] = nrm[best * 3 + 2]; }
                }
            }
            double hmax = 0; for (int i = 0; i < n; i++) hmax = Math.Max(hmax, Math.Abs(rec[i * 3 + 2]));
            return new SkinLegBake { n = n, I = I, rec = rec, dn = dn, b0 = b0, b1 = b1, w = w, ao = (float[])pa.ao.Clone(), starts = starts, Ls = Ls, L = src.L, detail = o.detail, hmax = hmax };
        }

        /// <summary>A bone's frame, as KitLook lays a leg's lines: d along the bone, p across it (tilted to read from the side), n off it.</summary>
        public static BoneFrame[] Frames(SkinLegBake B, Limb limb, LegDef ld)
        {
            var J = limb.joints; double k = ld.len / B.L; var pl = limb.plane; var o = new BoneFrame[ld.fracs.Length];
            for (int bi = 0; bi < ld.fracs.Length; bi++)
            {
                double lenB = ld.fracs[bi] * ld.len;
                V3d a = J[bi], b = J[bi + 1];
                double dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z, l = JsMath.Hypot(dx, dy, dz); if (l == 0) l = 1; dx /= l; dy /= l; dz /= l;
                double qx = pl.x, qy = pl.y, qz = pl.z;
                if (ld.faceUp) { double cl = JsMath.Hypot(dz, dx); if (cl == 0) cl = 1; qx = dz / cl; qy = 0; qz = -dx / cl; }
                double vx = qy * dz - qz * dy, vy = qz * dx - qx * dz, vz = qx * dy - qy * dx, vl = JsMath.Hypot(vx, vy, vz); if (vl == 0) vl = 1; vx /= vl; vy /= vl; vz /= vl;
                double s2 = ld.faceUp ? 1 : limb.side;
                double px = qx * s2 * 0.906 + vx * 0.423, py = qy * s2 * 0.906 + vy * 0.423, pz = qz * s2 * 0.906 + vz * 0.423;
                if (ld.upright != 0) { px = vx * ld.upright; py = vy * ld.upright; pz = vz * ld.upright; }
                double pq = JsMath.Hypot(px, py, pz); if (pq == 0) pq = 1; px /= pq; py /= pq; pz /= pq;
                o[bi] = new BoneFrame { ax = a.x, ay = a.y, az = a.z, dx = dx, dy = dy, dz = dz, px = px, py = py, pz = pz, nx = dy * pz - dz * py, ny = dz * px - dx * pz, nz = dx * py - dy * px, ks = (l / lenB) * k, k = k };
            }
            return o;
        }

        /// <summary>The web's per-frame pose on the CPU: fills pos and nrm (3 floats per vertex; made if null).</summary>
        public static void Pose(SkinLegBake B, Limb limb, LegDef ld, ref float[] P, ref float[] Nn)
        {
            int n = B.n; if (P == null) P = new float[n * 3]; if (Nn == null) Nn = new float[n * 3];
            var F = Frames(B, limb, ld); var R = B.rec; double k = ld.len / B.L;
            var p0 = new double[3]; var p1 = new double[3];
            Action<BoneFrame, int, int, double[]> at = (f, bone, i, o) =>
            {
                double s = (R[i * 3] - B.starts[bone]) * f.ks, v = R[i * 3 + 1] * k, h = R[i * 3 + 2] * k;
                o[0] = f.ax + f.dx * s + f.px * v + f.nx * h; o[1] = f.ay + f.dy * s + f.py * v + f.ny * h; o[2] = f.az + f.dz * s + f.pz * v + f.nz * h;
            };
            for (int i = 0; i < n; i++)
            {
                var f0 = F[B.b0[i]]; double wi = B.w[i]; at(f0, B.b0[i], i, p0);
                if (wi > 0 && B.b1[i] < F.Length)
                {
                    at(F[B.b1[i]], B.b1[i], i, p1);
                    P[i * 3] = (float)(p0[0] + (p1[0] - p0[0]) * wi); P[i * 3 + 1] = (float)(p0[1] + (p1[1] - p0[1]) * wi); P[i * 3 + 2] = (float)(p0[2] + (p1[2] - p0[2]) * wi);
                }
                else { P[i * 3] = (float)p0[0]; P[i * 3 + 1] = (float)p0[1]; P[i * 3 + 2] = (float)p0[2]; }
            }
            MeshNormals.ComputeF32(P, B.I, Nn);
            double agree = 0;
            for (int i = 0; i < n; i += 7)
            {
                double h = R[i * 3 + 2]; if (Math.Abs(h) < 0.3 * B.hmax) continue;
                var f = F[B.b0[i]]; agree += Math.Sign(h) * ((double)Nn[i * 3] * f.nx + (double)Nn[i * 3 + 1] * f.ny + (double)Nn[i * 3 + 2] * f.nz);
            }
            int flip = agree < 0 ? -1 : 1; var D = B.dn; double detail = B.detail;
            for (int i = 0; i < n; i++)
            {
                double wi = B.w[i]; var f0 = F[B.b0[i]]; var f1 = B.b1[i] < F.Length ? F[B.b1[i]] : f0;
                double nt = D[i * 3], nv = D[i * 3 + 1], nh = D[i * 3 + 2];
                double x = 0, y = 0, z = 0;
                for (int pass = 0; pass < 2; pass++)
                {
                    var f = pass == 0 ? f0 : f1; double q = pass == 0 ? 1 - wi : wi;
                    if (q == 0) continue;
                    double a = nt / f.ks, b = nv / f.k, c = nh / f.k;
                    x += q * (f.dx * a + f.px * b + f.nx * c); y += q * (f.dy * a + f.py * b + f.ny * c); z += q * (f.dz * a + f.pz * b + f.nz * c);
                }
                double dl = JsMath.Hypot(x, y, z); if (dl == 0) dl = 1;
                double m = detail * (1 - 2 * wi);
                double sx = Nn[i * 3] * flip, sy = Nn[i * 3 + 1] * flip, sz = Nn[i * 3 + 2] * flip;
                sx += (x / dl - sx) * m; sy += (y / dl - sy) * m; sz += (z / dl - sz) * m;
                double sl = JsMath.Hypot(sx, sy, sz); if (sl == 0) sl = 1;
                Nn[i * 3] = (float)(sx / sl); Nn[i * 3 + 1] = (float)(sy / sl); Nn[i * 3 + 2] = (float)(sz / sl);
            }
        }

        /// <summary>
        /// The rest-pose mesh for skinning. Positions: (t, v, h) in the leg frame. Normals: the rest solid's own (outward), with the detail
        /// blended in by DetailFade = detail * (1 - 2 * Weight1) (the joint-normal blend, done at bake time). Spine = t / Ls, Local2D = (t, v),
        /// PartId = Bone0, Ao = the shape's crease shading. Bone b binds at (starts[b], 0, 0) with identity axes.
        /// </summary>
        public static MeshData ToMeshData(SkinLegBake B)
        {
            int n = B.n;
            var m = new MeshData
            {
                Positions = new Vec3[n], Normals = new Vec3[n], Uvs = new Vec2[n], Indices = (int[])B.I.Clone(), Spine = new float[n], Local2D = new Vec2[n], PartId = new float[n],
                Ao = (float[])B.ao.Clone(), Bone0 = (int[])B.b0.Clone(), Bone1 = (int[])B.b1.Clone(), Weight1 = (float[])B.w.Clone(), DetailNormals = new Vec3[n], DetailFade = new float[n],
            };
            var rn = MeshNormals.ComputeF32(B.rec, B.I);
            double agree = 0;
            for (int i = 0; i < n; i += 7) { double h = B.rec[i * 3 + 2]; if (Math.Abs(h) < 0.3 * B.hmax) continue; agree += Math.Sign(h) * rn[i * 3 + 2]; }
            int flip = agree < 0 ? -1 : 1;
            double vmax = 0; for (int i = 0; i < n; i++) vmax = Math.Max(vmax, Math.Abs(B.rec[i * 3 + 1])); if (vmax == 0) vmax = 1;
            for (int i = 0; i < n; i++)
            {
                float t = B.rec[i * 3], v = B.rec[i * 3 + 1], h = B.rec[i * 3 + 2];
                m.Positions[i] = new Vec3(t, v, h);
                m.Spine[i] = (float)(t / B.Ls);
                m.Local2D[i] = new Vec2(t, v);
                m.Uvs[i] = new Vec2(t / B.Ls, 0.5 + 0.5 * v / vmax);
                m.PartId[i] = B.b0[i];
                var dnv = new Vec3(B.dn[i * 3], B.dn[i * 3 + 1], B.dn[i * 3 + 2]);
                m.DetailNormals[i] = dnv;
                double fade = B.detail * (1 - 2 * (double)B.w[i]);
                m.DetailFade[i] = (float)fade;
                double sx = rn[i * 3] * flip, sy = rn[i * 3 + 1] * flip, sz = rn[i * 3 + 2] * flip;
                double dl = dnv.Length; if (dl == 0) dl = 1;
                sx += (dnv.x / dl - sx) * fade; sy += (dnv.y / dl - sy) * fade; sz += (dnv.z / dl - sz) * fade;
                double sl = Math.Sqrt(sx * sx + sy * sy + sz * sz); if (sl == 0) sl = 1;
                m.Normals[i] = new Vec3(sx / sl, sy / sl, sz / sl);
            }
            return m;
        }
    }
}
