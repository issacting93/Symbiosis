// Forge.Motion: inverse kinematics for limbs. A port of packages/motion/ik.js.
// A mechanism, not a look: it moves joints and draws nothing, so any skin can ride the bones it solves.
//
//   IK.TwoBone(root, target, l1, l2, pole, out knee, out end)
//       two bones of length l1, l2 from root toward target. The middle joint bends toward `pole` (a direction: up for a
//       spider's knee, forward for a person's). Out of reach, the chain straightens and points at the target.
//   IK.Fabrik(J, j0, lens, l0, n, root, target, pole, bias)
//       n bones. J[j0 .. j0 + n] is the joint list, updated in place (it keeps last frame's answer and starts from it).
//       Each call first nudges the joints toward `pole` by bias x bone length, so long chains keep an arch; 0 turns that off.
//
// No allocation, no state: safe to call from a job.
using System;

namespace Forge.Motion
{
    public static class IK
    {
        public static void TwoBone(V3 root, V3 target, double l1, double l2, V3 pole, out V3 knee, out V3 end)
        {
            V3 a = V3.Sub(target, root); double D = a.Length(); a.Div(D != 0 ? D : 1);
            double maxD = (l1 + l2) * 0.999; if (D > maxD) D = maxD; if (D < Math.Abs(l1 - l2) + 1e-3) D = Math.Abs(l1 - l2) + 1e-3;
            double ang = M.Acos(Math.Min(1, Math.Max(-1, (l1 * l1 + D * D - l2 * l2) / (2 * l1 * D))));
            V3 b = pole; b.AddScaled(a, -pole.Dot(a)); if (b.LengthSq() < 1e-8) b.Set(0, 1, 0); b.Normalize();
            knee = root; knee.AddScaled(a, l1 * M.Cos(ang)); knee.AddScaled(b, l1 * M.Sin(ang));
            end = root; end.AddScaled(a, D);
        }

        public static void Fabrik(V3[] J, int j0, double[] lens, int l0, int n, V3 root, V3 target, V3 pole, double bias)
        {
            double total = 0; for (int i = 0; i < n; i++) total += lens[l0 + i];
            for (int i = 1; i < n; i++) J[j0 + i].AddScaled(pole, bias * lens[l0 + i - 1]);
            J[j0] = root;
            V3 a;
            if (root.Dist(target) >= total * 0.999)
            {
                a = V3.Sub(target, root); a.Normalize();
                for (int i = 0; i < n; i++) { V3 q = J[j0 + i]; q.AddScaled(a, lens[l0 + i]); J[j0 + i + 1] = q; }
                return;
            }
            for (int it = 0; it < 12; it++)
            {
                J[j0 + n] = target;
                for (int i = n - 1; i >= 0; i--) { a = V3.Sub(J[j0 + i], J[j0 + i + 1]); double l = a.Length(); if (l == 0) l = 1; V3 q = J[j0 + i + 1]; q.AddScaled(a, lens[l0 + i] / l); J[j0 + i] = q; }
                J[j0] = root;
                for (int i = 0; i < n; i++) { a = V3.Sub(J[j0 + i + 1], J[j0 + i]); double l = a.Length(); if (l == 0) l = 1; V3 q = J[j0 + i]; q.AddScaled(a, lens[l0 + i] / l); J[j0 + i + 1] = q; }
                if (J[j0 + n].DistSq(target) < 1e-6) break;
            }
        }
    }
}
