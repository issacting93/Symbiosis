// Forge.Compose: creature cells (packages/kit/creature-cells.js, line for line). Splits a sheet species into the parts you swap
// ("cells", laid on a hex grid: a spine column, side cells mirrored across it) and the parts that ride along ("details", each kept
// with its nearest cell, at the spot it was drawn). Swap a cell and its details stay.
//
// Everything is on the web's 400-wide sheet plan: the centre line is x = 200, y runs down, a side part sits on the left and is
// mirrored at 400 - x.
using System;
using System.Collections.Generic;

namespace Forge.Compose
{
    /// <summary>What Compose needs to know of a kit part (packages/kit/data/creature-parts.json + creature-catalog.json).</summary>
    public sealed class ComposePart
    {
        public string id, sheet;
        public string side;                  // "center" | "left"
        public string feature = "", hidden = "";
        public double w, h, ox, oy, tw, bw;
        public int rank;                     // its place in the kit (the web's Object.keys(byId) order): paint order within a role
        public bool IsCentre { get { return side == "center" || side == "c"; } }
        public BloomBox Box { get { return new BloomBox(w, h); } }
    }

    /// <summary>A sheet's body plan (CreatureCells.plan).</summary>
    public sealed class CellPlan
    {
        public List<string> spine = new List<string>();
        public List<KeyValuePair<string, int>> sides = new List<KeyValuePair<string, int>>();   // id, j: between spine cells j and j + 1 (-1: above the head)
        public Dictionary<string, List<string>> det = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        public List<string> halo = new List<string>();
        public List<string> body = new List<string>();

        public IEnumerable<string> CellKeys()
        {
            for (int i = 0; i < spine.Count; i++) yield return "s" + i;
            for (int i = 0; i < sides.Count; i++) yield return "l" + i;
        }

        /// <summary>The part a cell was drawn with ("s3" -> spine[3], "l1" -> sides[1]), or null.</summary>
        public string OrigOf(string key)
        {
            int i;
            if (string.IsNullOrEmpty(key) || !int.TryParse(key.Substring(1), out i) || i < 0) return null;
            if (key[0] == 's') return i < spine.Count ? spine[i] : null;
            if (key[0] == 'l') return i < sides.Count ? sides[i].Key : null;
            return null;
        }

        /// <summary>"c" for a spine cell, "l" for a side cell.</summary>
        public static string SideOf(string key) { return !string.IsNullOrEmpty(key) && key[0] == 's' ? "c" : "l"; }
    }

    /// <summary>One cell of the grid (CreatureCells.cells): where it is drawn (gx, gy on a 56 x 48 flat-top lattice) and what it holds.</summary>
    public sealed class GridCell
    {
        public string key, id, side, label;
        public int row, copy;
        public double gx, gy;
        public bool mirror;
    }

    /// <summary>One placed part (CreatureCells.compose): its origin at (x, y) on the 400-wide plan.</summary>
    public sealed class Placed
    {
        public string part;
        public double x, y, scale = 1;
        public string side;                  // "c" | "l" (l: mirrored at 400 - x)
        public string role;                  // cell | detail
        public string cell;                  // the cell it belongs to
        public int copy;                     // which repeat of its body row (0: the row as drawn)
        public double rot;                   // degrees (0 on the web's sheets; set by a Unity cell tweak)
        public bool flip;                    // drawn mirrored in its own frame
        public bool free;                    // a side part that is not mirrored (symmetry off)
        public Placed Clone() { return (Placed)MemberwiseClone(); }
    }

    public static class CreatureCells
    {
        public const double Axis = 200;
        static string S(ComposePart p) { return p.IsCentre ? "c" : "l"; }
        static bool Inside(ComposePart a, ComposePart b) { return Math.Abs(a.ox - b.ox) <= b.w / 2 && Math.Abs(a.oy - b.oy) <= b.h / 2; }
        static bool Tiny(ComposePart p) { return Math.Max(p.w, p.h) < 22 || p.w * p.h < 300; }
        static bool Empty(ComposePart p) { return p.hidden == "empty"; }
        static bool IsHalo(ComposePart p)
        {
            double m = Math.Max(p.w, p.h);
            return S(p) == "c" && (((p.feature == "halo" || p.feature == "ring") && m >= 50) || (m >= 90 && Math.Abs(p.w - p.h) < 0.2 * m));
        }
        static double Manhattan(ComposePart a, ComposePart k) { return Math.Abs(a.ox - k.ox) + Math.Abs(a.oy - k.oy); }

