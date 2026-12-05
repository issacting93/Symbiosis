// Forge.Motion: species rigs, a 2D species sheet stood up as a walker def. A port of packages/motion/species-rig.js
// as far as it is data: SpeciesRig.Def (a plan + the sheet's parts -> a WalkerDef), SpeciesRig.Quad (the kit quad mech) and
// the PLANS table.
//
// What the caller brings (the web gets it from PartLib and LimbArt, which live with the kit, not here):
//   RigPart.polys   each part's outlines exactly as PartLib.lines(part) gives them: every path of the part's SVG flattened
//                   with 8 steps a curve and rounded to 0.1, as x, y, x, y ... per polyline, in sheet units
// What is left out: a leg's artObj (LimbArt.sliceSpine over LimbArt.medialSpine: the drawing cut into bones). The leg carries
// what that needs instead (artPolys: its drawing moved to the joint and scaled; artJ, artT: joint and tip), and a part's `lift`
// closure is the def's Lift(x, y) here.
//
// The rules a kit walker follows are in the web file's header: one species per walker, the body is the sheet, side pieces stay
// where they were drawn, legs are the species' own leg blades, and the body is one piece unless the plan cuts it.
using System;
using System.Collections.Generic;

namespace Forge.Motion
{
    public sealed class RigPart
    {
        public string id, species;
        /// <summary>"center", or anything else for a side piece (drawn once, mirrored).</summary>
        public string side;
        public double[][] polys;
    }

    public sealed class RigLegPlan
    {
        public string id;
        /// <summary>Where along the body the leg hangs, as a share of its length (f) or a sheet y; neither: where it was drawn.</summary>
        public double? f, y;
        public double? ang, s, reach, knee;
    }

    public sealed class RigWingPlan { public string id; public double[] amps; public double rate, phase; }

    public enum RigCuts : byte { Fractions = 0, Legs = 1, Parts = 2 }

    public sealed class RigPlan
    {
        public string sheet;
        public double len;
        public double leg;
        public double? h, reach, crown, speed, stride, step, turn, bob, wingGround;
        public double wingScale;
        public double[] fracs;
        /// <summary>Null: the two longest blades that are not the wing are taken, fore and hind.</summary>
        public RigLegPlan[] legs;
        public RigCuts cuts = RigCuts.Fractions;
        /// <summary>With RigCuts.Fractions: where the spine is cut, as shares of its length (null: one piece).</summary>
        public double[] cutAt;
        public string[] drop, keepArt;
        public string wing;
        public RigWingPlan[] wings;
        public WalkerFloat floatDef;
        public bool climb;
        public bool flat = true;
    }

    /// <summary>A rig's def, plus what the web keeps in closures: the low rise over each centre plate.</summary>
    public sealed class RigDef
    {
        public WalkerDef def;
        /// <summary>Sheet-to-world scale.</summary>
        public double k;
        public double crown;
        public double[] domeCy, domeR;

        /// <summary>How far a sheet point is lifted off the flat (the part.lift of the web's defs), in world units.</summary>
        public double Lift(double sx, double sy)
        {
            double m = 0;
            for (int i = 0; i < domeCy.Length; i++)
            {
                double r = M.Hypot(sx - 200, sy - domeCy[i]) / domeR[i];
                if (r < 1) m = Math.Max(m, Math.Min(domeR[i], 46) * Math.Sqrt(1 - r * r));
            }
            return m * k * crown;
        }
    }

    public static class SpeciesRig
    {
        sealed class Pc
        {
            public RigPart p; public double[][] polys;
            public double x0, x1, y0, y1, w, h, cy;
            public double Jx, Jy, Tx, Ty, L;
        }

        static void Ext(Pc c)
        {
            double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
            foreach (var pl in c.polys) for (int j = 0; j < pl.Length; j += 2) { x0 = Math.Min(x0, pl[j]); x1 = Math.Max(x1, pl[j]); y0 = Math.Min(y0, pl[j + 1]); y1 = Math.Max(y1, pl[j + 1]); }
            c.x0 = x0; c.x1 = x1; c.y0 = y0; c.y1 = y1; c.w = x1 - x0; c.h = y1 - y0; c.cy = (y0 + y1) / 2;
        }

