// Forge.Specimen: one species on screen, swimming in place — its line art and its solid core (the web's Specimen page,
// world/forges/fish-tool/Specimen.html, minus the tank around it).
//
// Each frame: step the swimmer, write its 20 spine points + creature record (with the web's mood values, which the shaders' per-vertex
// fin and wing motion reads) + look into CreatureGpuData, draw the core and the lines with Graphics.RenderMeshPrimitives
// (CreatureGpuData.Draw). Runs in Edit mode too ([ExecuteAlways]; the editor is asked for a
// player loop update every editor tick while this is enabled and "animate in edit mode" is on).
//
// Units: the creature is bodyLength world units long (default 1), centred on this transform, heading along its +Z, back toward +Y.
// The shaders build the spine frame against WORLD up, so keep this transform's up near world up.
//
// THREE WAYS TO SAY WHAT IS SHOWN
//   speciesKey            a species of the database (SetSpecies), with the database's look and shape for that key
//   Show(SpeciesData...)  a species that is only in memory (a composed design, a test): no database needed
//   previews              SetLookPreview / SetShapePreview lay an unsaved look or shape over either, without touching an asset;
//                         SetEdit gives the Shape tab's view of the solid (a picked part lit, the mesh's edges, the build's stages).
//                         The Specimen window (Forge/Specimen/Open Specimen Window) drives these. None of it is serialized.
//
// One SpecimenView at a time: the creature buffers are bound as shader globals (CreatureGpuData.BindGlobals), so two views enabled
// together would both be drawn from whichever bound last.
using System;
using Forge.Kit;
using Forge.Render;
using UnityEngine;

namespace Forge.Specimen
{
    /// <summary>
    /// An editor's view of the solid (the web's render.edit, Specimen's Shape tab). None of it changes what is built except `cores`.
    /// </summary>
    public sealed class SpecimenEdit
    {
        /// <summary>The picked part's index in SpeciesData.parts, lit amber. -1: none.</summary>
        public int pick = -1;
        /// <summary>How far the solid has risen: 0 the fill lying flat, 1 as built.</summary>
        public float rise = 1f;
        /// <summary>How strongly the mesh's edges are drawn over the solid, 0..1. 0: not drawn.</summary>
        public float wire = 0f;
        /// <summary>The solid without its look (the bare core), so its form reads.</summary>
        public bool plain = false;
        /// <summary>How strong the drawing is, 0..1.</summary>
        public float lines = 1f;
        /// <summary>The solids are shown (off for the Outline stage). Wins over SpecimenView.core while an edit is set.</summary>
        public bool cores = true;
        /// <summary>The drawing shown through the solid where the solid hides it, 0..1 (the line shader's hidden pass; forward path only).</summary>
        public float through = 0f;

        /// <summary>
        /// The view for one of the Shape tab's modes, as shape-panel.js edit() gives it. mode: "extrude", "mesh" or "stages".
        /// stage 1 Outline (no solids), 2 Fill (flat), 3 Inflate, 4 Creases, 5 Lines (the creature as it is). rise is used from stage 3.
        /// </summary>
        public static SpecimenEdit For(string mode, int stage, float rise, bool meshLines, int pick, bool through = false)
        {
            var e = new SpecimenEdit { pick = pick, through = through ? 1f : 0f };
            if (mode == "mesh" && meshLines) { e.wire = 0.5f; e.plain = true; e.lines = 0.5f; }
            if (mode == "stages")
            {
                int n = Mathf.Clamp(stage, 1, 5);
                e.cores = n != 1;
                e.rise = n == 2 ? 0f : (n == 1 ? 1f : Mathf.Clamp01(rise));
                e.wire = n == 2 ? 0.6f : n == 3 ? 0.45f : n == 4 ? 0.22f : 0f;
                e.plain = n < 5;
                e.lines = n == 1 || n == 5 ? 1f : n == 2 ? 0.4f : 0.25f;
            }
            return e;
        }

        /// <summary>The Inflate stage's rise, t seconds after the stage was pressed: 0 to 1 over 1.4 s, eased (the web's u * u * (3 - 2u)).</summary>
        public static float RiseAt(double t) { float u = Mathf.Clamp01((float)(t / 1.4)); return u * u * (3f - 2f * u); }
    }

    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Forge/Specimen View")]
    public sealed class SpecimenView : MonoBehaviour
    {
        [Header("What")]
        public ForgeDatabase database;
        [Tooltip("The species' key (koi, wisp, manta, ...). The inspector lists the database's species.")]
        public string speciesKey = "koi";
        [Tooltip("Wear this look instead of the species' own (the database's look with the same key).")]
        public LookDef lookOverride;
        [Tooltip("Off: no look. Lines in the species' own hue with the full iris film, and a bare dark core (the web's 'own' material).")]
        public bool wearLook = true;