        // a stable sort (Array.prototype.sort is stable; List.Sort is not)
        static List<T> StableSort<T>(IEnumerable<T> src, Comparison<T> cmp)
        {
            var l = new List<KeyValuePair<int, T>>(); int n = 0;
            foreach (var x in src) l.Add(new KeyValuePair<int, T>(n++, x));
            l.Sort((a, b) => { int c = cmp(a.Value, b.Value); return c != 0 ? c : a.Key.CompareTo(b.Key); });
            var o = new List<T>(l.Count);
            foreach (var kv in l) o.Add(kv.Value);
            return o;
        }
        static int Sign(double d) { return d < 0 ? -1 : d > 0 ? 1 : 0; }

        /// <summary>The body plan of one sheet's parts (in the kit's order).</summary>
        public static CellPlan Plan(IList<ComposePart> parts)
        {
            var P = new List<ComposePart>();
            foreach (var p in parts) if (!Empty(p)) P.Add(p);
            // biggest first, then by id
            var ids = StableSort(P, (a, b) => { int c = Sign(b.w * b.h - a.w * a.h); return c != 0 ? c : (string.CompareOrdinal(a.id, b.id) < 0 ? -1 : 1); });
            var owner = new Dictionary<string, ComposePart>(StringComparer.Ordinal);
            var ownerOrder = new List<string>();   // a Map keeps the order its keys were first set in
            Action<string, ComposePart> setOwner = (id, b) => { if (!owner.ContainsKey(id)) ownerOrder.Add(id); owner[id] = b; };
            // a part inside a bigger one on the same side rides it (a halo rings the body; it does not swallow it)
            for (int i = 0; i < ids.Count; i++)
            {
                var k = ids[i];
                for (int q = 0; q < i; q++)
                {
                    var b = ids[q];
                    if (owner.ContainsKey(b.id) || S(b) != S(k) || !Inside(k, b)) continue;
                    if (IsHalo(b) && !Tiny(k) && !IsHalo(k)) continue;
                    setOwner(k.id, b); break;
                }
            }
            Func<List<ComposePart>> prim = () => { var o = new List<ComposePart>(); foreach (var k in ids) if (!owner.ContainsKey(k.id)) o.Add(k); return o; };
            // tiny bits are never cells: they ride the nearest real cell
            foreach (var k in prim())
            {
                if (!Tiny(k)) continue;
                ComposePart best = null;
                foreach (var c in prim())
                {
                    if (c == k || Tiny(c) || !(S(c) == S(k) || S(k) == "l")) continue;
                    if (best == null || Manhattan(c, k) < Manhattan(best, k)) best = c;
                }
                if (best != null) setOwner(k.id, best);
            }
            // small side bits hugging the spine belong to the spine cell at their height
            var cp = StableSort(prim().FindAll(k => S(k) == "c" && !IsHalo(k)), (a, b) => Sign(a.oy - b.oy));
            foreach (var k in prim())
            {
                if (cp.Count == 0 || S(k) != "l" || !(k.w * k.h < 500) || !(k.ox >= 178)) continue;
                ComposePart best = cp[0];
                for (int i = 1; i < cp.Count; i++) if (Math.Abs(cp[i].oy - k.oy) < Math.Abs(best.oy - k.oy)) best = cp[i];
                setOwner(k.id, best);
            }
            var byId = new Dictionary<string, ComposePart>(StringComparer.Ordinal);
            foreach (var p in parts) byId[p.id] = p;
            Func<string, string> root = (id) =>
            {
                var seen = new HashSet<string>(StringComparer.Ordinal); string r = id;
                while (owner.ContainsKey(r) && !seen.Contains(r)) { seen.Add(r); r = owner[r].id; }
                return r;
            };
            var pr = prim();
            var plan = new CellPlan();
            foreach (var k in pr) plan.det[k.id] = new List<string>();
            foreach (var id in ownerOrder) { List<string> l; if (plan.det.TryGetValue(root(id), out l)) l.Add(id); }
            foreach (var p in parts)
            {
                if (!Empty(p) || pr.Count == 0) continue;   // empty drawings still ride along
                ComposePart c = pr[0];
                for (int i = 1; i < pr.Count; i++) if (Manhattan(pr[i], p) < Manhattan(c, p)) c = pr[i];
                plan.det[c.id].Add(p.id);
            }
            var spine = StableSort(pr.FindAll(k => S(k) == "c"), (a, b) => Sign(a.oy - b.oy));
            var body = spine.FindAll(k => !IsHalo(k));
            var ys = new List<double>();
            foreach (var k in body.Count > 0 ? body : spine) ys.Add(k.oy);
            foreach (var k in StableSort(pr.FindAll(x => S(x) == "l"), (a, b) => Sign(a.oy - b.oy)))
            {
                int j = -1;
                for (int i = 0; i < ys.Count; i++) if (k.oy >= ys[i]) j = i;
                if (ys.Count > 0 && j == ys.Count - 1 && !(k.oy > ys[ys.Count - 1] + 5)) j = ys.Count - 2;
                if (ys.Count == 0) j = plan.sides.Count - 1;
                plan.sides.Add(new KeyValuePair<string, int>(k.id, j));
            }
            foreach (var k in spine) { plan.spine.Add(k.id); if (IsHalo(k)) plan.halo.Add(k.id); }
            foreach (var k in body) plan.body.Add(k.id);
            return plan;
        }

