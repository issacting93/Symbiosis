// Forge.Maw.Logic: the Maw's own drawing, as line segments in walker space, from ecology-maw.js linesOf(): the mouth (a ring standing on
// the front of the head, a throat behind it, the teeth round it; it opens with maw.m), the eye's ring, and, while coiled, the strike's
// capsule on the ground and the marks on what it would take. The capsule is exactly what the hit test uses. The body's pieces and legs
// are not here: Forge.Walkers draws those from the skeleton.
//
// Pure: it fills arrays (three floats a vertex, two vertices a segment, and a colour index a vertex). No allocations once the arrays have grown.
using System;
using System.Collections.Generic;
using Forge.Motion;

namespace Forge.Maw
{
    /// <summary>The web's colours: INK, GOLD, HIT (green: catchable), NOHIT (red: too big, or not food), CHARGE (grey: charging, nothing catchable yet), THROAT; and two for the range's dummies.</summary>
    public enum MawInk : byte { Ink = 0, Gold = 1, Hit = 2, NoHit = 3, Charge = 4, Throat = 5, Dummy = 6, DummyFaint = 7 }

    /// <summary>The mouth's teeth: twelve, one on every 30 degree ray, as reset() sets them, each drawn from a kit part's lines laid along its own long axis (toothArt).</summary>
    public sealed class MawTeeth
    {
        public struct Tooth { public double a, len, grow; public int art; }
        public readonly List<Tooth> teeth = new List<Tooth>();
        readonly List<float[]> arts = new List<float[]>(); readonly List<string> artIds = new List<string>();

        /// <summary>The kit's teeth, which the web wears when its hand-drawn fangs (packages/maw/fangs.js) are not loaded: big upper, big lower, small, small.</summary>
        public static readonly string[] KitTeeth = { "P258", "P032", "P244", "P244" };

        /// <summary>lines(id): a part's drawing as polylines [x0, y0, x1, y1, ...] in sheet units (PartLib.lines; WalkerKit.Lines), or null when the kit has not got it.</summary>
        public MawTeeth(Func<string, double[][]> lines, string[] ids = null)
        {
            var F = ids ?? KitTeeth;
            for (int i = 0; i < 12; i++)
            {
                bool big = i % 2 == 0; string id = big ? (i % 4 == 0 ? F[0] : F[1]) : (i % 4 == 1 ? F[2] : F[3]);
                int art = artIds.IndexOf(id);
                if (art < 0) { var polys = lines != null ? lines(id) : null; arts.Add(Art(polys)); artIds.Add(id); art = arts.Count - 1; }
                teeth.Add(new Tooth { a = (double)i / 12 * Math.PI * 2 + Math.PI / 12, len = big ? (i % 4 == 0 ? 32 : 28) : 18, grow = 1, art = art });
            }
        }

        public float[] ArtOf(int i) { return arts[i]; }

        /// <summary>toothArt(): a drawing along its own long axis: [s, v, s, v, ...] pairs of segment ends, s 0..1 from root to tip, v across. The thick end is the root.
        /// No drawing: a plain spike.</summary>
        public static float[] Art(double[][] polys)
        {
            var pts = new List<double>();
            if (polys != null) foreach (var pl in polys) for (int i = 0; i + 1 < pl.Length; i += 2) { pts.Add(pl[i]); pts.Add(pl[i + 1]); }
            int np = pts.Count / 2;
            if (np < 2) return new float[] { 0f, -0.12f, 1f, 0f, 1f, 0f, 0f, 0.12f, 0f, 0.12f, 0f, -0.12f };
            int st = Math.Max(1, np / 160); var sm = new List<int>(); for (int i = 0; i < np; i++) if (i % st == 0) sm.Add(i);
            double ax = 0, ay = 0, bx = 0, by = 1, best = -1;
            for (int i = 0; i < sm.Count; i++) for (int j = i + 1; j < sm.Count; j++)
            {
                double x0 = pts[sm[i] * 2], y0 = pts[sm[i] * 2 + 1], x1 = pts[sm[j] * 2], y1 = pts[sm[j] * 2 + 1], dd = (x0 - x1) * (x0 - x1) + (y0 - y1) * (y0 - y1);
                if (dd > best) { best = dd; ax = x0; ay = y0; bx = x1; by = y1; }
            }
            double L = Math.Sqrt(Math.Max(best, 1e-6)), ux = (bx - ax) / L, uy = (by - ay) / L, w0 = 0, w1 = 0;
            for (int i = 0; i < np; i++)
            {
                double qx = pts[i * 2], qy = pts[i * 2 + 1], tt = ((qx - ax) * ux + (qy - ay) * uy) / L, w = Math.Abs(-(qx - ax) * uy + (qy - ay) * ux);
                if (tt >= 0.7 && tt <= 1) w1 = Math.Max(w1, w); if (tt >= 0 && tt <= 0.3) w0 = Math.Max(w0, w);
            }
            bool flip = w1 > w0; var o = new List<float>();
            foreach (var pl in polys) for (int i = 0; i + 3 < pl.Length; i += 2)
                for (int e = 0; e < 2; e++)
                {
                    double x = pl[i + e * 2], y = pl[i + e * 2 + 1], s = ((x - ax) * ux + (y - ay) * uy) / L, v = (-(x - ax) * uy + (y - ay) * ux) / L;
                    o.Add((float)(flip ? 1 - s : s)); o.Add((float)(flip ? -v : v));
                }
            return o.ToArray();
        }
    }

