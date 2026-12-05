// Forge.Kit (Unity side): turning the engine-free bake (Forge.Kit.Bake.MeshData) into a UnityEngine.Mesh.
// Part of the Forge.Kit assembly, which must reference Forge.Kit.Bake.
//
// Vertex layout written:
//   POSITION, NORMAL, COLOR (if baked: CreaseShadow), TEXCOORD0 = uv
//   TEXCOORD1 = (spine s, ao)            ao is PartSolid's crease shading (1 when absent)
//   TEXCOORD2 = (local 2D x, local 2D y) the vertex's point in the drawing's sheet frame
//   TEXCOORD3 = (part id, 0)
//   TANGENT   = (detail normal xyz, detail fade) for SkinLeg meshes when detailInTangents (skinned with the mesh; a custom shader re-blends)
//   bone weights (SkinLeg): Bone0 at 1 - Weight1, Bone1 at Weight1
// Index format is UInt32 when there are more than 65535 vertices.
//
// Axes: the bake is y up with the drawing's front face toward +z. Unity's default camera looks toward +z, so it sees the back face
// (the drawing reads the right way round there too). flipZ negates z (front toward -z, facing the default camera) and reverses the winding
// so faces stay outward.
using System.Collections.Generic;
using Forge.Kit.Bake;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Kit.Adapters   // not Forge.Kit.Unity: a namespace called Unity inside Forge.Kit would shadow Unity.Mathematics / Unity.Collections for every file in Forge.Kit
{
    public static class MeshDataUnity
    {
        public struct Options
        {
            public bool flipZ;
            /// <summary>Write SkinLeg detail normals into TANGENT (xyz, w = fade). Off: tangents are left empty.</summary>
            public bool detailInTangents;
            /// <summary>Uniform scale applied to positions (drawing units to metres, say).</summary>
            public float scale;
            public static Options Default { get { return new Options { flipZ = false, detailInTangents = true, scale = 1f }; } }
        }

        public static Mesh ToMesh(MeshData m, Mesh mesh = null) { return ToMesh(m, Options.Default, mesh); }

        public static Mesh ToMesh(MeshData m, Options o, Mesh mesh = null)
        {
            if (mesh == null) mesh = new Mesh { name = "Forge Kit Bake" };
            mesh.Clear();
            int n = m.VertexCount;
            float zs = o.flipZ ? -1f : 1f, sc = o.scale == 0 ? 1f : o.scale;
            mesh.indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;

            var v = new Vector3[n];
            for (int i = 0; i < n; i++) { var p = m.Positions[i]; v[i] = new Vector3(p.x * sc, p.y * sc, p.z * sc * zs); }
            mesh.SetVertices(v);

            if (m.Normals != null)
            {
                var nr = new Vector3[n];
                for (int i = 0; i < n; i++) { var q = m.Normals[i]; nr[i] = new Vector3(q.x, q.y, q.z * zs); }
                mesh.SetNormals(nr);
            }
            if (m.Uvs != null)
            {
                var uv = new Vector2[n];
                for (int i = 0; i < n; i++) uv[i] = new Vector2(m.Uvs[i].x, m.Uvs[i].y);
                mesh.SetUVs(0, uv);
            }
            if (m.Spine != null || m.Ao != null)
            {
                var u1 = new Vector2[n];
                for (int i = 0; i < n; i++) u1[i] = new Vector2(m.Spine != null ? m.Spine[i] : 0f, m.Ao != null ? m.Ao[i] : 1f);
                mesh.SetUVs(1, u1);
            }
            if (m.Local2D != null)
            {
                var u2 = new Vector2[n];
                for (int i = 0; i < n; i++) u2[i] = new Vector2(m.Local2D[i].x, m.Local2D[i].y);
                mesh.SetUVs(2, u2);
            }
            if (m.PartId != null)
            {
                var u3 = new Vector2[n];
                for (int i = 0; i < n; i++) u3[i] = new Vector2(m.PartId[i], 0f);
                mesh.SetUVs(3, u3);
            }
            if (m.Colors != null)
            {
                var c = new Color[n];
                for (int i = 0; i < n; i++) { var q = m.Colors[i]; c[i] = new Color(q.x, q.y, q.z, q.w); }
                mesh.SetColors(c);
            }
            if (o.detailInTangents && m.DetailNormals != null)
            {
                var t = new Vector4[n];
                for (int i = 0; i < n; i++) { var q = m.DetailNormals[i]; t[i] = new Vector4(q.x, q.y, q.z * zs, m.DetailFade != null ? m.DetailFade[i] : 1f); }
                mesh.SetTangents(t);
            }
            if (m.Bone0 != null)
            {
                var bw = new BoneWeight[n];
                for (int i = 0; i < n; i++)
                {
                    float w1 = m.Weight1[i];
                    if (m.Bone1[i] == m.Bone0[i] || w1 <= 0) bw[i] = new BoneWeight { boneIndex0 = m.Bone0[i], weight0 = 1f };
                    else bw[i] = new BoneWeight { boneIndex0 = m.Bone0[i], weight0 = 1f - w1, boneIndex1 = m.Bone1[i], weight1 = w1 };
                }
                mesh.boneWeights = bw;
            }

            var idx = m.Indices;
            if (o.flipZ)
            {
                idx = (int[])idx.Clone();
                for (int i = 0; i + 2 < idx.Length; i += 3) { int t = idx[i + 1]; idx[i + 1] = idx[i + 2]; idx[i + 2] = t; }
            }
            mesh.SetIndices(idx, MeshTopology.Triangles, 0, true);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>SkinLeg bind poses: bone b's rest origin is (starts[b], 0, 0) in the leg frame, axes identity (scaled with the mesh).</summary>
        public static Matrix4x4[] SkinLegBindPoses(SkinLegBake B, float scale = 1f)
        {
            var o = new Matrix4x4[B.starts.Length];
            for (int b = 0; b < o.Length; b++) o[b] = Matrix4x4.Translate(new Vector3(-(float)B.starts[b] * scale, 0f, 0f));
            return o;
        }

        /// <summary>
        /// The matrix that takes a leg-frame point (relative to its bone's start) to the posed position, exactly as SkinLeg.Pose places it:
        /// columns d * ks, p * k, n * k and the joint. The frame is not orthonormal in general (the leg's plane is tilted), so use it in a
        /// custom skinning shader or compute pass; a Transform hierarchy can only approximate it.
        /// </summary>
        public static Matrix4x4 BoneMatrix(BoneFrame f)
        {
            var m = new Matrix4x4();
            m.SetColumn(0, new Vector4((float)(f.dx * f.ks), (float)(f.dy * f.ks), (float)(f.dz * f.ks), 0f));
            m.SetColumn(1, new Vector4((float)(f.px * f.k), (float)(f.py * f.k), (float)(f.pz * f.k), 0f));
            m.SetColumn(2, new Vector4((float)(f.nx * f.k), (float)(f.ny * f.k), (float)(f.nz * f.k), 0f));
            m.SetColumn(3, new Vector4((float)f.ax, (float)f.ay, (float)f.az, 1f));
            return m;
        }

        /// <summary>
        /// The CPU path, as the web draws a leg: SkinLeg.Pose fills positions and normals, written into a dynamic mesh made once by ToMesh
        /// from SkinLeg.ToMeshData. pos and nrm are reused between frames.
        /// </summary>
        public static void ApplyPose(Mesh mesh, SkinLegBake B, Limb limb, LegDef leg, ref float[] pos, ref float[] nrm, ref Vector3[] vbuf, ref Vector3[] nbuf)
        {
            SkinLeg.Pose(B, limb, leg, ref pos, ref nrm);
            int n = B.n;
            if (vbuf == null || vbuf.Length != n) vbuf = new Vector3[n];
            if (nbuf == null || nbuf.Length != n) nbuf = new Vector3[n];
            for (int i = 0; i < n; i++) { vbuf[i] = new Vector3(pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2]); nbuf[i] = new Vector3(nrm[i * 3], nrm[i * 3 + 1], nrm[i * 3 + 2]); }
            mesh.MarkDynamic();
            mesh.SetVertices(vbuf);
            mesh.SetNormals(nbuf);
            mesh.RecalculateBounds();
        }
    }
}
