// Forge.Flora.Logic: a wood put together — which recipes, how many, where each stands, how big, what colour. A port of
// packages/flora/flora-forest.js compose().
//
//   kind     "wood" (forked trunks, bare twigs, yellow saplings, fallen leaves: the Autumn wood) or "redwood" (rings of redwoods, ferns, grass)
//   W, H     the floor's width and depth, in tank units;  U: one body (a plant's size is its height in bodies times U)
//   trees, under   how many trees and how many plants beneath them (litter comes on top of these)
//   seed     the same seed gives the same wood
//   litter   fallen leaves per plant beneath (1.6)
//   scale, low     how big a tree is, and how big what stands beneath it is, against the recipes (1: as drawn; a tree is 8 bodies tall)
// The web's ground(x, y) and skip(x, y) hooks (a floor that is not flat, places where nothing stands) are not ported: the floor is flat.
using System;
using System.Collections.Generic;

namespace Forge.Flora
{
    public sealed class FloraForestOptions
    {
        public double W = 520, H = 400, U = 75; public int seed = 7, trees = 46, under = 160; public double litter = 1.6, scale = 1; public double? low;
    }

    public static class FloraForest
    {
        static PlantDef[] GrowSet(FloraLibrary lib, string k, int n, int seed, Action<int, FloraValue> vary = null)
        {
            var r = new PlantDef[n]; var b = lib.Preset(k);
            if (b == null) throw new ArgumentException("FloraForest: no preset " + k);
            for (int i = 0; i < n; i++)
            {
                var rec = b.Clone(); if (vary != null) vary(i, rec);
                rec.Set("key", k + "-s" + i); rec.Set("seed", seed * 13 + i * 7 + 1);
                r[i] = FloraGrow.Grow(rec, lib.Shapes);
            }
            return r;
        }
        static readonly string[] Crowns = { "round", "round", "lean", "umbrella", "round", "lean" };
        static readonly double[] Spreads = { 0.24, 0.32, 0.28, 0.36, 0.2, 0.3 }, CrownFrom = { 0.42, 0.34, 0.46, 0.55, 0.5, 0.38 };
        static readonly float[][] Canopy = { new[] { 0.6f, 0.24f, 0.12f }, new[] { 0.47f, 0.2f, 0.12f }, new[] { 0.7f, 0.4f, 0.14f }, new[] { 0.55f, 0.3f, 0.16f } },
            Under = { new[] { 0.86f, 0.74f, 0.24f }, new[] { 0.74f, 0.76f, 0.3f }, new[] { 0.9f, 0.62f, 0.2f }, new[] { 0.8f, 0.8f, 0.36f } },
            Fallen = { new[] { 0.6f, 0.38f, 0.2f }, new[] { 0.72f, 0.5f, 0.24f }, new[] { 0.5f, 0.3f, 0.18f } };

        sealed class Run
        {
            public double W, H, U, tree, low; public FloraGrow.Rand rnd; public FloraStood res = new FloraStood(); public List<double[]> spots = new List<double[]>(); public List<double[]> trees = new List<double[]>();
            public bool Free(double x, double y, double gap)
            {
                if (!(x > U * 0.5 && y > U * 0.5 && x < W - U * 0.5 && y < H - U * 0.5)) return false;
                foreach (var q in spots) if (!(FloraMath.Hypot(q[0] - x, q[1] - y) > gap)) return false;
                return true;
            }
            public void Stand(PlantDef d, double x, double y, double sc, float[] tint, double sway = 1)
            {
                double h = d.Height; var s = new FloraStand { def = d, x = x, y = y, size = h * sc * U * (h > 5 ? tree : low) / 1000 };
                s.yaw = rnd.N() * 6.283; s.phase = rnd.N() * 6.283; s.dz = 0; s.delay = FloraMath.Hypot(x - W / 2, y - H / 2) / W * 4 + (h < 2 ? 1.5 : 0); s.r = tint[0]; s.g = tint[1]; s.b = tint[2]; s.sway = sway;
                res.list.Add(s);
            }
            // gap: nearest allowed neighbour; near: the share of tries that start beside a tree
            public void Scatter(double n, double gap, Action<double, double, int> put, double near = 0)
            {
                int i = 0;
                for (int tries = 0; i < n && tries < n * 60; tries++)
                {
                    double[] t = near != 0 && rnd.N() < near && trees.Count > 0 ? trees[(int)Math.Floor(rnd.N() * trees.Count)] : null;
                    double a = rnd.N() * 6.283, rr = (0.8 + rnd.N() * 1.8) * U, x = t != null ? t[0] + Math.Cos(a) * rr : rnd.N() * W, y = t != null ? t[1] + Math.Sin(a) * rr : rnd.N() * H;
                    if (gap != 0 ? !Free(x, y, gap) : (x < 0 || y < 0 || x > W || y > H)) continue;
                    if (gap != 0) spots.Add(new[] { x, y });
                    put(x, y, i); i++;
                }
            }
        }

