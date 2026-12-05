// Forge.Kit: editing a look or a shape in memory, the way the web's Specimen page does (Specimen.html's Look tab, packages/render/shape-panel.js).
// Nothing here touches the engine or the asset database, so all of it runs (and is tested) outside Unity.
//
//   LookData / ShapeData hold a value for every field, and `present[]` says which of them the web object really had; a field that is
//   not present means "the web default" (or, for veinSeed, "the creature's own seed"). Every setter here writes the value AND marks
//   the field present, so an edited look keeps saying exactly what was set and nothing more.
//
//   A look's `json` is the web object as it was, fields this schema does not name included (grow, trail, paint, tint ...).
//   LookToWebJson() writes the edited look back over that object, so those fields survive an edit.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Forge.Core;

namespace Forge.Kit
{
    /// <summary>One of the Shape tab's sliders (shape-panel.js AMOUNTS, and Detail).</summary>
    public sealed class ShapeAmount
    {
        public string field, label;
        public float min, max, step;
        public bool creatureOnly;   // not shown for a picked part
    }

    public static class ForgeEdit
    {
        // ---- the web's tables -------------------------------------------------------------------------------------------------

        /// <summary>Specimen.html's Material buttons. "own": no look at all (the species' own hue, a bare core).</summary>
        public static readonly string[] Materials = { "own", "plain", "skin", "glass", "ember", "shell", "golem", "energy" };
        /// <summary>The materials the Unity shaders draw (the rest are drawn as plain).</summary>
        public static readonly string[] PortedMaterials = { "own", "plain", "skin", "glass", "ember", "shell" };
        public static readonly string[] Patterns = { "none", "veins", "spots", "bands", "koi", "scales" };
        public static readonly string[] ColourRoles = { "Body", "Shade", "Glow", "Line", "Accent" };
        /// <summary>The look a species with none starts from when a control is first moved (Specimen.html change()).</summary>
        public static readonly string[] StarterColours = { "#3a9c94", "#10201f", "#8ff0e0", "#c8f4ee", "#e86a4a" };

        /// <summary>shape-panel.js METHODS: the value stored, and the names shown (the web's, and this window's).</summary>
        public static readonly string[] Methods = { "belly", "blade", "plate" };
        public static readonly string[] MethodNames = { "Round", "Ridge", "Flat" };
        /// <summary>shape-panel.js MAKE: what a part is made as. "": automatic.</summary>
        public static readonly string[] MakeAs = { "", "solid", "tube", "lines" };
        public static readonly string[] MakeNames = { "Auto", "Solid", "Tube", "Lines" };
        public static readonly string[] StageNames = { "Outline", "Fill", "Inflate", "Creases", "Lines" };
        public static readonly string[] StageNotes =
        {
            "The drawing: a closed outline is the rim of the solid",
            "The outline filled with triangles, still flat",
            "The fill pushed out from the rim, with no inner detail yet",
            "Inner shapes raised or sunk, inner lines pressed in",
            "The drawing laid back on the surface, in its look",
        };

        public static readonly ShapeAmount[] Amounts =
        {
            new ShapeAmount { field = "thick", label = "Thickness", min = 0.1f, max = 2f, step = 0.05f },
            new ShapeAmount { field = "inner", label = "Inner shapes", min = -1f, max = 1f, step = 0.05f },
            new ShapeAmount { field = "crease", label = "Crease depth", min = 0f, max = 1f, step = 0.05f },
            new ShapeAmount { field = "edge", label = "Rim", min = 0f, max = 0.4f, step = 0.01f },
            new ShapeAmount { field = "wingThick", label = "Wings", min = 0.05f, max = 1f, step = 0.05f, creatureOnly = true },
            new ShapeAmount { field = "cap", label = "Depth limit", min = 0.02f, max = 0.2f, step = 0.01f, creatureOnly = true },
        };
        public static readonly ShapeAmount Detail = new ShapeAmount { field = "res", label = "Detail", min = 0.3f, max = 1.6f, step = 0.05f };

        public static ShapeAmount Amount(string field)
        {
            if (field == "res") return Detail;
            foreach (var a in Amounts) if (a.field == field) return a;
            return null;
        }

