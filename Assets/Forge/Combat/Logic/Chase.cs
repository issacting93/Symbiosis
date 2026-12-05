// Forge.Combat.Logic: how a chaser closes — the page's Chase row (goal(q, dt)): the same attack on a different approach. Each is a
// strategy: where the chaser heads this tick, and how fast against its own speed. All but Rush and Burst mark the spot with a
// small amber cross.
using System;

namespace Forge.Combat
{
    public enum ChaseStyle : byte { Rush = 0, Predict = 1, Zigzag = 2, Burst = 3, KeepDistance = 4, CutOff = 5 }

    public interface IChase
    {
        string Name { get; }
        /// <summary>Where q heads this tick (x, y) and its speed multiplier k. dt: the pattern's clock.</summary>
        void Goal(PatternRunner r, Guest q, out double x, out double y, out double k);
        bool Marks { get; }
    }

    public static class Chase
    {
        public static readonly IChase[] Styles = { new Rush(), new Predict(), new Zigzag(), new Burst(), new KeepDistance(), new CutOff() };
        public static IChase Of(ChaseStyle s) { return Styles[(int)s]; }

        /// <summary>The page's goal(): advances the chaser's own clock, asks the style in play, marks the spot.</summary>
        public static void Goal(PatternRunner r, Guest q, double dt, out double x, out double y, out double k)
        {
            q.Mt += dt;
            var c = Of(r.Session.Move);
            c.Goal(r, q, out x, out y, out k);
            if (c.Marks) r.Marks.Cross(MarkTint.Amber, x, y, 3.0 * r.U);
        }

        /// <summary>Straight at the player (the page's "own").</summary>
        sealed class Rush : IChase
        {
            public string Name { get { return "Rush"; } }
            public bool Marks { get { return false; } }
            public void Goal(PatternRunner r, Guest q, out double x, out double y, out double k) { x = r.P.X; y = r.P.Y; k = 1.0; }
        }

        /// <summary>At where the player will be in 0.6 s of the pattern's clock.</summary>
        sealed class Predict : IChase
        {
            public string Name { get { return "Predict"; } }
            public bool Marks { get { return true; } }
            public void Goal(PatternRunner r, Guest q, out double x, out double y, out double k) { r.LeadT(0.6, out x, out y); k = 1.0; }
        }

        /// <summary>Weaving 55 px to each side, 5 rad/s, narrowing inside 60 px; 1.15 x speed.</summary>
        sealed class Zigzag : IChase
        {
            public string Name { get { return "Zigzag"; } }
            public bool Marks { get { return true; } }
            public void Goal(PatternRunner r, Guest q, out double x, out double y, out double k)
            {
                var p = r.P; double u = r.U, a = Math.Atan2(p.Y - q.Y, p.X - q.X), d = r.DistP(q.X, q.Y);
                double o = Math.Sin(q.Mt * 5.0) * 55.0 * u * Math.Min(1.0, d / (60.0 * u));
                x = p.X - Math.Sin(a) * o; y = p.Y + Math.Cos(a) * o; k = 1.15;
            }
        }

        /// <summary>Creeps at 0.1 x for 0.7 of every second, then 3.1 x.</summary>
        sealed class Burst : IChase
        {
            public string Name { get { return "Burst"; } }
            public bool Marks { get { return false; } }
            public void Goal(PatternRunner r, Guest q, out double x, out double y, out double k) { x = r.P.X; y = r.P.Y; k = q.Mt % 1.0 < 0.7 ? 0.1 : 3.1; }
        }

        /// <summary>Inside 91 px it swings round to a point 70 px off the player's far side (to one side, picked once).</summary>
        sealed class KeepDistance : IChase
        {
            public string Name { get { return "Keep distance"; } }
            public bool Marks { get { return true; } }
            public void Goal(PatternRunner r, Guest q, out double x, out double y, out double k)
            {
                var p = r.P; double u = r.U, a = Math.Atan2(p.Y - q.Y, p.X - q.X), d = r.DistP(q.X, q.Y), rr = 70.0 * u;
                x = p.X; y = p.Y; k = 1.0;
                if (d < rr * 1.3)
                {
                    if (q.Side == 0) q.Side = r.Session.Random() < 0.5 ? -1 : 1;
                    double ta = a + Math.PI + q.Side * 0.9;
                    x = p.X + Math.Cos(ta) * rr; y = p.Y + Math.Sin(ta) * rr;
                }
            }
        }

        /// <summary>To a point 90 px ahead of the player's walk (the player itself once within 14 px of that point); 1.15 x speed.</summary>
        sealed class CutOff : IChase
        {
            public string Name { get { return "Cut off"; } }
            public bool Marks { get { return true; } }
            public void Goal(PatternRunner r, Guest q, out double x, out double y, out double k)
            {
                double lx, ly; r.Lead(90.0, out lx, out ly);
                x = r.P.X; y = r.P.Y; k = 1.0;
                double dx = lx - q.X, dy = ly - q.Y;
                if (Math.Sqrt(dx * dx + dy * dy) > 14.0 * r.U) { x = lx; y = ly; k = 1.15; }
            }
        }
    }
}
