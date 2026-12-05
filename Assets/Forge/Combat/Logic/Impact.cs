// Forge.Combat.Logic: the impact when the player is hit — the page's `impact`: a stop, two impact frames, speed lines, a camera
// knock. Only the clock and the numbers are here; CombatArena shows them.
//
//   hitstop   the world holds still 0.11 s, so the blow lands
//   frames    0 .. 0.05 s a hard black-and-white negative; 0.05 .. 0.1 s a bleached frame
//   lines     46 speed lines rush in on the player from the side the blow came from, a ring bursts off it, a cracked star at the
//             point of the blow; all gone by 0.42 s
//   knock     the camera is pushed 7 px away from the attacker (in over 0.06 s) and shakes 3.2 px, both dying as exp(-11 t);
//             done at 0.38 s
//   reduced motion: none of it but the red frame round the screen (which fades over 0.35 s).
using System;

namespace Forge.Combat
{
    public sealed class ImpactState
    {
        public const double Stop = 0.11, Frame1 = 0.05, Frame2 = 0.1, LinesEnd = 0.42, KnockEnd = 0.38, Push = 7.0, Shake = 3.2, EdgeFade = 0.35;
        public const int Lines = 46;

        /// <summary>Seconds since the blow (real time: it runs through the stop). 9: long over.</summary>
        public double T = 9.0;
        /// <summary>Seconds of hitstop left.</summary>
        public double StopLeft;
        /// <summary>The way the blow went: from the attacker to the player (unit).</summary>
        public double Ax = 1, Ay;
        public double Seed;
        public bool ReducedMotion;

        public void Start(double ax, double ay, double seed)
        {
            Ax = ax; Ay = ay; T = 0; StopLeft = ReducedMotion ? 0.0 : Stop; Seed = seed;
        }

        /// <summary>Advance by real seconds. True while the world should hold still.</summary>
        public bool Advance(double dt)
        {
            T += dt;
            if (StopLeft > 0) { StopLeft -= dt; return true; }
            return false;
        }

        /// <summary>0: none; 1: the negative; 2: the bleached frame.</summary>
        public int Frame { get { return ReducedMotion ? 0 : T < Frame1 ? 1 : T < Frame2 ? 2 : 0; } }
        public bool LinesOn { get { return !ReducedMotion && T <= LinesEnd; } }
        /// <summary>The red frame round the screen: 1 at the blow, fading.</summary>
        public double Edge { get { return T >= EdgeFade ? 0.0 : 1.0 - T / EdgeFade; } }

        /// <summary>The camera's knock, in tank units (u0: tank units per reference pixel), in the tank's plane.</summary>
        public void Knock(double u0, out double kx, out double ky)
        {
            double t = T;
            if (ReducedMotion || t > KnockEnd) { kx = ky = 0; return; }
            double e = Math.Exp(-t * 11.0), push = (t < 0.06 ? t / 0.06 : 1.0) * e * Push * u0;
            double w = Math.Sin(t * 95.0 + Seed) * e * Shake * u0, w2 = Math.Cos(t * 83.0 + Seed * 1.7) * e * Shake * u0;
            kx = Ax * push + w; ky = Ay * push + w2;
        }

        /// <summary>Speed line i of 46: its angle off `back` (the side the blow came from), where it starts and ends as shares of R0 (0.75 of the screen's longer side), and its weight 0..1.</summary>
        public void Line(int i, out double angle, out double near, out double far, out double weight)
        {
            double k = T / LinesEnd;
            double r = Math.Sin(Seed + i * 12.9898) * 43758.5453, f = r - Math.Floor(r);
            angle = (f - 0.5) * 2.6 * (0.6 + 0.4 * ((i * 7) % 5) / 4.0);
            near = (0.14 + 0.25 * ((i * 13) % 7) / 6.0) * (1.0 - 0.35 * k);
            far = near + (0.35 + 0.5 * f);
            weight = f;
        }
    }
}