        [Header("Draw")]
        [Tooltip("The solid core under the lines (the web's Core switch).")]
        public bool core = true;
        public bool lines = true;
        [Tooltip("Line width in CSS pixels, as the web counts them (it draws 1). Multiplied by Screen Scale to get device pixels.")]
        [Range(0.25f, 6f)] public float lineWidthCss = 1f;
        [Tooltip("Device pixels per CSS pixel (the web's devicePixelRatio: 2 on a Retina display). 0: automatic - the editor's pixels per point, or from the screen's DPI in a player. " +
                 "The Game view must render at device resolution for this to hold: untick 'Low Resolution Aspect Ratios' in its aspect menu (a Scale slider that cannot go below 2x means it is ticked).")]
        [Range(0f, 4f)] public float screenScale = 0f;
        [Tooltip("The halo round every line (the web's Glow: Off 0, Soft 0.4, Full 1.1). Needs ForgeDisplayFeature on the URP renderer.")]
        [Range(0f, 1.5f)] public float glow = 0f;
        [Tooltip("How bright the cores are (the web's render.cores).")]
        [Range(0f, 1.5f)] public float coreBrightness = 1f;
        [Tooltip("Wings and fins get a thin solid too (the web's default). Off: they stay lines.")]
        public bool wingsSolid = true;
        [Tooltip("Specimen's Light detail: coarser meshes for small parts (quicker to build).")]
        public bool lightDetail = false;

        [Header("Swim")]
        [Tooltip("Time scale of the swim (Specimen's Pace: 0.25 slow, 1, 2 fast). 0 freezes it.")]
        [Range(0f, 4f)] public float pace = 1f;
        [Tooltip("World units from nose to tail.")]
        [Min(0.001f)] public float bodyLength = 1f;
        [Tooltip("Share of the species' top cruise speed: sets how fast the body beats.")]
        [Range(0f, 1f)] public float cruise = 0.6f;
        [Tooltip("How much the heading wanders, which bends the body and banks it. 0: dead straight.")]
        [Range(0f, 1f)] public float wander = 0.35f;
        [Tooltip("Fins, wings and whiskers move as on the web: each vertex by its distance from the part's anchor, so a whisker whips and a wing ripples. Off: they hold their drawn pose.")]
        public bool flapFins = true;
        [Tooltip("Move each fin or wing as one rigid bone posed on the CPU (the first pass's approximation; the path walkers' legs will use) instead of per vertex. Rebuilds the meshes.")]
        public bool bonesInsteadOfRig = false;
        [Tooltip("The web's key light is fixed in the tank, so it swings round the creature as the creature turns. Off: fixed to the creature (as if it always headed up the tank).")]
        public bool lightTurnsWithHeading = true;
        [Tooltip("Keep swimming in Edit mode, without entering Play.")]
        public bool animateInEditMode = true;

        [Header("Orbit (the web's Orbit button)")]
        [Tooltip("Turn the creature slowly round, as the web's camera orbits it. Nothing in the scene moves: the turn is added when the creature is drawn.")]
        public bool orbit = false;
        [Tooltip("Degrees a second (the web: 0.35 radians, about 20 degrees).")]
        [Range(-90f, 90f)] public float orbitSpeed = 20f;

        [Header("Compare with a web reference still")]
        [Tooltip("Freeze the creature in the pose the web reference stills were taken in (reference/README.md): a straight body, time and swim phase fixed, light as for a creature heading up the tank. " +
                 "Then use Frame in camera, set the Game view to the still's size (2560 x 1600 for the stills at device pixel ratio 2) and compare.")]
        public bool compare = false;
        [Tooltip("The clock's value (seconds): drives the iris film, an ember's pulse and a blink. The stills use 10.")]
        public float compareTime = 10f;
        [Tooltip("The swim phase (radians): where the body wave and the fins' beat stand. The stills use 2 (and 5 for the '-phase5' ones).")]
        public float comparePhase = 2f;

        [Header("Materials (templates; the view draws with its own copies)")]
        [Tooltip("A Forge/CreatureLines material. Empty: one is made from the shader.")]
        public Material lineMaterial;
        [Tooltip("A Forge/CreatureCore material. Empty: one is made from the shader.")]
        public Material coreMaterial;

        [Header("Lit look (optional; off: the web replica)")]
        [Tooltip("Shade the core with the scene's own lights (Forge/CreatureCoreLit: shadows, light through fins, HDR glow for Bloom) instead of the web's fixed light. " +
                 "The lines are drawn as before. Wants a lit scene: Forge/Specimen/Lighting/Create Lit Specimen Scene.")]
        public bool lit = false;
        [Tooltip("With the lit look: the creature casts a shadow (see-through looks never do).")]
        public bool litShadows = true;
        [Tooltip("A Forge/CreatureCoreLit material: its sliders (flattening, transmission, rim, refraction...) are kept. Empty: one is made from the shader.")]
        public Material litCoreMaterial;

        // ---- runtime state, none of it serialized ------------------------------------------------------------------------
        [NonSerialized] CreatureGpuData _gpu;
        [NonSerialized] SpeciesGeometry _geo;
        [NonSerialized] Mesh _lineMesh, _coreMesh;
        [NonSerialized] Material _lineMat, _coreMat;
        [NonSerialized] SpeciesDef _species;          // the database's asset; null while a species given by Show() is on screen
        [NonSerialized] SpeciesData _data;            // what is on screen
        [NonSerialized] SpeciesData _direct;          // Show(): a species in memory
        [NonSerialized] LookData _directLook;
        [NonSerialized] string _directLabel;
        [NonSerialized] LookData _previewLook;        // SetLookPreview
        [NonSerialized] ShapeData _previewShape;      // SetShapePreview
        [NonSerialized] bool _hasPreviewShape, _draft, _bDraft;
        [NonSerialized] int _shapeVersion, _bShapeVersion = -1, _builds;
        [NonSerialized] SpeciesData _bData;
        [NonSerialized] SpecimenEdit _edit;
        [NonSerialized] Mesh _pickMesh, _wireMesh;
        [NonSerialized] Material _pickMat, _wireMat;
        [NonSerialized] int _bPick = -2;
        [NonSerialized] float _riseApplied = 1f, _wireRise = -1f, _raise;
        [NonSerialized] ForgeLookGpu _lookGpu;
        [NonSerialized] float _orbitYaw;
        [NonSerialized] SpecimenSwimmer _swimmer;
        [NonSerialized] string _builtKey;
        [NonSerialized] ForgeDatabase _bDatabase;
        [NonSerialized] bool _bCore, _bWings, _bLight, _bBones;
        [NonSerialized] bool _dirty = true, _warned, _failed;
        [NonSerialized] bool _litActive, _litCasts;
        [NonSerialized] double _lastTime = -1, _clock, _lastTick;
        [NonSerialized] string _status = "";
        [NonSerialized] readonly Vector3[] _local = new Vector3[SpecimenSwimmer.K];
        [NonSerialized] readonly Vector3[] _world = new Vector3[SpecimenSwimmer.K];
        [NonSerialized] readonly float[] _rolls = new float[SpecimenSwimmer.K];

