// Forge.Walkers: the bone matrices a walker is drawn with, and the skinning the shaders do with them (Shaders/WalkerDeform.hlsl),
// written out on the CPU so it can be checked against SkinLeg.Pose without a GPU.
//
// Every vertex of a walker names two bones and a weight. Each bone is two matrices in the bone buffer (_ForgeBones), at 2 * bone and
// 2 * bone + 1:
//   M   takes the vertex's rest position to the world: for a body piece, the piece's frame (skel.segs[i]); for a leg bone, SkinLeg's
//       bone frame with the bone's start folded in, so both bones of a shared vertex read the same rest position (t, v, h)
//   N   turns a normal the same way (the inverse transpose): for a leg bone the columns d / ks, p / k, n / k, which is how the web
//       turns the detail normals with their bones (skin-leg.js pose)
//   position = mix(M0 p, M1 p, w)                                   exactly SkinLeg.Pose's positions
//   detail   = normalize((1 - w) N0 d + w N1 d)                     exactly SkinLeg.Pose's detail normal
//   normal   = the normal of the bent solid itself. The web takes it from the posed mesh every frame (area-weighted over its triangles).
//              Here it is worked out per vertex from how the bend moves the surface: with J = mix(A0, A1, w) + (M1 p - M0 p) (dw/dt, 0, 0)
//              (A the 3 x 3 of M; the weight changes only along the leg, by dw/dt, baked per vertex), normal = cofactor(J) n.
//              For a vertex on one bone that is the bone's own turn of its rest normal.
//   out      = normalize(mix(normal, detail, detail amount * (1 - 2 w)))   the detail fades out where the bones mix: the knee
//
// world / worldN: the walker's own space to Unity's world (3 x 4, row-major) and its inverse transpose (3 x 3), or null for none.
// Pure C#: no UnityEngine.
using System;
using System.Runtime.InteropServices;
using Forge.Kit.Bake;
using Forge.Motion;

namespace Forge.Walkers
{
    /// <summary>Sixteen floats laid out as UnityEngine.Matrix4x4 is (column by column): what the bone buffer holds.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BoneMat
    {
        public float m00, m10, m20, m30, m01, m11, m21, m31, m02, m12, m22, m32, m03, m13, m23, m33;
        public const int Stride = 64;

        public static BoneMat Identity { get { var m = new BoneMat(); m.m00 = m.m11 = m.m22 = m.m33 = 1f; return m; } }

        /// <summary>The same matrix with rows and columns swapped (a debugging switch, should a platform read the buffer row by row).</summary>
        public BoneMat Transposed()
        {
            return new BoneMat { m00 = m00, m10 = m01, m20 = m02, m30 = m03, m01 = m10, m11 = m11, m21 = m12, m31 = m13, m02 = m20, m12 = m21, m22 = m22, m32 = m23, m03 = m30, m13 = m31, m23 = m32, m33 = m33 };
        }
    }

    public static class WalkerSkin
    {
        static void Set(ref BoneMat M, double[] W, double c0x, double c0y, double c0z, double c1x, double c1y, double c1z, double c2x, double c2y, double c2z, double ox, double oy, double oz)
        {
            if (W != null)
            {
                double x, y, z;
                x = W[0] * c0x + W[1] * c0y + W[2] * c0z; y = W[4] * c0x + W[5] * c0y + W[6] * c0z; z = W[8] * c0x + W[9] * c0y + W[10] * c0z; c0x = x; c0y = y; c0z = z;
                x = W[0] * c1x + W[1] * c1y + W[2] * c1z; y = W[4] * c1x + W[5] * c1y + W[6] * c1z; z = W[8] * c1x + W[9] * c1y + W[10] * c1z; c1x = x; c1y = y; c1z = z;
                x = W[0] * c2x + W[1] * c2y + W[2] * c2z; y = W[4] * c2x + W[5] * c2y + W[6] * c2z; z = W[8] * c2x + W[9] * c2y + W[10] * c2z; c2x = x; c2y = y; c2z = z;
                x = W[0] * ox + W[1] * oy + W[2] * oz + W[3]; y = W[4] * ox + W[5] * oy + W[6] * oz + W[7]; z = W[8] * ox + W[9] * oy + W[10] * oz + W[11]; ox = x; oy = y; oz = z;
            }
            M.m00 = (float)c0x; M.m10 = (float)c0y; M.m20 = (float)c0z; M.m30 = 0f;
            M.m01 = (float)c1x; M.m11 = (float)c1y; M.m21 = (float)c1z; M.m31 = 0f;
            M.m02 = (float)c2x; M.m12 = (float)c2y; M.m22 = (float)c2z; M.m32 = 0f;
            M.m03 = (float)ox; M.m13 = (float)oy; M.m23 = (float)oz; M.m33 = 1f;
        }

