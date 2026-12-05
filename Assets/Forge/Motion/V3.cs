// Forge.Motion: the vector the motion layer works in. Doubles, as the web's numbers are, with the same operations in the
// same order as creature-body.js's own V3 (so a port of a line of JavaScript rounds the way the line did).
// A plain struct of three doubles: an array of these is already the flat layout a Burst job would want.
using System;

namespace Forge.Motion
{
    public struct V3
    {
        public double x, y, z;

        public V3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }

        public void Set(double X, double Y, double Z) { x = X; y = Y; z = Z; }
        public void Add(V3 v) { x += v.x; y += v.y; z += v.z; }
        /// <summary>this += v * s</summary>
        public void AddScaled(V3 v, double s) { x += v.x * s; y += v.y * s; z += v.z * s; }
        public void Mul(double s) { x *= s; y *= s; z *= s; }
        /// <summary>As the web's divideScalar: a multiply by 1 / s (not three divisions; the rounding differs).</summary>
        public void Div(double s) { double k = 1 / s; x *= k; y *= k; z *= k; }
        public double Dot(V3 v) { return x * v.x + y * v.y + z * v.z; }
        public double LengthSq() { return x * x + y * y + z * z; }
        public double Length() { return Math.Sqrt(x * x + y * y + z * z); }
        /// <summary>Unit length, unless it is shorter than 1e-12 (then it is left alone).</summary>
        public void Normalize() { double l = Length(); if (l > 1e-12) Div(l); }
        public double DistSq(V3 v) { double dx = x - v.x, dy = y - v.y, dz = z - v.z; return dx * dx + dy * dy + dz * dz; }
        public double Dist(V3 v) { return Math.Sqrt(DistSq(v)); }
        /// <summary>this = this + (v - this) * t</summary>
        public void LerpTo(V3 v, double t) { x = x + (v.x - x) * t; y = y + (v.y - y) * t; z = z + (v.z - z) * t; }

        public static V3 Sub(V3 a, V3 b) { return new V3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static V3 Cross(V3 a, V3 b) { return new V3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
        public static V3 Lerp(V3 a, V3 b, double t) { return new V3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t); }

        public bool IsFinite() { return Fin(x) && Fin(y) && Fin(z); }
        static bool Fin(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        public override string ToString() { return "(" + x.ToString("R") + ", " + y.ToString("R") + ", " + z.ToString("R") + ")"; }
    }

    /// <summary>The JavaScript Math functions the motion code leans on, with V8's exact arithmetic where it is arithmetic
    /// (hypot) and the platform's libm where it is not (sin, cos, atan2, acos, exp, pow: last-bit differences between machines).</summary>
    public static class M
    {
        public const double DEG = Math.PI / 180;

#if FORGE_MOTION_FUZZ
        // The console harness's sensitivity run only (never defined in Unity): every libm result is nudged by up to one unit
        // in the last place, to see how far a run drifts on a machine whose libm rounds differently.
        static uint fz = 0x1234567u;
        static double Fz(double v)
        {
            fz = fz * 1664525u + 1013904223u; uint r = (fz >> 16) % 3u;
            if (r == 0 || v == 0 || double.IsNaN(v) || double.IsInfinity(v)) return v;
            long b = BitConverter.DoubleToInt64Bits(v); b += r == 1 ? 1 : -1; return BitConverter.Int64BitsToDouble(b);
        }
        public static double Sin(double a) { return Fz(Math.Sin(a)); }
        public static double Cos(double a) { return Fz(Math.Cos(a)); }
        public static double Atan2(double y, double x) { return Fz(Math.Atan2(y, x)); }
        public static double Acos(double a) { return Fz(Math.Acos(a)); }
        public static double Exp(double a) { return Fz(Math.Exp(a)); }
        public static double Pow(double a, double b) { return Fz(Math.Pow(a, b)); }
#else
        public static double Sin(double a) { return Math.Sin(a); }
        public static double Cos(double a) { return Math.Cos(a); }
        public static double Atan2(double y, double x) { return Math.Atan2(y, x); }
        public static double Acos(double a) { return Math.Acos(a); }
        public static double Exp(double a) { return Math.Exp(a); }
        public static double Pow(double a, double b) { return Math.Pow(a, b); }
#endif

        /// <summary>JS Math.sign (C#'s throws on NaN).</summary>
        public static double Sign(double v) { return v > 0 ? 1 : v < 0 ? -1 : v; }
        /// <summary>The web's clamp: max(a, min(b, v)).</summary>
        public static double Clamp(double v, double a, double b) { return Math.Max(a, Math.Min(b, v)); }
        public static double Ease(double u) { return u * u * (3 - 2 * u); }

        /// <summary>V8's Math.hypot (scaled by the largest, Kahan-compensated sum): the same bits as Node and Chrome.</summary>
        public static double Hypot(double a, double b)
        {
            a = Math.Abs(a); b = Math.Abs(b);
            if (double.IsInfinity(a) || double.IsInfinity(b)) return double.PositiveInfinity;
            if (double.IsNaN(a) || double.IsNaN(b)) return double.NaN;
            double m = a > b ? a : b;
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
            double m = a > b ? a : b; if (c > m) m = c;
            if (m == 0) return 0;
            double sum = 0, comp = 0;
            double n = a / m, s = n * n - comp, p = sum + s; comp = (p - sum) - s; sum = p;
            n = b / m; s = n * n - comp; p = sum + s; comp = (p - sum) - s; sum = p;
            n = c / m; s = n * n - comp; p = sum + s; comp = (p - sum) - s; sum = p;
            return Math.Sqrt(sum) * m;
        }
    }
}
