// Forge.Compose: a Compose design kept as an asset. The design itself is the web's own JSON (a species record as Compose's
// "Save to world" writes it), so the asset's text can be pasted into the web and a web record pasted here.
using Forge.Kit;
using UnityEngine;

namespace Forge.Compose
{
    [CreateAssetMenu(menuName = "Forge/Compose Design", fileName = "ComposeDesign")]
    public sealed class ComposeDesignAsset : ScriptableObject
    {
        [Tooltip("The sheet the design was made on (shown for reading; the JSON below is what counts).")]
        public string sheet = "";
        [Tooltip("What changed from the design it was bloomed from.")]
        public string note = "";
        [Tooltip("Kept: a bloom sheet's keepers, the parents of 'bloom again from kept'.")]
        public bool kept;
        [Tooltip("The design as the web's Compose saves it: { type: species, name, recipe: { kind: composed, sheet, edits, layout, placements } }.")]
        [TextArea(4, 24)] public string json = "";
        [HideInInspector] public int revision;

        /// <summary>The design, or null when the JSON is not a Compose design.</summary>
        public ComposeDesign ToDesign()
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { var d = ComposeDesign.FromJson(json); if (d != null && string.IsNullOrEmpty(d.name)) d.name = name; return d; }
            catch (System.Exception e) { Debug.LogWarning("ComposeDesignAsset '" + name + "': " + e.Message, this); return null; }
        }

        /// <summary>Store a design (db: to write the layout, placements and picture the web's other tools read; null: sheet and edits only).</summary>
        public void Set(ComposeDesign d, ForgeDatabase db)
        {
            sheet = d.sheet;
            json = db != null ? ComposeUnity.RecordJson(db, d) : d.ToRecordJson(null);
            revision++;
        }

        void OnValidate() { revision++; }
    }
}
