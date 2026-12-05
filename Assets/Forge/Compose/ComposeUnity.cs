// Forge.Compose: the bridge between the pure Compose logic (Compose/Logic, no UnityEngine) and the project's data: the kit from a
// ForgeDatabase, each part's drawing, and a composed design as a SpeciesData the Specimen meshes and swimmer already understand.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Forge.Kit;
using UnityEngine;

namespace Forge.Compose
{
    public static class ComposeUnity
    {
        static ForgeDatabase kitFor; static int kitParts; static ComposeKit kit;
        static readonly Dictionary<string, IList<ArtStroke>> art = new Dictionary<string, IList<ArtStroke>>(StringComparer.Ordinal);

        /// <summary>
        /// A float read from the exported JSON, as the decimal the web has (w 194.2 is stored as the float 194.199997...; the web
        /// compares the double 194.2). The kit's numbers have one decimal, so the shortest text that gives the float back is the web's.
        /// </summary>
        public static double FromFloat(float f) { return double.Parse(f.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture); }

        /// <summary>The kit as Compose holds it, made once per database.</summary>
        public static ComposeKit Kit(ForgeDatabase db)
        {
            if (db == null) return null;
            if (kit != null && kitFor == db && kitParts == db.parts.Count) return kit;
            var parts = new List<ComposePart>();
            foreach (var p in db.parts)
            {
                if (p == null || p.data == null || string.IsNullOrEmpty(p.data.id)) continue;
                var d = p.data;
                parts.Add(new ComposePart { id = d.id, sheet = d.sheet, side = d.side, feature = d.feature ?? "", hidden = d.hidden ?? "",
                    w = FromFloat(d.w), h = FromFloat(d.h), ox = FromFloat(d.ox), oy = FromFloat(d.oy), tw = FromFloat(d.tw), bw = FromFloat(d.bw) });
            }
            var sheets = new List<SheetInfo>();
            if (db.catalog != null && db.catalog.sheets != null)
                foreach (var s in db.catalog.sheets) if (s != null && !string.IsNullOrEmpty(s.key)) sheets.Add(new SheetInfo { id = s.key, name = s.name ?? "", family = s.family ?? "", hero = s.hero ?? "", order = s.order });
            kit = new ComposeKit(parts, sheets); kitFor = db; kitParts = db.parts.Count; art.Clear();
            return kit;
        }

        /// <summary>Forget the cached kit (after Forge/Import Data).</summary>
        public static void Invalidate() { kit = null; kitFor = null; art.Clear(); }

        /// <summary>A part's drawing as strokes in its own frame (a repeat shows the drawing it repeats when it has none of its own).</summary>
        public static IList<ArtStroke> Art(ForgeDatabase db, string id)
        {
            IList<ArtStroke> a;
            if (kitFor == db && art.TryGetValue(id, out a)) return a;
            var l = new List<ArtStroke>();
            var p = db.Part(id);
            if (p != null && p.data != null && (p.data.strokes == null || p.data.strokes.Count == 0)) p = db.DrawingOf(p);
            if (p != null && p.data != null && p.data.strokes != null)
                foreach (var s in p.data.strokes)
                {
                    if (s == null || s.pts == null || s.pts.Length < 4 || !Visible(s)) continue;
                    var pts = new double[s.pts.Length - (s.pts.Length & 1)];
                    for (int i = 0; i < pts.Length; i++) pts[i] = s.pts[i];
                    l.Add(new ArtStroke { closed = s.closed, pts = pts });
                }
            if (kitFor == db) art[id] = l;
            return l;
        }

        /// <summary>
        /// Whether a stroke shows on the web's dark tile. Some drawings carry helpers in black or in the tile's own colour (a clip
        /// frame round a koi segment, cut-out lines): the web draws them and they cannot be seen; drawn as glowing line art they
        /// would be. A stroke is read by its line colour, or by its fill when it has no line.
        /// </summary>
        public static bool Visible(KitStroke s)
        {
            string c = !string.IsNullOrEmpty(s.stroke) ? s.stroke : s.fill;
            if (string.IsNullOrEmpty(c) || c.Length != 7 || c[0] != '#') return true;
            int r, g, b;
            if (!int.TryParse(c.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r) ||
                !int.TryParse(c.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g) ||
                !int.TryParse(c.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b)) return true;
            return Math.Max(r, Math.Max(g, b)) >= 64;
        }

