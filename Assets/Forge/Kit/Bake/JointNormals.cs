// Forge.Kit.Bake: two optional bake steps that the web does per frame or per pixel, done once at bake time for Unity.
//
//   JointNormals.Blend   normals blended across joints: where two parts (PartId) meet or overlap, a vertex's normal is mixed with the
//                        normals of the other parts' vertices near it, falling off with distance, so the seam between a body segment and
//                        the next (or a limb and its socket) shades as one surface instead of two. Only vertices facing the same way
//                        (same side of the drawing's plane, normals not opposed) are mixed, so the front never bleeds into the back.
//   CreaseShadow.Bake    crease shadows baked into vertex colour: PartSolid's per-vertex crease shading (ao) and, optionally, a cavity
//                        term measured from the mesh itself (how far a vertex sits below its neighbours along its normal) and a joint
//                        term (darker where skin weights mix, the inside of a knee), written to Colors.rgb so any vertex-colour shader
//                        shows them without a texture.
using System;
using System.Collections.Generic;

namespace Forge.Kit.Bake
{
    [Serializable]
    public sealed class JointBlendOptions
    {
        /// <summary>Distance (mesh units) within which another part's vertex counts as across the joint.</summary>
        public float radius = 1f;
        /// <summary>0..1: how far toward the joint's mean normal a vertex at the joint itself goes (falls off to 0 at radius).</summary>
        public float strength = 1f;
        /// <summary>Normals more opposed than this (dot) are not mixed (front/back, the two sides of a wall).</summary>
        public float minDot = -0.2f;
        /// <summary>Only mix vertices on the same side of the drawing's plane (z sign); turn off for meshes not built by PartSolid.</summary>
        public bool sameFace = true;
    }

    public static class JointNormals
    {
        /// <summary>Blend normals across part boundaries in place. Needs Normals and PartId. Returns how many vertices changed.</summary>
        public static int Blend(MeshData m, JointBlendOptions o = null)
        {
            if (o == null) o = new JointBlendOptions();
            if (m.Normals == null || m.PartId == null || o.radius <= 0) return 0;
            int n = m.VertexCount; float r = o.radius, r2 = r * r;
            var P = m.Positions; var N0 = (Vec3[])m.Normals.Clone();
            var hash = new Dictionary<long, List<int>>();
            Func<float, int> cellOf = v => (int)Math.Floor(v / r);
            Func<int, int, int, long> key = (a, b, c) => ((long)((uint)a & 0x1FFFFFu) << 42) | ((long)((uint)b & 0x1FFFFFu) << 21) | (long)((uint)c & 0x1FFFFFu);
            for (int i = 0; i < n; i++)
            {
                long k = key(cellOf(P[i].x), cellOf(P[i].y), cellOf(P[i].z));
                List<int> l; if (!hash.TryGetValue(k, out l)) hash[k] = l = new List<int>();
                l.Add(i);
            }
            int changed = 0;
            for (int i = 0; i < n; i++)
            {
                var p = P[i]; var ni = N0[i]; float pid = m.PartId[i];
                int cx = cellOf(p.x), cy = cellOf(p.y), cz = cellOf(p.z);
                double sx = 0, sy = 0, sz = 0, sw = 0, nearest = double.PositiveInfinity;
                for (int dz = -1; dz <= 1; dz++) for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    List<int> l; if (!hash.TryGetValue(key(cx + dx, cy + dy, cz + dz), out l)) continue;
                    foreach (int j in l)
                    {
                        if (m.PartId[j] == pid) continue;
                        var q = P[j]; double ex = q.x - p.x, ey = q.y - p.y, ez = q.z - p.z, d2 = ex * ex + ey * ey + ez * ez;
                        if (d2 > r2) continue;
                        var nj = N0[j];
                        if (Vec3.Dot(ni, nj) < o.minDot) continue;
                        if (o.sameFace && p.z * q.z < 0) continue;
                        double w = 1 - JsMath.Smooth01(Math.Sqrt(d2) / r);
                        sx += nj.x * w; sy += nj.y * w; sz += nj.z * w; sw += w;
                        if (d2 < nearest) nearest = d2;
                    }
                }
                if (sw <= 0) continue;
                // the vertex's own normal counts once at full weight: at the joint itself (nearest = 0) the result is the mean of both sides
                double ax = ni.x + sx / sw, ay = ni.y + sy / sw, az = ni.z + sz / sw, al = Math.Sqrt(ax * ax + ay * ay + az * az);
                if (al == 0) continue;
                double k2 = o.strength * (1 - JsMath.Smooth01(Math.Sqrt(nearest) / r));
                double bx = ni.x + (ax / al - ni.x) * k2, by = ni.y + (ay / al - ni.y) * k2, bz = ni.z + (az / al - ni.z) * k2, bl = Math.Sqrt(bx * bx + by * by + bz * bz);
                if (bl == 0) continue;
                m.Normals[i] = new Vec3(bx / bl, by / bl, bz / bl);
                changed++;
            }
            return changed;
        }

