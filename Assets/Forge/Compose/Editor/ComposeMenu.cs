// Forge.Compose (editor): the menu items, and what the Compose window shares with them: finding the database, saving a design as
// an asset, showing a design in the Specimen scene, and the bloom contact sheet.
//
// Everything here runs from a menu click, with no window open:
//   Forge/Compose/Open Compose Window
//   Forge/Compose/Bloom Demo                    a built-in design (the butterfly worm as drawn), 12 variations with seed 1, saved as
//                                               assets under Assets/Forge/Generated/Compose/Bloom, a contact sheet at
//                                               <project>/Stills/compose-bloom.png and a web world file beside it
//   Forge/Compose/Show Next Bloom In Specimen   the next of those assets, swimming in the open scene
//   Forge/Compose/Show The Species Again        back to the scene's own SpecimenView
using System;
using System.Collections.Generic;
using System.IO;
using Forge.Kit;
using Forge.Specimen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Forge.Compose.EditorTools
{
    public static class ComposeMenu
    {
        public const string DatabasePath = "Assets/Forge/Generated/ForgeDatabase.asset";
        public const string ComposeFolder = "Assets/Forge/Generated/Compose";
        public const string BloomFolder = ComposeFolder + "/Bloom";
        public const string DemoSheet = "sheet-butterfly-worm";   // the sheet the web's Compose opens on
        const string NextKey = "Forge.Compose.NextBloom";

        public static ForgeDatabase FindDatabase()
        {
            var db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            if (db != null) return db;
            foreach (var guid in AssetDatabase.FindAssets("t:ForgeDatabase"))
            {
                db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(AssetDatabase.GUIDToAssetPath(guid));
                if (db != null) return db;
            }
            return null;
        }

        static ForgeDatabase NeedDatabase()
        {
            var db = FindDatabase();
            if (db == null) Debug.LogError("Forge/Compose: no ForgeDatabase asset found (expected " + DatabasePath + "). Run Forge/Import Data first.");
            else if (db.parts == null || db.parts.Count == 0) { Debug.LogError("Forge/Compose: the ForgeDatabase has no kit parts. Run Forge/Import Data."); return null; }
            return db;
        }

        public static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/'), leaf = Path.GetFileName(folder);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        /// <summary>Save a design as an asset at this path (an asset already there is rewritten in place, so references to it hold).</summary>
        public static ComposeDesignAsset SaveAsset(ForgeDatabase db, ComposeDesign d, string path, string note = "", bool kept = false)
        {
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            var a = AssetDatabase.LoadAssetAtPath<ComposeDesignAsset>(path);
            bool isNew = a == null;
            if (isNew) a = ScriptableObject.CreateInstance<ComposeDesignAsset>();
            a.note = note ?? ""; a.kept = kept;
            a.Set(d, db);
            if (isNew) AssetDatabase.CreateAsset(a, path); else EditorUtility.SetDirty(a);
            return a;
        }

        [MenuItem("Forge/Compose/Open Compose Window", priority = 80)]
        static void Open() { ComposeWindow.Open(); }

        // ---- the Specimen scene ------------------------------------------------------------------------------------------------

        /// <summary>
        /// Show a design swimming in the open scene: a ComposedCreatureView where the scene's SpecimenView stands (made if there is
        /// none), the SpecimenView switched off while it shows. asset: the saved design it came from, if any.
        /// </summary>
        public static ComposedCreatureView SendToSpecimen(ForgeDatabase db, ComposeDesign d, ComposeDesignAsset asset = null)
        {
            if (db == null || d == null) return null;
            var specimen = UnityEngine.Object.FindAnyObjectByType<SpecimenView>(FindObjectsInactive.Include);
            var view = UnityEngine.Object.FindAnyObjectByType<ComposedCreatureView>(FindObjectsInactive.Include);
            if (view == null)
            {
                var go = new GameObject("Composed Creature");
                Undo.RegisterCreatedObjectUndo(go, "Send to Specimen");
                if (specimen != null)
                {
                    go.transform.SetPositionAndRotation(specimen.transform.position, specimen.transform.rotation);
                    go.transform.localScale = specimen.transform.lossyScale;
                }
                view = go.AddComponent<ComposedCreatureView>();
                if (specimen != null)
                {
                    view.bodyLength = specimen.bodyLength; view.glow = specimen.glow; view.lineWidthCss = specimen.lineWidthCss; view.screenScale = specimen.screenScale;
                    view.coreBrightness = specimen.coreBrightness; view.pace = specimen.pace; view.cruise = specimen.cruise; view.wander = specimen.wander;
                }
            }
            Undo.RecordObject(view, "Send to Specimen");
            view.database = db; view.design = asset;
            view.gameObject.SetActive(true); view.enabled = true;
            view.Show(d);
            if (specimen != null && specimen.enabled) { Undo.RecordObject(specimen, "Send to Specimen"); specimen.enabled = false; EditorUtility.SetDirty(specimen); }
            EditorUtility.SetDirty(view);
            if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(view.gameObject.scene);
            Selection.activeGameObject = view.gameObject;
            EditorApplication.QueuePlayerLoopUpdate(); SceneView.RepaintAll();
            if (specimen == null) Debug.Log("Forge/Compose: no SpecimenView in the open scene, so the creature was put at the origin. For the camera, the black ground and the display feature, open the Specimen scene (Forge/Specimen/Create Specimen Scene) and send it again.", view);
            return view;
        }

        [MenuItem("Forge/Compose/Show The Species Again", priority = 83)]
        static void ShowSpeciesAgain()
        {
            var specimen = UnityEngine.Object.FindAnyObjectByType<SpecimenView>(FindObjectsInactive.Include);
            var view = UnityEngine.Object.FindAnyObjectByType<ComposedCreatureView>(FindObjectsInactive.Include);
            if (view != null) { Undo.RecordObject(view, "Show the species again"); view.enabled = false; EditorUtility.SetDirty(view); }
            if (specimen != null) { Undo.RecordObject(specimen, "Show the species again"); specimen.enabled = true; EditorUtility.SetDirty(specimen); }
            EditorApplication.QueuePlayerLoopUpdate(); SceneView.RepaintAll();
            Debug.Log(specimen != null ? "Forge/Compose: the scene's SpecimenView is back on." : "Forge/Compose: there is no SpecimenView in the open scene.");
        }

        // ---- the bloom demo -----------------------------------------------------------------------------------------------------

        public static ComposeDesign DemoDesign(ComposeKit kit)
        {
            string sheet = kit.HasSheet(DemoSheet) ? DemoSheet : (kit.Species.Count > 0 ? kit.Species[0] : "");
            return new ComposeDesign { sheet = sheet, name = kit.SheetName(sheet), seed = 1 };
        }

        /// <summary>What a variation changed, in a few words: "S1 P234 + L1 P405", "LENGTH +1".</summary>
        public static string ChangeLabel(ComposeDesign bas, Variation v)
        {
            var parts = new List<string>();
            foreach (var c in v.changes)
                parts.Add(c.slot == ComposeBreed.SegsLock ? "LENGTH " + (v.design.segs > 0 ? "+" : "") + v.design.segs : c.slot.ToUpperInvariant() + " " + c.id);
            return string.Join(" + ", parts.ToArray());
        }

        [MenuItem("Forge/Compose/Bloom Demo", priority = 81)]
        public static void BloomDemo()
        {
            var db = NeedDatabase(); if (db == null) return;
            var kit = ComposeUnity.Kit(db);
            var bas = DemoDesign(kit);
            if (string.IsNullOrEmpty(bas.sheet)) { Debug.LogError("Forge/Compose: the kit has no sheets to compose on."); return; }
            var st = new BreedState();
            var sheet = ComposeBreed.Sheet(kit, new[] { bas }, 12, st);

            // the assets: the base, then the twelve
            EnsureFolder(BloomFolder);
            foreach (var guid in AssetDatabase.FindAssets("t:ComposeDesignAsset", new[] { BloomFolder }))
            {
                string old = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileName(old).StartsWith("bloom-")) AssetDatabase.DeleteAsset(old);
            }
            var records = new List<JObj>();
            var baseNamed = bas.Clone(); baseNamed.name = kit.SheetName(bas.sheet) + " (as drawn)";
            SaveAsset(db, baseNamed, BloomFolder + "/bloom-00-base.asset", "the design the bloom started from");
            records.Add(baseNamed.RecordJson(kit.Place(baseNamed), ComposeUnity.Svg(db, baseNamed)));
            var log = new System.Text.StringBuilder();
            for (int i = 0; i < sheet.Count; i++)
            {
                var v = sheet[i]; string what = ChangeLabel(bas, v);
                v.design.name = kit.SheetName(bas.sheet) + " bloom " + (i + 1).ToString("00");
                SaveAsset(db, v.design, BloomFolder + "/bloom-" + (i + 1).ToString("00") + ".asset", what);
                records.Add(v.design.RecordJson(kit.Place(v.design), ComposeUnity.Svg(db, v.design)));
                log.Append("\n  ").Append((i + 1).ToString("00")).Append("  ").Append(what);
            }
            AssetDatabase.SaveAssets();

            // the contact sheet and a world file the web can import
            string stills = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Stills");
            Directory.CreateDirectory(stills);
            string png = Path.Combine(stills, "compose-bloom.png");
            var canvas = ContactSheet(db, bas, sheet, "COMPOSE BLOOM  " + bas.sheet + "  SEED " + bas.seed + "  ROLL " + st.roll);
            var tex = canvas.ToTexture();
            File.WriteAllBytes(png, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            File.WriteAllText(Path.Combine(stills, "compose-bloom.forge.json"), ComposeDesign.WorldFileJson("Compose bloom (Unity)", records));
            AssetDatabase.Refresh();
            SessionState.SetInt(NextKey, 0);
            Debug.Log("Forge/Compose Bloom Demo: " + kit.SheetName(bas.sheet) + " (" + bas.sheet + "), seed " + bas.seed + ": " + sheet.Count + " variations saved under " + BloomFolder +
                      ", contact sheet at " + png + " (" + canvas.W + " x " + canvas.H + "), web world file beside it." + log +
                      "\nNext: Forge/Compose/Show Next Bloom In Specimen.");
        }

        /// <summary>The base and its variations as one picture: five to a row, what changed drawn in amber and named under each.</summary>
        public static ComposeCanvas ContactSheet(ForgeDatabase db, ComposeDesign bas, IList<Variation> sheet, string title)
        {
            const int Tile = 320, TileH = 380, Cols = 5, Pad = 16, Head = 56;
            int n = sheet.Count + 1, rows = (n + Cols - 1) / Cols;
            var c = new ComposeCanvas(Cols * Tile + Pad * 2, Head + rows * TileH + Pad, new Color32(11, 14, 13, 255));
            var ink = new Color32(236, 232, 222, 255); var mut = new Color32(138, 138, 144, 255);
            c.Text(title, Pad, 18, 4, ink);
            for (int i = 0; i < n; i++)
            {
                int x = Pad + (i % Cols) * Tile, y = Head + (i / Cols) * TileH;
                c.Fill(x + 4, y + 4, Tile - 8, TileH - 8, ComposeThumb.Tile);
                var d = i == 0 ? bas : sheet[i - 1].design;
                var changed = new HashSet<string>();
                if (i > 0) foreach (var ch in sheet[i - 1].changes) changed.Add(ch.slot);
                ComposeThumb.Design(c, db, d, x + 4, y + 4, Tile - 8, TileH - 56, 14, changed);
                string label = i == 0 ? "00 BASE" : i.ToString("00") + " " + ChangeLabel(bas, sheet[i - 1]);
                int size = ComposeCanvas.TextWidth(label, 3) <= Tile - 24 ? 3 : 2;
                c.Text(label, x + 12, y + TileH - 40, size, i == 0 ? mut : ComposeThumb.Amber);
            }
            return c;
        }

        [MenuItem("Forge/Compose/Show Next Bloom In Specimen", priority = 82)]
        public static void ShowNextBloom()
        {
            var db = NeedDatabase(); if (db == null) return;
            var paths = new List<string>();
            if (AssetDatabase.IsValidFolder(BloomFolder))
                foreach (var guid in AssetDatabase.FindAssets("t:ComposeDesignAsset", new[] { BloomFolder })) paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            paths.Sort(string.CompareOrdinal);
            if (paths.Count == 0) { Debug.LogWarning("Forge/Compose: no bloom assets under " + BloomFolder + ". Run Forge/Compose/Bloom Demo first (or save kept variations from the Compose window)."); return; }
            int i = SessionState.GetInt(NextKey, 0) % paths.Count;
            SessionState.SetInt(NextKey, i + 1);
            var asset = AssetDatabase.LoadAssetAtPath<ComposeDesignAsset>(paths[i]);
            var d = asset != null ? asset.ToDesign() : null;
            if (d == null) { Debug.LogWarning("Forge/Compose: " + paths[i] + " is not a Compose design."); return; }
            var view = SendToSpecimen(db, d, asset);
            // build it now so the Console says what was made (the view builds on its next Update otherwise)
            string note; var sp = ComposeUnity.BuildSpecies(db, d, out note);
            Debug.Log("Forge/Compose: showing " + (i + 1) + " of " + paths.Count + ": " + asset.name + (string.IsNullOrEmpty(asset.note) ? "" : " (" + asset.note + ")") +
                      (sp != null ? ". " + note + ", " + sp.strokes.Count + " strokes." : ". NOT BUILT: " + note), view);
        }
    }
}
