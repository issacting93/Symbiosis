// Forge.Motion: the skeleton, what a moving creature is each frame for anything that draws it.
// A port of packages/motion/skeleton.js (format version 1). The motion layer moves a creature and draws nothing; a look
// reads the skeleton (plus the creature's own art, which it gets once) and draws it.
//
//   v        1
//   t        seconds of simulated time
//   mode     Walk | Swim | Fly
//   segs[i]  one rigid piece of body, in the order of def.segs (head first): o origin, x side axis (unit, toward the
//            creature's left: the side the legs called +1 hang on), y up axis, z forward axis (toward the head).
//            A look puts the piece's drawing in this frame: world = o + x*lx + y*ly + z*lz.
//   chunks[] the body as a chain of round masses, head first: p, r
//   limbs[]  kind, seg, side (1 left, -1 right), i (pair index, front first), src (which of def.segs[seg].legs, or .arms
//            for a wing, it was built from), joints hip .. foot (bone count + 1 points, in `joints` from jointStart),
//            plane (unit hinge axis: a bone's drawing is laid across it), planted (the foot is on the ground and holding)
//   feel     pace 0..1, grip 0..1 (share of feet planted), air 0..1 (how far off the ground)
//
// All points are world units, y up, in the web's axes (see README.md). The arrays keep their size for the body's life:
// a look may hold on to them. The web's per-limb joint arrays are one flat array here (limb.jointStart, limb.jointCount).
using System;
using System.Collections.Generic;

namespace Forge.Motion
{
    public enum LimbKind : byte { Leg = 0, Arm = 1, Wing = 2 }
    public enum MoveMode : byte { Walk = 0, Swim = 1, Fly = 2 }

    public struct SegFrame { public V3 o, x, y, z; }
    public struct SkelChunk { public V3 p; public double r; }
    public struct SkelLimb
    {
        public LimbKind kind;
        public int seg, side, i, src;
        /// <summary>Where this limb's joints are in Skeleton.joints, and how many (bones + 1).</summary>
        public int jointStart, jointCount;
        public V3 plane;
        public bool planted;
    }
    public struct SkelFeel { public double pace, grip, air; }

    /// <summary>What Skeleton.Create needs to know of a limb.</summary>
    public struct LimbSpec { public LimbKind kind; public int seg, side, i, src, bones; }

    public sealed class Skeleton
    {
        public int v = 1;
        public double t;
        public MoveMode mode = MoveMode.Walk;
        public SegFrame[] segs;
        public SkelChunk[] chunks;
        public SkelLimb[] limbs;
        public V3[] joints;
        public SkelFeel feel;

        /// <summary>An empty skeleton with room for `segs` pieces, `chunks` chunks and the limbs listed by bone count.</summary>
        public static Skeleton Create(int segs, int chunks, LimbSpec[] limbs)
        {
            var s = new Skeleton { segs = new SegFrame[segs], chunks = new SkelChunk[chunks], limbs = new SkelLimb[limbs.Length] };
            for (int i = 0; i < segs; i++) { s.segs[i].x = new V3(1, 0, 0); s.segs[i].y = new V3(0, 1, 0); s.segs[i].z = new V3(0, 0, 1); }
            for (int i = 0; i < chunks; i++) s.chunks[i].r = 0.1;
            int nj = 0;
            for (int i = 0; i < limbs.Length; i++)
            {
                var L = limbs[i];
                s.limbs[i] = new SkelLimb { kind = L.kind, seg = L.seg, side = L.side, i = L.i, src = L.src, jointStart = nj, jointCount = L.bones + 1, plane = new V3(1, 0, 0), planted = false };
                nj += L.bones + 1;
            }
            s.joints = new V3[nj];
            s.feel = new SkelFeel { pace = 0, grip = 1, air = 0 };
            return s;
        }

        /// <summary>The piece's frame as a column-major 4x4 (m[0..2] = x axis, m[4..6] = y, m[8..10] = z, m[12..14] = origin).</summary>
        public static void Matrix(ref SegFrame g, double[] m)
        {
            m[0] = g.x.x; m[1] = g.x.y; m[2] = g.x.z; m[3] = 0;
            m[4] = g.y.x; m[5] = g.y.y; m[6] = g.y.z; m[7] = 0;
            m[8] = g.z.x; m[9] = g.z.y; m[10] = g.z.z; m[11] = 0;
            m[12] = g.o.x; m[13] = g.o.y; m[14] = g.o.z; m[15] = 1;
        }

        /// <summary>A point given in the piece's own frame, in the world.</summary>
        public static V3 ToWorld(ref SegFrame g, double lx, double ly, double lz)
        {
            return new V3(
                g.o.x + g.x.x * lx + g.y.x * ly + g.z.x * lz,
                g.o.y + g.x.y * lx + g.y.y * ly + g.z.y * lz,
                g.o.z + g.x.z * lx + g.y.z * ly + g.z.z * lz);
        }

        /// <summary>Problems with the skeleton, as strings (none when it is sound): used by the checks. Allocates; not for every frame.</summary>
        public List<string> Check()
        {
            var bad = new List<string>();
            if (v != 1) bad.Add("version " + v);
            for (int i = 0; i < segs.Length; i++)
            {
                var g = segs[i];
                if (!(g.o.IsFinite() && g.x.IsFinite() && g.y.IsFinite() && g.z.IsFinite())) bad.Add("seg " + i + " not finite");
                if (Math.Abs(M.Hypot(g.x.x, g.x.y, g.x.z) - 1) > 1e-3 || Math.Abs(M.Hypot(g.y.x, g.y.y, g.y.z) - 1) > 1e-3 || Math.Abs(M.Hypot(g.z.x, g.z.y, g.z.z) - 1) > 1e-3) bad.Add("seg " + i + " axes not unit");
                if (Math.Abs(g.x.Dot(g.y)) > 1e-3 || Math.Abs(g.y.Dot(g.z)) > 1e-3 || Math.Abs(g.x.Dot(g.z)) > 1e-3) bad.Add("seg " + i + " axes not square");
            }
            for (int i = 0; i < chunks.Length; i++) if (!chunks[i].p.IsFinite() || !(chunks[i].r > 0)) bad.Add("chunk " + i);
            for (int i = 0; i < limbs.Length; i++)
            {
                bool ok = limbs[i].plane.IsFinite();
                for (int k = 0; ok && k < limbs[i].jointCount; k++) ok = joints[limbs[i].jointStart + k].IsFinite();
                if (!ok) bad.Add("limb " + i + " not finite");
            }
            return bad;
        }
    }
}