        // body rows: the spine cells that are not halos, in order; segments repeat (or drop) the row before the tail
        static List<string> Rows(CellPlan pl) { return pl.body != null && pl.body.Count > 0 ? pl.body : pl.spine; }
        public static int RepeatRow(CellPlan pl) { int n = Rows(pl).Count; return n >= 3 ? n - 2 : n - 1; }
        /// <summary>How many body rows may be dropped (lo, zero or negative) or added (hi).</summary>
        public static void SegRange(CellPlan pl, out int lo, out int hi) { lo = -Math.Max(0, RepeatRow(pl) - 1); hi = 8; }
        public static int ClampSegs(CellPlan pl, int s) { int lo, hi; SegRange(pl, out lo, out hi); return Math.Max(lo, Math.Min(hi, s)); }

        struct Ord { public string id; public int row, copy; public bool halo; }

        /// <summary>The hex grid positions for drawing the grid; segs adds (+) or removes (-) body rows.</summary>
        public static List<GridCell> Cells(CellPlan pl, int segs = 0)
        {
            var R = Rows(pl); segs = ClampSegs(pl, segs); int r = RepeatRow(pl);
            var outv = new List<GridCell>();
            var order = new List<Ord>();
            foreach (var id in pl.spine) if (!R.Contains(id)) order.Add(new Ord { id = id, row = -1, copy = 0, halo = true });
            for (int i = 0; i < R.Count; i++)
            {
                if (segs < 0 && i <= r && i > r + segs) continue;
                order.Add(new Ord { id = R[i], row = i, copy = 0 });
                if (i == r) for (int c = 1; c <= segs; c++) order.Add(new Ord { id = R[i], row = i, copy = c });
            }
            double gy = 72; int last = order.Count - 1;
            for (int n = 0; n < order.Count; n++)
            {
                var o = order[n];
                string label = o.halo ? "HALO" : o.row == 0 ? "HEAD" : n == last ? "TAIL" : "S" + n.ToString("00");
                outv.Add(new GridCell { key = "s" + pl.spine.IndexOf(o.id), id = o.id, side = "c", row = o.row, copy = o.copy, label = label, gx = 230, gy = gy });
                // side cells below this row (those above the head go with the first row)
                var list = new List<string>();
                if (!o.halo)
                {
                    foreach (var s in pl.sides) if (s.Value == o.row) list.Add(s.Key);
                    if (o.row == 0 && o.copy == 0) foreach (var s in pl.sides) if (s.Value == -1) list.Add(s.Key);
                }
                for (int lane = 0; lane < list.Count; lane++)
                {
                    string id = list[lane];
                    int k = pl.sides.FindIndex(s => s.Key == id), ii = lane % 4, extra = lane / 4;
                    outv.Add(new GridCell { key = "l" + k, id = id, side = "l", row = o.row, copy = o.copy, label = pl.sides[k].Value < 0 ? "CREST" : "J" + n.ToString("00"),
                        gx = 188 - 42 * ii, gy = gy + 24 - 24 * (ii % 2) + 48 * extra, mirror = true });
                }
                gy += 48;
            }
            return outv;
        }