        /// <summary>The tank's shape defaults (shape-panel.js DEF, the numbers computeCore uses), wings solid.</summary>
        public static ShapeData ShapeDefaults()
        {
            return new ShapeData
            {
                key = "", name = "", by = "", mode = "belly", thick = 0.7f, inner = 0.2f, crease = 0.3f, edge = 0.05f, wingThick = 0.3f, cap = 0.07f, res = 1f,
                wings = true, present = new string[0], parts = new List<ShapePartData>(),
            };
        }

        /// <summary>The look defaults (ecology-render.js makeLook): vein 0.6, veinSize 1, fresnel 0.5, opacity 1, emissive 0.</summary>
        public static LookData LookDefaults()
        {
            return new LookData
            {
                key = "", name = "", order = "", family = "", material = "plain", pattern = "none", colors = new string[0],
                vein = 0.6f, veinSize = 1f, veinSeed = 0f, fresnel = 0.5f, opacity = 1f, emissive = 0f, by = "", present = new string[0], json = "",
            };
        }

        // ---- present[] --------------------------------------------------------------------------------------------------------

        public static bool Has(string[] present, string field)
        {
            if (present == null) return false;
            for (int i = 0; i < present.Length; i++) if (present[i] == field) return true;
            return false;
        }

        public static string[] With(string[] present, string field)
        {
            if (Has(present, field)) return present;
            int n = present != null ? present.Length : 0;
            var r = new string[n + 1];
            for (int i = 0; i < n; i++) r[i] = present[i];
            r[n] = field;
            return r;
        }

        public static string[] Without(string[] present, string field)
        {
            if (!Has(present, field)) return present ?? new string[0];
            var r = new List<string>();
            foreach (var p in present) if (p != field) r.Add(p);
            return r.ToArray();
        }

        static string[] Copy(string[] a) { return a != null ? (string[])a.Clone() : null; }

        // ---- looks ------------------------------------------------------------------------------------------------------------

        public static LookData Clone(LookData l)
        {
            if (l == null) return null;
            return new LookData
            {
                key = l.key, name = l.name, order = l.order, family = l.family, material = l.material, pattern = l.pattern, colors = Copy(l.colors),
                vein = l.vein, veinSize = l.veinSize, veinSeed = l.veinSeed, fresnel = l.fresnel, opacity = l.opacity, emissive = l.emissive,
                by = l.by, present = Copy(l.present), json = l.json,
            };
        }

        /// <summary>A first look for a species that has none (Specimen.html change(): plain, veins, the starter colours).</summary>
        public static LookData StarterLook(string key, string name, string order, string family)
        {
            var l = LookDefaults();
            l.key = key ?? ""; l.name = name ?? ""; l.order = order ?? ""; l.family = family ?? "";
            l.material = "plain"; l.pattern = "veins"; l.colors = (string[])StarterColours.Clone();
            l.present = new[] { "name", "order", "family", "material", "pattern", "colors" };
            return l;
        }

        /// <summary>The value a control shows: the look's own when present, else the web default (Specimen.html lookSync).</summary>
        public static float LookValue(LookData l, string field)
        {
            if (l == null) return 0f;
            switch (field)
            {
                case "vein": return (l.pattern ?? "none") == "none" ? 0f : (Has(l.present, "vein") ? l.vein : 0.6f);
                case "veinSize": return Has(l.present, "veinSize") && l.veinSize > 0f ? l.veinSize : 1f;
                case "veinSeed": return Has(l.present, "veinSeed") ? l.veinSeed : 0f;
                case "fresnel": return Has(l.present, "fresnel") ? l.fresnel : 0.5f;
                case "opacity": return Has(l.present, "opacity") ? l.opacity : 1f;
                case "emissive": return Has(l.present, "emissive") ? l.emissive : 0f;
            }
            return 0f;
        }

