// Forge.Kit: a species' look (creature-looks.json): material, pattern, five colours and amounts. Keyed by species key ("maw" too).
using Forge.Core;
using UnityEngine;

namespace Forge.Kit
{
    [CreateAssetMenu(menuName = "Forge/Look", fileName = "Look")]
    public sealed class LookDef : ForgeAsset
    {
        public LookData data = new LookData();

        public string Key { get { return data != null ? data.key : ""; } }

        /// <summary>Colour i (0 body, 1 shade, 2 glow, 3 line, 4 accent), sRGB as written; magenta when missing or malformed.</summary>
        public Color GetColor(int i)
        {
            Color c;
            if (data != null && data.colors != null && i >= 0 && i < data.colors.Length && ColorUtility.TryParseHtmlString(data.colors[i], out c)) return c;
            return Color.magenta;
        }

        /// <summary>A field of the web look that this schema does not name (grow, trail, paint, ...), or JsonNode.Missing.</summary>
        public JsonNode Extra(string field)
        {
            if (data == null || string.IsNullOrEmpty(data.json)) return JsonNode.Missing;
            JsonNode n; string err;
            return ForgeJson.TryParse(data.json, out n, out err) ? n[field] : JsonNode.Missing;
        }

        /// <summary>The seed for the vein pattern: the look's own if it has one, else the creature's.</summary>
        public float VeinSeed(float creatureSeed) { return SpeciesDef.Has(data != null ? data.present : null, "veinSeed") ? data.veinSeed : creatureSeed; }
    }
}
