// Forge.Editor: Forge/Import Data. Reads the JSON that tools/unity-export/export.mjs wrote into Assets/Forge/Data and creates or updates
// the assets under Assets/Forge/Generated:
//
//   Generated/Parts/<sheet>/<part id>.asset   KitPart        (kit/parts/<sheet>.json)
//   Generated/Species/<key>.asset             SpeciesDef     (species/<key>.json)
//   Generated/Looks/<key>.asset               LookDef        (looks.json)
//   Generated/Shapes/<key>.asset              ShapeDef       (shapes.json)
//   Generated/ForgeDatabase.asset             ForgeDatabase  (indexes the above; holds taxonomy, catalogue, recipes, food web)
//
// Rules:
//   - an asset whose `by` is "zac" is never overwritten (it is still indexed in the database, as it is)
//   - an asset whose data has not changed is not touched (no needless diffs)
//   - a file whose "version" is not the one this code reads is skipped, with a warning
//   - nothing is deleted: assets no longer in the data are listed in the log, and left out of the database
// Only a person running the menu item starts an import; nothing here watches files or takes commands from elsewhere.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Forge.Kit;
using UnityEditor;
using UnityEngine;

namespace Forge.Editor
{
    public static class ForgeImporter
    {
        public const string DataFolder = "Assets/Forge/Data";
        public const string OutFolder = "Assets/Forge/Generated";
        const string ByImport = "import";
        const int MaxWarningsShown = 60;

        public sealed class Report
        {
            public int created, updated, unchanged, kept, skippedFiles, wrongType;
            public readonly List<string> warnings = new List<string>();
            public readonly List<string> keptPaths = new List<string>();
            public readonly List<string> stale = new List<string>();
            public void Warn(string w) { warnings.Add(w); }

            public string Summary()
            {
                var sb = new StringBuilder();
                sb.Append("Forge import: ").Append(created).Append(" created, ").Append(updated).Append(" updated, ").Append(unchanged).Append(" unchanged, ")
                  .Append(kept).Append(" kept (by zac)");
                if (wrongType > 0) sb.Append(", ").Append(wrongType).Append(" skipped (another kind of asset at the path)");
                if (skippedFiles > 0) sb.Append(", ").Append(skippedFiles).Append(" files skipped");
                if (stale.Count > 0) sb.Append(", ").Append(stale.Count).Append(" assets no longer in the data (left in place)");
                if (warnings.Count > 0) sb.Append(", ").Append(warnings.Count).Append(" warnings");
                return sb.ToString();
            }

            public string Details()
            {
                var sb = new StringBuilder();
                if (keptPaths.Count > 0) { sb.AppendLine("Kept (by zac):"); foreach (var p in keptPaths) sb.Append("  ").AppendLine(p); }
                if (stale.Count > 0) { sb.AppendLine("No longer in the data (not deleted, not indexed):"); foreach (var p in stale) sb.Append("  ").AppendLine(p); }
                if (warnings.Count > 0)
                {
                    sb.AppendLine("Warnings:");
                    for (int i = 0; i < warnings.Count && i < MaxWarningsShown; i++) sb.Append("  ").AppendLine(warnings[i]);
                    if (warnings.Count > MaxWarningsShown) sb.Append("  ... and ").Append(warnings.Count - MaxWarningsShown).AppendLine(" more");
                }
                return sb.ToString();
            }
        }

        [MenuItem("Forge/Import Data", priority = 100)]
        static void ImportMenu()
        {
            Report r;
            try { r = Import(DataFolder, OutFolder); }
            catch (Exception e) { Debug.LogException(e); return; }
            string details = r.Details();
            if (r.warnings.Count > 0) Debug.LogWarning(r.Summary() + "\n" + details);
            else Debug.Log(r.Summary() + (details.Length > 0 ? "\n" + details : ""));
        }

        [MenuItem("Forge/Import Data", true)]
        static bool ImportMenuValid() { return Directory.Exists(DataFolder) && !EditorApplication.isPlayingOrWillChangePlaymode; }

