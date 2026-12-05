// Forge.Maw.Logic: a brain for the Maw, from packages/maw/ecology-maw-ai.js. It drives it the way a person does, through Maw.Input: a
// heading to walk, a heading to face, and whether the lunge key is held.
//
//   wait     it is mid-lunge or chewing: it keeps still
//   strike   anything it may eat is already in the neck's reach: face it, coil, let go at the charge the distance needs
//   stalk    a creature it can catch (slow, low, near): walk at it. A chase that is not closing is dropped
//   roam     nothing to eat in sight: walk to where creatures are and wait there
//
// Not here: fleeing what hunts it (the field does not say who hunts whom), walking round walls (no nav), the swimmer's depth, and the
// brain's own speed setting (the Maw's step sets the body's speed itself, on the web too). Its sight is in walker units here.
using System;
using Forge.Core;
using Forge.Motion;

namespace Forge.Maw
{
    public enum MawAiMode : byte { Roam = 0, Stalk = 1, Strike = 2, Wait = 3 }

    public sealed class MawAutopilot
    {
        // ecology-maw-ai.js P, and the strike's numbers it reasons with (its own: S0 1.2, S1 1.6, the least charge 0.2)
        public const double CatchSp = 1.1, Lead = 0.5, GiveUp = 2.5, Ignore = 8, HoldMax = 1.5, StrikeFrac = 0.92, MaxUp = 4.5, S0 = 1.2, S1 = 1.6, MinCh = 0.2;
        /// <summary>How far it sees, walker units (the web's 900 is in tank units).</summary>
        public double sight = 60;

        public MawAiMode mode; public int target = -1;
        public double t, hold, gap, gapT, dist, want;
        public int strikes, hits, misses;
        double[] ignore = new double[0]; bool hasWp; double wpX, wpZ; MawState was; Rng rng;

        public MawAutopilot(uint seed = 1) { rng = new Rng(seed); }

        /// <summary>Before Maw.Step, once a tick: it calls maw.Input.</summary>
        public void Step(Maw maw, double dt)
        {
            if (maw == null || dt <= 0) return;
            double mx, mz, ax, az; bool hasMove, hasAim, hd;
            Think(maw, dt, out mx, out mz, out hasMove, out ax, out az, out hasAim, out hd);
            maw.Input(mx, mz, hasMove, ax, az, hasAim, hd);
            var st = maw.state;
            if (was == MawState.Coil && st == MawState.Lunge) strikes++;
            if (was != MawState.Chew && st == MawState.Chew) hits++;
            if (was == MawState.Lunge && st == MawState.Miss) misses++;
            was = st;
        }

