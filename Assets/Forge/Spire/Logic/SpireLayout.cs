// Forge.Spire (logic): a genome laid out. A port of packages/city/creature-spire.js layout(g), itself a port of Spire Forge's draw()
// recorded as data: where every part goes in the flat elevation, and how each section is to be stood in the round.
//
// Coordinates: x across from the axis (left negative), y UP from the ground, in sheet px (1 px = 1/16 m when stood).
//   items     a kit part at a place in the elevation; `sec` decides how it is stood (spun round the axis as fins, or bent onto a drum)
//   bands     terrace and drum bay zones, laid out again for the full circumference when stood (SpireBuild.RingBays)
//   rails     level lines: circles
//   wraps     a frieze row repeated round a ring
//   drops     a balcony's hanging beads
//   solids    the body: frusta {y0, y1, r0, r1}, lathed
//   profiles  a curve in the elevation spun round the axis as k planes (a wall's edge, a roof's eave, a dome's meridian)
//   arches    a shape bent onto a wall and repeated round it (lancet windows, an arcade)
//   planes    a gate's flat frame (the one form that is not round), and boxes for its posts and beams
//
// Every statement is in the web's order with the web's constants, so the lists come out in the web's draw order.
//
// One thing is added: TIERS. As the layout walks up the tower it names the storey it is in (a terrace, the shaft, a balcony, a drum, the
// dome, a neck piece, the crown), and everything it records carries that storey's index. Nothing the web draws depends on it. It is
// there for what comes next: cutting a tower into wedge blocks, tier by sector (see SpireDef).
// No UnityEngine.
using System;
using System.Collections.Generic;
using Forge.Kit.Bake;

namespace Forge.Spire
{
    public sealed class SpireItem { public SpirePart p; public double x, y, s, rot, op; public bool flipY, mirror; public string sec; public int tier; }
    public sealed class SpireBand { public string fam, lvl; public double yTop, yBot, half, rOut = double.NaN; public SpirePart cornice; public int tier; }
    public sealed class SpireRail { public double y, r, w; public int tier; }
    public sealed class SpireWrap { public string sec; public SpirePart p; public double y, r, s; public int tier; }
    public sealed class SpireDrop { public double y, r, len, s; public int n; public SpirePart bead; public int tier; }
    public sealed class SpireFrustum { public double y0, y1, r0, r1; public int tier; }
    /// <summary>pts: flat [x, y, x, y, ...].</summary>
    public sealed class SpireProfile { public double[] pts; public int k; public double w; public int tier; }
    public sealed class SpireArch { public double[] pts; public double r, w; public int n; public int tier; }
    /// <summary>A gate's line in a plane at z (pts), or a tie across the frame's depth at a point (tie = true: pts holds the one point).</summary>
    public sealed class SpirePlane { public double[] pts; public double z, w; public bool tie; public int tier; }
    public sealed class SpireBox { public double x0, x1, y0, y1, z0, z1; public int tier; }

    public enum SpireTierKind { Base, Shaft, Gate, Balcony, Drum, Dome, Neck, Crown }

    /// <summary>One storey of the tower: what it is, which one of its kind, and where it stands (sheet px up from the ground; r its widest radius).</summary>
    public sealed class SpireTier
    {
        public SpireTierKind kind; public int index;
        public double y0, y1, r;
        public override string ToString() { return kind + " " + index; }
    }

    public sealed class SpireLayoutData
    {
        public readonly List<SpireItem> items = new List<SpireItem>();
        public readonly List<SpireBand> bands = new List<SpireBand>();
        public readonly List<SpireRail> rails = new List<SpireRail>();
        public readonly List<SpireWrap> wraps = new List<SpireWrap>();
        public readonly List<SpireDrop> drops = new List<SpireDrop>();
        public readonly List<SpireFrustum> solids = new List<SpireFrustum>();
        public readonly List<SpireProfile> profiles = new List<SpireProfile>();
        public readonly List<SpireArch> arches = new List<SpireArch>();
        public readonly List<SpirePlane> planes = new List<SpirePlane>();
        public readonly List<SpireBox> boxes = new List<SpireBox>();
        public readonly List<SpireTier> tiers = new List<SpireTier>();
        public double top, reach, crownY, coreHalf;
    }