        /// <summary>
        /// Set one amount, as the web's handlers do: moving Veins off zero puts veins on a look with no pattern; Vein size, Opacity and
        /// Emissive need a material, so on Own they start from Plain; Vein size puts veins on too.
        /// </summary>
        public static void SetLookValue(LookData l, string field, float v)
        {
            if (l == null) return;
            switch (field)
            {
                case "vein": l.vein = v; if (v > 0f && (l.pattern ?? "none") == "none") SetPattern(l, "veins"); break;
                case "veinSize": l.veinSize = v; NeedsVeins(l); break;
                case "veinSeed": l.veinSeed = v; NeedsVeins(l); break;
                case "fresnel": l.fresnel = v; break;
                case "opacity": l.opacity = v; NeedsMaterial(l); break;
                case "emissive": l.emissive = v; NeedsMaterial(l); break;
                default: return;
            }
            l.present = With(l.present, field);
        }

        static void NeedsMaterial(LookData l) { if ((l.material ?? "own") == "own") SetMaterial(l, "plain"); }
        static void NeedsVeins(LookData l) { if ((l.pattern ?? "none") == "none") SetPattern(l, "veins"); NeedsMaterial(l); }

        public static void SetMaterial(LookData l, string material) { if (l == null) return; l.material = material; l.present = With(l.present, "material"); }
        public static void SetPattern(LookData l, string pattern) { if (l == null) return; l.pattern = pattern; l.present = With(l.present, "pattern"); }

        public static void SetColour(LookData l, int i, string hex)
        {
            if (l == null || i < 0 || i > 4) return;
            if (l.colors == null || l.colors.Length < 5)
            {
                var c = (string[])StarterColours.Clone();
                if (l.colors != null) for (int k = 0; k < l.colors.Length && k < 5; k++) c[k] = l.colors[k];
                l.colors = c;
            }
            l.colors[i] = NormalHex(hex);
            l.present = With(l.present, "colors");
        }

        public static void SetColours(LookData l, string[] five)
        {
            if (l == null || five == null || five.Length < 5) return;
            l.colors = new[] { five[0], five[1], five[2], five[3], five[4] };
            l.present = With(l.present, "colors");
        }

        /// <summary>Shuffle veins: a new seed, 1..10000 (the web: Math.round(Math.random() * 9999) + 1), from a 0..1 roll.</summary>
        public static void ShuffleVeins(LookData l, double roll)
        {
            SetLookValue(l, "veinSeed", (float)(Math.Round(Math.Max(0, Math.Min(1, roll)) * 9999) + 1));
        }

        /// <summary>The material after this one (Own, Plain, Skin, Glass, Ember, Shell, and round again). portedOnly leaves out Golem and Energy.</summary>
        public static string NextOf(string[] list, string now, int by = 1)
        {
            int at = Array.IndexOf(list, now ?? "");
            if (at < 0) at = by > 0 ? -1 : 0;
            return list[((at + by) % list.Length + list.Length) % list.Length];
        }

        public static string NormalHex(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return "#000000";
            string h = hex[0] == '#' ? hex.Substring(1) : hex;
            if (h.Length > 6) h = h.Substring(0, 6);   // "RRGGBBAA" from a colour picker
            return "#" + h.ToLowerInvariant();
        }

        public static bool SameLook(LookData a, LookData b)
        {
            if (a == null || b == null) return a == b;
            return LookToWebJson(a, false) == LookToWebJson(b, false) && a.key == b.key;
        }

