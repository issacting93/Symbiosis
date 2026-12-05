// Forge.Compose: the bloom (packages/ui/bloom.js, line for line). The rosette that opens on whatever was clicked: where its options
// sit (Layout) and which options to offer (Rank: closest in shape first, spread apart so they are not near-twins).
// Nothing here is random: the same kit and the same current part give the same ring on the web and here.
//
// Numbers: ShapeDistance uses Math.Log, which comes from the machine's maths library and can differ in the last bit between the
// browser that made a fixture and Unity's Mono. Two candidates whose distances differ by that little could swap places; with the
// real kit that has not been seen (the golden tests compare whole rings exactly).
using System;
using System.Collections.Generic;

namespace Forge.Compose
{
    /// <summary>What Rank compares: a box, and optionally how densely drawn the part is (ink, 0: unknown) and its sheet (family, null: unknown).</summary>
    public struct BloomBox
    {
        public double w, h, ink;
        public string family;
        public BloomBox(double w, double h, double ink = 0, string family = null) { this.w = w; this.h = h; this.ink = ink; this.family = family; }
    }

    /// <summary>shapeDistance's weights (web opts.aspect, size, ink, family).</summary>
    public sealed class BloomWeights
    {
        public double aspect = 1, size = 0.4, ink = 0.5, family = 0.3;
    }

    public sealed class RankOptions
    {
        public int limit;                    // 0: all
        public IList<string> keep;           // ids kept at the front, in this order (the original part)
        public double? spread;               // null: 0.5 with a limit, 0 without
        public BloomWeights weights;
        public Func<string, bool> accept;
    }

    public struct BloomPoint { public double x, y, angle; }

    public sealed class BloomBounds { public double w, h; public double? pad, node; }

    public sealed class LayoutOptions
    {
        public string mode = "full";         // full | arc | hex
        public double? radius, dir, span, node;
        public double[] cell;                // hex: [w, h] of a flat-top cell (default 56 x 48)
        public BloomBounds bounds;
    }

    public sealed class BloomLayout
    {
        public double cx, cy, radius, from, to;
        public bool hasFromTo;
        public BloomPoint[] points;
    }

    public static class Bloom
    {
        const double RAD = Math.PI / 180;
        static double Clamp(double v, double a, double b) { return Math.Min(b, Math.Max(a, v)); }
        // JavaScript's (x || 1): 0 and NaN are falsy
        static double Or1(double v) { return v == 0 || double.IsNaN(v) ? 1 : v; }

        static readonly int[][] Ring1 = { new[] { 0, -2 }, new[] { 1, -1 }, new[] { 1, 1 }, new[] { 0, 2 }, new[] { -1, 1 }, new[] { -1, -1 } };
        static readonly int[][] Ring2 = { new[] { 0, -4 }, new[] { 1, -3 }, new[] { 2, -2 }, new[] { 2, 0 }, new[] { 2, 2 }, new[] { 1, 3 }, new[] { 0, 4 }, new[] { -1, 3 }, new[] { -2, 2 }, new[] { -2, 0 }, new[] { -2, -2 }, new[] { -1, -3 } };

        /// <summary>The honeycomb Compose lays its options on (packages/maw/game-ui.js RINGS): the centre, the first ring, the second, as (q, r) steps.</summary>
        public static readonly int[][] HoneyRings =
        {
            new[] { 0, 0 }, new[] { 0, -2 }, new[] { 1, -1 }, new[] { 1, 1 }, new[] { 0, 2 }, new[] { -1, 1 }, new[] { -1, -1 },
            new[] { 0, -4 }, new[] { 1, -3 }, new[] { 2, -2 }, new[] { 2, 0 }, new[] { 2, 2 }, new[] { 1, 3 }, new[] { 0, 4 }, new[] { -1, 3 }, new[] { -2, 2 }, new[] { -2, 0 }, new[] { -2, -2 }, new[] { -1, -3 },
        };

        /// <summary>GameUI.honey(n, cx, cy): the [left, top] of each 104 x 90 cell (defaults 130, 135).</summary>
        public static double[][] Honey(int n, double cx = 130, double cy = 135)
        {
            n = Math.Max(0, Math.Min(n, HoneyRings.Length));
            var o = new double[n][];
            for (int i = 0; i < n; i++) o[i] = new[] { cx + HoneyRings[i][0] * 78 - 52, cy + HoneyRings[i][1] * 45 - 45 };
            return o;
        }