    public static class SpireLayout
    {
        public const double AX = 300, GROUND = 836;

        /// <summary>The web's clamp: a value that is not a number (undefined) takes the low bound.</summary>
        public static double Clamp(double v, double a, double b) { return Math.Min(b, Math.Max(a, double.IsNaN(v) || double.IsInfinity(v) ? a : v)); }

        sealed class Ctx
        {
            public SpireLayoutData L = new SpireLayoutData(); public SpireKit kit; public int tier = -1;

            public static double Y(double ys) { return GROUND - ys; }

            public int Tier(SpireTierKind kind, int index, double ys0, double ys1, double r)
            {
                L.tiers.Add(new SpireTier { kind = kind, index = index, y0 = Math.Min(Y(ys0), Y(ys1)), y1 = Math.Max(Y(ys0), Y(ys1)), r = r });
                return tier = L.tiers.Count - 1;
            }

            // a curve in the elevation, x out from the axis: spun round it as k planes (both sides, so 2k around). pts: x, ys pairs
            public void Profile(double[] pts, int k, double w)
            {
                var o = new double[pts.Length];
                for (int i = 0; i < pts.Length; i += 2) { o[i] = pts[i]; o[i + 1] = Y(pts[i + 1]); }
                L.profiles.Add(new SpireProfile { pts = o, k = k, w = w, tier = tier });
                for (int i = 0; i < pts.Length; i += 2) { L.top = Math.Max(L.top, Y(pts[i + 1])); L.reach = Math.Max(L.reach, Math.Abs(pts[i])); }
            }

            public SpirePart Put(string sec, SpirePart p, double xs, double ys, double s, double rot, bool free = false, double op = 1)
            {
                if (p == null) return null;
                bool center = p.center && !free;
                if (center) xs = AX;
                double x = xs - AX, y = GROUND - ys;
                L.items.Add(new SpireItem { p = p, x = x, y = y, s = s, rot = rot, flipY = false, mirror = !center && x < -0.5, sec = sec, op = op, tier = tier });
                double ext = Math.Max(p.w, p.h) * s / 2;
                L.top = Math.Max(L.top, y + ext); L.reach = Math.Max(L.reach, Math.Abs(x) + ext);
                return p;
            }

            public void Ring(double ys, double half, double w = 1.1) { L.rails.Add(new SpireRail { y = GROUND - ys, r = half, w = w, tier = tier }); L.reach = Math.Max(L.reach, half); }

            // a frieze row repeated round a circle of radius r at height ys (Spire Forge frieze(), closed)
            public void Frieze(string sec, SpirePart p, double ys, double r, double targetH)
            {
                if (p != null && r >= 12) L.wraps.Add(new SpireWrap { sec = sec, p = p, y = GROUND - ys, r = r, s = Clamp(targetH / p.h, 0.45, 1.15), tier = tier });
            }

            public void Fan(string sec, SpirePart p, double cx, double cy, int n, double r, double a0, double a1, double s, double spin)
            {
                for (int i = 0; i < n; i++)
                {
                    double t = n == 1 ? 0.5 : (double)i / (n - 1), th = a0 + (a1 - a0) * t, rad = th * Math.PI / 180;
                    Put(sec, p, cx + r * Math.Sin(rad), cy - r * Math.Cos(rad), s, th + spin, true);
                }
            }

            public void Solid(double ys0, double ys1, double r0, double r1) { L.solids.Add(new SpireFrustum { y0 = GROUND - ys0, y1 = GROUND - ys1, r0 = r0, r1 = r1, tier = tier }); }
            public void Solid(double ys0, double ys1, double r0) { Solid(ys0, ys1, r0, r0); }
        }

