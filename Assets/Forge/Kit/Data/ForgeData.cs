// Forge.Kit: the data that tools/unity-export/export.mjs writes into Assets/Forge/Data, as plain serializable classes.
//
// Every class here has the shape of its JSON exactly, so JsonUtility reads each file as it is and Unity serializes the same classes
// inside the ScriptableObjects (KitPart, SpeciesDef, LookDef, ShapeDef, ForgeDatabase). Field names are the JSON keys, so do not rename
// them without changing the exporter (C# keywords are written @as, @catch, @out: their serialized names are "as", "catch", "out").
//
// Conventions from the exporter:
//   - points are flat float arrays: x0, y0, x1, y1, ... in the source drawing's units (y down)
//   - "present" lists the fields the web data really had; a field not in it holds the web's default (or 0 / "" / empty)
//   - "json" is the web object as it was, for anything this schema does not name yet (read it with Forge.Core.ForgeJson)
//   - "by": who set a look/shape/outline ("zac", "claude"); an asset whose by is "zac" is never overwritten by the importer
using System;
using System.Collections.Generic;

namespace Forge.Kit
{
    /// <summary>The schema version this code reads. The exporter writes "version": 1 in every file.</summary>
    public static class ForgeDataVersion
    {
        public const int Current = 1;
        public const string Zac = "zac";
    }

    /// <summary>What every exported file starts with.</summary>
    [Serializable]
    public class ForgeFile
    {
        public int version;
        public string kind;
        public string source;
    }

    // =====================================================================================================================
    // kit parts: kit/parts/<sheet>.json
    // =====================================================================================================================

    /// <summary>One stroke of a part's drawing: a polyline in the part's own frame ((0,0) is the part's (ox, oy) on its sheet).</summary>
    [Serializable]
    public class KitStroke
    {
        public bool closed;
        public string stroke;   // "#rrggbb" or "" (none)
        public string fill;     // "#rrggbb" or "" (none): a filled shape (often the dark plate under the lines)
        public float[] pts;
    }

    /// <summary>A polyline the web's PartSolid.read made by joining loose strokes (not one of the drawing's own strokes).</summary>
    [Serializable]
    public class KitJoinedPoly
    {
        public string role;     // "outer" | "inner" | "lines"
        public bool closed;
        public float[] pts;
    }

    /// <summary>An attach point (packages/kit/attach-points.js suggest(): joint, mount, hang, rim, limb). Angle in degrees, 0 = +x, 90 = down.</summary>
    [Serializable]
    public class KitSocket
    {
        public string kind;
        public float x, y, angle;
        public bool auto;
    }

    [Serializable]
    public class KitPartData
    {
        public string id;          // "P001"
        public string sheet;       // the drawing sheet it was cut from ("sheet-koi")
        public string side;        // "center" | "left" (left parts are mirrored to the right)
        public string name;
        public string feature;     // body, fin, blade, wing, halo, glyph, dial, ...
        public int n;
        public string hidden;      // "" | "empty" | "repeat" | "replaced" (hidden in the catalogue)
        public string drawing;     // the id of the part whose drawing this is (repeats share one)
        public string same;
        public float w, h, ox, oy, tw, bw;
        public string swap;
        public string from;
        public bool added;
        public bool masked;        // the web drawing has a mask or clip-path; not applied here
        public string[] roles;     // ForgeKit.rolesOf: frieze, bead, segment, lamp, blade, spire, rib, hook, core, halo, buttress, glyph, dial
        public List<KitStroke> strokes = new List<KitStroke>();
        public int[] outer;        // indices into strokes: closed outlines (the solid is their union)
        public int[] inner;        // indices into strokes: closed shapes inside an outline
        public int[] lines;        // indices into strokes: open strokes (creases)
        public List<KitJoinedPoly> joined = new List<KitJoinedPoly>();
        public List<KitSocket> sockets = new List<KitSocket>();
    }

    [Serializable]
    public class KitPartsFile : ForgeFile
    {
        public string sheet;
        public string sheetName;
        public string family;
        public List<KitPartData> parts = new List<KitPartData>();
    }

    // =====================================================================================================================
    // recipes: kit/kit-creatures.json, kit/kit-plants.json, kit/mech-slots.json
    // =====================================================================================================================