        /// <summary>Weld-style blend for vertices that coincide (within eps) whatever their part: one shared normal per position.</summary>
        public static int Weld(MeshData m, float eps = 1e-4f)
        {
            if (m.Normals == null) return 0;
            var groups = new Dictionary<long, List<int>>();
            int n = m.VertexCount;
            for (int i = 0; i < n; i++)
            {
                var p = m.Positions[i];
                long k = ((long)((uint)(int)Math.Round(p.x / eps) & 0x1FFFFFu) << 42) | ((long)((uint)(int)Math.Round(p.y / eps) & 0x1FFFFFu) << 21) | (long)((uint)(int)Math.Round(p.z / eps) & 0x1FFFFFu);
                List<int> l; if (!groups.TryGetValue(k, out l)) groups[k] = l = new List<int>();
                l.Add(i);
            }
            int changed = 0;
            foreach (var l in groups.Values)
            {
                if (l.Count < 2) continue;
                double x = 0, y = 0, z = 0;
                foreach (int i in l) { x += m.Normals[i].x; y += m.Normals[i].y; z += m.Normals[i].z; }
                double len = Math.Sqrt(x * x + y * y + z * z); if (len == 0) continue;
                foreach (int i in l) { m.Normals[i] = new Vec3(x / len, y / len, z / len); changed++; }
            }
            return changed;
        }
    }

    [Serializable]
    public sealed class CreaseShadowOptions
    {
        /// <summary>0..1: how much of PartSolid's crease shading (Ao) goes into the colour.</summary>
        public float aoStrength = 1f;
        /// <summary>0..: darkening from the mesh's own cavities (0 off). Measured in units of the mean edge length.</summary>
        public float cavity = 0f;
        /// <summary>0..1: darkening where two bones' weights mix (a knee's inner fold); needs Weight1.</summary>
        public float joint = 0f;
        /// <summary>The darkest any vertex goes.</summary>
        public float floor = 0.35f;
        /// <summary>Shadow tint (multiplied in by the darkening): 1,1,1 is plain grey.</summary>
        public float tintR = 1f, tintG = 1f, tintB = 1f;
    }

    public static class CreaseShadow
    {
        /// <summary>Writes Colors (rgb = shade, a = 1). Existing Colors are multiplied, not replaced.</summary>
        public static void Bake(MeshData m, CreaseShadowOptions o = null)
        {
            if (o == null) o = new CreaseShadowOptions();
            int n = m.VertexCount;
            var shade = new double[n];
            for (int i = 0; i < n; i++) shade[i] = 1;
            if (m.Ao != null && o.aoStrength > 0) for (int i = 0; i < n; i++) shade[i] *= 1 - o.aoStrength * (1 - m.Ao[i]);
            if (o.cavity > 0 && m.Normals != null)
            {
                // mean of (neighbour - p) . n over the one-ring, over the mean edge length: positive where the vertex sits in a hollow
                var sum = new double[n]; var cnt = new int[n]; double elen = 0; int ecount = 0;
                var I = m.Indices; var P = m.Positions;
                for (int t = 0; t < I.Length; t += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int a = I[t + k], b = I[t + (k + 1) % 3];
                        Vec3 d = P[b] - P[a];
                        elen += d.Length; ecount++;
                        sum[a] += Vec3.Dot(d, m.Normals[a]); cnt[a]++;   // neighbour b above a's tangent plane: a is in a hollow
                        sum[b] -= Vec3.Dot(d, m.Normals[b]); cnt[b]++;   // and the same seen from b (each edge is visited from both triangles)
                    }
                double mean = ecount > 0 ? elen / ecount : 1; if (mean == 0) mean = 1;
                for (int i = 0; i < n; i++)
                {
                    if (cnt[i] == 0) continue;
                    double c = Math.Max(0, sum[i] / cnt[i] / mean);
                    shade[i] *= 1 - Math.Min(1, o.cavity * c);
                }
            }
            if (o.joint > 0 && m.Weight1 != null)
                for (int i = 0; i < n; i++) shade[i] *= 1 - o.joint * Math.Min(1, 2 * m.Weight1[i]) * 0.5;
            if (m.Colors == null) { m.Colors = new Vec4[n]; for (int i = 0; i < n; i++) m.Colors[i] = new Vec4(1, 1, 1, 1); }
            for (int i = 0; i < n; i++)
            {
                double s = Math.Max(o.floor, Math.Min(1, shade[i]));
                double dark = 1 - s;
                var c = m.Colors[i];
                // shade, tinted in proportion to how dark it is
                m.Colors[i] = new Vec4((float)(c.x * s * Lerp(1, o.tintR, dark)), (float)(c.y * s * Lerp(1, o.tintG, dark)), (float)(c.z * s * Lerp(1, o.tintB, dark)), c.w);
            }
        }

        static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
    }
}