        /// <summary>The tank species drawn from a sheet (its swim, hue, behaviour and size are lent to a design made on that sheet), or null.</summary>
        public static SpeciesDef BaseSpecies(ForgeDatabase db, string sheet)
        {
            if (db == null || string.IsNullOrEmpty(sheet)) return null;
            foreach (var s in db.species) if (s != null && s.data != null && s.data.sheet == sheet) return s;
            return null;
        }

        public static string Slug(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in (s ?? "").ToLowerInvariant()) sb.Append((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') ? c : '-');
            string o = sb.ToString(); while (o.Contains("--")) o = o.Replace("--", "-");
            return o.Trim('-');
        }

        /// <summary>The design's line art on the web's 400-wide plan (mirrors included), and its box.</summary>
        public static List<ArtStroke> PlanLines(ForgeDatabase db, ComposeDesign d, out double[] bounds)
        {
            var k = Kit(db); var placed = k.Place(d);
            bounds = k.Bounds(placed);
            return ComposeRig.PlanLines(placed, k.Part, id => Art(db, id));
        }

        /// <summary>The design as a plain line drawing (for the web record's svg, so the web's Species page has a picture of it).</summary>
        public static string Svg(ForgeDatabase db, ComposeDesign d)
        {
            double[] b; var lines = PlanLines(db, d, out b);
            if (lines.Count == 0) return null;
            var ci = CultureInfo.InvariantCulture; double pad = 12;
            var sb = new StringBuilder();
            sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"").Append((b[0] - pad).ToString("0.#", ci)).Append(' ').Append((b[1] - pad).ToString("0.#", ci)).Append(' ')
              .Append((b[2] - b[0] + 2 * pad).ToString("0.#", ci)).Append(' ').Append((b[3] - b[1] + 2 * pad).ToString("0.#", ci)).Append("\"><g fill=\"none\" stroke=\"#5fd38d\" stroke-width=\"1\" stroke-linejoin=\"round\">");
            foreach (var s in lines)
            {
                sb.Append("<path d=\"M");
                for (int i = 0; i + 1 < s.pts.Length; i += 2) { if (i > 0) sb.Append('L'); sb.Append(s.pts[i].ToString("0.#", ci)).Append(' ').Append(s.pts[i + 1].ToString("0.#", ci)); }
                sb.Append(s.closed ? "Z\"/>" : "\"/>");
            }
            sb.Append("</g></svg>");
            return sb.ToString();
        }

        /// <summary>The web record of a design (Compose's "Save to world" shape), ready to paste or to put in a world file.</summary>
        public static string RecordJson(ForgeDatabase db, ComposeDesign d, bool withSvg = true)
        {
            return d.ToRecordJson(Kit(db).Place(d), withSvg ? Svg(db, d) : null);
        }

        static SwimData DefaultSwim() { return new SwimData { len = 1f, waves = 0.9f, amp = 1f, ampPow = 1.6f, bend = 1f, fin = 0.21f, lag = 0f, sep = 1f, speed = 1f }; }   // rig.mjs buildSpecies

        /// <summary>
        /// A design as a species the Specimen meshes and swimmer can draw (see Logic/ComposeRig.cs for how parts get their roles).
        /// A design made on a sheet that a tank species was drawn from borrows that species' swim, wings, hue, behaviour and length
        /// (longer or shorter by the body rows added or dropped); any other gets the web pipeline's default swim and a koi's length.
        /// </summary>
        public static SpeciesData BuildSpecies(ForgeDatabase db, ComposeDesign d, out string note)
        {
            var k = Kit(db);
            if (k == null || !k.HasSheet(d.sheet)) { note = "No sheet '" + d.sheet + "' in the kit."; return null; }
            var placed = k.Place(d);
            var bas = BaseSpecies(db, d.sheet);
            double len = 7364.3, top = 150;   // a koi's
            if (bas != null && bas.data.bounds != null && bas.data.bounds.Length >= 4) { len = bas.data.bounds[3] - bas.data.bounds[1]; top = bas.data.bounds[1]; }
            // the length follows the body: a design with rows added is that much longer than its sheet as drawn
            var asDrawn = new ComposeDesign { sheet = d.sheet };
            double[] b0 = k.Bounds(k.Place(asDrawn)), b1 = k.Bounds(placed);
            if (b0[3] > b0[1] && b1[3] > b1[1]) len *= (b1[3] - b1[1]) / (b0[3] - b0[1]);
            string name = string.IsNullOrEmpty(d.name) ? k.SheetName(d.sheet) + " remix" : d.name;
            var sp = BuildSpecies(db, "composed-" + Slug(name), name, placed, bas, len, top, out note);
            if (sp != null) sp.sheet = d.sheet;
            return sp;
        }

