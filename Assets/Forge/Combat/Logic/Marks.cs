// Forge.Combat.Logic: what a pattern draws on the floor, as commands — the combat page's seg, seg3, arc, lane, disc, fan, thick,
// head, cross and dome (games/the-maw/combat/index.html), not drawn here: a pattern says what it means (a tell in amber, what hurts in
// red, the rest in ink; Hatch: the faint twin of the colour, used to fill an area), and whoever shows the fight replays the list
// (CombatArena, through Forge.Tank.TankMarks, which has the same shapes by the same names).
//
// One list per tick: CombatSession clears it, the patterns fill it, and it stands until the next tick (the page's lastMarks: it
// is what is on screen while a hit holds the world still).
using System;

namespace Forge.Combat
{
    public enum MarkTint : byte { Ink = 0, Amber = 1, Red = 2 }

    public enum MarkShape : byte
    {
        /// <summary>A line (X, Y) to (A, B).</summary>
        Seg,
        /// <summary>A line whose ends stand C and D tank units above the floor.</summary>
        Seg3,
        /// <summary>An arc round (X, Y) of radius A from angle B to C; Dash: every other piece is left out.</summary>
        Arc,
        /// <summary>A lane from (X, Y) along angle A, B long and C to each side: two sides, the far end, hatched.</summary>
        Lane,
        /// <summary>A disc round (X, Y) of radius A, as fifteen diagonal lines.</summary>
        Disc,
        /// <summary>A wedge round (X, Y) of radius A from angle B to C: N + 1 spokes.</summary>
        Fan,
        /// <summary>A line (X, Y) to (A, B) drawn three wide, C apart.</summary>
        Thick,
        /// <summary>An arrow head at (X, Y) pointing along A, B long.</summary>
        Head,
    }

    public struct MarkCmd
    {
        public MarkShape Shape;
        public MarkTint Tint;
        /// <summary>The colour's faint twin (the page's 'ambf' and 'redf' lists, drawn at 0.3): an area's fill.</summary>
        public bool Hatch;
        public bool Dash;
        public double X, Y, A, B, C, D;
        public int N;
        /// <summary>How far above the floor it is drawn, tank units (the page's LIFT when it was drawn). A Seg3 carries its two heights itself (C, D) and has 0 here.</summary>
        public double H;
    }

    public sealed class MarkList
    {
        public MarkCmd[] Items = new MarkCmd[128];
        public int Count;
        /// <summary>The page's LIFT: every mark drawn while it is set stands this far above the floor (tank units). Seg3 is not moved by it. Clear puts it back to 0.</summary>
        public double Lift;

        public void Clear() { Count = 0; Lift = 0.0; }

        void Push(MarkShape s, MarkTint t, bool hatch, double x, double y, double a, double b, double c, double d, int n, bool dash)
        {
            if (Count == Items.Length) Array.Resize(ref Items, Count * 2);
            Items[Count++] = new MarkCmd { Shape = s, Tint = t, Hatch = hatch, Dash = dash, X = x, Y = y, A = a, B = b, C = c, D = d, N = n, H = s == MarkShape.Seg3 ? 0.0 : Lift };
        }

        public void Seg(MarkTint t, double x0, double y0, double x1, double y1, bool hatch = false) { Push(MarkShape.Seg, t, hatch, x0, y0, x1, y1, 0, 0, 0, false); }
        public void Seg3(MarkTint t, double x0, double y0, double h0, double x1, double y1, double h1) { Push(MarkShape.Seg3, t, false, x0, y0, x1, y1, h0, h1, 0, false); }
        public void Arc(MarkTint t, double x, double y, double r, double a0, double a1, bool dash = false) { Push(MarkShape.Arc, t, false, x, y, r, a0, a1, 0, 0, dash); }
        public void Ring(MarkTint t, double x, double y, double r, bool dash = false) { Arc(t, x, y, r, 0.0, Math.PI * 2.0, dash); }
        public void Lane(MarkTint t, double x, double y, double ang, double len, double half) { Push(MarkShape.Lane, t, false, x, y, ang, len, half, 0, 0, false); }
        /// <summary>A hatched disc: an area. (The page only ever fills with the faint colours.)</summary>
        public void Disc(MarkTint t, double x, double y, double r) { Push(MarkShape.Disc, t, true, x, y, r, 0, 0, 0, 0, false); }
        public void Fan(MarkTint t, double x, double y, double r, double a0, double a1, int n) { Push(MarkShape.Fan, t, true, x, y, r, a0, a1, 0, n, false); }
        public void Thick(MarkTint t, double x0, double y0, double x1, double y1, double w) { Push(MarkShape.Thick, t, false, x0, y0, x1, y1, w, 0, 0, false); }
        public void Head(MarkTint t, double x, double y, double ang, double size) { Push(MarkShape.Head, t, false, x, y, ang, size, 0, 0, 0, false); }
        /// <summary>A small cross: where something is going.</summary>
        public void Cross(MarkTint t, double x, double y, double r) { Seg(t, x - r, y - r, x + r, y + r); Seg(t, x - r, y + r, x + r, y - r); }

