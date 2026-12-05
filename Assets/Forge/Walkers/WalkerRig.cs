// Forge.Walkers: a walker ready to be drawn. The motion layer's def (Forge.Motion.WalkerDef) is what a body is built from; a look
// needs more, which the web keeps on the def as closures and art objects and Forge.Motion leaves out:
//   pieces   each body piece's parts with how a sheet point is lifted off the flat (mapPart in packages/motion/looks.js: a species
//            rig's crown, the quad's dome, the Maw's arch and its side parts rising toward their tips)
//   legs     each leg's drawing cut into bones (artObj: LimbArt.sliceSpine or segmentArt), and whether it is laid level (faceUp)
//   wings    each beating arm's drawing, cut the way KitLook cuts it
// WalkerRigBuilder (WalkerRigBuilder.cs) makes one from the kit; WalkerSolids / WalkerLineArt turn it into arrays.
// Pure C#: no UnityEngine.
using System;
using System.Collections.Generic;
using Forge.Kit.Bake;
using Forge.Motion;

namespace Forge.Walkers
{
    public enum PieceRise : byte { Flat = 0, Rig = 1, Dome = 2, Arch = 3, Tip = 4 }

    /// <summary>One part on a body piece (def.segs[i].parts[j]), with its rise.</summary>
    public sealed class PieceArt
    {
        public WalkerPart part;
        public PieceRise rise;
        /// <summary>Rig: the species rig whose Lift(x, y) is the part's lift.</summary>
        public RigDef rig;
        /// <summary>Dome (the quad's turret plate): e.dome = { R, hf, c }.</summary>
        public double domeR, domeHf, domeCx, domeCy;
        /// <summary>Arch (a Maw row): e.arch = { hw, h }.</summary>
        public double archHw, archH;
        /// <summary>Tip (a Maw side part): lift = rise * distance from its joint * k.</summary>
        public double tipRise, tipJx, tipJy;

        /// <summary>mapPart: a point of the part, drawn on the sheet, in its body piece's own frame (x side, y up, z forward).</summary>
        public void Map(double sx, double sy, bool mirror, out double x, out double y, out double z)
        {
            var e = part;
            double k = e.k * (e.s != 0 ? e.s : 1), cx = e.cx != 0 ? e.cx : 200;
            x = (cx - sx) * k * (mirror ? -1 : 1);
            z = e.z + (e.cy - sy) * k;
            y = e.y;
            switch (rise)
            {
                case PieceRise.Dome:
                    {
                        double R = domeR, r = JsMath.Hypot(sx - domeCx, sy - domeCy) / R;
                        y += r < 1 ? R * k * domeHf * Math.Sqrt(1 - r * r) : (r - 1) * R * k * 0.55;
                        break;
                    }
                case PieceRise.Rig: y += rig.Lift(sx, sy); break;
                case PieceRise.Tip: y += tipRise * JsMath.Hypot(sx - tipJx, sy - tipJy) * e.k; break;
                case PieceRise.Arch: { double u = (sx - cx) / archHw; y += archH * Math.Max(0, 1 - u * u); break; }
            }
        }
    }

    /// <summary>A limb's drawing cut into bones, and how a look lays it.</summary>
    public sealed class LimbDrawing
    {
        public LimbCut cut;
        /// <summary>The limb's length in world units, and each bone's share of it.</summary>
        public double len;
        public double[] fracs;
        /// <summary>The Maw's limbs, seen from above: each bone's drawing lies level, across the bone.</summary>
        public bool faceUp;
        /// <summary>0: off. A leg drawn from the side: the drawing stands in the leg's own plane, scaled by this.</summary>
        public double upright;
    }