        /// <summary>
        /// The look as the web's creature-looks.json holds it: the object it came from (`json`, with every field this schema does not
        /// name) with the named fields written over it. Only present fields are written; `by` when asked for.
        /// </summary>
        public static string LookToWebJson(LookData l, bool withBy = true)
        {
            if (l == null) return "null";
            JsonNode o = null; string err;
            if (!string.IsNullOrEmpty(l.json)) { JsonNode n; if (ForgeJson.TryParse(l.json, out n, out err) && n.Kind == JsonKind.Object) o = n; }
            var r = new Obj();
            r.Put("name", Str(l.name)); r.Put("order", Str(l.order)); r.Put("family", Str(l.family));
            r.Put("material", Str(string.IsNullOrEmpty(l.material) ? "plain" : l.material));
            r.Put("pattern", Str(string.IsNullOrEmpty(l.pattern) ? "none" : l.pattern));
            var cols = new StringBuilder("[");
            if (l.colors != null) for (int i = 0; i < l.colors.Length; i++) { if (i > 0) cols.Append(','); cols.Append(Str(l.colors[i])); }
            r.Put("colors", cols.Append(']').ToString());
            foreach (var f in LookNumbers) if (Has(l.present, f)) r.Put(f, Num(Number(l, f)));
            if (o != null)
                foreach (var k in o.Keys)
                    if (!r.Has(k) && Array.IndexOf(LookNumbers, k) < 0 && k != "by") r.Put(k, o[k].ToString());
            if (withBy && !string.IsNullOrEmpty(l.by)) r.Put("by", Str(l.by));
            return r.ToString();
        }

        public static JsonNode LookToWebNode(LookData l, bool withBy = true) { return ForgeJson.Parse(LookToWebJson(l, withBy)); }

        static readonly string[] LookNumbers = { "vein", "veinSize", "veinSeed", "fresnel", "opacity", "emissive" };

        static float Number(LookData l, string f)
        {
            switch (f)
            {
                case "vein": return l.vein; case "veinSize": return l.veinSize; case "veinSeed": return l.veinSeed;
                case "fresnel": return l.fresnel; case "opacity": return l.opacity; default: return l.emissive;
            }
        }

        /// <summary>A look from the web's object (one value of creature-looks.json), as the exporter writes it: present[] lists the fields it had.</summary>
        public static LookData LookFromWebNode(string key, JsonNode o)
        {
            var l = LookDefaults();
            l.key = key ?? "";
            if (o == null || o.Kind != JsonKind.Object) return l;
            var present = new List<string>();
            foreach (var k in o.Keys)
            {
                var v = o[k];
                switch (k)
                {
                    case "name": l.name = v.AsString; break;
                    case "order": l.order = v.AsString; break;
                    case "family": l.family = v.AsString; break;
                    case "material": l.material = v.AsString; break;
                    case "pattern": l.pattern = v.AsString; break;
                    case "colors": l.colors = v.ToStringArray(); break;
                    case "vein": l.vein = v.AsFloat; break;
                    case "veinSize": l.veinSize = v.AsFloat; break;
                    case "veinSeed": l.veinSeed = v.AsFloat; break;
                    case "fresnel": l.fresnel = v.AsFloat; break;
                    case "opacity": l.opacity = v.AsFloat; break;
                    case "emissive": l.emissive = v.AsFloat; break;
                    case "by": l.by = v.AsString; break;
                    default: continue;   // kept in json only
                }
                present.Add(k);
            }
            l.present = present.ToArray();
            l.json = o.ToString();
            return l;
        }

        /// <summary>Make a look ready to be stored: by, and `json` brought up to date with the edited fields.</summary>
        public static LookData Stamped(LookData l, string by)
        {
            var c = Clone(l);
            c.by = by ?? "";
            if (!string.IsNullOrEmpty(c.by)) c.present = With(c.present, "by");
            c.json = LookToWebJson(c, true);
            return c;
        }

        // ---- shapes -----------------------------------------------------------------------------------------------------------

        public static ShapePartData Clone(ShapePartData p)
        {
            if (p == null) return null;
            return new ShapePartData { name = p.name, @as = p.@as, mode = p.mode, thick = p.thick, inner = p.inner, crease = p.crease, edge = p.edge, res = p.res, present = Copy(p.present) };
        }

        public static ShapeData Clone(ShapeData s)
        {
            if (s == null) return null;
            var c = new ShapeData
            {
                key = s.key, name = s.name, by = s.by, mode = s.mode, thick = s.thick, inner = s.inner, crease = s.crease, edge = s.edge,
                wingThick = s.wingThick, cap = s.cap, res = s.res, wings = s.wings, present = Copy(s.present), parts = new List<ShapePartData>(),
            };
            if (s.parts != null) foreach (var p in s.parts) if (p != null) c.parts.Add(Clone(p));
            return c;
        }