        /// <summary>LimbArt.jointAndTip: the joint is the outline point furthest right, the tip the point furthest from it.</summary>
        public static void JointAndTip(double[][] polys, out double jx, out double jy, out double tx, out double ty, out double len)
        {
            bool has = false; jx = 0; jy = 0;
            foreach (var pl in polys) for (int i = 0; i < pl.Length; i += 2) if (!has || pl[i] > jx) { jx = pl[i]; jy = pl[i + 1]; has = true; }
            tx = jx; ty = jy; double bd = -1;
            foreach (var pl in polys) for (int i = 0; i < pl.Length; i += 2) { double d = M.Hypot(pl[i] - jx, pl[i + 1] - jy); if (d > bd) { bd = d; tx = pl[i]; ty = pl[i + 1]; } }
            len = bd;
        }

        static bool Has(string[] a, string id) { if (a != null) for (int i = 0; i < a.Length; i++) if (a[i] == id) return true; return false; }

        // JavaScript's sort is stable; List.Sort is not
        static void StableSort<T>(List<T> a, Comparison<T> cmp)
        {
            for (int i = 1; i < a.Count; i++) { T v = a[i]; int j = i - 1; while (j >= 0 && cmp(a[j], v) > 0) { a[j + 1] = a[j]; j--; } a[j + 1] = v; }
        }

