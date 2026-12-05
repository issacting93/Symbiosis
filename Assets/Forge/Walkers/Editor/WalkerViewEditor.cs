// Forge.Walkers (Editor): the WalkerView inspector - a walker dropdown (the roster), previous / next, what it is doing (gait, speed,
// feet down, grip, pace, off the ground: the body page's readouts), Shove and Drop it, and click-to-go in the Scene view.
using Forge.Motion;
using UnityEditor;
using UnityEngine;

namespace Forge.Walkers.EditorTools
{
    [CustomEditor(typeof(WalkerView))]
    public sealed class WalkerViewEditor : UnityEditor.Editor
    {
        string[] _labels;

        void Pick(WalkerView view, int i)
        {
            int n = WalkerRoster.All.Length;
            i = ((i % n) + n) % n;
            Undo.RecordObject(view, "Change walker");
            view.SetWalker(WalkerRoster.All[i].key);
            EditorUtility.SetDirty(view);
            // as the body page does on a change of creature: stand the camera back by the new one's size
            if (view.followCamera != null && view.BuildNow()) WalkerSceneMenu.Frame(view.followCamera, view);
            EditorApplication.QueuePlayerLoopUpdate();
        }

        public override bool RequiresConstantRepaint() { return true; }   // the readouts move

        public override void OnInspectorGUI()
        {
            var view = (WalkerView)target;
            if (_labels == null)
            {
                _labels = new string[WalkerRoster.All.Length];
                for (int i = 0; i < _labels.Length; i++) _labels[i] = WalkerRoster.All[i].name + "  (" + WalkerRoster.All[i].key + ")";
            }

            int cur = WalkerRoster.IndexOf(view.walkerKey);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("<", GUILayout.Width(28))) Pick(view, (cur < 0 ? 0 : cur) - 1);
                int sel = EditorGUILayout.Popup(cur < 0 ? 0 : cur, _labels);
                if (sel != cur) Pick(view, sel);
                if (GUILayout.Button(">", GUILayout.Width(28))) Pick(view, (cur < 0 ? 0 : cur) + 1);
            }
            var entry = WalkerRoster.Find(view.walkerKey);
            if (entry != null) EditorGUILayout.LabelField(entry.what, EditorStyles.wordWrappedMiniLabel);

            // push it
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Shove")) { view.Shove(); EditorApplication.QueuePlayerLoopUpdate(); }
                if (GUILayout.Button("Drop it")) { view.Drop(); EditorApplication.QueuePlayerLoopUpdate(); }
                if (GUILayout.Button("Frame camera"))
                {
                    var cam = view.followCamera != null ? view.followCamera : Camera.main;
                    if (cam != null) WalkerSceneMenu.Frame(cam, view);
                }
                if (GUILayout.Button("Rebuild")) { view.Rebuild(); EditorApplication.QueuePlayerLoopUpdate(); }
            }

            // what it is doing
            var body = view.Body;
            if (body != null)
            {
                var sk = body.skel;
                EditorGUILayout.LabelField("Gait", view.GaitNow);
                EditorGUILayout.LabelField("Speed", view.SpeedNow.ToString("0.00") + " units a second  (its own top: " + (body.def.speed * body.S.speed).ToString("0.00") + ")");
                var feet = new System.Text.StringBuilder(); int legs = 0, down = 0;
                for (int i = 0; i < sk.limbs.Length; i++)
                {
                    var L = sk.limbs[i]; if (L.kind != LimbKind.Leg) continue;
                    legs++; if (L.planted) down++;
                    feet.Append(L.planted ? "[" : " ").Append(L.side > 0 ? "L" : "R").Append(L.i + 1).Append(L.planted ? "] " : "  ");
                }
                EditorGUILayout.LabelField("Feet down", legs == 0 ? "none (no legs)" : down + " of " + legs + "   " + feet);
                Bar("Grip", (float)sk.feel.grip);
                Bar("Pace", (float)sk.feel.pace);
                Bar("Off ground", (float)sk.feel.air);
            }
            if (!string.IsNullOrEmpty(view.Status)) EditorGUILayout.HelpBox(view.Status, MessageType.None);
            if (body != null)
                EditorGUILayout.LabelField(view.DisplayFeatureRunning ? "Drawn through ForgeDisplayFeature (the web's own blends)." : "Drawn by the forward passes (no ForgeDisplayFeature on the renderer: see-through looks are approximated).", EditorStyles.wordWrappedMiniLabel);
            if (view.steering == WalkerSteering.ClickToGo)
                EditorGUILayout.LabelField(Application.isPlaying ? "Click the floor in the Game view to send it there." : "Click the floor in the Scene view (with this object selected) to send it there.", EditorStyles.wordWrappedMiniLabel);
            if (view.steering == WalkerSteering.Keys)
                EditorGUILayout.LabelField("W A S D or the arrow keys, in Play mode with the Game view focused.", EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.Space();
            DrawDefaultInspector();
        }

        static void Bar(string label, float v)
        {
            var r = EditorGUILayout.GetControlRect(false, 16f);
            r = EditorGUI.PrefixLabel(r, new GUIContent(label));
            EditorGUI.ProgressBar(r, Mathf.Clamp01(v), Mathf.RoundToInt(Mathf.Clamp01(v) * 100f) + "%");
        }

        // click to go, in the Scene view (Edit mode has no Game view input)
        void OnSceneGUI()
        {
            var view = (WalkerView)target;
            if (view == null || view.steering != WalkerSteering.ClickToGo || view.Body == null) return;
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) { HandleUtility.AddDefaultControl(id); return; }   // so the click does not pick another object
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && !e.control && !e.command)
            {
                Vector3 hit;
                if (view.Raycast(HandleUtility.GUIPointToWorldRay(e.mousePosition), out hit))
                {
                    view.GoTo(hit);
                    EditorApplication.QueuePlayerLoopUpdate();
                    e.Use();
                }
            }
        }
    }
}