    public sealed class MawLines
    {
        public float[] pos = new float[3 * 2048];
        public byte[] ink = new byte[2048];
        /// <summary>Vertices filled (two a segment).</summary>
        public int verts;

        public void Clear() { verts = 0; }

        void Room(int n)
        {
            if (verts + n <= ink.Length) return;
            int cap = Math.Max(ink.Length * 2, verts + n);
            Array.Resize(ref pos, cap * 3); Array.Resize(ref ink, cap);
        }

        void Put(double x, double y, double z, MawInk c) { int o = verts * 3; pos[o] = (float)x; pos[o + 1] = (float)y; pos[o + 2] = (float)z; ink[verts] = (byte)c; verts++; }
        public void Seg(double ax, double ay, double az, double bx, double by, double bz, MawInk c) { Room(2); Put(ax, ay, az, c); Put(bx, by, bz, c); }

        static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        static double Ease(double t) { return t * t * (3 - 2 * t); }
        static double Clamp01(double x) { return x < 0 ? 0 : x > 1 ? 1 : x; }

        /// <summary>The mouth: a ring standing on the front of the head, spokes to the throat, the throat's rings once it is open, and the teeth: shut they
        /// lie forward as a beak, open they point in across the mouth.</summary>
        public void Mouth(Maw maw, MawTeeth teeth)
        {
            var sg = maw.body.skel.segs[0]; double hf = maw.headHalf, e = Ease(Clamp01(maw.m)), U = maw.U, R = Lerp(hf * 0.8, maw.Rmax * U, e), Ry = R * Lerp(0.1, 0.85, e), zf = hf * 1.3;
            Room(28 * 2 + 12 + 40 * 2);
            Ring(ref sg, R, Ry, 1, zf, 28, MawInk.Ink);
            for (int i = 0; i < 6; i++)
            {
                double a = (double)i / 6 * Math.PI * 2 + Math.PI / 6;
                At(ref sg, Math.Cos(a) * R, Math.Sin(a) * Ry, zf, MawInk.Ink); At(ref sg, Math.Cos(a) * R * 0.55, Math.Sin(a) * Ry * 0.55, zf - R * 0.6, MawInk.Ink);
            }
            if (e > 0.15) { Ring(ref sg, R, Ry, 0.55, zf - R * 0.6, 20, MawInk.Throat); Ring(ref sg, R, Ry, 0.25, zf - R * 1.1, 14, MawInk.Throat); }
            if (teeth == null) return;
            double tilt = (1 - e) * 1.25, ct = Math.Cos(tilt), stl = Math.Sin(tilt);
            for (int ti = 0; ti < teeth.teeth.Count; ti++)
            {
                var t = teeth.teeth[ti]; var A = teeth.ArtOf(t.art); double ca = Math.Cos(t.a), sa = Math.Sin(t.a);
                double len = Math.Min(t.len * U * Math.Min(1, t.grow) * Lerp(0.5, 1, e), Math.Max(R, hf) * 0.98);
                double rx = ca * R, ry = sa * Ry, ix = -ca * ct, iy = -sa * ct, iz = stl, cxx = -sa, cyy = ca;   // root; in: toward the middle, tilted forward when shut; across: along the ring
                Room(A.Length / 2);
                for (int i = 0; i + 1 < A.Length; i += 2) { double s = A[i] * len, v = A[i + 1] * len; At(ref sg, rx + ix * s + cxx * v, ry + iy * s + cyy * v, zf + iz * s, MawInk.Ink); }
            }
        }

        void At(ref SegFrame sg, double lx, double ly, double lz, MawInk c)
        {
            Put(sg.o.x + sg.x.x * lx + sg.y.x * ly + sg.z.x * lz, sg.o.y + sg.x.y * lx + sg.y.y * ly + sg.z.y * lz, sg.o.z + sg.x.z * lx + sg.y.z * ly + sg.z.z * lz, c);
        }

        void Ring(ref SegFrame sg, double R, double Ry, double k, double z, int N, MawInk c)
        {
            for (int i = 0; i < N; i++)
            {
                double a0 = (double)i / N * Math.PI * 2, a1 = (double)(i + 1) / N * Math.PI * 2;
                At(ref sg, Math.Cos(a0) * R * k, Math.Sin(a0) * Ry * k, z, c); At(ref sg, Math.Cos(a1) * R * k, Math.Sin(a1) * Ry * k, z, c);
            }
        }