        /// <summary>What was built and anything that went wrong, for the inspector.</summary>
        public string Status { get { return _status; } }
        public SpeciesGeometry Geometry { get { return _geo; } }
        /// <summary>The database's asset for the species on screen; null for a species given by Show().</summary>
        public SpeciesDef Species { get { return _species; } }
        /// <summary>The species on screen (the database's, or the one given to Show()); null before the first build.</summary>
        public SpeciesData Data { get { return _data; } }
        /// <summary>True while a species given by Show() is on screen instead of speciesKey.</summary>
        public bool ShowingDirect { get { return _direct != null; } }
        /// <summary>The key of what is on screen: the Show()n species' own key, else speciesKey.</summary>
        public string ShownKey { get { return _direct != null ? (_direct.key ?? "") : speciesKey; } }
        public LookData LookPreview { get { return _previewLook; } }
        public bool HasShapePreview { get { return _hasPreviewShape; } }
        public SpecimenEdit Edit { get { return _edit; } }
        /// <summary>How many times the geometry has been built (so a caller can tell a rebuild happened).</summary>
        public int BuildCount { get { return _builds; } }
        /// <summary>True when the next frame will rebuild the meshes (the slow part: 0.1 to 0.7 s, more for a species of many big parts).</summary>
        public bool RebuildPending { get { return _dirty && GeometryStale(); } }
        /// <summary>The turn Orbit has added so far, degrees.</summary>
        public float OrbitYaw { get { return _orbitYaw; } set { _orbitYaw = value; } }
        /// <summary>True while the core is drawn with the lit look (Forge/CreatureCoreLit) rather than the web replica's shader.</summary>
        public bool LitActive { get { return _litActive; } }

        /// <summary>
        /// How the creature reached the screen in the last frames: through ForgeDisplayFeature's display-referred buffer (the web's own
        /// blends: exact glass and glow), or by the shaders' forward fallback passes (opaque colour exact, see-through solids close, no glow).
        /// </summary>
        public bool DisplayFeatureRunning
        {
            get { int f = ForgeDisplayFeature.LastFrameUsed; return f > 0 && Time.frameCount - f <= 3; }
        }

        /// <summary>Device pixels per CSS pixel: the screenScale field, or (0) the editor's pixels per point / a player's DPI.</summary>
        public float ScreenScale()
        {
            if (screenScale > 0f) return screenScale;
#if UNITY_EDITOR
            return Mathf.Max(1f, UnityEditor.EditorGUIUtility.pixelsPerPoint);
#else
            float dpi = Screen.dpi;   // about 96-110 on a 1x display, 200-260 on a 2x one
            return dpi > 0f ? Mathf.Clamp(Mathf.Round(dpi / 110f), 1f, 3f) : 1f;
#endif
        }

        // The web's SPECIES order (packages/kit/ecology-species.js): a look with no veinSeed of its own is seeded by the species'
        // index + 1 (ecology-render.js setLook -> lookOf(look, i + 1)), which decides where its veins run.
        static readonly string[] WebOrder =
        {
            "koi", "worm", "manta", "hunter", "angler", "rogue", "serpent", "eel", "jelly", "puffer", "dragon", "siphon", "moth", "pincer", "leech",
            "swift", "wisp", "carapace-strider", "strike-lance", "glass-star", "comb-drifter", "plated-scavenger", "frond-serpent", "chain-colony",
            "angler-tailed-jelly-af60", "dragon-winged-stub-worm-7390", "dragon-winged-worm-ed95", "koi-winged-dragon-6cce", "puffer-plated-angler-25d9",
            "eye-wing", "black-monarch", "fin-puffer", "pearl-chasing-centiwyrm", "pearl-clawed-hundred-worm", "ophan-halo-monarch", "halo-eyed-seraph",
            "ringed-lance-monarch", "crowned-sickle-lancer", "abyssal-lance-swift", "ringed-lance-swift-mk2", "ringed-lance-swift", "drape-vampire",
            "koi-longfin-showa",
        };

        /// <summary>The species' index in the web's SPECIES array, or -1 for one the web list above does not have.</summary>
        public static int WebIndex(string key) { return Array.IndexOf(WebOrder, key); }

        /// <summary>Show a species of the database by its key (and leave a species given by Show()).</summary>
        public void SetSpecies(string key) { speciesKey = key; _direct = null; _directLook = null; _directLabel = null; _dirty = true; _warned = false; }
        public void Rebuild() { _builtKey = null; _geo = null; _dirty = true; _warned = false; }

