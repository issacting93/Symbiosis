// Forge.Combat: the plants of a fight — what the combat page does with FloraGrow and EcologyFlora (games/the-maw/combat/index.html
// growPlants, plantAt; packages/flora/ecology-flora.js). The False Plant hides among eight grown plants with grass between them;
// the Cloak Rogue gives itself away by the eighteen it brushes.
//
// Who does what:
//   the fight      (Forge.Combat.Logic) knows a plant only as a place, a height and how far it is pushed over: CombatSession.Plants,
//                  stood by the patterns (PlantAt) and bent by the page's own spring every tick (the wash of whatever passes, and
//                  the Rogue's brush). That is what the golden tests hold to the page.
//   this component grows each role's recipes once (the page's ROLES: a few seeds each of grass, turf, sword fern, horsetail, shrub,
//                  sapling, by FloraGrow from Assets/Forge/Data/flora/flora.json), stands the session's plants through a FloraField
//                  in the tank's own space, and hands each plant's push to its instance record every frame (FloraField.SetPush),
//                  so a shaken plant stays one of the instanced many.
//
// As the page draws them: lines in its ink at alpha 0.55 ("a little dim, so the creatures read in front of the plants"), no leaf
// fills, swaying on the tank's clock, their feet on the floor the marks are on (depth 0.97). Stems that the page draws as plain
// lines are FloraField's tubes here, in the same ink dimmed by the same 0.55.
//
// CombatArena makes this component the first time a pattern stands plants, and calls Show every frame.
using System;
using System.Collections.Generic;
using Forge.Flora;
using Forge.Tank;
using UnityEngine;

