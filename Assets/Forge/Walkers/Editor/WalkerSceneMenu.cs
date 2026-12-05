// Forge.Walkers (Editor): the Forge/Walkers menu. Everything a walker scene needs can be done from here, with no dialog and no
// Inspector: make the scene, step through the roster, step the body by a known amount of time, shove it, drop it, show its bones,
// change the floor, stand the camera, save a still, and flip the debugging switches.
//
//   Forge/Walkers/Create Walker Scene         a new scene: a camera set up so nothing alters the colours, a floor grid, one WalkerView
//                                             (built, settled on its legs, the camera stood close on it)
//   Forge/Walkers/Next Walker, Previous Walker
//   Forge/Walkers/Advance/1 Second, 5 Seconds the body stepped by exactly that much, in one call (wandering); the same walk every time
//   Forge/Walkers/Shove, Drop, Toggle Show Bones, Toggle Pause, Terrain/Next
//   Forge/Walkers/Frame Selected Walker       the camera stood close on the walker (Frame/As Web Body Page: where body.html stands it)
//   Forge/Walkers/Save Still                  <project>/Stills/walker-<key>-<n>.png, rendered offscreen now
//   Forge/Walkers/Save Still (Next Frame)     the same, taken inside the view's next Update (see SaveStillNextFrame)
//   Forge/Walkers/Debug/...                   Toggle Transpose Bones, Web Handedness, CPU Leg Skinning, Lines Over Solids, Look, Solids,
//                                             Lines; Log Status
// Each item acts on the selected WalkerView, or the first one in the scene, and writes one line to the Console saying what it did.
using System.IO;
using Forge.Kit;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Forge.Walkers.EditorTools
{
    public static class WalkerSceneMenu
    {
        const string DatabasePath = "Assets/Forge/Generated/ForgeDatabase.asset";
        const string PolysPath = "Assets/Forge/Walkers/Resources/ForgeWalkerPolys.json";
        const string MaterialFolder = "Assets/Forge/Walkers/Materials";
        const string CoreMaterialPath = MaterialFolder + "/WalkerCore.mat";
        const string LinesMaterialPath = MaterialFolder + "/WalkerLines.mat";
        const string DefaultWalker = "pincer";
        const string KeepFolder = "Assets/Forge/Scenes";

        // body.html: the stage's clear colour is #121214, the camera a 38 degree perspective, standing at head + (2.3, 1.8, 2.6) * size and
        // looking at the head at 0.6 of its height
        static readonly Color Background = new Color(0x12 / 255f, 0x12 / 255f, 0x14 / 255f, 1f);
        const float Fov = 38f;
        /// <summary>The close framing: the walker's box (WalkerView.WorldBounds) fills this share of the frame.</summary>
        public const float FitMargin = 0.8f;
        const int StillW = 1920, StillH = 1200;

        // ---------------------------------------------------------------------------------------------------- the scene

        [MenuItem("Forge/Walkers/Create Walker Scene", priority = 70)]
        public static void CreateScene()
        {
            // No dialog: a scene with unsaved changes is kept as a copy (its own file is left as it was), then replaced.
            KeepUnsavedScenes();

            var db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            if (db == null) Debug.LogWarning("Walkers: " + DatabasePath + " not found. Run Forge/Import Data, then run this menu again.");
            var polys = AssetDatabase.LoadAssetAtPath<TextAsset>(PolysPath);
            if (polys == null) Debug.LogWarning("Walkers: " + PolysPath + " not found: parts drawn with curves will be close to the web's, not equal.");

            Material core, lines;
            if (!EnsureMaterials(out core, out lines))
                Debug.LogError("Walkers: shader Forge/WalkerCore or Forge/WalkerLines was not found. Check Assets/Forge/Walkers/Shaders for compile errors.");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // NewScene unloads unused assets, which destroys what was loaded above: load them again
            db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            polys = AssetDatabase.LoadAssetAtPath<TextAsset>(PolysPath);
            EnsureMaterials(out core, out lines);

            var camGo = new GameObject("Walker Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            SetUpCamera(cam);

            var go = new GameObject("Walker");
            var view = go.AddComponent<WalkerView>();
            view.database = db;
            view.polys = polys;
            view.coreMaterial = core;
            view.lineMaterial = lines;
            view.walkerKey = DefaultWalker;
            view.followCamera = cam;
            view.Rebuild();   // the view already tried (and failed) to build when it was added, before these fields were set
            // Built now, and settled: the body is stepped in place (WalkerView.settleOnBuild seconds, headless) before anything is drawn,
            // so the first frame, and a still taken straight away, shows it standing on its legs.
            bool built = view.BuildNow();

            Frame(cam, view);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = go;
            Kick();
            Debug.Log("Walkers: scene made, showing '" + DefaultWalker + "'" + (built ? ", settled " + view.settleOnBuild.ToString("0.#") + " s. " + view.Status : ". The walker did NOT build: " + view.Status) +
                      " The scene is not saved yet (Forge/Scenes/Save Open Scene).");
        }

        // every open scene with unsaved changes is written, as a copy, under Assets/Forge/Scenes: nothing is lost and nothing is asked
        static void KeepUnsavedScenes()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (!s.IsValid() || !s.isLoaded || !s.isDirty) continue;
                if (s.GetRootGameObjects().Length == 0) continue;   // an empty untitled scene: nothing to keep
                if (!AssetDatabase.IsValidFolder(KeepFolder)) { Directory.CreateDirectory(KeepFolder); AssetDatabase.Refresh(); }
                string name = string.IsNullOrEmpty(s.name) ? "Untitled" : s.name;
                string path = AssetDatabase.GenerateUniqueAssetPath(KeepFolder + "/" + name + "-unsaved.unity");
                bool ok = EditorSceneManager.SaveScene(s, path, true);
                if (ok) Debug.Log("Walkers: the open scene '" + name + "' had unsaved changes: a copy was kept at " + path + " (its own file is unchanged).");
                else Debug.LogWarning("Walkers: the open scene '" + name + "' had unsaved changes and a copy could NOT be written to " + path + ".");
            }
        }

        /// <summary>The camera as the web page's canvas: nothing between the shaders' output and the screen (no post-processing, no anti-aliasing, no dithering).</summary>
        public static void SetUpCamera(Camera cam)
        {
            if (cam == null) return;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            cam.fieldOfView = Fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 200f;
            cam.allowHDR = true;      // an intermediate colour texture, which ForgeDisplayFeature composites into when it is installed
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

        // ---------------------------------------------------------------------------------------------------- the camera

        /// <summary>Stands the camera close on the view's walker, seen from the side the body page sees it from.</summary>
        public static void Frame(Camera cam, WalkerView view) { Frame(cam, view, false); }

        /// <summary>
        /// asWebPage: exactly where the body page's camera stands (head + (2.3, 1.8, 2.6) * size, looking at the head at 0.6 of its height;
        /// behind the tower's open side when the tower is up). That page shows line drawings in half a window, and at that distance a walker
        /// is small in a full frame. Otherwise (the default): the same direction, as close as keeps the whole walker in
        /// view (WalkerView.WorldBounds), looking at its middle.
        /// </summary>
        public static void Frame(Camera cam, WalkerView view, bool asWebPage)
        {
            if (cam == null || view == null) return;
            Vector3 head; float size;
            view.Framing(out head, out size);   // before the walker has built: the view's own position, and the smallest size
            var tr = view.transform;
            // the page's offsets are in the walkers' space; with the web's handedness kept, x is negated on the way to Unity's
            float sx = view.webHandedness ? -1f : 1f;
            bool tower = view.terrain == WalkerTerrain.Tower;
            Vector3 off = tower ? new Vector3(2.2f * sx, 2.4f, -5.2f) : new Vector3(2.3f * sx, 1.8f, 2.6f);
            float groundY = tr.position.y;
            Vector3 look = new Vector3(head.x, groundY + (head.y - groundY) * (tower ? 0.95f : 0.6f), head.z);
            Vector3 pos = head + tr.TransformDirection(off) * size;
            var pts = new System.Collections.Generic.List<Vector3>();
            if (!asWebPage && view.OutlinePoints(pts))
            {
                FitCamera(pts, tr.TransformDirection(off).normalized, tr.up, cam.aspect > 0.01f ? cam.aspect : (float)StillW / StillH, cam.nearClipPlane, out pos, out look);
            }
            Undo.RecordObject(cam.transform, "Frame walker");
            Undo.RecordObject(cam, "Frame walker");
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(look - pos, tr.up);
            cam.fieldOfView = Fov;
            view.ResetFollow();
        }

        /// <summary>
        /// Where a camera of the walkers' field of view stands to see all the points, as close as keeps them inside FitMargin of the frame,
        /// looking along -dir (dir: from the walker toward the camera). The view axis passes through the middle of what is seen, so the
        /// walker sits in the middle of the frame.
        /// </summary>
        public static void FitCamera(System.Collections.Generic.List<Vector3> pts, Vector3 dir, Vector3 worldUp, float aspect, float near, out Vector3 pos, out Vector3 look)
        {
            Vector3 right = Vector3.Cross(worldUp, -dir).normalized, up = Vector3.Cross(-dir, right);
            float tanV = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad) * FitMargin, tanH = tanV * Mathf.Max(0.1f, aspect);
            // the middle of the points as the camera sees them: across, up, and toward it
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue, d1 = float.MinValue;
            for (int i = 0; i < pts.Count; i++)
            {
                float x = Vector3.Dot(pts[i], right), y = Vector3.Dot(pts[i], up), d = Vector3.Dot(pts[i], dir);
                if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; if (d > d1) d1 = d;
            }
            float cx = (x0 + x1) * 0.5f, cy = (y0 + y1) * 0.5f;
            // the camera sits on the line (cx, cy) at a distance along dir where every point is inside the frame
            float at = d1 + near * 4f;
            for (int i = 0; i < pts.Count; i++)
            {
                float x = Vector3.Dot(pts[i], right) - cx, y = Vector3.Dot(pts[i], up) - cy, d = Vector3.Dot(pts[i], dir);
                at = Mathf.Max(at, d + Mathf.Abs(y) / tanV);
                at = Mathf.Max(at, d + Mathf.Abs(x) / tanH);
            }
            pos = right * cx + up * cy + dir * at;
            look = pos - dir;
        }

        [MenuItem("Forge/Walkers/Frame Selected Walker", priority = 71)]
        static void FrameSelected() { FrameMenu(false); }

        [MenuItem("Forge/Walkers/Frame/As Web Body Page", priority = 72)]
        static void FrameAsWeb() { FrameMenu(true); }

        static void FrameMenu(bool asWebPage)
        {
            var view = Find(); if (view == null) return;
            var cam = CameraOf(view); if (cam == null) return;
            Frame(cam, view, asWebPage);
            Kick();
            Debug.Log("Walkers: camera " + (asWebPage ? "stood where the web's body page stands it" : "stood close on the walker") + " (" + view.walkerKey + ").");
        }

        // ---------------------------------------------------------------------------------------------------- which walker

        [MenuItem("Forge/Walkers/Next Walker", priority = 80)]
        static void NextWalker() { Pick(1); }

        [MenuItem("Forge/Walkers/Previous Walker", priority = 81)]
        static void PreviousWalker() { Pick(-1); }

        static void Pick(int delta)
        {
            var view = Find(); if (view == null) return;
            int n = WalkerRoster.All.Length, i = WalkerRoster.IndexOf(view.walkerKey);
            i = (((i < 0 ? 0 : i + delta) % n) + n) % n;
            Undo.RecordObject(view, "Change walker");
            view.SetWalker(WalkerRoster.All[i].key);
            EditorUtility.SetDirty(view);
            bool built = view.BuildNow();   // built and settled now, so the camera can be stood on it and a still can follow at once
            var cam = CameraOf(view, false);
            if (built && cam != null) Frame(cam, view);
            Kick();
            Debug.Log("Walkers: " + (i + 1) + " of " + n + ", '" + WalkerRoster.All[i].key + "' (" + WalkerRoster.All[i].name + "). " + (built ? view.Status : "It did NOT build: " + view.Status));
        }

        // ---------------------------------------------------------------------------------------------------- moving it

        [MenuItem("Forge/Walkers/Advance/1 Second", priority = 90)]
        static void Advance1() { Advance(1); }

        [MenuItem("Forge/Walkers/Advance/5 Seconds", priority = 91)]
        static void Advance5() { Advance(5); }

        static void Advance(double seconds)
        {
            var view = Find(); if (view == null) return;
            if (!view.Advance(seconds)) { Debug.LogWarning("Walkers: not advanced, the walker is not built: " + view.Status); return; }
            var cam = CameraOf(view, false);
            if (cam != null) Frame(cam, view);   // it has walked and turned: stand the camera on it again, so a still that follows has all of it
            Kick();
            Debug.Log("Walkers: '" + view.walkerKey + "' stepped " + seconds.ToString("0.#") + " s (" + view.steering + "). " + Where(view));
        }

        [MenuItem("Forge/Walkers/Shove", priority = 100)]
        static void Shove()
        {
            var view = Find(); if (view == null) return;
            view.Shove(); Kick();
            Debug.Log("Walkers: '" + view.walkerKey + "' shoved" + (view.paused ? " (paused: Advance to see it stagger)." : "."));
        }

        [MenuItem("Forge/Walkers/Drop", priority = 101)]
        static void Drop()
        {
            var view = Find(); if (view == null) return;
            view.Drop(); Kick();
            Debug.Log("Walkers: '" + view.walkerKey + "' lifted and let fall" + (view.paused ? " (paused: Advance to see it land)." : "."));
        }

        [MenuItem("Forge/Walkers/Toggle Show Bones", priority = 102)]
        static void ToggleBones()
        {
            var view = Find(); if (view == null) return;
            Undo.RecordObject(view, "Show bones"); view.showBones = !view.showBones; EditorUtility.SetDirty(view); Kick();
            Debug.Log("Walkers: show bones " + OnOff(view.showBones) + " (chunks blue, piece frames white, bones amber, planted feet green; drawn over everything, so a still shows them).");
        }

        [MenuItem("Forge/Walkers/Toggle Pause", priority = 103)]
        static void TogglePause()
        {
            var view = Find(); if (view == null) return;
            Undo.RecordObject(view, "Pause walker"); view.paused = !view.paused; EditorUtility.SetDirty(view); Kick();
            Debug.Log("Walkers: " + (view.paused ? "paused: the body moves only by Forge/Walkers/Advance." : "walking again."));
        }

        [MenuItem("Forge/Walkers/Terrain/Next", priority = 110)]
        static void NextTerrain()
        {
            var view = Find(); if (view == null) return;
            Undo.RecordObject(view, "Change terrain");
            view.terrain = (WalkerTerrain)(((int)view.terrain + 1) % 3);
            EditorUtility.SetDirty(view);
            bool built = view.BuildNow();   // a new floor: the body is set down on it again, and settled
            var cam = CameraOf(view, false);
            if (built && cam != null) Frame(cam, view);
            Kick();
            bool climbs = view.Rig != null && view.Rig.def.climb;
            Debug.Log("Walkers: terrain " + view.terrain + (view.terrain == WalkerTerrain.Tower && !climbs ? " (this walker does not climb: it gets the hills, with no tower)" : "") + ". " + (built ? "" : "It did NOT build: " + view.Status));
        }

        // ---------------------------------------------------------------------------------------------------- stills

        /// <summary>
        /// Renders the walker's camera offscreen, now, to (project)/Stills/walker-(key)-(n).png: the view's draws are issued ONCE, then the
        /// camera is rendered three times (the first renders of a new target can lack what later ones have) into an sRGB ARGB32 texture.
        /// The body is not stepped. Once, not once a render: draws stay queued until the frame ends, so issuing them before every render
        /// stacks them, and a see-through look blended three times over is far brighter than it should be.
        /// </summary>
        [MenuItem("Forge/Walkers/Save Still", priority = 120)]
        public static void SaveStill()
        {
            var view = Find(); if (view == null) return;
            var cam = CameraOf(view); if (cam == null) return;
            if (!view.DrawNow()) { Debug.LogWarning("Walkers: no still, the walker is not built: " + view.Status); return; }
            string path = Capture(cam, view);
            Kick();
            if (path != null) Debug.Log("Walkers: still saved to " + path + "  (" + Where(view) + ")");
        }

        /// <summary>
        /// The same still, taken inside the view's own next Update, straight after it has drawn: at that moment exactly one copy of the walker
        /// is queued whatever the editor did before. If this still and Save Still differ in how bright a see-through body is, this one is
        /// right. It is written a moment after the menu returns (when the editor next runs its update).
        /// </summary>
        [MenuItem("Forge/Walkers/Save Still (Next Frame)", priority = 121)]
        public static void SaveStillNextFrame()
        {
            var view = Find(); if (view == null) return;
            var cam = CameraOf(view); if (cam == null) return;
            System.Action<WalkerView> once = null;
            once = v =>
            {
                v.Drawn -= once;
                string path = Capture(cam, v);
                if (path != null) Debug.Log("Walkers: still (taken in the view's update) saved to " + path + "  (" + Where(v) + ")");
            };
            view.Drawn += once;
            Kick();
            Debug.Log("Walkers: a still will be saved at the view's next update.");
        }

        // three renders into an sRGB ARGB32 target, read back, written as PNG; null when it failed. Issues no draws itself.
        static string Capture(Camera cam, WalkerView view)
        {
            if (cam == null) return null;
            var rt = new RenderTexture(StillW, StillH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var old = cam.targetTexture;
            Texture2D tex = null; string path = null;
            try
            {
                cam.targetTexture = rt;
                for (int i = 0; i < 3; i++) cam.Render();
                cam.targetTexture = old;
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex = new Texture2D(StillW, StillH, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, StillW, StillH), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Stills"));
                Directory.CreateDirectory(dir);
                string key = string.IsNullOrEmpty(view.walkerKey) ? "walker" : view.walkerKey;
                int n = 1;
                while (File.Exists(Path.Combine(dir, "walker-" + key + "-" + n + ".png"))) n++;
                path = Path.Combine(dir, "walker-" + key + "-" + n + ".png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            catch (System.Exception e)
            {
                Debug.LogError("Walkers: the still could not be saved: " + e.Message);
                path = null;
            }
            finally
            {
                cam.targetTexture = old;
                if (tex != null) Object.DestroyImmediate(tex);
                rt.Release(); Object.DestroyImmediate(rt);
            }
            return path;
        }

        // ---------------------------------------------------------------------------------------------------- debugging switches

        [MenuItem("Forge/Walkers/Debug/Toggle Transpose Bones", priority = 200)]
        static void ToggleTranspose()
        {
            var view = Find(); if (view == null) return;
            Undo.RecordObject(view, "Transpose bones"); view.transposeBones = !view.transposeBones; EditorUtility.SetDirty(view); Kick();
            Debug.Log("Walkers: bone matrices uploaded " + (view.transposeBones ? "TRANSPOSED (debugging: expect the walker collapsed and smeared at the floor's middle; if instead this looks right, the platform reads the buffer row by row)" : "as Matrix4x4 lays them out (the normal setting)") + ".");
        }

        [MenuItem("Forge/Walkers/Debug/Toggle Web Handedness", priority = 201)]
        static void ToggleHandedness()
        {
            var view = Find(); if (view == null) return;
            Undo.RecordObject(view, "Web handedness"); view.webHandedness = !view.webHandedness; EditorUtility.SetDirty(view);
            var cam = CameraOf(view, false);
            if (view.BuildNow() && cam != null) Frame(cam, view);
            Kick();
            Debug.Log("Walkers: web handedness " + OnOff(view.webHandedness) + (view.webHandedness ? " (the normal setting: x negated on the way to Unity, nothing mirrored)." : " (debugging: the web's scene in a mirror)."));
        }

        [MenuItem("Forge/Walkers/Debug/Toggle CPU Leg Skinning", priority = 202)]
        static void ToggleCpuLegs()
        {
            var view = Find(); if (view == null) return;
            Undo.RecordObject(view, "Leg skinning"); view.gpuSkinning = !view.gpuSkinning; EditorUtility.SetDirty(view); Kick();
            Debug.Log("Walkers: legs skinned " + (view.gpuSkinning ? "in the vertex shader from the bone buffer (the normal setting)." : "on the CPU every frame (debugging: the web's own path; the legs should look the same)."));
        }

        [MenuItem("Forge/Walkers/Debug/Toggle Lines Over Solids", priority = 203)]
        static void ToggleLinesOver() { var view = Find(); if (view == null) return; Undo.RecordObject(view, "Lines over solids"); view.linesOverSolids = !view.linesOverSolids; Apply(view, "lines drawn over the solids with no depth test (as on the web) " + OnOff(view.linesOverSolids)); }

        [MenuItem("Forge/Walkers/Debug/Toggle Look", priority = 204)]
        static void ToggleLook() { var view = Find(); if (view == null) return; Undo.RecordObject(view, "Wear look"); view.wearLook = !view.wearLook; Apply(view, "species look " + OnOff(view.wearLook) + (view.wearLook ? "" : " (the plain lit solid in the walker's own colour: opaque, so the shape reads)")); }

        [MenuItem("Forge/Walkers/Debug/Toggle Solids", priority = 205)]
        static void ToggleSolids() { var view = Find(); if (view == null) return; Undo.RecordObject(view, "Solids"); bool on = !(view.solids || view.legSolids); view.solids = on; view.legSolids = on; Apply(view, "solids (body pieces and legs) " + OnOff(on)); }

        [MenuItem("Forge/Walkers/Debug/Toggle Lines", priority = 206)]
        static void ToggleLines() { var view = Find(); if (view == null) return; Undo.RecordObject(view, "Lines"); view.lines = !view.lines; Apply(view, "line art " + OnOff(view.lines)); }

        [MenuItem("Forge/Walkers/Debug/Log Status", priority = 220)]
        static void LogStatus()
        {
            var view = Find(); if (view == null) return;
            var cam = CameraOf(view, false);
            Debug.Log("Walkers: '" + view.walkerKey + "'. " + view.Status + " | " + Where(view) +
                      " | terrain " + view.terrain + ", steering " + view.steering + ", paused " + OnOff(view.paused) + ", bones " + OnOff(view.showBones) + ", transposeBones " + OnOff(view.transposeBones) +
                      ", webHandedness " + OnOff(view.webHandedness) + ", gpuSkinning " + OnOff(view.gpuSkinning) + ", linesOverSolids " + OnOff(view.linesOverSolids) + ", wearLook " + OnOff(view.wearLook) +
                      " | " + (view.DisplayFeatureRunning ? "drawn through ForgeDisplayFeature" : "drawn by the forward passes") +
                      (cam != null ? " | camera at " + cam.transform.position.ToString("0.00") + ", fov " + cam.fieldOfView.ToString("0") : " | no camera"));
        }

        // a switch read when the look is applied: apply it now
        static void Apply(WalkerView view, string what)
        {
            EditorUtility.SetDirty(view);
            bool ok = view.BuildNow();
            Kick();
            Debug.Log("Walkers: " + what + "." + (ok ? "" : " The walker did NOT build: " + view.Status));
        }

        // ---------------------------------------------------------------------------------------------------- helpers

        static WalkerView Find()
        {
            var view = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<WalkerView>() : null;
            if (view == null) view = Object.FindAnyObjectByType<WalkerView>();
            if (view == null) Debug.LogWarning("Walkers: no WalkerView in the scene (Forge/Walkers/Create Walker Scene makes one).");
            return view;
        }

        static Camera CameraOf(WalkerView view, bool warn = true)
        {
            var cam = view.followCamera != null ? view.followCamera : Camera.main;
            if (cam == null && warn) Debug.LogWarning("Walkers: no camera (set Follow Camera on the WalkerView, or tag one MainCamera).");
            return cam;
        }

        static void Kick()
        {
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }

        static string OnOff(bool b) { return b ? "on" : "off"; }

        static string Where(WalkerView view)
        {
            var body = view.Body; if (body == null) return "not built";
            var h = body.skel.segs[0].o; int legs = 0, down = 0;
            foreach (var L in body.skel.limbs) if (L.kind == Forge.Motion.LimbKind.Leg) { legs++; if (L.planted) down++; }
            return "head at (" + h.x.ToString("0.00") + ", " + h.y.ToString("0.00") + ", " + h.z.ToString("0.00") + ") in its own space, standing height " + view.Rig.def.segs[0].h.ToString("0.00") +
                   ", " + down + " of " + legs + " feet down, gait " + view.GaitNow;
        }

        /// <summary>Makes (or loads) the two material assets under Assets/Forge/Walkers/Materials. False when a shader is missing.</summary>
        public static bool EnsureMaterials(out Material core, out Material lines)
        {
            core = AssetDatabase.LoadAssetAtPath<Material>(CoreMaterialPath);
            lines = AssetDatabase.LoadAssetAtPath<Material>(LinesMaterialPath);
            if (core != null && lines != null) return true;
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
            {
                Directory.CreateDirectory(MaterialFolder);
                AssetDatabase.Refresh();
            }
            if (core == null)
            {
                var sh = Shader.Find("Forge/WalkerCore");
                if (sh != null) { core = new Material(sh) { name = "WalkerCore" }; AssetDatabase.CreateAsset(core, CoreMaterialPath); }
            }
            if (lines == null)
            {
                var sh = Shader.Find("Forge/WalkerLines");
                if (sh != null) { lines = new Material(sh) { name = "WalkerLines" }; AssetDatabase.CreateAsset(lines, LinesMaterialPath); }
            }
            AssetDatabase.SaveAssets();
            return core != null && lines != null;
        }
    }
}
