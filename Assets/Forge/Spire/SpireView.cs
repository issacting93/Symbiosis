// Forge.Spire: a tower standing in a Unity scene. The web's Spire Forge (world/forges/spire-forge: a form and a seed make a genome) stood
// in the round as World Scene stands it (packages/city/creature-spire.js), as lines or with its kit parts made solid
// (packages/city/spire-solid.js).
//
//   form + seed   one of the nine forms (lighthouse, spire, hive, shrine, rotunda, pagoda, gothic, hall, gate) and the seed of its picks:
//                 the same pair gives the web's own tower. Or a genome saved by the web (genomeJson), which wins over both.
//   solid         off: the web's line drawing on its lathed body. On: every kit part with a closed outline is a solid (PartSolid) standing
//                 where its drawing would have, the drawing lying on it; the rest stays lines.
//   look          Paper, Route Zero, Route blue, Ash (style recipes: flat bands from ink to fog by distance, one warm lantern at the
//                 crown, windows lit warm) and Dark (the web's own tower picture: glowing lines on a near black body).
//
// The tower stands on this transform: its axis up the local Y axis, its foot on the local XZ plane, in metres (1 sheet px = 1/16 m, so
// a lighthouse is about 55 m tall; scale the transform to taste). ClimbSpec() hands its outline to Forge.Motion.Surface, so a walker
// can climb it.
//
// The camera. With driveCamera on, the main camera is put where it shows the whole tower: 40 degrees, a little above the tower's
// middle, turning slowly when orbit is on.
//
// Colour: see Render/README.md. The camera should be as the Specimen scene's (no post-processing, no anti-aliasing); Forge/Spire/
// Create Spire Scene sets it up. With ForgeDisplayFeature on the renderer the tower goes through its display buffer with the creatures;
// without it, through its forward passes.
//
// [ExecuteAlways]: it draws in Edit mode too (and keeps turning there while animateInEditMode is on).
using System;
using UnityEngine;
using Forge.Motion;

namespace Forge.Spire
{
    public enum SpireForm { Lighthouse, Spire, Hive, Shrine, Rotunda, Pagoda, Gothic, Hall, Gate }
    public enum SpireLookKind { Paper, RouteZero, RouteBlue, Ash, Dark }

    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Forge/Spire View")]
    public sealed class SpireView : MonoBehaviour
    {
        public const string DataPath = "Assets/Forge/Data/spire/spire-kit.json";

        [Header("Data")]
        [Tooltip("Assets/Forge/Data/spire/spire-kit.json (tools/unity-export/export-spire.mjs): the kit parts' drawings and the style recipes.")]
        public TextAsset kitJson;
        [Tooltip("Forge/SpireBody, Forge/SpireSolid, Forge/SpireLines. Left empty they are found by name (assign them so a build includes them).")]
        public Shader bodyShader, solidShader, linesShader;
        [Tooltip("Optional: a genome saved by the web (Spire Forge's JSON, or a Forge building's spec.spire). When set it is stood instead of form + seed.")]
        public TextAsset genomeJson;

        [Header("What stands")]
        public SpireForm form = SpireForm.Lighthouse;
        [Tooltip("The seed of the genome's picks. The same form and seed give the web's own tower.")]
        [Min(0)] public int seed = 1;
        [Tooltip("The kit parts as solids (PartSolid) instead of flat lines.")]
        public bool solid = false;
        [Tooltip("The smallest feature worth drawing, in sheet px as stood. 0 keeps every point of every drawing (a tower can be 500k segments; repeated ornament is still one mesh). The web uses 3 with solids.")]
        [Range(0f, 8f)] public float lineDetail = 0f;
        [Tooltip("With solids on: how finely a part is meshed. 0.6 light (the web's World Scene), 1 normal, 1.4 full.")]
        [Range(0.3f, 1.6f)] public float solidDetail = 0.6f;
        [Tooltip("With solids on: how far a solid stands off its drawing (1: as the rules say).")]
        [Range(0.2f, 2f)] public float solidDepth = 1f;
        [Tooltip("Draw an ornament that repeats round the axis as one mesh and a list of turns (off: everything in one mesh, the web's own buffers).")]
        public bool instanced = true;