namespace Forge.Combat
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Forge/Combat Flora")]
    public sealed class CombatFlora : MonoBehaviour
    {
        public const string DataPath = "Assets/Forge/Data/flora/flora.json";

        public TankView view;
        [Tooltip("Assets/Forge/Data/flora/flora.json: FloraGrow's presets and shapes. In the Editor it is found at that path when left empty.")]
        public TextAsset floraJson;
        [Tooltip("Forge/FloraLines, Forge/FloraTubes, Forge/FloraGround. Left empty they are found by name (assign them so a build includes them).")]
        public Shader linesShader, tubesShader, groundShader;
        [Tooltip("How strongly the plants' lines are drawn. The page: 0.55, a little dim, so the creatures read in front of them.")]
        [Range(0f, 1f)] public float alpha = (float)CombatSession.FloraAlpha;
        [Tooltip("A line's width in pixels of the camera's target. The page draws one device pixel.")]
        [Range(0.5f, 6f)] public float lineWidthPx = 1f;
        [Tooltip("Multiplies every plant's sway (1: as the page).")]
        [Range(0f, 3f)] public float wind = 1f;
        [Tooltip("The camera the plants are culled and given their level of detail for. Empty: Camera.main.")]
        public Camera cullCamera;

        /// <summary>The page's INK for a plant's lines (ecology-flora.js).</summary>
        static readonly Color Ink = new Color(0.93f, 0.91f, 0.87f, 1f);

        [NonSerialized] FloraLibrary _lib;
        [NonSerialized] readonly Dictionary<string, PlantDef> _grown = new Dictionary<string, PlantDef>(StringComparer.Ordinal);
        [NonSerialized] FloraField _field;
        [NonSerialized] readonly List<FloraStand> _stood = new List<FloraStand>();
        [NonSerialized] CombatSession _session; [NonSerialized] int _version = -1;
        [NonSerialized] bool _failed, _warned;
        [NonSerialized] double _tdBuilt;

        /// <summary>The fight whose plants stand (the last one shown).</summary>
        public CombatSession Session { get { return _session; } }
        /// <summary>How many plants stand.</summary>
        public int PlantCount { get { return _session != null ? _session.Plants.Count : 0; } }
        public FloraField Field { get { return _field; } }
        /// <summary>Recipes grown so far (at most fifteen: the six roles' seeds).</summary>
        public int RecipesGrown { get { return _grown.Count; } }
        /// <summary>Why nothing is drawn, or "".</summary>
        public string Status { get; private set; }

        void OnEnable()
        {
            if (view == null) view = GetComponent<TankView>();
            if (view == null) view = FindAnyObjectByType<TankView>();
            Status = "";
        }

        void OnDisable()
        {
            if (_field != null) { _field.Dispose(); _field = null; }
            _version = -1; _session = null;
        }

        // ---- shaking a plant ----

        /// <summary>
        /// Shake one plant: a quick shiver of its upper half, `amount` thousandths of its height (a rattle of 20 to 60 reads), that
        /// dies away in a third of a second. plantIndex: its place in the fight's list (CombatSession.Plants). False: no such plant.
        /// </summary>
        public bool Shake(int plantIndex, double amount)
        {
            var p = Plant(plantIndex); if (p == null) return false;
            p.Rattle = Math.Max(p.Rattle, Math.Abs(amount));
            return true;
        }

        /// <summary>
        /// Push one plant the way something brushes past it: the page's p.bvx += dvx, p.bvy += dvy (thousandths of its height a
        /// second, along the tank's x and y). It leans, swings back and settles by the page's spring. The Cloak Rogue gives every
        /// plant within 26 px of it 2400 x dt of this, each tick, along its heading.
        /// </summary>
        public bool Push(int plantIndex, double dvx, double dvy)
        {
            var p = Plant(plantIndex); if (p == null) return false;
            p.Push(dvx, dvy);
            return true;
        }

        CombatPlant Plant(int i) { return _session != null && i >= 0 && i < _session.Plants.Count ? _session.Plants[i] : null; }

        // ---- growing ----

        bool EnsureLibrary()
        {
            if (_lib != null) return true;
            if (_failed) return false;
            var json = floraJson;
#if UNITY_EDITOR
            if (json == null) json = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath);
#endif
            if (json == null) { Fail("no flora.json (assign " + DataPath + " to Flora Json; Forge/Combat/Create Combat Scene does)"); return false; }
            try { _lib = FloraLibrary.Parse(json.text); }
            catch (Exception e) { Fail("flora.json could not be read: " + e.Message); return false; }
            return true;
        }

        bool EnsureField()
        {
            if (_field != null && _field.Ready) return true;
            if (_failed) return false;
            var ls = linesShader != null ? linesShader : Shader.Find("Forge/FloraLines");
            var ts = tubesShader != null ? tubesShader : Shader.Find("Forge/FloraTubes");
            var gs = groundShader != null ? groundShader : Shader.Find("Forge/FloraGround");
            if (ls == null || ts == null || gs == null) { Fail("shader Forge/FloraLines, Forge/FloraTubes or Forge/FloraGround was not found (check Assets/Forge/Flora/Shaders for compile errors)"); return false; }
            if (_field != null) _field.Dispose();
            _field = new FloraField(ls, ts, gs); _version = -1;
            return _field.Ready;
        }

        void Fail(string why)
        {
            _failed = true; Status = why;
            if (!_warned) { Debug.LogWarning("CombatFlora: " + why + ". The fight goes on without its plants drawn.", this); _warned = true; }
        }

        /// <summary>The page's GROWN[role][n % count]: the role's recipe for this seed, grown the first time it is asked for (G.grow with seed (preset.seed || 1) + i x 101).</summary>
        public PlantDef Recipe(PlantRole role, int seed)
        {
            if (role == null || !EnsureLibrary()) return null;
            string key = role.Preset + "-" + seed; PlantDef d;
            if (_grown.TryGetValue(key, out d)) return d;
            try { d = _lib.Grow(role.Preset, PlantRole.SeedOf(seed)); }
            catch (Exception e) { Debug.LogWarning("CombatFlora: FloraGrow could not grow " + key + ": " + e.Message, this); d = null; }
            _grown[key] = d;
            return d;
        }

        // ---- standing and drawing ----

        void Stand(CombatSession s)
        {
            _stood.Clear();
            double td = view.TankDepth, lift = -(1.0 - CombatSession.FloorAt) * td;   // the foot on the floor the marks are on: 0.97 of the depth (the field's z is down from the tank's floor)
            for (int i = 0; i < s.Plants.Count; i++)
            {
                var p = s.Plants[i]; var def = Recipe(p.Role, p.Seed);
                // a plant with no recipe still takes its place in the list (def null: FloraField leaves it out), so a plant's index is the same here and in the fight
                var st = new FloraStand { def = def, x = p.X, y = p.Y, size = p.Tall / 1000.0, yaw = 0, phase = p.Phase, delay = 0, sway = 1, dz = lift };
                st.r = Ink.r; st.g = Ink.g; st.b = Ink.b;
                _stood.Add(st);
            }
            _field.Set(_stood);
            _session = s; _version = s.PlantsVersion; _tdBuilt = td;
        }

        /// <summary>Stand and draw the fight's plants for this frame, each bent as the fight has it. Call every frame (with no plants it does nothing, and grows nothing).</summary>
        public void Show(CombatSession s)
        {
            if (s == null || view == null || !isActiveAndEnabled) return;
            if (s.Plants.Count == 0) { _session = s; _version = s.PlantsVersion; if (_field != null && _field.PlantCount > 0) _field.Set(null); return; }
            if (!EnsureLibrary() || !EnsureField()) return;
            if (!ReferenceEquals(s, _session) || s.PlantsVersion != _version || _field.PlantCount != s.Plants.Count || view.TankDepth != _tdBuilt) Stand(s);
            for (int i = 0; i < s.Plants.Count; i++) { var p = s.Plants[i]; _field.SetPush(i, (float)p.Bx, (float)p.By, (float)p.Rattle); }

            var cam = cullCamera != null ? cullCamera : Camera.main;
            float u = view.unitsPerTankUnit;
            var f = new FloraFrame();
            // the field is the tank: web (x, y, z down from the floor) -> the tank view's (-(x - W/2), -z, y - H/2) x units
            f.fieldToWorld = FloraField.FieldToWorld(view.transform.localToWorldMatrix, (float)view.TankW, (float)view.TankH, u);
            f.time = view.Clock != null ? (float)view.Clock.T : Time.time;
            f.grow = 1e6f;
            Vector2 toCam = new Vector2(0f, 1f);
            if (cam != null)
            {
                double cx, cy, cz; view.TankFromWorld(cam.transform.position, out cx, out cy, out cz);
                var d = new Vector2((float)(cx - view.TankW * 0.5), (float)(cy - view.TankH * 0.5));
                if (d.sqrMagnitude > 1e-6f) toCam = d.normalized;
            }
            f.view = toCam;
            f.fog = new Vector2(1e8f, 1e9f);
            f.cullFar = 0f;
            float a = Mathf.Clamp01(alpha);
            f.ink = Ink; f.bark = new Color(Ink.r * a, Ink.g * a, Ink.b * a, 1f); f.sky = Color.black; f.ground = Color.black;
            f.drawGround = false; f.fill = false;
            f.alpha = a; f.tint = 0.7f; f.lift = 0f;
            f.widthPx = lineWidthPx;
            f.full = cam == null; f.bias = 1f;
            f.wind = wind; f.gust = 0f;
            f.style = null; f.lights = null;
            f.layer = gameObject.layer; f.onlyCamera = null;
            _field.Draw(cam, ref f);
        }
    }
}