        public static RigDef Def(RigPlan plan, IList<RigPart> parts)
        {
            var ps = new List<RigPart>();
            foreach (var p in parts) if (p.species == plan.sheet && !Has(plan.drop, p.id) && p.polys != null && p.polys.Length > 0) ps.Add(p);
            var centre = new List<Pc>(); var side = new List<Pc>();
            foreach (var p in ps)
            {
                bool more = false; if (plan.wings != null) foreach (var w in plan.wings) if (w.id == p.id) more = true;
                if (p.side == "center") { if (more) continue; var c = new Pc { p = p, polys = p.polys }; Ext(c); centre.Add(c); }
                else { var c = new Pc { p = p, polys = p.polys }; Ext(c); JointAndTip(c.polys, out c.Jx, out c.Jy, out c.Tx, out c.Ty, out c.L); side.Add(c); }
            }
            double Y0 = double.PositiveInfinity, Y1 = double.NegativeInfinity;
            foreach (var c in centre) { Y0 = Math.Min(Y0, c.y0); Y1 = Math.Max(Y1, c.y1); }
            double span = Y1 - Y0, k = plan.len / span;
            // a low rise over each centre plate, so the spine has a crown to it without becoming a hull
            var dCy = new List<double>(); var dR = new List<double>();
            foreach (var c in centre) if (c.w > 18) { dCy.Add(c.cy); dR.Add(Math.Max(c.w, c.h) / 2); }
            var rig = new RigDef { k = k, crown = plan.crown.HasValue ? plan.crown.Value : 0.36, domeCy = dCy.ToArray(), domeR = dR.ToArray() };

            // legs: the plan names them, or the two longest blades that are not the wing are taken, fore and hind
            var want = new List<RigLegPlan>();
            if (plan.legs != null) want.AddRange(plan.legs);
            else
            {
                var c = new List<Pc>(); foreach (var q in side) if (q.L >= 30 && q.p.id != plan.wing) c.Add(q);
                StableSort(c, (a, b) => b.L.CompareTo(a.L));
                var two = new List<Pc>(); for (int i = c.Count > 2 ? 1 : 0; i < c.Count && two.Count < 2; i++) two.Add(c[i]);
                StableSort(two, (a, b) => a.Jy.CompareTo(b.Jy));
                if (two.Count > 0)
                {
                    want.Add(new RigLegPlan { id = two[0].p.id, f = 0.3, ang = 78 });
                    want.Add(new RigLegPlan { id = (two.Count > 1 ? two[1] : two[0]).p.id, f = 0.63, ang = 104 });
                }
            }
            // where the spine is cut into walker segments. Legs: between each pair of legs, so every pair has its own piece of body
            // (a centipede); each such piece turns about the point its legs hang from
            var legY = new List<double>();
            foreach (var l in want) { var q = Find(side, l.id); legY.Add(l.f.HasValue ? Y0 + l.f.Value * span : l.y.HasValue ? l.y.Value : q != null ? q.Jy : 0); }
            legY.Sort();
            var cuts = new List<double>();
            if (plan.cuts == RigCuts.Legs && legY.Count > 1)
            {
                int n = legY.Count; double d = (legY[n - 1] - legY[0]) / (n - 1);
                cuts.Add(legY[0] - d / 2);
                for (int i = 0; i + 1 < n; i++) cuts.Add((legY[i] + legY[i + 1]) / 2);
                cuts.Add(legY[n - 1] + d / 2);
                while (cuts[cuts.Count - 1] + d * 1.4 < Y1) cuts.Add(cuts[cuts.Count - 1] + d);
            }
            else if (plan.cuts == RigCuts.Parts)
            {
                // a cut between every centre part, as the ecology has it, where each part rides the spine on its own. Parts that
                // sit on top of one another stay together; no piece is shorter than a twentieth of the body
                var sorted = new List<Pc>(centre); StableSort(sorted, (a, b) => a.y0.CompareTo(b.y0));
                var c0 = new List<double>(); var c1 = new List<double>();
                foreach (var c in sorted)
                {
                    int last = c0.Count - 1;
                    if (last >= 0 && c.cy < c1[last]) c1[last] = Math.Max(c1[last], c.y1); else { c0.Add(c.y0); c1.Add(c.y1); }
                }
                for (int i = 0; i + 1 < c0.Count; i++)
                {
                    double y = (c1[i] + c0[i + 1]) / 2;
                    if (y - (cuts.Count > 0 ? cuts[cuts.Count - 1] : Y0) > span * 0.05 && Y1 - y > span * 0.05) cuts.Add(y);
                }
            }
            else if (plan.cuts == RigCuts.Fractions && plan.cutAt != null) foreach (double f in plan.cutAt) cuts.Add(Y0 + f * span);

            int N = cuts.Count + 1; var org = new double[N];
            for (int i = 0; i < N; i++)
            {
                double lo = i != 0 ? cuts[i - 1] : Y0, hi = i < cuts.Count ? cuts[i] : Y1; bool own = false;
                foreach (double y in legY) if (y > lo && y <= hi) { org[i] = y; own = true; break; }
                if (!own) org[i] = (lo + hi) / 2;
            }
            var def = new WalkerDef();
            // zF, zB: where this piece's front and back cuts fall, in its own frame (for checking the joints close)
            for (int i = 0; i < N; i++)
                def.segs.Add(new WalkerSeg { h = 0, gap = i != 0 ? (org[i] - org[i - 1]) * k : 0, cy = org[i], zF = (org[i] - (i != 0 ? cuts[i - 1] : Y0)) * k, zB = (org[i] - (i < cuts.Count ? cuts[i] : Y1)) * k });
            foreach (var c in centre) { var sg = def.segs[SegOf(cuts, c.cy)]; sg.parts.Add(new WalkerPart { id = c.p.id, polys = c.polys, cx = 200, cy = sg.cy, k = k }); }
            foreach (var q in side) if (!InWant(want, q.p.id, plan.wing) || Has(plan.keepArt, q.p.id)) { var sg = def.segs[SegOf(cuts, q.Jy)]; sg.parts.Add(new WalkerPart { id = q.p.id, polys = q.polys, cx = 200, cy = sg.cy, k = k, mirror = true }); }

            var legLen = new List<double>();
            foreach (var l in want)
            {
                var q = Find(side, l.id); if (q == null) continue;
                double sc = l.s.HasValue && l.s.Value != 0 ? l.s.Value : Math.Min(3, Math.Max(1, plan.leg / (q.L * k)));
                double jy = l.f.HasValue ? Y0 + l.f.Value * span : l.y.HasValue ? l.y.Value : q.Jy;
                double jx = l.f.HasValue || l.y.HasValue ? 200 - RimAt(centre, jy) * 0.8 : q.Jx;
                // the leg's own drawing, moved to hang from the joint and scaled (what the web cuts into bones)
                var moved = new double[q.polys.Length][];
                for (int a = 0; a < moved.Length; a++)
                {
                    var pl = q.polys[a]; var o = new double[pl.Length];
                    for (int j = 0; j + 1 < pl.Length; j += 2) { o[j] = jx + (pl[j] - q.Jx) * sc; o[j + 1] = jy + (pl[j + 1] - q.Jy) * sc; }
                    moved[a] = o;
                }
                double[] fr = plan.fracs ?? new[] { 0.4, 0.36, 0.24 }; double len = q.L * sc * k; var sg = def.segs[SegOf(cuts, jy)];
                double rim = RimAt(centre, jy), hx = Math.Max(0.25 * rim, Math.Min(200 - jx, rim * 0.85));
                sg.legs.Add(new WalkerLeg
                {
                    id = l.id, ang = l.ang.HasValue ? l.ang.Value : 90, len = len, fracs = fr, reach = l.reach.HasValue ? l.reach.Value : plan.reach.HasValue ? plan.reach.Value : 0.4, knee = l.knee,
                    hip = new[] { hx * k, rig.Lift(200 - hx, jy) * 0.5, (sg.cy - jy) * k },
                    artPolys = moved, artJ = new[] { jx, jy }, artT = new[] { jx + (q.Tx - q.Jx) * sc, jy + (q.Ty - q.Jy) * sc },
                });
                legLen.Add(len);
            }
            double Lm = 1;
            if (legLen.Count > 0) { var s = new List<double>(legLen); s.Sort(); Lm = s[s.Count / 2]; }
            foreach (var sg in def.segs) sg.h = (plan.h.HasValue ? plan.h.Value : 0.7) * Lm;

            // a wing: the species' own wing blade, cut into three bones, beating from where it met the body
            var wingPc = new List<Pc>(); var wingO = new List<RigWingPlan>();
            if (!string.IsNullOrEmpty(plan.wing)) { var q = Find(side, plan.wing); if (q != null) { wingPc.Add(q); wingO.Add(null); } }
            if (plan.wings != null) foreach (var w in plan.wings)
            {
                RigPart q = null; foreach (var x in ps) if (x.id == w.id) { q = x; break; }
                if (q == null) continue;
                var c = new Pc { p = q, polys = q.polys }; JointAndTip(c.polys, out c.Jx, out c.Jy, out c.Tx, out c.Ty, out c.L); wingPc.Add(c); wingO.Add(w);
            }
            for (int i = 0; i < wingPc.Count; i++)
            {
                var wg = wingPc[i]; var o = wingO[i];
                var sg = def.segs[SegOf(cuts, wg.Jy)]; double len = wg.L * k * (plan.wingScale != 0 ? plan.wingScale : 1), mx = (200 - wg.Jx) * k, mz = (sg.cy - wg.Jy) * k, my = rig.Lift(wg.Jx, wg.Jy) + 0.03;
                double dx = (wg.Jx - wg.Tx) / wg.L, dz = -(wg.Ty - wg.Jy) / wg.L;
                sg.arms.Add(new WalkerArm
                {
                    art = "SW-" + wg.p.id, artPolys = wg.polys, mount = new[] { mx, my, mz }, len = len, fracs = new[] { 0.4, 0.34, 0.26 },
                    rest = new[] { mx + dx * len * 0.86, my + 0.12 * len, mz + dz * len * 0.86 },
                    flap = new WalkerFlap { amps = o != null && o.amps != null ? o.amps : new double[] { 24, 18, 14 }, lags = new[] { 0, 0.1, 0.22 }, rate = o != null && o.rate != 0 ? o.rate : 4.2, phase = o != null ? o.phase : 0, ground = plan.wingGround.HasValue ? plan.wingGround.Value : 1 },
                });
            }
            def.smooth = def.segs.Count > 1; def.flatLimbs = plan.flat; def.Lm = Lm; def.floatDef = plan.floatDef;
            def.speed = (plan.speed.HasValue ? plan.speed.Value : 0.62) * M.Pow(Lm, 0.6); def.stride = (plan.stride.HasValue ? plan.stride.Value : 0.42) * Lm; def.lift = (plan.step.HasValue ? plan.step.Value : 0.2) * Lm;
            def.turn = plan.turn.HasValue ? plan.turn.Value : 1.4; def.bob = plan.bob.HasValue ? plan.bob.Value : 0.012; def.climb = plan.climb;
            rig.def = def;
            return rig;
        }