    public sealed class WalkerRig
    {
        public string key, name;
        public WalkerDef def;
        /// <summary>The species rig, when the walker is one (null for the quad and the Maw).</summary>
        public RigDef rigDef;
        /// <summary>[seg][part]: one per def.segs[seg].parts[part].</summary>
        public PieceArt[][] pieces;
        /// <summary>[seg][src]: one per def.segs[seg].legs[src] (an entry is null when the leg has no drawing).</summary>
        public LimbDrawing[][] legs;
        /// <summary>[seg][src]: one per def.segs[seg].arms[src].</summary>
        public LimbDrawing[][] wings;
        /// <summary>What a reader should know (parts whose lines are only close to the web's, what was left out).</summary>
        public readonly List<string> notes = new List<string>();
    }

    /// <summary>A body piece made solid, in the piece's own frame.</summary>
    public sealed class PieceSolid
    {
        public float[] pos, nrm;
        public int[] idx;
        public int Verts { get { return pos.Length / 3; } }
    }

    public sealed class WalkerSolids
    {
        /// <summary>One per body piece; null where nothing could be made solid.</summary>
        public PieceSolid[] segs;
        public int parts, made, tris;
        public double ms;
    }

    /// <summary>
    /// The body pieces made solid: a port of EcologyWalkers.solidDef (packages/ecology/ecology-walkers.js). Each piece's parts are made
    /// solid once (PartSolid, rounded as a belly) and placed point by point the way its line art is (PieceArt.Map), the solid's own
    /// height added on top. A part drawn on one side and mirrored is solid on both sides. Legs are SkinLeg's.
    /// </summary>
    public static class WalkerSolidBuilder
    {
        public static SolidOptions PieceOptions() { return new SolidOptions { mode = RiseMode.Belly, thick = 0.6, inner = 0.2, crease = 0.3, edge = 0.05, res = 40 }; }