    /// <summary>
    /// One placement on the 400-wide recipe canvas (centre line x = 200), in paint order. kind "part": a part with its origin at (x, y)
    /// (a centre part sits on x = 200 unless free; a left part is mirrored to the right unless free). kind "array": a fan of count copies
    /// of a left part round (cx, cy) from..to degrees (mirrored). kind "ring": count copies of any part round (cx, cy), not mirrored.
    /// </summary>
    [Serializable]
    public class KitPlacement
    {
        public string kind;        // "part" | "array" | "ring"
        public string part;
        public float x, y, scale, rotate;
        public bool flipY, free;
        public float cx, cy;
        public int count;
        public float radius, from, to, spin, taper;
        public string[] present;
    }

    [Serializable]
    public class KitCreatureRecipe
    {
        public string key;
        public string name;
        public List<KitPlacement> parts = new List<KitPlacement>();
    }

    [Serializable]
    public class KitCreaturesFile : ForgeFile
    {
        public string about;
        public List<KitCreatureRecipe> creatures = new List<KitCreatureRecipe>();
    }

    /// <summary>A plant's numbers for the tank (lengths in the tank's units, times in seconds). Not read by the web tank yet.</summary>
    [Serializable]
    public class PlantEco
    {
        public float height, bites, regrow, meal;
        public bool cover, air;
        public float reach, hold, digest, jaw;
        public bool lure, flat, ground;
        public float size;
        public string trigger;
        public float near, bloom;
        public string gives;
        public int count;
        public bool tree;
        public string[] present;
        public string json;
    }

    [Serializable]
    public class KitPlantRecipe
    {
        public string key;
        public string name;
        public string kind;        // food | trapper | chain
        public string role;
        public PlantEco eco;
        public List<KitPlacement> parts = new List<KitPlacement>();
    }

    [Serializable]
    public class KitPlantsFile : ForgeFile
    {
        public string about;
        public List<KitPlantRecipe> plants = new List<KitPlantRecipe>();
    }

    [Serializable]
    public class MechSlot
    {
        public string slot;
        public string[] parts;
    }

    [Serializable]
    public class MechSlotsFile : ForgeFile
    {
        public string about;
        public List<MechSlot> slots = new List<MechSlot>();
    }

    // =====================================================================================================================
    // species: species/<key>.json
    // =====================================================================================================================

    [Serializable]
    public class SwimData
    {
        public float len, waves, amp, ampPow, bend, fin, lag, sep, speed;
        public string[] present;
    }

    [Serializable]
    public class CloudData
    {
        public float[] head, body, wh;
        public int nFan;
        public float[] fanA, fanB, fanC;
    }

    /// <summary>The tank's old per-species line colour (HUE in ecology-species.js): lo, hi as linear 0..1 RGB, glow a brightness floor.</summary>
    [Serializable]
    public class HueData
    {
        public float[] lo, hi;
        public float glow;
        public string[] present;
    }

    [Serializable]
    public class EvolveData
    {
        public string[] next;
        public int meals;
        public string[] present;
    }

    [Serializable]
    public class DashData
    {
        public string mode;        // "periodic" | "chase"
        public float[] every;      // periodic: [min, max] seconds between dashes
        public float range, mult, dur, cool, wait;
        public string[] present;
    }

    [Serializable]
    public class PulseData
    {
        public float period, gain;
        public string[] present;
    }

    [Serializable]
    public class SpinData
    {
        public float[] every;
        public float dur;
        public string[] present;
    }

    [Serializable]
    public class AmphiData
    {
        public string home;        // "water" | "ground"
        public float[] settle, rise;
        public string[] present;
    }

    /// <summary>A species' personality (BEH in ecology-species.js): how it steers on top of the shared boids.</summary>
    [Serializable]
    public class BehaviourData
    {
        public string mood, text;
        public float school, wander, wanderRate, turn, vortex;
        public float[] z;          // depth band [top, bottom], 0..1
        public float minSp;
        public string[] prey;
        public float sight, chase, speedMul;
        public DashData dash;
        public float train, sepMul, stalk;
        public bool cloak;
        public float glide;
        public PulseData pulse;
        public SpinData spin;
        public AmphiData amphi;
        public bool puff;
        public float lure, sting, light, lured, stopgo;
        public string[] hosts;
        public float blink;
        public string[] present;
        public string json;
    }

    /// <summary>A species' place in the population (ECO in ecology-species.js).</summary>
    [Serializable]
    public class EcoData
    {
        public float pop;
        public string[] eats;
        public bool graze;
        public float @catch;
        public float rest;
        public string flee;        // "school" | "bolt" | ...
        public float contagion;
        public bool spinCatch, dive;
        public string[] present;
        public string json;
    }

