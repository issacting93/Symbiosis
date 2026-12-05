// Forge.Kit: the index of everything Forge/Import Data made (Assets/Forge/Generated/ForgeDatabase.asset), plus the data that is one
// table rather than one asset per thing (taxonomy, catalogue, recipes, food web, defaults). Lookups build their dictionaries on first use.
using System.Collections.Generic;
using UnityEngine;

namespace Forge.Kit
{
    [CreateAssetMenu(menuName = "Forge/Database", fileName = "ForgeDatabase")]
    public sealed class ForgeDatabase : ScriptableObject
    {
        public int dataVersion;
        public string generated = "";     // when the JSON was exported (manifest.json)
        public string importedAt = "";    // when it was imported

        public List<KitPart> parts = new List<KitPart>();
        public List<SpeciesDef> species = new List<SpeciesDef>();
        public List<LookDef> looks = new List<LookDef>();
        public List<ShapeDef> shapes = new List<ShapeDef>();

        public LookData lookDefaults;
        public ShapeData shapeDefaults;
        public TaxonomyFile taxonomy;
        public CatalogFile catalog;
        public KitCreaturesFile kitCreatures;
        public KitPlantsFile kitPlants;
        public MechSlotsFile mechSlots;
        public FoodWebFile foodWeb;

        Dictionary<string, KitPart> partById;
        Dictionary<string, SpeciesDef> speciesByKey;
        Dictionary<string, LookDef> lookByKey;
        Dictionary<string, ShapeDef> shapeByKey;

        void OnEnable() { Invalidate(); }

        /// <summary>Drop the lookup tables (call after changing the lists).</summary>
        public void Invalidate() { partById = null; speciesByKey = null; lookByKey = null; shapeByKey = null; }

        public KitPart Part(string id) { return Find(ref partById, parts, p => p.Id, id); }
        public SpeciesDef Species(string key) { return Find(ref speciesByKey, species, s => s.Key, key); }
        public LookDef Look(string key) { return Find(ref lookByKey, looks, l => l.Key, key); }
        public ShapeDef Shape(string key) { return Find(ref shapeByKey, shapes, s => s.Key, key); }

        /// <summary>The part whose drawing a part shows (repeats share one drawing).</summary>
        public KitPart DrawingOf(KitPart p)
        {
            if (p == null || p.data == null || string.IsNullOrEmpty(p.data.drawing) || p.data.drawing == p.data.id) return p;
            return Part(p.data.drawing) ?? p;
        }

        public IEnumerable<KitPart> PartsOfSheet(string sheet)
        {
            foreach (var p in parts) if (p != null && p.data != null && p.data.sheet == sheet) yield return p;
        }

        static T Find<T>(ref Dictionary<string, T> map, List<T> list, System.Func<T, string> keyOf, string key) where T : Object
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (map == null)
            {
                map = new Dictionary<string, T>();
                foreach (var x in list) { if (x == null) continue; var k = keyOf(x); if (!string.IsNullOrEmpty(k) && !map.ContainsKey(k)) map.Add(k, x); }
            }
            T v;
            return map.TryGetValue(key, out v) ? v : null;
        }
    }
}