        /// <summary>
        /// Draw a species that is only in memory (a composed design, a generated creature), swimming as a database species does.
        /// look: what it wears (null: none - its own hue and a bare core). label: its name in Status. No database is needed; with one
        /// assigned its shape defaults are used. The same SpeciesData object shown again is rebuilt (its contents may have changed).
        /// SetSpecies(key) goes back to the database. Not serialized: after a script reload the view shows speciesKey again.
        /// </summary>
        public void Show(SpeciesData data, LookData look = null, string label = null)
        {
            if (data == null) throw new ArgumentNullException("data");
            _direct = data; _directLook = look; _directLabel = label;
            _builtKey = null; _geo = null; _dirty = true; _warned = false; _failed = false;
        }

        /// <summary>
        /// Wear this look, unsaved, in place of the species' own (the Specimen window's live preview). A look whose material is "own"
        /// is no look. null clears it. Cheap: the meshes are not rebuilt.
        /// </summary>
        public void SetLookPreview(LookData look) { _previewLook = look; _dirty = true; _warned = false; }

        /// <summary>
        /// Build from this shape, unsaved, in place of the species' own. draft: build with Light detail (quicker; while a slider is dragged).
        /// Call again after changing the ShapeData's contents: every call asks for a rebuild.
        /// </summary>
        public void SetShapePreview(ShapeData shape, bool draft = false)
        {
            _previewShape = shape; _hasPreviewShape = true; _draft = draft; _shapeVersion++; _dirty = true; _warned = false;
        }

        /// <summary>Back to the species' own shape (its ShapeDef, or the defaults).</summary>
        public void ClearShapePreview()
        {
            if (!_hasPreviewShape && !_draft) return;
            _previewShape = null; _hasPreviewShape = false; _draft = false; _shapeVersion++; _dirty = true;
        }

        /// <summary>The Shape tab's view of the solid (a picked part, the mesh's edges, a stage of the build). null: the creature as it is.</summary>
        public void SetEdit(SpecimenEdit edit) { _edit = edit; _dirty = true; }

        /// <summary>Build now rather than on the next frame (so a caller can time it or read Geometry straight after). True when built.</summary>
        public bool BuildNow() { return EnsureBuilt(); }

        // ---- lifecycle -----------------------------------------------------------------------------------------------------

        void OnEnable()
        {
            _dirty = true; _builtKey = null; _lastTime = -1; _warned = false; _failed = false;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= EditorTick;
            UnityEditor.EditorApplication.update += EditorTick;
#endif
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= EditorTick;
#endif
            Release();
        }

        void OnDestroy() { Release(); }
        void OnValidate() { _dirty = true; _warned = false; }

