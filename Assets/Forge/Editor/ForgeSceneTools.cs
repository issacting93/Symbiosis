// Saves the open scene without a dialog: an unnamed scene goes to Assets/Forge/Scenes/<first root object>-<time>.unity.
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Forge.EditorTools
{
    public static class ForgeSceneTools
    {
        [MenuItem("Forge/Scenes/Save Open Scene", priority = 5)]
        static void SaveOpen()
        {
            var scene = EditorSceneManager.GetActiveScene();
            string path = scene.path;
            if (string.IsNullOrEmpty(path))
            {
                Directory.CreateDirectory("Assets/Forge/Scenes");
                string name = "Scene";
                var roots = scene.GetRootGameObjects();
                foreach (var r in roots) if (!r.name.Contains("Camera") && !r.name.Contains("Light")) { name = r.name.Replace(" ", ""); break; }
                path = AssetDatabase.GenerateUniqueAssetPath("Assets/Forge/Scenes/" + name + ".unity");
            }
            bool ok = EditorSceneManager.SaveScene(scene, path);
            Debug.Log("Forge: scene " + (ok ? "saved to " : "NOT saved to ") + path);
        }

        // Renders the main camera of whatever scene is open to <project>/Stills/scene-<name>.png (no Game view needed).
        [MenuItem("Forge/Scenes/Save Still Of Open Scene", priority = 6)]
        static void SaveStill()
        {
            var cam = Camera.main;
            if (cam == null) { Debug.LogWarning("Forge: no camera tagged MainCamera in the open scene."); return; }
            const int w = 1920, h = 1200;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            var all = Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            for (int i = 0; i < 1; i++)
            {
                foreach (var m in all) if (m != null && m.isActiveAndEnabled && m.GetType().Namespace != null && m.GetType().Namespace.StartsWith("Forge"))
                    { m.SendMessage("Update", SendMessageOptions.DontRequireReceiver); m.SendMessage("LateUpdate", SendMessageOptions.DontRequireReceiver); }
                cam.Render();
            }
            cam.targetTexture = old;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Stills"));
            Directory.CreateDirectory(dir);
            string name = EditorSceneManager.GetActiveScene().name;
            if (string.IsNullOrEmpty(name)) name = "untitled";
            string path = Path.Combine(dir, "scene-" + name + "-" + System.DateTime.Now.ToString("HHmmss") + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release(); Object.DestroyImmediate(rt);
            Debug.Log("Forge: still saved to " + path);
        }
    }
}