        static void FitCentre(ref double cx, ref double cy, double r, BloomBounds b, double nodeDefault)
        {
            if (b == null) return;
            double pad = (b.pad ?? 8) + r + (b.node ?? nodeDefault) / 2;
            cx = Clamp(cx, pad, Math.Max(pad, b.w - pad));
            cy = Clamp(cy, pad, Math.Max(pad, b.h - pad));
        }

        /// <summary>Positions for n options round (cx, cy). Angles in degrees, 0 = right, 90 = down.</summary>
        public static BloomLayout Layout(int n, double cx, double cy, LayoutOptions opts = null)
        {
            opts = opts ?? new LayoutOptions();
            string mode = string.IsNullOrEmpty(opts.mode) ? "full" : opts.mode;
            var L = new BloomLayout();
            if (mode == "hex")
            {
                double w = opts.cell != null && opts.cell.Length >= 2 ? opts.cell[0] : 56, h = opts.cell != null && opts.cell.Length >= 2 ? opts.cell[1] : 48;
                double dx = w * 0.75, dy = h / 2;
                double reach = (n > 6 ? 2 : 1) * Math.Max(dx, h);
                FitCentre(ref cx, ref cy, reach, opts.bounds, Math.Max(w, h));
                int m = Math.Max(0, Math.Min(n, Ring1.Length + Ring2.Length));
                L.points = new BloomPoint[m];
                for (int i = 0; i < m; i++)
                {
                    int[] c = i < Ring1.Length ? Ring1[i] : Ring2[i - Ring1.Length];
                    L.points[i] = new BloomPoint { x = cx + c[0] * dx, y = cy + c[1] * dy, angle = Math.Atan2(c[1] * dy, c[0] * dx) / RAD };
                }
                L.cx = cx; L.cy = cy; L.radius = reach;
                return L;
            }
            double a0, step;
            if (mode == "arc")
            {
                double span = opts.span ?? 170, dir = opts.dir ?? 0;
                a0 = dir - span / 2; step = n > 1 ? span / (n - 1) : 0;
                if (n == 1) a0 = dir;
            }
            else { a0 = -90; step = 360.0 / Math.Max(1, n); }
            // grow the ring until neighbouring options (node px wide) do not touch
            double node = opts.node ?? (opts.bounds != null ? opts.bounds.node : null) ?? 0;
            double minR = node != 0 && n > 1 && step != 0 ? (node + 6) / (2 * Math.Sin((Math.Abs(step) * RAD) / 2)) : 0;
            double radius = Math.Max(opts.radius ?? 88, minR);
            FitCentre(ref cx, ref cy, radius, opts.bounds, 48);
            int cnt = Math.Max(0, n);
            L.points = new BloomPoint[cnt];
            for (int i = 0; i < cnt; i++)
            {
                double a = a0 + i * step;
                L.points[i] = new BloomPoint { x = cx + radius * Math.Cos(a * RAD), y = cy + radius * Math.Sin(a * RAD), angle = a };
            }
            L.cx = cx; L.cy = cy; L.radius = radius; L.from = a0; L.to = a0 + step * Math.Max(0, n - 1); L.hasFromTo = true;
            return L;
        }

        /// <summary>Which way an arc should open: away from a body's centre (bx, by).</summary>
        public static double AwayFrom(double cx, double cy, double bx, double by)
        {
            if (Math.Abs(cx - bx) < 1 && Math.Abs(cy - by) < 1) return -90;
            return Math.Atan2(cy - by, cx - bx) / RAD;
        }

