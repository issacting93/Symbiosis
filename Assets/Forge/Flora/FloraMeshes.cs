// Forge.Flora: a recipe's geometry (Forge.Flora.Logic FloraGeometry: the lists the web uploads) as Unity meshes, in the layouts the
// Forge/Flora* shaders read. Three meshes a level of detail:
//
//   lines   every segment a quad of four vertices (the web draws GL lines; Unity has no wide lines, so the shader widens the quad on
//           screen to a width in pixels, as the creature lines are widened)
//             POSITION this end, NORMAL its flutter, TEXCOORD0 (phase, born, leaf, side -1 | +1),
//             TEXCOORD1 (the other end, +1 on the first end | -1 on the second), TEXCOORD2 (the other end's flutter)
//   fills   the closed leaves as triangles, same layout, side 0
//   tubes   the thick limbs: POSITION the limb's centre, NORMAL the offset out to the vertex (direction x thickness), TEXCOORD0.x born
//
// Positions are in thousandths of the plant's height (across, back, up); the shader stands the plant. A mesh's own bounds mean
// nothing: FloraField gives each draw the field's bounds.
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Flora
{
    public static class FloraMeshes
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

        /// <summary>Line segments (9 numbers a vertex, two vertices a segment) as quads. null when there are none.</summary>
        public static Mesh Lines(float[] L, string name)
        {
            int segs = L.Length / 18; if (segs == 0) return null;
            var pos = new Vector3[segs * 4]; var flut = new Vector3[segs * 4]; var misc = new Vector4[segs * 4]; var other = new Vector4[segs * 4]; var oflut = new Vector4[segs * 4]; var idx = new int[segs * 6];
            for (int s = 0; s < segs; s++)
            {
                int a = s * 18, b = a + 9, v = s * 4;
                var pa = new Vector3(L[a], L[a + 1], L[a + 2]); var fa = new Vector3(L[a + 3], L[a + 4], L[a + 5]);
                var pb = new Vector3(L[b], L[b + 1], L[b + 2]); var fb = new Vector3(L[b + 3], L[b + 4], L[b + 5]);
                pos[v] = pa; pos[v + 1] = pa; pos[v + 2] = pb; pos[v + 3] = pb;
                flut[v] = fa; flut[v + 1] = fa; flut[v + 2] = fb; flut[v + 3] = fb;
                misc[v] = new Vector4(L[a + 6], L[a + 7], L[a + 8], -1f); misc[v + 1] = new Vector4(L[a + 6], L[a + 7], L[a + 8], 1f);
                misc[v + 2] = new Vector4(L[b + 6], L[b + 7], L[b + 8], -1f); misc[v + 3] = new Vector4(L[b + 6], L[b + 7], L[b + 8], 1f);
                other[v] = other[v + 1] = new Vector4(pb.x, pb.y, pb.z, 1f); other[v + 2] = other[v + 3] = new Vector4(pa.x, pa.y, pa.z, -1f);
                oflut[v] = oflut[v + 1] = new Vector4(fb.x, fb.y, fb.z, 0f); oflut[v + 2] = oflut[v + 3] = new Vector4(fa.x, fa.y, fa.z, 0f);
                int i = s * 6; idx[i] = v; idx[i + 1] = v + 1; idx[i + 2] = v + 2; idx[i + 3] = v + 2; idx[i + 4] = v + 1; idx[i + 5] = v + 3;
            }
            var m = New(name, pos.Length);
            m.SetVertices(pos); m.SetNormals(flut); m.SetUVs(0, misc); m.SetUVs(1, other); m.SetUVs(2, oflut);
            Finish(m, idx);
            return m;
        }

        /// <summary>Filled leaves (9 numbers a vertex, three vertices a triangle). null when there are none.</summary>
        public static Mesh Fills(float[] T, string name)
        {
            int n = T.Length / 9; if (n == 0) return null;
            var pos = new Vector3[n]; var flut = new Vector3[n]; var misc = new Vector4[n]; var other = new Vector4[n]; var oflut = new Vector4[n]; var idx = new int[n];
            for (int v = 0; v < n; v++)
            {
                int a = v * 9;
                pos[v] = new Vector3(T[a], T[a + 1], T[a + 2]); flut[v] = new Vector3(T[a + 3], T[a + 4], T[a + 5]); misc[v] = new Vector4(T[a + 6], T[a + 7], T[a + 8], 0f);
                other[v] = new Vector4(T[a], T[a + 1], T[a + 2], 1f); oflut[v] = new Vector4(T[a + 3], T[a + 4], T[a + 5], 0f); idx[v] = v;
            }
            var m = New(name, n);
            m.SetVertices(pos); m.SetNormals(flut); m.SetUVs(0, misc); m.SetUVs(1, other); m.SetUVs(2, oflut);
            Finish(m, idx);
            return m;
        }

        /// <summary>Tubes (7 numbers a vertex: centre, offset, born) with their triangles. null when there are none.</summary>
        public static Mesh Tubes(float[] T, int[] triangles, string name)
        {
            int n = T.Length / 7; if (n == 0 || triangles.Length == 0) return null;
            var cen = new Vector3[n]; var off = new Vector3[n]; var misc = new Vector4[n];
            for (int v = 0; v < n; v++) { int a = v * 7; cen[v] = new Vector3(T[a], T[a + 1], T[a + 2]); off[v] = new Vector3(T[a + 3], T[a + 4], T[a + 5]); misc[v] = new Vector4(T[a + 6], 0f, 0f, 0f); }
            var m = New(name, n);
            m.SetVertices(cen); m.SetNormals(off); m.SetUVs(0, misc);
            Finish(m, triangles);
            return m;
        }
    }
}
