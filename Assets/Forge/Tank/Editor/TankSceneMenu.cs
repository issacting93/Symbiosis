// Forge.Tank (Editor): Forge/Tank/Create Tank Scene — a new scene with a camera set up as the Specimen scene's is (black, nothing
// between the shaders and the screen), a TankView of 60 creatures of the default mix with the food web and species files assigned
// from Assets/Forge/Data, the tank camera, a steered creature, the floor marks and the readout. Press Play to see it.
using System.Collections.Generic;
using System.IO;
using Forge.Kit;
using Forge.Specimen.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Forge.Tank.EditorTools
{
    public static class TankSceneMenu
    {
        const string DatabasePath = "Assets/Forge/Generated/ForgeDatabase.asset";
        const string FoodwebPath = "Assets/Forge/Data/ecology/foodweb.json";
        const string SpeciesFolder = "Assets/Forge/Data/species";

        [MenuItem("Forge/Tank/Create Tank Scene", priority = 70)]
        public static void CreateScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            if (db == null) Debug.LogWarning("Tank: " + DatabasePath + " not found. Run Forge/Import Data, then assign it on the Tank object (or run this menu again).");
            var foodweb = AssetDatabase.LoadAssetAtPath<TextAsset>(FoodwebPath);
            if (foodweb == null) Debug.LogWarning("Tank: " + FoodwebPath + " not found.");
            var species = LoadSpeciesFiles();
            if (species.Length == 0) Debug.LogWarning("Tank: no species files found in " + SpeciesFolder + ".");

            Material linesMat, coreMat;
            if (!SpecimenSceneMenu.EnsureMaterials(out linesMat, out coreMat))
                Debug.LogError("Tank: shader Forge/CreatureLines or Forge/CreatureCore was not found. Check Assets/Forge/Render/Shaders for compile errors.");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // NewScene unloads unused assets, which destroys what was loaded above: load them again
            db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            foodweb = AssetDatabase.LoadAssetAtPath<TextAsset>(FoodwebPath);
            species = LoadSpeciesFiles();
            SpecimenSceneMenu.EnsureMaterials(out linesMat, out coreMat);

            var go = new GameObject("Tank");
            var view = go.AddComponent<TankView>();
            view.database = db;
            view.foodweb = foodweb;
            view.speciesJson = species;
            view.lineMaterial = linesMat;
            view.coreMaterial = coreMat;
            view.count = 60;
            view.seed = 1;
            var marks = go.AddComponent<TankMarks>();
            marks.view = view;
            var player = go.AddComponent<TankPlayer>();
            player.view = view;
            player.marks = marks;
            var readout = go.AddComponent<TankReadout>();
            readout.view = view;

            var camGo = new GameObject("Tank Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            SpecimenSceneMenu.SetUpCamera(cam);
            var rig = camGo.AddComponent<TankCamera>();
            rig.view = view;
            rig.player = player;
            rig.mode = TankCameraMode.Tank;
            // where the tank camera will stand once playing, so the Game view is not empty before
            PlaceCamera(cam, view, rig);

            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = go;

            bool display = SpecimenSceneMenu.InstallDisplayFeature(true);
            Debug.Log("Tank: scene made (60 creatures, seed 1). Press Play: the tank only runs in Play mode. WASD or a gamepad's left stick steers the hunter; " +
                      "the Tank Camera's Mode switches between Tank, Follow and Combat. The scene is not saved yet." +
                      (display ? "" : " ForgeDisplayFeature is not on the URP renderer: see-through looks (glass) are approximated and the Glow is off. Forge/Specimen/Install Display Feature adds it."));
        }

        static TextAsset[] LoadSpeciesFiles()
        {
            var list = new List<TextAsset>();
            if (!AssetDatabase.IsValidFolder(SpeciesFolder)) return list.ToArray();
            foreach (string guid in AssetDatabase.FindAssets("t:TextAsset", new[] { SpeciesFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetExtension(path).ToLowerInvariant() != ".json") continue;
                var t = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                if (t != null) list.Add(t);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return list.ToArray();
        }

        [MenuItem("Forge/Tank/Assign Data To Selected Tank", priority = 71)]
        static void AssignData()
        {
            var view = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<TankView>() : null;
            if (view == null) view = Object.FindAnyObjectByType<TankView>();
            if (view == null) { Debug.LogWarning("Tank: no TankView in the scene."); return; }
            Undo.RecordObject(view, "Assign tank data");
            if (view.database == null) view.database = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            view.foodweb = AssetDatabase.LoadAssetAtPath<TextAsset>(FoodwebPath);
            view.speciesJson = LoadSpeciesFiles();
            EditorUtility.SetDirty(view);
            Debug.Log("Tank: assigned the food web and " + view.speciesJson.Length + " species files.", view);
        }

        // TankCamera's Tank view at rest (tilt 38, yaw 0, zoom 1), for the scene before Play.
        static void PlaceCamera(Camera cam, TankView view, TankCamera rig)
        {
            double TW = view.TankW, TH = view.TankH, TD = view.TankDepth;
            double tanHalf = System.Math.Tan(TankCamera.Fov * 0.5 * System.Math.PI / 180.0), aspect = cam.aspect > 0.01f ? cam.aspect : 16.0 / 9.0;
            double dist = System.Math.Max(TH / 2.0 / tanHalf, TW / 2.0 / (tanHalf * aspect)) * 1.08;
            double t = rig.tilt * System.Math.PI / 180.0;
            Vector3 centre = view.WorldFromTank(TW / 2.0, TH / 2.0, TD * 0.45);
            Vector3 eye = centre + view.WorldDirFromTank(0.0, System.Math.Sin(t), -System.Math.Cos(t)) * ((float)dist * view.WorldScale);
            cam.transform.position = eye;
            cam.transform.rotation = Quaternion.LookRotation(centre - eye, view.WorldDirFromTank(0.0, -1.0, -0.25));
            cam.fieldOfView = TankCamera.Fov;
            cam.nearClipPlane = Mathf.Max(0.01f, (float)(dist * 0.1) * view.WorldScale);
            cam.farClipPlane = (float)(dist * 4.0 + TD * 2.0) * view.WorldScale;
        }
    }
}
