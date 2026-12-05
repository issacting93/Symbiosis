// Forge.Walkers (Unity side): a built walker as meshes for Forge/WalkerCore and Forge/WalkerLines, and which bone is which.
//
// Bones, in the order the bone buffer holds them (two matrices each, see WalkerSkin):
//   0 .. pieces - 1        one per body piece (skel.segs[i])
//   limbBone0[l] + b       bone b of skeleton limb l (legs and wings alike), for every limb
//   worldBone              no bone: the walker's own space (CPU-posed legs, the floor's grid)
//
// Meshes (vertex layouts in the two shaders' headers):
//   pieces    the body pieces' solids
//   legs      every leg's solid in its rest pose, skinned in the vertex shader
//   legsCpu   the same triangles, with positions and normals written every frame by SkinLeg.Pose (the web's own path; a debugging switch)
//   lines     the pieces' drawings and the limbs' cut blades, four vertices a segment
using System;
using System.Collections.Generic;
using Forge.Kit.Bake;
using Forge.Motion;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Walkers
{
    public sealed class WalkerMeshes
    {
        public Mesh pieces, legs, legsCpu, lines;
        public int pieceCount, boneCount, worldBone;
        /// <summary>Per skeleton limb: its first bone, its drawing (null: none), where each of its bones starts along the drawing.</summary>
        public int[] limbBone0;
        public LimbDrawing[] limbArt;
        public double[][] limbStarts;
        /// <summary>Per skeleton limb: its leg's bake (null: not a leg, or it could not be made solid) and where its vertices start in the legs meshes.</summary>
        public SkinLegBake[] limbBake;
        public int[] limbVert0;
        public int pieceVerts, pieceTris, legVerts, legTris, lineSegments;

        // the CPU path's scratch
        Vector3[] cpuPos, cpuNrm;
        float[][] posePos, poseNrm;
        Limb[] poseLimb;
        LegDef[] poseLeg;

        static readonly Bounds Huge = new Bounds(Vector3.zero, new Vector3(1e6f, 1e6f, 1e6f));   // culling goes by RenderParams.worldBounds

        /// <param name="bodyLength">The body's own length (CreatureBody.len0): the patterns' unit, as on the web (qk = 1 / len0).</param>
        /// <param name="thin">Merge runs of the pieces' line segments shorter than this (world units; the Specimen page: 0.005). 0: as drawn.</param>
        public static WalkerMeshes Build(WalkerRig rig, Skeleton skel, WalkerSolids solids, SkinLegBake[][] bakes, double bodyLength, double thin)
        {
            var def = rig.def; var m = new WalkerMeshes();
            int ns = def.segs.Count, nl = skel.limbs.Length;
            double qk = 1 / Math.Max(1e-6, bodyLength);

            // ---- bones ----
            m.pieceCount = ns; int nb = ns;
            m.limbBone0 = new int[nl]; m.limbArt = new LimbDrawing[nl]; m.limbStarts = new double[nl][]; m.limbBake = new SkinLegBake[nl]; m.limbVert0 = new int[nl];
            for (int l = 0; l < nl; l++)
            {
                var L = skel.limbs[l]; m.limbBone0[l] = nb; nb += L.jointCount - 1;
                var arts = L.kind == LimbKind.Leg ? rig.legs[L.seg] : rig.wings[L.seg];
                var A = L.src >= 0 && L.src < arts.Length ? arts[L.src] : null;
                if (A != null && (A.cut == null || A.fracs.Length != L.jointCount - 1)) A = null;
                m.limbArt[l] = A;
                if (A != null) m.limbStarts[l] = A.cut.Starts();
                if (A != null && L.kind == LimbKind.Leg && bakes != null) m.limbBake[l] = bakes[L.seg][L.src];
            }
            m.worldBone = nb; m.boneCount = nb + 1;

            // ---- body pieces ----
            if (solids != null)
            {
                var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var skin = new List<Vector4>(); var rest = new List<Vector4>(); var idx = new List<int>();
                for (int si = 0; si < ns; si++)
                {
                    var s = solids.segs[si]; if (s == null) continue;
                    int v0 = pos.Count, n = s.Verts;
                    for (int i = 0; i < n; i++)
                    {
                        float x = s.pos[i * 3], y = s.pos[i * 3 + 1], z = s.pos[i * 3 + 2];
                        pos.Add(new Vector3(x, y, z)); nrm.Add(new Vector3(s.nrm[i * 3], s.nrm[i * 3 + 1], s.nrm[i * 3 + 2]));
                        skin.Add(new Vector4(si, si, 0f, 0f));
                        rest.Add(new Vector4((float)(x * qk), (float)(z * qk), (float)(y * qk), 1f));   // web vP3 = (x, z, y) * qk; vQ = (|x|, z) * qk
                    }
                    for (int i = 0; i < s.idx.Length; i++) idx.Add(s.idx[i] + v0);
                }
                if (pos.Count > 0)
                {
                    m.pieces = NewMesh("Walker pieces", pos.Count);
                    m.pieces.SetVertices(pos); m.pieces.SetNormals(nrm); m.pieces.SetUVs(0, skin); m.pieces.SetUVs(1, rest);
                    m.pieces.SetTangents(new Vector4[pos.Count]);
                    Finish(m.pieces, idx, MeshTopology.Triangles);
                    m.pieceVerts = pos.Count; m.pieceTris = idx.Count / 3;
                }
            }

            // ---- legs ----
            {
                var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var tan = new List<Vector4>(); var skin = new List<Vector4>(); var rest = new List<Vector4>(); var idx = new List<int>();
                var restN = new Dictionary<SkinLegBake, float[]>(); var slopes = new Dictionary<SkinLegBake, float[]>();
                for (int l = 0; l < nl; l++)
                {
                    var B = m.limbBake[l]; if (B == null) continue;
                    var A = m.limbArt[l]; int b0 = m.limbBone0[l], nbl = A.fracs.Length, v0 = pos.Count;
                    m.limbVert0[l] = v0;
                    float[] rn, dw;
                    if (!restN.TryGetValue(B, out rn)) { rn = WalkerSkin.RestNormals(B); restN[B] = rn; dw = WalkerSkin.WeightSlopes(B); slopes[B] = dw; } else dw = slopes[B];
                    double kq = (A.len / B.L) * qk;   // drawing units to body lengths
                    for (int i = 0; i < B.n; i++)
                    {
                        float t = B.rec[i * 3], v = B.rec[i * 3 + 1], h = B.rec[i * 3 + 2], w = B.w[i];
                        int bb0 = Mathf.Clamp(B.b0[i], 0, nbl - 1), bb1 = Mathf.Clamp(B.b1[i], 0, nbl - 1);
                        pos.Add(new Vector3(t, v, h)); nrm.Add(new Vector3(rn[i * 3], rn[i * 3 + 1], rn[i * 3 + 2]));
                        tan.Add(new Vector4(B.dn[i * 3], B.dn[i * 3 + 1], B.dn[i * 3 + 2], (float)(B.detail * (1 - 2 * (double)w))));
                        skin.Add(new Vector4(b0 + bb0, b0 + bb1, bb1 == bb0 ? 0f : w, bb1 == bb0 ? 0f : dw[i]));
                        // the web reads a leg's pattern from where it is in the world, so the pattern slides through a moving leg; here it stays on the leg
                        rest.Add(new Vector4((float)(v * kq), (float)(t * kq), (float)(h * kq), 1f));
                    }
                    for (int i = 0; i < B.I.Length; i++) idx.Add(B.I[i] + v0);
                }
                if (pos.Count > 0)
                {
                    m.legs = NewMesh("Walker legs", pos.Count);
                    m.legs.SetVertices(pos); m.legs.SetNormals(nrm); m.legs.SetTangents(tan); m.legs.SetUVs(0, skin); m.legs.SetUVs(1, rest);
                    Finish(m.legs, idx, MeshTopology.Triangles);
                    m.legVerts = pos.Count; m.legTris = idx.Count / 3;

                    // the CPU-posed twin: same triangles and pattern coordinates, no bones (the world bone), no detail blend (Pose has done it)
                    m.legsCpu = NewMesh("Walker legs (CPU)", pos.Count);
                    m.legsCpu.MarkDynamic();
                    var skinW = new Vector4[pos.Count]; for (int i = 0; i < skinW.Length; i++) skinW[i] = new Vector4(m.worldBone, m.worldBone, 0f, 0f);
                    m.legsCpu.SetVertices(pos); m.legsCpu.SetNormals(nrm); m.legsCpu.SetTangents(new Vector4[pos.Count]); m.legsCpu.SetUVs(0, skinW); m.legsCpu.SetUVs(1, rest);
                    Finish(m.legsCpu, idx, MeshTopology.Triangles);
                    m.cpuPos = new Vector3[pos.Count]; m.cpuNrm = new Vector3[pos.Count];
                    m.posePos = new float[nl][]; m.poseNrm = new float[nl][]; m.poseLimb = new Limb[nl]; m.poseLeg = new LegDef[nl];
                }
            }

            // ---- lines ----
            {
                var pos = new List<Vector3>(); var other = new List<Vector3>(); var skin = new List<Vector4>(); var idx = new List<int>();
                for (int si = 0; si < ns; si++)
                {
                    var P = WalkerLineArt.Thin(WalkerLineArt.Piece(rig, si), thin);
                    for (int i = 0; i + 5 < P.Length; i += 6) Segment(pos, other, skin, idx, new Vector3(P[i], P[i + 1], P[i + 2]), new Vector3(P[i + 3], P[i + 4], P[i + 5]), si);
                }
                for (int l = 0; l < nl; l++)
                {
                    var A = m.limbArt[l]; if (A == null) continue;
                    var st = m.limbStarts[l];
                    for (int b = 0; b < A.cut.bones.Length && b < st.Length; b++)
                    {
                        var sg = A.cut.bones[b]; int bone = m.limbBone0[l] + b;
                        for (int q = 0; q + 3 < sg.Length; q += 4)
                            Segment(pos, other, skin, idx, new Vector3((float)(st[b] + sg[q]), (float)sg[q + 1], 0f), new Vector3((float)(st[b] + sg[q + 2]), (float)sg[q + 3], 0f), bone);
                    }
                }
                if (pos.Count > 0)
                {
                    m.lines = NewMesh("Walker lines", pos.Count);
                    m.lines.SetVertices(pos); m.lines.SetNormals(other); m.lines.SetUVs(0, skin);
                    Finish(m.lines, idx, MeshTopology.Triangles);
                    m.lineSegments = pos.Count / 4;
                }
            }
            return m;
        }

        /// <summary>A mesh of line segments that ride one bone (the floor's grid, the tower): x, y, z, x, y, z per segment.</summary>
        public static Mesh LineMesh(string name, List<float> segments, int bone)
        {
            var pos = new List<Vector3>(); var other = new List<Vector3>(); var skin = new List<Vector4>(); var idx = new List<int>();
            for (int i = 0; i + 5 < segments.Count; i += 6)
                Segment(pos, other, skin, idx, new Vector3(segments[i], segments[i + 1], segments[i + 2]), new Vector3(segments[i + 3], segments[i + 4], segments[i + 5]), bone);
            if (pos.Count == 0) return null;
            var mesh = NewMesh(name, pos.Count);
            mesh.SetVertices(pos); mesh.SetNormals(other); mesh.SetUVs(0, skin);
            Finish(mesh, idx, MeshTopology.Triangles);
            return mesh;
        }

        /// <summary>
        /// The same, into a mesh that is kept and refilled (lines that change every frame: the bones overlay). Pass null the first time.
        /// Returns the mesh, or null when there are no segments (a mesh passed in is then left as it was).
        /// </summary>
        public static Mesh FillLineMesh(Mesh mesh, string name, List<float> segments, int bone)
        {
            var pos = new List<Vector3>(); var other = new List<Vector3>(); var skin = new List<Vector4>(); var idx = new List<int>();
            for (int i = 0; i + 5 < segments.Count; i += 6)
                Segment(pos, other, skin, idx, new Vector3(segments[i], segments[i + 1], segments[i + 2]), new Vector3(segments[i + 3], segments[i + 4], segments[i + 5]), bone);
            if (pos.Count == 0) return null;
            if (mesh == null) { mesh = NewMesh(name, pos.Count); mesh.MarkDynamic(); }
            else { mesh.Clear(); mesh.indexFormat = pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16; }
            mesh.SetVertices(pos); mesh.SetNormals(other); mesh.SetUVs(0, skin);
            Finish(mesh, idx, MeshTopology.Triangles);
            return mesh;
        }

        // a segment as a quad: both ends twice, each vertex knowing the other end and which side it is pushed to
        static void Segment(List<Vector3> pos, List<Vector3> other, List<Vector4> skin, List<int> idx, Vector3 a, Vector3 b, int bone)
        {
            int v = pos.Count;
            pos.Add(a); other.Add(b); skin.Add(new Vector4(bone, 1f, 0f, 0f));
            pos.Add(a); other.Add(b); skin.Add(new Vector4(bone, -1f, 0f, 0f));
            pos.Add(b); other.Add(a); skin.Add(new Vector4(bone, -1f, 0f, 0f));   // seen from b the segment runs the other way, so the sides swap
            pos.Add(b); other.Add(a); skin.Add(new Vector4(bone, 1f, 0f, 0f));
            idx.Add(v); idx.Add(v + 1); idx.Add(v + 2); idx.Add(v + 2); idx.Add(v + 1); idx.Add(v + 3);
        }

        static Mesh NewMesh(string name, int verts)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            mesh.indexFormat = verts > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            return mesh;
        }

        static void Finish(Mesh mesh, List<int> idx, MeshTopology topology)
        {
            mesh.SetIndices(idx, topology, 0, false);
            mesh.bounds = Huge;
        }

        /// <summary>The CPU path: every leg posed by SkinLeg.Pose, as the web does each frame, written into legsCpu (walker space).</summary>
        public void PoseLegsOnCpu(Skeleton skel)
        {
            if (legsCpu == null) return;
            for (int l = 0; l < limbBake.Length; l++)
            {
                var B = limbBake[l]; if (B == null) continue;
                var L = skel.limbs[l]; var A = limbArt[l];
                if (poseLimb[l] == null) { poseLimb[l] = new Limb { joints = new V3d[L.jointCount] }; poseLeg[l] = new LegDef { len = A.len, fracs = A.fracs, faceUp = A.faceUp, upright = A.upright }; }
                var limb = poseLimb[l];
                for (int j = 0; j < L.jointCount; j++) { var J = skel.joints[L.jointStart + j]; limb.joints[j] = new V3d(J.x, J.y, J.z); }
                limb.plane = new V3d(L.plane.x, L.plane.y, L.plane.z); limb.side = L.side;
                SkinLeg.Pose(B, limb, poseLeg[l], ref posePos[l], ref poseNrm[l]);
                float[] P = posePos[l], N = poseNrm[l]; int v0 = limbVert0[l];
                for (int i = 0; i < B.n; i++) { cpuPos[v0 + i] = new Vector3(P[i * 3], P[i * 3 + 1], P[i * 3 + 2]); cpuNrm[v0 + i] = new Vector3(N[i * 3], N[i * 3 + 1], N[i * 3 + 2]); }
            }
            legsCpu.SetVertices(cpuPos); legsCpu.SetNormals(cpuNrm);
            legsCpu.bounds = Huge;
        }

        public void Dispose()
        {
            Kill(pieces); Kill(legs); Kill(legsCpu); Kill(lines);
            pieces = legs = legsCpu = lines = null;
        }

        public static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