        /// <summary>
        /// The page's dome(c, x, y, r, h): a swelling of the ground r across and h high — four rings, each higher and smaller (a
        /// quarter circle in section), and six ribs up it.
        /// </summary>
        public void Dome(MarkTint t, double x, double y, double r, double h)
        {
            double was = Lift;
            for (int i = 0; i < 4; i++) { double a = i / 4.0 * Math.PI / 2.0; Lift = h * Math.Sin(a); Arc(t, x, y, r * Math.Cos(a), 0.0, Math.PI * 2.0); }
            Lift = was;
            for (int m = 0; m < 6; m++)
            {
                double a = m / 6.0 * Math.PI * 2.0, ca = Math.Cos(a), sa = Math.Sin(a);
                for (int i = 0; i < 4; i++)
                {
                    double a0 = i / 4.0 * Math.PI / 2.0, a1 = (i + 1) / 4.0 * Math.PI / 2.0;
                    Seg3(t, x + ca * r * Math.Cos(a0), y + sa * r * Math.Cos(a0), h * Math.Sin(a0), x + ca * r * Math.Cos(a1), y + sa * r * Math.Cos(a1), h * Math.Sin(a1));
                }
            }
        }

        /// <summary>One line of a mark: its colour (faint: the colour's hatching twin), and its two ends with their heights above the floor, tank units.</summary>
        public delegate void Line(MarkTint tint, bool faint, double x0, double y0, double h0, double x1, double y1, double h1);

        /// <summary>
        /// Every command as the lines the page draws for it (its seg, seg3, arc, lane, disc, fan, thick, head, to the segment):
        /// what CombatArena hands to TankMarks, and what the tests count against the page's own buffers.
        /// </summary>
        public void Expand(Line line)
        {
            for (int q = 0; q < Count; q++)
            {
                MarkCmd c = Items[q]; MarkTint t = c.Tint; bool f = c.Hatch; double h = c.H;
                switch (c.Shape)
                {
                    case MarkShape.Seg: line(t, f, c.X, c.Y, h, c.A, c.B, h); break;
                    case MarkShape.Seg3: line(t, f, c.X, c.Y, c.C, c.A, c.B, c.D); break;
                    case MarkShape.Arc:
                    {
                        double a0 = c.B, a1 = c.C, r = c.A; int n = Math.Max(4, (int)Math.Ceiling(Math.Abs(a1 - a0) / 0.09));
                        for (int i = 0; i < n; i++)
                        {
                            if (c.Dash && (i & 1) != 0) continue;
                            double a = a0 + (a1 - a0) * i / n, b = a0 + (a1 - a0) * (i + 1) / n;
                            line(t, f, c.X + Math.Cos(a) * r, c.Y + Math.Sin(a) * r, h, c.X + Math.Cos(b) * r, c.Y + Math.Sin(b) * r, h);
                        }
                        break;
                    }
                    case MarkShape.Lane:
                    {
                        double len = c.B, half = c.C, cx = Math.Cos(c.A), sy = Math.Sin(c.A), nx = -sy * half, ny = cx * half, x = c.X, y = c.Y;
                        line(t, false, x + nx, y + ny, h, x + cx * len + nx, y + sy * len + ny, h);
                        line(t, false, x - nx, y - ny, h, x + cx * len - nx, y + sy * len - ny, h);
                        line(t, false, x + cx * len + nx, y + sy * len + ny, h, x + cx * len - nx, y + sy * len - ny, h);
                        if (t == MarkTint.Ink) break;   // ink has no faint twin: no hatching
                        for (double d = half; d < len; d += half * 1.6) line(t, true, x + cx * d + nx, y + sy * d + ny, h, x + cx * (d - half) - nx, y + sy * (d - half) - ny, h);
                        break;
                    }
                    case MarkShape.Disc:
                    {
                        const double k = 0.70710678118654752; double r = c.A;
                        for (int i = -7; i <= 7; i++)
                        {
                            double o = i / 7.5 * r, hh = Math.Sqrt(r * r - o * o);
                            line(t, f, c.X + o * k - hh * k, c.Y - o * k - hh * k, h, c.X + o * k + hh * k, c.Y - o * k + hh * k, h);
                        }
                        break;
                    }
                    case MarkShape.Fan:
                    {
                        int n = Math.Max(1, c.N);
                        for (int i = 0; i <= n; i++) { double a = c.B + (c.C - c.B) * i / n; line(t, f, c.X, c.Y, h, c.X + Math.Cos(a) * c.A, c.Y + Math.Sin(a) * c.A, h); }
                        break;
                    }
                    case MarkShape.Thick:
                    {
                        double a = Math.Atan2(c.B - c.Y, c.A - c.X), nx = -Math.Sin(a) * c.C, ny = Math.Cos(a) * c.C;
                        for (int k = -1; k <= 1; k++) line(t, f, c.X + nx * k, c.Y + ny * k, h, c.A + nx * k, c.B + ny * k, h);
                        break;
                    }
                    case MarkShape.Head:
                        line(t, f, c.X, c.Y, h, c.X - Math.Cos(c.A - 0.5) * c.B, c.Y - Math.Sin(c.A - 0.5) * c.B, h);
                        line(t, f, c.X, c.Y, h, c.X - Math.Cos(c.A + 0.5) * c.B, c.Y - Math.Sin(c.A + 0.5) * c.B, h);
                        break;
                }
            }
        }

        /// <summary>How many commands of a shape are in the list.</summary>
        public int CountOf(MarkShape s)
        {
            int n = 0;
            for (int i = 0; i < Count; i++) if (Items[i].Shape == s) n++;
            return n;
        }

        /// <summary>How many commands of this colour are in the list (hatch: only the fills, or only the lines).</summary>
        public int CountOf(MarkTint t, bool hatch)
        {
            int n = 0;
            for (int i = 0; i < Count; i++) if (Items[i].Tint == t && Items[i].Hatch == hatch) n++;
            return n;
        }
    }
}