        void Release()
        {
            if (_gpu != null) { _gpu.Dispose(); _gpu = null; }
            Kill(_lineMesh); _lineMesh = null;
            Kill(_coreMesh); _coreMesh = null;
            Kill(_lineMat); _lineMat = null;
            Kill(_coreMat); _coreMat = null;
            Kill(_pickMesh); _pickMesh = null; Kill(_wireMesh); _wireMesh = null;
            Kill(_pickMat); _pickMat = null; Kill(_wireMat); _wireMat = null;
            _bPick = -2; _wireRise = -1f; _riseApplied = 1f;
            _geo = null; _builtKey = null;
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

#if UNITY_EDITOR
        // Edit mode only runs Update when something changes; ask for one every editor tick so the swim keeps going.
        void EditorTick()
        {
            if (this == null) { UnityEditor.EditorApplication.update -= EditorTick; return; }
            if (Application.isPlaying || !isActiveAndEnabled || !animateInEditMode) return;
            double now = UnityEditor.EditorApplication.timeSinceStartup;
            if (now - _lastTick < 1.0 / 60.0) return;   // the editor ticks far more often than a frame is worth
            _lastTick = now;
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
            UnityEditor.SceneView.RepaintAll();
        }
#endif

        // ---- per frame -----------------------------------------------------------------------------------------------------

        void Update()
        {
            if (!EnsureBuilt()) return;

            // own clock: Time.deltaTime means little in Edit mode. dt is capped as the web caps it (0.05 s).
            double now = Time.realtimeSinceStartupAsDouble;
            double dt = _lastTime < 0 ? 0 : Math.Max(0, Math.Min(0.05, now - _lastTime));
            _lastTime = now;
            if (!Application.isPlaying && !animateInEditMode) dt = 0;
            // Orbit runs on real time, so it turns at the same speed at any pace (as on the web)
            if (orbit && dt > 0) _orbitYaw = Mathf.Repeat(_orbitYaw + orbitSpeed * (float)dt, 360f);
            dt *= pace;

            var sp = _data;
            var edit = _edit;
            ApplyEdit(edit);
            if (compare)
            {
                // the pose and the instant the web reference stills were taken at
                _swimmer.SetComparePose(sp, comparePhase);
                _clock = compareTime;
            }
            else
            {
                _clock += dt;
                _swimmer.Step(sp, dt, cruise, wander);
            }
            _swimmer.WriteLocal(sp, bodyLength, _local, _rolls);
            var tr = transform;
            // the orbit: the creature (and, below, its light) turned about the view's up, which on the page's black is the camera going round it
            bool turned = Mathf.Abs(_orbitYaw) > 1e-4f;
            Quaternion orbitQ = turned ? Quaternion.AngleAxis(_orbitYaw, tr.up) : Quaternion.identity;
            Vector3 centre = tr.position;
            for (int k = 0; k < SpecimenSwimmer.K; k++)
            {
                Vector3 w = tr.TransformPoint(_local[k]);
                _world[k] = turned ? centre + orbitQ * (w - centre) : w;
            }

            _gpu.BeginFrame();
            _gpu.SetSpine(0, _world, _rolls);
            // web prm: phase, seed, scale = bodyLen / LEN, dim. Specimen lights its creature evenly (render.lit = 1, dark = 0): dim 1, times the blink
            float dim = 1f;
            if (sp.beh != null && sp.beh.blink > 0f)
                dim *= 0.35f + 0.9f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin((float)_clock * sp.beh.blink + (float)_swimmer.seed * 3f), 3f);
            // the web's mood values (FISH_VS mood, mood2), which the per-vertex fin and wing motion reads; all still with flapFins off
            // (the rig's beat amplitudes and poses are zeroed too, see ApplyLook)
            var creature = new ForgeCreatureGpu
            {
                scale = bodyLength * tr.lossyScale.x / _geo.len, dim = dim, alert = 0f, fade = 1f,
                species = 0, boneBase = 0, phase = (float)_swimmer.phase, seed = (float)_swimmer.seed,
                tuck = flapFins ? _swimmer.tuck : 0f, turn = flapFins ? (float)_swimmer.turnS : 0f, puff = flapFins ? _swimmer.puff : 0f,
                glide = flapFins ? _swimmer.glide : 0f, flap = flapFins ? _swimmer.flap : 0f, wings = flapFins ? 1f : 0f,
            };
            _gpu.SetCreature(0, creature);
            // the same creature twice more, wearing the editor's two flat looks: 1 the picked part's amber, 2 the mesh's edges
            bool drawPick = edit != null && _pickMesh != null && _pickMat != null && lines;
            bool drawWire = edit != null && edit.wire > 0f && _wireMesh != null && _wireMat != null && CoresShown();
            int creatures = 1;
            if (drawPick || drawWire)
            {
                creatures = 3;
                creature.dim = 1f;
                creature.species = 1; _gpu.SetCreature(1, creature); _gpu.SetSpine(1, _world, _rolls);
                creature.species = 2; _gpu.SetCreature(2, creature); _gpu.SetSpine(2, _world, _rolls);
            }
            int nb = _geo.rigidAsBones ? _geo.bones.Length : 0;
            for (int b = 0; b < nb; b++) _gpu.SetBone(b, _swimmer.BoneMatrix(sp, _geo.bones[b], flapFins));
            _gpu.CoreBrightness = coreBrightness;
            _gpu.Glow = glow;
            // the web's light is fixed in its tank: seen from a creature drawn heading +Z it turns against the creature's heading
            Vector3 light = tr.TransformDirection(CreatureGpuData.WebLight(lightTurnsWithHeading && !compare ? _swimmer.HeadingAngle : Math.PI / 2));
            _gpu.LightDirection = turned ? orbitQ * light : light;
            _gpu.Upload(creatures, nb);
            _gpu.BindGlobals((float)_clock);

            if (_lineMat != null)
            {
                _lineMat.SetFloat("_LineWidthPx", lineWidthCss * ScreenScale());
                _lineMat.SetFloat("_LineAlpha", 0.9f * (edit != null ? Mathf.Clamp01(edit.lines) : 1f));   // web: alpha 0.9 * render.edit.lines
                // the drawing shown through the solid (the web's Through): the line shader's hidden pass, off unless an editor asks
                bool through = edit != null && edit.through > 0f && CoresShown();
                _lineMat.SetShaderPassEnabled("SRPDefaultUnlit", through);
                _lineMat.SetFloat("_HiddenDim", through ? Mathf.Clamp01(edit.through) * 0.6f : 0f);
            }
            if (_pickMat != null) _pickMat.SetFloat("_LineWidthPx", Mathf.Max(2f, lineWidthCss * 2.5f) * ScreenScale());
            float reach = bodyLength * tr.lossyScale.x * Mathf.Max(1f, _geo.span / _geo.len) * 1.5f + 1f;
            var bounds = new Bounds(tr.position, new Vector3(reach * 2f, reach * 2f, reach * 2f));
            if (CoresShown() && _coreMesh != null && _coreMat != null)
            {
                if (_litActive) ForgeLit.Draw(_coreMesh, _coreMat, 0, 1, bounds, gameObject.layer, litShadows && _litCasts);
                else _gpu.Draw(_coreMesh, _coreMat, 0, 1, bounds, gameObject.layer);
            }
            if (lines && _lineMesh != null && _lineMat != null) _gpu.Draw(_lineMesh, _lineMat, 0, 1, bounds, gameObject.layer);
            if (drawWire) _gpu.Draw(_wireMesh, _wireMat, 2, 1, bounds, gameObject.layer);
            if (drawPick) _gpu.Draw(_pickMesh, _pickMat, 1, 1, bounds, gameObject.layer);
        }

        /// <summary>The solids are drawn: the Core switch, unless an editor's view says otherwise (the Shape tab shows them; its Outline stage does not).</summary>
        public bool CoresShown() { return _edit != null ? _edit.cores : core; }

