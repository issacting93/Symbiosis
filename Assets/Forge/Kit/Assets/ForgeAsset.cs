// Forge.Kit: what every imported Forge asset carries. The importer (Forge/Import Data) writes `by` from the data, or "import" when the data
// says nothing; set it to "zac" on an asset (in the Inspector) and the importer leaves that asset alone from then on.
using UnityEngine;

namespace Forge.Kit
{
    public abstract class ForgeAsset : ScriptableObject
    {
        [Tooltip("Who set this asset. \"zac\": never overwritten by Forge/Import Data.")]
        public string by = "";

        [Tooltip("The exported file it was last imported from (Assets/Forge/Data/...).")]
        public string importedFrom = "";

        [Tooltip("The schema version of the data it was last imported from.")]
        public int dataVersion;

        /// <summary>True when the importer must not overwrite this asset.</summary>
        public bool IsProtected { get { return by == ForgeDataVersion.Zac; } }
    }
}