        public static FloraStood Compose(FloraLibrary lib, string kind, FloraForestOptions o)
        {
            bool wood = kind == "wood"; int seed = o.seed;
            var S = new Run { W = o.W, H = o.H, U = o.U, tree = o.scale, low = o.low ?? o.scale, rnd = new FloraGrow.Rand((double)seed * 7919 + (wood ? 5 : 0)) };
            var rnd = S.rnd; double W = o.W, H = o.H, U = o.U;
            if (wood)
            {
                // six trees: crowns narrow or wide, starting low or high, some leaning. Rust, brown and ochre left in the canopy; yellow and orange beneath
                var big = GrowSet(lib, "wood-tree", 6, seed, (i, r) => { r.Set("crown", Crowns[i]); r.Set("spread", Spreads[i]); r.Set("crownFrom", CrownFrom[i]); });
                var sap = GrowSet(lib, "wood-sapling", 4, seed); var shrub = GrowSet(lib, "wood-shrub", 2, seed); var lit = GrowSet(lib, "wood-litter", 3, seed); var tuft = GrowSet(lib, "grown-grass", 2, seed);
                S.res.first = big[0]; S.res.kinds = 6 + 4 + 2 + 3 + 2;
                var grass = new[] { 0.62f, 0.6f, 0.34f };
                S.Scatter(o.trees, 1.25 * U * Math.Max(0.6, S.tree), (x, y, i) => { double sc = 0.9 + rnd.N() * 0.55; var c = Canopy[(int)Math.Floor(rnd.N() * 4)]; S.Stand(big[i % 6], x, y, sc, c, 0.7); });
                S.trees.AddRange(S.spots);
                S.Scatter(o.under, 0.45 * U * Math.Max(0.6, S.low), (x, y, i) =>
                {
                    double u = rnd.N();
                    if (u < 0.68) { double sc = 0.55 + rnd.N() * 0.8; var c = Under[(int)Math.Floor(rnd.N() * 4)]; S.Stand(sap[i % 4], x, y, sc, c); }
                    else if (u < 0.9) { double sc = 0.7 + rnd.N() * 0.7; var c = Under[(int)Math.Floor(rnd.N() * 4)]; S.Stand(shrub[i % 2], x, y, sc, c); }
                    else { double sc = 0.7 + rnd.N() * 0.5; S.Stand(tuft[i % 2], x, y, sc, grass); }
                });
                S.Scatter(FloraMath.Round(o.under * o.litter) + 60, 0, (x, y, i) => { double sc = 0.8 + rnd.N() * 0.8; var c = Fallen[(int)Math.Floor(rnd.N() * 3)]; S.Stand(lit[i % 3], x, y, sc, c, 0); });
            }
            else
            {
                var reds = GrowSet(lib, "grown-redwood", 4, seed); var ferns = GrowSet(lib, "grown-swordfern", 2, seed); var tufts = GrowSet(lib, "grown-grass", 3, seed); var turf = GrowSet(lib, "grown-turf", 2, seed); var tails = GrowSet(lib, "grown-horsetail", 1, seed);
                S.res.first = reds[0]; S.res.kinds = 4 + 2 + 3 + 2 + 1;
                // redwoods sprout in a ring round where a parent stood: rings first, then the rest scattered, a few young ones among them
                double[][] rings = { new[] { W * 0.3, H * 0.4 }, new[] { W * 0.68, H * 0.32 }, new[] { W * 0.55, H * 0.72 }, new[] { W * 0.2, H * 0.78 }, new[] { W * 0.84, H * 0.7 } };
                double n = FloraMath.Round(o.trees * 0.75); var redTint = new[] { 0.42f, 0.6f, 0.4f };
                int ii = 0;
                for (int tries = 0; ii < n && tries < 5000; tries++)
                {
                    var c = rings[ii % 5]; bool ring = ii < n * 0.7; double a = rnd.N() * 6.283, rr = ring ? (1.6 + rnd.N() * 1.4) * U : 0, x = ring ? c[0] + Math.Cos(a) * rr : rnd.N() * W, y = ring ? c[1] + Math.Sin(a) * rr : rnd.N() * H;
                    if (!S.Free(x, y, 1.4 * U * Math.Max(0.6, S.tree))) continue;
                    bool young = !ring && rnd.N() < 0.4; S.spots.Add(new[] { x, y });
                    double sc = young ? 0.25 + rnd.N() * 0.2 : 0.7 + rnd.N() * 0.4; S.Stand(reds[ii % 4], x, y, sc, redTint, 0.6); ii++;
                }
                S.trees.AddRange(S.spots);
                float[] cf = { 0.5f, 0.72f, 0.42f }, ct = { 0.55f, 0.7f, 0.45f }, cg = { 0.68f, 0.74f, 0.42f }, cu = { 0.6f, 0.72f, 0.4f };
                S.Scatter(o.under, 0.5 * U * Math.Max(0.6, S.low), (x, y, i) =>
                {
                    double u = rnd.N();
                    if (u < 0.5) S.Stand(ferns[i % 2], x, y, 0.75 + rnd.N() * 0.6, cf);
                    else if (u < 0.6) S.Stand(tails[0], x, y, 0.8 + rnd.N() * 0.5, ct);
                    else if (u < 0.85) S.Stand(tufts[i % 3], x, y, 0.75 + rnd.N() * 0.6, cg);
                    else S.Stand(turf[i % 2], x, y, 0.8 + rnd.N() * 0.5, cu);
                }, 0.5);
            }
            S.res.trees.AddRange(S.trees);
            return S.res;
        }
    }
}
