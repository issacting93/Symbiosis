// Forge.Kit: how a species' drawing is made solid (creature-shapes.json): method, thickness, inner shapes, creases, rim, and per-part settings.
// A species with no ShapeDef uses ForgeDatabase.shapeDefaults.
using UnityEngine;

namespace Forge.Kit
{
    [CreateAssetMenu(menuName = "Forge/Shape", fileName = "Shape")]
    public sealed class ShapeDef : ForgeAsset
    {
        public ShapeData data = new ShapeData();

        public string Key { get { return data != null ? data.key : ""; } }

        /// <summary>A part's own settings by its species part id, or null.</summary>
        public ShapePartData Part(string partId)
        {
            if (data == null || data.parts == null) return null;
            foreach (var p in data.parts) if (p.name == partId) return p;
            return null;
        }
    }
}
