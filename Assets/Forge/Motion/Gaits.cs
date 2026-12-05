// Forge.Motion: gaits, one set of rules for which feet may be in the air. A port of packages/motion/gaits.js.
//
// Stepping gaits (a foot steps when it has fallen too far behind, if the gait lets it):
//   Gaits.MayStep(gait, leg, legs)    alt / tetrapod: two sets take turns     ripple: wait for neighbours and the foot opposite
//                                     wave: one foot at a time                free: no coordination
// Running gaits (feet on a clock): a RunSet { slow, fast } and when each takes over (slowAt, fastAt: leg lengths a second).
//   a RunGait: duty = share of the cycle a foot is planted; Offset(row, side, rows) = the leg's place in the cycle (row 0 is the
//   front pair, rows = the last row's index); reach = leg lengths travelled per cycle; lift = swing height in leg lengths;
//   bounce, rock = how much the body bounds and pitches; beats = times per stride (2 for a trot, 1 for a gallop)
//   Gaits.Pick(set, legLengthsPerSecond)  -> 0 walk, 1 the slow gait, 2 the fast one
//   Gaits.Auto(pairs)                     -> the RunSet that suits a body with that many leg pairs (null: it never runs)
//   Gaits.Swing(gait, phase, row, side, rows) -> -1 while the foot is planted, else 0..1 through its swing
//
// The web's offset functions are closures; here each is one of three shapes with two numbers (OffsetKind), which is all the
// web's six gaits use, and the arithmetic of each shape is the web's own.
using System;

namespace Forge.Motion
{
    public enum StepGait : byte { Alt = 0, Tetrapod = 1, Ripple = 2, Wave = 3, Free = 4 }

    public enum OffsetKind : byte
    {
        /// <summary>((row + (left ? 0 : 1)) % 2) * 0.5: diagonal pairs together (a trot).</summary>
        Diagonal = 0,
        /// <summary>(1 - row / rows) * a + (left ? 0 : b): hind pair, then fore, each foot b after its partner (gallop, bound).</summary>
        HindFirst = 1,
        /// <summary>(row == 0 ? a : 0) + (left ? 0 : b): a lateral sequence (lope); with a = 0, same-side legs together (pace).</summary>
        Lateral = 2,
    }

    public struct RunGait
    {
        public string name;
        public double duty, reach, lift, bounce, rock;
        public int beats;
        public OffsetKind kind;
        public double a, b;

        public double Offset(int row, int side, int rows)
        {
            switch (kind)
            {
                case OffsetKind.Diagonal: return ((row + (side > 0 ? 0 : 1)) % 2) * 0.5;
                case OffsetKind.HindFirst: return (1 - (double)row / rows) * a + (side > 0 ? 0 : b);
                default: return (row == 0 ? a : 0) + (side > 0 ? 0 : b);
            }
        }
    }

    public sealed class RunSet
    {
        public string name;
        public double walkBelow, fastAbove, slowAt, fastAt;
        public RunGait slow, fast;
    }

    public static class Gaits
    {
        public static readonly RunSet Horse = new RunSet
        {
            name = "horse", walkBelow = 0.3, fastAbove = 0.72, slowAt = 2.2, fastAt = 3.6,
            slow = new RunGait { name = "trot", duty = 0.46, reach = 1.3, lift = 0.22, bounce = 0.045, rock = 0.015, beats = 2, kind = OffsetKind.Diagonal },
            fast = new RunGait { name = "gallop", duty = 0.38, reach = 1.9, lift = 0.3, bounce = 0.08, rock = 0.1, beats = 1, kind = OffsetKind.HindFirst, a = 0.55, b = 0.1 },
        };
        public static readonly RunSet Cat = new RunSet
        {
            name = "cat", walkBelow = 0.28, fastAbove = 0.7, slowAt = 1.5, fastAt = 3.2,
            slow = new RunGait { name = "lope", duty = 0.62, reach = 1.15, lift = 0.17, bounce = 0.02, rock = 0.025, beats = 1, kind = OffsetKind.Lateral, a = 0.25, b = 0.5 },
            fast = new RunGait { name = "bound", duty = 0.34, reach = 2.2, lift = 0.26, bounce = 0.085, rock = 0.14, beats = 1, kind = OffsetKind.HindFirst, a = 0.5, b = 0.06 },
        };
        public static readonly RunSet Strider = new RunSet
        {
            name = "strider", walkBelow = 0.35, fastAbove = 0.8, slowAt = 2.4, fastAt = 4,
            slow = new RunGait { name = "pace", duty = 0.5, reach = 1.1, lift = 0.16, bounce = 0.02, rock = 0.0, beats = 2, kind = OffsetKind.Lateral, a = 0, b = 0.5 },
            fast = new RunGait { name = "bound", duty = 0.4, reach = 1.6, lift = 0.24, bounce = 0.07, rock = 0.12, beats = 1, kind = OffsetKind.HindFirst, a = 0.5, b = 0 },
        };

        public static RunSet ByName(string name)
        {
            return name == "horse" ? Horse : name == "cat" ? Cat : name == "strider" ? Strider : null;
        }

        public static StepGait StepGaitOf(string name)
        {
            switch (name)
            {
                case "free": return StepGait.Free;
                case "wave": return StepGait.Wave;
                case "ripple": return StepGait.Ripple;
                case "tetrapod": return StepGait.Tetrapod;
                default: return StepGait.Alt;
            }
        }

        /// <summary>May leg `l` lift now?</summary>
        public static bool MayStep(StepGait gait, int l, Leg[] legs, int count)
        {
            if (gait == StepGait.Free) return true;
            for (int k = 0; k < count; k++)
            {
                if (!legs[k].stepping || k == l) continue;
                if (gait == StepGait.Wave) return false;
                if (gait == StepGait.Ripple)
                {
                    if ((legs[k].side == legs[l].side && Math.Abs(legs[k].i - legs[l].i) == 1) || (legs[k].i == legs[l].i && legs[k].side != legs[l].side)) return false;
                }
                else if (legs[k].group != legs[l].group) return false;   // alt, tetrapod
            }
            return true;
        }

        /// <summary>The gait to run at that speed: 0 none (walk), 1 slow, 2 fast.</summary>
        public static int Pick(RunSet run, double v)
        {
            return run == null ? 0 : v > run.fastAt ? 2 : v > run.slowAt ? 1 : 0;
        }

        /// <summary>Four legs trot and gallop; six or eight pace and bound; a centipede never runs, it ripples faster.</summary>
        public static RunSet Auto(int pairs)
        {
            return pairs == 2 ? Horse : pairs == 3 || pairs == 4 ? Strider : null;
        }

        public static double Swing(ref RunGait gait, double phase, int row, int side, int rows)
        {
            double ph = (((phase + gait.Offset(row, side, Math.Max(1, rows))) % 1) + 1) % 1;
            return ph < gait.duty ? -1 : (ph - gait.duty) / (1 - gait.duty);
        }
    }
}