        /// <summary>
        /// The placements of a sheet with its edits (CreatureCells.compose): cells first then details; within each, the kit's order.
        /// swap: cell key -> part id; off: cell keys whose details are hidden; details false: no details at all.
        /// </summary>
        public static List<Placed> Compose(CellPlan pl, Func<string, ComposePart> byId, IDictionary<string, string> swap, ICollection<string> off, bool details, int segsIn)
        {
            var R = Rows(pl); int r = RepeatRow(pl), segs = ClampSegs(pl, segsIn);
            Func<int, double> y = (i) => byId(R[Math.Max(0, Math.Min(R.Count - 1, i))]).oy;
            // one body row's height: the step from the row above to the repeated row
            double rowGap;
            if (R.Count > 1) rowGap = Math.Abs(y(r) - y(r > 0 ? r - 1 : 1));
            else { var p0 = R.Count > 0 ? byId(R[0]) : null; rowGap = p0 != null ? p0.h * 0.8 : 40; }
            rowGap = Math.Max(8, rowGap);
            var outv = new List<Placed>();
            foreach (var key in pl.CellKeys())
            {
                string origId = pl.OrigOf(key);
                var o = byId(origId);
                int row;
                if (key[0] == 's') { int i = R.IndexOf(origId); row = i < 0 ? -1 : i; }
                else { int j = pl.sides[int.Parse(key.Substring(1))].Value; row = j < 0 ? 0 : j; }
                bool removed = segs < 0 && row <= r && row > r + segs;
                if (o == null || (pl.halo.Contains(origId) ? false : removed)) continue;
                int copies = row == r && segs > 0 ? segs + 1 : 1;
                for (int c = 0; c < copies; c++)
                {
                    double dy = (row > r ? segs * rowGap : 0) + c * rowGap;
                    string sw; ComposePart p = null;
                    if (swap != null && swap.TryGetValue(key, out sw) && !string.IsNullOrEmpty(sw)) p = byId(sw);
                    if (p == null) p = o;
                    double s = p.id == o.id ? 1 : Math.Max(0.4, Math.Min(2.5, Math.Max(o.w, o.h) / Math.Max(p.w, p.h)));
                    outv.Add(new Placed { part = p.id, x = S(o) == "c" ? Axis : o.ox, y = o.oy + dy, scale = s, side = S(o), role = "cell", cell = key, copy = c });
                    List<string> dl;
                    if (details && !(off != null && off.Contains(key)) && pl.det.TryGetValue(origId, out dl))
                        foreach (var d in dl)
                        {
                            var q = byId(d); if (q == null) continue;
                            outv.Add(new Placed { part = d, x = S(q) == "c" ? Axis : q.ox, y = q.oy + dy, scale = 1, side = S(q), role = "detail", cell = key, copy = c });
                        }
                }
            }
            // cells paint first, details on top; within each, the sheet's order
            return StableSort(outv, (a, b) =>
            {
                if (a.role != b.role) return a.role == "cell" ? -1 : 1;
                return byId(a.part).rank.CompareTo(byId(b.part).rank);
            });
        }

        /// <summary>The box round a set of placements, mirrors included: x0, y0, x1, y1.</summary>
        public static double[] Bounds(IList<Placed> placements, Func<string, ComposePart> byId)
        {
            double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
            foreach (var pl in placements)
            {
                var p = byId(pl.part); if (p == null) continue;
                double r = pl.rot * Math.PI / 180, c = Math.Abs(Math.Cos(r)), s = Math.Abs(Math.Sin(r));
                double w0 = p.w * pl.scale / 2, h0 = p.h * pl.scale / 2, hw = c * w0 + s * h0, hh = s * w0 + c * h0;
                x0 = Math.Min(x0, pl.x - hw); x1 = Math.Max(x1, pl.x + hw);
                if (pl.side == "l" && !pl.free) { double mx = 2 * Axis - pl.x; x0 = Math.Min(x0, mx - hw); x1 = Math.Max(x1, mx + hw); }
                y0 = Math.Min(y0, pl.y - hh); y1 = Math.Max(y1, pl.y + hh);
            }
            return new[] { x0, y0, x1, y1 };
        }
    }
}