        // The editor's view, brought up to date each frame: the solid's rise, the picked part's ribbons, the mesh's edges. All cheap
        // next to a build (vertex arrays written again), so they follow a dragged slider or the Inflate stage's 1.4 s rise.
        void ApplyEdit(SpecimenEdit edit)
        {
            float rise = edit != null ? Mathf.Clamp01(edit.rise) : 1f;
            if (rise != _riseApplied && _coreMesh != null && _geo != null && _geo.core != null)
            {
                SpeciesMeshBuilder.CoreMesh(_geo, _coreMesh, rise);
                _riseApplied = rise;
                // the lines lie on the solid: raised by its deepest height, which has changed
                _lookGpu.lineRaise = _raise * rise;
                _gpu.SetLook(0, _lookGpu);
                SetEditorLooks();
            }
            int pick = edit != null ? edit.pick : -1;
            if (pick != _bPick)
            {
                _bPick = pick;
                var m = pick >= 0 && _geo != null ? SpeciesMeshBuilder.PartLineMesh(_geo, pick, _pickMesh) : null;
                if (m == null) { Kill(_pickMesh); }
                _pickMesh = m;
                if (_pickMesh != null) _pickMesh.hideFlags = HideFlags.HideAndDontSave;
            }
            bool wire = edit != null && edit.wire > 0f && _geo != null && _geo.core != null && _coreMesh != null;
            if (wire && (_wireMesh == null || _wireRise != rise))
            {
                _wireMesh = SpeciesMeshBuilder.WireMesh(_geo, _wireMesh, rise);
                if (_wireMesh != null) _wireMesh.hideFlags = HideFlags.HideAndDontSave;
                _wireRise = rise;
            }
        }

        // Looks 1 and 2: flat colours for the picked part's lines (amber, the web's #E8B04A) and the mesh's edges (the web's grey
        // (0.62, 0.6, 0.56) times render.edit.wire). No look, no iris film: the line shader then draws hi to lo, both the same here.
        void SetEditorLooks()
        {
            if (_gpu == null) return;
            float raise = _raise * _riseApplied;
            _gpu.SetLook(1, ForgeLookGpu.FromLook(new[] { "#E8B04A", "#E8B04A", "#E8B04A", "#E8B04A", "#E8B04A" }, ForgeLookMaterial.Plain, ForgeLookPattern.None,
                lineRaise: raise * 1.02f, iris: 0f, hasLook: false));
            float w = _edit != null ? Mathf.Clamp01(_edit.wire) : 0.5f;
            // the line shader multiplies by its alpha (0.9) and by 0.45 to 1.1 with the facing: aim a little over the web's flat value
            var grey = new Color(Mathf.Clamp01(0.62f * w * 1.25f), Mathf.Clamp01(0.6f * w * 1.25f), Mathf.Clamp01(0.56f * w * 1.25f));
            string g = "#" + ColorUtility.ToHtmlStringRGB(grey);
            // a hair over the solid's own surface (the wire's points carry their height; the lines' raise is the whole depth)
            _gpu.SetLook(2, ForgeLookGpu.FromLook(new[] { g, g, g, g, g }, ForgeLookMaterial.Plain, ForgeLookPattern.None,
                lineRaise: Mathf.Max(raise * 0.03f, _geo != null ? _geo.len * 0.0006f : 0f), iris: 0f, hasLook: false));
        }

        // ---- building ------------------------------------------------------------------------------------------------------

        // what the meshes are built from has changed (the core bake is the slow part)
        bool GeometryStale()
        {
            bool wantCore = _edit != null ? _edit.cores || core : core;
            return _geo == null || _gpu == null || _bData == null || _bDatabase != database || _builtKey != ShownKey ||
                   (_direct != null ? _bData != _direct : (_species == null || database == null || _species != database.Species(speciesKey) || _bData != _species.data)) ||
                   _bCore != wantCore || _bWings != wingsSolid || _bLight != lightDetail || _bBones != bonesInsteadOfRig ||
                   _bShapeVersion != _shapeVersion || _bDraft != _draft;
        }

        bool EnsureBuilt()
        {
            if (!_dirty) return _geo != null && _gpu != null && !_failed;
            _dirty = false; _failed = false;
            try
            {
                SpeciesData sp; SpeciesDef def = null;
                if (_direct != null) sp = _direct;
                else
                {
                    if (database == null) return Fail("No ForgeDatabase assigned (Assets/Forge/Generated/ForgeDatabase.asset; run Forge/Import Data if it does not exist).");
                    def = database.Species(speciesKey);
                    if (def == null || def.data == null) return Fail("No species '" + speciesKey + "' in the database.");
                    sp = def.data;
                }
                if (sp.parts == null || sp.parts.Count == 0) return Fail("Species '" + (_direct != null ? (_directLabel ?? sp.key) : speciesKey) + "' has no parts.");

                // the geometry is rebuilt only when what it is made from changes (the core bake is the slow part); the look is cheap, redone every time
                if (GeometryStale()) BuildGeometry(sp, def);
                if (!ApplyLook()) return false;
                _warned = false;
                return true;
            }
            catch (Exception e)
            {
                _status = "Build failed: " + e.Message;
                if (!_warned) { Debug.LogException(e, this); _warned = true; }
                Release(); _failed = true;
                return false;
            }
        }

        bool Fail(string why)
        {
            _status = why;
            if (!_warned) { Debug.LogWarning("SpecimenView: " + why, this); _warned = true; }
            Release(); _failed = true;
            return false;
        }