        void Think(Maw maw, double dt, out double mx, out double mz, out bool hasMove, out double ax, out double az, out bool hasAim, out bool hd)
        {
            mx = mz = ax = az = 0; hasMove = hasAim = hd = false;
            var F = maw.field; var b = maw.body; int nq = F != null ? F.Count : 0;
            if (ignore.Length < nq) ignore = new double[nq];
            t += dt; for (int i = 0; i < nq; i++) if (ignore[i] > 0) ignore[i] -= dt;
            V3 sh = b.chunks[maw.ia].p, head = b.chunks[0].p;
            // mid-lunge or chewing: it keeps still
            if (maw.state == MawState.Lunge || maw.state == MawState.Chew || maw.state == MawState.Miss) { mode = MawAiMode.Wait; return; }
            // what it can see: how far, how high, how fast
            double R = maw.Rmax * maw.U, L = maw.neckLen != 0 ? maw.neckLen : 1, full = L * (1 + S0 + S1) + R;
            int inReach = -1, stalk = -1, cur = -1; double bestD = 1e18, bestS = 1e18;
            double cLx = 0, cLz = 0, cUp = 0, cDh = 0, cD3 = 0;
            for (int o = 0; o < nq; o++)
            {
                if (!maw.Edible(o) || ignore[o] > 0) continue;
                V3 p = F.Point(o, 0); double vx, vz; F.Velocity(o, out vx, out vz);
                double lx = p.x + vx * Lead, lz = p.z + vz * Lead; if (M.Hypot(lx - head.x, lz - head.z) > sight) continue;
                double up = p.y - sh.y, dh = M.Hypot(lx - sh.x, lz - sh.z), d3 = M.Hypot(dh, up), spd = M.Hypot(vx, vz);
                if (p.y > MaxUp + 1) continue;
                bool take = false;
                if (maw.state == MawState.Coil && o == target) { cur = o; take = true; }
                if (d3 <= full * StrikeFrac && Math.Abs(up) <= L * 2.2 && d3 < bestD) { bestD = d3; inReach = o; }
                double sc = dh + 3 * p.y + 4 * spd; if (spd < CatchSp && p.y <= MaxUp && sc < bestS) { bestS = sc; stalk = o; }
                if (take) { cLx = lx; cLz = lz; cUp = up; cDh = dh; cD3 = d3; }
            }
            int c = cur >= 0 ? cur : inReach >= 0 ? inReach : stalk;
            if (c >= 0 && c != cur)
            {
                V3 p = F.Point(c, 0); double vx, vz; F.Velocity(c, out vx, out vz);
                cLx = p.x + vx * Lead; cLz = p.z + vz * Lead; cUp = p.y - sh.y; cDh = M.Hypot(cLx - sh.x, cLz - sh.z); cD3 = M.Hypot(cDh, cUp);
            }
            if (c >= 0)
            {
                if (target != c) { target = c; t = 0; hold = 0; gap = cDh; gapT = 0; }
                dist = cD3;
                double dx = cLx - head.x, dz = cLz - head.z, dl = M.Hypot(dx, dz); if (dl == 0) dl = 1; ax = dx / dl; az = dz / dl; hasAim = true;
                // the charge that reaches it: the neck's own reach is L + L * (S0 + S1 * charge) + the mouth
                want = Math.Max(MinCh + 0.04, Math.Min(1, ((cD3 - R) / L - 1 - S0) / S1 + 0.06));
                if (maw.state == MawState.Coil)
                {
                    hold += dt; mode = MawAiMode.Strike;
                    hd = maw.charge < want && cD3 < full * 1.1 && hold < HoldMax;
                    if (!hd && maw.charge < want) ignore[c] = 3;   // it ran out of reach while it coiled
                    return;
                }
                if (cD3 <= full * StrikeFrac && Math.Abs(cUp) <= L * 2.2) { mode = MawAiMode.Strike; if (maw.cool <= 0) { hd = true; hold = 0; } return; }
                // closing in: a gap that is not shrinking is a chase it cannot win
                gapT += dt; if (gapT > GiveUp) { if (cDh > gap - 0.6) { ignore[c] = Ignore; target = -1; return; } gap = cDh; gapT = 0; }
                mode = MawAiMode.Stalk; mx = dx / dl; mz = dz / dl; hasMove = true; return;
            }
            target = -1;
            // nothing to eat in reach: go where creatures are, and wait there
            mode = MawAiMode.Roam;
            if (!hasWp || t > 8 || M.Hypot(wpX - head.x, wpZ - head.z) < 0.8)
            {
                t = 0; hasWp = false; int pool = 0; for (int o = 0; o < nq; o++) if (maw.Edible(o)) pool++;
                if (pool > 0 && rng.Next() < 0.7)
                {
                    int pick = (int)(rng.Next() * pool);
                    for (int o = 0; o < nq; o++) if (maw.Edible(o) && pick-- == 0) { V3 p = F.Point(o, 0); wpX = p.x; wpZ = p.z; hasWp = true; break; }
                }
                if (!hasWp) return;   // nowhere to go: it stands
            }
            { double dx = wpX - head.x, dz = wpZ - head.z, dl = M.Hypot(dx, dz); if (dl < 0.8) return; mx = dx / dl; mz = dz / dl; hasMove = true; }
        }
    }
}
