// Forge.Compose (editor): the Composed Creature View's inspector: what was built (or why not) above the fields.
using UnityEditor;
using UnityEngine;

namespace Forge.Compose.EditorTools
{
    [CustomEditor(typeof(ComposedCreatureView))]
    public sealed class ComposedCreatureViewEditor : UnityEditor.Editor
    {
        public override bool RequiresConstantRepaint() { return false; }

        public override void OnInspectorGUI()
        {
            var view = (ComposedCreatureView)target;
            if (!string.IsNullOrEmpty(view.Status)) EditorGUILayout.HelpBox(view.Status, MessageType.None);
            DrawDefaultInspector();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Rebuild")) { view.Rebuild(); EditorApplication.QueuePlayerLoopUpdate(); }
                if (GUILayout.Button("Open Compose")) ComposeWindow.Open();
            }
        }
    }
}
