// Forge.Specimen (Editor): the SpecimenView inspector — a species dropdown from the database, previous / next, and what was built.
using System.Collections.Generic;
using Forge.Kit;
using UnityEditor;
using UnityEngine;

namespace Forge.Specimen.EditorTools
{
    [CustomEditor(typeof(SpecimenView))]
    public sealed class SpecimenViewEditor : UnityEditor.Editor
    {
        string[] _keys = new string[0];
        string[] _labels = new string[0];
        ForgeDatabase _listed;
        int _listedCount = -1;

        void RefreshList(ForgeDatabase db)
        {
            _listed = db; _listedCount = db != null ? db.species.Count : -1;
            var keys = new List<string>(); var labels = new List<string>();
            if (db != null)
                foreach (var s in db.species)
                {
                    if (s == null || s.data == null || string.IsNullOrEmpty(s.Key)) continue;
                    keys.Add(s.Key);
                    labels.Add(string.IsNullOrEmpty(s.data.name) ? s.Key : s.data.name + "  (" + s.Key + ")");
                }
            _keys = keys.ToArray(); _labels = labels.ToArray();
        }

        void Pick(SpecimenView view, int i)
        {
            if (_keys.Length == 0) return;
            i = ((i % _keys.Length) + _keys.Length) % _keys.Length;
            Undo.RecordObject(view, "Specimen species");
            view.SetSpecies(_keys[i]);
            EditorUtility.SetDirty(view);
            EditorApplication.QueuePlayerLoopUpdate();
        }

        // The Game view as it is drawn, to a PNG beside the web reference stills (taken at the end of the frame).
        static void SaveStill(SpecimenView view)
        {
            string name = "unity-" + (string.IsNullOrEmpty(view.speciesKey) ? "specimen" : view.speciesKey) + (view.core ? "-core1" : "-core0") + ".png";
            string path = EditorUtility.SaveFilePanel("Save Game view still", "", name, "png");
            if (string.IsNullOrEmpty(path)) return;
            ScreenCapture.CaptureScreenshot(path);
            EditorApplication.QueuePlayerLoopUpdate();
            Debug.Log("Specimen: Game view still -> " + path + " (written when the Game view next draws; keep it visible).");
        }

        public override void OnInspectorGUI()
        {
            var view = (SpecimenView)target;
            if (_listed != view.database || _listedCount != (view.database != null ? view.database.species.Count : -1)) RefreshList(view.database);

            if (view.database == null)
                EditorGUILayout.HelpBox("Assign the ForgeDatabase (Assets/Forge/Generated/ForgeDatabase.asset). If it does not exist, run Forge/Import Data first.", MessageType.Warning);
            else if (_keys.Length == 0)
                EditorGUILayout.HelpBox("The database lists no species. Run Forge/Import Data.", MessageType.Warning);
            else
            {
                int at = System.Array.IndexOf(_keys, view.speciesKey);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("<", GUILayout.Width(28))) Pick(view, (at < 0 ? 0 : at) - 1);
                    int pick = EditorGUILayout.Popup(at, _labels);
                    if (pick != at && pick >= 0) Pick(view, pick);
                    if (GUILayout.Button(">", GUILayout.Width(28))) Pick(view, at + 1);
                }
                if (at < 0) EditorGUILayout.HelpBox("'" + view.speciesKey + "' is not a species in the database.", MessageType.Warning);
            }

            if (GUILayout.Button("Open Specimen Window (Creature, Look, Shape, View)")) SpecimenWindow.Open();
            if (view.ShowingDirect)
                EditorGUILayout.HelpBox("Showing a species given in memory (SpecimenView.Show), not '" + view.speciesKey + "'. Pick a species above to go back to the database.", MessageType.Info);
            if (view.LookPreview != null || view.HasShapePreview || view.Edit != null)
                EditorGUILayout.HelpBox("The Specimen window is previewing" + (view.LookPreview != null ? " an unsaved look" : "") + (view.HasShapePreview ? (view.LookPreview != null ? " and" : "") + " an unsaved shape" : "") +
                                        (view.Edit != null ? (view.LookPreview != null || view.HasShapePreview ? "," : "") + " the Shape tab's view of the solid" : "") + ". Save in the window to keep the changes.", MessageType.None);

            EditorGUILayout.Space();
            DrawDefaultInspector();

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Rebuild")) { view.Rebuild(); EditorApplication.QueuePlayerLoopUpdate(); }
                if (GUILayout.Button("Frame in camera")) SpecimenSceneMenu.Frame(Camera.main, view);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Set up camera") && Camera.main != null) { Undo.RecordObject(Camera.main, "Set up specimen camera"); SpecimenSceneMenu.SetUpCamera(Camera.main); EditorUtility.SetDirty(Camera.main); }
                if (GUILayout.Button("Save Game view PNG...")) SaveStill(view);
            }
            if (!string.IsNullOrEmpty(view.Status)) EditorGUILayout.HelpBox(view.Status, MessageType.None);
            if (view.lit)
                EditorGUILayout.HelpBox(view.LitActive
                    ? "Lit look: the core is shaded by the scene's lights (Forge/CreatureCoreLit); the lines are the web's. Untick Lit for the replica. Forge/Specimen/Lighting has a lit scene and light rigs."
                    : "Lit look is ticked but not running (shader Forge/CreatureCoreLit not found, or the view has not built).", view.LitActive ? MessageType.None : MessageType.Warning);
            if (view.DisplayFeatureRunning)
                EditorGUILayout.HelpBox("Drawn through ForgeDisplayFeature: the web's own blends (glass, glow).", MessageType.None);
            else
                EditorGUILayout.HelpBox("Drawn by the forward fallback passes: opaque colours are the web's, see-through looks (glass) are close, the glow is off. " +
                                        "Forge/Specimen/Install Display Feature adds ForgeDisplayFeature to the URP renderer (the camera needs HDR or post-processing on, for an intermediate texture).", MessageType.Info);
            if (view.compare)
                EditorGUILayout.HelpBox("Compare: frozen at time " + view.compareTime.ToString("0.###") + ", phase " + view.comparePhase.ToString("0.###") +
                                        ". Frame in camera, set the Game view to the reference still's size, and untick Low Resolution Aspect Ratios.", MessageType.None);
        }
    }
}