        /// <summary>A species' first shape: the defaults under its key, nothing present (so the build is the same as with no shape).</summary>
        public static ShapeData NewShape(ShapeData defaults, string key, string name)
        {
            var s = Clone(defaults) ?? ShapeDefaults();
            var d = ShapeDefaults();
            // a defaults record with holes (an older export) is filled from the web's numbers
            if (string.IsNullOrEmpty(s.mode)) s.mode = d.mode;
            if (!(s.thick > 0f)) s.thick = d.thick;
            if (!(s.wingThick > 0f)) s.wingThick = d.wingThick;
            if (!(s.cap > 0f)) s.cap = d.cap;
            if (!(s.res > 0f)) s.res = d.res;
            s.key = key ?? ""; s.name = name ?? ""; s.by = "";
            s.present = new string[0]; s.parts = new List<ShapePartData>();
            return s;
        }

        public static ShapePartData Part(ShapeData s, string partName)
        {
            if (s == null || s.parts == null || string.IsNullOrEmpty(partName)) return null;
            foreach (var p in s.parts) if (p != null && p.name == partName) return p;
            return null;
        }

        static float Field(ShapeData s, string f)
        {
            switch (f)
            {
                case "thick": return s.thick; case "inner": return s.inner; case "crease": return s.crease; case "edge": return s.edge;
                case "wingThick": return s.wingThick; case "cap": return s.cap; case "res": return s.res;
            }
            return 0f;
        }

        static void Field(ShapeData s, string f, float v)
        {
            switch (f)
            {
                case "thick": s.thick = v; break; case "inner": s.inner = v; break; case "crease": s.crease = v; break; case "edge": s.edge = v; break;
                case "wingThick": s.wingThick = v; break; case "cap": s.cap = v; break; case "res": s.res = v; break;
            }
        }

        static float Field(ShapePartData p, string f)
        {
            switch (f) { case "thick": return p.thick; case "inner": return p.inner; case "crease": return p.crease; case "edge": return p.edge; case "res": return p.res; }
            return 0f;
        }

        static bool Field(ShapePartData p, string f, float v)
        {
            switch (f)
            {
                case "thick": p.thick = v; return true; case "inner": p.inner = v; return true; case "crease": p.crease = v; return true;
                case "edge": p.edge = v; return true; case "res": p.res = v; return true;
            }
            return false;
        }

        /// <summary>The value a control shows (shape-panel.js valueOf): the picked part's own, else the creature's, else the default.</summary>
        public static float ShapeValue(ShapeData s, string partName, string field)
        {
            var d = ShapeDefaults();
            if (s == null) return Field(d, field);
            var p = Part(s, partName);
            if (p != null && Has(p.present, field)) return Field(p, field);
            float v = Field(s, field);
            // the species record always holds a number; one that was never set and reads 0 where 0 means nothing (thick, cap, res, wingThick) is the default
            if (!Has(s.present, field) && (field == "thick" || field == "cap" || field == "res" || field == "wingThick") && !(v > 0f)) return Field(d, field);
            return v;
        }

        /// <summary>The method a control shows: the part's own ("" when it follows the creature), or the creature's.</summary>
        public static string ShapeMethod(ShapeData s, string partName)
        {
            if (!string.IsNullOrEmpty(partName)) { var p = Part(s, partName); return p != null && !string.IsNullOrEmpty(p.mode) ? p.mode : ""; }
            return s != null && !string.IsNullOrEmpty(s.mode) ? s.mode : "belly";
        }

        static ShapePartData PartForEdit(ShapeData s, string partName)
        {
            var p = Part(s, partName);
            if (p == null)
            {
                p = new ShapePartData { name = partName, @as = "", mode = "", present = new string[0] };
                if (s.parts == null) s.parts = new List<ShapePartData>();
                s.parts.Add(p);
            }
            return p;
        }

        // a part with nothing of its own left is dropped (shape-panel.js change())
        static void Prune(ShapeData s, ShapePartData p)
        {
            if (p == null || s.parts == null) return;
            if (string.IsNullOrEmpty(p.@as) && string.IsNullOrEmpty(p.mode) && (p.present == null || p.present.Length == 0)) s.parts.Remove(p);
        }

