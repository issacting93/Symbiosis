// Forge.Maw (Editor): the Forge/Maw menu. Everything the Maw's test range needs can be done from here, with no dialog, no Inspector and
// without the Game or Scene window in front: make the scene, hand the Maw to a script, step the game by a known amount of time, save a still.
//
//   Forge/Maw/Create Maw Range Scene      a new scene: the follow camera, a floor grid, the Maw (its body drawn by a WalkerView, its game
//                                         by a MawController), and the range's dummies: still ones inside and beyond its reach, one too
//                                         big for its mouth, two slow movers
//   Forge/Maw/Advance/0.1 Second, 1 Second, 5 Seconds
//                                         the game stepped by exactly that much game time, in one call, driven by the script that is set;
//                                         the same every time from the same start. The camera is carried along
//   Forge/Maw/Script/Walk Forward         it walks the way it faces
//   Forge/Maw/Script/Stop                 it lets go (the stop is timed: the readout's "stop")
//   Forge/Maw/Script/Lunge At Nearest     it walks in on the nearest dummy it may eat, coils until the indicator says it hits, and strikes
//   Forge/Maw/Script/Autopilot            the web's brain: strike what is in reach, stalk what is not
//   Forge/Maw/Script/Hand                 back to the keyboard, pointer and gamepad (Play mode)
//   Forge/Maw/Save Still                  <project>/Stills/maw-<n>.png: the main camera rendered offscreen now
//   Forge/Maw/Log Readout, Reset Range, Toggle Live In Edit Mode
// Each item acts on the MawController in the open scene, and writes one line to the Console saying what it did and the readout
// (state, charge, lock, the last strike, hits and misses, speed, the last measured stop).
using System.IO;
using Forge.Kit;
using Forge.Walkers;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Forge.Maw.EditorTools
{
    public static class MawMenu
    {
        const string DatabasePath = "Assets/Forge/Generated/ForgeDatabase.asset";
        const string PolysPath = "Assets/Forge/Walkers/Resources/ForgeWalkerPolys.json";
        const string KeepFolder = "Assets/Forge/Scenes";
        static readonly Color Background = new Color(0x12 / 255f, 0x12 / 255f, 0x14 / 255f, 1f);   // the web stage's #121214
        const int StillW = 1920, StillH = 1200;

        // ---------------------------------------------------------------------------------------------------- the scene

        [MenuItem("Forge/Maw/Create Maw Range Scene", priority = 60)]
        public static void CreateScene()
        {
            KeepUnsavedScenes();   // no dialog: a scene with unsaved changes is kept as a copy, then replaced
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // NewScene unloads unused assets: load what the scene needs only now
            var db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            if (db == null) Debug.LogWarning("Maw: " + DatabasePath + " not found. Run Forge/Import Data, then run this menu again.");
            var polys = AssetDatabase.LoadAssetAtPath<TextAsset>(PolysPath);
            if (polys == null) Debug.LogWarning("Maw: " + PolysPath + " not found: parts drawn with curves will be close to the web's, not equal.");

            var camGo = new GameObject("Maw Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            SetUpCamera(cam);
            var follow = camGo.AddComponent<MawCamera>();

            var go = new GameObject("Maw");
            var view = go.AddComponent<WalkerView>();
            view.database = db; view.polys = polys; view.walkerKey = "maw";
            view.paused = true; view.steering = WalkerSteering.Stand; view.settleOnBuild = 0f; view.mawCarry = 0f; view.floorGrid = true;
            view.Rebuild();   // the view already tried (and failed) to build when it was added, before these fields were set
            var maw = go.AddComponent<MawController>();
            maw.body = "maw"; maw.range = true; maw.followCamera = follow; maw.controlCamera = cam; maw.script = MawScript.Hand;
            follow.maw = maw;

            bool built = maw.BuildNow();
            if (built) follow.Snap();
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = go;
            Kick();
            Debug.Log("Maw: range scene made. " + (built ? maw.Status : "The Maw did NOT build: " + maw.Status) +
                      " Enter Play to drive it by hand, or use Forge/Maw/Script and Forge/Maw/Advance. The scene is not saved yet (Forge/Scenes/Save Open Scene).");
        }

        // every open scene with unsaved changes is written, as a copy, under Assets/Forge/Scenes: nothing is lost and nothing is asked
        static void KeepUnsavedScenes()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (!s.IsValid() || !s.isLoaded || !s.isDirty) continue;
                if (s.GetRootGameObjects().Length == 0) continue;
                if (!AssetDatabase.IsValidFolder(KeepFolder)) { Directory.CreateDirectory(KeepFolder); AssetDatabase.Refresh(); }
                string name = string.IsNullOrEmpty(s.name) ? "Untitled" : s.name;
                string path = AssetDatabase.GenerateUniqueAssetPath(KeepFolder + "/" + name + "-unsaved.unity");
                bool ok = EditorSceneManager.SaveScene(s, path, true);
                if (ok) Debug.Log("Maw: the open scene '" + name + "' had unsaved changes: a copy was kept at " + path + " (its own file is unchanged).");
                else Debug.LogWarning("Maw: the open scene '" + name + "' had unsaved changes and a copy could NOT be written to " + path + ".");
            }
        }

        // the camera as the web page's canvas: nothing between the shaders' output and the screen
        static void SetUpCamera(Camera cam)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            cam.fieldOfView = (float)MawCameraLogic.FovDeg;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 400f;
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

        // ---------------------------------------------------------------------------------------------------- stepping

        [MenuItem("Forge/Maw/Advance/0.1 Second", priority = 70)]
        static void Advance01() { Advance(0.1); }
        [MenuItem("Forge/Maw/Advance/1 Second", priority = 71)]
        static void Advance1() { Advance(1); }
        [MenuItem("Forge/Maw/Advance/5 Seconds", priority = 72)]
        static void Advance5() { Advance(5); }

        static void Advance(double seconds)
        {
            var maw = Find(); if (maw == null) return;
            if (!maw.Advance(seconds)) { Debug.LogWarning("Maw: not advanced, it is not built: " + maw.Status); return; }
            Kick();
            Debug.Log("Maw: stepped " + seconds.ToString("0.##") + " s of game time. " + maw.Readout);
        }

        [MenuItem("Forge/Maw/Script/Walk Forward", priority = 80)]
        static void ScriptWalk() { Script(MawScript.WalkForward, "it walks the way it faces"); }
        [MenuItem("Forge/Maw/Script/Stop", priority = 81)]
        static void ScriptStop() { Script(MawScript.Stop, "it lets go (Advance, and the readout's 'stop' is the time it took to brake)"); }
        [MenuItem("Forge/Maw/Script/Lunge At Nearest", priority = 82)]
        static void ScriptLunge() { Script(MawScript.LungeAtNearest, "it goes for the nearest dummy it may eat: walks in, coils, strikes"); }
        [MenuItem("Forge/Maw/Script/Autopilot", priority = 83)]
        static void ScriptAuto() { Script(MawScript.Autopilot, "the web's brain drives it"); }
        [MenuItem("Forge/Maw/Script/Hand", priority = 84)]
        static void ScriptHand() { Script(MawScript.Hand, "the keyboard, pointer and gamepad drive it (Play mode)"); }

        static void Script(MawScript s, string what)
        {
            var maw = Find(); if (maw == null) return;
            Undo.RecordObject(maw, "Maw script");
            maw.SetScript(s);
            EditorUtility.SetDirty(maw);
            Kick();
            bool live = Application.isPlaying || maw.animateInEditMode;
            Debug.Log("Maw: script " + s + ": " + what + (live && !maw.paused ? "." : ". It is held still: step it with Forge/Maw/Advance.") + " " + maw.Readout);
        }

        [MenuItem("Forge/Maw/Log Readout", priority = 90)]
        static void LogReadout()
        {
            var maw = Find(); if (maw == null) return;
            Debug.Log("Maw: " + maw.Readout + "\n" + maw.Status);
        }

        [MenuItem("Forge/Maw/Reset Range", priority = 91)]
        static void ResetRange()
        {
            var maw = Find(); if (maw == null) return;
            maw.ResetRange();
            if (maw.followCamera != null) maw.followCamera.Snap();
            Kick();
            Debug.Log("Maw: the range stood up afresh, the Maw back where it began. " + maw.Status);
        }

        [MenuItem("Forge/Maw/Toggle Live In Edit Mode", priority = 92)]
        static void ToggleLive()
        {
            var maw = Find(); if (maw == null) return;
            Undo.RecordObject(maw, "Maw live in edit mode");
            maw.animateInEditMode = !maw.animateInEditMode;
            EditorUtility.SetDirty(maw);
            Kick();
            Debug.Log("Maw: in Edit mode it " + (maw.animateInEditMode ? "plays the script that is set, in real time." : "is held still: it moves only by Forge/Maw/Advance."));
        }

        // ---------------------------------------------------------------------------------------------------- stills

        /// <summary>Renders the main camera offscreen, now, to (project)/Stills/maw-(n).png. The game is not stepped. The draws are issued once
        /// (the Maw's own and its body's), then the camera is rendered three times (the first renders of a new target can lack what later ones
        /// have) into an sRGB ARGB32 texture. Once, not once a render: draws stay queued until the frame ends, so issuing them before every
        /// render would stack them.</summary>
        [MenuItem("Forge/Maw/Save Still", priority = 100)]
        public static void SaveStill()
        {
            var maw = Find(); if (maw == null) return;
            var cam = Camera.main;
            if (cam == null && maw.followCamera != null) cam = maw.followCamera.GetComponent<Camera>();
            if (cam == null) { Debug.LogWarning("Maw: no still, there is no camera tagged MainCamera in the open scene."); return; }
            if (!maw.Ready && !maw.BuildNow()) { Debug.LogWarning("Maw: no still, it is not built: " + maw.Status); return; }
            if (maw.followCamera != null) maw.followCamera.Follow(0);
            maw.Present();
            if (maw.View != null) maw.View.DrawNow();

            var rt = new RenderTexture(StillW, StillH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var oldTarget = cam.targetTexture;
            cam.targetTexture = rt;
            for (int i = 0; i < 3; i++) cam.Render();
            cam.targetTexture = oldTarget;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(StillW, StillH, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, StillW, StillH), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Stills"));
            Directory.CreateDirectory(dir);
            int n = 1; while (File.Exists(Path.Combine(dir, "maw-" + n + ".png"))) n++;
            string path = Path.Combine(dir, "maw-" + n + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release(); Object.DestroyImmediate(rt);
            Kick();
            Debug.Log("Maw: still saved to " + path + "  (" + maw.Readout + ")");
        }

        // ---------------------------------------------------------------------------------------------------- helpers

        static MawController Find()
        {
            MawController maw = null;
            var sel = Selection.activeGameObject;
            if (sel != null) maw = sel.GetComponent<MawController>();
            if (maw == null) maw = Object.FindAnyObjectByType<MawController>();
            if (maw == null) Debug.LogWarning("Maw: no MawController in the open scene. Run Forge/Maw/Create Maw Range Scene first.");
            return maw;
        }

        // ask the editor for a frame, so the Scene and Game views show what was just done
        static void Kick()
        {
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }
    }
}
