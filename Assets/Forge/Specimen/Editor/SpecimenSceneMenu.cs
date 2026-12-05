// Forge.Specimen (Editor): Forge/Specimen/Create Specimen Scene — a new scene with a camera set up so nothing alters the creature's
// colours, on the web page's black, and one SpecimenView showing a species, framed as the Specimen page frames it; the two material
// assets the view uses as templates; and Forge/Specimen/Install Display Feature, which adds ForgeDisplayFeature to the URP renderer.
using System.IO;
using Forge.Kit;
using Forge.Render;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Forge.Specimen.EditorTools
{
    public static class SpecimenSceneMenu
    {
        const string DatabasePath = "Assets/Forge/Generated/ForgeDatabase.asset";
        const string MaterialFolder = "Assets/Forge/Specimen/Materials";
        const string LinesMaterialPath = MaterialFolder + "/SpecimenLines.mat";
        const string CoreMaterialPath = MaterialFolder + "/SpecimenCore.mat";
        const string DefaultSpecies = "koi";

        // Specimen.html: the canvas covers the page and the renderer composites onto opaque black (render.waterAlpha = 1 over a buffer
        // cleared to 0): the picture's background is #000000, not the page's --g #0d0a14 (that only shows before WebGL starts).
        // Camera: fov 40 degrees; the "angled" view tilts 38 degrees off straight down, looking from behind the tail with the head toward the
        // top of the screen. A body is 42% of the view's height WHERE THE CAMERA LOOKS; seen at that tilt it covers 0.42 * cos(38) = 33% of
        // the picture's height (measured on the web still: 33.3%). With the page's controls shown the web shrinks that by the rack's height.
        static readonly Color Background = new Color(0f, 0f, 0f, 1f);
        const float Fov = 40f, Tilt = 38f, BodyShare = 0.42f;

        [MenuItem("Forge/Specimen/Create Specimen Scene", priority = 50)]
        public static void CreateScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            if (db == null) Debug.LogWarning("Specimen: " + DatabasePath + " not found. Run Forge/Import Data, then assign it on the SpecimenView (or run this menu again).");

            Material linesMat, coreMat;
            if (!EnsureMaterials(out linesMat, out coreMat))
                Debug.LogError("Specimen: shader Forge/CreatureLines or Forge/CreatureCore was not found. Check Assets/Forge/Render/Shaders for compile errors.");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Specimen Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            SetUpCamera(cam);

            var go = new GameObject("Specimen");
            var view = go.AddComponent<SpecimenView>();
            view.database = db;
            view.lineMaterial = linesMat;
            view.coreMaterial = coreMat;
            string key = DefaultSpecies;
            if (db != null && db.Species(key) == null)
                foreach (var s in db.species) if (s != null && !string.IsNullOrEmpty(s.Key)) { key = s.Key; break; }
            view.speciesKey = key;
            view.Rebuild(); // the view already tried (and failed) to build when it was added, before these fields were set

            Frame(cam, view);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = go;
            EditorApplication.QueuePlayerLoopUpdate();

            bool display = InstallDisplayFeature(true);
            Debug.Log("Specimen: scene made, showing '" + key + "'. Look at the Game view; pick other species on the Specimen object. The scene is not saved yet." +
                      (display ? "" : " ForgeDisplayFeature is not on the URP renderer: see-through looks (glass) are approximated and the Glow is off. Forge/Specimen/Install Display Feature adds it."));
        }

        /// <summary>
        /// The camera as the web page's canvas: black, and nothing between the shaders' output and the screen. Post-processing off
        /// (so no tonemapping, bloom, colour grading or vignette from a Volume), no anti-aliasing of either kind (the web draws its
        /// creatures into an un-multisampled buffer: its lines are aliased), no dithering. HDR stays on: it gives the camera the
        /// intermediate colour texture ForgeDisplayFeature composites into, and with post-processing off an HDR target is shown as it is.
        /// </summary>
        public static void SetUpCamera(Camera cam)
        {
            if (cam == null) return;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            cam.fieldOfView = Fov;
            cam.allowHDR = true;
            cam.allowMSAA = false;
            cam.useOcclusionCulling = false;
            var extra = cam.GetUniversalAdditionalCameraData();
            if (extra != null)
            {
                extra.renderPostProcessing = false;
                extra.antialiasing = AntialiasingMode.None;
                extra.dithering = false;
                extra.stopNaN = false;
                extra.renderShadows = false;
            }
        }

        [MenuItem("Forge/Specimen/Set Up Main Camera For Specimen", priority = 52)]
        static void SetUpMainCamera()
        {
            if (Camera.main == null) { Debug.LogWarning("Specimen: no camera tagged MainCamera."); return; }
            Undo.RecordObject(Camera.main, "Set up specimen camera");
            var extra = Camera.main.GetUniversalAdditionalCameraData();
            if (extra != null) Undo.RecordObject(extra, "Set up specimen camera");
            SetUpCamera(Camera.main);
            EditorUtility.SetDirty(Camera.main);
            if (extra != null) EditorUtility.SetDirty(extra);
        }

        /// <summary>Puts the camera where the Specimen page's "angled" view is, for the view's species and body length.</summary>
        public static void Frame(Camera cam, SpecimenView view)
        {
            if (cam == null || view == null) return;
            float len = Mathf.Max(0.001f, view.bodyLength) * Mathf.Max(0.001f, view.transform.lossyScale.x);
            // how wide the species is against its length (Specimen whereIs(): span = len * min(1.3, wide))
            float wide = 0.5f;
            var def = view.database != null ? view.database.Species(view.speciesKey) : null;
            if (def != null && def.data != null && def.data.bounds != null && def.data.bounds.Length >= 4)
                wide = (def.data.bounds[2] - def.data.bounds[0]) / Mathf.Max(1f, def.data.bounds[3] - def.data.bounds[1]);
            float span = len * Mathf.Min(1.3f, wide);
            float aspect = cam.aspect > 0.01f ? cam.aspect : 16f / 9f;
            // visH = max(len / 0.42, span * 1.2 / aspect); the camera stands back so the view is visH tall where it looks
            float visH = Mathf.Max(len / BodyShare, span * 1.2f / aspect);
            float dist = visH * 0.5f / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);

            Undo.RecordObject(cam.transform, "Frame specimen");
            Undo.RecordObject(cam, "Frame specimen");
            var tr = view.transform;
            float t = Tilt * Mathf.Deg2Rad;
            // web eye = c + (sin yaw sin tilt, cos yaw sin tilt, -cos tilt) * dist with the yaw locked behind the heading, up = (heading, -0.25):
            // in Unity (web x, y, z -> -x, -z, y) with the creature heading +Z that is above and behind it
            Vector3 centre = tr.position;
            Vector3 eye = centre + tr.TransformDirection(new Vector3(0f, Mathf.Cos(t), -Mathf.Sin(t))) * dist;
            cam.transform.position = eye;
            cam.transform.rotation = Quaternion.LookRotation(centre - eye, tr.TransformDirection(new Vector3(0f, 0.25f, 1f)));
            cam.fieldOfView = Fov;
            cam.nearClipPlane = Mathf.Max(0.01f, dist * 0.1f);
            cam.farClipPlane = dist * 8f + len * 4f;
        }

        [MenuItem("Forge/Specimen/Frame Selected Specimen", priority = 51)]
        static void FrameSelected()
        {
            var view = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<SpecimenView>() : null;
            if (view == null) view = Object.FindAnyObjectByType<SpecimenView>();
            if (view == null) { Debug.LogWarning("Specimen: no SpecimenView in the scene."); return; }
            if (Camera.main == null) { Debug.LogWarning("Specimen: no camera tagged MainCamera."); return; }
            Frame(Camera.main, view);
        }

        // ---- ForgeDisplayFeature on the URP renderer ---------------------------------------------------------------------------

        [MenuItem("Forge/Specimen/Install Display Feature", priority = 60)]
        static void InstallDisplayFeatureMenu()
        {
            if (InstallDisplayFeature(false)) Debug.Log("Specimen: ForgeDisplayFeature is on the active URP renderer(s).");
        }

        /// <summary>
        /// Adds ForgeDisplayFeature to every renderer of the active URP asset that does not have it (a change to those renderer assets,
        /// which other scenes share; the feature only draws shaders that have a "ForgeDisplay" pass). ask: confirm first.
        /// True when every renderer has it afterwards.
        /// </summary>
        public static bool InstallDisplayFeature(bool ask)
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            if (rp == null) { Debug.LogWarning("Specimen: no render pipeline asset is active (Project Settings > Graphics)."); return false; }
            var list = new SerializedObject(rp).FindProperty("m_RendererDataList");
            if (list == null || !list.isArray) { Debug.LogWarning("Specimen: '" + rp.name + "' is not a URP asset with a renderer list. Add ForgeDisplayFeature to the renderer by hand (Add Renderer Feature)."); return false; }

            int renderers = 0, with = 0;
            bool asked = !ask;
            for (int i = 0; i < list.arraySize; i++)
            {
                var data = list.GetArrayElementAtIndex(i).objectReferenceValue as ScriptableObject;
                if (data == null) continue;
                var dso = new SerializedObject(data);
                var feats = dso.FindProperty("m_RendererFeatures");
                var map = dso.FindProperty("m_RendererFeatureMap");
                if (feats == null || !feats.isArray) continue;   // not a renderer that takes features
                renderers++;
                bool has = false, oldGlow = false;
                for (int j = 0; j < feats.arraySize; j++)
                {
                    var f = feats.GetArrayElementAtIndex(j).objectReferenceValue;
                    if (f is ForgeDisplayFeature) has = true;
                    if (f is LinesGlowFeature) oldGlow = true;
                }
                if (oldGlow) Debug.LogWarning("Specimen: renderer '" + data.name + "' also has LinesGlowFeature. ForgeDisplayFeature draws the glow itself: remove LinesGlowFeature (or leave its Glow at 0), or the halo is added twice.", data);
                if (has) { with++; continue; }
                if (!asked)
                {
                    asked = true;
                    if (!EditorUtility.DisplayDialog("Forge display feature",
                        "Add ForgeDisplayFeature to the URP renderer(s) of '" + rp.name + "'?\n\n" +
                        "It draws the Forge creatures into a buffer of display values, as the web page does, so see-through looks (glass) and the glow blend exactly as on the web. " +
                        "It changes the renderer asset(s), which every scene using them shares; it only draws Forge creature shaders.\n\n" +
                        "Without it the creatures still draw: glass is approximated and the glow is off.", "Add it", "Not now"))
                        return false;
                }
                var feature = ScriptableObject.CreateInstance<ForgeDisplayFeature>();
                feature.name = "ForgeDisplayFeature";
                feature.settings.displayShader = Shader.Find("Hidden/Forge/Display");
                feature.settings.glowShader = Shader.Find("Hidden/Forge/LinesGlow");
                AssetDatabase.AddObjectToAsset(feature, data);
                string guid; long localId;
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out guid, out localId);
                dso.Update();
                feats.arraySize++;
                feats.GetArrayElementAtIndex(feats.arraySize - 1).objectReferenceValue = feature;
                if (map != null && map.isArray)
                {
                    map.arraySize++;
                    map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
                }
                dso.ApplyModifiedProperties();   // the renderer data's OnValidate rebuilds the renderer with the new feature
                EditorUtility.SetDirty(data);
                with++;
                Debug.Log("Specimen: added ForgeDisplayFeature to renderer '" + data.name + "'.", data);
            }
            AssetDatabase.SaveAssets();
            if (renderers == 0) Debug.LogWarning("Specimen: '" + rp.name + "' lists no renderer that takes features.");
            return renderers > 0 && with == renderers;
        }

        /// <summary>Makes (or loads) the two material assets under Assets/Forge/Specimen/Materials. False when a shader is missing.</summary>
        public static bool EnsureMaterials(out Material lines, out Material core)
        {
            lines = AssetDatabase.LoadAssetAtPath<Material>(LinesMaterialPath);
            core = AssetDatabase.LoadAssetAtPath<Material>(CoreMaterialPath);
            if (lines != null && core != null) return true;

            if (!AssetDatabase.IsValidFolder(MaterialFolder))
            {
                Directory.CreateDirectory(MaterialFolder);
                AssetDatabase.Refresh();
            }
            if (lines == null)
            {
                var sh = Shader.Find("Forge/CreatureLines");
                if (sh != null)
                {
                    lines = new Material(sh) { name = "SpecimenLines" };   // the view sets the width on its own copy every frame
                    AssetDatabase.CreateAsset(lines, LinesMaterialPath);
                }
            }
            if (core == null)
            {
                var sh = Shader.Find("Forge/CreatureCore");
                if (sh != null)
                {
                    core = new Material(sh) { name = "SpecimenCore" };
                    CreatureGpuData.ConfigureCoreMaterial(core, null);   // the bare core; the view sets its own copy up for the species' look
                    AssetDatabase.CreateAsset(core, CoreMaterialPath);
                }
            }
            AssetDatabase.SaveAssets();
            return lines != null && core != null;
        }
    }
}
