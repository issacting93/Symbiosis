// Forge.Flora.Logic: a planting — a community of plants described as roles, not code. A port of packages/flora/flora-planting.js.
//
//   planting = { id, name, seed, footprint: { shape, w, d }, density, roles: [role] }
//     footprint.shape   "mound" (an oval, r 0 at the middle, 1 at the edge), "ring" (r 0 on the ring's line, 1 at its two edges, the middle
//                       empty), "drift" (a long tapering oval), "floor" (the whole rectangle in patches; r is how far into a patch's edge)
//     footprint.w, d    its width and depth in bodies
//     density           a multiplier on every role's count
//   role = { id, label, count, where: [r0, r1], size: [a, b], rise, colours: [[r,g,b]], grow, sway, plants: [{ key, w, part }] }
//     where             the band of r this role stands in (0..1, a little past 1 reaches out beyond the edge)
//     size              a random scale between a and b (1: the recipe as drawn)
//     rise              0..1: how much taller a plant is toward the middle (r 0) than at the edge
//     colours           a plant takes one at random, a little varied
//     grow              0..1: when this role grows in (0 first); plants nearer the middle grow a little before those at the edge
//     plants            recipes by preset key, chosen by weight w; part: a drawn part's id put in every leaf place (FloraGrow.Swap)
//   The four roles: centre (stands in the middle and gives the planting its height), edge (reaches out past the edge: the outline),
//   filler (fills the ground between), accent (a few bright things through it: flowers, berries).
//
//   var stood = new FloraPlanting(lib).Stand(planting, W, H, U);     // stood.list: for FloraField.Set, centred in W x H (tank units, U a body)
//
// The starting plantings (Fern mound, Meadow drift, Fern ring, Autumn floor) are data: FloraLibrary.Plantings.
// The same random stream as the web's (rng((seed || 7) * 7919 + 13)) and the same order of draws: the same planting stands the same.
using System;
using System.Collections.Generic;

namespace Forge.Flora
{
    public sealed class FloraStood
    {
        public readonly List<FloraStand> list = new List<FloraStand>();
        public int kinds;
        /// <summary>Forest only: where the trees stand.</summary>
        public readonly List<double[]> trees = new List<double[]>();
        public PlantDef first;
    }

    public sealed class FloraPlanting
    {
        readonly FloraLibrary lib;
        readonly Dictionary<string, PlantDef> cache = new Dictionary<string, PlantDef>(StringComparer.Ordinal);   // grown recipes by key, seed and part: changing a colour or a count does not grow anything again
        public FloraPlanting(FloraLibrary lib) { this.lib = lib; }

        public PlantDef Grown(string key, string part, int seed)
        {
            string id = key + "|" + (part ?? "") + "|" + seed; PlantDef d;
            if (cache.TryGetValue(id, out d)) return d;
            var b = lib.Preset(key); if (b == null) return null;
            bool swap = !string.IsNullOrEmpty(part) && lib.Shapes.HasDrawn(part);
            var r = swap ? FloraGrow.Swap(b, part) : b.Clone();
            r.Set("key", key + (!string.IsNullOrEmpty(part) ? "+" + part : "") + "-s" + seed); r.Set("seed", seed);
            d = FloraGrow.Grow(r, lib.Shapes); cache[id] = d; return d;
        }
        /// <summary>A part drawn again: what was grown from it goes.</summary>
        public void Forget(string part = null)
        {
            if (part == null) { cache.Clear(); return; }
            var gone = new List<string>(); foreach (string k in cache.Keys) if (k.Split('|')[1] == part) gone.Add(k);
            foreach (string k in gone) cache.Remove(k);
        }

        /// <summary>Where a footprint puts a plant: x, y, r in bodies from the middle.</summary>
        public static void Sample(FloraValue fp, FloraGrow.Rand rnd, out double x, out double y, out double r)
        {
            double fw = fp.Num("w", 0), fd = fp.Num("d", 0), w = fw / 2, d = fd / 2; string shape = fp.Str("shape", "mound");
            if (shape == "ring") { double a = rnd.N() * 6.283, rr = 0.5 + rnd.N() * 0.5; x = Math.Cos(a) * rr * w; y = Math.Sin(a) * rr * d; r = Math.Abs(rr - 0.75) / 0.25; return; }
            if (shape == "floor")
            {
                x = (rnd.N() - 0.5) * fw; y = (rnd.N() - 0.5) * fd;
                double n = 0.5 + 0.25 * Math.Sin(x * 0.9 + 1.3) * Math.Cos(y * 1.1 - 0.4) + 0.25 * Math.Sin(x * 0.37 - y * 0.53 + 2.1);
                r = Math.Min(1, Math.Abs(1 - 2 * n) * 1.2); return;
            }
            {
                double a = rnd.N() * 6.283, rr = Math.Sqrt(rnd.N()) * 1.06;
                if (shape == "drift") { double along = Math.Cos(a) * rr; x = along * w; y = Math.Sin(a) * rr * d * (1 - 0.55 * along * along); r = rr; return; }
                x = Math.Cos(a) * rr * w; y = Math.Sin(a) * rr * d; r = rr;
            }
        }