        void BuildGeometry(SpeciesData sp, SpeciesDef def)
        {
            bool sameSpecies = _data == sp && _swimmer != null;
            _species = def; _data = sp;

            // tenths of a second to a few seconds for a species of many large parts: the editor stalls while it runs
            ShapeData shape;
            if (_hasPreviewShape) shape = _previewShape;
            else
            {
                var shapeDef = database != null && _direct == null ? database.Shape(speciesKey) : null;
                shape = shapeDef != null ? shapeDef.data : null;
            }
            if (shape == null && database != null) shape = database.shapeDefaults;
            bool wantCore = _edit != null ? _edit.cores || core : core;
            var opts = new SpeciesCoreOptions { light = lightDetail || _draft, rigidAsBones = bonesInsteadOfRig };
            if (!wingsSolid) opts.wings = false;
            _geo = SpeciesMeshBuilder.Build(sp, shape, opts, wantCore);
            _builds++;
            _lineMesh = SpeciesMeshBuilder.LineMesh(_geo, _lineMesh);
            if (_lineMesh != null) _lineMesh.hideFlags = HideFlags.HideAndDontSave;
            float rise = _edit != null ? Mathf.Clamp01(_edit.rise) : 1f;
            var coreMesh = SpeciesMeshBuilder.CoreMesh(_geo, _coreMesh, rise);
            if (coreMesh == null) Kill(_coreMesh);
            _coreMesh = coreMesh;
            if (_coreMesh != null) _coreMesh.hideFlags = HideFlags.HideAndDontSave;
            _riseApplied = rise;
            // the editor's meshes are made from the geometry: stale now (ApplyEdit makes them again when they are wanted)
            _bPick = -2; _wireRise = -1f;
            Kill(_wireMesh); _wireMesh = null;

            // buffers: the creature (and its two copies for an editor's overlays), its bones, three looks (its own, the pick's, the wire's)
            if (_gpu != null) _gpu.Dispose();
            _gpu = new CreatureGpuData(3, Mathf.Max(1, _geo.bones.Length), 3, Mathf.Max(1, sp.parts.Count));

            if (!sameSpecies) { _swimmer = new SpecimenSwimmer(); _swimmer.Reset(sp); }
            _builtKey = ShownKey; _bDatabase = database; _bData = sp; _bCore = wantCore; _bWings = wingsSolid; _bLight = lightDetail; _bBones = bonesInsteadOfRig;
            _bShapeVersion = _shapeVersion; _bDraft = _draft;
        }