        /// <summary>Any placements (a Compose design's, a Bestiary layout's, a kit creature's) as a species.</summary>
        public static SpeciesData BuildSpecies(ForgeDatabase db, string key, string name, IList<Placed> placed, SpeciesDef bas, double length, double top, out string note)
        {
            var k = Kit(db);
            var plan = ComposeRig.Build(key, placed, k.Part, id => Art(db, id), length, top, true);
            if (plan.parts.Count == 0) { note = "Nothing to draw: none of the placed parts has a drawing."; return null; }
            var sp = new SpeciesData { version = ForgeDataVersion.Current, kind = "species", source = "Forge.Compose", key = key, name = name };
            var b = bas != null ? bas.data : null;
            sp.swim = b != null && b.swim != null ? b.swim : DefaultSwim();
            sp.weight = b != null ? b.weight : 1f; sp.wing = b != null ? b.wing : 0f; sp.hue = b != null ? b.hue : null; sp.beh = b != null ? b.beh : null; sp.tier = b != null ? b.tier : 0;
            sp.order = b != null ? b.order : ""; sp.family = b != null ? b.family : "";
            sp.keyT = new float[0];
            sp.bounds = new[] { (float)plan.bounds[0], (float)plan.bounds[1], (float)plan.bounds[2], (float)plan.bounds[3] };
            sp.spineY0 = sp.bounds[1]; sp.spineLength = sp.bounds[3] - sp.bounds[1];
            int fins = 0;
            foreach (var r in plan.parts)
            {
                if (r.role == "fin") fins++;
                sp.parts.Add(new RigPart { index = r.index, id = r.id, role = r.role, side = r.Letter, group = r.group, sideSign = r.side,
                    anchor = new[] { (float)r.anchorX, (float)r.anchorY }, grad = new[] { (float)r.rangeLo, (float)r.rangeHi }, tex1 = new[] { 0f, 0f },
                    beatAmp = (float)r.beatAmp, phase = (float)r.phase, parent = (float)r.parent, spineY = (float)r.spineY, pose = new[] { 0f, 0f, 0f, 0f } });
            }
            foreach (var s in plan.strokes)
            {
                if (s.pts == null || s.pts.Length < 4) continue;
                var pts = new float[s.pts.Length];
                for (int i = 0; i < pts.Length; i++) pts[i] = (float)s.pts[i];
                sp.strokes.Add(new SpeciesStroke { part = s.part, closed = s.closed, pts = pts });
            }
            note = plan.parts.Count + " rig parts (" + fins + " sway)" + (b != null ? ", swims like " + (string.IsNullOrEmpty(b.name) ? b.key : b.name) : ", default swim");
            return sp;
        }

        /// <summary>A kit creature (kit-creatures.json: a recipe of placements, fans and rings) as placements, read as the web tool reads them.</summary>
        public static List<Placed> KitCreaturePlaced(ForgeDatabase db, string key)
        {
            if (db == null || db.kitCreatures == null) return null;
            var k = Kit(db);
            foreach (var c in db.kitCreatures.creatures)
            {
                if (c == null || c.key != key) continue;
                var items = new List<LayoutItem>();
                foreach (var p in c.parts)
                {
                    var it = new LayoutItem { kind = string.IsNullOrEmpty(p.kind) ? "part" : p.kind, part = p.part, x = p.x, y = p.y, scale = Has(p, "scale") ? p.scale : 1, rotate = p.rotate, flipY = p.flipY, free = p.free,
                        cx = p.cx, cy = p.cy, count = p.count, radius = p.radius, from = p.from, to = p.to, spin = p.spin, taper = p.taper };
                    it.ringFromTo = Has(p, "from") || Has(p, "to");
                    if (!Has(p, "x") && !p.free) it.x = 200;
                    items.Add(it);
                }
                return Layouts.ToPlaced(items, k.Part, false);
            }
            return null;
        }

        static bool Has(KitPlacement p, string f) { if (p.present == null) return false; foreach (var s in p.present) if (s == f) return true; return false; }
    }
}
