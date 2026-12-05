// Forge.Spire (Editor): everything under the Forge/Spire menu, so the towers can be looked at without touching the Inspector.
//
//   Create Spire Scene          a camera and one SpireView (a lighthouse, Route Zero look) on a ground
//   Create Nine Towers Scene    all nine forms in a row, one camera showing the row
//   Next Form / Previous Form   lighthouse, spire, hive, shrine, rotunda, pagoda, gothic, hall, gate (the selected tower, or the first)
//   Next Seed                   another tower of the same form (every tower in the scene)
//   Next Look                   Paper, Route Zero, Route blue, Ash, Dark (every tower in the scene)
//   Toggle Solid                the kit parts as flat lines, or as solids (every tower in the scene)
//   Toggle Lines                the line art on or off (to judge the silhouettes alone)
//   Save Still                  the main camera, drawn off screen at 1600 x 900, to <project>/Stills/spire-<form>-<look>.png
//                               (several towers: spire-nine-<look>.png)
//
// None of these opens a dialog. "Create ..." makes a new scene when the open one has nothing unsaved. When it has (and a scene this
// menu made always has: it is never saved for you), the camera and the towers are put in the open scene instead: towers this menu made
// before (objects named "Spire ...") are replaced, nothing else is touched, nothing is saved. Each logs one line saying what is shown.
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Forge.Spire.EditorTools
{
    public static class SpireSceneMenu
    {
        const int StillW = 1600, StillH = 900;

        // every SpireView standing in a loaded scene, left to right (a row's first form first)
        static SpireView[] All()
        {
            var found = new System.Collections.Generic.List<SpireView>();
            foreach (var v in Resources.FindObjectsOfTypeAll<SpireView>())
                if (v != null && v.gameObject.scene.IsValid() && v.isActiveAndEnabled) found.Add(v);
            found.Sort((a, b) => b.transform.position.x.CompareTo(a.transform.position.x));
            return found.ToArray();
        }

        static SpireView Find()
        {
            var sel = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<SpireView>() : null;
            if (sel != null) return sel;
            var all = All();
            return all.Length > 0 ? all[0] : null;
        }

        /// <summary>The camera as the web page's canvas: nothing between the shaders' output and the screen (as Forge/Flora sets its own up).</summary>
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

        // a new scene when nothing would be lost; the camera; then the assets (after NewScene, which unloads what nothing uses)
        static Camera Stage(out bool fresh, out TextAsset kit, out Shader body, out Shader solid, out Shader lines)
        {
            var open = SceneManager.GetActiveScene();
            fresh = !open.isDirty;
            if (fresh) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            else foreach (var old in All()) if (old.gameObject.name.StartsWith("Spire", System.StringComparison.Ordinal)) Object.DestroyImmediate(old.gameObject);   // the towers this menu made before (it names them "Spire ..."); nothing else in the scene is touched

            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Spire Camera"); camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
            }
            SetUpCamera(cam);

            kit = AssetDatabase.LoadAssetAtPath<TextAsset>(SpireView.DataPath);
            body = Shader.Find("Forge/SpireBody"); solid = Shader.Find("Forge/SpireSolid"); lines = Shader.Find("Forge/SpireLines");
            if (kit == null) Debug.LogError("Spire: " + SpireView.DataPath + " not found. From the web repo: node tools/unity-export/export-spire.mjs <this project>/Assets/Forge/Data");
            if (body == null || solid == null || lines == null) Debug.LogError("Spire: a Forge/Spire* shader was not found. Check Assets/Forge/Spire/Shaders for compile errors.");
            return cam;
        }

        static SpireView NewView(string name, TextAsset kit, Shader body, Shader solid, Shader lines)
        {
            var view = new GameObject(name).AddComponent<SpireView>();
            view.kitJson = kit; view.bodyShader = body; view.solidShader = solid; view.linesShader = lines;
            return view;
        }

        static SpireView CreateOne()
        {
            bool fresh; TextAsset kit; Shader body, solid, lines;
            Stage(out fresh, out kit, out body, out solid, out lines);
            var view = NewView("Spire", kit, body, solid, lines);
            view.form = SpireForm.Lighthouse; view.seed = 1; view.look = SpireLookKind.RouteZero; view.solid = false;
            Show(new[] { view }, fresh ? "new scene" : "added to the open scene (it has unsaved changes, so no new scene was made)");
            Selection.activeGameObject = view.gameObject;
            return view;
        }

        // draw them now, mark them changed, and say what is there
        static void Show(SpireView[] views, string note)
        {
            foreach (var view in views)
            {
                view.Rebuild();
                view.Tick();
                EditorUtility.SetDirty(view);
                if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(view.gameObject.scene);
            }
            FrameRow(views);
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
            if (views.Length == 1) Debug.Log("Spire: " + views[0].status + (string.IsNullOrEmpty(note) ? "" : " [" + note + "]"), views[0]);
            else if (views.Length > 1)
            {
                var sb = new System.Text.StringBuilder("Spire: " + views.Length + " towers, " + views[0].LookName + ", " + (views[0].solid ? "solid" : "lines") + (string.IsNullOrEmpty(note) ? "" : " [" + note + "]"));
                foreach (var v in views) sb.Append("\n  ").Append(v.status);
                Debug.Log(sb.ToString(), views[0]);
            }
        }

        // Several towers and none of them driving the camera: one camera for the row. It stands back along +Z far enough to see the
        // whole row and the tallest tower, and every tower takes the same depth bands, so distance reads across them.
        static void FrameRow(SpireView[] views)
        {
            if (views.Length < 2) return;
            foreach (var v in views) if (v.driveCamera) return;
            var cam = Camera.main; if (cam == null) return;
            float x0 = 1e9f, x1 = -1e9f, top = 1f, z = 0f, y = 0f; int n = 0;
            foreach (var v in views)
            {
                if (v.Def == null) continue;
                var p = v.transform.position; float s = Mathf.Abs(v.transform.lossyScale.y), r = (float)v.Def.reach * s;
                x0 = Mathf.Min(x0, p.x - r); x1 = Mathf.Max(x1, p.x + r); top = Mathf.Max(top, (float)v.Def.top * s); z += p.z; y += p.y; n++;
            }
            if (n == 0) return;
            z /= n; y /= n;
            float aspect = cam.aspect > 0.01f ? cam.aspect : 16f / 9f, width = (x1 - x0) * 1.06f;
            float visH = Mathf.Max(top * 1.25f, width / aspect), dist = visH * 0.5f / Mathf.Tan(20f * Mathf.Deg2Rad);
            var centre = new Vector3((x0 + x1) * 0.5f, y + top * 0.46f, z);
            float pitch = 5f * Mathf.Deg2Rad;
            var eye = centre + new Vector3(0f, Mathf.Sin(pitch), Mathf.Cos(pitch)) * dist;
            cam.transform.position = eye; cam.transform.rotation = Quaternion.LookRotation(centre - eye, Vector3.up);
            cam.fieldOfView = 40f; cam.nearClipPlane = Mathf.Max(0.05f, dist * 0.05f); cam.farClipPlane = dist * 12f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = views[0].Background();
            float near = Mathf.Max(0.5f, dist - top * 0.6f), far = dist + Mathf.Max(top, width * 0.5f) * 2.4f;
            foreach (var v in views) { v.styleNear = near; v.styleFar = far; v.Tick(); }
        }

        static SpireView Need()
        {
            var view = Find();
            if (view == null) view = CreateOne();
            return view;
        }
        static SpireView[] NeedAll()
        {
            var all = All();
            if (all.Length == 0) all = new[] { CreateOne() };
            return all;
        }

        [MenuItem("Forge/Spire/Create Spire Scene", priority = 80)]
        public static void CreateScene() { CreateOne(); }

        [MenuItem("Forge/Spire/Create Nine Towers Scene", priority = 81)]
        public static void CreateNine()
        {
            bool fresh; TextAsset kit; Shader body, solid, lines;
            Stage(out fresh, out kit, out body, out solid, out lines);
            var forms = SpireGenerator.Forms; var views = new SpireView[forms.Length];
            for (int i = 0; i < forms.Length; i++)
            {
                var v = views[i] = NewView("Spire " + forms[i], kit, body, solid, lines);
                v.form = (SpireForm)i; v.seed = 1; v.look = SpireLookKind.RouteZero; v.solid = false;
                v.driveCamera = false; v.orbit = false; v.ground = i == 0; v.groundRadius = 900f;
                v.Tick();   // stands it, so its width is known
            }
            // side by side along X, the first form on the camera's left (the camera looks down -Z, so its left is +X), a gap between each
            float gap = 6f, x = 0f;
            for (int i = 0; i < views.Length; i++)
            {
                float r = views[i].Def != null ? (float)views[i].Def.reach : 12f;
                x -= r; views[i].transform.position = new Vector3(x, 0f, 0f); x -= r + gap;
            }
            views[0].groundRadius = Mathf.Max(400f, -x * 1.5f);
            Show(views, fresh ? "new scene" : "added to the open scene (it has unsaved changes, so no new scene was made)");
            Selection.activeGameObject = views[0].gameObject;
        }

        [MenuItem("Forge/Spire/Next Form", priority = 100)]
        public static void NextForm() { var v = Need(); v.StepForm(1); Show(new[] { v }, null); FrameRow(All()); }

        [MenuItem("Forge/Spire/Previous Form", priority = 101)]
        public static void PreviousForm() { var v = Need(); v.StepForm(-1); Show(new[] { v }, null); FrameRow(All()); }

        [MenuItem("Forge/Spire/Next Seed", priority = 102)]
        public static void NextSeed() { var all = NeedAll(); foreach (var v in all) v.StepSeed(1); Show(all, null); }

        [MenuItem("Forge/Spire/Next Look", priority = 103)]
        public static void NextLook() { var all = NeedAll(); foreach (var v in all) v.StepLook(1); Show(all, null); }

        [MenuItem("Forge/Spire/Toggle Solid", priority = 104)]
        public static void ToggleSolid() { var all = NeedAll(); bool on = !all[0].solid; foreach (var v in all) v.solid = on; Show(all, on ? "kit parts as solids" : "kit parts as lines"); }

        [MenuItem("Forge/Spire/Toggle Lines", priority = 105)]
        public static void ToggleLines() { var all = NeedAll(); bool on = !all[0].lines; foreach (var v in all) v.lines = on; Show(all, on ? "line art on" : "line art off"); }

        /// <summary>
        /// The main camera drawn off screen into an sRGB 8-bit texture and written as a PNG. The towers are told to stand still for it
        /// (their clock at 0: the camera at the start of its turn), so the same scene gives the same picture.
        /// </summary>
        [MenuItem("Forge/Spire/Save Still", priority = 120)]
        public static void SaveStill()
        {
            var all = All(); var cam = Camera.main;
            if (all.Length == 0) { Debug.LogWarning("Spire: no SpireView in the scene (Forge/Spire/Create Spire Scene makes one)."); return; }
            if (cam == null) { Debug.LogWarning("Spire: no camera tagged MainCamera."); return; }
            var first = Find();

            var wasAnimating = new bool[all.Length];
            var prevTarget = cam.targetTexture; var prevActive = RenderTexture.active;
            var rt = new RenderTexture(StillW, StillH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "SpireStill" };
            rt.Create();
            Texture2D tex = null; string path = null;
            try
            {
                for (int i = 0; i < all.Length; i++) { wasAnimating[i] = all[i].animateInEditMode; if (!Application.isPlaying) all[i].animateInEditMode = false; }
                cam.targetTexture = rt;
                FrameRow(all);   // the row's camera for this picture's shape
                // as the creature and flora stills are taken: issue the views' draws, then render; three times, so anything made on the first
                // pass (meshes, buffers, the camera's own history) is in place for the one that is kept
                for (int i = 0; i < 3; i++) { foreach (var v in all) v.Tick(); cam.Render(); }
                RenderTexture.active = rt;
                tex = new Texture2D(StillW, StillH, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, StillW, StillH), 0, 0);
                tex.Apply();
                string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Stills");
                Directory.CreateDirectory(dir);
                path = Path.Combine(dir, "spire-" + (all.Length > 1 ? "nine-" + first.LookName : first.StillName) + (first.solid ? "-solid" : "") + ".png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = prevTarget; RenderTexture.active = prevActive;
                for (int i = 0; i < all.Length; i++) all[i].animateInEditMode = wasAnimating[i];
                rt.Release(); Object.DestroyImmediate(rt);
                if (tex != null) Object.DestroyImmediate(tex);
            }
            FrameRow(all);
            foreach (var v in all) v.Tick();
            if (path != null) Debug.Log("Spire: still saved to " + path + " (" + StillW + " x " + StillH + "). " + first.status, first);
        }
    }
}
