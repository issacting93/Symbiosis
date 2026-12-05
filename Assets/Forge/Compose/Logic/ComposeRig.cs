// Forge.Compose: a placed creature -> the tank's species rig, so it can swim.
//
// The web does this for a kit sheet as drawn in world/forges/fish-tool/pipeline/from-kit.mjs (which parts sway, which is the head
// and which the tail, how big) and pipeline/lib/rig.mjs buildSpecies (each part's row of the rig: group, side, anchor, y range,
// beat, phase). This is those two, for any placements (a Compose design, a Bestiary layout) in place of a sheet as drawn:
//   - every placement is one rig part; a side part is two (left, then its mirror)
//   - a side part the kit calls a wing, fin, claw, frond or blade sways from where it joins the body (role fin, group 4);
//     the topmost centre part is the head (group 1), the lowest the tail (group 3); the rest ride the body wave (plate, group 0)
//   - the creature is scaled to a given length and its x is measured from the middle of its body parts (the spine)
// Two differences from the web, on purpose:
//   - rig.mjs closes every stroke into a loop; here a stroke stays open or closed as drawn
//   - detailsFollowCell (off: as the web): a swaying cell's details sway with it, about the cell's own anchor and on its beat,
//     so a wing and the marks drawn on it move as one piece. The web gives every part its own anchor, and the marks shear
//     against the wing. The golden test runs with it off.
using System;
using System.Collections.Generic;

namespace Forge.Compose
{
    /// <summary>One stroke of a part's drawing in the part's own frame ((0, 0) is its origin, y down): flat x0, y0, x1, y1, ...</summary>
    public struct ArtStroke { public bool closed; public double[] pts; }

    public sealed class RigRow
    {
        public int index;
        public string id, role, partId;
        public int side;                 // -1 left, 0 centre, 1 right
        public int group;
        public double anchorX, anchorY, rangeLo, rangeHi, beatAmp, phase, parent = -1, spineY;
        public int placement;            // index into the placements it came from
        public bool mirrored;            // the right-hand copy of a side part
        public string Letter { get { return side < 0 ? "L" : side > 0 ? "R" : "C"; } }
    }

    public struct RigStroke { public int part; public bool closed; public double[] pts; }

    public sealed class RigPlan
    {
        public string key;
        public readonly List<RigRow> parts = new List<RigRow>();
        public readonly List<RigStroke> strokes = new List<RigStroke>();
        public double[] bounds = { 0, 0, 0, 0 };   // x0, y0, x1, y1 in species units
        public double scale;                        // species units per plan unit
    }

    public static class ComposeRig
    {
        static readonly HashSet<string> Sway = new HashSet<string>(StringComparer.Ordinal) { "wing", "fin", "claw", "frond", "blade" };
        public const double Axis = 200;

        sealed class Used { public int i; public Placed p; public ComposePart q; public IList<ArtStroke> art; public double y0, y1; public string feature; }
        sealed class Entry { public Used u; public int side; public string role; public int slot; public bool mirror; public List<double[]> polys = new List<double[]>(); public double[] bbox; }

