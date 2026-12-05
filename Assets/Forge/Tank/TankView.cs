// Forge.Tank: a tank of many creatures, simulated by Forge.Sim.World and drawn with the Forge creature renderer — the web's
// Cybernetic Ecology tank (world/forges/fish-tool/Cybernetic Ecology.html) and the base of "The Maw: combat patterns"
// (games/the-maw/combat/index.html).
//
// Each frame (Play mode): step the world once by the frame's time cut into quanta (the pages' EcoCore.Clock(1200, 60): there is
// no interpolation on the web, a step is a frame), hand its events to the C# events below, build the meshes of any species that
// has just appeared (a few milliseconds' worth a frame), then draw: sort the creatures into runs of one species, write each one's
// 20 spine points and its record into CreatureGpuData (ecology-render.js writeSpines), and issue one instanced draw per run for
// the cores and one for the lines.
//
// SPACE. The sim works in the web's tank units: x, y in the plane (0 .. Config.W, 0 .. Config.H; 2240 x 2240 by default), z the
// depth, 0 at the surface down to TankDepth at the floor; a body is some 50 to 300 units long. The tank stands on this transform:
//     local = ( -(x - W/2), TankDepth - z, y - H/2 ) x unitsPerTankUnit
// which is Forge.Render's web (x, y, z) -> Unity (-x, -z, y), with the floor at local y = 0 and the tank's middle over the origin.
// WorldFromTank / TankFromWorld do it. The shaders build each spine's frame against WORLD up: turn this transform about Y only.
//
// ONE AT A TIME. The creature buffers are bound as shader globals, so only one of TankView / SpecimenView (or anything else that
// calls CreatureGpuData.BindGlobals) can be enabled at once: the last to bind is what every creature shader reads.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Forge.Core;
using Forge.Kit;
using Forge.Render;
using Forge.Sim;
using Forge.Specimen;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Forge.Tank
{
    public enum TankStepMode
    {
        /// <summary>One step a frame, of the frame's time in whole 1/1200 s quanta, at most 0.05 s (both web pages).</summary>
        WebClock,
        /// <summary>Steps of exactly 1/60 s, as many as the frame's time holds (at most 4): a run replays whatever the frame rate.</summary>
        Fixed60,
    }

    [DisallowMultipleComponent]
    [AddComponentMenu("Forge/Tank View")]
    public sealed class TankView : MonoBehaviour
    {
        public const int K = CreatureRows.K;

        [Header("Data")]
        public ForgeDatabase database;
        [Tooltip("Assets/Forge/Data/ecology/foodweb.json: the species' order and who eats whom.")]
        public TextAsset foodweb;
        [Tooltip("Assets/Forge/Data/species/*.json, one per species, named by its key (koi.json). Forge/Tank/Create Tank Scene fills this.")]
        public TextAsset[] speciesJson = new TextAsset[0];

        [Header("Tank")]
        [Tooltip("How many creatures, shared out between the species by their share of a mixed tank (ecology-sim.js desired()).")]
        [Min(0)] public int count = 60;
        public uint seed = 1;
        [Tooltip("Only these species (their keys: koi, wisp, hunter ...), sharing the count by the same rule. Empty: the mixed tank, which at 60 creatures is some 36 species, each with meshes to build.")]
        public string[] onlySpecies = new string[0];
        [Tooltip("The tank is four times this across, in tank units (the combat page: 560, a tank of 2240 x 2240).")]
        [Min(50f)] public float view = 560f;
        [Tooltip("How deep the tank is against its width (cfg.dz): the combat page's 0.143, the tank page's 0.8.")]
        [Range(0.02f, 1f)] public float depth = 0.143f;
        [Tooltip("World units per tank unit. 0.01: the default tank is 22.4 units across and a koi about 0.75 long.")]
        [Min(1e-5f)] public float unitsPerTankUnit = 0.01f;
        [Tooltip("Steps of 1/60 s run before the first frame so the tank has settled (the tank page runs 90).")]
        [Range(0, 600)] public int warmUpSteps = 90;
        [Tooltip("Creatures the GPU buffers hold. More than this are simulated but not drawn.")]
        [Min(1)] public int maxCreatures = 512;

        [Header("Time")]
        public TankStepMode stepMode = TankStepMode.WebClock;
        [Range(0f, 4f)] public float pace = 1f;
        public bool paused = false;

        [Header("Draw")]
        public bool cores = true;
        public bool lines = true;
        [Tooltip("Coarser cores for small parts (the tank page's Light detail): much quicker to build, which is what a crowd of many species needs.")]
        public bool lightDetail = true;
        [Tooltip("Wings and fins get a thin solid too (the web's default).")]
        public bool wingsSolid = true;
        [Tooltip("Milliseconds a frame may spend building the meshes of species not seen yet (at least one species a frame). Their creatures appear when built.")]
        [Range(1f, 200f)] public float buildBudgetMs = 12f;
        [Tooltip("Line width in CSS pixels, as the web counts them (it draws 1), at the depth the camera looks at.")]
        [Range(0.25f, 6f)] public float lineWidthCss = 1f;
        [Tooltip("Device pixels per CSS pixel (2 on a Retina display). 0: automatic.")]
        [Range(0f, 4f)] public float screenScale = 0f;
        [Tooltip("The halo round every line (the tank page's Glow: 1.2; the combat page: 0). Needs ForgeDisplayFeature on the URP renderer.")]
        [Range(0f, 2f)] public float glow = 0f;
        [Range(0f, 1.5f)] public float coreBrightness = 1f;
        [Tooltip("How far the body wave swings, against the body's length (both pages: 0.03).")]
        [Range(0f, 0.08f)] public float wiggle = 0.03f;
        [Tooltip("Deep creatures are dimmer: lit = max(the species' own glow, 1 - 0.8 x depth), squared (the tank page). Off: lit evenly (the combat page's render.lit = 1).")]
        public bool depthGloom = true;
        [Tooltip("This share of the creatures are shadow fish, drawn at 9% (the tank page's Dark fish: 0.3; the combat page: 0).")]
        [Range(0f, 1f)] public float dark = 0.3f;
        [Tooltip("Species that blink do (beh.blink).")]
        public bool blink = true;

        [Header("Materials (templates; the view draws with its own copies)")]
        [Tooltip("A Forge/CreatureLines material. Empty: one is made from the shader.")]
        public Material lineMaterial;
        [Tooltip("A Forge/CreatureCore material. Empty: one is made from the shader.")]
        public Material coreMaterial;

        // ---- what happened in the tank (raised after each step, between steps: a handler may Spawn, Kill and Despawn) ----------
        /// <summary>A bit B and holds it.</summary>
        public event Action<EcoEvent> Caught;
        /// <summary>A swallowed B whole.</summary>
        public event Action<EcoEvent> Swallowed;
        /// <summary>A bit B and was stung.</summary>
        public event Action<EcoEvent> Stung;
        /// <summary>A twisted free of B.</summary>
        public event Action<EcoEvent> Escaped;
        /// <summary>A was eaten by B at the end of its struggle.</summary>
        public event Action<EcoEvent> Eaten;
        /// <summary>A died by the caller's hand (World.Kill) or with nothing holding it.</summary>
        public event Action<EcoEvent> Died;
        /// <summary>A joined the tank.</summary>
        public event Action<EcoEvent> Born;
        /// <summary>A left the tank (its slot is free).</summary>
        public event Action<EcoEvent> Removed;
        /// <summary>Every event, before the one for its kind.</summary>
        public event Action<EcoEvent> AnyEvent;
        /// <summary>
        /// Raised straight after each World.Step, with the step's dt in seconds, before this frame's events are handed out and before
        /// anything is drawn: the place for whoever has the last word on a creature's row (the combat page's patterns place their
        /// creatures here, after the tank has moved them). Between steps: a handler may Spawn and Kill.
        /// </summary>
        public event Action<double> Stepped;

        // ---- runtime ----------------------------------------------------------------------------------------------------------
        sealed class SpeciesEntry
        {
            public bool tried, ok, seeThrough;
            public SpeciesDef def;
            public SpeciesGeometry geo;
            public Mesh lineMesh, coreMesh;
            public Material coreMat;
            public float len, reach, glow;
            public double amp, wavesTau, blink;
            public readonly double[] wave = new double[K];   // 0.12 + 0.88 s^ampPow at each spine point
        }

        [NonSerialized] World _world;
        [NonSerialized] EcologyData _data;
        [NonSerialized] Clock _clock;
        [NonSerialized] IHost _host;
        [NonSerialized] CreatureGpuData _gpu;
        [NonSerialized] SpeciesEntry[] _species;
        [NonSerialized] bool[] _needed;
        [NonSerialized] Material _lineMat;
        [NonSerialized] readonly Material[] _coreMats = new Material[12];   // (bare, plain, skin, glass, ember, shell) x (opaque, see-through)
        [NonSerialized] int _partsUsed, _maxParts;
        [NonSerialized] long[] _keys;
        [NonSerialized] int[] _runStart, _runCount, _runSpecies;
        [NonSerialized] Vector3[] _runMin, _runMax;
        [NonSerialized] bool _failed, _warned, _stepFailed, _builtCores, _builtLight, _builtWings, _looksCores;
        [NonSerialized] double _fixedAcc;
        [NonSerialized] string _status = "";
        [NonSerialized] readonly Stopwatch _watch = new Stopwatch();
        [NonSerialized] float _lineWorld;

        static readonly int LineWidthPxId = Shader.PropertyToID("_LineWidthPx");
        static readonly int LineWidthWorldId = Shader.PropertyToID("_LineWidthWorld");

        /// <summary>The simulation (null until the first frame, or when the data is missing).</summary>
        public World World { get { return _world; } }
        public EcologyData Data { get { return _data; } }
        public Clock Clock { get { return _clock; } }
        public string Status { get { return _status; } }

        /// <summary>What the simulation asks mid-step (the player's hand, later the Maw). Null: nothing (NoHost).</summary>
        public IHost Host
        {
            get { return _host; }
            set { _host = value; if (_world != null) _world.Host = value ?? NoHost.Instance; }
        }

        // readout
        /// <summary>Milliseconds the last frame's simulation step took, and its drawing (sorting, writing the buffers, the draw calls), smoothed.</summary>
        public float StepMs { get; private set; }
        public float DrawMs { get; private set; }
        /// <summary>Meals since the tank was made: creatures swallowed whole, or eaten at the end of a struggle.</summary>
        public int Meals { get; private set; }
        public int Catches { get; private set; }
        public int Escapes { get; private set; }
        public int Births { get; private set; }
        public int Deaths { get; private set; }
        /// <summary>Creatures in the tank, and how many of them the last frame drew (fewer while species are still being built).</summary>
        public int CreatureCount { get { return _world != null ? _world.N : 0; } }
        public int DrawnCount { get; private set; }
        public int DrawCalls { get; private set; }
        public int SpeciesBuilt { get; private set; }
        public int SpeciesWaiting { get; private set; }

        /// <summary>
        /// The whole width of a creature's line in world units, when something knows the depth the camera looks at (TankCamera sets
        /// this every frame: the web's rule, one CSS pixel there). 0: the shader measures a pixel at each creature's own depth.
        /// </summary>
        public float LineWidthWorld { get { return _lineWorld; } set { _lineWorld = Mathf.Max(0f, value); } }

        // ---- the tank's space -------------------------------------------------------------------------------------------------

        public double TankW { get { return _world != null ? _world.Config.W : view * World.WorldScale; } }
        public double TankH { get { return _world != null ? _world.Config.H : view * World.WorldScale; } }
        public double TankDepth { get { return _world != null ? _world.TankDepth : Math.Max(60.0, view * World.WorldScale * 0.9 * depth); } }

        /// <summary>A point of the tank (x, y in the plane, z the depth in tank units: 0 the surface, TankDepth the floor) in this transform's space.</summary>
        public Vector3 LocalFromTank(double x, double y, double z)
        {
            double s = unitsPerTankUnit;
            return new Vector3((float)(-(x - TankW * 0.5) * s), (float)((TankDepth - z) * s), (float)((y - TankH * 0.5) * s));
        }

        public Vector3 WorldFromTank(double x, double y, double z) { return transform.TransformPoint(LocalFromTank(x, y, z)); }

        public void TankFromWorld(Vector3 world, out double x, out double y, out double z)
        {
            Vector3 l = transform.InverseTransformPoint(world);
            double s = unitsPerTankUnit;
            x = TankW * 0.5 - l.x / s; y = TankH * 0.5 + l.z / s; z = TankDepth - l.y / s;
        }

        /// <summary>A direction of the tank (dz: toward the floor) as a world direction, not normalized.</summary>
        public Vector3 WorldDirFromTank(double dx, double dy, double dz) { return transform.TransformDirection(new Vector3((float)-dx, (float)-dz, (float)dy)); }

        /// <summary>A world direction as a direction in the tank's plane (its part along the tank's up is dropped).</summary>
        public void TankDirFromWorld(Vector3 world, out double dx, out double dy)
        {
            Vector3 l = transform.InverseTransformDirection(world);
            dx = -l.x; dy = l.z;
        }

        /// <summary>World units per tank unit, with this transform's scale.</summary>
        public float WorldScale { get { return unitsPerTankUnit * Mathf.Abs(transform.lossyScale.x); } }

        /// <summary>Where the creature in slot s is (its head), in world space.</summary>
        public Vector3 CreaturePosition(int s)
        {
            var r = _world.R;
            return WorldFromTank(r.X[s], r.Y[s], r.Z[s] * _world.TankDepth);
        }

        /// <summary>Device pixels per CSS pixel: the screenScale field, or (0) the editor's pixels per point / a player's DPI.</summary>
        public float ScreenScale()
        {
            if (screenScale > 0f) return screenScale;
#if UNITY_EDITOR
            return Mathf.Max(1f, UnityEditor.EditorGUIUtility.pixelsPerPoint);
#else
            float dpi = Screen.dpi;
            return dpi > 0f ? Mathf.Clamp(Mathf.Round(dpi / 110f), 1f, 3f) : 1f;
#endif
        }

        // ---- lifecycle --------------------------------------------------------------------------------------------------------

        void OnEnable() { _failed = false; _warned = false; }
        void OnDisable() { ReleaseGpu(); }
        void OnDestroy() { ReleaseGpu(); }

        /// <summary>Throw the tank away and make it again from the fields (count, seed, view, depth) on the next frame.</summary>
        public void Restart()
        {
            ReleaseGpu();
            _world = null; _data = null; _clock = null; _failed = false; _warned = false; _stepFailed = false;
            Meals = Catches = Escapes = Births = Deaths = 0;
        }

        /// <summary>Build every species' meshes again on the coming frames (after changing lightDetail or wingsSolid).</summary>
        public void RebuildMeshes() { ReleaseGpu(); }

        void ReleaseGpu()
        {
            if (_gpu != null) { _gpu.Dispose(); _gpu = null; }
            if (_species != null)
                for (int i = 0; i < _species.Length; i++)
                {
                    var e = _species[i];
                    if (e == null) continue;
                    Kill(e.lineMesh); Kill(e.coreMesh);
                    _species[i] = null;
                }
            for (int i = 0; i < _coreMats.Length; i++) { Kill(_coreMats[i]); _coreMats[i] = null; }
            Kill(_lineMat); _lineMat = null;
            _partsUsed = 0; SpeciesBuilt = 0;
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        bool Fail(string why)
        {
            _status = why; _failed = true;
            if (!_warned) { Debug.LogWarning("TankView: " + why, this); _warned = true; }
            return false;
        }

        // ---- the world --------------------------------------------------------------------------------------------------------

        bool EnsureWorld()
        {
            if (_world != null) return true;
            if (_failed) return false;
            if (database == null) return Fail("No ForgeDatabase assigned (Assets/Forge/Generated/ForgeDatabase.asset; run Forge/Import Data if it does not exist).");
            if (foodweb == null) return Fail("No food web assigned (Assets/Forge/Data/ecology/foodweb.json).");
            if (speciesJson == null || speciesJson.Length == 0) return Fail("No species files assigned (Assets/Forge/Data/species/*.json). Forge/Tank/Create Tank Scene fills the list.");
            try
            {
                var files = new Dictionary<string, TextAsset>(StringComparer.Ordinal);
                for (int i = 0; i < speciesJson.Length; i++) if (speciesJson[i] != null) files[speciesJson[i].name] = speciesJson[i];
                _data = EcologyData.FromJson(foodweb.text, key =>
                {
                    TextAsset t;
                    if (!files.TryGetValue(key, out t)) throw new InvalidOperationException("the food web names species '" + key + "' but no " + key + ".json is in the species list");
                    return t.text;
                });
                var cfg = TankConfig.Combat(view);
                cfg.Dz = depth;
                _world = new World(_data, cfg, seed);
                _world.Host = _host ?? NoHost.Instance;
                _world.Reserve(Math.Max(512, Math.Max(count * 2, maxCreatures)));
                _world.Populate(Wanted());
                for (int i = 0; i < warmUpSteps; i++) _world.Step(1.0 / 60.0);
                _world.ClearEvents();   // the first creatures' Born events and the warm-up's: nobody was listening yet
                _clock = new Clock(1200, 60);
                _fixedAcc = 0;
                _needed = new bool[_data.Keys.Length];
                _status = _world.N + " creatures of " + _data.Keys.Length + " species";
                return true;
            }
            catch (Exception e)
            {
                _world = null; _data = null;
                Debug.LogException(e, this);
                return Fail("The tank could not be made: " + e.Message);
            }
        }

        // ecology-sim.js desired(): each species' number, by its share (ECO pop) of the tank; of the chosen species only when some are named.
        int[] Wanted()
        {
            bool all = true;
            if (onlySpecies != null) for (int i = 0; i < onlySpecies.Length; i++) if (_data.IndexOf(onlySpecies[i]) >= 0) all = false;
            if (all) return _data.Desired(count);
            var want = new int[_data.Pop.Length];
            double total = 0;
            for (int i = 0; i < onlySpecies.Length; i++) { int k = _data.IndexOf(onlySpecies[i]); if (k >= 0 && want[k] == 0) { want[k] = -1; total += _data.Pop[k]; } }
            for (int k = 0; k < want.Length; k++) want[k] = want[k] < 0 && total > 0 ? Math.Max(1, (int)Math.Floor(_data.Pop[k] * count / total + 0.5)) : 0;
            return want;
        }

        bool EnsureGpu()
        {
            if (_gpu != null) return _lineMat != null;
            int ns = _data.Keys.Length;
            _maxParts = 1;
            for (int i = 0; i < ns; i++)
            {
                var def = database.Species(_data.Keys[i]);
                if (def != null && def.data != null && def.data.parts != null) _maxParts += def.data.parts.Count;
            }
            int cap = Mathf.Max(1, maxCreatures);
            _gpu = new CreatureGpuData(cap, 1, ns, _maxParts);
            _species = new SpeciesEntry[ns];
            _partsUsed = 0; SpeciesBuilt = 0;
            if (_keys == null || _keys.Length != cap)
            {
                _keys = new long[cap];
                _runStart = new int[cap]; _runCount = new int[cap]; _runSpecies = new int[cap];
                _runMin = new Vector3[cap]; _runMax = new Vector3[cap];
            }
            _lineMat = Copy(lineMaterial, "Forge/CreatureLines");
            if (_lineMat == null || Shader.Find("Forge/CreatureCore") == null)
            {
                Fail("Shader Forge/CreatureLines or Forge/CreatureCore not found (or it failed to compile: select the shader assets in Assets/Forge/Render/Shaders and read their errors).");
                return false;
            }
            _lineMat.SetShaderPassEnabled("SRPDefaultUnlit", false);   // the hidden-line pass: not a web pass
            _builtCores = cores; _builtLight = lightDetail; _builtWings = wingsSolid; _looksCores = cores;
            return true;
        }

        static Material Copy(Material template, string shaderName)
        {
            Material m = null;
            if (template != null && template.shader != null && template.shader.name == shaderName) m = new Material(template);
            else { var sh = Shader.Find(shaderName); if (sh != null) m = new Material(sh); }
            if (m != null) m.hideFlags = HideFlags.HideAndDontSave;
            return m;
        }

        Material CoreMaterial(ForgeLookMaterial? kind, bool transparent)
        {
            int i = (kind.HasValue ? (int)kind.Value + 1 : 0) * 2 + (transparent ? 1 : 0);
            if (_coreMats[i] == null)
            {
                var m = Copy(coreMaterial, "Forge/CreatureCore");
                if (m == null) return null;
                CreatureGpuData.ConfigureCoreMaterial(m, kind, transparent);
                _coreMats[i] = m;
            }
            return _coreMats[i];
        }

        // ---- a species: its meshes, rig and look (once) -----------------------------------------------------------------------

        void BuildSpecies(int i)
        {
            var e = new SpeciesEntry { tried = true };
            _species[i] = e;
            string key = _data.Keys[i];
            try
            {
                var def = database.Species(key);
                if (def == null || def.data == null || def.data.parts == null || def.data.parts.Count == 0)
                    throw new InvalidOperationException("the database has no species '" + key + "' (or it has no parts): run Forge/Import Data");
                var sp = def.data;
                e.def = def;
                var shapeDef = database.Shape(key);
                var shape = shapeDef != null ? shapeDef.data : database.shapeDefaults;
                var opts = new SpeciesCoreOptions { light = lightDetail };
                if (!wingsSolid) opts.wings = false;
                e.geo = SpeciesMeshBuilder.Build(sp, shape, opts, cores);
                e.lineMesh = SpeciesMeshBuilder.LineMesh(e.geo, null);
                if (e.lineMesh != null) e.lineMesh.hideFlags = HideFlags.HideAndDontSave;
                e.coreMesh = SpeciesMeshBuilder.CoreMesh(e.geo, null);
                if (e.coreMesh != null) e.coreMesh.hideFlags = HideFlags.HideAndDontSave;

                var rows = SpeciesMeshBuilder.RigParts(sp);
                if (_partsUsed + rows.Length > _maxParts) throw new InvalidOperationException("the part buffer is full");
                _gpu.SetRig(i, SpeciesMeshBuilder.Rig(sp, e.geo), rows, _partsUsed);
                _partsUsed += rows.Length;

                e.len = e.geo.len > 0f ? e.geo.len : 1f;
                e.reach = Mathf.Max(1f, e.geo.span / e.len);
                e.glow = sp.hue != null ? sp.hue.glow : 0f;
                e.amp = _data.Amp[i];
                e.wavesTau = Math.PI * 2.0 * _world.Species.Waves[i];
                e.blink = _world.Beh.B[i * BehaviourTable.Stride + BehaviourTable.Blink];
                if (double.IsNaN(e.blink)) e.blink = 0;
                for (int k = 0; k < K; k++) e.wave[k] = 0.12 + 0.88 * Math.Pow(k / (K - 1.0), _data.AmpPow[i]);

                ApplyLook(i, e);
                e.ok = true;
                SpeciesBuilt++;
            }
            catch (Exception ex)
            {
                e.ok = false;
                Debug.LogError("TankView: species '" + key + "' could not be built, its creatures are not drawn: " + ex.Message, this);
            }
        }

        // The species' look, as SpecimenView.ApplyLook writes it. The tank pages pass a look whose material is 'own' as no look
        // (EcologyRender.setLook(R, i, L && L.material !== 'own' ? L : null)): the lines in the species' hue over a bare core.
        void ApplyLook(int i, SpeciesEntry e) { ApplyLook(i, e, null, -1f); }

        /// <summary>
        /// A species' look with other colours and another glow, for a look that changes with a creature's state (the combat page's
        /// rageLook: the Blade Hunter cold steel when fed, through amber, to its own red). colors: five "#rrggbb", as LookData.colors;
        /// null: its own look again. emissive under 0: its own. False: the species is not built yet, or has no look of its own to
        /// recolour (material 'own').
        /// </summary>
        public bool OverrideLook(int species, string[] colors, float emissive)
        {
            if (_species == null || _gpu == null || species < 0 || species >= _species.Length) return false;
            var e = _species[species];
            if (e == null || !e.ok) return false;
            LookDef lookDef = database.Look(_data.Keys[species]);
            LookData look = lookDef != null ? lookDef.data : null;
            if (look == null || look.colors == null || look.colors.Length < 5 || string.Equals(look.material, "own", StringComparison.OrdinalIgnoreCase)) return false;
            if (colors != null && colors.Length < 5) return false;
            ApplyLook(species, e, colors, emissive);
            return true;
        }

        void ApplyLook(int i, SpeciesEntry e, string[] colorsOver, float emissiveOver)
        {
            var sp = e.def.data;
            string key = _data.Keys[i];
            // the lines are raised by the core's deepest height x 1.05 so they lie on it (only while cores are drawn)
            float raise = cores && e.coreMesh != null && e.geo.core != null ? e.geo.core.H * 1.05f : 0f;
            LookDef lookDef = database.Look(key);
            LookData look = lookDef != null ? lookDef.data : null;
            ForgeLookMaterial? kind = null; bool transparent = false;
            if (look != null && look.colors != null && look.colors.Length >= 5 && !string.Equals(look.material, "own", StringComparison.OrdinalIgnoreCase))
            {
                ForgeLookMaterial m = ParseMaterial(look.material);
                int web = SpecimenView.WebIndex(key);
                // web makeLook: seed = look.veinSeed ?? (species index + 1)
                float veinSeed = SpeciesDef.Has(look.present, "veinSeed") ? look.veinSeed : (web >= 0 ? web : i) + 1f;
                float opacity = look.opacity > 0f || SpeciesDef.Has(look.present, "opacity") ? look.opacity : 1f;
                float tint = (float)lookDef.Extra("tint").AsDouble;
                _gpu.SetLook(i, ForgeLookGpu.FromLook(colorsOver ?? look.colors, m, ParsePattern(look.pattern), look.vein, look.veinSize > 0f ? look.veinSize : 1f, veinSeed, look.fresnel,
                    opacity, emissiveOver >= 0f ? emissiveOver : look.emissive, tint, raise, 0.16f, true));
                kind = m; transparent = opacity < 1f;
            }
            else
            {
                var hiC = new Color(0.38f, 0.898f, 0.749f);   // DEFAULT_COL_HI
                if (sp.hue != null && sp.hue.hi != null && sp.hue.hi.Length >= 3) hiC = new Color(sp.hue.hi[0], sp.hue.hi[1], sp.hue.hi[2]);
                var loC = new Color(hiC.r * 0.556f, hiC.g * 0.556f, hiC.b * 0.556f);
                if (sp.hue != null && sp.hue.lo != null && sp.hue.lo.Length >= 3 && SpeciesDef.Has(sp.hue.present, "lo")) loC = new Color(sp.hue.lo[0], sp.hue.lo[1], sp.hue.lo[2]);
                string hi = "#" + ColorUtility.ToHtmlStringRGB(hiC), lo = "#" + ColorUtility.ToHtmlStringRGB(loC);
                _gpu.SetLook(i, ForgeLookGpu.FromLook(new[] { hi, lo, hi, hi, hi }, ForgeLookMaterial.Plain, ForgeLookPattern.None, lineRaise: raise, iris: 1f, hasLook: false));
            }
            e.seeThrough = transparent || kind == ForgeLookMaterial.Glass;
            e.coreMat = CoreMaterial(kind, transparent);
        }

        static ForgeLookMaterial ParseMaterial(string s)
        {
            switch ((s ?? "plain").ToLowerInvariant())
            {
                case "skin": return ForgeLookMaterial.Skin;
                case "glass": return ForgeLookMaterial.Glass;
                case "ember": return ForgeLookMaterial.Ember;
                case "shell": return ForgeLookMaterial.Shell;
                default: return ForgeLookMaterial.Plain;   // plain; golem and energy are not ported: drawn as plain
            }
        }

        static ForgeLookPattern ParsePattern(string s)
        {
            switch ((s ?? "none").ToLowerInvariant())
            {
                case "spots": return ForgeLookPattern.Spots;
                case "bands": return ForgeLookPattern.Bands;
                case "veins": return ForgeLookPattern.Veins;
                case "koi": return ForgeLookPattern.Koi;
                case "scales": return ForgeLookPattern.Scales;
                default: return ForgeLookPattern.None;
            }
        }

        // Species in the tank whose meshes are not built yet: one at least, then more while the frame's budget lasts.
        void BuildWaiting()
        {
            var r = _world.R; var ord = _world.Ord;
            int ns = _needed.Length, waiting = 0;
            for (int i = 0; i < ns; i++) _needed[i] = false;
            for (int p = 0, n = _world.N; p < n; p++)
            {
                int sp = r.Species[ord[p]];
                if (!_needed[sp] && _species[sp] == null) { _needed[sp] = true; waiting++; }
            }
            if (waiting == 0) { SpeciesWaiting = 0; return; }
            _watch.Restart();
            for (int i = 0; i < ns && waiting > 0; i++)
            {
                if (!_needed[i]) continue;
                BuildSpecies(i);
                waiting--;
                if (_watch.Elapsed.TotalMilliseconds >= buildBudgetMs) break;
            }
            SpeciesWaiting = waiting;
        }

        // ---- per frame --------------------------------------------------------------------------------------------------------

        void Update()
        {
            if (!Application.isPlaying) return;
            if (!EnsureWorld()) return;

            // a change that needs the meshes again
            if (_gpu != null && (_builtCores != cores && cores || _builtLight != lightDetail || _builtWings != wingsSolid)) ReleaseGpu();

            StepWorld();
            if (!EnsureGpu()) return;
            BuildWaiting();
            if (_looksCores != cores)
            {
                // the lines' raise onto the core follows whether cores are drawn
                _looksCores = cores;
                for (int i = 0; i < _species.Length; i++) if (_species[i] != null && _species[i].ok) ApplyLook(i, _species[i]);
            }

            _watch.Restart();
            Draw();
            DrawMs = Mathf.Lerp(DrawMs, (float)_watch.Elapsed.TotalMilliseconds, 0.1f);
        }

        void StepWorld()
        {
            if (paused || _stepFailed) return;
            double wall = Math.Max(0.0, Time.deltaTime) * pace;
            _watch.Restart();
            bool stepped = false;
            try
            {
                if (stepMode == TankStepMode.WebClock)
                {
                    double dt = _clock.Advance(wall);
                    if (dt > 0) { _world.Step(dt); stepped = true; if (Stepped != null) Stepped(dt); }
                }
                else
                {
                    _fixedAcc += wall;
                    int n = 0;
                    while (_fixedAcc >= 1.0 / 60.0 && n < 4) { _fixedAcc -= 1.0 / 60.0; double fdt = _clock.Fixed(20); _world.Step(fdt); n++; stepped = true; if (Stepped != null) Stepped(fdt); }
                    if (n == 4) _fixedAcc = 0;   // fell behind: drop the backlog
                }
            }
            catch (Exception e)
            {
                _stepFailed = true;
                _status = "The simulation stopped: " + e.Message;
                Debug.LogException(e, this);
            }
            if (stepped) StepMs = Mathf.Lerp(StepMs, (float)_watch.Elapsed.TotalMilliseconds, 0.1f);
            Dispatch();
        }

        /// <summary>
        /// Step the tank now, `steps` times at a sixtieth of a second each (the fixed step: 20 quanta of the clock), whatever the
        /// frame rate, the pace and `paused` say: for moving a scene on by a known amount of its own time in one call (a menu, a
        /// test), when frames come slowly or not at all. beforeEach: called before every step (to move a hand on the player, say).
        /// Stepped fires after every step as it does in a frame, and the events are handed out. Returns the steps taken (fewer if
        /// the simulation stopped on an error). Play mode only. What is drawn changes at the next frame.
        /// </summary>
        public int StepNow(int steps, Action beforeEach = null)
        {
            if (!Application.isPlaying || _stepFailed || !EnsureWorld()) return 0;
            int n = 0;
            try
            {
                for (; n < steps; n++)
                {
                    if (beforeEach != null) beforeEach();
                    double fdt = _clock.Fixed(20);
                    _world.Step(fdt);
                    if (Stepped != null) Stepped(fdt);
                    Dispatch();
                }
            }
            catch (Exception e)
            {
                _stepFailed = true;
                _status = "The simulation stopped: " + e.Message;
                Debug.LogException(e, this);
            }
            return n;
        }

        void Dispatch()
        {
            var w = _world;
            int n = w.EventCount;
            if (n == 0) return;
            // a handler may spawn or kill, which adds events: those are read on this pass too, then all are cleared
            for (int i = 0; i < w.EventCount; i++)
            {
                EcoEvent ev = w.Events[i];
                if (AnyEvent != null) AnyEvent(ev);
                switch (ev.Kind)
                {
                    case EcoEventKind.Swallow: Meals++; if (Swallowed != null) Swallowed(ev); break;
                    case EcoEventKind.Catch: Catches++; if (Caught != null) Caught(ev); break;
                    case EcoEventKind.Sting: if (Stung != null) Stung(ev); break;
                    case EcoEventKind.Escape: Escapes++; if (Escaped != null) Escaped(ev); break;
                    case EcoEventKind.Eaten: Meals++; if (Eaten != null) Eaten(ev); break;
                    case EcoEventKind.Died: Deaths++; if (Died != null) Died(ev); break;
                    case EcoEventKind.Born: Births++; if (Born != null) Born(ev); break;
                    case EcoEventKind.Removed: if (Removed != null) Removed(ev); break;
                }
            }
            w.ClearEvents();
        }

        // ecology-render.js writeSpines + frame: sort into runs, write the rows, draw each run.
        void Draw()
        {
            var w = _world; var r = w.R; var ord = w.Ord;
            int cap = _gpu.MaxCreatures, n = 0;

            // The web sorts by depth band (deepest first), then species, then depth, and draws each stretch of one species. Solid
            // species need no order (the depth buffer), so all of a solid species is one run; a see-through one (glass, opacity < 1)
            // keeps the web's bands, deepest drawn first.
            for (int p = 0, total = w.N; p < total && n < cap; p++)
            {
                int s = ord[p], sp = r.Species[s];
                var e = _species[sp];
                if (e == null || !e.ok) continue;
                double z = r.Z[s];
                if (!(z > 0.0)) z = 0.0; else if (z > 1.0) z = 1.0;
                int band = e.seeThrough ? 9 - (int)Math.Floor(z * 8.0) : 0;
                int zq = 1023 - (int)(z * 1023.0);
                _keys[n++] = ((long)(band * 1024 + sp) << 42) | ((long)zq << 32) | (uint)s;
            }
            Array.Sort(_keys, 0, n);

            double S = unitsPerTankUnit, hw = w.Config.W * 0.5, hh = w.Config.H * 0.5, td = w.TankDepth, time = _clock.T;
            Matrix4x4 l2w = transform.localToWorldMatrix;
            float ls = Mathf.Abs(transform.lossyScale.x), worldScale = (float)S * ls;
            var spine = _gpu.Spine;
            int runs = 0; long lastRun = -1;
            float darkShare = dark;

            for (int i = 0; i < n; i++)
            {
                long key = _keys[i];
                int s = (int)(key & 0xffffffffL);
                long runKey = key >> 42;
                int sp = (int)(runKey & 1023);
                var e = _species[sp];
                if (runKey != lastRun)
                {
                    lastRun = runKey;
                    _runStart[runs] = i; _runCount[runs] = 0; _runSpecies[runs] = sp;
                    _runMin[runs] = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                    _runMax[runs] = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                    runs++;
                }
                int run = runs - 1;
                _runCount[run]++;

                // the spine: the sim's chain, with the body wave laid across it (walking: the body is carried, not waved)
                double bl = w.BodyLength(s);
                double A = wiggle * bl * e.amp * (1.0 - 0.8 * r.Ground[s]);
                double phase = r.Phase[s];
                int co = s * K * 2, zo = s * K, b = i * K;
                Vector3 mn = _runMin[run], mx = _runMax[run];
                for (int k = 0; k < K; k++)
                {
                    int k0 = k > 0 ? k - 1 : 0, k1 = k < K - 1 ? k + 1 : K - 1;
                    double tx = r.Chain[co + k1 * 2] - r.Chain[co + k0 * 2], ty = r.Chain[co + k1 * 2 + 1] - r.Chain[co + k0 * 2 + 1];
                    double tl = Math.Sqrt(tx * tx + ty * ty);
                    if (tl == 0.0) tl = 1.0;
                    tx /= tl; ty /= tl;
                    double off = A * e.wave[k] * Math.Sin(phase - k / (K - 1.0) * e.wavesTau);
                    double x = r.Chain[co + k * 2] + ty * off, y = r.Chain[co + k * 2 + 1] - tx * off, z = r.Cz[zo + k];
                    Vector3 pos = l2w.MultiplyPoint3x4(new Vector3((float)(-(x - hw) * S), (float)((td - z) * S), (float)((y - hh) * S)));
                    spine[b + k].position = pos;
                    spine[b + k].roll = r.Croll[zo + k];
                    if (pos.x < mn.x) mn.x = pos.x; if (pos.y < mn.y) mn.y = pos.y; if (pos.z < mn.z) mn.z = pos.z;
                    if (pos.x > mx.x) mx.x = pos.x; if (pos.y > mx.y) mx.y = pos.y; if (pos.z > mx.z) mx.z = pos.z;
                }
                _gpu.ComputeTangents(i);
                // fins, wings and the lines' raise reach this far beyond the spine
                float reach = (float)bl * worldScale * e.reach * 1.2f;
                mn.x -= reach; mn.y -= reach; mn.z -= reach; mx.x += reach; mx.y += reach; mx.z += reach;
                _runMin[run] = mn; _runMax[run] = mx;

                // the record (web prm / mood / mood2)
                double zf = r.Z[s];
                double lit = depthGloom ? Math.Max(e.glow, 1.0 - 0.8 * zf) : Math.Max(e.glow, 1.0);
                double seedV = r.Seed[s];
                double bk = blink && e.blink > 0.0 ? 0.35 + 0.9 * Cube(0.5 + 0.5 * Math.Sin(time * e.blink + seedV * 3.0)) : 1.0;
                double fade = r.Fade[s];
                double dim = lit * lit * (r.DarkRoll[s] < darkShare ? 0.09 : 1.0) * (1.0 - 0.85 * r.Cloak[s]) * bk * fade * (1.0 + 0.8 * r.Gulp[s]);
                _gpu.Creatures[i] = new ForgeCreatureGpu
                {
                    scale = (float)(bl / e.len) * worldScale, dim = (float)dim, alert = (float)r.Alert[s], fade = (float)fade,
                    species = (uint)sp, boneBase = 0, phase = (float)phase, seed = (float)seedV,
                    tuck = (float)r.Tuck[s], turn = (float)r.TurnS[s], puff = (float)r.Puff[s],
                    glide = (float)r.Glide[s], flap = (float)r.Flap[s], wings = 1f,
                };
            }
            DrawnCount = n;

            _gpu.BeginFrame();
            _gpu.CoreBrightness = coreBrightness;
            _gpu.Glow = glow;
            // the web's key light is fixed in the tank
            _gpu.LightDirection = transform.TransformDirection(new Vector3(0.3f, 0.86f, -0.42f));
            _gpu.Upload(n, 0);
            _gpu.BindGlobals((float)time);

            _lineMat.SetFloat(LineWidthPxId, lineWidthCss * ScreenScale());
            _lineMat.SetFloat(LineWidthWorldId, _lineWorld * lineWidthCss);

            int layer = gameObject.layer, calls = 0;
            for (int q = 0; q < runs; q++)
            {
                var e = _species[_runSpecies[q]];
                Vector3 mn = _runMin[q], mx = _runMax[q];
                var bounds = new Bounds((mn + mx) * 0.5f, mx - mn);
                if (cores && e.coreMesh != null && e.coreMat != null) { _gpu.Draw(e.coreMesh, e.coreMat, _runStart[q], _runCount[q], bounds, layer); calls++; }
                if (lines && e.lineMesh != null) { _gpu.Draw(e.lineMesh, _lineMat, _runStart[q], _runCount[q], bounds, layer); calls++; }
            }
            DrawCalls = calls;
        }

        static double Cube(double v) { return v * v * v; }
    }
}