        static double W(FloraValue p) { return p["w"].IsNull ? 1 : p["w"].AsNumber; }

        /// <summary>FloraPlanting.stand(planting, { W, H, U }). densityScale multiplies the planting's own density (the view's density knob).</summary>
        public FloraStood Stand(FloraValue P, double Wd, double Hd, double U, double densityScale = 1)
        {
            var rnd = new FloraGrow.Rand(P.NumOr("seed", 7) * 7919 + 13); double cx = Wd / 2, cy = Hd / 2; var res = new FloraStood(); var kinds = new HashSet<string>(StringComparer.Ordinal);
            double dens = (P["density"].IsNull ? 1 : P["density"].AsNumber) * densityScale; var fp = P["footprint"]; var roles = P["roles"];
            var plants = new List<FloraValue>();
            for (int ri = 0; ri < roles.Count; ri++)
            {
                var R = roles[ri]; plants.Clear(); var pl = R["plants"];
                for (int i = 0; i < pl.Count; i++) if (W(pl[i]) > 0 && lib.Preset(pl[i].Str("key", null)) != null) plants.Add(pl[i]);
                if (plants.Count == 0) continue;
                double total = 0; foreach (var p in plants) total = total + W(p);
                double n = FloraMath.Round(R.NumOr("count", 0) * dens);
                double r0 = R["where"].Truthy ? R["where"][0].AsNumber : 0, r1 = R["where"].Truthy ? R["where"][1].AsNumber : 1, s0 = R["size"].Truthy ? R["size"][0].AsNumber : 0.8, s1 = R["size"].Truthy ? R["size"][1].AsNumber : 1.2;
                var cols = R["colours"]; bool hasCols = cols.IsList && cols.Count > 0; int nCols = hasCols ? cols.Count : 1;
                double rise0 = R.NumOr("rise", 0), grow = R.NumOr("grow", 0), sway = R["sway"].IsNull ? 1 : R["sway"].AsNumber;
                int i2 = 0;
                for (int tries = 0; i2 < n && tries < n * 40 + 40; tries++)
                {
                    double x, y, r; Sample(fp, rnd, out x, out y, out r); if (r < r0 || r > r1) continue;
                    double pick = rnd.N() * total; var p = plants[0]; foreach (var q in plants) { pick -= W(q); if (pick <= 0) { p = q; break; } }
                    var def = Grown(p.Str("key", null), p["part"].Truthy ? p["part"].AsString : null, 1 + (i2 % 2)); if (def == null) continue; kinds.Add(def.key);
                    double mr = Math.Min(1, r), rise = 1 + rise0 * (0.45 + 1.1 * (1 - mr * mr) - 1); int ci = (int)Math.Floor(rnd.N() * nCols); double v = 0.92 + rnd.N() * 0.16;
                    double c0 = hasCols ? cols[ci][0].AsNumber : 0.3, c1 = hasCols ? cols[ci][1].AsNumber : 0.6, c2 = hasCols ? cols[ci][2].AsNumber : 0.45;
                    var s = new FloraStand { def = def, x = cx + x * U, y = cy + y * U };
                    s.size = def.Height * (s0 + rnd.N() * (s1 - s0)) * rise * U / 1000; s.yaw = rnd.N() * 6.283; s.phase = rnd.N() * 6.283; s.dz = 0;
                    s.delay = grow * 3 + Math.Min(1, r) * 2.2 + rnd.N() * 0.6; s.r = (float)(c0 * v); s.g = (float)(c1 * v); s.b = (float)(c2 * v); s.sway = sway;
                    res.list.Add(s);
                    i2++;
                }
            }
            res.kinds = kinds.Count;
            return res;
        }
    }
}