        /// <summary>The eye (eyeSpot with no solid to look at: over the head's middle, a little forward): its place in the head's frame and its radius.</summary>
        public static void EyeSpot(Maw maw, out double y, out double z, out double r)
        {
            double hf = maw.headHalf; r = hf * MawEye.R; y = hf * 0.45; z = hf * MawEye.Fwd;
        }

        /// <summary>The eye: a ring round the one glowing mark on the head, in gold.</summary>
        public void Eye(Maw maw)
        {
            var sg = maw.body.skel.segs[0]; double y, z, r; EyeSpot(maw, out y, out z, out r); const int n = 16; Room(n * 2);
            for (int k = 0; k < n; k++)
            {
                double a0 = (double)k / n * Math.PI * 2, a1 = (double)(k + 1) / n * Math.PI * 2;
                At(ref sg, Math.Cos(a0) * r, y + r * 0.2, z + Math.Sin(a0) * r, MawInk.Gold); At(ref sg, Math.Cos(a1) * r, y + r * 0.2, z + Math.Sin(a1) * r, MawInk.Gold);
            }
        }

        /// <summary>Coiled past the least charge: where the strike will carry the mouth. The strike's capsule on the ground, as a skillshot's range
        /// indicator: from the mouth to where the mouth will be (the locked one), or as far as the reach goes along the aim; green when it
        /// would take the locked one, red when what is in front is not food, grey otherwise. And a mark on the creature: the locked one, the
        /// refused one, or the nearest that is out of reach. True when it drew.</summary>
        public bool Indicator(Maw maw)
        {
            if (maw.state != MawState.Coil || !(maw.charge > MawRules.MinCharge)) return false;
            double reach = maw.ReachAt(maw.charge), Rm = maw.Rmax * maw.U, W = maw.JawW; V3 a = maw.aimW, sh = maw.body.chunks[maw.ia].p;
            bool locked = maw.hasLockAt && maw.lockQ >= 0;
            MawInk col = locked && maw.lockAt.hit ? MawInk.Hit : maw.refuseQ >= 0 ? MawInk.NoHit : MawInk.Charge; double y = sh.y - maw.neckLen * 0.05;
            V3 A = maw.MouthAt(); double ax = A.x, az = A.z, bx = locked ? maw.lockAt.mx : ax + a.x * reach, bz = locked ? maw.lockAt.mz : az + a.z * reach;
            double ux = bx - ax, uz = bz - az, ul = M.Hypot(ux, uz); if (ul == 0) ul = 1; ux /= ul; uz /= ul; double nx = -uz, nz = ux;
            Room(4 + 48 + 24);
            Put(ax + nx * W, y, az + nz * W, col); Put(bx + nx * W, y, bz + nz * W, col); Put(ax - nx * W, y, az - nz * W, col); Put(bx - nx * W, y, bz - nz * W, col);
            for (int i = 0; i < 12; i++)
            {   // round ends
                double a0 = (double)i / 12 * Math.PI, a1 = (double)(i + 1) / 12 * Math.PI;
                Put(bx + (nx * Math.Cos(a0) + ux * Math.Sin(a0)) * W, y, bz + (nz * Math.Cos(a0) + uz * Math.Sin(a0)) * W, col); Put(bx + (nx * Math.Cos(a1) + ux * Math.Sin(a1)) * W, y, bz + (nz * Math.Cos(a1) + uz * Math.Sin(a1)) * W, col);
                Put(ax + (nx * Math.Cos(a0) - ux * Math.Sin(a0)) * W, y, az + (nz * Math.Cos(a0) - uz * Math.Sin(a0)) * W, col); Put(ax + (nx * Math.Cos(a1) - ux * Math.Sin(a1)) * W, y, az + (nz * Math.Cos(a1) - uz * Math.Sin(a1)) * W, col);
            }
            var F = maw.field; if (F == null) return true;
            int q = -1; MawInk mc = MawInk.Charge;
            if (maw.lockQ >= 0 && F.Alive(maw.lockQ) && maw.hasLockAt) { q = maw.lockQ; mc = maw.lockAt.hit ? MawInk.Hit : MawInk.Charge; }
            else if (maw.refuseQ >= 0 && F.Alive(maw.refuseQ)) { q = maw.refuseQ; mc = MawInk.NoHit; }
            else if (maw.nearOut >= 0 && F.Alive(maw.nearOut)) { q = maw.nearOut; mc = MawInk.Charge; }
            if (q >= 0)
            {   // a square round where the strike goes for it (its middle, led), and a line down to the floor
                V3 p = F.Point(q, F.Points(q) >> 1); if (!F.Walker(q)) { double vx, vz; F.Velocity(q, out vx, out vz); p.x += vx * MawRules.Lead; p.z += vz * MawRules.Lead; }
                double r = Math.Max(Rm, 0.4);
                for (int i = 0; i < 4; i++) { double a0 = i * Math.PI / 2, a1 = (i + 1) * Math.PI / 2; Put(p.x + Math.Cos(a0) * r, p.y, p.z + Math.Sin(a0) * r, mc); Put(p.x + Math.Cos(a1) * r, p.y, p.z + Math.Sin(a1) * r, mc); }
                Put(p.x, p.y, p.z, mc); Put(p.x, sh.y, p.z, mc);
            }
            return true;
        }

