// Forge.Spire: a stood tower (Forge.Spire.Logic SpireDef: the lists the web uploads) as Unity meshes, in the layouts the Forge/Spire*
// shaders read.
//
//   body     the lathed body: POSITION, NORMAL, TEXCOORD0 (metres up its wall, the wall's height)
//   solids   kit parts made solid: POSITION, NORMAL, TEXCOORD0 (ao, thickness, join, section), TEXCOORD1 (the normal of what it stands on)
//   lines    every segment a quad of four vertices (the web draws GL lines; Unity has no wide lines, so the shader widens the quad on
//            screen): POSITION this end, TEXCOORD0 (the other end, side -1 | +1), TEXCOORD1.x (+1 on the first end | -1 on the second),
//            TEXCOORD2 (the line's colour, its weight)
//
// Positions are in the tower's own space, metres. A mesh's own bounds mean nothing: SpireTowerGpu gives each draw the tower's bounds.
// SpireSoup gathers ranges of a SpireDef's arrays into one mesh: the parts of a tower that do not repeat, or one ornament that does.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Spire
{
    public static class SpireMeshes
    {
        static Mesh New(string name, int vertices)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.indexFormat = vertices > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            return m;
        }
        static void Finish(Mesh m, int[] idx)
        {
            m.SetIndices(idx, MeshTopology.Triangles, 0, false);
            m.bounds = new Bounds(Vector3.zero, new Vector3(4000f, 4000f, 4000f));
            m.UploadMeshData(true);
        }

        /// <summary>The lathed body. null when there is none.</summary>
        public static Mesh Body(SpireBody b, string name)
        {
            int n = b.positions.Length / 3; if (n == 0 || b.indices.Length == 0) return null;
            var pos = new Vector3[n]; var nrm = new Vector3[n]; var wall = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                pos[i] = new Vector3(b.positions[i * 3], b.positions[i * 3 + 1], b.positions[i * 3 + 2]);
                nrm[i] = new Vector3(b.normals[i * 3], b.normals[i * 3 + 1], b.normals[i * 3 + 2]);
                wall[i] = new Vector4(b.uv[i * 2], b.uv[i * 2 + 1], 0f, 0f);
            }
            var m = New(name, n);
            m.SetVertices(pos); m.SetNormals(nrm); m.SetUVs(0, wall);
            Finish(m, b.indices);
            return m;
        }

        /// <summary>A flat disc on the ground (y a little under 0, so a terrace's foot is not fought over), facing up.</summary>
        public static Mesh Ground(float radius, string name)
        {
            const int seg = 64;
            var pos = new Vector3[seg + 1]; var nrm = new Vector3[seg + 1]; var wall = new Vector4[seg + 1]; var idx = new int[seg * 3];
            pos[0] = new Vector3(0f, -0.02f, 0f); nrm[0] = new Vector3(0f, 1f, 0f);
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                pos[i + 1] = new Vector3(Mathf.Sin(a) * radius, -0.02f, Mathf.Cos(a) * radius); nrm[i + 1] = new Vector3(0f, 1f, 0f);
                idx[i * 3] = 0; idx[i * 3 + 1] = i + 1; idx[i * 3 + 2] = (i + 1) % seg + 1;
            }
            var m = New(name, pos.Length);
            m.SetVertices(pos); m.SetNormals(nrm); m.SetUVs(0, wall);
            Finish(m, idx);
            return m;
        }
    }

    /// <summary>Solid triangles gathered from ranges of a SpireSolidMesh.</summary>
    public sealed class SpireSolidSoup
    {
        readonly List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>(); readonly List<Vector4> misc = new List<Vector4>(), blend = new List<Vector4>(); readonly List<int> idx = new List<int>();
        public int Triangles { get { return idx.Count / 3; } }
        public int Vertices { get { return pos.Count; } }

        public void Add(SpireSolidMesh m, int vertexStart, int vertexCount, int indexStart, int indexCount)
        {
            int bas = pos.Count - vertexStart;
            for (int v = vertexStart; v < vertexStart + vertexCount; v++)
            {
                pos.Add(new Vector3(m.positions[v * 3], m.positions[v * 3 + 1], m.positions[v * 3 + 2]));
                nrm.Add(new Vector3(m.normals[v * 3], m.normals[v * 3 + 1], m.normals[v * 3 + 2]));
                misc.Add(new Vector4(m.ao[v], m.thin[v], m.join[v], m.sec[v]));
                blend.Add(new Vector4(m.blend[v * 3], m.blend[v * 3 + 1], m.blend[v * 3 + 2], 0f));
            }
            for (int i = indexStart; i < indexStart + indexCount; i++) idx.Add(m.indices[i] + bas);
        }

        public Mesh ToMesh(string name)
        {
            if (pos.Count == 0 || idx.Count == 0) return null;
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.SetVertices(pos.ToArray()); m.SetNormals(nrm.ToArray()); m.SetUVs(0, misc.ToArray()); m.SetUVs(1, blend.ToArray());
            m.SetIndices(idx.ToArray(), MeshTopology.Triangles, 0, false);
            m.bounds = new Bounds(Vector3.zero, new Vector3(4000f, 4000f, 4000f));
            m.UploadMeshData(true);
            return m;
        }
    }

    /// <summary>Line segments gathered from ranges of segment lists (6 numbers a segment), each made a quad.</summary>
    public sealed class SpireLineSoup
    {
        readonly List<Vector3> pos = new List<Vector3>(); readonly List<Vector4> other = new List<Vector4>(), dir = new List<Vector4>(), col = new List<Vector4>(); readonly List<int> idx = new List<int>();
        public int Segments { get { return pos.Count / 4; } }

        void Quad(Vector3 a, Vector3 b, Vector4 ca, Vector4 cb)
        {
            int v = pos.Count;
            pos.Add(a); pos.Add(a); pos.Add(b); pos.Add(b);
            other.Add(new Vector4(b.x, b.y, b.z, -1f)); other.Add(new Vector4(b.x, b.y, b.z, 1f)); other.Add(new Vector4(a.x, a.y, a.z, -1f)); other.Add(new Vector4(a.x, a.y, a.z, 1f));
            var first = new Vector4(1f, 0f, 0f, 0f); var second = new Vector4(-1f, 0f, 0f, 0f);
            dir.Add(first); dir.Add(first); dir.Add(second); dir.Add(second);
            col.Add(ca); col.Add(ca); col.Add(cb); col.Add(cb);
            idx.Add(v); idx.Add(v + 1); idx.Add(v + 2); idx.Add(v + 2); idx.Add(v + 1); idx.Add(v + 3);
        }

        /// <summary>Segments [start, start + count) of P, with their colours from C (r, g, b a point) and one weight.</summary>
        public void Add(float[] P, float[] C, int start, int count, float weight)
        {
            for (int s = start; s < start + count; s++)
            {
                int a = s * 6;
                Quad(new Vector3(P[a], P[a + 1], P[a + 2]), new Vector3(P[a + 3], P[a + 4], P[a + 5]), new Vector4(C[a], C[a + 1], C[a + 2], weight), new Vector4(C[a + 3], C[a + 4], C[a + 5], weight));
            }
        }
        /// <summary>Segments [start, start + count) of P, all one colour.</summary>
        public void Add(float[] P, int start, int count, Vector4 colour)
        {
            for (int s = start; s < start + count; s++)
            {
                int a = s * 6;
                Quad(new Vector3(P[a], P[a + 1], P[a + 2]), new Vector3(P[a + 3], P[a + 4], P[a + 5]), colour, colour);
            }
        }

        public Mesh ToMesh(string name)
        {
            if (pos.Count == 0) return null;
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.SetVertices(pos.ToArray()); m.SetUVs(0, other.ToArray()); m.SetUVs(1, dir.ToArray()); m.SetUVs(2, col.ToArray());
            m.SetIndices(idx.ToArray(), MeshTopology.Triangles, 0, false);
            m.bounds = new Bounds(Vector3.zero, new Vector3(4000f, 4000f, 4000f));
            m.UploadMeshData(true);
            return m;
        }
    }
}