        /// <summary>Set an amount on the creature (partName null or empty) or on one part. Creature-only amounts go to the creature.</summary>
        public static void SetShapeValue(ShapeData s, string partName, string field, float v)
        {
            if (s == null) return;
            if (!string.IsNullOrEmpty(partName) && field != "wingThick" && field != "cap")
            {
                var p = PartForEdit(s, partName);
                if (Field(p, field, v)) p.present = With(p.present, field);
                Prune(s, p);
                return;
            }
            Field(s, field, v);
            s.present = With(s.present, field);
        }

        /// <summary>Set the method. On a part, the method it already has gives the part back to the creature's (as on the web).</summary>
        public static void SetShapeMethod(ShapeData s, string partName, string method)
        {
            if (s == null) return;
            if (!string.IsNullOrEmpty(partName))
            {
                var p = PartForEdit(s, partName);
                p.mode = p.mode == method ? "" : method;
                Prune(s, p);
                return;
            }
            s.mode = method;
            s.present = With(s.present, "mode");
        }

        /// <summary>What a part is made as: "" (automatic), solid, tube or lines.</summary>
        public static void SetMakeAs(ShapeData s, string partName, string make)
        {
            if (s == null || string.IsNullOrEmpty(partName)) return;
            var p = PartForEdit(s, partName);
            p.@as = make ?? "";
            Prune(s, p);
        }

        /// <summary>Wings and fins: solid (the default: the field is dropped) or left as lines.</summary>
        public static void SetWings(ShapeData s, bool solid)
        {
            if (s == null) return;
            s.wings = solid;
            s.present = solid ? Without(s.present, "wings") : With(s.present, "wings");
        }

        public static bool WingsSolid(ShapeData s) { return s == null || !Has(s.present, "wings") || s.wings; }

        /// <summary>Reset part: the part follows the creature again.</summary>
        public static void ResetPart(ShapeData s, string partName)
        {
            var p = Part(s, partName);
            if (p != null) s.parts.Remove(p);
        }

        public static bool PartHasOwn(ShapeData s, string partName) { return Part(s, partName) != null; }

        /// <summary>True when the shape says nothing: building with it is building with the defaults.</summary>
        public static bool IsEmpty(ShapeData s)
        {
            return s == null || ((s.present == null || s.present.Length == 0) && (s.parts == null || s.parts.Count == 0));
        }

        /// <summary>
        /// The shape the creature is built from while a stage before Creases is shown (shape-panel.js apply()): no inner shapes and no
        /// creases, on the creature and on every part. Stage 4 and 5: the shape as it is.
        /// </summary>
        public static ShapeData ForStage(ShapeData s, int stage)
        {
            if (stage > 3) return s;
            var c = Clone(s) ?? ShapeDefaults();
            c.inner = 0f; c.crease = 0f;
            c.present = With(With(c.present, "inner"), "crease");
            foreach (var p in c.parts) { p.present = Without(Without(p.present, "inner"), "crease"); p.inner = 0f; p.crease = 0f; }
            return c;
        }

        public static bool SameShape(ShapeData a, ShapeData b)
        {
            if (a == null || b == null) return a == b;
            return ShapeToWebJson(a, false) == ShapeToWebJson(b, false) && a.key == b.key;
        }