        bool ApplyLook()
        {
            var sp = _data;
            string key = ShownKey;
            // the rig the shaders move the fins from (the web's part table). With flapFins off: no beat and no keyed pose, the drawn pose
            {
                var rows = SpeciesMeshBuilder.RigParts(sp);
                if (!flapFins) for (int i = 0; i < rows.Length; i++) { rows[i].R.x = 0f; rows[i].pose = Vector4.zero; }
                var rig = SpeciesMeshBuilder.Rig(sp, _geo);
                // species 1 and 2 (the editor's overlays) are the same creature: the same rig rows
                _gpu.SetRig(0, rig, rows); _gpu.SetRig(1, rig, rows); _gpu.SetRig(2, rig, rows);
            }
            // Web: the lines are raised by the core's deepest height * 1.05 so they lie on it (only while cores are drawn), times the editor's rise
            _raise = CoresShown() && _coreMesh != null && _geo.core != null ? _geo.core.H * 1.05f : 0f;
            float raise = _raise * _riseApplied;
            // what it wears: an unsaved preview first, then (a species given by Show) the look given with it, else the override asset or the database's
            LookDef lookDef = null; LookData look = null;
            if (wearLook)
            {
                if (_previewLook != null) look = _previewLook;
                else if (_direct != null) look = _directLook;
                else
                {
                    lookDef = lookOverride != null ? lookOverride : (database != null ? database.Look(speciesKey) : null);
                    look = lookDef != null ? lookDef.data : null;
                }
            }
            bool ownMaterial = look != null && (look.material ?? "") == "own";   // the web's Own: no look at all
            if (ownMaterial) look = null;
            ForgeLookMaterial? matKind = null; bool transparent = false; string lookNote;
            if (look != null && look.colors != null && look.colors.Length >= 5)
            {
                ForgeLookMaterial m = ParseMaterial(look.material, out lookNote);
                ForgeLookPattern pat = ParsePattern(look.pattern);
                // web makeLook: seed = look.veinSeed ?? (species index + 1), the index being the wearer's place in the web's SPECIES array.
                // Absent fields hold the web's defaults (exporter)
                float seed = SpeciesDef.Has(look.present, "veinSeed") ? look.veinSeed : Mathf.Max(0, WebIndex(key)) + 1f;
                float opacity = look.opacity > 0f || SpeciesDef.Has(look.present, "opacity") ? look.opacity : 1f;
                float tint = ExtraNumber(look, "tint");   // glass tint: not in the schema, read from the web object (0 when absent)
                _lookGpu = ForgeLookGpu.FromLook(look.colors, m, pat, look.vein, look.veinSize > 0f ? look.veinSize : 1f, seed, look.fresnel,
                    opacity, look.emissive, tint, raise, 0.16f, true);
                _gpu.SetLook(0, _lookGpu);
                matKind = m; transparent = opacity < 1f;
                if (_previewLook != null) lookNote = (string.IsNullOrEmpty(lookNote) ? "" : lookNote + ". ") + "look: an unsaved preview";
            }
            else
            {
                // no look: the species' own hue for the lines (web colHi, and colLo = the hue's lo or hi * 0.556: carried in the shade slot,
                // which a bare core does not use), the full iris film, and the bare core
                var hiC = new Color(0.38f, 0.898f, 0.749f);   // DEFAULT_COL_HI
                if (sp.hue != null && sp.hue.hi != null && sp.hue.hi.Length >= 3) hiC = new Color(sp.hue.hi[0], sp.hue.hi[1], sp.hue.hi[2]);
                var loC = new Color(hiC.r * 0.556f, hiC.g * 0.556f, hiC.b * 0.556f);
                if (sp.hue != null && sp.hue.lo != null && sp.hue.lo.Length >= 3 && SpeciesDef.Has(sp.hue.present, "lo")) loC = new Color(sp.hue.lo[0], sp.hue.lo[1], sp.hue.lo[2]);
                string hi = "#" + ColorUtility.ToHtmlStringRGB(hiC), lo = "#" + ColorUtility.ToHtmlStringRGB(loC);
                _lookGpu = ForgeLookGpu.FromLook(new[] { hi, lo, hi, hi, hi }, ForgeLookMaterial.Plain, ForgeLookPattern.None,
                    lineRaise: raise, iris: 1f, hasLook: false);
                _gpu.SetLook(0, _lookGpu);
                lookNote = !wearLook ? "look off: bare core" : ownMaterial ? "material Own: its own hue, a bare core" : "no look for this species: bare core";
            }
            SetEditorLooks();
            // an editor's "plain": the solid without its look, so its form reads (the web's render.edit.plain)
            if (_edit != null && _edit.plain) { matKind = null; transparent = false; }

            // materials: private copies, so the look's keyword / blend state and the line width never dirty the assets
            Kill(_lineMat); Kill(_coreMat); Kill(_pickMat); Kill(_wireMat);
            _lineMat = Copy(lineMaterial, "Forge/CreatureLines");
            _pickMat = Copy(lineMaterial, "Forge/CreatureLines");
            _wireMat = Copy(lineMaterial, "Forge/CreatureLines");
            if (_pickMat != null) { _pickMat.SetShaderPassEnabled("SRPDefaultUnlit", false); _pickMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry + 30; }
            if (_wireMat != null) { _wireMat.SetShaderPassEnabled("SRPDefaultUnlit", false); _wireMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry + 20; _wireMat.SetFloat("_LineWidthPx", 1f); }
            _litActive = lit && ForgeLit.Available;
            _coreMat = _litActive ? Copy(litCoreMaterial, ForgeLit.CoreShaderName) : Copy(coreMaterial, "Forge/CreatureCore");
            if (_lineMat == null || _coreMat == null)
                return Fail("Shader Forge/CreatureLines or Forge/CreatureCore not found (or it failed to compile: select the shader assets in Assets/Forge/Render/Shaders and read their errors).");
            _lineMat.SetShaderPassEnabled("SRPDefaultUnlit", false);   // the hidden-line pass: off here (_HiddenDim is 0 anyway)
            if (_litActive) ForgeLit.ConfigureCoreMaterial(_coreMat, matKind, transparent);
            else CreatureGpuData.ConfigureCoreMaterial(_coreMat, matKind, transparent);
            _litCasts = !ForgeLit.IsBlended(matKind, transparent);
            if (lit && !_litActive) lookNote = (string.IsNullOrEmpty(lookNote) ? "" : lookNote + ". ") + "lit look asked for, but shader " + ForgeLit.CoreShaderName + " was not found: drawn as the replica";

            var c = _geo.core;
            _status = (_direct != null && !string.IsNullOrEmpty(_directLabel) ? _directLabel : (string.IsNullOrEmpty(sp.name) ? sp.key : sp.name)) + ": " + _geo.lines.segments + " line segments, " + _geo.bones.Length + " fins and wings (" +
                      (_geo.rigidAsBones ? "one bone each" : "moved per vertex") + ")" +
                      (c != null ? ", core " + c.pos.Count + " verts / " + (c.idx.Count / 3) + " tris (" + c.tally + ")" : ", no core") +
                      ", built in " + _geo.buildMs.ToString("0") + " ms" + (_bDraft ? " (draft: Light detail)" : "") + (_hasPreviewShape ? ", shape: an unsaved preview" : "") +
                      (string.IsNullOrEmpty(lookNote) ? "" : ". " + lookNote);
            return true;
        }

        // a field of the web look this schema does not name (LookDef.Extra, for a look that is not an asset)
        static float ExtraNumber(LookData look, string field)
        {
            if (look == null || string.IsNullOrEmpty(look.json)) return 0f;
            Forge.Core.JsonNode n; string err;
            return Forge.Core.ForgeJson.TryParse(look.json, out n, out err) ? (float)n[field].AsDouble : 0f;
        }

        static Material Copy(Material template, string shaderName)
        {
            Material m = null;
            if (template != null && template.shader != null && template.shader.name == shaderName) m = new Material(template);
            else { var sh = Shader.Find(shaderName); if (sh != null) m = new Material(sh); }
            if (m != null) m.hideFlags = HideFlags.HideAndDontSave;
            return m;
        }

        static ForgeLookMaterial ParseMaterial(string s, out string note)
        {
            note = "";
            switch ((s ?? "plain").ToLowerInvariant())
            {
                case "skin": return ForgeLookMaterial.Skin;
                case "glass": return ForgeLookMaterial.Glass;
                case "ember": return ForgeLookMaterial.Ember;
                case "shell": return ForgeLookMaterial.Shell;
                case "plain": return ForgeLookMaterial.Plain;
                default: note = "material '" + s + "' is not ported: drawn as plain"; return ForgeLookMaterial.Plain;   // golem, energy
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
    }
}
