// The math the simulation rounds by. Ported from games/the-maw/engine/src/math.rs: min, max and sign follow
// JavaScript's rules (a NaN in gives NaN out; -0 is less than 0), which System.Math's do not, and `Or` is JavaScript's
// `x || fallback` for a number.
//
// sin, cos, atan2, pow and exp are the platform's (System.Math): their last digit differs between machines, as it
// does between browsers on the web, so a seed replays draw for draw on one machine and drifts apart across machines
// after a while. Hypot is written out (no System.Math.Hypot in Unity's profile): it is glibc's hypot kernel, which
// gives the same double as Rust's f64::hypot on the machine the golden fixtures were made on, and being only + - * /
// and sqrt it gives that same double everywhere.

using System;

namespace Forge.Sim
{
    public static class EcoMath
    {
        public const double Deg = Math.PI / 180.0;

        static readonly double Up = BitConverter.Int64BitsToDouble((1023L + 600L) << 52), Down = BitConverter.Int64BitsToDouble((1023L - 600L) << 52);   // 2^600, 2^-600

        public static double Sin(double x) => Math.Sin(x);
        public static double Cos(double x) => Math.Cos(x);
        public static double Atan2(double y, double x) => Math.Atan2(y, x);
        public static double Pow(double x, double y) => Math.Pow(x, y);
        public static double Exp(double x) => Math.Exp(x);

        /// <summary>Math.hypot for two numbers: infinity wins over NaN, as IEEE 754 and JavaScript have it.</summary>
        public static double Hypot(double x, double y)
        {
            double ax = Math.Abs(x), ay = Math.Abs(y);
            if (double.IsInfinity(ax) || double.IsInfinity(ay)) return double.PositiveInfinity;
            if (double.IsNaN(ax) || double.IsNaN(ay)) return double.NaN;
            if (ax < ay) { double t = ax; ax = ay; ay = t; }
            if (ay == 0.0) return ax;
            // out of the range where squares are safe: scale by a power of two (exact)
            if (ax > 1e150) return Kernel(ax * Down, ay * Down) * Up;
            if (ax < 1e-150) return Kernel(ax * Up, ay * Up) * Down;
            return Kernel(ax, ay);
        }

        // sqrt(x*x + y*y) and one correction step (glibc e_hypot.c, the path without a fused multiply-add), ax >= ay > 0
        static double Kernel(double ax, double ay)
        {
            double h = Math.Sqrt(ax * ax + ay * ay), t1, t2;
            if (h <= 2.0 * ay)
            {
                double delta = h - ay;
                t1 = ax * (2.0 * delta - ax);
                t2 = (delta - 2.0 * (ax - ay)) * delta;
            }
            else
            {
                double delta = h - ax;
                t1 = 2.0 * delta * (ax - 2.0 * ay);
                t2 = (4.0 * delta - ay) * ay + delta * delta;
            }
            h -= (t1 + t2) / (2.0 * h);
            return h;
        }

        /// <summary>Math.hypot for two numbers as V8 computes it (Chrome, Node: scale by the larger, a compensated sum of squares, one sqrt), for code ported from the page's JavaScript rather than from the engine: only / * + - and sqrt, so it is the same double everywhere, and the one Node gave the diet's golden fixtures.</summary>
        public static double HypotJs(double x, double y)
        {
            double ax = Math.Abs(x), ay = Math.Abs(y);
            if (double.IsInfinity(ax) || double.IsInfinity(ay)) return double.PositiveInfinity;
            if (double.IsNaN(ax) || double.IsNaN(ay)) return double.NaN;
            double max = ax > ay ? ax : ay;
            if (max == 0.0) return 0.0;
            double n = ax / max, sum = n * n;                       // the first term: 0 + n*n, nothing lost
            double comp = (sum - 0.0) - sum;
            n = ay / max;
            double summand = n * n - comp, prelim = sum + summand;
            return Math.Sqrt(prelim) * max;
        }

        /// <summary>Math.hypot with three numbers, as math.rs has it outside the browser.</summary>
        public static double Hypot3(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);

        static bool Negative(double a) => BitConverter.DoubleToInt64Bits(a) < 0;

        /// <summary>JavaScript's Math.min for two numbers.</summary>
        public static double Min(double a, double b)
        {
            if (double.IsNaN(a) || double.IsNaN(b)) return double.NaN;
            if (a == 0.0 && b == 0.0) return Negative(a) ? a : b;
            return a < b ? a : b;
        }

        /// <summary>JavaScript's Math.max for two numbers.</summary>
        public static double Max(double a, double b)
        {
            if (double.IsNaN(a) || double.IsNaN(b)) return double.NaN;
            if (a == 0.0 && b == 0.0) return Negative(a) ? b : a;
            return a > b ? a : b;
        }

        /// <summary>JavaScript's Math.sign: 0, -0 and NaN come back as given.</summary>
        public static double Sign(double a) => a > 0.0 ? 1.0 : a < 0.0 ? -1.0 : a;

        /// <summary>An angle brought into -pi..pi, as the tank does it.</summary>
        public static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        /// <summary>Ease v toward target at a rate, over dt.</summary>
        public static double Smooth(double v, double target, double rate, double dt) => v + (target - v) * Min(1.0, dt * rate);

        /// <summary>JavaScript's `x || fallback` for a number: the fallback when x is 0 or NaN.</summary>
        public static double Or(double x, double fallback) => x == 0.0 || double.IsNaN(x) ? fallback : x;

        /// <summary>JavaScript's truth of a number: neither 0 nor NaN.</summary>
        public static bool Truthy(double x) => x != 0.0 && !double.IsNaN(x);
    }
}
