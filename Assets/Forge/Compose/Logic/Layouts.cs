// Forge.Compose: Bestiary Forge's plan format (world/forges/bestiary-forge/index.html): a creature as a list of placements in
// paint order on a 400-wide canvas with the centre line at x = 200, and the two things that make them.
//   { part, x, y, scale, rotate, flipY }                                   a part, its centre at x, y (centre parts sit on x = 200)
//   { array: id, cx, cy, count, radius, from, to, spin, scale, taper }     a fan of one left part (angles from straight up, negative = left)
//   { ring: id, ... }                                                      copies of any part round a centre, not mirrored (kit-creatures.json)
//   { part, free: true }                                                   a part put exactly there, not mirrored
// Expand turns fans and rings into single placements; Shuffle is the page's "Shuffle": a spine of centre parts with limbs hung
// off the joints, from a seed.
using System;
using System.Collections.Generic;
using Forge.Core;

namespace Forge.Compose
{
    public sealed class LayoutItem
    {
        public string kind = "part";         // part | array | ring
        public string part;
        public double x = 200, y, scale = 1, rotate;
        public bool flipY, free;
        public double cx = 200, cy = 200, radius = 60, from = -150, to = -30, spin, taper;
        public int count = 3;
        public bool ringFromTo;              // a ring that gave from / to (else 0..360)
        public LayoutItem Clone() { return (LayoutItem)MemberwiseClone(); }
    }

    public static class Layouts
    {
        static double Clamp(double v, double a, double b) { return Math.Min(b, Math.Max(a, double.IsNaN(v) || double.IsInfinity(v) ? a : v)); }

        /// <summary>
        /// Fans and rings as single placements. bestiary: the page's expand() (its clamps; taper measured from the middle of the fan).
        /// Otherwise the kit-creatures tool's reading (world/forges/fish-tool/compose-kit-creature.py: no clamps, taper from the first
        /// copy, rings). The two differ, as they do on the web.
        /// </summary>
        public static List<LayoutItem> Expand(IList<LayoutItem> placements, bool bestiary = true, Func<string, bool> known = null)
        {
            var o = new List<LayoutItem>();
            foreach (var pl in placements)
            {
                if (pl.kind != "array" && pl.kind != "ring") { o.Add(pl); continue; }
                if (known != null && !known(pl.part)) continue;
                if (pl.kind == "array" && bestiary)
                {
                    int n = (int)Clamp(JsRound(pl.count), 1, 12); double r = Clamp(pl.radius, 0, 200);
                    double a0 = Clamp(pl.from, -180, 180), a1 = Clamp(pl.to, -180, 180);
                    for (int i = 0; i < n; i++)
                    {
                        double t = n == 1 ? 0.5 : (double)i / (n - 1), th = a0 + (a1 - a0) * t, rad = th * Math.PI / 180;
                        o.Add(new LayoutItem { part = pl.part, x = pl.cx + r * Math.Sin(rad), y = pl.cy - r * Math.Cos(rad), rotate = th + pl.spin, scale = pl.scale * (1 + pl.taper * (t - 0.5)), flipY = pl.flipY });
                    }
                }
                else
                {
                    int n = pl.count; bool ring = pl.kind == "ring";
                    double a0 = ring && !pl.ringFromTo ? 0 : pl.from, a1 = ring && !pl.ringFromTo ? 360 : pl.to; bool full = ring && Math.Abs(a1 - a0) >= 360;
                    for (int i = 0; i < n; i++)
                    {
                        double t = full ? (double)i / n : (n > 1 ? (double)i / (n - 1) : 0.5), a = a0 + (a1 - a0) * t, rad = a * Math.PI / 180;
                        o.Add(new LayoutItem { part = pl.part, x = pl.cx + pl.radius * Math.Sin(rad), y = pl.cy - pl.radius * Math.Cos(rad), scale = pl.scale * (1 + pl.taper * t), rotate = a + pl.spin, flipY = pl.flipY, free = ring });
                    }
                }
            }
            return o;
        }

        static double JsRound(double v) { return Math.Floor(v + 0.5); }

