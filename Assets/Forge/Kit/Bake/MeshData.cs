// Forge.Kit.Bake: a baked mesh, engine-free. Kit/Unity/MeshDataUnity.cs turns it into a UnityEngine.Mesh.
//
// Channels (every per-vertex array has Positions.Length entries, or is null when absent):
//   Positions, Normals, Uvs, Indices     the usual
//   Spine      the spine parameter s (0 at the head end of the spine .. 1 at the tail; for a leg, 0 at the hip .. 1 at the tip)
//   Local2D    the vertex's 2D point in the drawing's (sheet's) own frame: what the web renderer uploads as (x, y) and rigs by
//   PartId     which kit part (or, for a leg, which bone) the vertex belongs to
//   Ao         crease shading from PartSolid (1 open .. 0.35 in a crease); Colors gets it baked in by CreaseShadow.Bake
//   Colors     vertex colour (rgb shade, a 1)
//   Skin       (SkinLeg only) Bone0/Bone1/Weight1 (Weight0 = 1 - Weight1), DetailNormals in the leg frame, DetailFade
using System;
using System.Collections.Generic;

namespace Forge.Kit.Bake
{
    [Serializable]
    public sealed class MeshData
    {
        public Vec3[] Positions;
        public Vec3[] Normals;
        public Vec2[] Uvs;
        public int[] Indices;

        public float[] Spine;
        public Vec2[] Local2D;
        public float[] PartId;

        public float[] Ao;
        public Vec4[] Colors;

        // skinning (SkinLeg): at most two bones per vertex
        public int[] Bone0;
        public int[] Bone1;
        public float[] Weight1;
        public Vec3[] DetailNormals;
        public float[] DetailFade;

        public int VertexCount { get { return Positions == null ? 0 : Positions.Length; } }
        public int TriangleCount { get { return Indices == null ? 0 : Indices.Length / 3; } }
        public bool NeedsUInt32 { get { return VertexCount > 65535; } }

        public void Bounds(out Vec3 min, out Vec3 max)
        {
            float x0 = float.PositiveInfinity, y0 = x0, z0 = x0, x1 = float.NegativeInfinity, y1 = x1, z1 = x1;
            foreach (var p in Positions)
            {
                if (p.x < x0) x0 = p.x; if (p.y < y0) y0 = p.y; if (p.z < z0) z0 = p.z;
                if (p.x > x1) x1 = p.x; if (p.y > y1) y1 = p.y; if (p.z > z1) z1 = p.z;
            }
            min = new Vec3(x0, y0, z0); max = new Vec3(x1, y1, z1);
        }

