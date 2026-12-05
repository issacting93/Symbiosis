// Forge.Maw.Logic: the scripted hands the range's menu uses in place of a person (walk forward, stop, lunge at the nearest), so a run can be
// stepped by a known amount of time and come out the same every time.
using System;
using Forge.Motion;

namespace Forge.Maw
{
    public sealed class MawScripts
    {
        bool held, thrown;
        /// <summary>The lunge script has struck and the Maw walks again.</summary>
        public bool lungeDone;
        /// <summary>The dummy the lunge script went for, -1 none.</summary>
        public int lungeAt = -1;

        public void Reset() { held = thrown = lungeDone = false; lungeAt = -1; }

        /// <summary>It lets go of everything.</summary>
        public static void Stop(Maw m) { m.Input(0, 0, false, 0, 0, false, false); }

        /// <summary>It walks along (x, z).</summary>
        public static void Walk(Maw m, double x, double z) { m.Input(x, z, true, 0, 0, false, false); }

        /// <summary>One tick of going for the nearest creature it may eat: walk in until a full strike reaches it, face it, coil until the indicator
        /// says it hits (or to full charge), let go, and wait for the lunge to end. Call before Maw.Step each tick until lungeDone.</summary>
        public void LungeAtNearest(Maw m)
        {
            var F = m.field;
            if (thrown) { Stop(m); if (m.state == MawState.Walk) lungeDone = true; return; }
            if (m.state == MawState.Lunge || m.state == MawState.Hold || m.state == MawState.Chew || m.state == MawState.Miss) { thrown = true; Stop(m); return; }
            V3 sh = m.body.chunks[m.ia].p; int best = -1; double bd = 1e18, bx = 0, bz = 0;
            if (F != null) for (int q = 0, nq = F.Count; q < nq; q++)
            {
                if (!m.Edible(q)) continue;
                V3 p = F.Point(q, F.Points(q) >> 1); double vx = 0, vz = 0; if (!F.Walker(q)) F.Velocity(q, out vx, out vz);
                double px = p.x + vx * MawRules.Lead, pz = p.z + vz * MawRules.Lead, d = M.Hypot(px - sh.x, pz - sh.z);
                if (d < bd) { bd = d; best = q; bx = px; bz = pz; }
            }
            if (best < 0) { Stop(m); lungeDone = true; return; }
            lungeAt = best;
            double ax = bx - sh.x, az = bz - sh.z, far = m.neckLen + m.ReachAt(1);
            if (m.state == MawState.Coil)
            {
                bool ready = (m.lockQ >= 0 && m.hasLockAt && m.lockAt.hit && m.charge > MawRules.MinCharge + 0.05) || m.charge >= 1;
                if (ready && held) { m.Input(0, 0, false, ax, az, true, false); return; }   // let go
                held = true; m.Input(0, 0, false, ax, az, true, true); return;
            }
            if (bd > far * 0.8) { m.Input(ax, az, true, ax, az, true, false); return; }        // walk in
            held = m.cool <= 0; m.Input(0, 0, false, ax, az, true, m.cool <= 0);               // coil (once the last lunge has cooled)
        }
    }
}