        /// <summary>Import everything under dataFolder into outFolder (both project-relative, "Assets/...").</summary>
        public static Report Import(string dataFolder, string outFolder)
        {
            var r = new Report();
            if (!Directory.Exists(dataFolder)) throw new DirectoryNotFoundException("No exported data at " + dataFolder + ": run tools/unity-export/export.mjs first.");

            // read and check every file first, so a bad export changes nothing
            var manifest = ReadFile<ManifestFile>(Path.Combine(dataFolder, "manifest.json"), "manifest", r, false);
            var partFiles = new List<KeyValuePair<string, KitPartsFile>>();
            foreach (var f in Files(Path.Combine(dataFolder, "kit/parts")))
            { var x = ReadFile<KitPartsFile>(f, "kit-parts", r, true); if (x != null) partFiles.Add(new KeyValuePair<string, KitPartsFile>(f, x)); }
            var speciesFiles = new List<KeyValuePair<string, SpeciesData>>();
            foreach (var f in Files(Path.Combine(dataFolder, "species")))
            { var x = ReadFile<SpeciesData>(f, "species", r, true); if (x != null) speciesFiles.Add(new KeyValuePair<string, SpeciesData>(f, x)); }
            string looksPath = Path.Combine(dataFolder, "looks.json"), shapesPath = Path.Combine(dataFolder, "shapes.json");
            var looks = ReadFile<LooksFile>(looksPath, "looks", r, true);
            var shapes = ReadFile<ShapesFile>(shapesPath, "shapes", r, true);
            var taxonomy = ReadFile<TaxonomyFile>(Path.Combine(dataFolder, "taxonomy.json"), "taxonomy", r, true);
            var catalog = ReadFile<CatalogFile>(Path.Combine(dataFolder, "catalog.json"), "catalog", r, true);
            var kitCreatures = ReadFile<KitCreaturesFile>(Path.Combine(dataFolder, "kit/kit-creatures.json"), "kit-creatures", r, true);
            var kitPlants = ReadFile<KitPlantsFile>(Path.Combine(dataFolder, "kit/kit-plants.json"), "kit-plants", r, true);
            var mechSlots = ReadFile<MechSlotsFile>(Path.Combine(dataFolder, "kit/mech-slots.json"), "mech-slots", r, true);
            var foodWeb = ReadFile<FoodWebFile>(Path.Combine(dataFolder, "ecology/foodweb.json"), "foodweb", r, true);

            Validate(partFiles, speciesFiles, looks, kitCreatures, kitPlants, mechSlots, catalog, foodWeb, r);

            // folders first: creating them inside an asset-editing batch is unreliable
            EnsureFolder(outFolder);
            foreach (var pf in partFiles) EnsureFolder(outFolder + "/Parts/" + Safe(pf.Value.sheet));
            EnsureFolder(outFolder + "/Species"); EnsureFolder(outFolder + "/Looks"); EnsureFolder(outFolder + "/Shapes");

            var partAssets = new List<KitPart>(); var speciesAssets = new List<SpeciesDef>(); var lookAssets = new List<LookDef>(); var shapeAssets = new List<ShapeDef>();
            var touched = new HashSet<string>(StringComparer.Ordinal);
            int total = 0, done = 0;
            foreach (var pf in partFiles) total += pf.Value.parts.Count;
            total += speciesFiles.Count + (looks != null ? looks.looks.Count : 0) + (shapes != null ? shapes.shapes.Count : 0);

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var pf in partFiles)
                {
                    string from = Rel(pf.Key), dir = outFolder + "/Parts/" + Safe(pf.Value.sheet);
                    foreach (var p in pf.Value.parts)
                    {
                        if ((++done & 31) == 0) EditorUtility.DisplayProgressBar("Forge import", "Parts: " + p.id, done / (float)Math.Max(1, total));
                        string path = dir + "/" + Safe(p.id) + ".asset"; touched.Add(path);
                        var a = Upsert<KitPart>(path, r, x => JsonUtility.ToJson(x.data), x => { x.data = p; x.by = ByImport; x.importedFrom = from; x.dataVersion = pf.Value.version; }, JsonUtility.ToJson(p));
                        if (a != null) partAssets.Add(a);
                    }
                }
                foreach (var sf in speciesFiles)
                {
                    var s = sf.Value; done++;
                    EditorUtility.DisplayProgressBar("Forge import", "Species: " + s.key, done / (float)Math.Max(1, total));
                    string path = outFolder + "/Species/" + Safe(s.key) + ".asset"; touched.Add(path);
                    string from = Rel(sf.Key);
                    var a = Upsert<SpeciesDef>(path, r, x => JsonUtility.ToJson(x.data), x => { x.data = s; x.by = ByImport; x.importedFrom = from; x.dataVersion = s.version; }, JsonUtility.ToJson(s));
                    if (a != null) speciesAssets.Add(a);
                }
                if (looks != null)
                {
                    string from = Rel(looksPath);
                    foreach (var l in looks.looks)
                    {
                        done++;
                        string path = outFolder + "/Looks/" + Safe(l.key) + ".asset"; touched.Add(path);
                        var a = Upsert<LookDef>(path, r, x => JsonUtility.ToJson(x.data), x => { x.data = l; x.by = string.IsNullOrEmpty(l.by) ? ByImport : l.by; x.importedFrom = from; x.dataVersion = looks.version; }, JsonUtility.ToJson(l));
                        if (a != null) lookAssets.Add(a);
                    }
                }
                if (shapes != null)
                {
                    string from = Rel(shapesPath);
                    foreach (var s in shapes.shapes)
                    {
                        done++;
                        string path = outFolder + "/Shapes/" + Safe(s.key) + ".asset"; touched.Add(path);
                        var a = Upsert<ShapeDef>(path, r, x => JsonUtility.ToJson(x.data), x => { x.data = s; x.by = string.IsNullOrEmpty(s.by) ? ByImport : s.by; x.importedFrom = from; x.dataVersion = shapes.version; }, JsonUtility.ToJson(s));
                        if (a != null) shapeAssets.Add(a);
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                EditorUtility.ClearProgressBar();
            }
            AssetDatabase.SaveAssets();

            // the index (not a ForgeAsset: it is rebuilt on every import)
            string dbPath = outFolder + "/ForgeDatabase.asset";
            var existing = AssetDatabase.LoadMainAssetAtPath(dbPath);
            ForgeDatabase db = existing as ForgeDatabase;
            if (existing != null && db == null) { r.wrongType++; r.Warn(dbPath + " is another kind of asset: the database was not written"); }
            else
            {
                bool isNew = db == null;
                if (isNew) db = ScriptableObject.CreateInstance<ForgeDatabase>();
                db.dataVersion = ForgeDataVersion.Current;
                db.generated = manifest != null ? manifest.generated : "";
                db.importedAt = DateTime.UtcNow.ToString("o");
                db.parts = partAssets; db.species = speciesAssets; db.looks = lookAssets; db.shapes = shapeAssets;
                if (looks != null) db.lookDefaults = looks.defaults;
                if (shapes != null) db.shapeDefaults = shapes.defaults;
                if (taxonomy != null) db.taxonomy = taxonomy;
                if (catalog != null) db.catalog = catalog;
                if (kitCreatures != null) db.kitCreatures = kitCreatures;
                if (kitPlants != null) db.kitPlants = kitPlants;
                if (mechSlots != null) db.mechSlots = mechSlots;
                if (foodWeb != null) db.foodWeb = foodWeb;
                db.Invalidate();
                if (isNew) AssetDatabase.CreateAsset(db, dbPath); else EditorUtility.SetDirty(db);
                AssetDatabase.SaveAssets();
            }

            // assets in the generated folders that this data no longer has
            foreach (var t in new[] { "KitPart", "SpeciesDef", "LookDef", "ShapeDef" })
                foreach (var guid in AssetDatabase.FindAssets("t:" + t, new[] { outFolder }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    if (!touched.Contains(p)) r.stale.Add(p);
                }
            return r;
        }

        // ---- one asset: create, update, or leave alone ----
        static T Upsert<T>(string path, Report r, Func<T, string> currentJson, Action<T> fill, string incomingJson) where T : ForgeAsset
        {
            var existing = AssetDatabase.LoadMainAssetAtPath(path);
            if (existing != null && !(existing is T))
            {
                r.wrongType++; r.Warn(path + " is a " + existing.GetType().Name + ", not a " + typeof(T).Name + ": left alone");
                return null;
            }
            var asset = existing as T;
            if (asset != null && asset.IsProtected) { r.kept++; r.keptPaths.Add(path); return asset; }
            if (asset != null)
            {
                string before = currentJson(asset);
                if (before == incomingJson && asset.dataVersion == ForgeDataVersion.Current) { r.unchanged++; return asset; }
                fill(asset);
                EditorUtility.SetDirty(asset);
                r.updated++;
                return asset;
            }
            asset = ScriptableObject.CreateInstance<T>();
            fill(asset);
            AssetDatabase.CreateAsset(asset, path);
            r.created++;
            return asset;
        }

        // ---- reading ----
        static T ReadFile<T>(string path, string kind, Report r, bool required) where T : ForgeFile
        {
            if (!File.Exists(path))
            {
                if (required) { r.skippedFiles++; r.Warn("missing " + Rel(path)); }
                return null;
            }
            string text;
            try { text = File.ReadAllText(path, Encoding.UTF8); }
            catch (Exception e) { r.skippedFiles++; r.Warn("cannot read " + Rel(path) + ": " + e.Message); return null; }
            ForgeFile head;
            try { head = JsonUtility.FromJson<ForgeFile>(text); }
            catch (Exception e) { r.skippedFiles++; r.Warn(Rel(path) + " is not valid JSON: " + e.Message); return null; }
            if (head == null || head.version != ForgeDataVersion.Current)
            {
                r.skippedFiles++; r.Warn(Rel(path) + ": schema version " + (head != null ? head.version.ToString() : "?") + ", this importer reads " + ForgeDataVersion.Current);
                return null;
            }
            if (head.kind != kind) { r.skippedFiles++; r.Warn(Rel(path) + ": kind \"" + head.kind + "\", expected \"" + kind + "\""); return null; }
            try { return JsonUtility.FromJson<T>(text); }
            catch (Exception e) { r.skippedFiles++; r.Warn(Rel(path) + ": " + e.Message); return null; }
        }

        static IEnumerable<string> Files(string dir)
        {
            if (!Directory.Exists(dir)) return Array.Empty<string>();
            var list = new List<string>(Directory.GetFiles(dir, "*.json", SearchOption.TopDirectoryOnly));
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        // ---- checks that the pieces refer to each other (warnings only) ----
        static void Validate(List<KeyValuePair<string, KitPartsFile>> partFiles, List<KeyValuePair<string, SpeciesData>> speciesFiles, LooksFile looks,
            KitCreaturesFile kitCreatures, KitPlantsFile kitPlants, MechSlotsFile mechSlots, CatalogFile catalog, FoodWebFile foodWeb, Report r)
        {
            var partIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pf in partFiles)
                foreach (var p in pf.Value.parts)
                {
                    if (!partIds.Add(p.id)) r.Warn("part " + p.id + " appears twice");
                    int n = p.strokes != null ? p.strokes.Count : 0;
                    foreach (var arr in new[] { p.outer, p.inner, p.lines })
                        if (arr != null) foreach (int i in arr) if (i < 0 || i >= n) { r.Warn("part " + p.id + ": stroke index " + i + " out of range"); break; }
                    if (p.strokes != null) foreach (var s in p.strokes) if (s.pts == null || (s.pts.Length & 1) != 0) { r.Warn("part " + p.id + ": a stroke has an odd number of coordinates"); break; }
                }
            var speciesKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sf in speciesFiles)
            {
                var s = sf.Value;
                if (!speciesKeys.Add(s.key)) r.Warn("species " + s.key + " appears twice");
                int np = s.parts != null ? s.parts.Count : 0;
                if (s.strokes != null) foreach (var st in s.strokes) if (st.part < 0 || st.part >= np) { r.Warn("species " + s.key + ": a stroke names part " + st.part + " of " + np); break; }
                if (s.parts != null) foreach (var rp in s.parts) if (rp.parent >= np) { r.Warn("species " + s.key + ": part " + rp.index + " hangs from part " + rp.parent + " of " + np); break; }
                if ((s.strokes == null || s.strokes.Count == 0) && !s.hasFill) r.Warn("species " + s.key + " has neither line art nor fill");
            }
            Action<string, List<KitPlacement>> placements = (who, list) => { if (list != null) foreach (var pl in list) if (!partIds.Contains(pl.part)) r.Warn(who + " places " + pl.part + ", which is not in the kit"); };
            if (kitCreatures != null) foreach (var c in kitCreatures.creatures) placements("kit creature " + c.key, c.parts);
            if (kitPlants != null) foreach (var p in kitPlants.plants) placements("kit plant " + p.key, p.parts);
            if (mechSlots != null) foreach (var m in mechSlots.slots) if (m.parts != null) foreach (var id in m.parts) if (!partIds.Contains(id)) r.Warn("mech slot " + m.slot + " names " + id + ", which is not in the kit");
            if (catalog != null) foreach (var d in catalog.drawings) if (!partIds.Contains(d.id)) r.Warn("catalogue drawing " + d.id + " is not in the kit");
            if (looks != null) foreach (var l in looks.looks)
            {
                if (l.colors == null || l.colors.Length < 5) r.Warn("look " + l.key + " has fewer than five colours");
                if (!speciesKeys.Contains(l.key) && l.key != "maw") r.Warn("look " + l.key + " is for no species in the data");
            }
            if (foodWeb != null) foreach (var m in foodWeb.menus)
            {
                foreach (var list in new[] { m.prey, m.eats, m.hosts })
                    if (list != null) foreach (var k in list) if (!speciesKeys.Contains(k)) r.Warn("food web: " + m.key + " names " + k + ", which is not a species");
            }
        }

        // ---- paths ----
        static void EnsureFolder(string folder)
        {
            folder = folder.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(folder)) return;
            int cut = folder.LastIndexOf('/');
            if (cut <= 0) throw new ArgumentException("Not a project folder: " + folder);
            string parent = folder.Substring(0, cut), name = folder.Substring(cut + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        static string Safe(string name)
        {
            if (string.IsNullOrEmpty(name)) return "_";
            // the same rule as the exporter's file names: letters, digits, '.', '_', '-' (a sheet id can hold a colon)
            var sb = new StringBuilder(name.Length);
            foreach (char c in name) sb.Append((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-' ? c : '_');
            return sb.ToString();
        }

        static string Rel(string path) { return path.Replace('\\', '/'); }
    }
}