        /// <summary>A field's creatures, for a range: each one's body as a line through its points, and the circle each point counts as for the hit
        /// (MawRules.PreyRadius of its length), on the floor under it.</summary>
        public void Field(IMawField F, double floorY)
        {
            if (F == null) return;
            for (int q = 0, nq = F.Count; q < nq; q++)
            {
                if (!F.Alive(q)) continue; int n = F.Points(q); double r = Math.Max(MawRules.PreyRadiusMin, F.Length(q) * MawRules.PreyRadius);
                Room((n - 1) * 2 + n * 20 + 2);
                for (int k = 0; k + 1 < n; k++) { V3 a = F.Point(q, k), b = F.Point(q, k + 1); Put(a.x, a.y, a.z, MawInk.Dummy); Put(b.x, b.y, b.z, MawInk.Dummy); }
                for (int k = 0; k < n; k++)
                {
                    V3 p = F.Point(q, k);
                    for (int i = 0; i < 10; i++) { double a0 = i / 10.0 * Math.PI * 2, a1 = (i + 1) / 10.0 * Math.PI * 2; Put(p.x + Math.Cos(a0) * r, floorY, p.z + Math.Sin(a0) * r, MawInk.DummyFaint); Put(p.x + Math.Cos(a1) * r, floorY, p.z + Math.Sin(a1) * r, MawInk.DummyFaint); }
                }
                { V3 h = F.Point(q, 0); Put(h.x, h.y, h.z, MawInk.DummyFaint); Put(h.x, floorY, h.z, MawInk.DummyFaint); }
            }
        }
    }

    /// <summary>A test range: a few still and slow-moving dummies at set distances from where the Maw stands, as shares of the furthest a full
    /// strike takes the mouth (the neck + the reach at full charge).</summary>
    public static class MawRange
    {
        /// <summary>Stands the range's dummies up in front of the Maw (it faces +z at yaw 0). Returns how many.</summary>
        public static int Fill(MawDummies F, Maw maw, double respawn = 3)
        {
            V3 sh = maw.body.chunks[maw.ia].p; double far = maw.neckLen + maw.ReachAt(1), fa = Math.Atan2(maw.body.hdir.z, maw.body.hdir.x); F.respawn = respawn; int n = 0;
            // still: well inside, near the edge of a full strike, and off to each side
            n += Still(F, sh, fa, far, 0.0, 0.55, 0.9);
            n += Still(F, sh, fa, far, 0.45, 0.85, 0.9);
            n += Still(F, sh, fa, far, -0.6, 0.7, 1.2);
            // still, beyond any strike: walk in first
            n += Still(F, sh, fa, far, -0.15, 1.9, 0.9);
            n += Still(F, sh, fa, far, 0.9, 2.6, 1.6);
            // too big for the mouth (over 2 x the mouth x RULES.gate long): refused, drawn red while coiled
            n += Still(F, sh, fa, far, -1.15, 0.8, 2 * maw.JawW * MawRules.Gate * 1.3);
            // slow movers, to and fro across the front: lead them
            { double a = fa + 0.2, d = far * 1.35; F.Add(sh.x + Math.Cos(a) * d, 0.25, sh.z + Math.Sin(a) * d, -Math.Sin(fa), Math.Cos(fa), 0.9, -Math.Sin(fa) * 0.7, Math.Cos(fa) * 0.7, false, far * 0.9); n++; }
            { double a = fa - 0.5, d = far * 2.2; F.Add(sh.x + Math.Cos(a) * d, 0.25, sh.z + Math.Sin(a) * d, Math.Sin(fa), -Math.Cos(fa), 1.1, Math.Sin(fa) * 1.1, -Math.Cos(fa) * 1.1, false, far * 1.2); n++; }
            return n;
        }

        static int Still(MawDummies F, V3 sh, double fa, double far, double off, double share, double len)
        {
            double a = fa + off; F.Add(sh.x + Math.Cos(a) * far * share, 0.25, sh.z + Math.Sin(a) * far * share, Math.Cos(a + 1.3), Math.Sin(a + 1.3), len); return 1;
        }
    }
}
