// Forge.Kit: one kit part (a hand-drawn piece cut from a creature sheet), as an asset. Not to be confused with Forge.Kit.Bake.PartDrawing,
// the bake's reading of a drawing: Bake.PartDrawing is built from this data (strokes + outer/inner/lines) when a solid is made.
using System.Collections.Generic;
using UnityEngine;

namespace Forge.Kit
{
    [CreateAssetMenu(menuName = "Forge/Kit Part", fileName = "KitPart")]
    public sealed class KitPart : ForgeAsset
    {
        public KitPartData data = new KitPartData();

        public string Id { get { return data != null ? data.id : ""; } }
        public bool IsCenter { get { return data != null && data.side == "center"; } }

        /// <summary>A stroke's points as Vector2 (part frame, y down as drawn).</summary>
        public static List<Vector2> Points(float[] flat, List<Vector2> into = null)
        {
            into = into ?? new List<Vector2>();
            into.Clear();
            if (flat == null) return into;
            for (int i = 0; i + 1 < flat.Length; i += 2) into.Add(new Vector2(flat[i], flat[i + 1]));
            return into;
        }

        /// <summary>The closed outlines the web's solid is built from: the drawing's own outer strokes, then any joined ones.</summary>
        public IEnumerable<float[]> Outlines()
        {
            if (data == null) yield break;
            if (data.outer != null) foreach (int i in data.outer) if (i >= 0 && i < data.strokes.Count) yield return data.strokes[i].pts;
            if (data.joined != null) foreach (var j in data.joined) if (j.role == "outer") yield return j.pts;
        }

        public KitSocket Socket(string kind)
        {
            if (data == null || data.sockets == null) return null;
            foreach (var s in data.sockets) if (s.kind == kind) return s;
            return null;
        }
    }
}
