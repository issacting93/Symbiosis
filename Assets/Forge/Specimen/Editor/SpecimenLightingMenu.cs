// Forge.Specimen (Editor): the menus for the optional LIT look (SpecimenView.lit, Forge/CreatureCoreLit).
//   Forge/Specimen/Lighting/Toggle Lit Look            flips `lit` on the scene's SpecimenView (the replica is one click away)
//   Forge/Specimen/Lighting/Create Lit Specimen Scene  a new scene: a specimen with the lit look, a three-light rig, a dark floor,
//                                                      a Volume (Bloom, Neutral tonemapping, vignette); then reports URP settings
//   Forge/Specimen/Lighting/Next Rig                   Specimen jar -> Backlit -> Deep
//   Forge/Specimen/Lighting/Lit Amount/0% .. 100%      the dial: the replica's flat shading .. fully lit (SpecimenLightRig.litAmount)
//   Forge/Specimen/Lighting/Toggle Floor               the Specimen jar rig's dark floor on / off (off: pure black behind the creature)
//   Forge/Specimen/Lighting/Save Lit Still             <project>/Stills/unity-<species>-lit-<rig>.png
//   Forge/Specimen/Lighting/Save Lit Stills (All Rigs) the same for each of the three rigs, then back to the rig it started on
//   Forge/Specimen/Lighting/Reset Lit Material Tuning  puts the lit template material's sliders back to this version's values
//   Forge/Specimen/Lighting/Report URP Settings        what the lit look uses and which of it is off. It changes nothing.
// Nothing here edits the URP asset or its renderer; nothing here touches the replica's scene, camera set-up or materials.
// No menu item here opens a dialog (they are driven by menu commands alone).
using System.IO;
using System.Text;
using Forge.Kit;
using Forge.Render;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Forge.Specimen.EditorTools
{
    public static class SpecimenLightingMenu
    {
        const string DatabasePath = "Assets/Forge/Generated/ForgeDatabase.asset";
        const string MaterialFolder = "Assets/Forge/Specimen/Materials";
        const string LitCorePath = MaterialFolder + "/SpecimenCoreLit.mat";
        const string FloorPath = MaterialFolder + "/SpecimenLitFloor.mat";
        const string ProfilePath = MaterialFolder + "/SpecimenLitVolume.asset";
        const string DefaultSpecies = "koi";
        // pure black, as the web's canvas is. (The first pass used the page's violet #0d0a14; with a vignette over it the
        // picture got a purple halo.) Only the Specimen jar rig puts anything behind the creature: its floor.
        static readonly Color Background = new Color(0f, 0f, 0f, 1f);

        static SpecimenView FindView()
        {
            var view = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<SpecimenView>() : null;
            if (view == null) view = Object.FindAnyObjectByType<SpecimenView>();
            return view;
        }

        // ---- toggle ----------------------------------------------------------------------------------------------------------

        [MenuItem("Forge/Specimen/Lighting/Toggle Lit Look", priority = 70)]
        static void ToggleLit()
        {
            var view = FindView();
            if (view == null) { Debug.LogWarning("Specimen: no SpecimenView in the scene."); return; }
            Undo.RecordObject(view, "Toggle lit look");
            view.lit = !view.lit;
            view.SetSpecies(view.speciesKey);   // marks the view dirty: the look and materials are redone, the geometry is kept
            EditorUtility.SetDirty(view);
            EditorApplication.QueuePlayerLoopUpdate();
            if (!view.lit) { Debug.Log("Specimen: lit look OFF (the web replica)."); return; }
            if (!ForgeLit.Available) { Debug.LogWarning("Specimen: lit look ON, but shader " + ForgeLit.CoreShaderName + " was not found. Check Assets/Forge/Render/Shaders/CreatureCoreLit.shader for errors."); return; }
            string note = "";
            if (Object.FindAnyObjectByType<Light>() == null) note += " There is no light in this scene, so the core will be nearly black: Forge/Specimen/Lighting/Create Lit Specimen Scene makes a lit one.";
            var cam = Camera.main;
            var extra = cam != null ? cam.GetUniversalAdditionalCameraData() : null;
            if (extra != null && !extra.renderPostProcessing) note += " The camera has post-processing off (the replica's set-up): no Bloom or tonemapping.";
            Debug.Log("Specimen: lit look ON." + note);
        }

        // ---- rigs ------------------------------------------------------------------------------------------------------------

        [MenuItem("Forge/Specimen/Lighting/Next Rig", priority = 72)]
        static void NextRig()
        {
            var rig = Object.FindAnyObjectByType<SpecimenLightRig>();
            if (rig == null) { Debug.LogWarning("Specimen: no SpecimenLightRig in the scene (Forge/Specimen/Lighting/Create Lit Specimen Scene makes one)."); return; }
            Undo.RecordObject(rig, "Next light rig");
            rig.Next();
            EditorUtility.SetDirty(rig);
            if (rig.volume != null && rig.volume.sharedProfile != null) EditorUtility.SetDirty(rig.volume.sharedProfile);
            EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
            Debug.Log("Specimen: light rig " + (rig.rig + 1) + " of " + SpecimenLightRig.Names.Length + ": " + rig.RigName + ".");
        }

        // ---- the dial ---------------------------------------------------------------------------------------------------------

        [MenuItem("Forge/Specimen/Lighting/Lit Amount/0% (replica shading)", priority = 74)]
        static void Amount0() { SetAmount(0f); }
        [MenuItem("Forge/Specimen/Lighting/Lit Amount/25%", priority = 75)]
        static void Amount25() { SetAmount(0.25f); }
        [MenuItem("Forge/Specimen/Lighting/Lit Amount/50%", priority = 76)]
        static void Amount50() { SetAmount(0.5f); }
        [MenuItem("Forge/Specimen/Lighting/Lit Amount/75%", priority = 77)]
        static void Amount75() { SetAmount(0.75f); }
        [MenuItem("Forge/Specimen/Lighting/Lit Amount/100% (fully lit)", priority = 78)]
        static void Amount100() { SetAmount(1f); }

        static void SetAmount(float amount)
        {
            var rig = Object.FindAnyObjectByType<SpecimenLightRig>();
            if (rig == null)
            {
                // no rig: the dial is a shader global, so it still works for any lit creature until a rig or a reload resets it
                Shader.SetGlobalFloat(ForgeLit.FlatRigId, 1f - Mathf.Clamp01(amount));
                Debug.Log("Specimen: lit amount " + Mathf.RoundToInt(amount * 100f) + "% (no SpecimenLightRig in the scene: set as a shader global only).");
            }
            else
            {
                Undo.RecordObject(rig, "Lit amount");
                rig.SetLitAmount(amount);
                EditorUtility.SetDirty(rig);
                EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);
                Debug.Log("Specimen: lit amount " + Mathf.RoundToInt(rig.litAmount * 100f) + "% (0%: the replica's flat shading; 100%: fully lit).");
            }
            var view = FindView();
            if (view != null && !view.lit) Debug.LogWarning("Specimen: the lit look is off on the SpecimenView, so the dial shows nothing (Forge/Specimen/Lighting/Toggle Lit Look).");
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }

        [MenuItem("Forge/Specimen/Lighting/Toggle Floor", priority = 79)]
        static void ToggleFloor()
        {
            var rig = Object.FindAnyObjectByType<SpecimenLightRig>();
            if (rig == null) { Debug.LogWarning("Specimen: no SpecimenLightRig in the scene (Forge/Specimen/Lighting/Create Lit Specimen Scene makes one)."); return; }
            Undo.RecordObject(rig, "Toggle floor");
            rig.allowFloor = !rig.allowFloor;
            rig.Apply();
            EditorUtility.SetDirty(rig);
            if (rig.volume != null && rig.volume.sharedProfile != null) EditorUtility.SetDirty(rig.volume.sharedProfile);
            EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
            Debug.Log("Specimen: floor " + (rig.allowFloor ? "allowed (it shows in the Specimen jar rig only)" : "off in every rig (pure black behind the creature)") + ".");
        }

        [MenuItem("Forge/Specimen/Lighting/Reset Lit Material Tuning", priority = 81)]
        static void ResetTuning()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(LitCorePath);
            if (m == null) { Debug.LogWarning("Specimen: " + LitCorePath + " does not exist yet (Forge/Specimen/Lighting/Create Lit Specimen Scene makes it)."); return; }
            ForgeLit.ApplyTuning(m, true);
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            var view = FindView();
            if (view != null) { view.SetSpecies(view.speciesKey); EditorUtility.SetDirty(view); }
            EditorApplication.QueuePlayerLoopUpdate();
            Debug.Log("Specimen: lit material sliders reset to tuning version " + ForgeLit.TuningVersion + ".");
        }

        // ---- the lit scene ---------------------------------------------------------------------------------------------------

        [MenuItem("Forge/Specimen/Lighting/Create Lit Specimen Scene", priority = 71)]
        static void CreateLitScene()
        {
            if (!ForgeLit.Available)
            {
                Debug.LogError("Specimen: shader " + ForgeLit.CoreShaderName + " was not found. Check Assets/Forge/Render/Shaders/CreatureCoreLit.shader and ShaderLibrary/ForgeLit.hlsl for errors.");
                return;
            }
            // No dialog: a changed scene that has a file is saved; a changed scene that was never saved (an earlier lit or specimen
            // scene made by these menus) is let go, and the log says so.
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            {
                var open = EditorSceneManager.GetSceneAt(i);
                if (!open.isDirty) continue;
                if (!string.IsNullOrEmpty(open.path)) { EditorSceneManager.SaveScene(open); Debug.Log("Specimen: saved the open scene " + open.path + " before making the lit scene."); }
                else Debug.Log("Specimen: the open scene had never been saved; it was replaced by the new lit scene.");
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Assets are loaded AFTER NewScene: it unloads unused assets, and anything loaded before it comes back null.
            var db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            if (db == null) Debug.LogWarning("Specimen: " + DatabasePath + " not found. Run Forge/Import Data, then assign it on the SpecimenView.");
            Material linesMat, coreMat;
            SpecimenSceneMenu.EnsureMaterials(out linesMat, out coreMat);
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            bool opaqueTex = urp != null && urp.supportsCameraOpaqueTexture, depthTex = urp != null && urp.supportsCameraDepthTexture;
            Material litMat = EnsureLitMaterial(opaqueTex, depthTex);
            Material floorMat = EnsureFloorMaterial();
            VolumeProfile profile = EnsureProfile();

            // the camera: the replica's framing, but a lit picture: post-processing and shadows on
            var camGo = new GameObject("Specimen Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            SpecimenSceneMenu.SetUpCamera(cam);
            cam.backgroundColor = Background;
            var extra = cam.GetUniversalAdditionalCameraData();
            if (extra != null) { extra.renderPostProcessing = true; extra.renderShadows = true; }

            var go = new GameObject("Specimen");
            var view = go.AddComponent<SpecimenView>();
            view.database = db;
            view.lineMaterial = linesMat;
            view.coreMaterial = coreMat;
            view.litCoreMaterial = litMat;
            view.lit = true;
            view.lightTurnsWithHeading = false;
            string key = DefaultSpecies;
            if (db != null && db.Species(key) == null)
                foreach (var s in db.species) if (s != null && !string.IsNullOrEmpty(s.Key)) { key = s.Key; break; }
            view.speciesKey = key;
            view.Rebuild();

            // the rig, lined up with the specimen (+Z its head, +Y its back)
            var rigGo = new GameObject("Specimen Light Rig");
            rigGo.transform.position = go.transform.position;
            rigGo.transform.rotation = go.transform.rotation;
            var rig = rigGo.AddComponent<SpecimenLightRig>();
            rig.key = MakeLight("Key", rigGo.transform);
            rig.rim = MakeLight("Rim (from behind and below)", rigGo.transform);
            rig.fill = MakeLight("Fill", rigGo.transform);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor (far below)";
            var col = floor.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            floor.transform.SetParent(rigGo.transform, false);
            floor.transform.localPosition = new Vector3(0f, -0.9f * Mathf.Max(0.001f, view.bodyLength), 0f);
            floor.transform.localScale = new Vector3(4f, 1f, 4f);
            var mr = floor.GetComponent<MeshRenderer>();
            if (mr != null && floorMat != null) mr.sharedMaterial = floorMat;
            rig.floor = floor;

            var volGo = new GameObject("Specimen Volume");
            volGo.transform.SetParent(rigGo.transform, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;
            rig.volume = vol;

            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            rig.rig = 0;
            rig.litAmount = 1f;
            rig.Apply();
            if (profile != null) EditorUtility.SetDirty(profile);

            SpecimenSceneMenu.Frame(cam, view);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = go;
            EditorApplication.QueuePlayerLoopUpdate();

            Debug.Log("Specimen: lit scene made, showing '" + key + "' under the '" + rig.RigName + "' rig. Forge/Specimen/Lighting/Next Rig steps through the rigs; " +
                      "untick Lit on the Specimen object (or Forge/Specimen/Lighting/Toggle Lit Look) for the web replica's shading. The scene is not saved yet.\n" + Report());
        }

        static Light MakeLight(string name, Transform parent)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            var l = g.AddComponent<Light>();
            l.type = LightType.Directional;
            return l;
        }

        static void EnsureFolder()
        {
            if (AssetDatabase.IsValidFolder(MaterialFolder)) return;
            Directory.CreateDirectory(MaterialFolder);
            AssetDatabase.Refresh();
        }

        /// <summary>The lit core's template material. Refraction and depth fade are turned on only when the URP asset has the texture each reads.</summary>
        static Material EnsureLitMaterial(bool opaqueTexture, bool depthTexture)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(LitCorePath);
            if (m != null)
            {
                // a template saved by an earlier pass of tuning carries that pass's slider values (its emissive was 4x): bring it up
                if (ForgeLit.ApplyTuning(m))
                {
                    EditorUtility.SetDirty(m);
                    AssetDatabase.SaveAssets();
                    Debug.Log("Specimen: " + LitCorePath + " was from an earlier tuning pass; its sliders were reset to version " + ForgeLit.TuningVersion + ".");
                }
                return m;
            }
            var sh = Shader.Find(ForgeLit.CoreShaderName);
            if (sh == null) return null;
            EnsureFolder();
            m = new Material(sh) { name = "SpecimenCoreLit" };
            ForgeLit.ConfigureCoreMaterial(m, null);
            ForgeLit.ApplyTuning(m, true);
            // Over black there is nothing to bend, and bending the picture behind a creature's own layers smears them: refraction
            // stays off until a world scene asks for it (the slider is on the material).
            m.SetFloat("_Refraction", 0f);
            m.SetFloat("_DepthFade", depthTexture ? 0.03f : 0f);
            AssetDatabase.CreateAsset(m, LitCorePath);
            AssetDatabase.SaveAssets();
            return m;
        }

        static Material EnsureFloorMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(FloorPath);
            bool made = m == null;
            if (made)
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) return null;
                EnsureFolder();
                m = new Material(sh) { name = "SpecimenLitFloor" };
            }
            // very dark and matte: under the jar rig's key it comes to about 13 of 255, enough for the creature's shadow to read
            // as a darker shape, with no highlight of its own
            m.SetColor("_BaseColor", new Color(0.05f, 0.05f, 0.055f, 1f));
            m.SetFloat("_Smoothness", 0.1f);
            m.SetFloat("_Metallic", 0f);
            if (made) AssetDatabase.CreateAsset(m, FloorPath);
            else EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            return m;
        }

        /// <summary>
        /// Bloom that only light above white reaches, a vignette (the rigs use it only with the floor), and Tonemapping present but set to
        /// None: Neutral dulled the line art (1.0 came out as 0.63). SpecimenLightRig.Apply sets all three for the rig, also on a
        /// profile saved by the first pass.
        /// </summary>
        static VolumeProfile EnsureProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile != null) return profile;
            EnsureFolder();
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "SpecimenLitVolume";
            AssetDatabase.CreateAsset(profile, ProfilePath);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.15f);
            bloom.intensity.Override(0.5f);
            bloom.scatter.Override(0.6f);
            bloom.highQualityFiltering.Override(false);
            AssetDatabase.AddObjectToAsset(bloom, profile);

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.None);
            AssetDatabase.AddObjectToAsset(tone, profile);

            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.42f);
            vig.smoothness.Override(0.4f);
            AssetDatabase.AddObjectToAsset(vig, profile);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        // ---- the report ------------------------------------------------------------------------------------------------------

        [MenuItem("Forge/Specimen/Lighting/Report URP Settings", priority = 80)]
        static void ReportMenu() { Debug.Log(Report()); }

        /// <summary>What the lit look uses in the active URP asset and its renderers, and what is off. Reads only.</summary>
        public static string Report()
        {
            var sb = new StringBuilder("Lit look: URP settings (nothing was changed)\n");
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) { sb.Append("  ! No URP asset is active (Project Settings > Graphics). The lit look needs URP."); return sb.ToString(); }
            sb.Append("  URP asset: ").Append(urp.name).Append('\n');
            Line(sb, urp.supportsHDR, "HDR", "Bloom has nothing above 1 to pick up: emissive veins and rims will not glow. URP asset > Quality > HDR.");
            Line(sb, urp.supportsMainLightShadows, "Main Light > Cast Shadows", "no creature shadow, on itself or on the floor. URP asset > Lighting > Main Light.");
            Line(sb, urp.supportsSoftShadows, "Soft Shadows", "the shadow's edge will be hard and stepped. URP asset > Shadows.");
            Line(sb, urp.additionalLightsRenderingMode == LightRenderingMode.PerPixel, "Additional Lights: Per Pixel",
                "the rim and fill lights do not reach the creature (the Backlit rig then loses most of its light). URP asset > Lighting > Additional Lights. (Forward+ always lights per pixel.)");
            Line(sb, urp.supportsCameraOpaqueTexture, "Opaque Texture", "glass cannot bend what is behind it: leave Glass refraction at 0 on the lit core material. URP asset > Rendering.");
            Line(sb, urp.supportsCameraDepthTexture, "Depth Texture", "see-through looks cannot fade where they meet the scene: leave Depth fade at 0 on the lit core material. URP asset > Rendering.");
            float sd = urp.shadowDistance;
            sb.Append(sd <= 12f ? "  ok   " : "  !    ").Append("Shadow Distance = ").Append(sd.ToString("0.#"))
              .Append(sd <= 12f ? "" : ": far for a creature one unit long seen from about 3 units; the shadow map is spread thin and fins lose their shadow's shape. About 8 to 10 suits a specimen (URP asset > Shadows > Max Distance).").Append('\n');
            sb.Append("  info Main light shadow map: ").Append(urp.mainLightShadowmapResolution).Append(" px; MSAA ").Append(urp.msaaSampleCount).Append("x (the lines are meant to be drawn without MSAA)\n");

            var list = new SerializedObject(urp).FindProperty("m_RendererDataList");
            if (list != null && list.isArray)
                for (int i = 0; i < list.arraySize; i++)
                {
                    var data = list.GetArrayElementAtIndex(i).objectReferenceValue as UniversalRendererData;
                    if (data == null) continue;
                    sb.Append("  Renderer '").Append(data.name).Append("': rendering path ").Append(data.renderingMode.ToString());
                    bool ssao = false, ssShadows = false, display = false;
                    foreach (var f in data.rendererFeatures)
                    {
                        if (f == null) continue;
                        string t = f.GetType().Name;
                        if (t == "ScreenSpaceAmbientOcclusion" && f.isActive) ssao = true;
                        if (t == "ScreenSpaceShadows" && f.isActive) ssShadows = true;
                        if (f is ForgeDisplayFeature && f.isActive) display = true;
                    }
                    sb.Append("; SSAO ").Append(ssao ? "on (the lit cores use it)" : "off (fine: the cores have their own crease darkening)");
                    sb.Append("; lines ").Append(display ? "through ForgeDisplayFeature" : "by their own forward pass").Append('\n');
                    if (ssShadows) sb.Append("  !    Screen Space Shadows is on: the lit cores are not written for it and get no main-light shadow.\n");
                    if (data.renderingMode.ToString().StartsWith("Deferred")) sb.Append("  info Deferred path: the creatures draw in its forward-only pass, lit per pixel as in Forward.\n");
                }
            var cam = Camera.main;
            var extra = cam != null ? cam.GetUniversalAdditionalCameraData() : null;
            if (extra != null)
            {
                Line(sb, extra.renderPostProcessing, "Camera post-processing", "no Bloom, tonemapping or vignette on '" + cam.name + "' (that is the replica's set-up; the lit look wants it on).");
                Line(sb, cam.allowHDR, "Camera HDR", "the camera clamps at 1 before Bloom.");
            }
            return sb.ToString();
        }

        static void Line(StringBuilder sb, bool ok, string what, string ifOff)
        {
            sb.Append(ok ? "  ok   " : "  OFF  ").Append(what);
            if (!ok) sb.Append(": ").Append(ifOff);
            sb.Append('\n');
        }

        // ---- a still ---------------------------------------------------------------------------------------------------------

        [MenuItem("Forge/Specimen/Lighting/Save Lit Still", priority = 73)]
        static void SaveLitStill()
        {
            var view = FindView();
            var cam = Camera.main;
            if (view == null || cam == null) { Debug.LogWarning("Specimen: needs a SpecimenView and a camera tagged MainCamera."); return; }
            SaveStill(view, cam, Object.FindAnyObjectByType<SpecimenLightRig>());
        }

        [MenuItem("Forge/Specimen/Lighting/Save Lit Stills (All Rigs)", priority = 73)]
        static void SaveLitStillsAllRigs()
        {
            var view = FindView();
            var cam = Camera.main;
            var rig = Object.FindAnyObjectByType<SpecimenLightRig>();
            if (view == null || cam == null || rig == null) { Debug.LogWarning("Specimen: needs a SpecimenView, a camera tagged MainCamera and a SpecimenLightRig."); return; }
            int was = rig.rig;
            for (int r = 0; r < SpecimenLightRig.Names.Length; r++)
            {
                rig.rig = r;
                rig.Apply();
                SaveStill(view, cam, rig);
            }
            rig.rig = was;
            rig.Apply();
            EditorApplication.QueuePlayerLoopUpdate();
        }

        /// <summary>&lt;project&gt;/Stills/unity-&lt;species&gt;-lit-&lt;rig&gt;.png (with -NN added when the lit amount is NN% and not 100).</summary>
        static void SaveStill(SpecimenView view, Camera cam, SpecimenLightRig rig)
        {
            string species = string.IsNullOrEmpty(view.speciesKey) ? "specimen" : view.speciesKey;
            string name = "unity-" + species + (view.lit ? "-lit-" + (rig != null ? rig.RigSlug : "norig") : "-replica");
            if (view.lit && rig != null && rig.litAmount < 0.995f) name += "-" + Mathf.RoundToInt(rig.litAmount * 100f);
            name += ".png";
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Stills");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, name);

            const int W = 1920, H = 1200;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                // the view submits its draws in Update; a few frames let the shadow map and the Volume settle
                for (int i = 0; i < 3; i++)
                {
                    view.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                    cam.Render();
                }
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Debug.Log("Specimen: still -> " + path);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }
        }
    }
}