        static Pc Find(List<Pc> side, string id) { foreach (var q in side) if (q.p.id == id) return q; return null; }
        static bool InWant(List<RigLegPlan> want, string id, string wing) { if (!string.IsNullOrEmpty(wing) && wing == id) return true; foreach (var l in want) if (l.id == id) return true; return false; }
        static int SegOf(List<double> cuts, double y) { int i = 0; while (i < cuts.Count && y > cuts[i]) i++; return i; }
        static double RimAt(List<Pc> centre, double y)
        {
            double m = 0;
            foreach (var c in centre) foreach (var pl in c.polys) for (int j = 0; j < pl.Length; j += 2) if (Math.Abs(pl[j + 1] - y) < 10) m = Math.Max(m, Math.Abs(pl[j] - 200));
            return Math.Min(60, m != 0 ? m : 10);
        }

        /// <summary>The Kit Quad Mech (the qilin): a hull, turret, side pods and visor over four legs, one part per bone when segmented.
        /// `parts` is the whole library (it is looked up by id). A missing part is left out, a leg with a missing part too.</summary>
        public static WalkerDef Quad(IList<RigPart> parts, bool segmented = false)
        {
            var byId = new Dictionary<string, RigPart>(); foreach (var p in parts) byId[p.id] = p;
            var seg = new WalkerSeg { h = 0.62 };
            AddQuadPart(seg, byId, "P024", 0.62, -0.1, 0);
            AddQuadPart(seg, byId, "P523", 1.0, 0.02, -0.04);
            AddQuadPart(seg, byId, "P353", 0.46, 0.06, 0);
            AddQuadPart(seg, byId, "P619", 0.92, 0.1, -0.02);
            AddQuadPart(seg, byId, "P355", 0.44, 0.2, 0.44);
            if (segmented) { AddQuadLeg(seg, byId, new[] { "P128", "P183", "P444" }, 52, 1.55, true); AddQuadLeg(seg, byId, new[] { "P245", "P187", "P444" }, 128, 1.45, true); }
            else { AddQuadLeg(seg, byId, new[] { "P396" }, 52, 1.55, false); AddQuadLeg(seg, byId, new[] { "P183" }, 128, 1.45, false); }
            var def = new WalkerDef { frame = true, speed = 0.75, stride = 0.42, lift = 0.28, turn = 1.6, Lm = 1.5 };
            def.segs.Add(seg);
            return def;
        }

