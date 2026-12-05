// Forge.Flora: plants standing in a Unity scene — the web's Flora Grow page (world/forges/fish-tool/Flora Grow.html) and its
// plantings (packages/flora/flora-planting.js), drawn by FloraField (the port of FloraGPU).
//
// What it shows (scene):
//   LineUp          the page's "Ten plants" (grass, fern, horsetail, bamboo, palm, conifer, broadleaf, weeping tree, cactus, rosette),
//                   one of each in a row (the page shows them one at a time; the row is this view's own)
//   Preset          one of FloraGrow's 31 presets, alone
//   Planting        one of the four starting plantings (Fern mound, Meadow drift, Fern ring, Autumn floor): a footprint and four roles
//   AutumnWood      the page's Autumn wood: 46 forked trees over 160 saplings, shrubs and tufts, and fallen leaves (FloraForest "wood")
//   RedwoodForest   the page's Redwood forest: rings of redwoods, sword ferns, grass and horsetail (FloraForest "redwood")
// and how (look): Dark (the page's "Tank night": pale ink on near black), Paper and Route (style recipes: flat depth bands from ink to
// fog, lanterns), plus Route blue, Ash and Overcast.
//
// The field is the web's tank (520 x 400 tank units for the scenes, a body 75), standing on this transform: its middle on the origin,
// its floor on the XZ plane, unitsPerTankUnit world units to a tank unit (0.01: a body is 0.75 units, a wood tree about 6 high).
//
// The camera. With driveCamera on, the main camera is put where the page puts its own each frame: 40 degrees, looking at the middle
// of the plants, tilted as the page's "angled" view (86 degrees for a wood: nearly level; 62 for one plant), turning slowly.
//
// Colour: see Render/README.md. The camera should be as the Specimen scene's (no post-processing, no anti-aliasing); Forge/Flora/
// Create Flora Scene sets it up. With ForgeDisplayFeature on the renderer the plants go through its display buffer with the
// creatures; without it they draw through their forward passes.
//
// [ExecuteAlways]: it draws in Edit mode too (and keeps swaying there while animateInEditMode is on).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Forge.Flora
{
    public enum FloraSceneKind { LineUp, Preset, Planting, AutumnWood, RedwoodForest }
    public enum FloraLookKind { Dark, Paper, Route, RouteBlue, Ash, Overcast }

    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Forge/Flora Planting View")]
    public sealed class FloraPlantingView : MonoBehaviour
    {
        public const string DataPath = "Assets/Forge/Data/flora/flora.json";

        [Header("Data")]
        [Tooltip("Assets/Forge/Data/flora/flora.json (tools/unity-export/export-flora.mjs): the presets, shapes, plantings and looks.")]
        public TextAsset floraJson;
        [Tooltip("Forge/FloraLines, Forge/FloraTubes, Forge/FloraGround. Left empty they are found by name (assign them so a build includes them).")]
        public Shader linesShader, tubesShader, groundShader;

        [Header("What stands")]
        public FloraSceneKind scene = FloraSceneKind.LineUp;
        [Tooltip("Preset: which of FloraGrow's presets (grown-fern, grown-oak, wood-tree ...).")]
        public string presetKey = "grown-fern";
        [Tooltip("Planting: which of the starting plantings (0 Fern mound, 1 Meadow drift, 2 Fern ring, 3 Autumn floor).")]
        [Min(0)] public int planting = 0;
        [Tooltip("0: the scene's own seed (a preset: 1; a planting: its own; a wood: 7).")]
        [Min(0)] public int seed = 0;
        [Tooltip("Planting: a multiplier on every role's count.")]
        [Range(0.1f, 4f)] public float density = 1f;
        [Tooltip("LineUp: every plant at its true size against the others (off: each shown between 1.8 and 4.2 bodies tall, so the grass can be seen beside the redwood).")]
        public bool lineUpToScale = false;
        [Tooltip("Woods: how many trees (the page: 46).")]
        [Range(5, 400)] public int trees = 46;
        [Tooltip("Woods: how many plants beneath them (the page: 160; fallen leaves come on top).")]
        [Range(0, 3000)] public int under = 160;

        [Header("Look")]
        public FloraLookKind look = FloraLookKind.Dark;
        [Tooltip("Leaves as filled shapes as well as lines.")]
        public bool leavesFilled = true;
        [Tooltip("A line's width in pixels of the camera's target. The web draws one device pixel.")]
        [Range(0.5f, 6f)] public float lineWidthPx = 1f;
        [Tooltip("How much of a plant's own leaf colour shows through a Paper / Route look (the page: 0.7).")]
        [Range(0f, 1f)] public float leafColour = 0.7f;
        [Tooltip("Lanterns hung among the plants in a Paper / Route look (the page: 3).")]
        [Range(0, 8)] public int lanterns = 3;
        public bool ground = true;

        [Header("Wind")]
        [Tooltip("Multiplies every plant's sway (1: as the web).")]
        [Range(0f, 3f)] public float wind = 1f;
        [Tooltip("A slow front of wind crossing the field (0: none).")]
        [Range(0f, 1f)] public float gust = 0f;

        [Header("Detail")]
        [Tooltip("Off: every plant at full detail, nothing culled.")]
        public bool autoDetail = true;
        [Tooltip("More than 1 keeps detail further out.")]
        [Range(0.25f, 4f)] public float detailBias = 1f;
        [Tooltip("Tints each plant by the level it was drawn at: near as it is, middle blue, far red.")]
        public bool showLevels = false;

        [Header("Stage")]
        [Tooltip("World units per tank unit. 0.01: a body is 0.75 units.")]
        [Min(1e-5f)] public float unitsPerTankUnit = 0.01f;
        [Tooltip("Plants grow in from nothing after a rebuild (stem first, the middle before the edge), as on the page.")]
        public bool growIn = false;
        [Tooltip("Puts the main camera where the page puts its own, every frame.")]
        public bool driveCamera = true;
        [Tooltip("The camera turns slowly round the plants, as on the page.")]
        public bool orbit = true;
        [Tooltip("Added to the camera's turn, degrees.")]
        public float cameraYaw = 0f;
        public bool animateInEditMode = true;

        [Header("Status (read only)")]
        [TextArea(2, 4)] public string status = "";

        // ---- what is built ----
        FloraLibrary _lib; TextAsset _libAsset; FloraPlanting _plantings;
        FloraField _field; FloraStood _stood;
        string _built; bool _failed, _warned;
        float _W = 520f, _H = 400f, _tall = 1f, _wide = 1f, _tilt = 62f; bool _wood, _fog; string _sceneName = "";
        double _startTime; float _still = 0f;
#if UNITY_EDITOR
        double _lastTick;
#endif
        readonly Vector4[] _lightList = new Vector4[8]; int _lightN = -1, _lightSeed = -1; float _lightW = -1f; int _statusFrame;

        public FloraLibrary Library { get { EnsureLibrary(); return _lib; } }
        public FloraField Field { get { return _field; } }
        public FloraStood Stood { get { return _stood; } }
        /// <summary>A short name for what is shown, for a file: "preset-grown-fern-dark".</summary>
        public string StillName { get { return (_sceneName.Length > 0 ? _sceneName : scene.ToString()).ToLowerInvariant().Replace(' ', '-') + "-" + look.ToString().ToLowerInvariant(); } }

        public void Rebuild() { _built = null; _failed = false; _warned = false; }

        /// <summary>The next (dir 1) or previous (dir -1) preset, shown alone.</summary>
        public void StepPreset(int dir)
        {
            if (!EnsureLibrary()) return;
            int n = _lib.Presets.Count, i = _lib.PresetIndex(presetKey);
            i = scene != FloraSceneKind.Preset ? Mathf.Max(0, i) : ((i + dir) % n + n) % n;
            presetKey = _lib.Presets[i].Str("key", presetKey); scene = FloraSceneKind.Preset; Rebuild();
        }
        /// <summary>The next (or previous) starting planting.</summary>
        public void StepPlanting(int dir)
        {
            if (!EnsureLibrary()) return;
            int n = Mathf.Max(1, _lib.Plantings.Count);
            planting = scene != FloraSceneKind.Planting ? Mathf.Clamp(planting, 0, n - 1) : ((planting + dir) % n + n) % n;
            scene = FloraSceneKind.Planting; Rebuild();
        }
        public void StepLook(int dir)
        {
            int n = Enum.GetValues(typeof(FloraLookKind)).Length; look = (FloraLookKind)((((int)look + dir) % n + n) % n);
        }

        // ---- lifecycle ----
        void OnEnable()
        {
            _built = null; _failed = false; _warned = false;
#if UNITY_EDITOR
            if (floraJson == null) floraJson = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath);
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
        void OnValidate() { _warned = false; _failed = false; }
        void Release() { if (_field != null) { _field.Dispose(); _field = null; } _built = null; _stood = null; }

#if UNITY_EDITOR
        // Edit mode only runs Update when something changes; ask for one every editor tick so the sway keeps going.
        void EditorTick()
        {
            if (this == null) { UnityEditor.EditorApplication.update -= EditorTick; return; }
            if (Application.isPlaying || !isActiveAndEnabled || !animateInEditMode) return;
            double now = UnityEditor.EditorApplication.timeSinceStartup;
            if (now - _lastTick < 1.0 / 60.0) return;
            _lastTick = now;
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
            UnityEditor.SceneView.RepaintAll();
        }
#endif

        double Now()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) return animateInEditMode ? UnityEditor.EditorApplication.timeSinceStartup : _still;
#endif
            return Time.timeAsDouble;
        }

        void Warn(string m) { if (_warned) return; _warned = true; status = m; Debug.LogWarning("FloraPlantingView: " + m, this); }

        bool EnsureLibrary()
        {
            if (floraJson == null) { Warn("no flora.json assigned (" + DataPath + "; run tools/unity-export/export-flora.mjs if it is missing)"); return false; }
            if (_lib != null && ReferenceEquals(_libAsset, floraJson)) return true;   // TextAsset.text makes a new string every time it is read: read it once
            try { _lib = FloraLibrary.Parse(floraJson.text); _libAsset = floraJson; _plantings = new FloraPlanting(_lib); _built = null; return true; }
            catch (Exception e) { _lib = null; Warn("flora.json could not be read: " + e.Message); return false; }
        }

        bool EnsureField()
        {
            if (_field != null && _field.Ready) return true;
            var ls = linesShader != null ? linesShader : Shader.Find("Forge/FloraLines");
            var ts = tubesShader != null ? tubesShader : Shader.Find("Forge/FloraTubes");
            var gs = groundShader != null ? groundShader : Shader.Find("Forge/FloraGround");
            if (ls == null || ts == null || gs == null) { Warn("shader Forge/FloraLines, Forge/FloraTubes or Forge/FloraGround was not found (check Assets/Forge/Flora/Shaders for compile errors)"); return false; }
            if (_field != null) _field.Dispose();
            _field = new FloraField(ls, ts, gs); _built = null;
            return _field.Ready;
        }

        // the tank's own leaf colours by what a plant is (packages/flora/ecology-flora.js HUE): a plant standing alone wears its kind's
        static void Hue(string kind, out float r, out float g, out float b)
        {
            if (kind == "trapper") { r = 1f; g = 0.3f; b = 0.37f; } else if (kind == "chain") { r = 0.91f; g = 0.69f; b = 0.29f; } else { r = 0.36f; g = 0.89f; b = 0.6f; }
        }

        FloraStand Alone(PlantDef def, double x, double y, double U)
        {
            var s = new FloraStand { def = def, x = x, y = y, size = (def.flat ? def.Size : def.Height) * U / 1000, yaw = 0, phase = (x * 0.013 + y * 0.007) % 6.283, delay = 0, sway = 1, dz = 0 };
            Hue(def.kind, out s.r, out s.g, out s.b);
            return s;
        }

        bool EnsureBuilt()
        {
            if (_failed) return false;
            if (!EnsureLibrary() || !EnsureField()) return false;
            // built already, and nothing that decides what stands has changed (compared field by field: no string is made each frame)
            if (_built != null && _stood != null && _bScene == scene && _bPlanting == planting && _bSeed == seed && _bDensity == density && _bTrees == trees && _bUnder == under && _bToScale == lineUpToScale && ReferenceEquals(_bPreset, presetKey)) return true;
            if (_built != null && _stood != null && _bScene == scene && _bPlanting == planting && _bSeed == seed && _bDensity == density && _bTrees == trees && _bUnder == under && _bToScale == lineUpToScale && _bPreset == presetKey) { _bPreset = presetKey; return true; }
            try
            {
                double U = _lib.BodySize; var t0 = System.Diagnostics.Stopwatch.StartNew();
                var stood = new FloraStood(); _wood = false; _fog = false;
                switch (scene)
                {
                    case FloraSceneKind.Preset:
                    {
                        var def = _lib.Grow(presetKey, seed > 0 ? seed : 1);
                        if (def == null) { Warn("no preset '" + presetKey + "'"); _failed = true; return false; }
                        _W = 420f; _H = 330f; stood.list.Add(Alone(def, _W / 2, _H / 2, U)); stood.kinds = 1; stood.first = def;
                        _tall = (float)(def.flat ? 0.3 : def.Height); _wide = (float)(def.flat ? def.Size : def.Height * def.wide / 1000.0); _tilt = 62f;
                        _sceneName = "preset-" + presetKey;
                        break;
                    }
                    case FloraSceneKind.LineUp:
                    {
                        // one of each of the page's ten kinds, in a row. To scale a redwood (10 bodies) beside a tussock (0.9) leaves the grass a
                        // speck, so unless lineUpToScale is on each is shown between 1.8 and 4.2 bodies tall
                        var defs = new List<PlantDef>(); foreach (string k in _lib.Ten) { var d = _lib.Grow(k, seed > 0 ? seed : 1); if (d != null) defs.Add(d); }
                        if (defs.Count == 0) { Warn("the Ten plants list is empty"); _failed = true; return false; }
                        double row = 0, tall = 0; var widths = new double[defs.Count]; var heights = new double[defs.Count];
                        for (int i = 0; i < defs.Count; i++)
                        {
                            heights[i] = lineUpToScale ? defs[i].Height : Math.Max(1.8, Math.Min(4.2, defs[i].Height));
                            widths[i] = Math.Max(0.9, Math.Min(lineUpToScale ? 1e9 : 2.8, heights[i] * defs[i].wide / 1000.0)); row += widths[i] + (i > 0 ? 0.3 : 0); tall = Math.Max(tall, heights[i]);
                        }
                        _W = (float)((row + 2) * U); _H = 330f; double x = U;
                        for (int i = 0; i < defs.Count; i++)
                        {
                            x += widths[i] * U * 0.5; var s = Alone(defs[i], x, _H / 2, U); s.size = heights[i] * U / 1000; stood.list.Add(s); x += widths[i] * U * 0.5 + 0.3 * U;
                        }
                        stood.kinds = defs.Count; stood.first = defs[0];
                        _tall = (float)tall; _wide = (float)row; _tilt = 84f; _sceneName = "ten-plants";
                        break;
                    }
                    case FloraSceneKind.Planting:
                    {
                        if (_lib.Plantings.Count == 0) { Warn("flora.json has no plantings"); _failed = true; return false; }
                        var P = _lib.Plantings[Mathf.Clamp(planting, 0, _lib.Plantings.Count - 1)];
                        if (seed > 0) { P = P.Clone(); P.Set("seed", seed); }
                        _W = 520f; _H = 400f; stood = _plantings.Stand(P, _W, _H, U, density);
                        double tall = 1; foreach (var s in stood.list) tall = Math.Max(tall, s.size * s.def.tall / U);
                        _tall = (float)tall; _wide = (float)Math.Max(P["footprint"].Num("w", 5), P["footprint"].Num("d", 3)); _tilt = 68f; _wood = true; _fog = true;
                        _sceneName = "planting-" + P.Str("id", "planting");
                        break;
                    }
                    default:
                    {
                        bool wood = scene == FloraSceneKind.AutumnWood;
                        _W = 520f; _H = 400f;
                        stood = FloraForest.Compose(_lib, wood ? "wood" : "redwood", new FloraForestOptions { W = _W, H = _H, U = U, seed = seed > 0 ? seed : _lib.ForestSeed, trees = trees, under = under });
                        // the page frames a wood by these: 5.5 bodies tall (9.5 for the redwoods), 5 wide, nearly level
                        _tall = wood ? 5.5f : 9.5f; _wide = 5f; _tilt = 86f; _wood = true; _fog = true;
                        _sceneName = wood ? "autumn-wood" : "redwood-forest";
                        break;
                    }
                }
                double grown = t0.Elapsed.TotalMilliseconds; t0.Restart();
                _field.Set(stood.list); _stood = stood; _built = "built"; _startTime = Now();
                _bScene = scene; _bPreset = presetKey; _bPlanting = planting; _bSeed = seed; _bDensity = density; _bTrees = trees; _bUnder = under; _bToScale = lineUpToScale;
                _builtNote = stood.list.Count + " plants of " + _field.stats.kinds + " recipes; grown in " + grown.ToString("F0") + " ms, meshes in " + t0.Elapsed.TotalMilliseconds.ToString("F0") + " ms (" + (_field.stats.meshVertices / 1000) + "k vertices)";
                return true;
            }
            catch (Exception e)
            {
                _failed = true; status = "could not build: " + e.Message; Debug.LogException(e, this); return false;
            }
        }
        string _builtNote = "";
        FloraSceneKind _bScene; string _bPreset; int _bPlanting, _bSeed, _bTrees, _bUnder; float _bDensity; bool _bToScale;

        /// <summary>Builds what has changed and issues this frame's draws now (the editor menus call it before rendering a still).</summary>
        public void Tick() { Update(); }

        // ---- per frame ----
        void Update()
        {
            if (!EnsureBuilt()) return;
            float time = (float)(Now() % 3600.0), since = (float)Math.Max(0, Now() - _startTime);
            float U = (float)_lib.BodySize, unit = unitsPerTankUnit;
            var toWorld = FloraField.FieldToWorld(transform.localToWorldMatrix, _W, _H, unit);
            float scale = unit * Mathf.Max(1e-6f, Mathf.Abs(transform.lossyScale.x));

            // the page's camera (Flora Grow.html draw() + ecology-render.js buildCamera): 40 degrees, standing back so the plants fill the view
            var cam = Camera.main; float aspect = cam != null && cam.aspect > 0.01f ? cam.aspect : 16f / 9f;
            float span = Mathf.Max(_tall * 1.3f, _wide * 1.15f, 2.4f) * U, visH = Mathf.Max(span, span * 1.05f / aspect), dist = visH * 0.5f / Mathf.Tan(20f * Mathf.Deg2Rad);
            float yawDeg = cameraYaw + (orbit ? (_wood ? time * 2.5f : (scene == FloraSceneKind.LineUp ? 6f : 24f) * Mathf.Sin(time * 0.22f)) : 0f), yaw = yawDeg * Mathf.Deg2Rad, tilt = _tilt * Mathf.Deg2Rad;
            float cx = _W * 0.5f, cy = _H * 0.5f;
            var centre = new Vector3(cx, cy, -_tall * U * (_wood ? 0.45f : 0.5f));
            var eye = centre + new Vector3(Mathf.Sin(yaw) * Mathf.Sin(tilt), Mathf.Cos(yaw) * Mathf.Sin(tilt), -Mathf.Cos(tilt)) * dist;
            var up = new Vector3(-Mathf.Sin(yaw), -Mathf.Cos(yaw), -0.25f);

            var f = new FloraFrame
            {
                fieldToWorld = toWorld, time = time, grow = growIn ? since : 1e6f, view = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw)),
                fill = leavesFilled, alpha = 0.95f, tint = leafColour, widthPx = lineWidthPx, full = !autoDetail, showLevels = showLevels, bias = detailBias,
                wind = wind, gust = gust, gustDir = new Vector2(0.876f, 0.482f), layer = gameObject.layer,
                drawGround = ground, groundX = cx, groundY = cy, groundSpan = Mathf.Max(_W, _H) * 3f,
            };
            if (_fog) { f.fog = new Vector2(dist * 0.55f, dist * 2.3f) * scale; f.cullFar = dist * 2.3f * 1.02f; } else { f.fog = new Vector2(1e8f, 1e9f); f.cullFar = 0f; }

            Color background;
            bool forest = scene == FloraSceneKind.RedwoodForest;
            string styleId = look == FloraLookKind.Paper ? "paper" : look == FloraLookKind.Route ? "route-zero" : look == FloraLookKind.RouteBlue ? "route-blue" : look == FloraLookKind.Ash ? "ash" : null;
            var style = styleId != null ? _lib.Style(styleId) : null;
            if (style != null)
            {
                // a style recipe: the bands run from just in front of the camera to the far side of the field; lanterns hang among the plants
                float rad = Mathf.Sqrt(_W * _W + _H * _H) * 0.5f;
                f.style = style; f.styleCam = eye; f.styleNear = Mathf.Max(1f, dist - rad * 0.75f); f.styleFar = dist + rad * 1.1f; f.styleUp = new Vector3(0f, 0f, -1f); f.styleSun = new Vector3(-0.6f, 0.45f, -0.65f);
                f.horizon = _tilt > 60f ? 0.42f - (_tilt - 86f) * 0.012f : 1.2f; f.drawSky = true;
                int n = Mathf.Clamp(lanterns, 0, 8), lightSeed = seed > 0 ? seed : _lib.ForestSeed;
                if (n != _lightN || lightSeed != _lightSeed || _W != _lightW)
                {   // where the lanterns hang (the page: a stream of its own, seed x 31 + 7), worked out once
                    _lightN = n; _lightSeed = lightSeed; _lightW = _W; var rs = new FloraGrow.Rand((double)lightSeed * 31 + 7);
                    for (int i = 0; i < 8; i++)
                    {
                        if (i >= n) { _lightList[i] = Vector4.zero; continue; }
                        float lx = _W * (0.2f + 0.6f * (float)rs.N()), ly = _H * (0.2f + 0.6f * (float)rs.N()), lz = -U * (0.8f + (float)rs.N()), lr = U * (3f + 2f * (float)rs.N());
                        _lightList[i] = new Vector4(lx, ly, lz, lr);
                    }
                }
                f.lights = _lightList;
                f.ink = f.bark = f.ground = Color.black; f.sky = new Color(style.fog[0], style.fog[1], style.fog[2], 1f);
                background = new Color(style.sky[1][0], style.sky[1][1], style.sky[1][2], 1f);
            }
            else
            {
                var L = _lib.PlainLook(look == FloraLookKind.Overcast ? "overcast" : "night");
                if (L == null) { Warn("flora.json has no plain look"); return; }
                f.ink = C(L.ink); f.sky = C(L.sky); f.bark = C(forest ? L.barkForest : L.barkWood); f.ground = C(forest ? L.groundForest : L.groundWood); f.lift = L.lift;
                background = f.sky;
            }

            if (driveCamera && cam != null)
            {
                Vector3 we = toWorld.MultiplyPoint3x4(eye), wc = toWorld.MultiplyPoint3x4(centre), wu = toWorld.MultiplyVector(up);
                if ((wc - we).sqrMagnitude > 1e-12f) { cam.transform.position = we; cam.transform.rotation = Quaternion.LookRotation(wc - we, wu); }
                cam.fieldOfView = 40f; cam.nearClipPlane = Mathf.Max(0.01f, dist * 0.1f * scale); cam.farClipPlane = Mathf.Max(dist * 8f, _W * 6f) * scale;
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = background;
            }

            _field.Draw(autoDetail ? cam : null, ref f);
            // the readout is a string made anew: every frame in Edit mode (the still menu reads it), twice a second while playing
            if (Application.isPlaying && (_statusFrame++ % 30) != 0) return;
            var st = _field.stats;
            status = _sceneName + ", " + look + ": " + _builtNote + ". Drawn " + st.drawn + " of " + st.plants + " (near " + st.near + ", middle " + st.middle + ", far " + st.far + ", left out " + st.culled + "); " +
                     (st.segments / 1000) + "k line segments, " + (st.triangles / 1000) + "k triangles, " + st.calls + " calls.";
        }

        static Color C(float[] c) { return new Color(c[0], c[1], c[2], 1f); }
    }
}