        /// <summary>Shape distance between two boxes: aspect difference, then size difference (both in log space), plus ink and family where both carry them.</summary>
        public static double ShapeDistance(BloomBox a, BloomBox b, BloomWeights o = null)
        {
            double wa = o != null ? o.aspect : 1, ws = o != null ? o.size : 0.4;
            double asp = Math.Abs(Math.Log(Or1(a.h) / Or1(a.w)) - Math.Log(Or1(b.h) / Or1(b.w)));
            double size = Math.Abs(Math.Log(Math.Max(Math.Max(a.w, a.h), 1) / Math.Max(Math.Max(b.w, b.h), 1)));
            bool hasInk = a.ink != 0 && !double.IsNaN(a.ink) && b.ink != 0 && !double.IsNaN(b.ink);
            double ink = hasInk ? (o != null ? o.ink : 0.5) * Math.Abs(Math.Log(a.ink / b.ink)) : 0;
            double fam = !string.IsNullOrEmpty(a.family) && !string.IsNullOrEmpty(b.family) && a.family != b.family ? (o != null ? o.family : 0.3) : 0;
            return wa * asp + ws * size + ink + fam;
        }

        struct Scored { public string id; public double d; public int at; }

        // Array.prototype.sort is stable; List.Sort is not: ties keep their order here by the index
        static void SortByD(List<Scored> l)
        {
            for (int i = 0; i < l.Count; i++) { var s = l[i]; s.at = i; l[i] = s; }
            l.Sort((p, q) => p.d < q.d ? -1 : p.d > q.d ? 1 : p.at.CompareTo(q.at));
        }

        /// <summary>
        /// Dispersion, after Design Galleries (Marks et al. 1997): from the closest room x (1 + 3 x spread) fits, take the closest, then
        /// each time the one furthest from everything already taken; returned closest first.
        /// </summary>
        static List<Scored> Disperse(List<Scored> scored, int room, double spread, Func<string, BloomBox> box, BloomWeights o)
        {
            int nwin = Math.Min(scored.Count, (int)Math.Ceiling(room * (1 + 3 * spread)));
            var win = scored.GetRange(0, nwin);
            var boxes = new BloomBox[nwin];
            for (int i = 0; i < nwin; i++) boxes[i] = box(win[i].id);
            var far = new double[nwin]; var used = new bool[nwin];
            for (int i = 0; i < nwin; i++) far[i] = double.PositiveInfinity;
            var outv = new List<Scored>();
            int at = 0;
            for (int n = 0; n < room && n < nwin; n++)
            {
                used[at] = true; outv.Add(win[at]);
                int best = -1; double bd = -1;
                for (int i = 0; i < nwin; i++)
                {
                    if (used[i]) continue;
                    double d = ShapeDistance(boxes[at], boxes[i], o);
                    if (d < far[i]) far[i] = d;
                    if (far[i] > bd + 1e-12) { bd = far[i]; best = i; }   // ties go to the closer fit (the earlier one)
                }
                if (best < 0) break;
                at = best;
            }
            SortByD(outv);
            return outv;
        }

        /// <summary>
        /// Order candidates by shape distance to the current part (which is never among the results).
        /// candidates: ids, in the caller's order; box(id): each one's box; cur: the current part's box.
        /// </summary>
        public static List<string> Rank(IList<string> candidates, string curId, BloomBox cur, Func<string, BloomBox> box, RankOptions opts = null)
        {
            opts = opts ?? new RankOptions();
            var keep = new List<string>();
            if (opts.keep != null) foreach (var k in opts.keep) if (k != null && k != curId) keep.Add(k);
            var scored = new List<Scored>();
            foreach (var c in candidates)
            {
                if (c == curId || keep.Contains(c) || (opts.accept != null && !opts.accept(c))) continue;
                scored.Add(new Scored { id = c, d = ShapeDistance(cur, box(c), opts.weights) });
            }
            SortByD(scored);
            var front = new List<string>();
            foreach (var k in keep) if (candidates.Contains(k)) front.Add(k);
            int room = opts.limit != 0 ? Math.Max(0, opts.limit - front.Count) : scored.Count;
            double sp = opts.spread ?? (opts.limit != 0 ? 0.5 : 0);
            var picked = sp > 0 && room > 1 && scored.Count > room ? Disperse(scored, room, sp, box, opts.weights) : scored;
            var outv = new List<string>(front);
            foreach (var p in picked) outv.Add(p.id);
            if (opts.limit != 0 && outv.Count > opts.limit) outv.RemoveRange(opts.limit, outv.Count - opts.limit);
            return outv;
        }
    }
}
