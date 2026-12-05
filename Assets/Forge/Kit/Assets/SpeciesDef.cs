// Forge.Kit: one of the tank's species (ecology-species.js), as an asset: its rig, line art, swim, behaviour and place in the ecology.
// Its look and shape are their own assets (LookDef, ShapeDef), found through ForgeDatabase by the same key.
using System.Collections.Generic;
using Forge.Core;
using UnityEngine;

namespace Forge.Kit
{
    [CreateAssetMenu(menuName = "Forge/Species", fileName = "Species")]
    public sealed class SpeciesDef : ForgeAsset
    {
        public SpeciesData data = new SpeciesData();

        public string Key { get { return data != null ? data.key : ""; } }

        /// <summary>The part of the rig a stroke belongs to, or null.</summary>
        public RigPart PartOf(SpeciesStroke s)
        {
            if (data == null || s == null || s.part < 0 || s.part >= data.parts.Count) return null;
            return data.parts[s.part];
        }

        /// <summary>The web's behaviour object as it was (fields this schema does not name yet included).</summary>
        public JsonNode BehaviourJson() { return Parse(data != null && data.beh != null ? data.beh.json : null); }
        public JsonNode EcoJson() { return Parse(data != null && data.eco != null ? data.eco.json : null); }

        static JsonNode Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return JsonNode.Missing;
            JsonNode n; string err;
            return ForgeJson.TryParse(s, out n, out err) ? n : JsonNode.Missing;
        }

        /// <summary>True when the named field was in the web's behaviour (absent fields hold 0 or the web default).</summary>
        public static bool Has(string[] present, string field)
        {
            if (present == null) return false;
            for (int i = 0; i < present.Length; i++) if (present[i] == field) return true;
            return false;
        }
    }
}