        /// <param name="key">the species key the part ids are made from</param>
        /// <param name="length">how long the creature is, in species units (nose to tail)</param>
        /// <param name="top">where its top sits on the y axis (the web species' bounds[1])</param>
        public static RigPlan Build(string key, IList<Placed> placed, Func<string, ComposePart> byId, Func<string, IList<ArtStroke>> artOf, double length, double top, bool detailsFollowCell = false)
        {
            var plan = new RigPlan { key = key };
            var used = new List<Used>();
            for (int i = 0; i < placed.Count; i++)
            {
                var p = placed[i]; var q = byId(p.part); if (q == null) continue;
                var art = artOf(p.part); if (art == null || art.Count == 0) continue;   // a drawing that renders nothing
                used.Add(new Used { i = i, p = p, q = q, art = art, y0 = p.y - q.h * p.scale / 2, y1 = p.y + q.h * p.scale / 2, feature = string.IsNullOrEmpty(q.feature) ? "body" : q.feature });
            }
            if (used.Count == 0) return plan;
            double Y0 = double.PositiveInfinity, Y1 = double.NegativeInfinity;
            foreach (var u in used) { Y0 = Math.Min(Y0, u.y0); Y1 = Math.Max(Y1, u.y1); }
            double s = length / (Y1 - Y0), oy = top - Y0 * s;
            if (!(s > 0) || double.IsInfinity(s)) { s = 1; oy = top - Y0; }
            plan.scale = s;
            // the head and the tail: the topmost and the lowest centre parts (a tie goes to the later one, as reduce() leaves it)
            Used topU = null, lowU = null; int centres = 0;
            foreach (var u in used)
            {
                if (u.p.side != "c") continue;
                centres++;
                if (topU == null || !(topU.y0 < u.y0)) topU = u;
                if (lowU == null || !(lowU.y1 > u.y1)) lowU = u;
            }
            if (centres <= 1) lowU = null;
            // the sway slots: the swaying side parts' ids, top to bottom
            var swayers = new List<KeyValuePair<int, Used>>();
            foreach (var u in used) if (u.p.side != "c" && Sway.Contains(u.feature)) swayers.Add(new KeyValuePair<int, Used>(swayers.Count, u));
            swayers.Sort((a, b) => { int c = a.Value.p.y.CompareTo(b.Value.p.y); return c != 0 ? c : a.Key.CompareTo(b.Key); });
            var slots = new List<string>();
            foreach (var kv in swayers) if (!slots.Contains(kv.Value.q.id)) slots.Add(kv.Value.q.id);

            var entries = new List<Entry>();
            foreach (var u in used)
            {
                bool centre = u.p.side == "c";
                bool sway = !centre && Sway.Contains(u.feature);
                string role = sway ? "fin" : u == topU ? "head" : u == lowU ? "tail" : "plate";
                int slot = sway ? slots.IndexOf(u.q.id) : -1;
                if (centre) entries.Add(Place(u, 0, role, slot, false, s, oy));
                else if (u.p.free) entries.Add(Place(u, u.p.x <= Axis ? -1 : 1, role, slot, false, s, oy));
                else { entries.Add(Place(u, -1, role, slot, false, s, oy)); entries.Add(Place(u, 1, role, slot, true, s, oy)); }
            }
            // the spine: the middle of the body parts' boxes (everything that does not sway). x is measured from it
            double cx = 0, cy = 0; int nb = 0;
            foreach (var e in entries) if (e.role != "fin") { cx += (e.bbox[0] + e.bbox[2]) / 2; cy += (e.bbox[1] + e.bbox[3]) / 2; nb++; }
            if (nb > 0) { cx /= nb; cy /= nb; }
            foreach (var e in entries)
            {
                foreach (var poly in e.polys) for (int i = 0; i < poly.Length; i += 2) poly[i] -= cx;
                e.bbox[0] -= cx; e.bbox[2] -= cx;
            }
            // the rows (rig.mjs buildSpecies)
            var slotOrder = new Dictionary<int, int>();
            double bx0 = double.PositiveInfinity, by0 = double.PositiveInfinity, bx1 = double.NegativeInfinity, by1 = double.NegativeInfinity;
            for (int idx = 0; idx < entries.Count; idx++)
            {
                var e = entries[idx];
                var row = new RigRow { index = idx, role = e.role, side = e.side, partId = e.u.q.id, placement = e.u.i, mirrored = e.mirror };
                row.group = e.role == "head" ? 1 : e.role == "tail" ? 3 : e.role == "fin" ? 4 : 0;
                double minX = e.bbox[0], minY = e.bbox[1], maxX = e.bbox[2], maxY = e.bbox[3];
                if (e.role == "fin")
                {
                    // the anchor: this part's own point nearest the middle of the body, its real attach point
                    double best = double.PositiveInfinity, ax = (minX + maxX) / 2, ay = (minY + maxY) / 2;
                    foreach (var poly in e.polys) for (int i = 0; i + 1 < poly.Length; i += 2)
                    {
                        double dx = poly[i], dy = poly[i + 1] - cy, d = Math.Sqrt(dx * dx + dy * dy);
                        if (d < best) { best = d; ax = poly[i]; ay = poly[i + 1]; }
                    }
                    row.anchorX = ax; row.anchorY = ay;
                    int slot = e.slot < 0 ? 0 : e.slot, so;
                    if (!slotOrder.TryGetValue(slot, out so)) slotOrder[slot] = so = slotOrder.Count;
                    row.beatAmp = 0.18 * (e.side < 0 ? 1 : -1);   // the swing is mirrored left and right
                    row.phase = so * (Math.PI * 2 / Math.Max(1, slotOrder.Count));
                }
                else { row.anchorX = (minX + maxX) / 2; row.anchorY = (minY + maxY) / 2; }
                row.spineY = row.anchorY; row.rangeLo = minY; row.rangeHi = maxY;
                row.id = key + "-" + idx.ToString("00") + "-" + e.role + "-" + row.Letter;
                plan.parts.Add(row);
                for (int k = 0; k < e.polys.Count; k++)
                {
                    var poly = e.polys[k];
                    plan.strokes.Add(new RigStroke { part = idx, closed = e.u.art[k].closed, pts = poly });
                    if (poly.Length < 4) continue;
                    for (int i = 0; i + 1 < poly.Length; i += 2) { bx0 = Math.Min(bx0, poly[i]); bx1 = Math.Max(bx1, poly[i]); by0 = Math.Min(by0, poly[i + 1]); by1 = Math.Max(by1, poly[i + 1]); }
                }
            }
            if (!double.IsInfinity(bx0)) plan.bounds = new[] { bx0, by0, bx1, by1 };
            if (detailsFollowCell)
                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    if (e.role != "fin" || e.u.p.role != "detail") continue;
                    for (int j = 0; j < entries.Count; j++)
                    {
                        var m = entries[j];
                        if (m.role != "fin" || m.u.p.role != "cell" || m.u.p.cell != e.u.p.cell || m.u.p.copy != e.u.p.copy || m.mirror != e.mirror || m.side != e.side) continue;
                        var row = plan.parts[i]; var lead = plan.parts[j];
                        row.anchorX = lead.anchorX; row.anchorY = lead.anchorY; row.spineY = lead.spineY; row.phase = lead.phase; row.beatAmp = lead.beatAmp;
                        break;
                    }
                }
            return plan;
        }