    /// <summary>
    /// One part of a species' rig: a row of the web's part texture (16 floats, pipeline/lib/rig.mjs; ecology-render.js FISH_VS).
    /// group: 0 plate/body, 1 head/eye, 2 whisker, 3 tail, 4 leg/fin (2 and above 3.5 are rigid: they swing about anchor).
    /// grad: the y range for the part's gradient. parent: index of the part it hangs from, or -1. spineY: where on the spine it rides.
    /// pose: four keyed pose angles (used when the species has keyT). tex1: the texel's two remaining floats, kept as they are.
    /// </summary>
    [Serializable]
    public class RigPart
    {
        public int index;
        public string id;          // "koi-00-head-C"
        public string role;        // "head"
        public string side;        // "L" | "R" | "C"
        public float group, sideSign;
        public float[] anchor, grad, tex1;
        public float beatAmp, phase, parent, spineY;
        public float[] pose;
    }

    /// <summary>A stroke of a species' line art, in species units (x across, y down the body from bounds[1]); part indexes parts.</summary>
    [Serializable]
    public class SpeciesStroke
    {
        public int part;
        public bool closed;
        public float[] pts;
    }

    /// <summary>Fill triangles: verts are x, y, part per vertex; tris three indices a triangle.</summary>
    [Serializable]
    public class FillMesh
    {
        public float[] verts;
        public int[] tris;
    }

    /// <summary>A closed outline given to a part whose drawing leaves it open (core-outlines.json). Flat points, last = first.</summary>
    [Serializable]
    public class CoreOutline
    {
        public int part;
        public float[] outline;
        public string by;
        public string how;
    }

    [Serializable]
    public class SpeciesData : ForgeFile
    {
        public string key, name, sheet, order, family, sci, blurb;
        public SwimData swim;
        public float weight;
        public float[] bounds;     // x0, y0, x1, y1
        public float spineY0;      // bounds[1]: where the spine starts
        public float spineLength;  // bounds[3] - bounds[1]
        public float[] keyT;
        public CloudData cloud;
        public int tier;           // 1 common, 2 mid, 3 apex; 0 none
        public float wing;         // how much fins beat out of plane like wings (0: rows them flat)
        public HueData hue;
        public EvolveData evolve;
        public BehaviourData beh;
        public EcoData eco;
        public List<RigPart> parts = new List<RigPart>();
        public List<SpeciesStroke> strokes = new List<SpeciesStroke>();
        public bool hasFill;
        public FillMesh fill;
        public List<CoreOutline> coreOutlines = new List<CoreOutline>();
    }

    // =====================================================================================================================
    // looks.json, shapes.json
    // =====================================================================================================================

    /// <summary>A species' look in the renderer: material, pattern and five colours (body, shade, glow, line, accent), with amounts.</summary>
    [Serializable]
    public class LookData
    {
        public string key, name, order, family;
        public string material;    // plain | skin | glass | ember | shell | golem | energy
        public string pattern;     // none | spots | bands | veins | koi | scales
        public string[] colors;    // five "#rrggbb"
        public float vein, veinSize, veinSeed, fresnel, opacity, emissive;
        public string by;
        public string[] present;   // veinSeed not present: the renderer uses the creature's own seed
        public string json;
    }

    [Serializable]
    public class LooksFile : ForgeFile
    {
        public LookData defaults;
        public List<LookData> looks = new List<LookData>();
    }

    [Serializable]
    public class ShapePartData
    {
        public string name;        // the species part id ("koi-00-head-C")
        public string @as;         // "" | solid | tube | lines
        public string mode;
        public float thick, inner, crease, edge, res;
        public string[] present;
    }

    /// <summary>How a species' drawing is made solid (creature-shapes.json). Defaults: belly, 0.7, 0.2, 0.3, 0.05, 0.3, 0.07, 1, wings solid.</summary>
    [Serializable]
    public class ShapeData
    {
        public string key, name, by;
        public string mode;        // belly | blade | plate
        public float thick, inner, crease, edge, wingThick, cap, res;
        public bool wings;         // false: wings and fins stay lines
        public string[] present;
        public List<ShapePartData> parts = new List<ShapePartData>();
    }

    [Serializable]
    public class ShapesFile : ForgeFile
    {
        public ShapeData defaults;
        public List<ShapeData> shapes = new List<ShapeData>();
    }

    // =====================================================================================================================
    // taxonomy.json, catalog.json
    // =====================================================================================================================

