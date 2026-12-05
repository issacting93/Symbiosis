// Forge.Compose (editor): the Compose window (Forge/Compose/Open Compose Window). The web's Compose page as an IMGUI window:
//   left    the body plan: the sheet's cells on a hex grid (a spine column, side cells that mirror). Click a cell to open it.
//   middle  the open cell's bloom ring: the part in it in the middle, the closest in shape round it (click one to place it), or
//           a palette of any kit part by sheet and feature. Turn, flip, resize, clear, pin the cell.
//   right   the creature, and the bloom: a sheet of variations from the seed, keep the ones you like, bloom again from them.
// Everything is drawn from thumbnails made on the CPU (ComposeThumb), so the window needs no scene, camera or shader.
using System;
using System.Collections.Generic;
using System.IO;
using Forge.Kit;
using UnityEditor;
using UnityEngine;

namespace Forge.Compose.EditorTools
{
    public sealed class ComposeWindow : EditorWindow
    {
        ForgeDatabase db; ComposeKit kit;
        ComposeDesign design; ComposeDesignAsset asset;
        [SerializeField] string savedJson = "";   // the design in progress, so a script reload or a closed layout does not lose it
        string openKey; List<string> ring = new List<string>();
        int mode;                                  // 0 the bloom ring, 1 the palette
        int palSheet, palFeature; bool palSameSide = true; Vector2 palScroll, bloomScroll, leftScroll;
        string[] sheetNames = new string[0], palSheets = new string[0], palFeatures = new string[0];
        // the bloom
        readonly BreedState state = new BreedState();
        int count = 12;
        List<Variation> sheet = new List<Variation>(); List<bool> kept = new List<bool>();
        readonly List<ComposeDesign> trail = new List<ComposeDesign>();
        string message = "";
        // pictures
        readonly Dictionary<string, Texture2D> partTex = new Dictionary<string, Texture2D>();
        readonly List<Texture2D> sheetTex = new List<Texture2D>();
        Texture2D hexTex, previewTex; bool previewDirty = true;

        static readonly Color TileCol = new Color(0.06f, 0.08f, 0.075f), Accent = new Color(0.91f, 0.69f, 0.29f), Dim = new Color(0.35f, 0.36f, 0.35f);

        public static void Open()
        {
            var w = GetWindow<ComposeWindow>("Compose");
            w.minSize = new Vector2(980, 620);
            w.Show();
        }

        void OnEnable() { previewDirty = true; }

        void OnDisable()
        {
            foreach (var t in partTex.Values) if (t != null) DestroyImmediate(t);
            partTex.Clear();
            foreach (var t in sheetTex) if (t != null) DestroyImmediate(t);
            sheetTex.Clear();
            if (hexTex != null) DestroyImmediate(hexTex);
            if (previewTex != null) DestroyImmediate(previewTex);
            hexTex = null; previewTex = null;
        }

        bool EnsureKit()
        {
            if (db == null) db = ComposeMenu.FindDatabase();
            if (db == null || db.parts == null || db.parts.Count == 0) return false;
            var k = ComposeUnity.Kit(db);
            if (k != kit)
            {
                kit = k;
                sheetNames = new string[kit.Species.Count];
                for (int i = 0; i < sheetNames.Length; i++) sheetNames[i] = kit.SheetName(kit.Species[i]);
                var ps = new List<string> { "All sheets" }; ps.AddRange(sheetNames); palSheets = ps.ToArray();
                var feats = new List<string>();
                foreach (var p in kit.Parts) if (!string.IsNullOrEmpty(p.feature) && !feats.Contains(p.feature)) feats.Add(p.feature);
                feats.Sort(string.CompareOrdinal); feats.Insert(0, "All features"); palFeatures = feats.ToArray();
                design = null;
            }
            if (design == null && !string.IsNullOrEmpty(savedJson))
            {
                try { var d = ComposeDesign.FromJson(savedJson); if (d != null && kit.HasSheet(d.sheet)) SetDesign(d); } catch (Exception) { }
            }
            if (design == null || !kit.HasSheet(design.sheet)) SetDesign(ComposeMenu.DemoDesign(kit));
            return true;
        }