        /// <param name="capShare">No piece stands taller off its plane than this share of the body's standing height (web: 0.45).</param>
        /// <param name="res">Points across a part (web: 40). Lower builds faster.</param>
        public static WalkerSolids Build(WalkerRig rig, double capShare = 0.45, double res = 40)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var def = rig.def; var S = new WalkerSolids { segs = new PieceSolid[def.segs.Count] };
            double h0 = def.segs.Count > 0 ? def.segs[0].h : 0; if (h0 == 0 || double.IsNaN(h0)) h0 = 0.4;
            double cap = capShare * h0;
            var cache = new Dictionary<double[][], SolidResult>();
            for (int si = 0; si < def.segs.Count; si++)
            {
                var pos = new List<float>(); var nrm = new List<float>(); var idx = new List<int>();
                var arts = rig.pieces[si];
                for (int pi = 0; pi < arts.Length; pi++)
                {
                    var art = arts[pi]; var e = art.part;
                    if (e.polys == null) continue;
                    S.parts++;
                    SolidResult so;
                    if (!cache.TryGetValue(e.polys, out so))
                    {
                        so = null;
                        try
                        {
                            var part = KitPartReader.ReadPolylines(e.polys, new ReadOptions { join = e.polys.Length <= 240 });
                            if (part.outer.Count > 0) { var o = PieceOptions(); o.res = res; so = PartSolid.Build(part, o); }
                        }
                        catch (Exception) { so = null; }
                        cache[e.polys] = so;
                    }
                    if (so == null || so.positions == null) continue;
                    S.made++;
                    double k = e.k * (e.s != 0 ? e.s : 1);
                    float[] P = so.positions; int[] I = so.indices; int n = P.Length / 3;
                    double zm = 0; for (int i = 2; i < P.Length; i += 3) zm = Math.Max(zm, Math.Abs(P[i]));
                    double zk = zm * k > cap ? cap / (zm * k) : 1;
                    var L = new float[n * 3]; var N = new float[n * 3];
                    for (int m = 0; m < (e.mirror ? 2 : 1); m++)
                    {
                        int b0 = pos.Count / 3;
                        Array.Clear(N, 0, N.Length);
                        for (int i = 0; i < n; i++)
                        {
                            double qx, qy, qz;
                            art.Map(so.cx + P[i * 3], so.cy - P[i * 3 + 1], m == 1, out qx, out qy, out qz);
                            L[i * 3] = (float)qx; L[i * 3 + 1] = (float)(qy + P[i * 3 + 2] * k * zk); L[i * 3 + 2] = (float)qz;
                        }
                        // area-weighted normals, summed in float32 as the web's Float32Array does
                        for (int t = 0; t < I.Length; t += 3)
                        {
                            int a = I[t] * 3, b = I[t + 1] * 3, d = I[t + 2] * 3;
                            double ux = (double)L[b] - L[a], uy = (double)L[b + 1] - L[a + 1], uz = (double)L[b + 2] - L[a + 2];
                            double vx = (double)L[d] - L[a], vy = (double)L[d + 1] - L[a + 1], vz = (double)L[d + 2] - L[a + 2];
                            double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx;
                            N[a] = (float)(N[a] + x); N[a + 1] = (float)(N[a + 1] + y); N[a + 2] = (float)(N[a + 2] + z);
                            N[b] = (float)(N[b] + x); N[b + 1] = (float)(N[b + 1] + y); N[b + 2] = (float)(N[b + 2] + z);
                            N[d] = (float)(N[d] + x); N[d + 1] = (float)(N[d + 1] + y); N[d + 2] = (float)(N[d + 2] + z);
                        }
                        for (int i = 0; i < n; i++)
                        {
                            double ax = N[i * 3], ay = N[i * 3 + 1], az = N[i * 3 + 2];
                            double l = JsMath.Hypot(ax, ay, az); if (l == 0 || double.IsNaN(l)) l = 1;
                            if (ay * P[i * 3 + 2] < 0) { ax = -ax; ay = -ay; az = -az; }   // out of the face it lies on: up on the top, down on the underside
                            nrm.Add((float)(ax / l)); nrm.Add((float)(ay / l)); nrm.Add((float)(az / l));
                            pos.Add(L[i * 3]); pos.Add(L[i * 3 + 1]); pos.Add(L[i * 3 + 2]);
                        }
                        for (int t = 0; t < I.Length; t++) idx.Add(I[t] + b0);
                    }
                }
                if (pos.Count > 0) { S.segs[si] = new PieceSolid { pos = pos.ToArray(), nrm = nrm.ToArray(), idx = idx.ToArray() }; S.tris += idx.Count / 3; }
            }
            S.ms = sw.Elapsed.TotalMilliseconds;
            return S;
        }
    }

    /// <summary>The line art, as KitLook draws it (packages/motion/looks.js).</summary>
    public static class WalkerLineArt
    {
        /// <summary>partLines: a body piece's drawing as line segments in the piece's own frame: x, y, z, x, y, z per segment.</summary>
        public static float[] Piece(WalkerRig rig, int seg)
        {
            var o = new List<float>(); double x, y, z;
            foreach (var art in rig.pieces[seg])
            {
                var e = art.part; if (e.polys == null) continue;
                for (int m = 0; m < (e.mirror ? 2 : 1); m++)
                    foreach (var pl in e.polys)
                        for (int i = 0; i + 3 < pl.Length; i += 2)
                        {
                            art.Map(pl[i], pl[i + 1], m == 1, out x, out y, out z); o.Add((float)x); o.Add((float)y); o.Add((float)z);
                            art.Map(pl[i + 2], pl[i + 3], m == 1, out x, out y, out z); o.Add((float)x); o.Add((float)y); o.Add((float)z);
                        }
            }
            return o.ToArray();
        }

        /// <summary>
        /// EcologyWalkers' thin(): a piece's drawing is far finer than a pixel at a distance, so runs of joined segments are merged until each is
        /// at least `min` long (world units). A small closed shape, which would collapse to nothing, becomes a stroke across itself.
        /// The Specimen page passes 0.005; the tank 0.025. min 0: unchanged.
        /// </summary>
        public static float[] Thin(float[] P, double min)
        {
            if (!(min > 0)) return P;
            var o = new List<float>(P.Length); int i = 0;
            while (i < P.Length)
            {
                float ax = P[i], ay = P[i + 1], az = P[i + 2], bx = P[i + 3], by = P[i + 4], bz = P[i + 5]; i += 6;
                float fx = bx, fy = by, fz = bz; double fd = JsMath.Hypot((double)bx - ax, (double)by - ay, (double)bz - az);
                while (i < P.Length && P[i] == bx && P[i + 1] == by && P[i + 2] == bz && JsMath.Hypot((double)bx - ax, (double)by - ay, (double)bz - az) < min)
                {
                    bx = P[i + 3]; by = P[i + 4]; bz = P[i + 5]; i += 6;
                    double d = JsMath.Hypot((double)bx - ax, (double)by - ay, (double)bz - az); if (d > fd) { fd = d; fx = bx; fy = by; fz = bz; }
                }
                o.Add(ax); o.Add(ay); o.Add(az);
                if (JsMath.Hypot((double)bx - ax, (double)by - ay, (double)bz - az) < fd * 0.5) { o.Add(fx); o.Add(fy); o.Add(fz); } else { o.Add(bx); o.Add(by); o.Add(bz); }
            }
            return o.ToArray();
        }
    }

    /// <summary>
    /// A limb's bones as KitLook lays a leg's lines and SkinLeg poses its solid (the same frame in both): for bone b from joint a to joint b,
    /// d along the bone, p across it (the leg's plane tilted to read from the side, or level for a faceUp limb), n = d x p off it;
    /// a drawing point (s, v, h) measured from the bone's start goes to a + d * s * ks + p * v * k + n * h * k,
    /// with k = len / L (world units per drawing unit) and ks = k * (the bone's length now / its rest length).
    /// The same arithmetic as SkinLeg.Frames, without its per-call arrays.
    /// </summary>
    public struct LimbBone
    {
        public double ax, ay, az, dx, dy, dz, px, py, pz, nx, ny, nz, ks, k;

        public static void Frames(V3[] joints, int j0, int bones, V3 plane, int side, LimbDrawing A, LimbBone[] o, int o0)
        {
            double k = A.len / A.cut.L;
            for (int bi = 0; bi < bones; bi++)
            {
                double lenB = A.fracs[bi] * A.len;
                V3 a = joints[j0 + bi], b = joints[j0 + bi + 1];
                double dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z, l = JsMath.Hypot(dx, dy, dz); if (l == 0) l = 1; dx /= l; dy /= l; dz /= l;
                double qx = plane.x, qy = plane.y, qz = plane.z;
                if (A.faceUp) { double cl = JsMath.Hypot(dz, dx); if (cl == 0) cl = 1; qx = dz / cl; qy = 0; qz = -dx / cl; }
                double vx = qy * dz - qz * dy, vy = qz * dx - qx * dz, vz = qx * dy - qy * dx, vl = JsMath.Hypot(vx, vy, vz); if (vl == 0) vl = 1; vx /= vl; vy /= vl; vz /= vl;
                double s2 = A.faceUp ? 1 : side;
                double px = qx * s2 * 0.906 + vx * 0.423, py = qy * s2 * 0.906 + vy * 0.423, pz = qz * s2 * 0.906 + vz * 0.423;
                if (A.upright != 0) { px = vx * A.upright; py = vy * A.upright; pz = vz * A.upright; }
                double pq = JsMath.Hypot(px, py, pz); if (pq == 0) pq = 1; px /= pq; py /= pq; pz /= pq;
                o[o0 + bi] = new LimbBone
                {
                    ax = a.x, ay = a.y, az = a.z, dx = dx, dy = dy, dz = dz, px = px, py = py, pz = pz,
                    nx = dy * pz - dz * py, ny = dz * px - dx * pz, nz = dx * py - dy * px, ks = (l / lenB) * k, k = k,
                };
            }
        }
    }
}