        static void AddQuadPart(WalkerSeg seg, Dictionary<string, RigPart> byId, string id, double w, double y, double z)
        {
            RigPart e; if (!byId.TryGetValue(id, out e) || e.polys == null) return;
            double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
            foreach (var pl in e.polys) for (int i = 0; i + 1 < pl.Length; i += 2) { x0 = Math.Min(x0, pl[i]); x1 = Math.Max(x1, pl[i]); y0 = Math.Min(y0, pl[i + 1]); y1 = Math.Max(y1, pl[i + 1]); }
            double cx = (x0 + x1) / 2;
            seg.parts.Add(new WalkerPart { id = id, polys = e.polys, mirror = e.side == "left", cx = cx != 0 ? cx : 1e-6, cy = (y0 + y1) / 2, k = w / (x1 - x0), y = y, z = z });
        }

        static void AddQuadLeg(WalkerSeg seg, Dictionary<string, RigPart> byId, string[] ids, double ang, double len, bool segmented)
        {
            foreach (var id in ids) { RigPart e; if (!byId.TryGetValue(id, out e) || e.polys == null) return; }
            double a = ang * Math.PI / 180, r = 0.3;
            seg.legs.Add(new WalkerLeg { id = ids[0], ang = ang, len = len, fracs = segmented ? new[] { 0.42, 0.4, 0.18 } : new[] { 0.4, 0.36, 0.24 }, reach = 0.6, hip = new[] { M.Sin(a) * r, 0.02, M.Cos(a) * r } });
        }

        // ---- which species each walker is, and which of its blades carry it (the web's PLANS) ----

        static RigLegPlan Lg(string id, double ang) { return new RigLegPlan { id = id, ang = ang }; }
        static WalkerFloat Fl(string kind, double? at, double rise, double? lag, double? fold, double? crawl, double? waves, double? amp, double? ampPow, double? bend, double? fin, double? speed)
        {
            return new WalkerFloat { kind = kind, at = at, rise = rise, lag = lag, fold = fold, crawl = crawl, swim = new WalkerSwim { waves = waves, amp = amp, ampPow = ampPow, bend = bend, fin = fin, speed = speed } };
        }
        static RigPlan Swimmer(string sheet, double len, double h, double rise, double waves, double amp, double ampPow, double bend, double fin, double swimSpeed, double speed, double stride, double turn)
        {
            return new RigPlan { sheet = sheet, len = len, h = h, cuts = RigCuts.Parts, legs = new RigLegPlan[0], floatDef = Fl("swim", null, rise, null, null, null, waves, amp, ampPow, bend, fin, swimSpeed), speed = speed, stride = stride, turn = turn };
        }