        [Header("Look")]
        public SpireLookKind look = SpireLookKind.RouteZero;
        [Tooltip("Draw the line art (off: the bare body and solids, to judge the silhouette).")]
        public bool lines = true;
        [Tooltip("A line's width in pixels of the camera's target. The web draws one device pixel.")]
        [Range(0.5f, 6f)] public float lineWidthPx = 1.25f;
        [Range(0f, 1f)] public float lineAlpha = 0.92f;
        [Tooltip("Style recipes: multiplies the recipe's line strength (Route Zero's is 0.16, made for lines in the air; on a tower's own body they need more to carry the detail).")]
        [Range(0f, 8f)] public float lineStrength = 3.5f;
        [Tooltip("Style recipes: how much of a line's own stroke colour shows through.")]
        [Range(0f, 1f)] public float lineOwnColour = 0f;
        [Tooltip("Style recipes: the body paler (+) or darker (-) than its depth band. A little paler keeps the lines readable on the near side.")]
        [Range(-0.5f, 0.8f)] public float bodyTone = 0.3f;
        [Tooltip("Windows in any body wall over 5 m tall (the web draws them in the shader): slots with a round head, some lit.")]
        public bool windows = true;
        [Tooltip("The lantern at the crown: its reach as a share of the tower's height (0: none).")]
        [Range(0f, 1.5f)] public float lantern = 0.42f;
        [Tooltip("Draw a flat ground under the tower.")]
        public bool ground = true;
        [Tooltip("The ground disc's radius in metres (0: fourteen times the tower's reach).")]
        [Min(0f)] public float groundRadius = 0f;
        [Tooltip("Style recipes: where the depth bands begin and end, in world units from the camera (0: fitted to this tower). Set both the same on towers that share a scene, so distance reads across them.")]
        [Min(0f)] public float styleNear = 0f;
        [Min(0f)] public float styleFar = 0f;

        [Header("Stage")]
        [Tooltip("Puts the main camera where it shows the whole tower, every frame.")]
        public bool driveCamera = true;
        [Tooltip("The camera turns slowly round the tower.")]
        public bool orbit = true;
        [Tooltip("Added to the camera's turn, degrees. 0 looks at the tower's front (the centre bay).")]
        public float cameraYaw = 20f;
        [Tooltip("How far above level the camera looks from, degrees.")]
        [Range(-10f, 60f)] public float cameraPitch = 7f;
        public bool animateInEditMode = true;

        [Header("Status (read only)")]
        [TextArea(2, 5)] public string status = "";

        // ---- what is built ----
        static TextAsset s_kitAsset; static SpireKit s_kit;
        SpireKit _kit; SpireTowerGpu _gpu; SpireDef _def; SpireGenome _genome;
        bool _failed, _warned; string _builtNote = "";
        // what the standing tower was built from
        bool _built; SpireForm _bForm; int _bSeed; bool _bSolid, _bInstanced; float _bLineDetail, _bSolidDetail, _bSolidDepth; TextAsset _bGenome;
        const float _still = 0f; int _statusFrame;
        readonly Vector4[] _lights = new Vector4[8];
#if UNITY_EDITOR
        double _lastTick;
#endif

        public SpireDef Def { get { return _def; } }
        public SpireGenome Genome { get { return _genome; } }
        public SpireTowerGpu Gpu { get { return _gpu; } }
        public string FormName { get { return SpireGenerator.Forms[Mathf.Clamp((int)form, 0, SpireGenerator.Forms.Length - 1)]; } }
        public string LookName { get { return look == SpireLookKind.RouteZero ? "route-zero" : look == SpireLookKind.RouteBlue ? "route-blue" : look.ToString().ToLowerInvariant(); } }
        /// <summary>A short name for what is shown, for a file: "lighthouse-route-zero".</summary>
        public string StillName { get { return (genomeJson != null && _genome != null && !string.IsNullOrEmpty(_genome.tpl) ? _genome.tpl : FormName) + "-" + LookName; } }

