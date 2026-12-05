// Forge.Flora.Logic: everything the web's flora scripts hold as data, read from Assets/Forge/Data/flora/flora.json (written by
// tools/unity-export/export-flora.mjs from the scripts themselves, nothing retyped): the presets, the knobs, the drawn shapes and the
// kit's plant parts, the starting plantings, the style recipes (the Route looks) and the Flora Grow page's own numbers.
using System;
using System.Collections.Generic;
using Forge.Core;

namespace Forge.Flora
{
    /// <summary>A knob of FloraGrow.KNOBS: a number of the recipe worth turning, by its path ("levels.1.count").</summary>
    public struct FloraKnob { public string path, label; public double min, max, step; }

    /// <summary>A style recipe (packages/render/style-recipes.js), resolved: what its shader chunk takes. Colours are display (sRGB) values.</summary>
    public sealed class FloraStyle
    {
        public string id, name, kind;
        public int kindIndex;
        public float[] ink, fog, line, warm;
        public float[][] sky;      // top, mid, horizon
        public float bands, curve, roof, steps, light, lineStr, hatch;
    }

    /// <summary>The plain looks of the Flora Grow page (LOOK.overcast, LOOK.night): the colour of wood lines, of bark, of the ground, and what distance fades into.</summary>
    public sealed class FloraPlainLook
    {
        public string id;
        public float[] sky, ink, barkWood, barkForest, groundWood, groundForest;
        public float lift;
    }

    public sealed class FloraLibrary
    {
        public readonly FloraShapes Shapes = new FloraShapes();
        public readonly List<FloraValue> Presets = new List<FloraValue>();
        public readonly Dictionary<string, FloraKnob[]> Knobs = new Dictionary<string, FloraKnob[]>(StringComparer.Ordinal);
        public readonly List<FloraValue> Plantings = new List<FloraValue>();
        public readonly Dictionary<string, string> Roles = new Dictionary<string, string>(StringComparer.Ordinal);
        public readonly List<FloraStyle> Styles = new List<FloraStyle>();
        public readonly List<FloraPlainLook> PlainLooks = new List<FloraPlainLook>();
        public string[] Ten = new string[0];
        public readonly Dictionary<string, string> TenNames = new Dictionary<string, string>(StringComparer.Ordinal);
        public double BodySize = 75;
        public int ForestTrees = 46, ForestUnder = 160, ForestSeed = 7, ForestLamps = 3; public double ForestTint = 0.7;

        static float[] F3(JsonNode n) { return new[] { n[0].AsFloat, n[1].AsFloat, n[2].AsFloat }; }

        public static FloraLibrary Parse(string json)
        {
            var root = ForgeJson.Parse(json);
            if (root["kind"].AsString != "flora") throw new FormatException("FloraLibrary: not a flora.json (kind '" + root["kind"].AsString + "')");
            var lib = new FloraLibrary();
            lib.Shapes.Load(root["drawn"], root["plantParts"]);
            foreach (var p in root["presets"].Items) lib.Presets.Add(FloraValue.From(p));
            var kn = root["knobs"];
            foreach (string m in kn.Keys)
            {
                var list = new FloraKnob[kn[m].Count];
                for (int i = 0; i < list.Length; i++) { var k = kn[m][i]; list[i] = new FloraKnob { path = k[0].AsString, label = k[1].AsString, min = k[2].AsDouble, max = k[3].AsDouble, step = k[4].AsDouble }; }
                lib.Knobs[m] = list;
            }
            foreach (var p in root["plantings"].Items) lib.Plantings.Add(FloraValue.From(p));
            foreach (string k in root["roles"].Keys) lib.Roles[k] = root["roles"][k].AsString;
            foreach (var s in root["styles"].Items)
                lib.Styles.Add(new FloraStyle
                {
                    id = s["id"].AsString, name = s["name"].AsString, kind = s["kind"].AsString, kindIndex = s["kindIndex"].AsInt,
                    ink = F3(s["ink"]), fog = F3(s["fog"]), line = F3(s["line"]), warm = F3(s["warm"]), sky = new[] { F3(s["sky"][0]), F3(s["sky"][1]), F3(s["sky"][2]) },
                    bands = s["bands"].AsFloat, curve = s["curve"].AsFloat, roof = s["roof"].AsFloat, steps = s["steps"].AsFloat, light = s["light"].AsFloat, lineStr = s["lineStr"].AsFloat, hatch = s["hatch"].AsFloat,
                });
            var page = root["page"];
            lib.Ten = page["ten"].ToStringArray();
            foreach (string k in page["tenNames"].Keys) lib.TenNames[k] = page["tenNames"][k].AsString;
            lib.BodySize = page.GetDouble("bodySize", 75);
            var fo = page["forest"];
            lib.ForestTrees = (int)fo.GetDouble("trees", 46); lib.ForestUnder = (int)fo.GetDouble("under", 160); lib.ForestSeed = (int)fo.GetDouble("seed", 7); lib.ForestLamps = (int)fo.GetDouble("lamps", 3); lib.ForestTint = fo.GetDouble("tint", 0.7);
            var look = page["look"];
            foreach (string k in look.Keys)
            {
                var l = look[k];
                lib.PlainLooks.Add(new FloraPlainLook { id = k, sky = F3(l["sky"]), ink = F3(l["ink"]), barkWood = F3(l["bark"]["wood"]), barkForest = F3(l["bark"]["forest"]), groundWood = F3(l["ground"]["wood"]), groundForest = F3(l["ground"]["forest"]), lift = l["lift"].AsFloat });
            }
            return lib;
        }

        public FloraValue Preset(string key) { foreach (var p in Presets) if (p.Str("key", null) == key) return p; return null; }
        public int PresetIndex(string key) { for (int i = 0; i < Presets.Count; i++) if (Presets[i].Str("key", null) == key) return i; return -1; }
        public FloraValue Planting(string id) { foreach (var p in Plantings) if (p.Str("id", null) == id) return p; return null; }
        public FloraStyle Style(string id) { foreach (var s in Styles) if (s.id == id) return s; return null; }
        public FloraPlainLook PlainLook(string id) { foreach (var s in PlainLooks) if (s.id == id) return s; return null; }

        /// <summary>A preset grown with a seed (the page: recipe.seed = recipe.seed || 1).</summary>
        public PlantDef Grow(string key, int seed = 1)
        {
            var p = Preset(key); if (p == null) return null;
            var r = p.Clone(); r.Set("seed", seed);
            return FloraGrow.Grow(r, Shapes);
        }
    }
}