        // one part's strokes on the plan (its own frame: flipped, scaled, turned, moved; mirrored for the right-hand copy), then in species units
        static Entry Place(Used u, int side, string role, int slot, bool mirror, double s, double oy)
        {
            var e = new Entry { u = u, side = side, role = role, slot = slot, mirror = mirror };
            double k = u.p.scale, r = u.p.rot * Math.PI / 180, c = u.p.rot == 0 ? 1 : Math.Cos(r), sn = u.p.rot == 0 ? 0 : Math.Sin(r), fx = u.p.flip ? -1 : 1;
            double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
            foreach (var st in u.art)
            {
                var src = st.pts ?? new double[0];
                var o = new double[src.Length - (src.Length & 1)];
                for (int i = 0; i + 1 < src.Length; i += 2)
                {
                    double px = src[i] * k * fx, py = src[i + 1] * k;
                    double X = px * c - py * sn + u.p.x, Y = px * sn + py * c + u.p.y;
                    if (mirror) X = 2 * Axis - X;
                    double x = (X - Axis) * s, y = Y * s + oy;
                    o[i] = x; o[i + 1] = y;
                    if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
                e.polys.Add(o);
            }
            e.bbox = new[] { minX, minY, maxX, maxY };
            return e;
        }

        /// <summary>The creature's line art on the 400-wide plan, mirrors included: flat polylines (for drawing a thumbnail).</summary>
        public static List<ArtStroke> PlanLines(IList<Placed> placed, Func<string, ComposePart> byId, Func<string, IList<ArtStroke>> artOf)
        {
            var o = new List<ArtStroke>();
            foreach (var p in placed)
            {
                var q = byId(p.part); if (q == null) continue;
                var art = artOf(p.part); if (art == null) continue;
                double k = p.scale, r = p.rot * Math.PI / 180, c = p.rot == 0 ? 1 : Math.Cos(r), sn = p.rot == 0 ? 0 : Math.Sin(r), fx = p.flip ? -1 : 1;
                int copies = p.side == "l" && !p.free ? 2 : 1;
                for (int m = 0; m < copies; m++)
                    foreach (var st in art)
                    {
                        if (st.pts == null || st.pts.Length < 4) continue;
                        var d = new double[st.pts.Length - (st.pts.Length & 1)];
                        for (int i = 0; i + 1 < st.pts.Length; i += 2)
                        {
                            double px = st.pts[i] * k * fx, py = st.pts[i + 1] * k;
                            double X = px * c - py * sn + p.x, Y = px * sn + py * c + p.y;
                            d[i] = m == 1 ? 2 * Axis - X : X; d[i + 1] = Y;
                        }
                        o.Add(new ArtStroke { closed = st.closed, pts = d });
                    }
            }
            return o;
        }
    }
}