        // a quadratic curve from p0 by c to p1, n + 1 points, as x, y pairs
        static List<double> Quad(double p0x, double p0y, double cx, double cy, double p1x, double p1y, int n)
        {
            var o = new List<double>();
            for (int i = 0; i <= n; i++)
            {
                double t = (double)i / n, a = (1 - t) * (1 - t), b = 2 * t * (1 - t), d = t * t;
                o.Add(a * p0x + b * cx + d * p1x); o.Add(a * p0y + b * cy + d * p1y);
            }
            return o;
        }
        static void AddSkip1(List<double> to, List<double> q) { for (int i = 2; i < q.Count; i++) to.Add(q[i]); }

        static bool Truthy(double v) { return !double.IsNaN(v) && v != 0; }

        public static SpireLayoutData Layout(SpireGenome g, SpireKit kit)
        {
            var c = new Ctx { kit = kit }; var L = c.L;
            Func<double, double> Y = Ctx.Y;
            bool baysOn = g.bays != null && g.bays.on;

            double y = GROUND;
            // base terraces
            double half = g.@base.half;
            for (int i = 0; i < g.@base.n; i++)
            {
                double h = g.@base.h, cy = y - h / 2;
                var fr = kit.Part(g.@base.frieze.Length > 0 ? g.@base.frieze[i % g.@base.frieze.Length] : null, "frieze");
                c.Tier(SpireTierKind.Base, i, y, y - h, half);
                c.Ring(y - h, half); c.Ring(y, half, 1.3); c.Ring(y - h + 4, half - 4, 0.6);
                c.Solid(y, y - h, half);
                if (baysOn) L.bands.Add(new SpireBand { fam = "base", lvl = i == 0 ? "ground" : "upper", yTop = GROUND - (y - h), yBot = GROUND - y, half = half, cornice = fr, tier = c.tier });
                else c.Frieze("frieze", fr, cy + h * 0.06, half, h * 0.62);
                // the corner hook: four corners round the terrace instead of two
                c.Put("corner", kit.Part(g.@base.hook, "hook"), AX - half - 8, y - h - 2, Clamp(h / 50, 0.5, 1), -20);
                y -= h; half *= g.@base.step;
            }
            double topOfBase = y;
            if (g.butt != null && g.butt.on && g.@base.n != 0)
            {
                var b = kit.Part(g.butt.part, "buttress");
                if (b != null) { c.tier = L.tiers.Count > 0 ? 0 : -1; double s = Clamp(g.butt.scale, 0.3, 1.2); c.Put("butt", b, AX - g.@base.half * 0.92, GROUND - b.h * s * 0.5 - 4, s, -4); }
            }
            // shaft
            double shaftH = g.shaft.h, shaftTop = y - shaftH;
            double coreHalf = 26;
            if (shaftH > 10 || (g.gate != null && g.gate.on)) c.Tier(g.gate != null && g.gate.on && !(shaftH > 10) ? SpireTierKind.Gate : SpireTierKind.Shaft, 0, y, shaftTop, coreHalf);
            int shaftTier = c.tier;
            // the shaft's body (Spire generator: shaft.wall / taper / steps / lancets / arcade / pinnacles)
            double wallFoot = 0, wallTop = 0; double y0w = y;
            Func<double, double> wallAt = (yy) => wallFoot + (wallTop - wallFoot) * Clamp((y0w - yy) / Math.Max(shaftH, 1), 0, 1);
            if (shaftH > 10 && Truthy(g.shaft.wall))
            {
                wallFoot = Clamp(half * g.shaft.wall / (g.@base.n != 0 ? g.@base.step : 1), 22, 260); wallTop = wallFoot * Clamp(double.IsNaN(g.shaft.taper) ? 0.8 : g.shaft.taper, 0.3, 1);
                c.Profile(new[] { wallFoot, y, wallTop, shaftTop }, 4, 1.1);
                c.Ring(y, wallFoot, 1.1); c.Ring(shaftTop, wallTop + 5, 1.3); c.Ring(shaftTop + 5, wallTop, 0.7);
                c.Solid(y, shaftTop, wallFoot, wallTop);
                double steps = Clamp(Truthy(g.shaft.steps) ? g.shaft.steps : 0, 0, 4);
                for (int k = 0; k < steps; k++)
                {
                    double t0 = k / steps * 0.72, t1 = (k + 1) / steps * 0.72, ya = y - shaftH * t0, yb = y - shaftH * t1, outw = (steps - k) * 9;
                    c.Profile(new[] { wallAt(ya), ya, wallAt(ya) + outw, ya, wallAt(yb) + outw, yb + 10, wallAt(yb) + outw - 9, yb, wallAt(yb), yb }, 3, 0.9);
                }
                double rows = Clamp(Truthy(g.shaft.lancets) ? g.shaft.lancets : 0, 0, 6);
                bool arcade = Truthy(g.shaft.arcade);
                for (int r = 0; r < rows; r++)
                {
                    double yb = y - shaftH * (r + (arcade ? 0.06 : 0.16)) / rows, hh = shaftH / rows * (arcade ? 0.72 : 0.6), wAt = wallAt(yb - hh / 2) - 8;
                    double n = arcade ? Clamp(g.shaft.arcade, 1, 13) : Math.Max(1, Math.Min(3, Math.Floor(wAt / 20))), bw = 2 * wAt / n, aw = Math.Min(bw * 0.62, hh * 0.5);
                    double ys = yb - hh + aw * 0.9, rw = wallAt(yb - hh / 2) + 0.5;
                    var arch = new List<double> { -aw / 2, Y(yb), -aw / 2, Y(ys) };
                    AddSkip1(arch, Quad(-aw / 2, Y(ys), -aw / 2, Y(yb - hh + aw * 0.25), 0, Y(yb - hh), 4));
                    AddSkip1(arch, Quad(0, Y(yb - hh), aw / 2, Y(yb - hh + aw * 0.25), aw / 2, Y(ys), 4));
                    arch.Add(aw / 2); arch.Add(Y(yb));
                    int around = (int)Math.Max(3, JsMath.Round(Math.PI * 2 * rw / bw));
                    L.arches.Add(new SpireArch { pts = arch.ToArray(), r = rw, n = around, w = 1, tier = c.tier });
                    if (!arcade) L.arches.Add(new SpireArch { pts = new[] { 0, Y(yb), 0, Y(yb - hh * 0.72) }, r = rw, n = around, w = 0.7, tier = c.tier });
                    if (r < rows - 1) { double yr = y - shaftH * (r + 1) / rows; c.Ring(yr, wallAt(yr) + 3, 0.7); }
                }
                if (g.shaft.pinnacles)
                {
                    double px = wallTop + 2, ph = Clamp(shaftH * 0.14, 30, 70);
                    c.Profile(new[] { px - 7, shaftTop, px - 7, shaftTop - ph * 0.35, px, shaftTop - ph, px + 7, shaftTop - ph * 0.35, px + 7, shaftTop }, 3, 1);
                    c.Profile(new[] { px - 7, shaftTop - ph * 0.35, px + 7, shaftTop - ph * 0.35 }, 3, 0.8);
                }
                coreHalf = Math.Max(coreHalf, wallTop);
            }
            // a gate: two posts on the terrace and beams across them. Not a round thing: a flat frame with depth.
            bool hasGate = false; double gateTop = 0;
            if (g.gate != null && g.gate.on)
            {
                var G2 = g.gate; double gs = Clamp(half * G2.span, 50, 240), gh = Clamp(G2.h, 120, 520), pw = Clamp(G2.post, 8, 34), top = y - gh, dz = pw * 0.8;
                Action<double[], double> flat = (pts, w) =>
                {
                    foreach (double z in new[] { -dz, dz })
                    {
                        var o = new double[pts.Length]; for (int i = 0; i < pts.Length; i += 2) { o[i] = pts[i]; o[i + 1] = Y(pts[i + 1]); }
                        L.planes.Add(new SpirePlane { pts = o, z = z, w = w, tier = c.tier });
                    }
                    for (int i = 0; i < pts.Length; i += 2) { L.top = Math.Max(L.top, Y(pts[i + 1])); L.reach = Math.Max(L.reach, Math.Abs(pts[i])); }
                };
                Action<double, double> tie = (x, ys) => L.planes.Add(new SpirePlane { tie = true, pts = new[] { x, Y(ys) }, z = dz, w = 0.8, tier = c.tier });
                foreach (int sx in new[] { -1, 1 })
                {
                    double x = sx * gs;
                    flat(new[] { x - pw / 2 - 3, y, x - pw / 2, top }, 1); flat(new[] { x + pw / 2 + 3, y, x + pw / 2, top }, 1); flat(new[] { x - pw / 2 - 6, y - 10, x + pw / 2 + 6, y - 10 }, 0.8);
                    tie(x - pw / 2 - 3, y); tie(x + pw / 2 + 3, y); tie(x - pw / 2, top); tie(x + pw / 2, top);
                    L.boxes.Add(new SpireBox { x0 = x - pw / 2, x1 = x + pw / 2, y0 = Y(y), y1 = Y(top), z0 = -dz, z1 = dz, tier = c.tier });
                }
                Action<double, double, double, double> beam = (yy, over, th, lift) =>
                {
                    double x = gs + over;
                    var up = Quad(-x, yy - lift, -x * 0.5, yy + 3, 0, yy, 6); AddSkip1(up, Quad(0, yy, x * 0.5, yy + 3, x, yy - lift, 6));
                    var dn = Quad(x - 4, yy - lift + th, x * 0.5, yy + th + 3, 0, yy + th, 6); AddSkip1(dn, Quad(0, yy + th, -x * 0.5, yy + th + 3, -x + 4, yy - lift + th, 6));
                    var all = new List<double>(up); all.AddRange(dn); all.Add(up[0]); all.Add(up[1]);
                    flat(all.ToArray(), 1.1); tie(-x, yy - lift); tie(x, yy - lift); tie(0, yy);
                    L.boxes.Add(new SpireBox { x0 = -x * 0.86, x1 = x * 0.86, y0 = Y(yy + th), y1 = Y(yy), z0 = -dz, z1 = dz, tier = c.tier });
                };
                beam(top - 14, gs * 0.34, 14, 16);
                if ((double.IsNaN(G2.beams) ? 2 : G2.beams) > 1)
                {
                    double yb = top + gh * 0.2;
                    flat(new[] { -gs - pw, yb, gs + pw, yb, gs + pw, yb + 12, -gs - pw, yb + 12, -gs - pw, yb }, 1); tie(-gs - pw, yb); tie(gs + pw, yb);
                    L.boxes.Add(new SpireBox { x0 = -gs - pw, x1 = gs + pw, y0 = Y(yb + 12), y1 = Y(yb), z0 = -dz * 0.8, z1 = dz * 0.8, tier = c.tier });
                }
                flat(new[] { -6, top - 2, -6, top + gh * 0.2 }, 0.8); flat(new[] { 6, top - 2, 6, top + gh * 0.2 }, 0.8);
                hasGate = true; gateTop = top - 26;
                if (shaftTier >= 0) { L.tiers[shaftTier].y1 = Math.Max(L.tiers[shaftTier].y1, Y(gateTop)); L.tiers[shaftTier].r = Math.Max(L.tiers[shaftTier].r, gs + pw); }
            }
            if (shaftH > 10)
            {
                var core = !string.IsNullOrEmpty(g.shaft.core) ? kit.Part(g.shaft.core, "core") : null;
                if (core != null && shaftH / core.h > 0.55 && shaftH / core.h < 1.6)
                {
                    double s = shaftH / core.h; coreHalf = Math.Min(core.w * s / 2, 70);
                    c.Put("core", core, AX, y - shaftH / 2, s, 0);
                }
                else
                {
                    var segs = new List<SpirePart>();
                    if (g.shaft.segs != null) foreach (string id in g.shaft.segs) { var sp = kit.Part(id, "segment"); if (sp != null) segs.Add(sp); }
                    if (segs.Count > 0)
                    {
                        double yy = y; int i = 0, guard = 0;
                        while (yy > shaftTop + 4 && guard++ < 60)
                        {
                            var sp = segs[i++ % segs.Count]; double s = Clamp(34 / sp.w, 0.8, 1.6), hh = sp.h * s;
                            c.Put("core", sp, AX, yy - hh / 2, s, 0); coreHalf = Math.Max(coreHalf, sp.w * s / 2);
                            yy -= hh * 0.92;
                        }
                    }
                }
                if (!Truthy(g.shaft.wall)) c.Solid(y, shaftTop, coreHalf);
                var rb = g.shaft.ribs ? kit.Part(g.shaft.rib, "rib") : null;
                if (rb != null)
                {
                    double s = Clamp(44 / rb.h, 0.4, 1.1), step = rb.h * s * 0.85; var hk = kit.Part(g.shaft.ribHook, "hook");
                    for (double yy = y - step / 2; yy > shaftTop + step / 3; yy -= step)
                    {
                        c.Put("fin", rb, AX - coreHalf - 12, yy, s, -6);
                        if (hk != null) c.Put("fin", hk, AX - coreHalf - 2, yy + step * 0.3, Clamp(14 / Math.Max(hk.w, 1), 0.3, 0.8), 15);
                    }
                }
                if (shaftTier >= 0) L.tiers[shaftTier].r = Math.Max(Math.Max(coreHalf, wallFoot), L.tiers[shaftTier].r);
            }
            y = hasGate ? gateTop : shaftTop;   // a gate's crown sits on its top beam
            // ring balconies
            for (int i = 0; i < g.balc.n; i++)
            {
                double t = (i + 1.0) / (g.balc.n + 1), by = topOfBase - shaftH * t;
                double bh = g.balc.half * (1 - g.balc.taper * t);
                if (g.balc.roof)
                {
                    // an eaved roof: from the wall above it sweeps down and out, and turns up at the tip
                    double yy = g.balc.top ? shaftTop : by, wIn = (Truthy(g.shaft.wall) ? wallAt(yy - 28) : coreHalf) + 4, rise = Clamp(bh * 0.2, 16, 44);
                    c.Tier(SpireTierKind.Balcony, i, yy + 14, yy - rise, bh + 10);
                    var pf = Quad(wIn, yy - rise, bh * 0.62, yy - rise * 0.25, bh + 10, yy - rise * 0.5, 7); pf.Add(bh + 2); pf.Add(yy + 1);
                    c.Profile(pf.ToArray(), 6, 1.1);
                    c.Ring(yy - rise, wIn, 1.1); c.Ring(yy - rise * 0.5, bh + 10, 1.3); c.Ring(yy + 1, bh + 2, 1.2); c.Ring(yy + 6, bh - 8, 0.7);
                    c.Solid(yy + 1, yy - rise, bh + 2, wIn);
                    c.Frieze("parapet", kit.Part(g.balc.frieze, "frieze"), yy + 14, Math.Min(bh - 12, (Truthy(g.shaft.wall) ? wallAt(yy + 14) : bh) - 4), 12);
                    if (g.balc.top) y = Math.Min(y, shaftTop - rise);
                    continue;
                }
                c.Tier(SpireTierKind.Balcony, i, by + 7, by - 23, bh);
                c.Ring(by, bh, 1.4); c.Ring(by + 7, bh - 6, 0.8);
                c.Solid(by + 7, by, bh - 2);
                c.Frieze("parapet", kit.Part(g.balc.frieze, "frieze"), by - 13, bh - 10, 20);
                var bead = kit.Part(g.balc.bead, "bead");
                if (bead != null) L.drops.Add(new SpireDrop { y = GROUND - (by + 7), r = bh - 8, n = 38, len = 6, bead = bead, s = Clamp(14 / bead.w, 0.2, 0.6), tier = c.tier });
                c.Put("corner", kit.Part(g.balc.hook, "hook"), AX - bh - 6, by - 6, 0.75, -10);
            }
            // upper drums
            double dh = g.drums.half;
            for (int i = 0; i < g.drums.n; i++)
            {
                double h = g.drums.h * (1 - i * 0.08); var fr = kit.Part(g.drums.frieze, "frieze");
                c.Tier(SpireTierKind.Drum, i, y, y - h, dh * 1.06);
                c.Ring(y - h, dh); c.Ring(y, dh, 1.3); c.Ring(y - h / 2, dh * 1.06, 0.6); // the drum's bulge, as a girdle
                c.Solid(y, y - h * 0.5, dh, dh * 1.04); c.Solid(y - h * 0.5, y - h, dh * 1.04, dh);
                if (baysOn) L.bands.Add(new SpireBand { fam = "drum", lvl = "any", yTop = GROUND - (y - h), yBot = GROUND - y, half = dh * 0.97, cornice = fr, rOut = dh * 1.02, tier = c.tier });
                else c.Frieze("frieze", fr, y - h / 2, dh, h * 0.5);
                y -= h * 0.96; dh *= 0.8;
            }
            // a dome on the last drum (or balcony, or the shaft)
            if (g.dome != null && g.dome.on)
            {
                double lastHalf = g.drums.n != 0 ? dh / 0.8 : g.balc.n != 0 ? g.balc.half * (1 - g.balc.taper) : coreHalf + 24;
                double Rd = lastHalf * 0.98, Hd = Rd * Clamp(g.dome.rise, 0.3, 1.4), y0d = y - 5;
                c.Tier(SpireTierKind.Dome, 0, y, y0d - Hd, Rd + 8);
                c.Ring(y, Rd + 8, 1.4); c.Ring(y0d, Rd + 2, 0.7);
                Func<double, double[]> mer = (f) =>
                {
                    var o = new double[22];
                    for (int i = 0; i <= 10; i++) { double a = (i / 10.0) * Math.PI / 2; o[i * 2] = Rd * f * Math.Cos(a); o[i * 2 + 1] = y0d - Hd * f * Math.Sin(a); }
                    return o;
                };
                c.Profile(mer(1), 6, 1.2);
                if ((double.IsNaN(g.dome.shells) ? 2 : g.dome.shells) > 0) c.Profile(mer(0.83), 3, 0.6);
                for (int i = 0; i < 5; i++)
                {
                    double a0 = (i / 5.0) * Math.PI / 2, a1 = ((i + 1) / 5.0) * Math.PI / 2;
                    c.Solid(y0d - Hd * Math.Sin(a0), y0d - Hd * Math.Sin(a1), Rd * Math.Cos(a0), Math.Max(0.5, Rd * Math.Cos(a1)));
                    if (i != 0 && i < 4) c.Ring(y0d - Hd * Math.Sin(a0), Rd * Math.Cos(a0), 0.6);
                }
                y -= Hd + 1;
            }
            // neck
            int neckIndex = 0;
            if (g.neck != null) foreach (string id in g.neck)
            {
                var p = kit.Part(id, "lamp"); if (p == null) continue;
                double s = Clamp(40 / Math.Max(p.w, 1), 0.6, 1.2), hh = p.h * s;
                c.Tier(SpireTierKind.Neck, neckIndex++, y + 4, y + 4 - hh * 0.85, p.w * s / 2);
                c.Put("neck", p, AX, y - hh / 2 + 4, s, 0);
                c.Solid(y + 4, y + 4 - hh * 0.85, p.w * s / 2 * 0.8);
                y -= hh * 0.85;
            }
            // crown
            var cr = g.crown; double R = cr.R; var lampP = kit.Part(cr.lamp, "lamp");
            double lampS = lampP != null ? Clamp(Math.Min(Math.Max(R, 45) * 0.85, 105) / Math.Max(lampP.h, lampP.w * 0.8), 0.5, 1.4) : 1;
            double ccy = y - Math.Max(R * 0.85, lampP != null ? lampP.h * lampS * 0.5 : 30);
            int crownTier = c.Tier(SpireTierKind.Crown, 0, y, ccy, Math.Max(R, 20));
            var hp = R > 20 ? kit.Part(cr.halo, "halo") : null;
            if (hp != null)
            {
                c.Put("halo", hp, AX, ccy, 2 * R / hp.w, 0);
                c.Put("halo", hp, AX, ccy, 1.45 * R / hp.w, 0, false, 0.6);
                var bead = kit.Part(cr.bead, "bead");
                if (bead != null && cr.beads > 0)
                {
                    double bs = Clamp(12 / bead.w, 0.15, 0.6);
                    c.Fan("haloBead", bead, AX, ccy, cr.beads, R, -172, -8, bs, 0);
                    c.Put("haloBead", bead, AX, ccy - R, bs * 1.3, 0);
                }
            }
            if (cr.fans != null) for (int i = 0; i < cr.fans.Length; i++)
            {
                var f = cr.fans[i];
                int n = i == 0 ? cr.n : Math.Max(0, cr.n - 2); var bp = kit.Part(f.part, "blade");
                if (n == 0 || bp == null) continue;
                double s = Clamp(f.scale * Math.Max(R, 50) * 0.42 / Math.Max(bp.w, bp.h), 0.35, 1.3);
                c.Fan("fan", bp, AX, ccy + 4, n, Math.Max(R, 50) * f.r, f.from, f.to, s, f.spin);
            }
            if (lampP != null) c.Put("lamp", lampP, AX, ccy, lampS, 0);
            if (Truthy(cr.needle))
            {
                // a needle: a tall plain pyramid on the wall's top, the kit spire part on its tip
                double nh = Clamp(shaftH * 0.3 * cr.needle, 60, 240), nw = Math.Max(coreHalf * 0.86, 18), yb = y;
                c.Profile(new[] { nw, yb, 0, yb - nh }, 4, 1.1); c.Ring(yb, nw, 1.1); c.Ring(yb - nh * 0.5, nw * 0.5, 0.7);
                c.Solid(yb, yb - nh, nw, 0.5);
                var sp = kit.Part(cr.spirePart, "spire"); if (sp != null) { double s = Clamp(46 / sp.h, 0.3, 1); c.Put("spire", sp, AX, yb - nh - sp.h * s / 2 + 6, s, 0); }
            }
            else if (cr.spire)
            {
                var sp = kit.Part(cr.spirePart, "spire");
                if (sp != null) { double s = Clamp(Math.Max(R, 60) * 0.75 / sp.h, 0.5, 1.4), top = ccy - Math.Max(R, lampP != null ? lampP.h * lampS / 2 : 30); c.Put("spire", sp, AX, top - sp.h * s / 2 + 8, s, 0); }
            }
            L.crownY = GROUND - ccy; L.coreHalf = coreHalf;
            L.tiers[crownTier].y1 = Math.Max(L.tiers[crownTier].y1, L.top);
            return L;
        }
    }
}
