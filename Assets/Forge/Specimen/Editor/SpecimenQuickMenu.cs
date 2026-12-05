// Menu shortcuts for the Specimen view: step through species, jump straight to one, and one menu item for each of the Specimen
// window's main actions (Forge/Specimen/Look/..., Shape/..., View/...). The items call the same SpecimenSession methods the window's
// controls do, so the tool can be worked, and a still saved, from the menu alone. None of them opens a dialog.
using UnityEditor;
using UnityEngine;

namespace Forge.Specimen.EditorTools
{
    public static class SpecimenQuickMenu
    {
        static SpecimenView View()
        {
            var v = Object.FindAnyObjectByType<SpecimenView>();
            if (v == null) Debug.LogWarning("Specimen: no SpecimenView in the open scene (Forge > Specimen > Create Specimen Scene).");
            return v;
        }

        static void Show(string key)
        {
            var v = View();
            if (v == null) return;
            if (v.database == null || v.database.Species(key) == null) { Debug.LogWarning("Specimen: no species '" + key + "' in the database."); return; }
            SpecimenSession.ShowSpecies(key);
            Selection.activeGameObject = v.gameObject;
            Debug.Log("Specimen: showing '" + key + "'.");
        }

        // run a window action from the menu: needs a view; says what happened in the Console (the window's status line shows the same)
        static void Do(System.Action action, int tab)
        {
            if (View() == null) return;
            SpecimenSession.Say = "";
            // a Look command is the Look tab: the Shape tab's view of the solid goes off, as it does when the tab is left. View commands leave it.
            if (tab == 1) SpecimenSession.SetShapeView(false);
            action();
            if (tab >= 0) SpecimenWindow.ShowTab(tab);
            string key = SpecimenSession.Key();
            Debug.Log("Specimen [" + key + "]: " + (string.IsNullOrEmpty(SpecimenSession.Say) ? "done" : SpecimenSession.Say) + "." +
                      (SpecimenSession.LookChanged(key) ? " Look not saved." : "") + (SpecimenSession.ShapeChanged(key) ? " Shape not saved." : ""));
        }

        // ---- Look ----
        [MenuItem("Forge/Specimen/Look/Next Material", priority = 100)] static void NextMaterial() { Do(SpecimenSession.NextMaterial, 1); }
        [MenuItem("Forge/Specimen/Look/Shuffle Veins", priority = 101)] static void ShuffleVeins() { Do(SpecimenSession.ShuffleVeins, 1); }
        [MenuItem("Forge/Specimen/Look/Try Next Family Colours", priority = 102)] static void NextFamily() { Do(() => SpecimenSession.TryFamilyColours(1), 1); }
        [MenuItem("Forge/Specimen/Look/Try Previous Family Colours", priority = 103)] static void PrevFamily() { Do(() => SpecimenSession.TryFamilyColours(-1), 1); }
        [MenuItem("Forge/Specimen/Look/Save Look", priority = 120)] static void SaveLook() { Do(() => SpecimenSession.SaveLook(), 1); }
        [MenuItem("Forge/Specimen/Look/Reset Look", priority = 121)] static void ResetLook() { Do(SpecimenSession.ResetLook, 1); }
        [MenuItem("Forge/Specimen/Look/Revert Look To Imported", priority = 122)] static void RevertLook() { Do(() => SpecimenSession.RevertLookToImported(), 1); }

        // ---- Shape (these switch the Shape tab's view of the solid on; Leave Shape View puts the creature back) ----
        [MenuItem("Forge/Specimen/Shape/Next Method", priority = 100)] static void NextMethod() { Do(() => { SpecimenSession.SetShapeView(true); SpecimenSession.NextMethod(); }, 2); }
        [MenuItem("Forge/Specimen/Shape/Thicker", priority = 101)] static void Thicker() { Do(() => { SpecimenSession.SetShapeView(true); SpecimenSession.Thicken(0.1f); }, 2); }
        [MenuItem("Forge/Specimen/Shape/Thinner", priority = 102)] static void Thinner() { Do(() => { SpecimenSession.SetShapeView(true); SpecimenSession.Thicken(-0.1f); }, 2); }
        [MenuItem("Forge/Specimen/Shape/Stage/Next", priority = 110)] static void NextStage() { Do(SpecimenSession.NextStage, 2); }
        [MenuItem("Forge/Specimen/Shape/Stage/1 Outline", priority = 111)] static void Stage1() { Do(() => SpecimenSession.SetStage(1), 2); }
        [MenuItem("Forge/Specimen/Shape/Stage/2 Fill", priority = 112)] static void Stage2() { Do(() => SpecimenSession.SetStage(2), 2); }
        [MenuItem("Forge/Specimen/Shape/Stage/3 Inflate", priority = 113)] static void Stage3() { Do(() => SpecimenSession.SetStage(3), 2); }
        [MenuItem("Forge/Specimen/Shape/Stage/4 Creases", priority = 114)] static void Stage4() { Do(() => SpecimenSession.SetStage(4), 2); }
        [MenuItem("Forge/Specimen/Shape/Stage/5 Lines", priority = 115)] static void Stage5() { Do(() => SpecimenSession.SetStage(5), 2); }
        [MenuItem("Forge/Specimen/Shape/Mode/Extrude", priority = 120)] static void ModeExtrude() { Do(() => SpecimenSession.SetShapeMode("extrude"), 2); }
        [MenuItem("Forge/Specimen/Shape/Mode/Mesh", priority = 121)] static void ModeMesh() { Do(() => SpecimenSession.SetShapeMode("mesh"), 2); }
        [MenuItem("Forge/Specimen/Shape/Toggle Mesh Lines", priority = 122)] static void MeshLines() { Do(() => { SpecimenSession.SetShapeView(true); SpecimenSession.SetMeshLines(!SpecimenSession.MeshLines); SpecimenSession.Say = SpecimenSession.MeshLines ? "Mesh lines on (shown in Mesh mode)" : "Mesh lines off"; }, 2); }
        [MenuItem("Forge/Specimen/Shape/Pick Next Part", priority = 130)] static void PickNext() { Do(() => { SpecimenSession.SetShapeView(true); SpecimenSession.StepPick(1); SpecimenSession.Say = "Picked: " + (SpecimenSession.PickedName() ?? "the whole creature"); }, 2); }
        [MenuItem("Forge/Specimen/Shape/Pick Previous Part", priority = 131)] static void PickPrev() { Do(() => { SpecimenSession.SetShapeView(true); SpecimenSession.StepPick(-1); SpecimenSession.Say = "Picked: " + (SpecimenSession.PickedName() ?? "the whole creature"); }, 2); }
        [MenuItem("Forge/Specimen/Shape/Pick Whole Creature", priority = 132)] static void PickWhole() { Do(() => { SpecimenSession.SetPick(-1); SpecimenSession.Say = "Picked: the whole creature"; }, 2); }
        [MenuItem("Forge/Specimen/Shape/Save Shape", priority = 140)] static void SaveShape() { Do(() => SpecimenSession.SaveShape(), 2); }
        [MenuItem("Forge/Specimen/Shape/Reset Shape", priority = 141)] static void ResetShape() { Do(SpecimenSession.ResetShape, 2); }
        [MenuItem("Forge/Specimen/Shape/Leave Shape View", priority = 150)] static void LeaveShape() { Do(() => { SpecimenSession.SetShapeView(false); SpecimenSession.Say = "Shape view off: the creature as it is"; }, 0); }