        void SetDesign(ComposeDesign d)
        {
            design = d; openKey = null; ring.Clear(); previewDirty = true;
            ClearSheet();
            Remember();
        }

        void ClearSheet()
        {
            sheet = new List<Variation>(); kept = new List<bool>();
            foreach (var t in sheetTex) if (t != null) DestroyImmediate(t);
            sheetTex.Clear();
        }

        void Remember() { savedJson = design != null ? design.ToRecordJson(null) : ""; }

        void Changed() { previewDirty = true; Remember(); Repaint(); }

        // ---- pictures ------------------------------------------------------------------------------------------------------------

        Texture2D PartTex(string id)
        {
            Texture2D t;
            if (id == null) return null;
            if (partTex.TryGetValue(id, out t) && t != null) return t;
            t = ComposeThumb.Part(db, id, 96, ComposeThumb.Mint, ComposeThumb.Clear).ToTexture();
            t.hideFlags = HideFlags.HideAndDontSave;
            partTex[id] = t;
            return t;
        }

        Texture2D HexTex()
        {
            if (hexTex != null) return hexTex;
            var c = new ComposeCanvas(112, 96, ComposeThumb.Clear);
            c.Hex(0, 0, 112, 96, new Color32(255, 255, 255, 255));
            hexTex = c.ToTexture(); hexTex.hideFlags = HideFlags.HideAndDontSave;
            return hexTex;
        }

        Texture2D DesignTex(ComposeDesign d, int w, int h, ICollection<string> changed)
        {
            var c = new ComposeCanvas(w, h, ComposeThumb.Tile);
            ComposeThumb.Design(c, db, d, 0, 0, w, h, Math.Max(6, w / 24), changed);
            var t = c.ToTexture(); t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }

