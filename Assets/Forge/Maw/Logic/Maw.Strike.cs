// Forge.Maw.Logic: finding the prey and the hit, from packages/maw/ecology-maw.js: lockOn, strikeAt, missBy, mouthAt, holdAt.
//
// The strike is tested the way a top-down game tests a skillshot: on the ground plane, a capsule swept by the open jaw from where the throw
// began to where the jaw is, against each point of the prey's body with a radius of its own. Height is not part of the hit (from the
// camera a gap in height reads as overlap); it only decides whether the neck can get up there at all. The indicator drawn while coiled is
// this same capsule.
using System;
using Forge.Motion;

namespace Forge.Maw
{
    public sealed partial class Maw
    {
        // what the strike goes for: the middle of the body, moved on by where it is swimming (a walker is not led)
        V3 PreyAt(int q)
        {
            var F = field; V3 w = F.Point(q, F.Points(q) >> 1);
            if (!F.Walker(q)) { double vx, vz; F.Velocity(q, out vx, out vz); w.x += vx * MawRules.Lead; w.z += vz * MawRules.Lead; }
            return w;
        }

        /// <summary>The mouth's centre: just ahead of the head piece (as it is drawn: raised).</summary>
        public V3 MouthAt()
        {
            var sg = body.skel.segs[0]; double zf = headHalf * 1.3;
            return new V3(sg.o.x + sg.z.x * zf, sg.o.y + sg.z.y * zf, sg.o.z + sg.z.z * zf);
        }

        /// <summary>How far the capsule swept by the open jaw from A to B misses the creature q by: more than 0 is a miss, by that much.
        /// extra: the ring is wider by this share of the jaw (the locked one's assist).</summary>
        public double MissBy(int q, V3 A, V3 B, double extra)
        {
            var F = field; double ex = B.x - A.x, ez = B.z - A.z, el = ex * ex + ez * ez; V3 sh = body.chunks[ia].p;
            double vmax = neckLen * (1 + MawRules.Strike0 + MawRules.Strike1) * MawRules.Rise, d = 1e9;
            for (int k = 0, n = F.Points(q); k < n; k++)
            {
                V3 c = F.Point(q, k); if (c.y - sh.y > vmax) continue;
                double tt = el > 1e-9 ? Clamp(((c.x - A.x) * ex + (c.z - A.z) * ez) / el, 0, 1) : 0, e = M.Hypot(c.x - A.x - ex * tt, c.z - A.z - ez * tt); if (e < d) d = e;
            }
            return d - (JawW * (1 + extra) + Math.Max(MawRules.PreyRadiusMin, F.Length(q) * MawRules.PreyRadius));
        }

        // which creature the strike goes for. Every edible creature in the cone is scored by how far it is (as a share of the reach) and how
        // far off the aim it lies, and the best score wins; the one already locked keeps a head start (stick), so the lock does not flicker
        int LockOn(double reach, double aimA)
        {
            var F = field; refuseQ = -1; nearOut = -1; if (F == null) return -1;
            V3 sh = body.chunks[ia].p; double lim = neckLen + reach + Rmax * U; int best = -1, near = -1; double bs = 1e9, ndist = 1e9; int nq = F.Count;
            for (int q = 0; q < nq; q++)
            {
                if (!Edible(q)) continue; V3 w = PreyAt(q);
                double hz = M.Hypot(w.x - sh.x, w.z - sh.z), dist = M.Hypot(hz, (w.y - sh.y) / MawRules.Rise), off = hz > 0.4 ? Math.Abs(Wrap(M.Atan2(w.z - sh.z, w.x - sh.x) - aimA)) : 0;
                if (off > MawRules.Cone) continue;
                if (dist < ndist) { ndist = dist; near = q; }
                if (dist > lim) continue;
                double sc = dist / lim + MawRules.AngW * off / MawRules.Cone - (q == lockQ ? MawRules.Stick : 0); if (sc < bs) { bs = sc; best = q; }
            }
            // a creature in front that it may not eat (too big, or not on its menu) is marked too, so what looks like a target is not mistaken for one
            if (best < 0)
            {
                double rd = 1e9;
                for (int q = 0; q < nq; q++)
                {
                    if (!F.Alive(q) || Edible(q)) continue; V3 w = PreyAt(q);
                    double hz = M.Hypot(w.x - sh.x, w.z - sh.z), dist = M.Hypot(hz, (w.y - sh.y) / MawRules.Rise); if (dist > lim || dist >= rd) continue;
                    if (hz > 0.4 && Math.Abs(Wrap(M.Atan2(w.z - sh.z, w.x - sh.x) - aimA)) > MawRules.Cone) continue;
                    rd = dist; refuseQ = q;
                }
            }
            nearOut = best >= 0 ? -1 : near; return best;
        }

        // where the head goes to take q: along the line from its rest to q's middle, as far as the reach allows (up is easier than along),
        // stopping short by the head's own length; .hit: whether the open mouth, there, touches q's body
        MawStrike StrikeAt(int q, double reach)
        {
            V3 w = PreyAt(q); double dx = w.x - rh.x, dy = w.y - rh.y, dz = w.z - rh.z, dl3 = M.Hypot(dx, dy, dz), dl = M.Hypot(dx, dy / MawRules.Rise, dz); if (dl3 == 0) dl3 = 1; if (dl == 0) dl = 1;
            double k = Math.Min(1, reach / dl), mo = headHalf * 1.3;
            MawStrike T; T.x = rh.x + dx * k - dx / dl3 * mo; T.y = rh.y + dy * k - dy / dl3 * mo; T.z = rh.z + dz * k - dz / dl3 * mo;
            V3 Mm = new V3(T.x + dx / dl3 * mo, T.y + dy / dl3 * mo, T.z + dz / dl3 * mo), A = MouthAt();
            T.hit = MissBy(q, A, Mm, MawRules.Assist) <= 0; T.ax = A.x; T.az = A.z; T.mx = Mm.x; T.my = Mm.y; T.mz = Mm.z; return T;
        }

        // a catch in the jaw: carried at the mouth while it thrashes; the shake dies down as it tires (the struggle's time is the state's)
        void HoldAt(int o)
        {
            var F = field; V3 mo = MouthAt(); double tm = t * 1000, left = Math.Max(0, MawRules.Struggle - st), calm = 0.35 + 0.65 * Math.Max(0, left / MawRules.Struggle);
            double j = Rmax * U * 0.3 * calm; int n = F.Points(o);
            if (F.Walker(o))
            {
                V3 mid = F.Point(o, n >> 1);
                F.Move(o, mo.x - mid.x + M.Sin(tm * 0.031) * j, mo.y - mid.y + M.Sin(tm * 0.043) * j * 0.5, mo.z - mid.z + M.Cos(tm * 0.027) * j);
            }
            else
            {
                V3 p = F.Point(o, n >> 2);
                F.Move(o, mo.x - p.x + M.Sin(tm * 0.031) * j, mo.y - p.y - M.Sin(tm * 0.043) * j * 0.5, mo.z - p.z + M.Cos(tm * 0.027) * j);
            }
        }
    }
}