        static void SetN(ref BoneMat N, double[] Wn, double c0x, double c0y, double c0z, double c1x, double c1y, double c1z, double c2x, double c2y, double c2z)
        {
            if (Wn != null)
            {
                double x, y, z;
                x = Wn[0] * c0x + Wn[1] * c0y + Wn[2] * c0z; y = Wn[3] * c0x + Wn[4] * c0y + Wn[5] * c0z; z = Wn[6] * c0x + Wn[7] * c0y + Wn[8] * c0z; c0x = x; c0y = y; c0z = z;
                x = Wn[0] * c1x + Wn[1] * c1y + Wn[2] * c1z; y = Wn[3] * c1x + Wn[4] * c1y + Wn[5] * c1z; z = Wn[6] * c1x + Wn[7] * c1y + Wn[8] * c1z; c1x = x; c1y = y; c1z = z;
                x = Wn[0] * c2x + Wn[1] * c2y + Wn[2] * c2z; y = Wn[3] * c2x + Wn[4] * c2y + Wn[5] * c2z; z = Wn[6] * c2x + Wn[7] * c2y + Wn[8] * c2z; c2x = x; c2y = y; c2z = z;
            }
            N.m00 = (float)c0x; N.m10 = (float)c0y; N.m20 = (float)c0z; N.m30 = 0f;
            N.m01 = (float)c1x; N.m11 = (float)c1y; N.m21 = (float)c1z; N.m31 = 0f;
            N.m02 = (float)c2x; N.m12 = (float)c2y; N.m22 = (float)c2z; N.m32 = 0f;
            N.m03 = 0f; N.m13 = 0f; N.m23 = 0f; N.m33 = 1f;
        }

        /// <summary>A body piece: its frame (x side, y up, z forward, origin).</summary>
        public static void Piece(ref SegFrame g, double[] world, double[] worldN, ref BoneMat M, ref BoneMat N)
        {
            Set(ref M, world, g.x.x, g.x.y, g.x.z, g.y.x, g.y.y, g.y.z, g.z.x, g.z.y, g.z.z, g.o.x, g.o.y, g.o.z);
            SetN(ref N, worldN, g.x.x, g.x.y, g.x.z, g.y.x, g.y.y, g.y.z, g.z.x, g.z.y, g.z.z);
        }

        /// <summary>A limb bone: a leg-frame point (t, v, h), t measured from the hip, goes to a + d (t - start) ks + p v k + n h k.</summary>
        public static void Limb(ref LimbBone f, double start, double[] world, double[] worldN, ref BoneMat M, ref BoneMat N)
        {
            double s = start * f.ks;
            Set(ref M, world, f.dx * f.ks, f.dy * f.ks, f.dz * f.ks, f.px * f.k, f.py * f.k, f.pz * f.k, f.nx * f.k, f.ny * f.k, f.nz * f.k, f.ax - f.dx * s, f.ay - f.dy * s, f.az - f.dz * s);
            SetN(ref N, worldN, f.dx / f.ks, f.dy / f.ks, f.dz / f.ks, f.px / f.k, f.py / f.k, f.pz / f.k, f.nx / f.k, f.ny / f.k, f.nz / f.k);
        }

        /// <summary>No bone: the walker's own space (what CPU-posed vertices ride).</summary>
        public static void World(double[] world, double[] worldN, ref BoneMat M, ref BoneMat N)
        {
            Set(ref M, world, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0);
            SetN(ref N, worldN, 1, 0, 0, 0, 1, 0, 0, 0, 1);
        }

        /// <summary>The rest solid's own normals in the leg frame, facing out of it (as SkinLeg.ToMeshData takes them, before any detail).</summary>
        public static float[] RestNormals(SkinLegBake B)
        {
            var rn = MeshNormals.ComputeF32(B.rec, B.I);
            double agree = 0;
            for (int i = 0; i < B.n; i += 7) { double h = B.rec[i * 3 + 2]; if (Math.Abs(h) < 0.3 * B.hmax) continue; agree += Math.Sign(h) * rn[i * 3 + 2]; }
            if (agree < 0) for (int i = 0; i < rn.Length; i++) rn[i] = -rn[i];
            return rn;
        }

        /// <summary>
        /// dw/dt per vertex: how fast the second bone's weight changes along the leg, per drawing unit. From SkinLeg.Bake's own rule:
        /// within knee * Ls of a joint, w = 0.5 * (1 - smooth(distance to the joint / zone)); 0 elsewhere.
        /// </summary>
        public static float[] WeightSlopes(SkinLegBake B, double knee = 0.1)
        {
            var o = new float[B.n]; int nb = B.starts.Length; double Z = knee * B.Ls;
            if (!(Z > 0)) return o;
            for (int i = 0; i < B.n; i++)
            {
                if (B.w[i] <= 0f || B.b1[i] == B.b0[i]) continue;
                double t = B.rec[i * 3]; int b = B.b0[i];
                if (B.b1[i] < b)
                {   // the joint behind: w falls as t grows
                    double u = Math.Max(0, Math.Min(1, (t - B.starts[b]) / Z));
                    o[i] = (float)(-0.5 * 6 * u * (1 - u) / Z);
                }
                else if (b + 1 < nb)
                {   // the joint ahead: w rises as t grows toward it
                    double u = Math.Max(0, Math.Min(1, (B.starts[b + 1] - t) / Z));
                    o[i] = (float)(0.5 * 6 * u * (1 - u) / Z);
                }
            }
            return o;
        }

