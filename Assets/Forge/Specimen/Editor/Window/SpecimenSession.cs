// Forge.Specimen (Editor): what the Specimen window and the Forge/Specimen/... menu items both do. One place, so a menu command and a
// click in the window are the same action.
//
// It keeps, per species key, the look and the shape as they have been CHANGED HERE and not yet saved (the web kept these in the
// browser's localStorage and you pasted them to Claude; here Save writes the asset). The scene's SpecimenView is handed the unsaved
// look / shape as a preview (SpecimenView.SetLookPreview / SetShapePreview), so nothing is written until Save.
//
//   Save Look    Assets/Forge/Generated/Looks/<key>.asset   (LookDef), by = "zac": Forge/Import Data leaves it alone from then on
//   Save Shape   Assets/Forge/Generated/Shapes/<key>.asset  (ShapeDef, made on the first save), by = "zac"
//   Both are added to the ForgeDatabase's lists if they are not there (and put back after an import, which lists only what the
//   exported data has: Reindex()).
//
// Unsaved changes are kept across script reloads (SessionState) and are lost when the Editor is closed.
// Nothing here listens for anything from outside the Editor: every action starts from a menu item or a control in the window.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Forge.Core;
using Forge.Kit;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Forge.Specimen.EditorTools
{
    [InitializeOnLoad]
    public static class SpecimenSession
    {
        public const string DatabasePath = "Assets/Forge/Generated/ForgeDatabase.asset";
        public const string LooksFolder = "Assets/Forge/Generated/Looks";
        public const string ShapesFolder = "Assets/Forge/Generated/Shapes";
        public const string LooksJsonPath = "Assets/Forge/Data/looks.json";
        const string Zac = "zac";
        const string KeyLooks = "Forge.Specimen.mineLooks", KeyShapes = "Forge.Specimen.mineShapes", KeyUi = "Forge.Specimen.ui";

        // the looks and shapes changed here and not saved, by species key (the web's MINE)
        static readonly Dictionary<string, LookData> MineLooks = new Dictionary<string, LookData>(StringComparer.Ordinal);
        static readonly Dictionary<string, ShapeData> MineShapes = new Dictionary<string, ShapeData>(StringComparer.Ordinal);

        // ---- the Shape tab's state (shape-panel.js S) ----
        /// <summary>"extrude", "mesh" or "stages".</summary>
        public static string ShapeMode = "extrude";
        public static int Stage = 5;
        public static float Rise = 1f;
        public static bool MeshLines = true;
        public static bool Through = false;
        /// <summary>The picked part's index, or -1 for the whole creature.</summary>
        public static int Pick = -1;
        /// <summary>The Shape tab's view of the solid is on (the tab is open, or a Shape menu command was used).</summary>
        public static bool ShapeView;

        /// <summary>What the last action said (the web's status line). Empty: nothing to say.</summary>
        public static string Say = "";
        /// <summary>Goes up with every change, so the window knows to redraw.</summary>
        public static int Revision;

        static SpecimenView _view;
        static string _key = "";
        static int _famI = -1;
        static double _shapeChangedAt, _riseT0;
        static bool _shapePending, _draftShown;
        static string _pushedShape = "";
        static SpecimenEdit _edit;
        static ForgeDatabase _reindexed;
        static string _reindexedAt;
        static double _lookedAt = -10;

        static SpecimenSession()
        {
            Load();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        // ---- the view and the database ----------------------------------------------------------------------------------------

        /// <summary>The scene's SpecimenView, or null.</summary>
        public static SpecimenView View()
        {
            if (_view != null) return _view;
            // with no view in the scene, look again a few times a second rather than on every editor tick
            double now = EditorApplication.timeSinceStartup;
            if (now - _lookedAt < 0.3 && now >= _lookedAt) return null;
            _lookedAt = now;
            _view = UnityEngine.Object.FindAnyObjectByType<SpecimenView>();
            return _view;
        }

        public static ForgeDatabase Database()
        {
            var v = View();
            var db = v != null ? v.database : null;
            if (db == null) db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            // once per database and per import (an import rebuilds the lists from the exported data alone)
            if (db != null && (_reindexed != db || _reindexedAt != db.importedAt)) { _reindexed = db; _reindexedAt = db.importedAt; Reindex(db); }
            return db;
        }

        /// <summary>The key of the species on screen ("" when there is no view).</summary>
        public static string Key() { var v = View(); return v != null ? (v.ShownKey ?? "") : ""; }

        public static SpeciesData Species()
        {
            var v = View();
            if (v == null) return null;
            if (v.ShowingDirect) return v.Data;
            var db = Database();
            var def = db != null ? db.Species(v.speciesKey) : null;
            return def != null ? def.data : null;
        }

        /// <summary>
        /// The scene's SpecimenView, made if there is none. An unchanged open scene is replaced by a new Specimen scene; a scene with
        /// unsaved changes is left as it is and the Specimen is added to it. Never asks anything.
        /// </summary>
        public static SpecimenView EnsureView()
        {
            _lookedAt = -10;
            var v = View();
            if (v != null) return v;
            var active = SceneManager.GetActiveScene();
            bool fresh = !active.isDirty;
            if (fresh) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // NewScene unloads unused assets: everything is loaded after it
            var db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            if (db == null) Debug.LogWarning("Specimen: " + DatabasePath + " not found. Run Forge/Import Data first.");
            Material linesMat, coreMat;
            if (!SpecimenSceneMenu.EnsureMaterials(out linesMat, out coreMat))
                Debug.LogError("Specimen: shader Forge/CreatureLines or Forge/CreatureCore was not found. Check Assets/Forge/Render/Shaders for compile errors.");
            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Specimen Camera");
                camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
                SpecimenSceneMenu.SetUpCamera(cam);
                Undo.RegisterCreatedObjectUndo(camGo, "Specimen");
            }
            var go = new GameObject("Specimen");
            Undo.RegisterCreatedObjectUndo(go, "Specimen");
            v = go.AddComponent<SpecimenView>();
            v.database = db; v.lineMaterial = linesMat; v.coreMaterial = coreMat;
            string key = "koi";
            if (db != null && db.Species(key) == null)
                foreach (var s in db.species) if (s != null && !string.IsNullOrEmpty(s.Key)) { key = s.Key; break; }
            v.speciesKey = key;
            v.Rebuild();
            SpecimenSceneMenu.Frame(cam, v);
            EditorSceneManager.MarkSceneDirty(go.scene);
            _view = v;
            Debug.Log(fresh ? "Specimen: a new Specimen scene was made (not saved yet), showing '" + key + "'."
                            : "Specimen: the open scene has unsaved changes, so the Specimen was added to it rather than making a new scene.");
            Touch();
            return v;
        }

        /// <summary>
        /// Put back into the database's lists the looks and shapes saved here that it does not list: Forge/Import Data rebuilds the
        /// lists from the exported data alone, and a shape made here is not in that data. Only assets by "zac" are added.
        /// </summary>
        public static void Reindex(ForgeDatabase db)
        {
            if (db == null) return;
            bool changed = false;
            if (AssetDatabase.IsValidFolder(ShapesFolder))
                foreach (var guid in AssetDatabase.FindAssets("t:ShapeDef", new[] { ShapesFolder }))
                {
                    var a = AssetDatabase.LoadAssetAtPath<ShapeDef>(AssetDatabase.GUIDToAssetPath(guid));
                    if (a != null && a.IsProtected && !string.IsNullOrEmpty(a.Key) && !db.shapes.Contains(a)) { db.shapes.Add(a); changed = true; }
                }
            if (AssetDatabase.IsValidFolder(LooksFolder))
                foreach (var guid in AssetDatabase.FindAssets("t:LookDef", new[] { LooksFolder }))
                {
                    var a = AssetDatabase.LoadAssetAtPath<LookDef>(AssetDatabase.GUIDToAssetPath(guid));
                    if (a != null && a.IsProtected && !string.IsNullOrEmpty(a.Key) && !db.looks.Contains(a)) { db.looks.Add(a); changed = true; }
                }
            if (changed) { db.Invalidate(); EditorUtility.SetDirty(db); }
        }

        // ---- every editor tick: follow the view, debounce the shape, run the Inflate stage's rise ------------------------------

        static void Tick()
        {
            var v = View();
            if (v == null) { if (_key.Length > 0) { _key = ""; Touch(); } return; }
            string key = v.ShownKey ?? "";
            if (key != _key)
            {
                // another species is on screen (the window, a menu, the inspector): its own unsaved look and shape go on
                _key = key; Pick = -1; _famI = -1; Say = ""; _shapePending = false; _draftShown = false;
                PushLook(); PushShape(false); PushEdit();
                Touch();
            }
            // after a script reload the view has forgotten its previews
            LookData mine;
            if (MineLooks.TryGetValue(key, out mine) ? v.LookPreview != mine : v.LookPreview != null) PushLook();
            if (ExpectShapePreview(key) != v.HasShapePreview) { _pushedShape = ""; PushShape(false); }
            if (ShapeView ? (_edit == null || v.Edit != _edit) : v.Edit != null) PushEdit();

            double now = EditorApplication.timeSinceStartup;
            // a dragged slider asks for one quick (Light detail) build when it pauses, and the full one when it comes to rest
            if (_shapePending && now - _shapeChangedAt > 0.14) { _shapePending = false; _draftShown = true; PushShape(true); }
            else if (_draftShown && !_shapePending && now - _shapeChangedAt > 0.6) { _draftShown = false; PushShape(false); Touch(); }
            if (_riseT0 > 0 && _edit != null)
            {
                Rise = SpecimenEdit.RiseAt(now - _riseT0);
                _edit.rise = Rise;
                if (now - _riseT0 >= 1.4) _riseT0 = 0;
                EditorApplication.QueuePlayerLoopUpdate();
            }
        }

        /// <summary>True while a build is waiting or a draft is on screen (the window shows a note).</summary>
        public static bool Busy { get { var v = View(); return _shapePending || _draftShown || (v != null && v.RebuildPending); } }

        static void Touch() { Revision++; EditorApplication.QueuePlayerLoopUpdate(); SceneView.RepaintAll(); }

        // ---- species ----------------------------------------------------------------------------------------------------------

        public static void ShowSpecies(string key)
        {
            var v = View(); var db = Database();
            if (v == null || db == null || db.Species(key) == null) { Debug.LogWarning("Specimen: no species '" + key + "' to show."); return; }
            Undo.RecordObject(v, "Show species");
            v.SetSpecies(key);
            EditorUtility.SetDirty(v);
            Tick(); Touch();
        }

        public static void StepSpecies(int by)
        {
            var v = View(); var db = Database();
            if (v == null || db == null) return;
            var list = db.species; int n = list.Count, at = 0;
            for (int i = 0; i < n; i++) if (list[i] != null && list[i].Key == v.speciesKey) { at = i; break; }
            for (int k = 1; k <= n; k++)
            {
                var s = list[((at + by * k) % n + n) % n];
                if (s != null && !string.IsNullOrEmpty(s.Key)) { ShowSpecies(s.Key); return; }
            }
        }

        // ---- looks ------------------------------------------------------------------------------------------------------------

        public static LookData SavedLook(string key) { var db = Database(); var a = db != null ? db.Look(key) : null; return a != null ? a.data : null; }
        /// <summary>The look as it now stands: changed here, else saved, else null (the species has none).</summary>
        public static LookData CurrentLook(string key) { LookData l; return MineLooks.TryGetValue(key ?? "", out l) ? l : SavedLook(key); }
        public static bool LookChanged(string key) { LookData l; return MineLooks.TryGetValue(key ?? "", out l) && !ForgeEdit.SameLook(l, SavedLook(key)); }
        public static bool ShapeChanged(string key)
        {
            ShapeData s;
            if (!MineShapes.TryGetValue(key ?? "", out s)) return false;
            var saved = SavedShape(key);
            return saved != null ? !ForgeEdit.SameShape(s, saved) : !ForgeEdit.IsEmpty(s);
        }

        /// <summary>Change the look of the species on screen (the web's change()): on a copy, kept here until Save; shown at once.</summary>
        public static void EditLook(Action<LookData> fn, string say = "")
        {
            var v = View(); string key = Key();
            if (v == null || key.Length == 0) return;
            var sp = Species();
            var l = ForgeEdit.Clone(CurrentLook(key)) ?? ForgeEdit.StarterLook(key, sp != null ? sp.name : "", sp != null ? sp.order : "", sp != null ? sp.family : "");
            fn(l);
            MineLooks[key] = l;
            // a material needs the solid to be seen on (the web switches Core to Solid), and the look to be worn
            if ((l.material ?? "own") != "own" && (!v.core || !v.wearLook))
            {
                Undo.RecordObject(v, "Specimen look");
                v.core = true; v.wearLook = true;
                EditorUtility.SetDirty(v);
            }
            Say = say; Store();
            PushLook(); Touch();
        }

        static void PushLook()
        {
            var v = View(); if (v == null) return;
            LookData l;
            v.SetLookPreview(MineLooks.TryGetValue(v.ShownKey ?? "", out l) ? l : null);
            EditorApplication.QueuePlayerLoopUpdate();
        }

        public static void SetMaterial(string material) { EditLook(l => ForgeEdit.SetMaterial(l, material)); }
        public static void NextMaterial() { var l = CurrentLook(Key()); string m = ForgeEdit.NextOf(ForgeEdit.PortedMaterials, l != null ? l.material : "own"); EditLook(x => ForgeEdit.SetMaterial(x, m), "Material: " + m); }
        public static void SetPattern(string pattern) { EditLook(l => ForgeEdit.SetPattern(l, pattern)); }
        public static void SetLookValue(string field, float value) { EditLook(l => ForgeEdit.SetLookValue(l, field, value)); }
        public static void SetColour(int i, string hex) { EditLook(l => ForgeEdit.SetColour(l, i, hex)); }
        public static void ShuffleVeins() { double roll = UnityEngine.Random.value; EditLook(l => ForgeEdit.ShuffleVeins(l, roll), "New veins"); }

        /// <summary>One palette a family: its first species' saved colours (Specimen.html FAMS).</summary>
        public static List<KeyValuePair<string, string[]>> FamilyPalettes()
        {
            var r = new List<KeyValuePair<string, string[]>>(); var seen = new HashSet<string>();
            var db = Database(); if (db == null) return r;
            foreach (var s in db.species)
            {
                if (s == null || s.data == null) continue;
                var l = SavedLook(s.Key);
                if (l == null || l.colors == null || l.colors.Length < 5) continue;
                string fam = string.IsNullOrEmpty(s.data.family) ? s.Key : s.data.family;
                if (seen.Add(fam)) r.Add(new KeyValuePair<string, string[]>(fam, l.colors));
            }
            return r;
        }

        /// <summary>Try the next (or previous) family's five colours on this creature. Not saved until Save.</summary>
        public static void TryFamilyColours(int by)
        {
            var fams = FamilyPalettes();
            if (fams.Count == 0) { Say = "No saved looks to borrow colours from"; Touch(); return; }
            _famI = ((_famI + by) % fams.Count + fams.Count) % fams.Count;
            var f = fams[_famI];
            EditLook(l => ForgeEdit.SetColours(l, f.Value), "Trying " + f.Key + " colours");
        }

        /// <summary>Back to the look as it was last saved (what was changed here is dropped).</summary>
        public static void ResetLook()
        {
            string key = Key(); if (key.Length == 0) return;
            MineLooks.Remove(key); _famI = -1; Store();
            Say = "Back to its saved look";
            PushLook(); Touch();
        }

        /// <summary>Write the look to its LookDef asset (made if the species has none), by = "zac".</summary>
        public static bool SaveLook()
        {
            string key = Key(); var db = Database();
            if (key.Length == 0 || db == null) { Debug.LogWarning("Specimen: nothing to save (no SpecimenView, or no ForgeDatabase)."); return false; }
            var l = CurrentLook(key);
            if (l == null) { Say = "This species has no look to save"; Touch(); return false; }
            var data = ForgeEdit.Stamped(l, Zac);
            data.key = key;
            var asset = db.Look(key);
            if (asset == null)
            {
                EnsureFolder(LooksFolder);
                string path = LooksFolder + "/" + Safe(key) + ".asset";
                asset = AssetDatabase.LoadAssetAtPath<LookDef>(path);
                if (asset == null) { asset = ScriptableObject.CreateInstance<LookDef>(); asset.data = data; asset.by = Zac; AssetDatabase.CreateAsset(asset, path); }
                if (!db.looks.Contains(asset)) { db.looks.Add(asset); db.Invalidate(); EditorUtility.SetDirty(db); }
            }
            Undo.RecordObject(asset, "Save look");
            asset.data = data; asset.by = Zac; asset.dataVersion = ForgeDataVersion.Current;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            MineLooks.Remove(key); Store();
            Say = "Look saved to " + AssetDatabase.GetAssetPath(asset);
            Debug.Log("Specimen: " + Say + " (by zac: Forge/Import Data will not overwrite it).", asset);
            PushLook(); Touch();
            return true;
        }

        /// <summary>Read this species' look again from the exported data (Assets/Forge/Data/looks.json) into its asset, as the importer would.</summary>
        public static bool RevertLookToImported()
        {
            string key = Key(); var db = Database();
            if (key.Length == 0 || db == null) return false;
            LookData found = null; int version = ForgeDataVersion.Current;
            try
            {
                if (File.Exists(LooksJsonPath))
                {
                    var file = JsonUtility.FromJson<LooksFile>(File.ReadAllText(LooksJsonPath));
                    if (file != null && file.looks != null) { version = file.version; foreach (var x in file.looks) if (x != null && x.key == key) { found = x; break; } }
                }
            }
            catch (Exception e) { Debug.LogException(e); }
            if (found == null) { Say = "The exported data has no look for '" + key + "'"; Debug.LogWarning("Specimen: " + Say + " (" + LooksJsonPath + ")."); Touch(); return false; }
            var asset = db.Look(key);
            if (asset == null) { MineLooks[key] = found; Store(); Say = "The imported look is on (not saved: this species has no look asset yet)"; PushLook(); Touch(); return true; }
            Undo.RecordObject(asset, "Revert look to imported");
            asset.data = found; asset.by = string.IsNullOrEmpty(found.by) ? "import" : found.by; asset.importedFrom = LooksJsonPath; asset.dataVersion = version;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            MineLooks.Remove(key); Store();
            Say = "Look read again from " + LooksJsonPath;
            PushLook(); Touch();
            return true;
        }

        /// <summary>Every look as it now stands, as the text packages/kit/data/creature-looks.json takes (the web's Copy all).</summary>
        public static string AllLooksJson()
        {
            var db = Database(); var sb = new StringBuilder("{");
            if (db != null)
            {
                bool first = true;
                foreach (var s in db.species)
                {
                    if (s == null) continue;
                    var l = CurrentLook(s.Key); if (l == null) continue;
                    var c = ForgeEdit.Clone(l);
                    if (MineLooks.ContainsKey(s.Key)) c.by = Zac; else if (string.IsNullOrEmpty(c.by)) c.by = "claude";
                    if (!first) sb.Append(",\n "); first = false;
                    sb.Append('"').Append(s.Key).Append("\": ").Append(ForgeEdit.LookToWebJson(c, true));
                }
            }
            return sb.Append("}").ToString();
        }

        // ---- shapes -----------------------------------------------------------------------------------------------------------

        static ShapeData Defaults() { var db = Database(); return db != null && db.shapeDefaults != null && !string.IsNullOrEmpty(db.shapeDefaults.mode) ? db.shapeDefaults : ForgeEdit.ShapeDefaults(); }
        public static ShapeData SavedShape(string key) { var db = Database(); var a = db != null ? db.Shape(key) : null; return a != null ? a.data : null; }
        /// <summary>The shape as it now stands: changed here, else saved, else null (the tank's defaults).</summary>
        public static ShapeData CurrentShape(string key) { ShapeData s; return MineShapes.TryGetValue(key ?? "", out s) ? s : SavedShape(key); }

        public static string PartName(int pick)
        {
            var sp = Species();
            return sp != null && pick >= 0 && pick < sp.parts.Count ? sp.parts[pick].id : null;
        }
        /// <summary>The picked part's name, or null for the whole creature.</summary>
        public static string PickedName() { return PartName(Pick); }

        /// <summary>Change the shape of the creature, or of the picked part (shape-panel.js change()). The build follows when the dial rests.</summary>
        public static void EditShape(Action<ShapeData, string> fn, string say = "", bool now = false)
        {
            var v = View(); string key = Key();
            if (v == null || key.Length == 0) return;
            var sp = Species();
            var s = ForgeEdit.Clone(CurrentShape(key)) ?? ForgeEdit.NewShape(Defaults(), key, sp != null ? sp.name : "");
            fn(s, PickedName());
            MineShapes[key] = s;
            Say = say; Store();
            if (now) { _shapePending = false; _draftShown = false; PushShape(false); }
            else { _shapePending = true; _shapeChangedAt = EditorApplication.timeSinceStartup; }
            Touch();
        }

        /// <summary>A dial was let go: build in full now rather than after the pause.</summary>
        public static void CommitShape()
        {
            if (!_shapePending && !_draftShown) return;
            _shapePending = false; _draftShown = false;
            PushShape(false); Touch();
        }

        static bool StageStrips() { return ShapeView && ShapeMode == "stages" && Stage <= 3; }
        static bool ExpectShapePreview(string key) { return MineShapes.ContainsKey(key ?? "") || StageStrips(); }

        // hand the view the shape it must build from (or nothing: its own). Skipped when it is what the view already has.
        static void PushShape(bool draft)
        {
            var v = View(); if (v == null) return;
            string key = v.ShownKey ?? "";
            ShapeData mine; bool has = MineShapes.TryGetValue(key, out mine);
            bool strip = StageStrips();
            if (!has && !strip)
            {
                if (_pushedShape != "-" + key) { _pushedShape = "-" + key; v.ClearShapePreview(); EditorApplication.QueuePlayerLoopUpdate(); }
                return;
            }
            var shape = has ? mine : (SavedShape(key) ?? ForgeEdit.NewShape(Defaults(), key, ""));
            // a stage before Creases is built without its inner detail
            if (strip) shape = ForgeEdit.ForStage(shape, Stage);
            string sig = key + (draft ? "~" : "=") + ForgeEdit.ShapeToWebJson(shape, false);
            if (sig == _pushedShape && v.HasShapePreview) return;
            _pushedShape = sig;
            v.SetShapePreview(shape, draft);
            EditorApplication.QueuePlayerLoopUpdate();
        }

        static void PushEdit()
        {
            var v = View(); if (v == null) return;
            if (!ShapeView) { _edit = null; v.SetEdit(null); }
            else
            {
                var sp = Species();
                if (sp != null && Pick >= sp.parts.Count) Pick = -1;
                _edit = SpecimenEdit.For(ShapeMode, Stage, Rise, MeshLines, Pick, Through);
                v.SetEdit(_edit);
            }
            EditorApplication.QueuePlayerLoopUpdate();
        }

        /// <summary>The Shape tab was opened or left (or a Shape menu command wants its view of the solid).</summary>
        public static void SetShapeView(bool on)
        {
            if (ShapeView == on) return;
            ShapeView = on;
            if (on && ShapeMode == "stages") StartStage(Stage);
            PushShape(false); PushEdit(); StoreUi(); Touch();
        }

        public static void SetShapeMode(string mode)
        {
            ShapeMode = mode; ShapeView = true; Say = "";
            if (mode == "stages") StartStage(Stage);
            PushShape(false); PushEdit(); StoreUi(); Touch();
        }

        static void StartStage(int n)
        {
            Stage = Mathf.Clamp(n, 1, 5);
            Rise = Stage <= 2 ? 0f : 1f;
            // Inflate rises from flat over 1.4 s
            if (Stage == 3) { Rise = 0f; _riseT0 = EditorApplication.timeSinceStartup; } else _riseT0 = 0;
            Say = ForgeEdit.StageNotes[Stage - 1];
        }

        public static void SetStage(int n)
        {
            ShapeMode = "stages"; ShapeView = true;
            StartStage(n);
            PushShape(false); PushEdit(); StoreUi(); Touch();
        }

        public static void NextStage() { SetStage(ShapeMode == "stages" ? (Stage % 5) + 1 : 1); }

        public static void SetRise(float rise)
        {
            Rise = Mathf.Clamp01(rise); _riseT0 = 0;
            if (_edit != null) _edit.rise = Stage == 2 ? 0f : Rise;
            EditorApplication.QueuePlayerLoopUpdate();
        }

        /// <summary>The Inflate stage's rise, finished now (before a still is taken) and a waiting build done in full.</summary>
        public static void Settle()
        {
            if (_riseT0 > 0) { _riseT0 = 0; Rise = 1f; if (_edit != null) _edit.rise = 1f; Revision++; }
            CommitShape();
        }

        public static void SetMeshLines(bool on) { MeshLines = on; PushEdit(); StoreUi(); Touch(); }
        public static void SetThrough(bool on) { Through = on; PushEdit(); StoreUi(); Touch(); }

        public static void SetPick(int part)
        {
            var sp = Species();
            Pick = sp != null && part >= 0 && part < sp.parts.Count ? part : -1;
            Say = "";
            PushEdit(); Touch();
        }

        public static void StepPick(int by)
        {
            var sp = Species(); if (sp == null) return;
            int n = sp.parts.Count;
            // ... last part, whole creature, first part ... (shape-panel.js prev / next)
            int at = Pick + by;
            SetPick(at < -1 ? n - 1 : at >= n ? -1 : at);
        }

        public static void SetMethod(string method) { EditShape((s, part) => ForgeEdit.SetShapeMethod(s, part, method), "", true); }

        public static void NextMethod()
        {
            string part = PickedName();
            string cur = ForgeEdit.ShapeMethod(CurrentShape(Key()), part);
            if (cur.Length == 0) cur = ForgeEdit.ShapeMethod(CurrentShape(Key()), null);
            string next = ForgeEdit.NextOf(ForgeEdit.Methods, cur);
            int i = Array.IndexOf(ForgeEdit.Methods, next);
            EditShape((s, p) => { if (ForgeEdit.ShapeMethod(s, p) != next) ForgeEdit.SetShapeMethod(s, p, next); }, "Method: " + ForgeEdit.MethodNames[i], true);
        }

        public static void SetShapeValue(string field, float value)
        {
            float v = ForgeEdit.Snap(ForgeEdit.Amount(field), value);
            EditShape((s, part) => ForgeEdit.SetShapeValue(s, part, field, v));
        }

        /// <summary>Thicker or thinner by a tenth, built at once (the menu commands).</summary>
        public static void Thicken(float by)
        {
            float cur = ForgeEdit.ShapeValue(CurrentShape(Key()), PickedName(), "thick");
            float v = ForgeEdit.Snap(ForgeEdit.Amount("thick"), cur + by);
            EditShape((s, part) => ForgeEdit.SetShapeValue(s, part, "thick", v), "Thickness " + Mathf.RoundToInt(v * 100f) + "%", true);
        }

        public static void SetMakeAs(string make) { EditShape((s, part) => ForgeEdit.SetMakeAs(s, part, make), "", true); }
        public static void SetWingsSolid(bool solid) { EditShape((s, part) => ForgeEdit.SetWings(s, solid), "", true); }

        /// <summary>Reset: the picked part follows the creature again; with no part picked, back to the saved shape (or the defaults).</summary>
        public static void ResetShape()
        {
            string key = Key(); if (key.Length == 0) return;
            string part = PickedName();
            if (part != null)
            {
                var s = ForgeEdit.Clone(CurrentShape(key));
                if (s != null) { ForgeEdit.ResetPart(s, part); MineShapes[key] = s; }
                Say = "This part follows the creature again";
            }
            else
            {
                MineShapes.Remove(key);
                Say = SavedShape(key) != null ? "Back to its saved shape" : "Back to the defaults";
            }
            Store(); _shapePending = false; _draftShown = false;
            PushShape(false); Touch();
        }

        /// <summary>Write the shape to Assets/Forge/Generated/Shapes/&lt;key&gt;.asset (made on the first save), by = "zac".</summary>
        public static bool SaveShape()
        {
            string key = Key(); var db = Database();
            if (key.Length == 0 || db == null) { Debug.LogWarning("Specimen: nothing to save (no SpecimenView, or no ForgeDatabase)."); return false; }
            var sp = Species();
            var s = ForgeEdit.Clone(CurrentShape(key)) ?? ForgeEdit.NewShape(Defaults(), key, sp != null ? sp.name : "");
            s.key = key; s.by = Zac;
            if (string.IsNullOrEmpty(s.name) && sp != null) s.name = sp.name;
            var asset = db.Shape(key);
            if (asset == null)
            {
                EnsureFolder(ShapesFolder);
                string path = ShapesFolder + "/" + Safe(key) + ".asset";
                asset = AssetDatabase.LoadAssetAtPath<ShapeDef>(path);
                if (asset == null) { asset = ScriptableObject.CreateInstance<ShapeDef>(); asset.data = s; asset.by = Zac; AssetDatabase.CreateAsset(asset, path); }
                if (!db.shapes.Contains(asset)) { db.shapes.Add(asset); db.Invalidate(); EditorUtility.SetDirty(db); }
            }
            Undo.RecordObject(asset, "Save shape");
            asset.data = s; asset.by = Zac; asset.dataVersion = ForgeDataVersion.Current;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            MineShapes.Remove(key); Store();
            Say = "Shape saved to " + AssetDatabase.GetAssetPath(asset);
            Debug.Log("Specimen: " + Say + " (by zac: Forge/Import Data will not overwrite it).", asset);
            _pushedShape = ""; PushShape(false); Touch();
            return true;
        }

        /// <summary>Every shape as it now stands, as the text packages/kit/data/creature-shapes.json takes (the web's Copy all).</summary>
        public static string AllShapesJson()
        {
            var db = Database(); var sb = new StringBuilder("{");
            if (db != null)
            {
                bool first = true;
                foreach (var sp in db.species)
                {
                    if (sp == null) continue;
                    var s = CurrentShape(sp.Key); if (s == null || ForgeEdit.IsEmpty(s)) continue;
                    var c = ForgeEdit.Clone(s);
                    if (string.IsNullOrEmpty(c.name) && sp.data != null) c.name = sp.data.name;
                    if (MineShapes.ContainsKey(sp.Key)) c.by = Zac; else if (string.IsNullOrEmpty(c.by)) c.by = "claude";
                    if (!first) sb.Append(",\n "); first = false;
                    sb.Append('"').Append(sp.Key).Append("\": ").Append(ForgeEdit.ShapeToWebJson(c, true));
                }
            }
            return sb.Append("}").ToString();
        }

        // ---- view -------------------------------------------------------------------------------------------------------------

        /// <summary>Change a serialized setting of the SpecimenView (with undo).</summary>
        public static void SetView(string undoName, Action<SpecimenView> fn)
        {
            var v = View(); if (v == null) return;
            Undo.RecordObject(v, undoName);
            fn(v);
            EditorUtility.SetDirty(v);
            Touch();
        }

        public static void ToggleCore()
        {
            SetView("Specimen core", v => v.core = !v.core);
            var x = View();
            if (x != null) Say = (x.core ? "Core: Solid" : "Core: Lines") + (ShapeView ? " (the Shape view shows the solids whatever this says: Forge/Specimen/Shape/Leave Shape View)" : "");
        }
        public static void ToggleOrbit() { SetView("Specimen orbit", v => v.orbit = !v.orbit); var x = View(); if (x != null) Say = x.orbit ? "Orbit on" : "Orbit off"; }

        /// <summary>Reset view: the orbit's turn undone and stopped, and the camera back where the Specimen page puts it.</summary>
        public static void ResetView()
        {
            SetView("Specimen reset view", v => { v.orbit = false; v.OrbitYaw = 0f; });
            var x = View();
            if (x != null && Camera.main != null) SpecimenSceneMenu.Frame(Camera.main, x);
            Say = "View reset";
        }

        // ---- keeping unsaved changes across script reloads --------------------------------------------------------------------

        static void Store()
        {
            var sb = new StringBuilder("{"); bool first = true;
            foreach (var kv in MineLooks) { if (!first) sb.Append(','); first = false; sb.Append(Quote(kv.Key)).Append(':').Append(ForgeEdit.LookToWebJson(kv.Value, true)); }
            SessionState.SetString(KeyLooks, sb.Append('}').ToString());
            sb = new StringBuilder("{"); first = true;
            foreach (var kv in MineShapes) { if (!first) sb.Append(','); first = false; sb.Append(Quote(kv.Key)).Append(':').Append(ForgeEdit.ShapeToWebJson(kv.Value, true)); }
            SessionState.SetString(KeyShapes, sb.Append('}').ToString());
        }

        static void StoreUi() { SessionState.SetString(KeyUi, ShapeMode + "|" + Stage + "|" + (MeshLines ? 1 : 0) + "|" + (Through ? 1 : 0) + "|" + (ShapeView ? 1 : 0)); }

        static void Load()
        {
            try
            {
                JsonNode n; string err;
                if (ForgeJson.TryParse(SessionState.GetString(KeyLooks, "{}"), out n, out err))
                    foreach (var k in n.Keys) MineLooks[k] = ForgeEdit.LookFromWebNode(k, n[k]);
                if (ForgeJson.TryParse(SessionState.GetString(KeyShapes, "{}"), out n, out err))
                    foreach (var k in n.Keys) MineShapes[k] = ForgeEdit.ShapeFromWebNode(k, n[k], ForgeEdit.ShapeDefaults());
                var ui = SessionState.GetString(KeyUi, "").Split('|');
                if (ui.Length >= 5)
                {
                    ShapeMode = ui[0] == "mesh" || ui[0] == "stages" ? ui[0] : "extrude";
                    int st; if (int.TryParse(ui[1], out st)) Stage = Mathf.Clamp(st, 1, 5);
                    MeshLines = ui[2] == "1"; Through = ui[3] == "1"; ShapeView = ui[4] == "1";
                    Rise = Stage <= 2 ? 0f : 1f;
                }
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        static string Quote(string s) { return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }

        static string Safe(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in name ?? "") sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.' ? c : '_');
            return sb.Length > 0 ? sb.ToString() : "unnamed";
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