        public void Rebuild() { _built = false; _failed = false; _warned = false; }

        public void StepForm(int dir) { int n = SpireGenerator.Forms.Length; form = (SpireForm)((((int)form + dir) % n + n) % n); Rebuild(); }
        public void StepSeed(int dir) { seed = Mathf.Max(1, seed + dir); Rebuild(); }
        public void StepLook(int dir) { int n = Enum.GetValues(typeof(SpireLookKind)).Length; look = (SpireLookKind)((((int)look + dir) % n + n) % n); }

        /// <summary>
        /// The tower's outline for Forge.Motion.Surface (Surface.Tower(view.ClimbSpec()), or in a Surface.World list): its axis in the
        /// world, and radius, height pairs up its outside in world units, base first. null before the tower is built. The transform is
        /// taken as upright and evenly scaled. A gate's posts and beams are not round and are not in it.
        /// </summary>
        public TowerSpec ClimbSpec()
        {
            if (_def == null || _def.climbProfile == null) return null;
            var p = transform.position; float k = Mathf.Abs(transform.lossyScale.y);
            var src = _def.climbProfile; var profile = new double[src.Length];
            for (int i = 0; i < src.Length; i += 2) { profile[i] = src[i] * k; profile[i + 1] = p.y + src[i + 1] * k; }
            return new TowerSpec { x = p.x, z = p.z, profile = profile };
        }