        /// <summary>What the vertex shader computes for one leg, in floats: positions and normals in the walker's space (3 floats a vertex).</summary>
        public static void EmulateGpu(SkinLegBake B, LimbBone[] frames, LimbDrawing A, float[] pos, float[] nrm)
        {
            int nb = A.fracs.Length; var M = new BoneMat[nb]; var N = new BoneMat[nb];
            for (int b = 0; b < nb; b++) Limb(ref frames[b], B.starts[b], null, null, ref M[b], ref N[b]);
            var rn = RestNormals(B); var dw = WeightSlopes(B);
            for (int i = 0; i < B.n; i++)
            {
                float px = B.rec[i * 3], py = B.rec[i * 3 + 1], pz = B.rec[i * 3 + 2], w = B.w[i];
                int b0 = B.b0[i], b1 = B.b1[i] < nb ? B.b1[i] : b0;
                float x0, y0, z0, x1, y1, z1;
                Mul(ref M[b0], px, py, pz, 1f, out x0, out y0, out z0); Mul(ref M[b1], px, py, pz, 1f, out x1, out y1, out z1);
                pos[i * 3] = x0 + (x1 - x0) * w; pos[i * 3 + 1] = y0 + (y1 - y0) * w; pos[i * 3 + 2] = z0 + (z1 - z0) * w;
                // the bent surface's own normal: cofactor(J) n, J = mix(A0, A1, w) + (p1 - p0) (dw/dt, 0, 0)
                float gx = (x1 - x0) * dw[i], gy = (y1 - y0) * dw[i], gz = (z1 - z0) * dw[i];
                float c0x = M[b0].m00 + (M[b1].m00 - M[b0].m00) * w + gx, c0y = M[b0].m10 + (M[b1].m10 - M[b0].m10) * w + gy, c0z = M[b0].m20 + (M[b1].m20 - M[b0].m20) * w + gz;
                float c1x = M[b0].m01 + (M[b1].m01 - M[b0].m01) * w, c1y = M[b0].m11 + (M[b1].m11 - M[b0].m11) * w, c1z = M[b0].m21 + (M[b1].m21 - M[b0].m21) * w;
                float c2x = M[b0].m02 + (M[b1].m02 - M[b0].m02) * w, c2y = M[b0].m12 + (M[b1].m12 - M[b0].m12) * w, c2z = M[b0].m22 + (M[b1].m22 - M[b0].m22) * w;
                float r0 = rn[i * 3], r1 = rn[i * 3 + 1], r2 = rn[i * 3 + 2];
                float k0x = c1y * c2z - c1z * c2y, k0y = c1z * c2x - c1x * c2z, k0z = c1x * c2y - c1y * c2x;   // c1 x c2
                float k1x = c2y * c0z - c2z * c0y, k1y = c2z * c0x - c2x * c0z, k1z = c2x * c0y - c2y * c0x;   // c2 x c0
                float k2x = c0y * c1z - c0z * c1y, k2y = c0z * c1x - c0x * c1z, k2z = c0x * c1y - c0y * c1x;   // c0 x c1
                float det = c0x * k0x + c0y * k0y + c0z * k0z, sg = det < 0f ? -1f : 1f;
                float nx = (k0x * r0 + k1x * r1 + k2x * r2) * sg, ny = (k0y * r0 + k1y * r1 + k2y * r2) * sg, nz = (k0z * r0 + k1z * r1 + k2z * r2) * sg; Norm(ref nx, ref ny, ref nz);
                Mul(ref N[b0], B.dn[i * 3], B.dn[i * 3 + 1], B.dn[i * 3 + 2], 0f, out x0, out y0, out z0); Mul(ref N[b1], B.dn[i * 3], B.dn[i * 3 + 1], B.dn[i * 3 + 2], 0f, out x1, out y1, out z1);
                float dx = x0 + (x1 - x0) * w, dy = y0 + (y1 - y0) * w, dz = z0 + (z1 - z0) * w; Norm(ref dx, ref dy, ref dz);
                float fade = (float)(B.detail * (1 - 2 * (double)w));
                nx += (dx - nx) * fade; ny += (dy - ny) * fade; nz += (dz - nz) * fade; Norm(ref nx, ref ny, ref nz);
                nrm[i * 3] = nx; nrm[i * 3 + 1] = ny; nrm[i * 3 + 2] = nz;
            }
        }

        static void Mul(ref BoneMat m, float x, float y, float z, float w, out float ox, out float oy, out float oz)
        {
            ox = m.m00 * x + m.m01 * y + m.m02 * z + m.m03 * w; oy = m.m10 * x + m.m11 * y + m.m12 * z + m.m13 * w; oz = m.m20 * x + m.m21 * y + m.m22 * z + m.m23 * w;
        }

        static void Norm(ref float x, ref float y, ref float z)
        {
            float l = (float)Math.Sqrt((double)x * x + (double)y * y + (double)z * z); if (l == 0f) l = 1f; x /= l; y /= l; z /= l;
        }
    }
}
