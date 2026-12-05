// Forge.Kit.Bake: the few JavaScript Math functions whose exact results the bake depends on.
// The web bake (packages/parts/part-solid.js) runs in V8; matching its rounding keeps the C# port's grids, hash keys and
// subdivision counts identical to the browser's, so the triangulation comes out the same (see Tests/Fixtures).
using System;

namespace Forge.Kit.Bake
{
    public static class JsMath
    {
        /// <summary>JS Math.round: the nearest integer, halves toward +infinity (C#'s Math.Round rounds halves to even).</summary>
        public static double Round(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return x;
            double f = Math.Floor(x);
            return (x - f >= 0.5) ? f + 1 : f;
        }

        /// <summary>V8's Math.hypot (max-scaled, Kahan-compensated sum), bit-exact with Node/Chrome.</summary>
        public static double Hypot(double a, double b)
        {
            a = Math.Abs(a); b = Math.Abs(b);
            if (double.IsInfinity(a) || double.IsInfinity(b)) return double.PositiveInfinity;
            if (double.IsNaN(a) || double.IsNaN(b)) return double.NaN;
            double m = Math.Max(a, b);
            if (m == 0) return 0;
            double sum = 0, comp = 0;
            double n = a / m, s = n * n - comp, p = sum + s; comp = (p - sum) - s; sum = p;
            n = b / m; s = n * n - comp; p = sum + s; comp = (p - sum) - s; sum = p;
            return Math.Sqrt(sum) * m;
        }

        public static double Hypot(double a, double b, double c)
        {
            a = Math.Abs(a); b = Math.Abs(b); c = Math.Abs(c);
            if (double.IsInfinity(a) || double.IsInfinity(b) || double.IsInfinity(c)) return double.PositiveInfinity;
            if (double.IsNaN(a) || double.IsNaN(b) || double.IsNaN(c)) return double.NaN;
            double m = Math.Max(a, Math.Max(b, c));
            if (m == 0) return 0;
            double sum = 0, comp = 0;
            double n = a / m, s = n * n - comp, p = sum + s; comp = (p - sum) - s; sum = p;
            n = b / m; s = n * n - comp; p = sum + s; comp = (p - sum) - s; sum = p;
            n = c / m; s = n * n - comp; p = sum + s; comp = (p - sum) - s; sum = p;
            return Math.Sqrt(sum) * m;
        }

        /// <summary>The GLSL / part-solid smoothstep on [0, 1].</summary>
        public static double Smooth01(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }

        /// <summary>skin-leg.js smooth(a, b, x).</summary>
        public static double Smooth(double a, double b, double x)
        {
            double d = b - a; if (d == 0) d = 1;
            double t = Math.Max(0, Math.Min(1, (x - a) / d));
            return t * t * (3 - 2 * t);
        }
    }
}