        // ---- lifecycle ----
        void OnEnable()
        {
            _built = false; _failed = false; _warned = false;
#if UNITY_EDITOR
            if (kitJson == null) kitJson = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath);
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
        void Release() { if (_gpu != null) { _gpu.Dispose(); _gpu = null; } _built = false; _def = null; }

#if UNITY_EDITOR
        // Edit mode only runs Update when something changes; ask for one every editor tick so the camera keeps turning.
        void EditorTick()
        {
            if (this == null) { UnityEditor.EditorApplication.update -= EditorTick; return; }
            if (Application.isPlaying || !isActiveAndEnabled || !animateInEditMode || !orbit || !driveCamera) return;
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

        void Warn(string m) { if (_warned) return; _warned = true; status = m; Debug.LogWarning("SpireView: " + m, this); }

        bool EnsureKit()
        {
            if (kitJson == null) { Warn("no spire-kit.json assigned (" + DataPath + "; run tools/unity-export/export-spire.mjs if it is missing)"); return false; }
            if (_kit != null && ReferenceEquals(s_kitAsset, kitJson) && ReferenceEquals(_kit, s_kit)) return true;
            // one kit for every tower in the scene: the file is read once (3.5 MB), and a part baked for one tower is baked for all
            if (s_kit == null || !ReferenceEquals(s_kitAsset, kitJson))
            {
                try { s_kit = SpireKit.Parse(kitJson.text); s_kitAsset = kitJson; }
                catch (Exception e) { s_kit = null; Warn("spire-kit.json could not be read: " + e.Message); return false; }
            }
            _kit = s_kit; _built = false;
            return true;
        }

        bool EnsureGpu()
        {
            if (_gpu != null && _gpu.Ready) return true;
            var bs = bodyShader != null ? bodyShader : Shader.Find("Forge/SpireBody");
            var ss = solidShader != null ? solidShader : Shader.Find("Forge/SpireSolid");
            var ls = linesShader != null ? linesShader : Shader.Find("Forge/SpireLines");
            if (bs == null || ss == null || ls == null) { Warn("shader Forge/SpireBody, Forge/SpireSolid or Forge/SpireLines was not found (check Assets/Forge/Spire/Shaders for compile errors)"); return false; }
            if (_gpu != null) _gpu.Dispose();
            _gpu = new SpireTowerGpu(bs, ss, ls); _built = false;
            return _gpu.Ready;
        }

        bool EnsureBuilt()
        {
            if (_failed) return false;
            if (!EnsureKit() || !EnsureGpu()) return false;
            if (_built && _def != null && _bForm == form && _bSeed == seed && _bSolid == solid && _bInstanced == instanced && _bLineDetail == lineDetail && _bSolidDetail == solidDetail && _bSolidDepth == solidDepth && ReferenceEquals(_bGenome, genomeJson)) return true;
            try
            {
                var t0 = System.Diagnostics.Stopwatch.StartNew();
                _genome = genomeJson != null ? SpireGenomeJson.Parse(genomeJson.text) : SpireGenerator.NewGenome(FormName, seed, _kit);
                // the web draws lighter lines beside solids (detail 3): the drawing is on the solids themselves
                var opts = new SpireBuildOptions { detail = solid ? Mathf.Max(lineDetail, 3f) : lineDetail, solid = solid, solidDetail = solidDetail, solidDepth = solidDepth };
                _def = SpireBuild.Build(_genome, _kit, opts);
                double stood = t0.Elapsed.TotalMilliseconds;
                _gpu.Set(_def, instanced);
                _built = true; _bForm = form; _bSeed = seed; _bSolid = solid; _bInstanced = instanced; _bLineDetail = lineDetail; _bSolidDetail = solidDetail; _bSolidDepth = solidDepth; _bGenome = genomeJson;
                var st = _gpu.stats;
                _builtNote = (genomeJson != null ? "saved genome (" + _genome.tpl + ")" : FormName + " seed " + seed) + ", " + (solid ? "solid" : "lines") + ": " + _def.top.ToString("F1") + " m tall, " + (_def.reach * 2).ToString("F1") + " m across; " +
                    _def.placements.Count + " ornaments in " + _def.groups + " groups (" + st.groupsInstanced + " drawn as one mesh and its turns), " + _def.layout.tiers.Count + " tiers; " +
                    (st.drawnTriangles / 1000) + "k triangles (" + (st.uniqueTriangles / 1000f).ToString("F1") + "k in memory) + " + (st.bodyTriangles / 1000f).ToString("F1") + "k body, " + (st.drawnSegments / 1000) + "k line segments (" + (st.uniqueSegments / 1000f).ToString("F1") + "k in memory); " +
                    "stood in " + stood.ToString("F0") + " ms, meshes in " + st.meshMs.ToString("F0") + " ms";
                return true;
            }
            catch (Exception e)
            {
                _failed = true; status = "could not build: " + e.Message; Debug.LogException(e, this); return false;
            }
        }

        /// <summary>Builds what has changed and issues this frame's draws now (the editor menus call it before rendering a still).</summary>
        public void Tick() { Update(); }

        // ---- per frame ----
        void Update()
        {
            if (!EnsureBuilt()) return;
            float time = (float)(Now() % 3600.0);
            var toWorld = transform.localToWorldMatrix;
            float scale = Mathf.Max(1e-6f, Mathf.Abs(transform.lossyScale.y));
            float top = (float)_def.top, reach = (float)_def.reach;

            // the camera: 40 degrees, standing back so the whole tower is in view, looking at a point a little under its middle
            var cam = Camera.main; float aspect = cam != null && cam.aspect > 0.01f ? cam.aspect : 16f / 9f;
            float visH = Mathf.Max(top * 1.22f, reach * 2.5f / aspect), dist = visH * 0.5f / Mathf.Tan(20f * Mathf.Deg2Rad);
            float yaw = (cameraYaw + (orbit ? time * 5f : 0f)) * Mathf.Deg2Rad, pitch = cameraPitch * Mathf.Deg2Rad;
            var centre = new Vector3(0f, top * 0.47f, 0f);
            var eye = centre + new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch)) * dist;
            Vector3 worldCentre = toWorld.MultiplyPoint3x4(centre);