        // ---- View ----
        [MenuItem("Forge/Specimen/View/Toggle Core", priority = 100)] static void ToggleCore() { Do(SpecimenSession.ToggleCore, -1); }
        [MenuItem("Forge/Specimen/View/Toggle Orbit", priority = 101)] static void ToggleOrbit() { Do(SpecimenSession.ToggleOrbit, -1); }
        [MenuItem("Forge/Specimen/View/Reset View", priority = 102)] static void ResetView() { Do(SpecimenSession.ResetView, -1); }

        static void Step(int by)
        {
            var v = View();
            if (v == null || v.database == null) return;
            var list = v.database.species;
            int n = list.Count, at = 0;
            for (int i = 0; i < n; i++) if (list[i] != null && list[i].Key == v.speciesKey) { at = i; break; }
            for (int k = 1; k <= n; k++)
            {
                var s = list[((at + by * k) % n + n) % n];
                if (s != null && !string.IsNullOrEmpty(s.Key)) { Show(s.Key); return; }
            }
        }

        // what the still shows, for its file name: the species, and the Shape tab's view when it is on
        static string StillName(SpecimenView v)
        {
            string n = "unity-" + (string.IsNullOrEmpty(v.ShownKey) ? "specimen" : v.ShownKey);
            if (SpecimenSession.ShapeView)
            {
                if (SpecimenSession.ShapeMode == "stages") n += "-stage" + SpecimenSession.Stage;
                else if (SpecimenSession.ShapeMode == "mesh") n += "-mesh";
                if (SpecimenSession.Pick >= 0) n += "-part" + (SpecimenSession.Pick + 1).ToString("00");
            }
            return n + ".png";
        }

        [MenuItem("Forge/Specimen/Next Species", priority = 70)] static void Next() { Step(1); }
        [MenuItem("Forge/Specimen/Previous Species", priority = 71)] static void Prev() { Step(-1); }
        [MenuItem("Forge/Specimen/Show/Glass Manta", priority = 80)] static void Manta() { Show("manta"); }
        [MenuItem("Forge/Specimen/Show/Black Monarch", priority = 81)] static void Monarch() { Show("black-monarch"); }
        [MenuItem("Forge/Specimen/Show/Sigil Koi", priority = 82)] static void Koi() { Show("koi"); }

        // Renders the Specimen camera to a PNG in <project>/Stills/, without needing the Game view on screen.
        [MenuItem("Forge/Specimen/Save Still", priority = 90)]
        public static void SaveStill()
        {
            var v = View();
            var cam = Camera.main;
            if (v == null || cam == null) { Debug.LogWarning("Specimen: need a SpecimenView and a MainCamera."); return; }
            const int w = 1920, h = 1200;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var oldTarget = cam.targetTexture;
            cam.targetTexture = rt;
            SpecimenSceneMenu.Frame(cam, v);
            SpecimenSession.Settle();   // a dial still settling, or the Inflate stage still rising: finished first
            v.BuildNow();   // a pending rebuild (a shape just changed) is done first, so the still shows it
            for (int i = 0; i < 3; i++) { v.SendMessage("Update", SendMessageOptions.DontRequireReceiver); cam.Render(); }
            cam.targetTexture = oldTarget;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Stills"));
            System.IO.Directory.CreateDirectory(dir);
            string path = System.IO.Path.Combine(dir, StillName(v));
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release(); Object.DestroyImmediate(rt);
            Debug.Log("Specimen: still saved to " + path);
        }
    }
}
