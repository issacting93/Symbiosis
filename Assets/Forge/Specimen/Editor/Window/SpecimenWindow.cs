// Forge.Specimen (Editor): Forge/Specimen/Open Specimen Window — the web's Specimen page (world/forges/fish-tool/Specimen.html) as an
// Editor window: Creature, Look, Shape and View tabs driving the scene's SpecimenView. Dock it beside the Game view.
//
// The window only shows state and calls SpecimenSession, where every action lives (the Forge/Specimen/... menu items call the same
// methods). Changes show at once on the creature and are written to the assets by Save Look / Save Shape.
// All styling is in SpecimenWindow.uss (beside this file).
using System;
using System.Collections.Generic;
using Forge.Kit;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Forge.Specimen.EditorTools
{
    public sealed class SpecimenWindow : EditorWindow
    {
        static readonly string[] Tabs = { "Creature", "Look", "Shape", "View" };
        static readonly string[] LookFields = { "vein", "veinSize", "opacity", "emissive", "fresnel" };
        static readonly string[] LookLabels = { "Veins", "Vein size", "Opacity", "Emissive", "Fresnel" };
        static readonly float[] LookMin = { 0f, 0.25f, 0.05f, 0f, 0f }, LookMax = { 1f, 3f, 1f, 1f, 1f };

        [SerializeField] int tab;
        [SerializeField] string search = "";

        int _seenRevision = -1; string _seenKey = null, _seenStatus = null; bool _seenBusy;
        bool _built;

        // header and footer
        Label _name, _sub, _say, _status, _busy;
        readonly List<Button> _tabButtons = new List<Button>();
        readonly List<VisualElement> _panels = new List<VisualElement>();
        // creature
        VisualElement _speciesList, _facts; TextField _search;
        // look
        VisualElement _segCore, _segDetail; DropdownField _material, _pattern;
        readonly Slider[] _lookSliders = new Slider[5]; readonly Label[] _lookValues = new Label[5];
        readonly ColorField[] _colours = new ColorField[5];
        Label _seed, _lookState; Button _saveLook;
        // shape
        VisualElement _segMode, _segMethod, _segWire, _segMake, _segWings, _segStage, _segThrough, _extrude, _mesh, _stages, _partList, _makeRow, _wingsRow;
        readonly Dictionary<string, Slider> _shapeSliders = new Dictionary<string, Slider>(); readonly Dictionary<string, Label> _shapeValues = new Dictionary<string, Label>();
        readonly Dictionary<string, VisualElement> _shapeRows = new Dictionary<string, VisualElement>();
        Slider _rise; Label _riseValue, _whole, _shapeState; Button _saveShape, _resetShape;
        // view
        Toggle _orbit, _compare, _lit, _flap; Slider _orbitSpeed, _lineWidth, _glowSlider, _paceSlider; Label _orbitValue, _lineValue, _glowValue, _paceValue, _rig;
        VisualElement _segPace, _segGlow; FloatField _compareTime, _comparePhase;

        [MenuItem("Forge/Specimen/Open Specimen Window", priority = 40)]
        public static void Open()
        {
            SpecimenSession.EnsureView();
            var w = GetWindow<SpecimenWindow>();
            w.titleContent = new GUIContent("Specimen");
            w.minSize = new Vector2(320f, 360f);
            w.Show();
        }

        /// <summary>Show a tab (0 Creature, 1 Look, 2 Shape, 3 View) in the open window, if there is one. For the menu commands.</summary>
        public static void ShowTab(int t)
        {
            if (!HasOpenInstances<SpecimenWindow>()) return;
            var w = GetWindow<SpecimenWindow>(false, null, false);
            if (w != null) w.SetTab(t);
        }

        void OnEnable() { EditorApplication.update -= Poll; EditorApplication.update += Poll; }
        void OnDisable() { EditorApplication.update -= Poll; if (tab == 2) SpecimenSession.SetShapeView(false); }

        // ---- building ---------------------------------------------------------------------------------------------------------

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            root.AddToClassList("sp-root");
            var sheet = FindStyle();
            if (sheet != null) root.styleSheets.Add(sheet);

            var head = Box(root, "sp-head");
            _name = Text(head, "", "sp-name");
            _sub = Text(head, "", "sp-sub");

            var tabs = Box(root, "sp-tabs");
            _tabButtons.Clear(); _panels.Clear();
            for (int i = 0; i < Tabs.Length; i++)
            {
                int t = i;
                var b = new Button(() => SetTab(t)) { text = Tabs[i].ToUpperInvariant() };
                b.AddToClassList("sp-tab");
                tabs.Add(b); _tabButtons.Add(b);
            }

            var scroll = new ScrollView();
            scroll.AddToClassList("sp-body");
            root.Add(scroll);
            _panels.Add(BuildCreature()); _panels.Add(BuildLook()); _panels.Add(BuildShape()); _panels.Add(BuildView());
            foreach (var p in _panels) scroll.Add(p);

            var foot = Box(root, "sp-foot");
            _busy = Text(foot, "", "sp-busy");
            _say = Text(foot, "", "sp-say");
            _status = Text(foot, "", "sp-status");

            _built = true; _speciesSig = null; _partsSig = null;
            SetTab(Mathf.Clamp(tab, 0, Tabs.Length - 1));
            Refresh();
        }

        static StyleSheet FindStyle()
        {
            foreach (var guid in AssetDatabase.FindAssets("SpecimenWindow t:StyleSheet"))
            {
                var s = AssetDatabase.LoadAssetAtPath<StyleSheet>(AssetDatabase.GUIDToAssetPath(guid));
                if (s != null) return s;
            }
            Debug.LogWarning("Specimen window: SpecimenWindow.uss was not found (Assets/Forge/Specimen/Editor/Window): the window works, unstyled.");
            return null;
        }

        void SetTab(int t)
        {
            tab = Mathf.Clamp(t, 0, Tabs.Length - 1);
            if (!_built) return;
            for (int i = 0; i < _panels.Count; i++)
            {
                _panels[i].style.display = i == tab ? DisplayStyle.Flex : DisplayStyle.None;
                _tabButtons[i].EnableInClassList("sp-on", i == tab);
            }
            // the Shape tab shows its own view of the solid (the picked part lit, the mesh, the stages); leaving it puts the creature back
            SpecimenSession.SetShapeView(tab == 2);
            Refresh();
        }

        // ---- small builders ---------------------------------------------------------------------------------------------------

        static VisualElement Box(VisualElement parent, string cls)
        {
            var e = new VisualElement();
            e.AddToClassList(cls);
            if (parent != null) parent.Add(e);
            return e;
        }

        static Label Text(VisualElement parent, string text, string cls)
        {
            var l = new Label(text);
            l.AddToClassList(cls);
            if (parent != null) parent.Add(l);
            return l;
        }

        // a section: a hairline rule with a small label over it
        static VisualElement Section(VisualElement parent, string title)
        {
            var s = Box(parent, "sp-section");
            Text(s, title.ToUpperInvariant(), "sp-section-title");
            return s;
        }

        // a row: a small label on the left, the control(s) on the right
        static VisualElement Row(VisualElement parent, string label)
        {
            var r = Box(parent, "sp-row");
            Text(r, label.ToUpperInvariant(), "sp-label");
            return Box(r, "sp-field");
        }

        static Button Btn(VisualElement parent, string text, Action click, string cls = null)
        {
            var b = new Button(click) { text = text.ToUpperInvariant() };
            b.AddToClassList("sp-btn");
            if (cls != null) b.AddToClassList(cls);
            parent.Add(b);
            return b;
        }

        // a segmented switch: one button an option, the chosen one lit
        static VisualElement Seg(VisualElement parent, string[] names, Action<int> pick)
        {
            var seg = Box(parent, "sp-seg");
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                var b = new Button(() => pick(k)) { text = names[i].ToUpperInvariant() };
                b.AddToClassList("sp-seg-btn");
                seg.Add(b);
            }
            return seg;
        }

        static void SetSeg(VisualElement seg, int on)
        {
            if (seg == null) return;
            int i = 0;
            foreach (var c in seg.Children()) { c.EnableInClassList("sp-on", i == on); i++; }
        }

        // a slider with its value in percent beside it; `released` runs when the handle is let go
        static Slider Dial(VisualElement field, float min, float max, Action<float> changed, out Label value, Action released = null)
        {
            var s = new Slider(min, max);
            s.AddToClassList("sp-slider");
            field.Add(s);
            value = Text(field, "", "sp-value");
            s.RegisterValueChangedCallback(e => changed(e.newValue));
            if (released != null)
            {
                // the handle captures the pointer while it is dragged and gives it up when let go
                s.RegisterCallback<PointerCaptureOutEvent>(e => released());
                s.RegisterCallback<MouseCaptureOutEvent>(e => released());
            }
            return s;
        }

        static string Pct(float v) { return Mathf.RoundToInt(v * 100f) + "%"; }

        // ---- Creature ---------------------------------------------------------------------------------------------------------

        VisualElement BuildCreature()
        {
            var p = Box(null, "sp-panel");
            var nav = Box(p, "sp-bar");
            Btn(nav, "‹ Prev", () => SpecimenSession.StepSpecies(-1));
            Btn(nav, "Next ›", () => SpecimenSession.StepSpecies(1));
            _search = new TextField { value = search ?? "" };
            _search.AddToClassList("sp-search");
            _search.tooltip = "Search by name, key, family or order";
            _search.RegisterValueChangedCallback(e => { search = e.newValue ?? ""; FillSpecies(); });
            nav.Add(_search);

            var facts = Section(p, "This creature");
            _facts = Box(facts, "sp-facts");

            var list = Section(p, "Species");
            _speciesList = Box(list, "sp-list");
            return p;
        }

        string _speciesSig, _partsSig;

        void FillSpecies()
        {
            if (_speciesList == null) return;
            var db = SpecimenSession.Database();
            // the list is made again only when what it shows has changed (not on every dragged slider)
            var sig = new System.Text.StringBuilder(SpecimenSession.Key()).Append('|').Append(search).Append('|').Append(db != null ? db.species.Count : -1);
            if (db != null) foreach (var s in db.species) if (s != null && (SpecimenSession.LookChanged(s.Key) || SpecimenSession.ShapeChanged(s.Key))) sig.Append('|').Append(s.Key);
            if (sig.ToString() == _speciesSig) return;
            _speciesSig = sig.ToString();
            _speciesList.Clear();
            if (db == null) { Text(_speciesList, "No ForgeDatabase. Run Forge/Import Data.", "sp-note"); return; }
            string q = (search ?? "").Trim().ToLowerInvariant();
            string key = SpecimenSession.Key();

            // order, then family, as the taxonomy lists them; a species the taxonomy does not have goes last under its own order and family
            var orderRank = new Dictionary<string, int>(); var familyRank = new Dictionary<string, int>();
            if (db.taxonomy != null && db.taxonomy.orders != null)
                foreach (var o in db.taxonomy.orders)
                {
                    if (o == null) continue;
                    if (!orderRank.ContainsKey(o.name ?? "")) orderRank.Add(o.name ?? "", orderRank.Count);
                    if (o.families != null) foreach (var f in o.families)
                    {
                        if (f == null) continue;
                        // species carry the family's common name ("Winged worms"); the taxonomy has both
                        if (!familyRank.ContainsKey(f.common ?? "")) familyRank.Add(f.common ?? "", familyRank.Count);
                        if (!familyRank.ContainsKey(f.name ?? "")) familyRank.Add(f.name ?? "", familyRank.Count);
                    }
                }
            var rows = new List<SpeciesDef>();
            foreach (var s in db.species)
            {
                if (s == null || s.data == null || string.IsNullOrEmpty(s.Key)) continue;
                var d = s.data;
                if (q.Length > 0 && !((d.name ?? "") + " " + s.Key + " " + (d.family ?? "") + " " + (d.order ?? "") + " " + (d.sci ?? "")).ToLowerInvariant().Contains(q)) continue;
                rows.Add(s);
            }
            Func<SpeciesDef, int> oRank = s => { int r; return orderRank.TryGetValue(s.data.order ?? "", out r) ? r : 9999; };
            Func<SpeciesDef, int> fRank = s => { int r; return familyRank.TryGetValue(s.data.family ?? "", out r) ? r : 9999; };
            rows.Sort((a, b) =>
            {
                int c = oRank(a).CompareTo(oRank(b)); if (c != 0) return c;
                c = string.CompareOrdinal(a.data.order ?? "", b.data.order ?? ""); if (c != 0) return c;
                c = fRank(a).CompareTo(fRank(b)); if (c != 0) return c;
                c = string.CompareOrdinal(a.data.family ?? "", b.data.family ?? ""); if (c != 0) return c;
                return string.Compare(a.data.name ?? a.Key, b.data.name ?? b.Key, StringComparison.OrdinalIgnoreCase);
            });
            string group = null;
            foreach (var s in rows)
            {
                var d = s.data;
                string g = (string.IsNullOrEmpty(d.order) ? "Unsorted" : d.order) + "  ·  " + (string.IsNullOrEmpty(d.family) ? "—" : d.family);
                if (g != group) { group = g; Text(_speciesList, g.ToUpperInvariant(), "sp-group"); }
                string k = s.Key;
                bool changed = SpecimenSession.LookChanged(k) || SpecimenSession.ShapeChanged(k);
                var b = new Button(() => SpecimenSession.ShowSpecies(k)) { text = (string.IsNullOrEmpty(d.name) ? k : d.name) + (changed ? "  ●" : "") };
                b.tooltip = k + (changed ? " (unsaved changes)" : "");
                b.AddToClassList("sp-item");
                b.EnableInClassList("sp-on", k == key);
                _speciesList.Add(b);
            }
            if (rows.Count == 0) Text(_speciesList, "Nothing matches.", "sp-note");
        }

        void RefreshCreature()
        {
            var sp = SpecimenSession.Species(); var v = SpecimenSession.View();
            _facts.Clear();
            if (sp == null) { Text(_facts, v == null ? "No SpecimenView in the open scene." : "No species on screen.", "sp-note"); return; }
            // part counts by role
            var roles = new Dictionary<string, int>(); var order = new List<string>();
            foreach (var p in sp.parts)
            {
                string r = string.IsNullOrEmpty(p.role) ? "part" : p.role;
                if (!roles.ContainsKey(r)) { roles.Add(r, 0); order.Add(r); }
                roles[r]++;
            }
            var by = new System.Text.StringBuilder();
            foreach (var r in order) { if (by.Length > 0) by.Append(", "); by.Append(roles[r]).Append(' ').Append(r); }
            int rigid = 0; foreach (var p in sp.parts) if (SpeciesMeshBuilder.IsRigid(p.group)) rigid++;
            Fact("Name", (string.IsNullOrEmpty(sp.name) ? sp.key : sp.name) + (string.IsNullOrEmpty(sp.sci) ? "" : "   (" + sp.sci + ")"));
            Fact("Key", sp.key);
            Fact("Sheet", string.IsNullOrEmpty(sp.sheet) ? "-" : sp.sheet);
            Fact("Order", string.IsNullOrEmpty(sp.order) ? "-" : sp.order);
            Fact("Family", string.IsNullOrEmpty(sp.family) ? "-" : sp.family);
            Fact("Parts", sp.parts.Count + "  (" + rigid + " fins, wings and whiskers)");
            Fact("By role", by.ToString());
            Fact("Drawing", (sp.strokes != null ? sp.strokes.Count : 0) + " strokes" + (sp.hasFill ? " and a fill" : ""));
            if (!string.IsNullOrEmpty(sp.blurb)) Text(_facts, sp.blurb, "sp-note");
        }

        void Fact(string label, string value) { Text(Row(_facts, label), value, "sp-fact"); }

        // ---- Look -------------------------------------------------------------------------------------------------------------

        VisualElement BuildLook()
        {
            var p = Box(null, "sp-panel");
            var draw = Section(p, "Draw");
            _segCore = Seg(Row(draw, "Core"), new[] { "Lines", "Solid" }, i => SpecimenSession.SetView("Specimen core", v => v.core = i == 1));
            _segDetail = Seg(Row(draw, "Detail"), new[] { "Full", "Light" }, i => SpecimenSession.SetView("Specimen detail", v => v.lightDetail = i == 1));

            var mat = Section(p, "Material");
            _material = new DropdownField(new List<string>(MaterialNames()), 0);
            _material.AddToClassList("sp-drop");
            _material.RegisterValueChangedCallback(e => { int i = _material.index; if (i >= 0 && i < ForgeEdit.Materials.Length) SpecimenSession.SetMaterial(ForgeEdit.Materials[i]); });
            Row(mat, "Material").Add(_material);
            _pattern = new DropdownField(new List<string>(Cap(ForgeEdit.Patterns)), 0);
            _pattern.AddToClassList("sp-drop");
            _pattern.RegisterValueChangedCallback(e => { int i = _pattern.index; if (i >= 0 && i < ForgeEdit.Patterns.Length) SpecimenSession.SetPattern(ForgeEdit.Patterns[i]); });
            Row(mat, "Pattern").Add(_pattern);

            var amounts = Section(p, "Amounts");
            for (int i = 0; i < LookFields.Length; i++)
            {
                int k = i;
                _lookSliders[i] = Dial(Row(amounts, LookLabels[i]), LookMin[i], LookMax[i], v => SpecimenSession.SetLookValue(LookFields[k], ForgeEdit.Snap(v, LookMin[k], LookMax[k], 0.05f)), out _lookValues[i]);
                if (i == 1)
                {
                    var f = Row(amounts, "Vein layout");
                    Btn(f, "Shuffle veins", SpecimenSession.ShuffleVeins);
                    _seed = Text(f, "", "sp-value-wide");
                }
            }

            var cols = Section(p, "Five colours");
            for (int i = 0; i < 5; i++)
            {
                int k = i;
                var c = new ColorField { showAlpha = false, hdr = false, showEyeDropper = true };
                c.AddToClassList("sp-colour");
                c.RegisterValueChangedCallback(e => SpecimenSession.SetColour(k, "#" + ColorUtility.ToHtmlStringRGB(e.newValue)));
                Row(cols, ForgeEdit.ColourRoles[i]).Add(c);
                _colours[i] = c;
            }
            var fam = Row(cols, "Another family's");
            Btn(fam, "‹", () => SpecimenSession.TryFamilyColours(-1), "sp-step");
            Btn(fam, "Try colours ›", () => SpecimenSession.TryFamilyColours(1));

            var keep = Section(p, "Keep");
            _lookState = Text(keep, "", "sp-note");
            var bar = Box(keep, "sp-bar");
            _saveLook = Btn(bar, "Save look", () => SpecimenSession.SaveLook(), "sp-primary");
            Btn(bar, "Reset", SpecimenSession.ResetLook).tooltip = "Back to the look as it was last saved";
            Btn(bar, "Revert to imported", () => SpecimenSession.RevertLookToImported()).tooltip = "Read this species' look again from Assets/Forge/Data/looks.json into its asset";
            Btn(bar, "Copy all", () => { EditorGUIUtility.systemCopyBuffer = SpecimenSession.AllLooksJson(); SpecimenSession.Say = "Every look copied, as creature-looks.json takes it"; SpecimenSession.Revision++; })
                .tooltip = "Every species' look as text for the web's creature-looks.json (the web page's Copy all)";
            return p;
        }

        static string[] MaterialNames()
        {
            var r = new string[ForgeEdit.Materials.Length];
            for (int i = 0; i < r.Length; i++)
            {
                string m = ForgeEdit.Materials[i];
                r[i] = char.ToUpperInvariant(m[0]) + m.Substring(1) + (Array.IndexOf(ForgeEdit.PortedMaterials, m) < 0 ? "  (web only: drawn as Plain)" : "");
            }
            return r;
        }

        static string[] Cap(string[] a)
        {
            var r = new string[a.Length];
            for (int i = 0; i < a.Length; i++) r[i] = a[i].Length > 0 ? char.ToUpperInvariant(a[i][0]) + a[i].Substring(1) : a[i];
            return r;
        }

        void RefreshLook()
        {
            var v = SpecimenSession.View(); string key = SpecimenSession.Key();
            var l = SpecimenSession.CurrentLook(key);
            SetSeg(_segCore, v != null && v.core ? 1 : 0);
            SetSeg(_segDetail, v != null && v.lightDetail ? 1 : 0);
            int mi = Mathf.Max(0, Array.IndexOf(ForgeEdit.Materials, l != null ? (l.material ?? "plain") : "own"));
            _material.SetValueWithoutNotify(_material.choices[mi]);
            int pi = Mathf.Max(0, Array.IndexOf(ForgeEdit.Patterns, l != null ? (l.pattern ?? "none") : "none"));
            _pattern.SetValueWithoutNotify(_pattern.choices[pi]);
            for (int i = 0; i < LookFields.Length; i++)
            {
                float x = l != null ? ForgeEdit.LookValue(l, LookFields[i]) : (i == 1 || i == 2 ? 1f : 0f);
                _lookSliders[i].SetValueWithoutNotify(x);
                _lookValues[i].text = Pct(x);
            }
            _seed.text = l != null && ForgeEdit.Has(l.present, "veinSeed") ? "seed " + Mathf.RoundToInt(l.veinSeed) : "the creature's own";
            for (int i = 0; i < 5; i++)
            {
                Color c = Color.black;
                if (l != null && l.colors != null && i < l.colors.Length) ColorUtility.TryParseHtmlString(l.colors[i], out c);
                c.a = 1f;
                _colours[i].SetValueWithoutNotify(c);
            }
            bool changed = SpecimenSession.LookChanged(key);
            var db = SpecimenSession.Database(); var asset = db != null ? db.Look(key) : null;
            _lookState.text = key.Length == 0 ? "No creature on screen."
                : changed ? "Changed here · not saved yet"
                : l == null ? "This species has no look: move a control to give it one."
                : asset != null ? "Saved" + (asset.IsProtected ? " · by zac (kept by Import Data)" : " · by " + (string.IsNullOrEmpty(asset.by) ? "import" : asset.by)) : "";
            _saveLook.EnableInClassList("sp-dirty", changed);
        }

        // ---- Shape ------------------------------------------------------------------------------------------------------------

        VisualElement BuildShape()
        {
            var p = Box(null, "sp-panel");
            var edit = Section(p, "Edit");
            _segMode = Seg(Row(edit, "Mode"), new[] { "Extrude", "Mesh", "Stages" }, i => SpecimenSession.SetShapeMode(i == 0 ? "extrude" : i == 1 ? "mesh" : "stages"));
            var who = Row(edit, "Applies to");
            Btn(who, "‹", () => SpecimenSession.StepPick(-1), "sp-step");
            _whole = Text(who, "", "sp-whole");
            Btn(who, "›", () => SpecimenSession.StepPick(1), "sp-step");
            Btn(who, "Whole creature", () => SpecimenSession.SetPick(-1));
            _segThrough = Seg(Row(edit, "Drawing"), new[] { "Under", "Through" }, i => SpecimenSession.SetThrough(i == 1));

            _extrude = Section(p, "Extrude");
            _segMethod = Seg(Row(_extrude, "Method"), ForgeEdit.MethodNames, i => SpecimenSession.SetMethod(ForgeEdit.Methods[i]));
            foreach (var a in ForgeEdit.Amounts) ShapeDial(_extrude, a);

            _mesh = Section(p, "Mesh");
            _segWire = Seg(Row(_mesh, "Mesh lines"), new[] { "On", "Off" }, i => SpecimenSession.SetMeshLines(i == 0));
            ShapeDial(_mesh, ForgeEdit.Detail);
            var mk = Row(_mesh, "Make it"); _makeRow = mk.parent;
            _segMake = Seg(mk, ForgeEdit.MakeNames, i => SpecimenSession.SetMakeAs(ForgeEdit.MakeAs[i]));
            var wg = Row(_mesh, "Wings and fins"); _wingsRow = wg.parent;
            _segWings = Seg(wg, new[] { "Solid", "Lines" }, i => SpecimenSession.SetWingsSolid(i == 0));

            _stages = Section(p, "Stages");
            var names = new string[5];
            for (int i = 0; i < 5; i++) names[i] = (i + 1) + " " + ForgeEdit.StageNames[i];
            _segStage = Seg(_stages, names, i => SpecimenSession.SetStage(i + 1));
            _segStage.AddToClassList("sp-seg-wrap");
            _rise = Dial(Row(_stages, "Rise"), 0f, 1f, v => { SpecimenSession.SetRise(v); _riseValue.text = Pct(v); }, out _riseValue);

            var keep = Section(p, "Keep");
            _shapeState = Text(keep, "", "sp-note");
            var bar = Box(keep, "sp-bar");
            _saveShape = Btn(bar, "Save shape", () => SpecimenSession.SaveShape(), "sp-primary");
            _resetShape = Btn(bar, "Reset", SpecimenSession.ResetShape);
            Btn(bar, "Copy all", () => { EditorGUIUtility.systemCopyBuffer = SpecimenSession.AllShapesJson(); SpecimenSession.Say = "Every shape copied, as creature-shapes.json takes it"; SpecimenSession.Revision++; })
                .tooltip = "Every species' shape as text for the web's creature-shapes.json (the web page's Copy all)";

            var parts = Section(p, "Parts");
            Text(parts, "Pick a part to shape it alone; it is lit on the creature. A dot marks a part with settings of its own.", "sp-note");
            _partList = Box(parts, "sp-list");
            return p;
        }

        void ShapeDial(VisualElement parent, ShapeAmount a)
        {
            var field = Row(parent, a.label);
            Label value;
            var s = Dial(field, a.min, a.max, v => SpecimenSession.SetShapeValue(a.field, v), out value, SpecimenSession.CommitShape);
            _shapeSliders[a.field] = s; _shapeValues[a.field] = value; _shapeRows[a.field] = field.parent;
        }

        void FillParts()
        {
            if (_partList == null) return;
            var sp = SpecimenSession.Species();
            var shape = SpecimenSession.CurrentShape(SpecimenSession.Key());
            var v = SpecimenSession.View();
            var tris = v != null && v.Geometry != null && v.Geometry.core != null ? v.Geometry.core.tally.partTris : null;
            var sig = new System.Text.StringBuilder(SpecimenSession.Key()).Append('|').Append(SpecimenSession.Pick).Append('|').Append(sp != null ? sp.parts.Count : -1).Append('|').Append(v != null ? v.BuildCount : -1);
            if (shape != null && shape.parts != null) foreach (var q in shape.parts) sig.Append('|').Append(q.name);
            if (sig.ToString() == _partsSig) return;
            _partsSig = sig.ToString();
            _partList.Clear();
            if (sp == null) return;
            for (int i = 0; i < sp.parts.Count; i++)
            {
                int k = i; var rp = sp.parts[i];
                bool own = ForgeEdit.PartHasOwn(shape, rp.id);
                string t = tris != null && i < tris.Length ? (tris[i] > 999 ? (tris[i] / 1000f).ToString("0.0") + "k" : tris[i] > 0 ? tris[i].ToString() : "lines") : "";
                var b = new Button(() => SpecimenSession.SetPick(SpecimenSession.Pick == k ? -1 : k)) { text = (i + 1).ToString("00") + "  " + rp.id + (own ? "  ●" : "") + (t.Length > 0 ? "   " + t : "") };
                b.AddToClassList("sp-item");
                b.EnableInClassList("sp-on", i == SpecimenSession.Pick);
                _partList.Add(b);
            }
        }

        void RefreshShape()
        {
            string key = SpecimenSession.Key();
            var shape = SpecimenSession.CurrentShape(key);
            string part = SpecimenSession.PickedName(); bool isPart = part != null;
            string mode = SpecimenSession.ShapeMode;
            SetSeg(_segMode, mode == "extrude" ? 0 : mode == "mesh" ? 1 : 2);
            SetSeg(_segThrough, SpecimenSession.Through ? 1 : 0);
            _extrude.style.display = mode == "extrude" ? DisplayStyle.Flex : DisplayStyle.None;
            _mesh.style.display = mode == "mesh" ? DisplayStyle.Flex : DisplayStyle.None;
            _stages.style.display = mode == "stages" ? DisplayStyle.Flex : DisplayStyle.None;
            _whole.text = isPart ? (SpecimenSession.Pick + 1).ToString("00") + " · " + part : "WHOLE CREATURE";

            SetSeg(_segMethod, Array.IndexOf(ForgeEdit.Methods, ForgeEdit.ShapeMethod(shape, part)));
            foreach (var kv in _shapeSliders)
            {
                float x = ForgeEdit.ShapeValue(shape, part, kv.Key);
                kv.Value.SetValueWithoutNotify(x);
                _shapeValues[kv.Key].text = Pct(x);
                var a = ForgeEdit.Amount(kv.Key);
                _shapeRows[kv.Key].style.display = isPart && a != null && a.creatureOnly ? DisplayStyle.None : DisplayStyle.Flex;
            }
            SetSeg(_segWire, SpecimenSession.MeshLines ? 0 : 1);
            _makeRow.style.display = isPart ? DisplayStyle.Flex : DisplayStyle.None;
            _wingsRow.style.display = isPart ? DisplayStyle.None : DisplayStyle.Flex;
            var ps = ForgeEdit.Part(shape, part);
            SetSeg(_segMake, Mathf.Max(0, Array.IndexOf(ForgeEdit.MakeAs, ps != null ? (ps.@as ?? "") : "")));
            SetSeg(_segWings, ForgeEdit.WingsSolid(shape) ? 0 : 1);
            SetSeg(_segStage, SpecimenSession.Stage - 1);
            _rise.SetValueWithoutNotify(SpecimenSession.Rise);
            _riseValue.text = Pct(SpecimenSession.Rise);
            _rise.SetEnabled(SpecimenSession.Stage >= 3);

            _resetShape.text = isPart ? "RESET PART" : "RESET";
            bool changed = SpecimenSession.ShapeChanged(key);
            var db = SpecimenSession.Database(); var asset = db != null ? db.Shape(key) : null;
            int own = shape != null && shape.parts != null ? shape.parts.Count : 0;
            _shapeState.text = key.Length == 0 ? "No creature on screen."
                : isPart ? (ForgeEdit.PartHasOwn(shape, part) ? "This part has settings of its own" : "This part follows the creature") + (changed ? " · not saved yet" : "")
                : changed ? "Changed here · not saved yet" + (own > 0 ? " · " + own + (own == 1 ? " part" : " parts") + " with their own" : "")
                : asset != null ? "Its saved shape (Assets/Forge/Generated/Shapes/" + key + ".asset)" : "The tank's defaults · Save makes its shape asset";
            _saveShape.EnableInClassList("sp-dirty", changed);
        }

        // ---- View -------------------------------------------------------------------------------------------------------------

        VisualElement BuildView()
        {
            var p = Box(null, "sp-panel");
            var cam = Section(p, "Camera");
            var o = Row(cam, "Orbit");
            _orbit = new Toggle(); _orbit.AddToClassList("sp-toggle");
            _orbit.RegisterValueChangedCallback(e => SpecimenSession.SetView("Specimen orbit", v => v.orbit = e.newValue));
            o.Add(_orbit);
            Btn(o, "Reset view", SpecimenSession.ResetView);
            _orbitSpeed = Dial(Row(cam, "Orbit speed"), -90f, 90f, x => SpecimenSession.SetView("Specimen orbit speed", v => v.orbitSpeed = Mathf.Round(x)), out _orbitValue);

            var swim = Section(p, "Swim");
            _segPace = Seg(Row(swim, "Pace"), new[] { "Slow", "1×", "Fast" }, i => SpecimenSession.SetView("Specimen pace", v => v.pace = i == 0 ? 0.25f : i == 1 ? 1f : 2f));
            _paceSlider = Dial(Row(swim, "Pace (any)"), 0f, 4f, x => SpecimenSession.SetView("Specimen pace", v => v.pace = Mathf.Round(x * 20f) / 20f), out _paceValue);
            var fl = Row(swim, "Fins move");
            _flap = new Toggle(); _flap.AddToClassList("sp-toggle");
            _flap.RegisterValueChangedCallback(e => SpecimenSession.SetView("Specimen fins", v => v.flapFins = e.newValue));
            fl.Add(_flap);

            var draw = Section(p, "Lines");
            _lineWidth = Dial(Row(draw, "Line width"), 0.25f, 6f, x => SpecimenSession.SetView("Specimen line width", v => v.lineWidthCss = Mathf.Round(x * 4f) / 4f), out _lineValue);
            _segGlow = Seg(Row(draw, "Glow"), new[] { "Off", "Soft", "Full" }, i => SpecimenSession.SetView("Specimen glow", v => v.glow = i == 0 ? 0f : i == 1 ? 0.4f : 1.1f));
            _glowSlider = Dial(Row(draw, "Glow (any)"), 0f, 1.5f, x => SpecimenSession.SetView("Specimen glow", v => v.glow = Mathf.Round(x * 20f) / 20f), out _glowValue);

            var cmp = Section(p, "Compare pose");
            var c = Row(cmp, "Frozen");
            _compare = new Toggle(); _compare.AddToClassList("sp-toggle");
            _compare.tooltip = "Freeze the creature in the pose the web reference stills were taken in";
            _compare.RegisterValueChangedCallback(e => SpecimenSession.SetView("Specimen compare", v => v.compare = e.newValue));
            c.Add(_compare);
            _compareTime = new FloatField(); _compareTime.AddToClassList("sp-number");
            _compareTime.RegisterValueChangedCallback(e => SpecimenSession.SetView("Specimen compare time", v => v.compareTime = e.newValue));
            Row(cmp, "Time (s)").Add(_compareTime);
            _comparePhase = new FloatField(); _comparePhase.AddToClassList("sp-number");
            _comparePhase.RegisterValueChangedCallback(e => SpecimenSession.SetView("Specimen compare phase", v => v.comparePhase = e.newValue));
            Row(cmp, "Phase (rad)").Add(_comparePhase);

            var lit = Section(p, "Lit look");
            var lr = Row(lit, "Lit");
            _lit = new Toggle(); _lit.AddToClassList("sp-toggle");
            _lit.tooltip = "Shade the core with the scene's lights instead of the web's fixed light";
            _lit.RegisterValueChangedCallback(e => SpecimenSession.SetView("Specimen lit", v => v.lit = e.newValue));
            lr.Add(_lit);
            _rig = Text(lit, "", "sp-note");

            var still = Section(p, "Still");
            var bar = Box(still, "sp-bar");
            Btn(bar, "Save still", SpecimenQuickMenu.SaveStill, "sp-primary").tooltip = "Render the Specimen camera to <project>/Stills/unity-<key>.png";
            Btn(bar, "Frame", () => { var v = SpecimenSession.View(); if (v != null && Camera.main != null) SpecimenSceneMenu.Frame(Camera.main, v); });
            return p;
        }

        void RefreshView()
        {
            var v = SpecimenSession.View();
            if (v == null) return;
            _orbit.SetValueWithoutNotify(v.orbit);
            _orbitSpeed.SetValueWithoutNotify(v.orbitSpeed); _orbitValue.text = Mathf.RoundToInt(v.orbitSpeed) + "°/s";
            SetSeg(_segPace, Mathf.Approximately(v.pace, 0.25f) ? 0 : Mathf.Approximately(v.pace, 1f) ? 1 : Mathf.Approximately(v.pace, 2f) ? 2 : -1);
            _paceSlider.SetValueWithoutNotify(v.pace); _paceValue.text = v.pace.ToString("0.##") + "×";
            _flap.SetValueWithoutNotify(v.flapFins);
            _lineWidth.SetValueWithoutNotify(v.lineWidthCss); _lineValue.text = v.lineWidthCss.ToString("0.##") + " px";
            SetSeg(_segGlow, Mathf.Approximately(v.glow, 0f) ? 0 : Mathf.Approximately(v.glow, 0.4f) ? 1 : Mathf.Approximately(v.glow, 1.1f) ? 2 : -1);
            _glowSlider.SetValueWithoutNotify(v.glow); _glowValue.text = v.glow.ToString("0.##");
            _compare.SetValueWithoutNotify(v.compare);
            _compareTime.SetValueWithoutNotify(v.compareTime); _comparePhase.SetValueWithoutNotify(v.comparePhase);
            _lit.SetValueWithoutNotify(v.lit);
            _rig.text = LitNote(v);
        }

        // what the lighting side has in the scene, read only (its own menus, Forge/Specimen/Lighting, change it)
        static string LitNote(SpecimenView v)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(!v.lit ? "Off: the web replica (its own fixed light)." : v.LitActive ? "On: the core is shaded by the scene's lights." : "Ticked, but not running (shader not found, or not built yet).");
            sb.Append("\nShadows  ").Append(v.litShadows ? "cast" : "off");
            sb.Append("\nMaterial ").Append(v.litCoreMaterial != null ? v.litCoreMaterial.name : "made from the shader");
            var rig = FindRig();
            if (rig != null) sb.Append("\nRig      ").Append(RigName(rig)).Append(rig.gameObject.activeInHierarchy && rig.enabled ? "" : " (off)");
            else sb.Append("\nRig      none in the scene (Forge/Specimen/Lighting makes one)");
            sb.Append(v.DisplayFeatureRunning ? "\nDrawn through ForgeDisplayFeature (the web's own blends)." : "\nDrawn by the forward fallback passes (glass approximated, no glow).");
            return sb.ToString();
        }

        // the lighting rig is another file's component: found by its type name, so this window does not depend on it
        static Behaviour FindRig()
        {
            var t = typeof(SpecimenView).Assembly.GetType("Forge.Specimen.SpecimenLightRig");
            return t != null ? UnityEngine.Object.FindAnyObjectByType(t) as Behaviour : null;
        }

        static string RigName(Behaviour rig)
        {
            var p = rig.GetType().GetProperty("RigName");
            var n = p != null ? p.GetValue(rig, null) as string : null;
            return string.IsNullOrEmpty(n) ? rig.name : n;
        }

        // ---- keeping the window in step ---------------------------------------------------------------------------------------

        void Poll()
        {
            if (!_built) return;
            var v = SpecimenSession.View();
            string key = SpecimenSession.Key();
            string status = v != null ? v.Status : "";
            bool busy = SpecimenSession.Busy;
            if (SpecimenSession.Revision != _seenRevision || key != _seenKey || status != _seenStatus || busy != _seenBusy) Refresh();
            else if (tab == 2 && SpecimenSession.ShapeMode == "stages" && _rise != null && Mathf.Abs(_rise.value - SpecimenSession.Rise) > 0.004f)
            {
                // the Inflate stage's rise, running
                _rise.SetValueWithoutNotify(SpecimenSession.Rise); _riseValue.text = Pct(SpecimenSession.Rise);
            }
        }

        void Refresh()
        {
            if (!_built) return;
            var v = SpecimenSession.View(); var sp = SpecimenSession.Species();
            string key = SpecimenSession.Key();
            _seenRevision = SpecimenSession.Revision; _seenKey = key; _seenStatus = v != null ? v.Status : ""; _seenBusy = SpecimenSession.Busy;

            _name.text = sp != null ? (string.IsNullOrEmpty(sp.name) ? sp.key : sp.name).ToUpperInvariant() : "NO SPECIMEN";
            bool lookCh = SpecimenSession.LookChanged(key), shapeCh = SpecimenSession.ShapeChanged(key);
            _sub.text = sp == null ? (v == null ? "Forge/Specimen/Open Specimen Window makes a Specimen scene" : "")
                : key + (string.IsNullOrEmpty(sp.family) ? "" : "  ·  " + sp.family) + (lookCh ? "  ·  look not saved" : "") + (shapeCh ? "  ·  shape not saved" : "");
            _busy.text = _seenBusy ? "BUILDING…" : "";
            _busy.style.display = _seenBusy ? DisplayStyle.Flex : DisplayStyle.None;
            _say.text = SpecimenSession.Say ?? "";
            _status.text = _seenStatus;

            switch (tab)
            {
                case 0: RefreshCreature(); FillSpecies(); break;
                case 1: RefreshLook(); break;
                case 2:
                    RefreshShape();
                    FillParts();
                    break;
                case 3: RefreshView(); break;
            }
        }
    }
}