        // one hex cell: a rim (the colour says its state), the dark tile inside, the part's drawing in the middle. True when clicked.
        bool HexButton(Rect r, string partId, Color rim, string tip)
        {
            var old = GUI.color;
            GUI.color = rim; GUI.DrawTexture(r, HexTex());
            GUI.color = TileCol; GUI.DrawTexture(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), HexTex());
            GUI.color = Color.white;
            var tex = PartTex(partId);
            float s = Mathf.Min(r.width, r.height) * 0.62f;
            if (tex != null) GUI.DrawTexture(new Rect(r.x + (r.width - s) / 2, r.y + (r.height - s) / 2, s, s), tex);
            GUI.color = old;
            if (!string.IsNullOrEmpty(tip)) GUI.Label(r, new GUIContent("", tip));
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition)) { e.Use(); return true; }
            return false;
        }

        string PartName(string id)
        {
            var p = db.Part(id);
            return p != null && p.data != null && !string.IsNullOrEmpty(p.data.name) ? p.data.name : (id ?? "");
        }

        // ---- the window --------------------------------------------------------------------------------------------------------

        void OnGUI()
        {
            if (!EnsureKit())
            {
                EditorGUILayout.HelpBox("No kit yet. Run Forge/Import Data to make Assets/Forge/Generated/ForgeDatabase.asset, then reopen this window.", MessageType.Info);
                db = (ForgeDatabase)EditorGUILayout.ObjectField("Database", db, typeof(ForgeDatabase), false);
                return;
            }
            Toolbar();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(300))) { GridPanel(); }
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(400))) { CellPanel(); }
                using (new EditorGUILayout.VerticalScope()) { CreaturePanel(); BloomPanel(); }
            }
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.None);
        }

        void Toolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                int si = Mathf.Max(0, kit.Species.IndexOf(design.sheet));
                int ni = EditorGUILayout.Popup(si, sheetNames, EditorStyles.toolbarPopup, GUILayout.Width(210));
                if (ni != si) { SetDesign(new ComposeDesign { sheet = kit.Species[ni], name = "", seed = design.seed }); asset = null; }
                GUILayout.Space(8);
                bool sym = GUILayout.Toggle(design.symmetry, "Symmetry", EditorStyles.toolbarButton, GUILayout.Width(74));
                if (sym != design.symmetry) { design.symmetry = sym; Changed(); }
                bool det = GUILayout.Toggle(design.details, "Drawn details", EditorStyles.toolbarButton, GUILayout.Width(92));
                if (det != design.details) { design.details = det; Changed(); }
                int lo, hi; CreatureCells.SegRange(kit.Plan(design.sheet), out lo, out hi);
                GUILayout.Label("Body " + (design.segs > 0 ? "+" : "") + design.segs, EditorStyles.miniLabel, GUILayout.Width(52));
                using (new EditorGUI.DisabledScope(design.segs <= lo)) if (GUILayout.Button("-", EditorStyles.toolbarButton, GUILayout.Width(22))) { design.segs--; AfterPlanChange(); }
                using (new EditorGUI.DisabledScope(design.segs >= hi)) if (GUILayout.Button("+", EditorStyles.toolbarButton, GUILayout.Width(22))) { design.segs++; AfterPlanChange(); }
                if (GUILayout.Button("Reset", EditorStyles.toolbarButton, GUILayout.Width(48))) { SetDesign(new ComposeDesign { sheet = design.sheet, seed = design.seed }); }
                GUILayout.FlexibleSpace();
                var na = (ComposeDesignAsset)EditorGUILayout.ObjectField(asset, typeof(ComposeDesignAsset), false, GUILayout.Width(170));
                if (na != asset) { asset = na; if (asset != null) Load(asset.ToDesign(), "Loaded " + asset.name + "."); }
                if (GUILayout.Button("Save", EditorStyles.toolbarButton, GUILayout.Width(44))) Save();
                if (GUILayout.Button("Copy web JSON", EditorStyles.toolbarButton, GUILayout.Width(96))) { EditorGUIUtility.systemCopyBuffer = ComposeUnity.RecordJson(db, Named(design)); message = "Copied: a species record as the web's Compose saves it."; }
                if (GUILayout.Button("Paste web JSON", EditorStyles.toolbarButton, GUILayout.Width(98))) Paste();
                if (GUILayout.Button("Send to Specimen", EditorStyles.toolbarButton, GUILayout.Width(110))) { var v = ComposeMenu.SendToSpecimen(db, Named(design), asset); if (v != null) message = "Sent to the scene: " + v.gameObject.name + "."; }
            }
        }

        ComposeDesign Named(ComposeDesign d)
        {
            var c = d.Clone();
            if (string.IsNullOrEmpty(c.name)) c.name = kit.SheetName(c.sheet) + " remix";
            return c;
        }

        void AfterPlanChange()
        {
            bool still = false;
            foreach (var c in kit.Cells(design)) if (c.key == openKey) still = true;
            if (!still) { openKey = null; ring.Clear(); }
            Changed();
        }

        void Load(ComposeDesign d, string say)
        {
            if (d == null) { message = "That is not a Compose design (a species record with recipe.kind \"composed\")."; return; }
            if (!kit.HasSheet(d.sheet)) { message = "The design is on sheet '" + d.sheet + "', which this kit does not have."; return; }
            SetDesign(d); message = say; Repaint();
        }

        void Save()
        {
            string path = asset != null ? AssetDatabase.GetAssetPath(asset) : null;
            if (string.IsNullOrEmpty(path))
            {
                ComposeMenu.EnsureFolder(ComposeMenu.ComposeFolder);
                path = EditorUtility.SaveFilePanelInProject("Save Compose design", ComposeUnity.Slug(Named(design).name), "asset", "Where to keep this design", ComposeMenu.ComposeFolder);
                if (string.IsNullOrEmpty(path)) return;
            }
            var d = Named(design);
            if (string.IsNullOrEmpty(design.name)) d.name = Path.GetFileNameWithoutExtension(path);
            asset = ComposeMenu.SaveAsset(db, d, path);
            AssetDatabase.SaveAssets();
            message = "Saved " + path + ".";
        }

        void Paste()
        {
            try { Load(ComposeDesign.FromJson(EditorGUIUtility.systemCopyBuffer), "Pasted from the clipboard."); asset = null; }
            catch (Exception e) { message = "The clipboard is not a Compose design: " + e.Message; }
        }

        // ---- left: the body plan -----------------------------------------------------------------------------------------------

        void GridPanel()
        {
            GUILayout.Label("Body plan", EditorStyles.boldLabel);
            GUILayout.Label("Pick a cell, then a part.", EditorStyles.miniLabel);
            var cells = kit.Cells(design);
            if (cells.Count == 0) { EditorGUILayout.HelpBox("This sheet has no spine cells to compose on (it is all side parts).", MessageType.Info); return; }
            if (openKey == null) OpenCell(cells[0].key);
            double minX = 1e9, minY = 1e9, maxX = -1e9, maxY = -1e9;
            foreach (var c in cells) { minX = Math.Min(minX, c.gx); maxX = Math.Max(maxX, c.gx); minY = Math.Min(minY, c.gy); maxY = Math.Max(maxY, c.gy); }
            float s = Mathf.Min(1.4f, 280f / (float)(maxX - minX + 56));
            leftScroll = GUILayout.BeginScrollView(leftScroll);
            var area = GUILayoutUtility.GetRect((float)(maxX - minX + 56) * s, (float)(maxY - minY + 48) * s + 4, GUILayout.ExpandWidth(false));
            foreach (var c in cells)
            {
                string cur = design.SwapOf(c.key) ?? c.id;
                var t = design.TweakOf(c.key);
                bool hidden = t != null && t.hide;
                var r = new Rect(area.x + (float)(c.gx - minX) * s, area.y + (float)(c.gy - minY) * s, 56 * s, 48 * s);
                Color rim = c.key == openKey ? Accent : design.IsLocked(c.key) ? new Color(0.36f, 0.89f, 0.6f) : Dim;
                string tip = c.label + ": " + PartName(cur) + (design.SwapOf(c.key) != null ? " (swapped)" : "") + (design.IsLocked(c.key) ? " (pinned)" : "") + (hidden ? " (cleared)" : "") + (c.copy > 0 ? " (repeated row)" : "");
                if (HexButton(r, hidden ? null : cur, rim, tip)) { OpenCell(c.key); Repaint(); }
                if (design.SwapOf(c.key) != null) { var o = GUI.color; GUI.color = Accent; GUI.DrawTexture(new Rect(r.xMax - 16 * s, r.y + 5 * s, 6, 6), Texture2D.whiteTexture); GUI.color = o; }
            }
            GUILayout.EndScrollView();
            var pl = kit.Plan(design.sheet); int dets = 0;
            foreach (var kv in pl.det) dets += kv.Value.Count;
            GUILayout.Label(pl.spine.Count + " spine cells, " + pl.sides.Count + " side cells (mirrored), " + dets + " details.", EditorStyles.wordWrappedMiniLabel);
        }

        void OpenCell(string key)
        {
            openKey = key;
            ring = kit.Ring(design, key) ?? new List<string>();
        }

        // ---- middle: the open cell ---------------------------------------------------------------------------------------------

        void CellPanel()
        {
            GridCell open = null;
            foreach (var c in kit.Cells(design)) if (c.key == openKey) { open = c; break; }
            if (open == null) { GUILayout.Label("No cell open.", EditorStyles.miniLabel); return; }
            string cur = design.SwapOf(open.key) ?? open.id;
            GUILayout.Label("Place · " + open.label, EditorStyles.boldLabel);
            GUILayout.Label(PartName(cur) + "  (" + cur + ")", EditorStyles.miniLabel);

            var tw = design.TweakOf(open.key);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Turn -30")) { design.TweakOf(open.key, true).rot = Wrap((tw != null ? tw.rot : 0) - 30); Changed(); }
                if (GUILayout.Button("Turn +30")) { design.TweakOf(open.key, true).rot = Wrap((tw != null ? tw.rot : 0) + 30); Changed(); }
                if (GUILayout.Button(tw != null && tw.flip ? "Unflip" : "Flip")) { var t = design.TweakOf(open.key, true); t.flip = !t.flip; Changed(); }
                if (GUILayout.Button("Smaller")) { var t = design.TweakOf(open.key, true); t.scale = Math.Max(0.4, t.scale / 1.15); Changed(); }
                if (GUILayout.Button("Larger")) { var t = design.TweakOf(open.key, true); t.scale = Math.Min(2.5, t.scale * 1.15); Changed(); }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(tw != null && tw.hide ? "Restore cell" : "Clear cell")) { var t = design.TweakOf(open.key, true); t.hide = !t.hide; Changed(); }
                using (new EditorGUI.DisabledScope(design.SwapOf(open.key) == null && (tw == null || tw.IsDefault)))
                    if (GUILayout.Button("Back to original")) { design.ClearSwap(open.key); design.ext.Remove(open.key); OpenCell(open.key); Changed(); }
                bool off = design.off.Contains(open.key);
                if (GUILayout.Button(off ? "Details on" : "Details off")) { if (off) design.off.Remove(open.key); else design.off.Add(open.key); Changed(); }
                bool pin = design.IsLocked(open.key);
                if (GUILayout.Button(pin ? "Unpin" : "Pin (bloom keeps it)")) { design.SetLocked(open.key, !pin); Remember(); Repaint(); }
            }
            if (tw != null && !tw.IsDefault) GUILayout.Label("Turned " + tw.rot + "°" + (tw.flip ? ", flipped" : "") + ", size x" + tw.scale.ToString("0.00") + (tw.hide ? ", cleared" : "") + "  (Unity only: the web's Compose keeps these but does not draw them)", EditorStyles.wordWrappedMiniLabel);

            mode = GUILayout.Toolbar(mode, new[] { "Bloom ring: closest in shape", "Palette: any part" });
            if (mode == 0) RingView(open); else PaletteView(open);
        }

        static double Wrap(double a) { a %= 360; if (a > 180) a -= 360; if (a <= -180) a += 360; return a; }

        void RingView(GridCell open)
        {
            if (ring.Count == 0) ring = kit.Ring(design, open.key) ?? new List<string>();
            const float k = 0.92f;
            var area = GUILayoutUtility.GetRect(416 * k, 450 * k, GUILayout.ExpandWidth(false));
            var slots = Bloom.Honey(ring.Count, 208, 225);
            for (int i = 0; i < ring.Count && i < slots.Length; i++)
            {
                var r = new Rect(area.x + (float)slots[i][0] * k, area.y + (float)slots[i][1] * k, 104 * k, 90 * k);
                if (HexButton(r, ring[i], i == 0 ? Accent : Dim, PartName(ring[i]) + (i == 0 ? ", chosen" : "") + (ring[i] == open.id ? " · original" : "")) && i > 0)
                {
                    // the web's click: the option and the centre change places, and the centre goes into the cell
                    string t = ring[0]; ring[0] = ring[i]; ring[i] = t;
                    kit.Pick(design, open.key, ring[0]);
                    Changed();
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Closest in shape first.", EditorStyles.miniLabel);
                if (GUILayout.Button("More like the new one", GUILayout.Width(150))) { OpenCell(open.key); Repaint(); }
            }
        }

        void PaletteView(GridCell open)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                palSheet = EditorGUILayout.Popup(palSheet, palSheets);
                palFeature = EditorGUILayout.Popup(palFeature, palFeatures);
                palSameSide = GUILayout.Toggle(palSameSide, open.side == "c" ? "Spine parts" : "Side parts", GUILayout.Width(86));
            }
            string sheetId = palSheet > 0 && palSheet - 1 < kit.Species.Count ? kit.Species[palSheet - 1] : null;
            string feat = palFeature > 0 && palFeature < palFeatures.Length ? palFeatures[palFeature] : null;
            var list = new List<ComposePart>();
            foreach (var p in kit.Parts)
            {
                if (p.hidden == "empty" || p.hidden == "repeat" || p.hidden == "replaced") continue;
                if (sheetId != null && p.sheet != sheetId) continue;
                if (feat != null && p.feature != feat) continue;
                if (palSameSide && p.IsCentre != (open.side == "c")) continue;
                list.Add(p);
            }
            GUILayout.Label(list.Count + " parts", EditorStyles.miniLabel);
            palScroll = GUILayout.BeginScrollView(palScroll, GUILayout.Height(380));
            const int Cell = 62, Cols = 6;
            int rows = (list.Count + Cols - 1) / Cols;
            var area = GUILayoutUtility.GetRect(Cols * Cell, Math.Max(1, rows) * Cell, GUILayout.ExpandWidth(false));
            // only the rows in view are drawn (a thumbnail is made the first time its part is seen)
            int first = Mathf.Max(0, (int)(palScroll.y / Cell) - 1), last = Mathf.Min(rows, first + 380 / Cell + 3);
            string cur = design.SwapOf(open.key) ?? open.id;
            for (int row = first; row < last; row++)
                for (int col = 0; col < Cols; col++)
                {
                    int i = row * Cols + col; if (i >= list.Count) break;
                    var r = new Rect(area.x + col * Cell, area.y + row * Cell, Cell - 2, Cell - 8);
                    if (HexButton(r, list[i].id, list[i].id == cur ? Accent : Dim, PartName(list[i].id) + " · " + kit.SheetName(list[i].sheet)))
                    { kit.Pick(design, open.key, list[i].id); OpenCell(open.key); Changed(); }
                }
            GUILayout.EndScrollView();
        }

        // ---- right: the creature and the bloom -----------------------------------------------------------------------------------

        void CreaturePanel()
        {
            if (previewDirty || previewTex == null)
            {
                if (previewTex != null) DestroyImmediate(previewTex);
                previewTex = DesignTex(design, 300, 330, openKey != null ? new[] { openKey } : null);
                previewDirty = false;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                var r = GUILayoutUtility.GetRect(200, 220, GUILayout.ExpandWidth(false));
                GUI.DrawTexture(r, previewTex, ScaleMode.ScaleToFit);
                using (new EditorGUILayout.VerticalScope())
                {
                    GUILayout.Label(string.IsNullOrEmpty(design.name) ? kit.SheetName(design.sheet) + " remix" : design.name, EditorStyles.boldLabel);
                    design.name = EditorGUILayout.TextField(design.name);
                    GUILayout.Label("Swapped", EditorStyles.miniBoldLabel);
                    if (design.swapOrder.Count == 0) GUILayout.Label("Nothing swapped yet.", EditorStyles.miniLabel);
                    var plan = kit.Plan(design.sheet); string undo = null;
                    foreach (var key in design.swapOrder)
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            GUILayout.Label(key + ": " + PartName(design.swap[key]) + " for " + PartName(plan.OrigOf(key)), EditorStyles.miniLabel);
                            if (GUILayout.Button("Undo", EditorStyles.miniButton, GUILayout.Width(44))) undo = key;
                        }
                    if (undo != null) { design.ClearSwap(undo); if (openKey == undo) OpenCell(undo); Changed(); }
                }
            }
        }

        void BloomPanel()
        {
            GUILayout.Space(4);
            GUILayout.Label("Bloom · variations of this design", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                design.seed = EditorGUILayout.LongField("Seed", design.seed, GUILayout.Width(210));
                GUILayout.Label("Count", GUILayout.Width(40));
                count = Mathf.Clamp(EditorGUILayout.IntField(count, GUILayout.Width(36)), 1, 30);
                state.wild = GUILayout.Toggle(state.wild, new GUIContent("Wild", "Two or three changes a variation, from a wider ring"), GUILayout.Width(50));
                bool segPin = design.IsLocked(ComposeBreed.SegsLock);
                bool np = GUILayout.Toggle(segPin, new GUIContent("Keep length", "Bloom never adds or drops body rows"), GUILayout.Width(92));
                if (np != segPin) design.SetLocked(ComposeBreed.SegsLock, np);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Bloom")) { state.roll = 1; Deal(new List<ComposeDesign> { design.Clone() }, false); }
                using (new EditorGUI.DisabledScope(sheet.Count == 0)) if (GUILayout.Button(new GUIContent("New sheet", "The same design, a different deal"))) { state.roll++; Deal(new List<ComposeDesign> { design.Clone() }, false); }
                int nk = 0; foreach (var b in kept) if (b) nk++;
                using (new EditorGUI.DisabledScope(nk == 0))
                {
                    if (GUILayout.Button("Bloom again from kept (" + nk + ")"))
                    {
                        var bases = new List<ComposeDesign>();
                        for (int i = 0; i < sheet.Count; i++) if (kept[i]) bases.Add(sheet[i].design.Clone());
                        trail.Add(design.Clone());
                        design = bases[0].Clone(); openKey = null; ring.Clear(); previewDirty = true; Remember();
                        state.trail++;
                        Deal(bases, true);
                    }
                    if (GUILayout.Button("Save kept")) SaveKept();
                }
                using (new EditorGUI.DisabledScope(trail.Count == 0)) if (GUILayout.Button("Back")) { var d = trail[trail.Count - 1]; trail.RemoveAt(trail.Count - 1); state.trail = Math.Max(0, state.trail - 1); SetDesign(d); }
            }
            GUILayout.Label("Generation " + state.trail + ", deal " + state.roll + ". Pinned cells never change. The same seed, deal and generation give the same sheet.", EditorStyles.wordWrappedMiniLabel);
            if (sheet.Count == 0) return;
            bloomScroll = GUILayout.BeginScrollView(bloomScroll);
            const int W = 132, H = 150;
            int cols = Mathf.Max(1, (int)((position.width - 720) / (W + 6)));
            for (int i = 0; i < sheet.Count; i += cols)
                using (new EditorGUILayout.HorizontalScope())
                    for (int j = i; j < i + cols && j < sheet.Count; j++)
                        using (new EditorGUILayout.VerticalScope(GUILayout.Width(W)))
                        {
                            var r = GUILayoutUtility.GetRect(W, H, GUILayout.ExpandWidth(false));
                            if (j < sheetTex.Count && sheetTex[j] != null) GUI.DrawTexture(r, sheetTex[j], ScaleMode.ScaleToFit);
                            if (kept[j]) { var o = GUI.color; GUI.color = Accent; GUI.DrawTexture(new Rect(r.x, r.yMax - 3, r.width, 3), Texture2D.whiteTexture); GUI.color = o; }
                            GUILayout.Label(ComposeMenu.ChangeLabel(design, sheet[j]), EditorStyles.miniLabel, GUILayout.Width(W));
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                kept[j] = GUILayout.Toggle(kept[j], "Keep", GUILayout.Width(50));
                                if (GUILayout.Button(new GUIContent("Use", "Make this the design"), EditorStyles.miniButton, GUILayout.Width(36))) { trail.Add(design.Clone()); state.trail++; SetDesign(sheet[j].design.Clone()); GUIUtility.ExitGUI(); }
                                if (GUILayout.Button(new GUIContent("Swim", "Show it in the Specimen scene"), EditorStyles.miniButton, GUILayout.Width(42))) ComposeMenu.SendToSpecimen(db, Named(sheet[j].design));
                            }
                        }
            GUILayout.EndScrollView();
        }

        void Deal(List<ComposeDesign> bases, bool fromKept)
        {
            // pinned cells of the design hold for every parent
            foreach (var b in bases) foreach (var k in design.locks) b.SetLocked(k, true);
            var s = ComposeBreed.Sheet(kit, bases, count, state);
            ClearSheet();
            sheet = s;
            foreach (var v in sheet)
            {
                kept.Add(false);
                var changed = new HashSet<string>(); foreach (var c in v.changes) changed.Add(c.slot);
                sheetTex.Add(DesignTex(v.design, 132, 150, changed));
            }
            message = sheet.Count + " variations" + (fromKept ? " from " + bases.Count + " kept" : "") + " (seed " + design.seed + ", deal " + state.roll + ", generation " + state.trail + (state.wild ? ", wild" : "") + ").";
            Repaint();
        }

        void SaveKept()
        {
            ComposeMenu.EnsureFolder(ComposeMenu.BloomFolder);
            int n = 0; string stem = ComposeUnity.Slug(kit.SheetName(design.sheet)) + "-g" + state.trail + "-d" + state.roll + "-s" + design.seed;
            for (int i = 0; i < sheet.Count; i++)
            {
                if (!kept[i]) continue;
                var d = sheet[i].design.Clone(); d.name = kit.SheetName(d.sheet) + " " + stem.Substring(stem.IndexOf("-g") + 1) + " #" + (i + 1).ToString("00");
                ComposeMenu.SaveAsset(db, d, ComposeMenu.BloomFolder + "/kept-" + stem + "-" + (i + 1).ToString("00") + ".asset", ComposeMenu.ChangeLabel(design, sheet[i]), true);
                n++;
            }
            AssetDatabase.SaveAssets();
            message = "Saved " + n + " kept variations under " + ComposeMenu.BloomFolder + " (Forge/Compose/Show Next Bloom In Specimen steps through that folder).";
        }
    }
}