        /// <summary>
        /// shuffleLayout(pool, seed): a free, instant assembly. pool: the parts of the picked sheets, in the kit's order (the page
        /// keeps the 120 largest when there are more: PoolFor). Limbs come first in the result so the body paints on top.
        /// The page draws the seed with Math.floor(Math.random() * 1e9); here it is given.
        /// </summary>
        public static List<LayoutItem> Shuffle(IList<ComposePart> pool, uint seed)
        {
            var R = Web.Rng(seed);
            var centers = new List<ComposePart>(); var halos = new List<ComposePart>(); var limbs = new List<ComposePart>();
            foreach (var p in pool)
            {
                if (p.side == "center" && p.w < 180 && p.h > 14) centers.Add(p);
                if (p.side == "center" && p.w > 150 && Math.Abs(p.w - p.h) < p.w * 0.25) halos.Add(p);
                if (p.side == "left" && Math.Max(p.w, p.h) > 24) limbs.Add(p);
            }
            var o = new List<LayoutItem>();
            if (centers.Count == 0 && limbs.Count == 0) return o;
            var joints = new List<double[]>();   // y, w
            double y = 34 + R.Next() * 20;
            ComposePart seg0 = null, seg1 = null;
            if (centers.Count > 0) { seg0 = Web.Pick(ref R, centers); seg1 = Web.Pick(ref R, centers); }
            int n = centers.Count > 0 ? 3 + (int)Math.Floor(R.Next() * 4) : 0;
            for (int i = 0; i < n && y < 350; i++)
            {
                var p = i == 0 ? Web.Pick(ref R, centers) : i == n - 1 ? Web.Pick(ref R, centers) : (i % 2 == 0 ? seg0 : seg1);
                double s = Clamp(Math.Min(90 / p.w, 110 / p.h) * (0.7 + R.Next() * 0.4), 0.3, 1.4);
                double h = p.h * s;
                if (y + h > 376) break;
                o.Add(new LayoutItem { part = p.id, x = 200, y = y + h / 2, scale = s });
                joints.Add(new[] { y + h * (0.3 + R.Next() * 0.4), p.w * s });
                y += h * (0.82 + R.Next() * 0.1);
            }
            if (halos.Count > 0 && R.Next() < 0.45 && o.Count > 0)
            {
                var hp = Web.Pick(ref R, halos); double s = Clamp(170 / hp.w * (0.8 + R.Next() * 0.5), 0.3, 1.5);
                o.Insert(0, new LayoutItem { part = hp.id, x = 200, y = o[0].y + 10, scale = s });
            }
            int pairs = limbs.Count > 0 ? 2 + (int)Math.Floor(R.Next() * 3) : 0;
            if (joints.Count == 0) joints.Add(new[] { 200.0, 30.0 });
            for (int i = 0; i < pairs; i++)
            {
                var p = Web.Pick(ref R, limbs);
                int ji = (int)Math.Floor((i + 0.5) * joints.Count / pairs);
                var j = ji >= 0 && ji < joints.Count ? joints[ji] : joints[(int)Math.Floor(R.Next() * joints.Count)];
                double s = Clamp(Math.Min(150 / p.w, 140 / p.h) * (0.55 + R.Next() * 0.5), 0.25, 1.6);
                double rot = (R.Next() - 0.5) * 60;
                double x = 200 - j[1] / 2 - p.w * s / 2 + 10;
                if (x - p.w * s / 2 < 14) { s = Math.Max(0.25, (200 - j[1] / 2 - 4) / p.w); x = 200 - j[1] / 2 - p.w * s / 2 + 6; }
                o.Add(new LayoutItem { part = p.id, x = x, y = j[0], scale = s, rotate = rot, flipY = R.Next() < 0.2 });
            }
            // limbs paint before the spine so the body sits on top
            var side = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var p in pool) side[p.id] = p.side;
            var res = new List<LayoutItem>();
            foreach (var it in o) if (side[it.part] == "left") res.Add(it);
            foreach (var it in o) if (side[it.part] != "left") res.Add(it);
            return res;
        }

        /// <summary>The page's poolFor: the parts of the picked sheets, the 120 largest when there are more, in id order.</summary>
        public static List<ComposePart> PoolFor(ComposeKit kit, IList<string> sheets, int max = 120)
        {
            var pool = new List<ComposePart>();
            foreach (var p in kit.Parts) if (sheets.Contains(p.sheet)) pool.Add(p);
            if (pool.Count > max)
            {
                var idx = new List<KeyValuePair<int, ComposePart>>();
                for (int i = 0; i < pool.Count; i++) idx.Add(new KeyValuePair<int, ComposePart>(i, pool[i]));
                idx.Sort((a, b) => { double d = b.Value.w * b.Value.h - a.Value.w * a.Value.h; return d < 0 ? -1 : d > 0 ? 1 : a.Key.CompareTo(b.Key); });
                pool = new List<ComposePart>();
                for (int i = 0; i < max; i++) pool.Add(idx[i].Value);
                pool.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            }
            return pool;
        }

        /// <summary>
        /// A layout as placements the rig and the drawing read (the page's placeFrag): a centre part sits on x = 200 and stands upright
        /// (or exactly upside down); a left part is mirrored unless free.
        /// </summary>
        public static List<Placed> ToPlaced(IList<LayoutItem> layout, Func<string, ComposePart> byId, bool bestiary = true)
        {
            var o = new List<Placed>();
            foreach (var pl in Expand(layout, bestiary, id => byId(id) != null))
            {
                var p = byId(pl.part); if (p == null) continue;
                bool centre = p.side == "center";
                double s = bestiary ? Clamp(pl.scale, 0.15, 5) : pl.scale;
                double rot;
                if (centre && bestiary && !pl.free) rot = Math.Abs(((pl.rotate % 360) + 360) % 360 - 180) < 1 ? 180 : 0;
                else rot = bestiary ? Clamp(pl.rotate, -180, 180) : pl.rotate;
                var q = new Placed { part = p.id, scale = s, rot = rot, role = "cell", cell = "p" + o.Count, y = bestiary ? Clamp(pl.y, -4000, 4000) : pl.y };
                if (pl.free) { q.side = "l"; q.free = true; q.x = pl.x; }
                else if (centre) { q.side = "c"; q.x = 200; }
                else { q.side = "l"; q.x = bestiary ? Clamp(pl.x, -400, 230) : pl.x; }
                // flipY turns the part over top to bottom: the same as a half turn and a left-right flip
                if (pl.flipY) { q.rot += 180; q.flip = true; }
                o.Add(q);
            }
            return o;
        }
    }
}
