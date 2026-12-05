// Forge.Compose: the kit as the Compose page holds it (world/forge/web/compose-hex.html and compose.html, the sheet model):
// every sheet's body plan, the pool a cell's replacements are drawn from (every cell of the same side across all the sheets),
// the ring of options a cell opens (the "hex bloom": the chosen part in the middle, the closest in shape round it), and the
// creature a design places.
using System;
using System.Collections.Generic;

namespace Forge.Compose
{
    /// <summary>A sheet's entry in the catalogue (creature-catalog.json sheets).</summary>
    public sealed class SheetInfo
    {
        public string id, name = "", family = "", hero = "";
        public double order = 1e6;
    }

    public sealed class ComposeKit
    {
        readonly Dictionary<string, ComposePart> byId = new Dictionary<string, ComposePart>(StringComparer.Ordinal);
        readonly Dictionary<string, SheetInfo> sheetInfo = new Dictionary<string, SheetInfo>(StringComparer.Ordinal);
        readonly Dictionary<string, List<ComposePart>> bySheet = new Dictionary<string, List<ComposePart>>(StringComparer.Ordinal);
        readonly Dictionary<string, CellPlan> plans = new Dictionary<string, CellPlan>(StringComparer.Ordinal);

        /// <summary>Every part, in the kit's order (by id: the order of creature-parts.json).</summary>
        public readonly List<ComposePart> Parts = new List<ComposePart>();
        /// <summary>The sheets Compose offers, in catalogue order (no glyph sheets).</summary>
        public readonly List<string> Species = new List<string>();
        /// <summary>The look-alike pools: every spine cell (c) and every side cell (l) across the sheets.</summary>
        public readonly List<string> PoolC = new List<string>(), PoolL = new List<string>();

        /// <param name="parts">every kit part (any order: they are put in id order, which is the web file's order)</param>
        /// <param name="sheets">the catalogue's sheets</param>
        public ComposeKit(IEnumerable<ComposePart> parts, IEnumerable<SheetInfo> sheets)
        {
            Parts.AddRange(parts);
            Parts.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            for (int i = 0; i < Parts.Count; i++)
            {
                var p = Parts[i]; p.rank = i; byId[p.id] = p;
                List<ComposePart> l;
                if (!bySheet.TryGetValue(p.sheet ?? "", out l)) bySheet[p.sheet ?? ""] = l = new List<ComposePart>();
                l.Add(p);
            }
            if (sheets != null) foreach (var s in sheets) if (s != null && s.id != null) sheetInfo[s.id] = s;
            // CreatureCatalog.orderSheets: catalogue order, unknown sheets last, then by id; then the page's filter
            var ids = new List<string>();
            foreach (var p in Parts) if (!ids.Contains(p.sheet)) ids.Add(p.sheet);
            ids.Sort((a, b) => { int c = OrderOf(a).CompareTo(OrderOf(b)); return c != 0 ? c : string.CompareOrdinal(a, b); });
            foreach (var s in ids)
            {
                SheetInfo si; sheetInfo.TryGetValue(s, out si);
                if (s == "sheet-xenoglyph" || (si != null && si.family == "marks")) continue;
                Species.Add(s);
            }
            foreach (var sp in Species)
            {
                var pl = Plan(sp);
                PoolC.AddRange(pl.spine);
                foreach (var s in pl.sides) PoolL.Add(s.Key);
            }
        }

        double OrderOf(string sheet) { SheetInfo s; return sheetInfo.TryGetValue(sheet, out s) ? s.order : 1e6; }
        public SheetInfo Sheet(string id) { SheetInfo s; return id != null && sheetInfo.TryGetValue(id, out s) ? s : null; }
        public string SheetName(string id) { var s = Sheet(id); return s != null && !string.IsNullOrEmpty(s.name) ? s.name : (id ?? "").Replace("sheet-", "").Replace('-', ' '); }
        public ComposePart Part(string id) { ComposePart p; return id != null && byId.TryGetValue(id, out p) ? p : null; }
        public IList<ComposePart> PartsOf(string sheet) { List<ComposePart> l; return sheet != null && bySheet.TryGetValue(sheet, out l) ? l : new List<ComposePart>(); }
        public bool HasSheet(string sheet) { return sheet != null && bySheet.ContainsKey(sheet); }

        public CellPlan Plan(string sheet)
        {
            CellPlan pl;
            if (!plans.TryGetValue(sheet ?? "", out pl)) plans[sheet ?? ""] = pl = CreatureCells.Plan(PartsOf(sheet));
            return pl;
        }

        public List<string> Pool(string side) { return side == "c" ? PoolC : PoolL; }

        public List<GridCell> Cells(ComposeDesign d) { return CreatureCells.Cells(Plan(d.sheet), d.segs); }

        /// <summary>The part now in a cell (its swap, or the part it was drawn with).</summary>
        public string PartIn(ComposeDesign d, string key) { return d.SwapOf(key) ?? Plan(d.sheet).OrigOf(key); }

        /// <summary>
        /// The ring a cell opens (compose-hex.html openPlace): the part in the cell first, then up to 18 others of the same side,
        /// closest in shape first and spread apart; the part the cell was drawn with is kept at the front while the cell is swapped.
        /// Null when the design has no such cell.
        /// </summary>
        public List<string> Ring(ComposeDesign d, string key, int limit = 18)
        {
            GridCell c = null;
            foreach (var x in Cells(d)) if (x.key == key) { c = x; break; }
            if (c == null) return null;
            string sw = d.SwapOf(key);
            var cur = Part(sw ?? c.id); if (cur == null) return null;
            var cand = new List<string>();
            foreach (var id in Pool(c.side)) if (id != cur.id) cand.Add(id);
            var kit = Bloom.Rank(cand, cur.id, cur.Box, id => Part(id).Box, new RankOptions { limit = limit, keep = sw != null ? new[] { c.id } : null });
            var ring = new List<string> { cur.id };
            ring.AddRange(kit);
            if (ring.Count > limit + 1) ring.RemoveRange(limit + 1, ring.Count - limit - 1);
            return ring;
        }

        /// <summary>The web's click on a ring option: put that part in the cell (the cell's own part clears the swap).</summary>
        public void Pick(ComposeDesign d, string key, string partId)
        {
            if (partId == Plan(d.sheet).OrigOf(key)) d.ClearSwap(key); else d.SetSwap(key, partId);
        }

        /// <summary>The creature as the web places it (CreatureCells.compose), without the Unity-only cell tweaks.</summary>
        public List<Placed> PlaceWeb(ComposeDesign d)
        {
            return CreatureCells.Compose(Plan(d.sheet), Part, d.swap, d.off, d.details, d.segs);
        }

        /// <summary>The creature a design places: the web's placements, then each cell's tweak (turned, flipped, resized, cleared) and the symmetry switch.</summary>
        public List<Placed> Place(ComposeDesign d)
        {
            var placed = PlaceWeb(d);
            if (d.ext.Count == 0 && d.symmetry) return placed;
            var o = new List<Placed>(placed.Count);
            foreach (var p in placed)
            {
                var t = d.TweakOf(p.cell);
                if (t != null && t.hide) continue;                     // a cleared cell takes its details with it
                var q = p.Clone();
                if (t != null && p.role == "cell") { q.rot = t.rot; q.flip = t.flip; q.scale = p.scale * t.scale; }
                if (!d.symmetry && q.side == "l") q.free = true;
                o.Add(q);
            }
            return o;
        }

        public double[] Bounds(IList<Placed> placed) { return CreatureCells.Bounds(placed, Part); }
    }
}
