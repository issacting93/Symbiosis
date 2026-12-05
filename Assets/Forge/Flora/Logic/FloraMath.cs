// Forge.Flora.Logic: the JavaScript Math functions the web's plant generators lean on, with JavaScript's own results where C#'s
// differ (Math.round rounds halves up; Math.hypot is V8's scaled, compensated sum), and one place through which every libm call
// goes (sin, cos, atan2, acos, exp, pow). Those six can differ in the last bit between V8 and the machine's libm; the golden
// tests' console harness defines FLORA_PERTURB to nudge them by a few parts in 10^16 and measure how far a plant moves.
using System;

namespace Forge.Flora
{
    public static class FloraMath
    {
        public const double TAU = Math.PI * 2, DEG = Math.PI / 180, GOLD = 137.508 * DEG;

        /// <summary>JS Math.round: the nearest whole number, halves toward +infinity.</summary>
        public static double Round(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return x;
            double f = Math.Floor(x);
            return (x - f >= 0.5) ? f + 1 : f;
        }

        /// <summary>V8's Math.hypot for two numbers.</summary>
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

        /// <summary>V8's Math.hypot for three numbers.</summary>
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

#if FLORA_PERTURB
        // the harness only: each libm result is moved by up to `Nudge` of itself, a different amount each call
        public static double Nudge = 0;
        static uint _n = 12345;
        static double P(double v) { if (Nudge == 0) return v; _n = _n * 1664525u + 1013904223u; return v * (1 + ((_n >> 8) / 16777216.0 - 0.5) * 2 * Nudge); }
        public static double Sin(double x) { return P(Math.Sin(x)); }
        public static double Cos(double x) { return P(Math.Cos(x)); }
        public static double Atan2(double y, double x) { return P(Math.Atan2(y, x)); }
        public static double Acos(double x) { return P(Math.Acos(x)); }
        public static double Exp(double x) { return P(Math.Exp(x)); }
        public static double Pow(double x, double y) { return P(Math.Pow(x, y)); }
#else
        public static double Sin(double x) { return Math.Sin(x); }
        public static double Cos(double x) { return Math.Cos(x); }
        public static double Atan2(double y, double x) { return Math.Atan2(y, x); }
        public static double Acos(double x) { return Math.Acos(x); }
        public static double Exp(double x) { return Math.Exp(x); }
        public static double Pow(double x, double y) { return Math.Pow(x, y); }
#endif
    }
}