        /// <summary>Several meshes as one (indices offset; a channel missing from any input is filled with its neutral value).</summary>
        public static MeshData Combine(IList<MeshData> parts)
        {
            int nv = 0, ni = 0;
            bool hasN = false, hasUv = false, hasS = false, hasL = false, hasP = false, hasAo = false, hasC = false, hasSkin = false, hasDet = false;
            foreach (var m in parts)
            {
                nv += m.VertexCount; ni += m.Indices.Length;
                hasN |= m.Normals != null; hasUv |= m.Uvs != null; hasS |= m.Spine != null; hasL |= m.Local2D != null; hasP |= m.PartId != null;
                hasAo |= m.Ao != null; hasC |= m.Colors != null; hasSkin |= m.Bone0 != null; hasDet |= m.DetailNormals != null;
            }
            var o = new MeshData { Positions = new Vec3[nv], Indices = new int[ni] };
            if (hasN) o.Normals = new Vec3[nv];
            if (hasUv) o.Uvs = new Vec2[nv];
            if (hasS) o.Spine = new float[nv];
            if (hasL) o.Local2D = new Vec2[nv];
            if (hasP) o.PartId = new float[nv];
            if (hasAo) { o.Ao = new float[nv]; for (int i = 0; i < nv; i++) o.Ao[i] = 1; }
            if (hasC) { o.Colors = new Vec4[nv]; for (int i = 0; i < nv; i++) o.Colors[i] = new Vec4(1, 1, 1, 1); }
            if (hasSkin) { o.Bone0 = new int[nv]; o.Bone1 = new int[nv]; o.Weight1 = new float[nv]; }
            if (hasDet) { o.DetailNormals = new Vec3[nv]; o.DetailFade = new float[nv]; }
            int vo = 0, io = 0;
            foreach (var m in parts)
            {
                int n = m.VertexCount;
                Array.Copy(m.Positions, 0, o.Positions, vo, n);
                if (m.Normals != null) Array.Copy(m.Normals, 0, o.Normals, vo, n);
                if (m.Uvs != null) Array.Copy(m.Uvs, 0, o.Uvs, vo, n);
                if (m.Spine != null) Array.Copy(m.Spine, 0, o.Spine, vo, n);
                if (m.Local2D != null) Array.Copy(m.Local2D, 0, o.Local2D, vo, n);
                if (m.PartId != null) Array.Copy(m.PartId, 0, o.PartId, vo, n);
                if (m.Ao != null) Array.Copy(m.Ao, 0, o.Ao, vo, n);
                if (m.Colors != null) Array.Copy(m.Colors, 0, o.Colors, vo, n);
                if (m.Bone0 != null) { Array.Copy(m.Bone0, 0, o.Bone0, vo, n); Array.Copy(m.Bone1, 0, o.Bone1, vo, n); Array.Copy(m.Weight1, 0, o.Weight1, vo, n); }
                if (m.DetailNormals != null) { Array.Copy(m.DetailNormals, 0, o.DetailNormals, vo, n); Array.Copy(m.DetailFade, 0, o.DetailFade, vo, n); }
                for (int i = 0; i < m.Indices.Length; i++) o.Indices[io + i] = m.Indices[i] + vo;
                vo += n; io += m.Indices.Length;
            }
            return o;
        }
    }

    public static class MeshNormals
    {
        /// <summary>Area-weighted vertex normals of an indexed triangle mesh.</summary>
        public static Vec3[] Compute(Vec3[] P, int[] I)
        {
            var acc = new double[P.Length * 3];
            for (int t = 0; t < I.Length; t += 3)
            {
                Vec3 a = P[I[t]], b = P[I[t + 1]], c = P[I[t + 2]];
                double ux = (double)b.x - a.x, uy = (double)b.y - a.y, uz = (double)b.z - a.z, vx = (double)c.x - a.x, vy = (double)c.y - a.y, vz = (double)c.z - a.z;
                double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx;
                foreach (int k in new[] { I[t], I[t + 1], I[t + 2] }) { acc[k * 3] += x; acc[k * 3 + 1] += y; acc[k * 3 + 2] += z; }
            }
            var N = new Vec3[P.Length];
            for (int i = 0; i < P.Length; i++)
            {
                double l = Math.Sqrt(acc[i * 3] * acc[i * 3] + acc[i * 3 + 1] * acc[i * 3 + 1] + acc[i * 3 + 2] * acc[i * 3 + 2]); if (l == 0) l = 1;
                N[i] = new Vec3(acc[i * 3] / l, acc[i * 3 + 1] / l, acc[i * 3 + 2] / l);
            }
            return N;
        }