        /// <summary>The shape as creature-shapes.json holds it: only what is present, parts as an object by part name.</summary>
        public static string ShapeToWebJson(ShapeData s, bool withBy = true)
        {
            if (s == null) return "null";
            var r = new Obj();
            if (!string.IsNullOrEmpty(s.name)) r.Put("name", Str(s.name));
            if (Has(s.present, "mode") && !string.IsNullOrEmpty(s.mode)) r.Put("mode", Str(s.mode));
            foreach (var f in new[] { "thick", "inner", "crease", "edge", "wingThick", "cap", "res" })
                if (Has(s.present, f)) r.Put(f, Num(Field(s, f)));
            if (Has(s.present, "wings")) r.Put("wings", s.wings ? "true" : "false");
            if (s.parts != null && s.parts.Count > 0)
            {
                var parts = new Obj();
                foreach (var p in s.parts)
                {
                    if (p == null || string.IsNullOrEmpty(p.name)) continue;
                    var o = new Obj();
                    if (!string.IsNullOrEmpty(p.@as)) o.Put("as", Str(p.@as));
                    if (!string.IsNullOrEmpty(p.mode)) o.Put("mode", Str(p.mode));
                    foreach (var f in new[] { "thick", "inner", "crease", "edge", "res" })
                        if (Has(p.present, f)) o.Put(f, Num(Field(p, f)));
                    if (o.Count > 0) parts.Put(p.name, o.ToString());
                }
                if (parts.Count > 0) r.Put("parts", parts.ToString());
            }
            if (withBy && !string.IsNullOrEmpty(s.by)) r.Put("by", Str(s.by));
            return r.ToString();
        }

        public static JsonNode ShapeToWebNode(ShapeData s, bool withBy = true) { return ForgeJson.Parse(ShapeToWebJson(s, withBy)); }

        /// <summary>A shape from the web's object (one value of creature-shapes.json), over the defaults.</summary>
        public static ShapeData ShapeFromWebNode(string key, JsonNode o, ShapeData defaults = null)
        {
            var s = NewShape(defaults, key, "");
            if (o == null || o.Kind != JsonKind.Object) return s;
            var present = new List<string>();
            foreach (var k in o.Keys)
            {
                var v = o[k];
                switch (k)
                {
                    case "name": s.name = v.AsString; continue;
                    case "by": s.by = v.AsString; continue;
                    case "mode": s.mode = v.AsString; break;
                    case "wings": s.wings = v.AsBool; break;
                    case "thick": case "inner": case "crease": case "edge": case "wingThick": case "cap": case "res": Field(s, k, v.AsFloat); break;
                    case "parts":
                        foreach (var pn in v.Keys)
                        {
                            var po = v[pn];
                            var p = new ShapePartData { name = pn, @as = po.GetString("as", ""), mode = po.GetString("mode", "") };
                            var pp = new List<string>();
                            foreach (var f in new[] { "thick", "inner", "crease", "edge", "res" })
                                if (po.Has(f)) { Field(p, f, po[f].AsFloat); pp.Add(f); }
                            p.present = pp.ToArray();
                            s.parts.Add(p);
                        }
                        continue;
                    default: continue;
                }
                present.Add(k);
            }
            s.present = present.ToArray();
            return s;
        }

        // ---- small things -----------------------------------------------------------------------------------------------------

        /// <summary>A slider's value on its step, clamped to its range (floats drift: 0.7 + 0.05 is not 0.75).</summary>
        public static float Snap(ShapeAmount a, float v)
        {
            if (a == null) return v;
            double s = Math.Round(v / a.step) * a.step;
            return (float)Math.Round(Math.Max(a.min, Math.Min(a.max, s)), 4);
        }

        public static float Snap(float v, float min, float max, float step)
        {
            double s = Math.Round(v / step) * step;
            return (float)Math.Round(Math.Max(min, Math.Min(max, s)), 4);
        }

        // ---- writing JSON: an object as its keys in order, each with its value's text ----
        sealed class Obj
        {
            readonly List<string> keys = new List<string>(); readonly List<string> vals = new List<string>();
            public int Count { get { return keys.Count; } }
            public bool Has(string k) { return keys.Contains(k); }
            public void Put(string k, string json) { int i = keys.IndexOf(k); if (i < 0) { keys.Add(k); vals.Add(json); } else vals[i] = json; }
            public override string ToString()
            {
                var sb = new StringBuilder("{");
                for (int i = 0; i < keys.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Str(keys[i])).Append(':').Append(vals[i]); }
                return sb.Append('}').ToString();
            }
        }

        // a float as the number a person typed (0.7, not 0.699999988079071)
        static string Num(float v) { return v.ToString("R", CultureInfo.InvariantCulture); }

        static string Str(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '"') sb.Append("\\\""); else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n"); else if (c == '\r') sb.Append("\\r"); else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