        public static Dictionary<string, RigPlan> Plans()
        {
            var P = new Dictionary<string, RigPlan>();
            P["puffer"] = new RigPlan { sheet = "sheet-blade-puffer", len = 2.6, h = 0.46, reach = 0.82, fracs = new[] { 0.3, 0.4, 0.3 }, legs = new[] { Lg("P029", 50), Lg("P028", 80), Lg("P027", 108), Lg("P026", 138) },
                floatDef = Fl("swim", 3.0, 0.8, 0, 0.3, null, 0.5, 0.5, 2.0, 0.6, 0.5, 0.7), speed = 0.8, stride = 0.42, step = 0.28, turn = 1.7 };
            P["strider"] = new RigPlan { sheet = "sheet-carapace-strider", len = 2.0, h = 0.5, reach = 0.8, fracs = new[] { 0.3, 0.4, 0.3 }, legs = new[] { Lg("P079", 60), Lg("P078", 96), Lg("P077", 132) }, speed = 0.8, stride = 0.44, step = 0.3, turn = 1.6 };
            P["pincer"] = new RigPlan { sheet = "sheet-pincer-crawler", climb = true, cuts = RigCuts.Legs, len = 1.3, leg = 0.8, h = 0.42, reach = 0.82, fracs = new[] { 0.3, 0.4, 0.3 }, legs = new[] { Lg("P252", 66), Lg("P254", 92), Lg("P256", 118) }, speed = 0.9, stride = 0.45, step = 0.3, turn = 1.8 };
            P["centiwyrm"] = new RigPlan { sheet = "pearl-chasing-centiwyrm", len = 2.8, leg = 0.6, h = 0.4, reach = 0.8, cuts = RigCuts.Parts,
                floatDef = Fl("swim", 3.0, 1.3, null, null, 0.35, 1.3, 1.5, 1.2, 1, 0.21, 1), legs = new[] { Lg("P398", 72), Lg("P400", 86), Lg("P402", 98), Lg("P404", 112) }, speed = 0.7, stride = 0.5, step = 0.26, turn = 1.3 };
            // no legs: the body page's swimmer. It slithers on land and swims with the ecology's own leech wave
            P["leech"] = Swimmer("sheet-studded-leech", 2.4, 0.16, 0.7, 1.6, 0.8, 0.6, 1.8, 0.2, 1, 0.7, 0.4, 1.6);
            // the ecology's own swimmers, legless, each part riding the spine as in the tank
            P["wisp"] = Swimmer("sheet-lantern-wisp", 0.9, 0.2, 0.5, 1, 1, 1, 1.6, 0.2, 0.7, 0.6, 0.3, 2.2);
            P["koi"] = Swimmer("sheet-koi", 2.4, 0.25, 0.6, 0.9, 1, 1.6, 1, 0.21, 1, 0.8, 0.4, 1.8);
            P["serpent"] = Swimmer("sheet-serpent", 3.2, 0.2, 0.6, 1.6, 0.55, 0.7, 2.2, 0.32, 1.1, 0.9, 0.4, 1.6);
            P["jelly"] = Swimmer("sheet-bell-jelly", 2.2, 0.3, 0.8, 1.1, 0.5, 1, 2, 0.3, 0.6, 0.5, 0.4, 1.2);
            P["manta"] = Swimmer("sheet-glass-manta", 5, 0.3, 0.9, 0.45, 0.35, 2.2, 0.7, 0.42, 0.8, 0.8, 0.5, 1);
            P["lancer"] = new RigPlan { sheet = "crowned-sickle-lancer", len = 2.4, leg = 0.75, h = 0.48, reach = 0.78, wing = "P549", wings = new[] { new RigWingPlan { id = "P550", amps = new double[] { 15, 11, 9 }, phase = 0.9 } }, drop = new[] { "P551" }, wingGround = 0.65,
                floatDef = new WalkerFloat { kind = "fly", at = 3.0, rise = 2.2, swim = new WalkerSwim { speed = 1.1 } }, legs = new[] { Lg("P556", 56), Lg("P555", 88), Lg("P554", 120) }, speed = 0.75, stride = 0.44, step = 0.28, turn = 1.5 };
            return P;
        }
    }
}