        /// <summary>skin-leg.js normals(): the same, accumulated in float32 as the JS's Float32Array does (keeps SkinLeg bit-close to the web).</summary>
        public static float[] ComputeF32(float[] P, int[] I, float[] o = null)
        {
            var N = o ?? new float[P.Length];
            for (int i = 0; i < N.Length; i++) N[i] = 0;
            for (int t = 0; t < I.Length; t += 3)
            {
                int a = I[t] * 3, b = I[t + 1] * 3, c = I[t + 2] * 3;
                double ux = (double)P[b] - P[a], uy = (double)P[b + 1] - P[a + 1], uz = (double)P[b + 2] - P[a + 2], vx = (double)P[c] - P[a], vy = (double)P[c + 1] - P[a + 1], vz = (double)P[c + 2] - P[a + 2];
                double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx;
                N[a] = (float)(N[a] + x); N[a + 1] = (float)(N[a + 1] + y); N[a + 2] = (float)(N[a + 2] + z);
                N[b] = (float)(N[b] + x); N[b + 1] = (float)(N[b + 1] + y); N[b + 2] = (float)(N[b + 2] + z);
                N[c] = (float)(N[c] + x); N[c + 1] = (float)(N[c + 1] + y); N[c + 2] = (float)(N[c + 2] + z);
            }
            for (int i = 0; i < N.Length; i += 3)
            {
                double l = JsMath.Hypot(N[i], N[i + 1], N[i + 2]); if (l == 0) l = 1;
                N[i] = (float)(N[i] / l); N[i + 1] = (float)(N[i + 1] / l); N[i + 2] = (float)(N[i + 2] / l);
            }
            return N;
        }
    }

    /// <summary>How a part's drawing maps to the spine parameter s: s = (dot(sheetPoint - origin, axis)) / length.</summary>
    [Serializable]
    public struct SpineMap
    {
        public double originX, originY, axisX, axisY, length;
        /// <summary>The tank's body runs down the sheet: s from the top of a box (minY) to its bottom.</summary>
        public static SpineMap DownSheet(double minY, double length) { return new SpineMap { originX = 0, originY = minY, axisX = 0, axisY = 1, length = length }; }
        public double S(double x, double y)
        {
            double l = length == 0 ? 1 : length;
            return ((x - originX) * axisX + (y - originY) * axisY) / l;
        }
    }

    public static class SolidMesh
    {
        /// <summary>
        /// A PartSolid result as MeshData: positions as built (y up, z off the drawing's plane), outward normals (area weighted, turned away from
        /// the drawing's plane as the tank's computeCore does), uv = the drawing point over the part's box (v up), Local2D = the drawing point in
        /// sheet units (cx + x, cy - y), Spine from spine (default: down the part's own box), PartId, Ao, and Colors left null (CreaseShadow.Bake).
        /// </summary>
        public static MeshData ToMeshData(SolidResult r, float partId = 0, SpineMap? spine = null)
        {
            int n = r.positions.Length / 3;
            var m = new MeshData { Positions = new Vec3[n], Uvs = new Vec2[n], Local2D = new Vec2[n], Spine = new float[n], PartId = new float[n], Ao = new float[n], Indices = (int[])r.indices.Clone() };
            var sp = spine ?? SpineMap.DownSheet(r.box.y, r.box.h);
            double bw = r.box.w == 0 ? 1 : r.box.w, bh = r.box.h == 0 ? 1 : r.box.h;
            for (int i = 0; i < n; i++)
            {
                float x = r.positions[i * 3], y = r.positions[i * 3 + 1], z = r.positions[i * 3 + 2];
                m.Positions[i] = new Vec3(x, y, z);
                double sx = r.cx + x, sy = r.cy - y;
                m.Local2D[i] = new Vec2(sx, sy);
                m.Uvs[i] = new Vec2((sx - r.box.x) / bw, 1 - (sy - r.box.y) / bh);
                m.Spine[i] = (float)sp.S(sx, sy);
                m.PartId[i] = partId;
                m.Ao[i] = r.ao.Length == n ? r.ao[i] : 1f;
            }
            var N = MeshNormals.Compute(m.Positions, m.Indices);
            for (int i = 0; i < n; i++) if (N[i].z * m.Positions[i].z < 0) N[i] = new Vec3(-N[i].x, -N[i].y, -N[i].z);
            m.Normals = N;
            return m;
        }
    }
}