    [Serializable] public class TaxSpecies { public string sci, common, file, was; }
    [Serializable] public class TaxGenus { public string name, note; public List<TaxSpecies> species = new List<TaxSpecies>(); }
    [Serializable] public class TaxFamily { public string name, common; public List<TaxGenus> genera = new List<TaxGenus>(); }
    [Serializable] public class TaxOrder { public string name, common, rule; public List<TaxFamily> families = new List<TaxFamily>(); }

    [Serializable]
    public class TaxonomyFile : ForgeFile
    {
        public string about;
        public List<TaxOrder> orders = new List<TaxOrder>();
    }

    [Serializable] public class CatOrder { public string name, common, rule; public string[] families; }
    [Serializable] public class CatFamily { public string id, name, blurb, hue, order; public string[] sheets; }
    [Serializable]
    public class CatSheet
    {
        public string key, name, family;
        public string[] features;
        public int order;
        public string hero;
        public int parts, shown, hiddenEmpty, hiddenRepeat, hiddenReplaced;
    }
    [Serializable] public class CatDrawing { public string id; public string[] parts, sheets; }

    [Serializable]
    public class CatalogFile : ForgeFile
    {
        public string about;
        public List<CatOrder> orders = new List<CatOrder>();
        public List<CatFamily> families = new List<CatFamily>();
        public List<CatSheet> sheets = new List<CatSheet>();
        public List<CatDrawing> drawings = new List<CatDrawing>();
    }

    // =====================================================================================================================
    // ecology/foodweb.json
    // =====================================================================================================================

    /// <summary>Who eats whom by body: a hunter takes prey band[0]..band[1] times lighter (weight = length cubed); plate, claw factors.</summary>
    [Serializable] public class WebRules { public float[] band; public float plate, claw; }
    [Serializable] public class TierRule { public float mass; public string name; public float scale; }
    [Serializable] public class PodRules { public float crack, spores, reseal, sporeLife, reach, crackEnergy; }
    [Serializable] public class ParaRules { public float life, meals, upkeep, speed, tug, slot, maxTier, shake; }
    [Serializable] public class DashRules { public float dur, cool, cost; }
    [Serializable] public class GoalRules { public float tier, traits, parts; }

    /// <summary>The diet game's numbers (RULES in packages/ecology/ecology-diet.js).</summary>
    [Serializable]
    public class DietRules
    {
        public float gut, frameAt, traitAt, slots, starve, massCap, drain, mealEnergy, energyCap, scaleStep, digest, sight;
        public float[] startGut;
        public List<TierRule> tiers = new List<TierRule>();
        public WebRules web;
        public PodRules pods;
        public ParaRules para;
        public DashRules dash;
        public GoalRules goal;
    }

    [Serializable] public class FrameDef { public string key, name; public float up; }
    [Serializable] public class TraitDef { public string key, name; public float up; public string[] not, only; public int maxTier; public string[] from; }
    [Serializable] public class MoveLists { public string[] wing, leg, claw; }
    [Serializable] public class LeapDash { public string mode; public float range, mult, dur, cool; }
    [Serializable] public class TierLists { public string[] tier1, tier2, tier3; }
    [Serializable] public class EvolveRule { public string key; public string[] next; public int meals; }

    /// <summary>A species' hand-written menu (exceptions on top of the body web) and what the web needs to know of it.</summary>
    [Serializable]
    public class MenuDef
    {
        public string key;
        public string[] prey, eats, hosts;
        public bool graze, spinCatch;
        public float swimLen;
    }

    /// <summary>The AI director's numbers (RULES in packages/ecology/ecology-director.js).</summary>
    [Serializable]
    public class DirectorRules
    {
        public float every, preyMin, preyNear, born, flood, leave, threatMax, threatNear, calm;
        public float[] @out;
        public float tries;
    }

    [Serializable]
    public class FoodWebFile : ForgeFile
    {
        public DietRules rules;
        public WebRules coreWeb;
        public List<FrameDef> frames = new List<FrameDef>();
        public List<TraitDef> traits = new List<TraitDef>();
        public MoveLists move;
        public LeapDash leapDash;
        public TierLists tiers;
        public List<EvolveRule> evolve = new List<EvolveRule>();
        public List<MenuDef> menus = new List<MenuDef>();
        public DirectorRules director;
    }

    // =====================================================================================================================
    // manifest.json
    // =====================================================================================================================

    [Serializable] public class ManifestEntry { public string path, kind; public long bytes; }

    [Serializable]
    public class ManifestFile : ForgeFile
    {
        public string generated;
        public long totalBytes;
        public List<ManifestEntry> files = new List<ManifestEntry>();
    }
}
