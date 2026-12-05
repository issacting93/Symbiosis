// Forge.Flora (Editor): everything under the Forge/Flora menu, so the plants can be looked at without touching the Inspector.
//
//   Create Flora Scene            a camera and a FloraPlantingView showing the page's "Ten plants" in a row (Dark look)
//   Create Autumn Wood Scene      the same, showing the Autumn wood in the Paper look (the page's own start)
//   Create Redwood Forest Scene   the Redwood forest in the Route look
//   Show Ten Plants               back to the row
//   Next Preset / Previous Preset     one preset alone, stepping through FloraGrow's 31
//   Next Planting / Previous Planting the four starting plantings
//   Next Look                     Dark, Paper, Route, Route blue, Ash, Overcast
//   Toggle Grow In                plants grow in from nothing after each change
//   Save Still                    the main camera, drawn off screen at 1600 x 900, to <project>/Stills/flora-<what>-<look>.png
//
// None of these opens a dialog. "Create ..." makes a new scene when the open one has nothing unsaved; when it has, the camera and the
// view are added to the open scene instead (nothing is discarded, nothing is saved). Each logs one line saying what is shown.
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Forge.Flora.EditorTools
{
    public static class FloraSceneMenu
    {
        const int StillW = 1600, StillH = 900;

        static FloraPlantingView Find()
        {
            var sel = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<FloraPlantingView>() : null;
            return sel != null ? sel : Object.FindAnyObjectByType<FloraPlantingView>();
        }

        /// <summary>The camera as the web page's canvas: nothing between the shaders' output and the screen (as Forge/Specimen sets its own up).</summary>
        public static void SetUpCamera(Camera cam)
        {
            if (cam == null) return;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 1f);
            cam.fieldOfView = 40f;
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

        static FloraPlantingView Create(FloraSceneKind kind, FloraLookKind look)
        {
            var open = SceneManager.GetActiveScene();
            bool fresh = !open.isDirty;
            if (fresh) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Flora Camera"); camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
            }
            SetUpCamera(cam);

            var view = Find();
            if (view == null) view = new GameObject("Flora").AddComponent<FloraPlantingView>();
            view.floraJson = AssetDatabase.LoadAssetAtPath<TextAsset>(FloraPlantingView.DataPath);
            view.linesShader = Shader.Find("Forge/FloraLines"); view.tubesShader = Shader.Find("Forge/FloraTubes"); view.groundShader = Shader.Find("Forge/FloraGround");
            view.scene = kind; view.look = look; view.seed = 0;
            if (view.floraJson == null) Debug.LogError("Flora: " + FloraPlantingView.DataPath + " not found. From the web repo: node tools/unity-export/export-flora.mjs <this project>/Assets/Forge/Data");
            if (view.linesShader == null || view.tubesShader == null || view.groundShader == null) Debug.LogError("Flora: a Forge/Flora* shader was not found. Check Assets/Forge/Flora/Shaders for compile errors.");
            Show(view, fresh ? "new scene" : "added to the open scene (it has unsaved changes, so no new scene was made)");
            Selection.activeGameObject = view.gameObject;
            return view;
        }

        // draw it now, mark it changed, and say what is there
        static void Show(FloraPlantingView view, string note)
        {
            view.Rebuild();
            view.Tick();
            EditorUtility.SetDirty(view);
            if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(view.gameObject.scene);
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
            Debug.Log("Flora: " + view.status + (string.IsNullOrEmpty(note) ? "" : " [" + note + "]"), view);
        }

        static FloraPlantingView Need()
        {
            var view = Find();
            if (view == null) view = Create(FloraSceneKind.LineUp, FloraLookKind.Dark);
            return view;
        }

        [MenuItem("Forge/Flora/Create Flora Scene", priority = 70)]
        public static void CreateScene() { Create(FloraSceneKind.LineUp, FloraLookKind.Dark); }

        [MenuItem("Forge/Flora/Create Autumn Wood Scene", priority = 71)]
        public static void CreateAutumnWood() { Create(FloraSceneKind.AutumnWood, FloraLookKind.Paper); }

        [MenuItem("Forge/Flora/Create Redwood Forest Scene", priority = 72)]
        public static void CreateRedwoodForest() { Create(FloraSceneKind.RedwoodForest, FloraLookKind.Route); }

        [MenuItem("Forge/Flora/Show Ten Plants", priority = 90)]
        public static void ShowTen() { var v = Need(); v.scene = FloraSceneKind.LineUp; Show(v, null); }

        [MenuItem("Forge/Flora/Next Preset", priority = 91)]
        public static void NextPreset() { var v = Need(); v.StepPreset(1); Show(v, null); }

        [MenuItem("Forge/Flora/Previous Preset", priority = 92)]
        public static void PreviousPreset() { var v = Need(); v.StepPreset(-1); Show(v, null); }

        [MenuItem("Forge/Flora/Next Planting", priority = 93)]
        public static void NextPlanting() { var v = Need(); v.StepPlanting(1); Show(v, null); }

        [MenuItem("Forge/Flora/Previous Planting", priority = 94)]
        public static void PreviousPlanting() { var v = Need(); v.StepPlanting(-1); Show(v, null); }

        [MenuItem("Forge/Flora/Next Look", priority = 95)]
        public static void NextLook() { var v = Need(); v.StepLook(1); Show(v, null); }

        [MenuItem("Forge/Flora/Toggle Grow In", priority = 96)]
        public static void ToggleGrowIn() { var v = Need(); v.growIn = !v.growIn; Show(v, v.growIn ? "growing in" : "grown"); }

        /// <summary>
        /// The main camera drawn off screen into an sRGB 8-bit texture and written as a PNG. The view is told to stand still for it
        /// (its clock at 0: the camera at the start of its turn, every plant grown), so the same scene gives the same picture.
        /// </summary>
        [MenuItem("Forge/Flora/Save Still", priority = 110)]
        public static void SaveStill()
        {
            var view = Find(); var cam = Camera.main;
            if (view == null) { Debug.LogWarning("Flora: no FloraPlantingView in the scene (Forge/Flora/Create Flora Scene makes one)."); return; }
            if (cam == null) { Debug.LogWarning("Flora: no camera tagged MainCamera."); return; }

            bool wasAnimating = view.animateInEditMode, wasGrowing = view.growIn;
            var prevTarget = cam.targetTexture; var prevActive = RenderTexture.active;
            var rt = new RenderTexture(StillW, StillH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "FloraStill" };
            rt.Create();
            Texture2D tex = null; string path = null;
            try
            {
                if (!Application.isPlaying) view.animateInEditMode = false;
                view.growIn = false;
                cam.targetTexture = rt;
                // as the creature stills are taken: issue the view's draw, then render; three times, so anything made on the first pass (meshes,
                // buffers, the camera's own history) is in place for the one that is kept
                for (int i = 0; i < 3; i++) { view.Tick(); cam.Render(); }
                RenderTexture.active = rt;
                tex = new Texture2D(StillW, StillH, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, StillW, StillH), 0, 0);
                tex.Apply();
                string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Stills");
                Directory.CreateDirectory(dir);
                path = Path.Combine(dir, "flora-" + view.StillName + ".png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = prevTarget; RenderTexture.active = prevActive;
                view.animateInEditMode = wasAnimating; view.growIn = wasGrowing;
                rt.Release(); Object.DestroyImmediate(rt);
                if (tex != null) Object.DestroyImmediate(tex);
            }
            view.Tick();
            if (path != null) Debug.Log("Flora: still saved to " + path + " (" + StillW + " x " + StillH + "). " + view.status, view);
        }
    }
}