            Color background;
            var style = look == SpireLookKind.Dark ? null : _kit.Style(LookName);
            if (look != SpireLookKind.Dark && style == null) Warn("spire-kit.json has no style '" + LookName + "'");
            if (driveCamera && cam != null)
            {
                Vector3 we = toWorld.MultiplyPoint3x4(eye);
                if ((worldCentre - we).sqrMagnitude > 1e-12f) { cam.transform.position = we; cam.transform.rotation = Quaternion.LookRotation(worldCentre - we, toWorld.MultiplyVector(new Vector3(0f, 1f, 0f))); }
                cam.fieldOfView = 40f; cam.nearClipPlane = Mathf.Max(0.05f, dist * 0.05f * scale); cam.farClipPlane = Mathf.Max(dist * 12f, reach * 40f) * scale;
            }
            Vector3 camWorld = cam != null ? cam.transform.position : toWorld.MultiplyPoint3x4(eye);
            float camDist = Mathf.Sqrt((camWorld - worldCentre).sqrMagnitude), R = Mathf.Max(top * 0.5f, reach) * scale;

            var f = new SpireFrame
            {
                toWorld = toWorld, cameraInTower = toWorld.inverse.MultiplyPoint3x4(camWorld), layer = gameObject.layer,
                worldBounds = new Bounds(toWorld.MultiplyPoint3x4(new Vector3(0f, top * 0.5f, 0f)), new Vector3(reach * 2.2f, top * 1.1f, reach * 2.2f) * scale),
                tone = bodyTone, lineStrength = lineStrength, lineAlpha = lineAlpha, lineWidthPx = lineWidthPx, lineOwnColour = lineOwnColour, lineLift = 0.02f * scale,
                windows = windows, seed = seed % 97, drawGround = ground, drawLines = lines,
                style = style, styleCam = camWorld,
                styleNear = styleNear > 0f ? styleNear : Mathf.Max(0.5f, camDist - R * 1.25f), styleFar = styleFar > 0f ? styleFar : camDist + R * 3.2f,
            };
            // the lantern: one warm light at the crown
            for (int i = 0; i < 8; i++) _lights[i] = Vector4.zero;
            if (lantern > 0f) { var lp = toWorld.MultiplyPoint3x4(new Vector3(0f, (float)_def.crownY, 0f)); _lights[0] = new Vector4(lp.x, lp.y, lp.z, lantern * top * scale); }
            f.lights = _lights;
            if (style != null) background = new Color(style.sky[1][0], style.sky[1][1], style.sky[1][2], 1f);
            else
            {   // Dark: the web's tower picture (mint lines on a near black occluder, in a dark tank)
                f.dark = new Color(0.035f, 0.05f, 0.055f, 1f); f.stone = new Color(0.2f, 0.26f, 0.25f, 1f); f.groundColour = new Color(0.045f, 0.06f, 0.065f, 1f);
                f.sky = new Color(0.012f, 0.018f, 0.022f, 1f); f.warm = new Color(0.94f, 0.7f, 0.35f, 1f);
                f.fog = new Vector2(camDist + R * 1.5f, camDist + R * 9f);
                background = f.sky;
            }
            if (driveCamera && cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = background; }

            _gpu.Draw(ref f, groundRadius > 0f ? groundRadius : Mathf.Max(60f, reach * 14f));
            // the readout is a string made anew: every frame in Edit mode (the still menu reads it), twice a second while playing
            if (Application.isPlaying && (_statusFrame++ % 30) != 0) return;
            status = _builtNote + ". " + LookName + ", " + _gpu.stats.calls + " calls.";
        }

        /// <summary>The background this view's look wants (a scene of several towers sets the camera's once).</summary>
        public Color Background()
        {
            var style = look == SpireLookKind.Dark || _kit == null ? null : _kit.Style(LookName);
            return style != null ? new Color(style.sky[1][0], style.sky[1][1], style.sky[1][2], 1f) : new Color(0.012f, 0.018f, 0.022f, 1f);
        }
    }
}
