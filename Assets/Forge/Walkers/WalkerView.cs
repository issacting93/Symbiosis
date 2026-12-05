// Forge.Walkers: one walking creature on a floor - its body pieces solid, its legs solid and bending at the knee, its line art on top,
// in its species' look. The web's Specimen page showing a walker (world/forges/fish-tool/Specimen.html) with the body page's controls
// (world/forges/walker-bestiary/body.html): wander / click to go / keys, Shove, Drop it, Show bones, a tower for climbers.
//
// Each frame: the body (Forge.Motion.CreatureBody) is stepped at a fixed rate; its skeleton becomes bone matrices (one per body piece
// from skel.segs, one per limb bone from the same frames SkinLeg poses with) in a bone buffer; three meshes are drawn with
// Graphics.RenderMesh through Forge/WalkerCore and Forge/WalkerLines. Runs in Edit mode too ([ExecuteAlways]).
//
// Space. The motion keeps the web's axes (y up, right-handed). With Web Handedness on (default) the walker's x is negated on the way
// to Unity's world, which is the map the swimming creatures use (web tank (x, y, z) -> Unity (-x, -z, y)): nothing is mirrored, and the
// web's fixed key light falls on a walker as it does on the web. This transform then places the whole floor.
//
// Buffers are bound per draw (a MaterialPropertyBlock), not as shader globals, so walkers and a SpecimenView or a tank can share a scene.
using System;
using System.Collections.Generic;
using Forge.Kit;
using Forge.Kit.Bake;
using Forge.Motion;
using Forge.Render;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Walkers
{
    public enum WalkerSteering { Wander = 0, ClickToGo = 1, Keys = 2, Stand = 3 }
    public enum WalkerTerrain { Flat = 0, Hills = 1, Tower = 2 }

    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Forge/Walker View")]
    public sealed class WalkerView : MonoBehaviour
    {
        [Header("What")]
        public ForgeDatabase database;
        [Tooltip("Which walker (WalkerRoster): pincer, strider, centiwyrm, lancer, puffer, leech, quad, quad-plain, maw, maw-wraith. The inspector lists them.")]
        public string walkerKey = "pincer";
        [Tooltip("The web's polylines for the kit parts drawn with curves (Walkers/Resources/ForgeWalkerPolys.json). Empty: loaded from Resources.")]
        public TextAsset polys;
        [Tooltip("Wear its species' look (the database's look for its key). Off, or no such look: the web's plain solid in the walker's own colour.")]
        public bool wearLook = true;
        [Tooltip("Wear this look instead.")]
        public LookDef lookOverride;

        [Header("Draw")]
        [Tooltip("The body pieces, solid (kit parts through PartSolid, as the web's EcologyWalkers.solidDef).")]
        public bool solids = true;
        [Tooltip("The legs, solid, bending at the knee (SkinLeg). Off: legs are lines only.")]
        public bool legSolids = true;
        [Tooltip("The line art: each body piece's drawing and each leg's blade along its bones.")]
        public bool lines = true;
        [Tooltip("Line width in device pixels. The web draws GL lines: 1.")]
        [Range(0.5f, 6f)] public float lineWidthPx = 1f;
        [Tooltip("As on the web: the lines are drawn over the solids with no depth test. Off: lines are hidden by what is in front of them (and lifted toward the eye to clear their own solid).")]
        public bool linesOverSolids = true;
        [Tooltip("Merge runs of the pieces' line segments shorter than this (world units), as the Specimen page does (0.005). 0: every segment as drawn.")]
        [Range(0f, 0.05f)] public float thinLines = 0.005f;
        [Tooltip("Points across a body part when it is made solid (web: 40). Lower builds faster.")]
        [Range(12, 64)] public int solidRes = 40;
        [Tooltip("How bright the solids are.")]
        [Range(0f, 1.5f)] public float solidBrightness = 1f;
        [Tooltip("Skin the legs in the vertex shader from the bone buffer. Off: the web's own path, every leg vertex posed on the CPU each frame (SkinLeg.Pose); for comparing.")]
        public bool gpuSkinning = true;
        [Tooltip("Debugging: upload the bone matrices transposed. If the walker is a spray of triangles with this off and right with it on, the platform reads the buffer's matrices row by row.")]
        public bool transposeBones = false;
        [Tooltip("The body page's Show bones: the body's chunks, each piece's frame, the bones, planted feet, where it is going. Drawn as lines over everything (so a still shows them), and as gizmos in the Scene view.")]
        public bool showBones = false;
        [Tooltip("A grid on the floor (and the tower's rings).")]
        public bool floorGrid = true;

        [Header("Move")]
        public WalkerSteering steering = WalkerSteering.Wander;
        [Tooltip("The body page's Speed slider (CreatureBody S.speed).")]
        [Range(0.3f, 2f)] public float speed = 1f;
        [Tooltip("Which feet may lift together (CreatureBody S.gait).")]
        public StepGait gait = StepGait.Alt;
        [Tooltip("Above walking pace, break into a running gait on a clock: none, horse, cat, strider, or auto (by its number of leg pairs).")]
        public string run = "none";
        public MoveMode mode = MoveMode.Walk;
        public WalkerTerrain terrain = WalkerTerrain.Flat;
        [Tooltip("Simulation ticks a second (the body substeps at 120 a second inside each).")]
        [Range(30, 120)] public int ticksPerSecond = 60;
        [Tooltip("The Maw only: how firmly every piece is held at its standing height (WalkerDef.carry). On the web the game holds the Maw's head and neck up itself; this stands in for that.")]
        [Range(0f, 1f)] public float mawCarry = 1f;
        [Tooltip("Keep walking in Edit mode, without entering Play.")]
        public bool animateInEditMode = true;
        [Tooltip("Hold still (Edit mode and Play): the body moves only when Advance is called (Forge/Walkers/Advance), so a still can be taken at a known moment.")]
        public bool paused = false;
        [Tooltip("Seconds the body is stepped, standing where it is, when it is built: its first frame is then a settled stance, not the instant it was set down. 0: none.")]
        [Range(0f, 5f)] public float settleOnBuild = 2f;
        [Tooltip("Off: the web's axes used as they are, which shows the web's scene in a mirror.")]
        public bool webHandedness = true;

        [Header("Camera")]
        [Tooltip("A camera that rides along with the walker, keeping the angle and distance it was left at (the body page's camera). Empty: none.")]
        public Camera followCamera;

        [Header("Materials (templates; the view draws with its own copies)")]
        [Tooltip("A Forge/WalkerCore material. Empty: one is made from the shader.")]
        public Material coreMaterial;
        [Tooltip("A Forge/WalkerLines material. Empty: one is made from the shader.")]
        public Material lineMaterial;

        // ---- the web's body page ----
        // its hills
        sealed class Hills : IHeightField { public double Height(double x, double z) { return 0.16 * Math.Sin(x * 0.45) * Math.Cos(z * 0.38) + 0.07 * Math.Sin(x * 1.3 + z * 0.9); } }
        // its tower, for species that climb: a shaft with a ledge and a flat roof (radius, height, base first)
        const double TowerX = 0, TowerZ = 6;
        static readonly double[] TowerProfile = { 2.6, -0.5, 2.6, 3, 1.6, 3, 1.6, 9 };
        const double TowerTopR = 1.6, TowerTopY = 9;

        // ---- runtime state, none of it serialized ----
        [NonSerialized] WalkerRig _rig;
        [NonSerialized] CreatureBody _body;
        [NonSerialized] WalkerMeshes _meshes;
        [NonSerialized] WalkerSolids _solids;
        [NonSerialized] SkinLegBake[][] _bakes;
        [NonSerialized] Mesh _gridMesh;
        [NonSerialized] Material _coreMat, _lineMat, _gridMat, _boneMat;
        [NonSerialized] Mesh[] _boneMeshes;
        [NonSerialized] MaterialPropertyBlock[] _boneProps;
        [NonSerialized] List<float>[] _boneSegs;
        [NonSerialized] float[] _pieceBox;   // per body piece, in its own frame: min x, y, z, max x, y, z
        [NonSerialized] GraphicsBuffer _bones, _looks;
        [NonSerialized] BoneMat[] _boneData;
        [NonSerialized] LimbBone[] _frames;
        [NonSerialized] MaterialPropertyBlock _props, _gridProps;
        [NonSerialized] IHeightField _ground;
        [NonSerialized] WalkerKit _kit;
        [NonSerialized] ForgeDatabase _kitFor;
        [NonSerialized] TextAsset _kitPolys;
        [NonSerialized] string _builtKey;
        [NonSerialized] ForgeDatabase _bDatabase;
        [NonSerialized] WalkerTerrain _bTerrain;
        [NonSerialized] int _bRes;
        [NonSerialized] float _bThin, _bCarry;
        [NonSerialized] bool _dirty = true, _warned, _failed;
        [NonSerialized] double _lastTime = -1, _acc, _clock, _wanderT;
#if UNITY_EDITOR
        [NonSerialized] double _lastTick;
#endif
        [NonSerialized] string _status = "";
        [NonSerialized] System.Random _rand = new System.Random(1);
        [NonSerialized] V3 _lastHead; [NonSerialized] double _speedNow;
        [NonSerialized] Vector3 _camTarget; [NonSerialized] bool _camSet;
        [NonSerialized] Color _lineColor = Color.white, _ownColor = Color.white;
        [NonSerialized] readonly double[] _world = new double[12];
        [NonSerialized] readonly double[] _worldN = new double[9];
        [NonSerialized] Matrix4x4 _toWorld = Matrix4x4.identity, _toWalker = Matrix4x4.identity;

        static readonly int BonesId = Shader.PropertyToID("_ForgeBones"), LooksId = Shader.PropertyToID("_ForgeLooks"), TimeId = Shader.PropertyToID("_ForgeTime"),
            IrisId = Shader.PropertyToID("_ForgeIris"), IrisModeId = Shader.PropertyToID("_ForgeIrisMode"), LightDirId = Shader.PropertyToID("_ForgeLightDir"),
            CoreBrightId = Shader.PropertyToID("_ForgeCoreBright"), WalkerColorId = Shader.PropertyToID("_WalkerColor"), WalkerBrightId = Shader.PropertyToID("_WalkerBright"),
            WalkerFadeId = Shader.PropertyToID("_WalkerFade"), LineColorId = Shader.PropertyToID("_WalkerLineColor"), LineRaiseId = Shader.PropertyToID("_WalkerLineRaise"),
            LineWidthId = Shader.PropertyToID("_LineWidthPx"), ZTestId = Shader.PropertyToID("_ZTest");

        // ---- what the inspector reads ----
        public string Status { get { return _status; } }
        public WalkerRig Rig { get { return _rig; } }
        public CreatureBody Body { get { return _body; } }
        public WalkerMeshes Meshes { get { return _meshes; } }
        /// <summary>World units a second, measured at the head.</summary>
        public double SpeedNow { get { return _speedNow; } }
        /// <summary>The gait now: the stepping rule, or the running gait while it runs.</summary>
        public string GaitNow
        {
            get
            {
                if (_body == null) return "";
                if (_body.legs.Length == 0) return _body.mode == MoveMode.Walk ? "slither" : _body.mode.ToString().ToLowerInvariant();
                var set = _body.Run; int g = _body.RunGaitNow;
                if (set != null && g != 0) return set.name + ": " + (g == 1 ? set.slow.name : set.fast.name);
                return _body.S.gait.ToString().ToLowerInvariant() + " (stepping)";
            }
        }
        public bool DisplayFeatureRunning { get { int f = ForgeDisplayFeature.LastFrameUsed; return f > 0 && Time.frameCount - f <= 3; } }

        /// <summary>Raised at the end of each Update, after the frame's draws have been issued (not by DrawNow).</summary>
        public event Action<WalkerView> Drawn;

        public void SetWalker(string key) { walkerKey = key; _dirty = true; _warned = false; }
        public void Rebuild() { _builtKey = null; _kit = null; _dirty = true; _warned = false; }

        /// <summary>Build now rather than at the next Update (an editor menu that wants to frame a camera on it). False when it could not be built: see Status.</summary>
        public bool BuildNow()
        {
            _dirty = true; _warned = false;
            if (!EnsureBuilt()) return false;
            UpdateSpace();
            return true;
        }

        /// <summary>The body page's Shove: knocked sideways, a little upward, on the middle of the body (and the head, less).</summary>
        public void Shove()
        {
            if (_body == null) return;
            var C = _body.chunks; V3 f = C[0].f; double side = _rand.NextDouble() < 0.5 ? 1 : -1, k = 3.2;
            _body.Poke(C.Length / 2, new V3(f.z * side * k, 1.6, -f.x * side * k));
            if (C.Length > 1) _body.Poke(0, new V3(f.z * side * k * 0.6, 0.8, -f.x * side * k * 0.6));
        }

        /// <summary>The body page's Drop it: picked up, and let fall until its feet find the ground.</summary>
        public void Drop() { if (_body != null) _body.Lift(1.6); }

        /// <summary>Send it to a point given in Unity's world (click to go).</summary>
        public void GoTo(Vector3 worldPoint)
        {
            if (_body == null) return;
            Vector3 p = _toWalker.MultiplyPoint3x4(worldPoint);
            _body.target = new V3(p.x, p.y, p.z);
        }

        /// <summary>Where a ray from Unity's world meets the floor or the tower, in Unity's world; false when it misses.</summary>
        public bool Raycast(Ray ray, out Vector3 hit)
        {
            hit = Vector3.zero;
            if (_body == null) return false;
            Vector3 o = _toWalker.MultiplyPoint3x4(ray.origin), d = _toWalker.MultiplyVector(ray.direction).normalized;
            double t = 0; SurfaceSample s;
            for (int i = 0; i < 256 && t < 400; i++)
            {
                double x = o.x + d.x * t, y = o.y + d.y * t, z = o.z + d.z * t;
                _body.world.Sample(x, y, z, out s);
                if (s.d < 0.004) { hit = _toWorld.MultiplyPoint3x4(new Vector3((float)x, (float)y, (float)z)); return true; }
                t += Math.Max(0.004, s.d * 0.7);
            }
            return false;
        }

        /// <summary>The walker's head in Unity's world, and its size (for framing a camera): the body page's own measure.</summary>
        public bool Framing(out Vector3 head, out float size)
        {
            head = transform.position; size = 1.2f;
            if (_body == null) return false;
            var h = _body.skel.segs[0].o; var C = _body.chunks;
            head = _toWorld.MultiplyPoint3x4(new Vector3((float)h.x, (float)h.y, (float)h.z));
            size = (float)Math.Max(1.2, Math.Max(_body.len0 * 2.2, C[0].p.Dist(C[C.Length - 1].p) * 1.4)) * Mathf.Max(1e-4f, transform.lossyScale.y);
            return true;
        }

        /// <summary>
        /// A sphere round the whole walker as it stands now, in Unity's world: every body piece (its solid's own box, turned with the piece)
        /// and every limb joint. For standing a camera close. False before it is built.
        /// </summary>
        public bool Extent(out Vector3 centre, out float radius)
        {
            centre = transform.position; radius = 1f;
            Bounds b;
            if (!WorldBounds(out b)) return false;
            centre = b.center;
            radius = Mathf.Max(0.05f, 0.5f * Mathf.Sqrt(b.size.sqrMagnitude));
            return true;
        }

        /// <summary>The box round the whole walker as it stands now, along Unity's world axes (see Extent). False before it is built.</summary>
        public bool WorldBounds(out Bounds box)
        {
            box = new Bounds(transform.position, Vector3.one);
            var pts = new List<Vector3>();
            if (!OutlinePoints(pts)) return false;
            bool any = false; Vector3 lo = Vector3.zero, hi = Vector3.zero;
            for (int i = 0; i < pts.Count; i++) Grow(ref lo, ref hi, ref any, pts[i].x, pts[i].y, pts[i].z);
            if (!any) return false;
            box = new Bounds((lo + hi) * 0.5f, hi - lo);
            return true;
        }

        /// <summary>
        /// Points that enclose the walker as it stands now, in Unity's world, added to the list: the eight corners of every body piece's own
        /// box, turned with the piece, and every limb joint. What a camera is fitted to. False (nothing added) before it is built.
        /// </summary>
        public bool OutlinePoints(List<Vector3> into)
        {
            if (_body == null || into == null) return false;
            UpdateSpace();
            var sk = _body.skel; int before = into.Count;
            for (int i = 0; i < sk.segs.Length; i++)
            {
                var g = sk.segs[i]; bool has = _pieceBox != null && i * 6 + 5 < _pieceBox.Length;
                for (int c = 0; c < (has ? 8 : 1); c++)
                {
                    double x = has ? _pieceBox[i * 6 + ((c & 1) != 0 ? 3 : 0)] : 0, y = has ? _pieceBox[i * 6 + ((c & 2) != 0 ? 4 : 1)] : 0, z = has ? _pieceBox[i * 6 + ((c & 4) != 0 ? 5 : 2)] : 0;
                    AddWorld(into, g.o.x + g.x.x * x + g.y.x * y + g.z.x * z, g.o.y + g.x.y * x + g.y.y * y + g.z.y * z, g.o.z + g.x.z * x + g.y.z * y + g.z.z * z);
                }
            }
            for (int l = 0; l < sk.limbs.Length; l++)
            {
                var L = sk.limbs[l];
                for (int j = 0; j < L.jointCount; j++) { var J = sk.joints[L.jointStart + j]; AddWorld(into, J.x, J.y, J.z); }
            }
            return into.Count > before;
        }

        // a point of the walker's own space, taken to Unity's world
        void AddWorld(List<Vector3> into, double x, double y, double z)
        {
            Vector3 w = _toWorld.MultiplyPoint3x4(new Vector3((float)x, (float)y, (float)z));
            if (float.IsNaN(w.x + w.y + w.z) || float.IsInfinity(w.x + w.y + w.z)) return;
            into.Add(w);
        }

        static void Grow(ref Vector3 lo, ref Vector3 hi, ref bool any, double x, double y, double z)
        {
            float fx = (float)x, fy = (float)y, fz = (float)z;
            if (float.IsNaN(fx + fy + fz) || float.IsInfinity(fx + fy + fz)) return;
            if (!any) { lo = hi = new Vector3(fx, fy, fz); any = true; return; }
            lo = new Vector3(Mathf.Min(lo.x, fx), Mathf.Min(lo.y, fy), Mathf.Min(lo.z, fz));
            hi = new Vector3(Mathf.Max(hi.x, fx), Mathf.Max(hi.y, fy), Mathf.Max(hi.z, fz));
        }

        /// <summary>
        /// Step the body, standing where it is, for this long, in one call (no frames needed): it sinks onto its legs and its feet find their
        /// places. The same result every time. Builds the walker first if it has to. The view does this itself when it builds (settleOnBuild).
        /// </summary>
        public void Settle(double seconds = 2)
        {
            if (!EnsureBuilt()) return;
            SettleBody(seconds);
        }

        void SettleBody(double seconds)
        {
            if (_body == null || !(seconds > 0)) return;
            double h = 1.0 / Mathf.Clamp(ticksPerSecond, 30, 120);
            int n = (int)Math.Ceiling(seconds / h - 1e-9);
            _body.S.speed = speed; _body.S.gait = gait;
            for (int i = 0; i < n; i++) { _body.target = StandTarget(); _body.Step(h); }
            _lastHead = _body.skel.segs[0].o; _body.target = StandTarget(); _speedNow = 0; _acc = 0; _wanderT = 0; _lastTime = -1; _camSet = false;
        }

        /// <summary>
        /// Step the body by this much time in one call, steered as the view is set (wandering, by default), whatever the frame rate and even
        /// while paused: the same walk every time from the same start. The follow camera is carried along. False when it is not built.
        /// </summary>
        public bool Advance(double seconds)
        {
            if (!(seconds > 0) || !EnsureBuilt()) return false;
            UpdateSpace();
            _body.S.speed = speed; _body.S.gait = gait;
            if (_body.mode != mode) _body.SetMode(mode);
            ApplyRun();
            double h = 1.0 / Mathf.Clamp(ticksPerSecond, 30, 120);
            int n = Math.Max(1, (int)Math.Round(seconds / h));
            for (int i = 0; i < n; i++) Tick(h);
            _clock += n * h; _acc = 0; _lastTime = -1;
            if (followCamera != null && !_camSet) FollowCamera(0);   // (its first call only notes where the camera looks)
            FollowCamera(1e6);                                      // all the way: the camera keeps the walker where it had it
            return true;
        }

        /// <summary>Issue this frame's draws now, without stepping the body (an editor tool rendering a camera by hand). False when it is not built.</summary>
        public bool DrawNow()
        {
            if (!EnsureBuilt()) return false;
            UpdateSpace();
            Draw();
            return true;
        }

        // ---- lifecycle ----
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
            if (_meshes != null) { _meshes.Dispose(); _meshes = null; }
            WalkerMeshes.Kill(_gridMesh); _gridMesh = null;
            WalkerMeshes.Kill(_coreMat); _coreMat = null;
            WalkerMeshes.Kill(_lineMat); _lineMat = null;
            WalkerMeshes.Kill(_gridMat); _gridMat = null;
            WalkerMeshes.Kill(_boneMat); _boneMat = null;
            if (_boneMeshes != null) { foreach (var bm in _boneMeshes) WalkerMeshes.Kill(bm); _boneMeshes = null; }
            if (_bones != null) { _bones.Dispose(); _bones = null; }
            if (_looks != null) { _looks.Dispose(); _looks = null; }
            _rig = null; _body = null; _solids = null; _bakes = null; _builtKey = null;
        }

#if UNITY_EDITOR
        // Edit mode only runs Update when something changes; ask for one every editor tick so the walk keeps going.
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

        // ---- per frame ----
        void Update()
        {
            if (!EnsureBuilt()) return;
            UpdateSpace();

            double now = Time.realtimeSinceStartupAsDouble;
            double dt = _lastTime < 0 ? 0 : Math.Max(0, Math.Min(0.05, now - _lastTime));   // capped as the web caps it
            _lastTime = now;
            if (paused || (!Application.isPlaying && !animateInEditMode)) dt = 0;
            _clock += dt;

            // the body's settings, live
            _body.S.speed = speed; _body.S.gait = gait;
            if (_body.mode != mode) _body.SetMode(mode);
            ApplyRun();

            // fixed ticks: the same walk whatever the frame rate
            double h = 1.0 / Mathf.Clamp(ticksPerSecond, 30, 120);
            _acc += dt;
            int ticks = 0;
            while (_acc >= h && ticks < 4)
            {
                _acc -= h; ticks++;
                Tick(h);
            }
            if (ticks == 4) _acc = 0;   // a long hitch: drop the backlog

            FollowCamera(dt);
            Draw();

            // an editor tool that renders a camera by hand does it here, where exactly this frame's draws are queued
            var drawn = Drawn;
            if (drawn != null)
            {
                try { drawn(this); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
        }

        // one fixed tick: steer, step the body, measure its speed
        void Tick(double h)
        {
            Steer(h);
            _body.Step(h);
            V3 hd = _body.skel.segs[0].o;
            _speedNow += (hd.Dist(_lastHead) / h - _speedNow) * Math.Min(1, h * 6);
            _lastHead = hd;
        }

        // this transform (and the mirror that undoes the web's handedness), as doubles for the bones
        void UpdateSpace()
        {
            _toWorld = transform.localToWorldMatrix;
            if (webHandedness) _toWorld = _toWorld * Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));
            _toWalker = _toWorld.inverse;
            var m = _toWorld;
            _world[0] = m.m00; _world[1] = m.m01; _world[2] = m.m02; _world[3] = m.m03;
            _world[4] = m.m10; _world[5] = m.m11; _world[6] = m.m12; _world[7] = m.m13;
            _world[8] = m.m20; _world[9] = m.m21; _world[10] = m.m22; _world[11] = m.m23;
            var n = _toWalker;   // the inverse transpose's rows are the inverse's columns
            _worldN[0] = n.m00; _worldN[1] = n.m10; _worldN[2] = n.m20;
            _worldN[3] = n.m01; _worldN[4] = n.m11; _worldN[5] = n.m21;
            _worldN[6] = n.m02; _worldN[7] = n.m12; _worldN[8] = n.m22;
        }

        void ApplyRun()
        {
            string r = (run ?? "none").Trim().ToLowerInvariant();
            RunSet want = null;
            if (_body.legs.Length > 0 && r != "none" && r != "")
                want = r == "auto" ? Gaits.Auto(Mathf.Max(1, _body.legs.Length / 2)) : Gaits.ByName(r);
            if (want != _body.Run) { if (want != null) _body.SetRun(want); else _body.ClearRun(); }
        }

        // ---- where it goes ----
        void Steer(double h)
        {
            V3 head = _body.skel.segs[0].o;
            switch (steering)
            {
                case WalkerSteering.Stand:
                    _body.target = StandTarget(); break;
                case WalkerSteering.Keys:
                    {
                        Vector2 k = ReadKeys();
                        if (k.sqrMagnitude < 1e-4f) { _body.target = StandTarget(); break; }
                        // across the floor, as the camera sees it: up the screen is away from the camera
                        Vector3 fw = Vector3.forward, rt = Vector3.right; var cam = Camera.main;
                        if (cam != null) { fw = cam.transform.forward; rt = cam.transform.right; }
                        Vector3 dw = _toWalker.MultiplyVector(fw * k.y + rt * k.x); dw.y = 0f;
                        if (dw.sqrMagnitude < 1e-8f) break;
                        dw.Normalize();
                        double reach = Math.Max(0.5, _rig.def.stride * 6);
                        double tx = head.x + dw.x * reach, tz = head.z + dw.z * reach;
                        _body.target = new V3(tx, _ground.Height(tx, tz), tz);
                        break;
                    }
                case WalkerSteering.ClickToGo:
                    {
                        Vector2 p;
                        if (Application.isPlaying && ReadClick(out p) && Camera.main != null)
                        {
                            Vector3 hit;
                            if (Raycast(Camera.main.ScreenPointToRay(new Vector3(p.x, p.y, 0f)), out hit)) GoTo(hit);
                        }
                        break;
                    }
                default:
                    {
                        // the body page's wander: a new place every few seconds, or once it has arrived
                        _wanderT -= h;
                        bool tower = terrain == WalkerTerrain.Tower && _body.climb;
                        V3 t = _body.target;
                        double away = tower ? M.Hypot(t.x - head.x, t.y - head.y, t.z - head.z) : M.Hypot(t.x - head.x, t.z - head.z);
                        if (_wanderT <= 0 || away < _rig.def.stride * (tower ? 1.6 : 1.2)) _wanderT = PickWander(tower) ? 45 : 6 + _rand.NextDouble() * 5;
                        break;
                    }
            }
        }

        // Where to send a body that should stand where it is: a little way straight ahead on the surface it walks, inside the distance at
        // which the body stops. (Its own head is no good: the body steers by the direction to its target, and with the target on top of
        // the head that direction is noise. It spins, lets go of the ground and never settles.)
        V3 StandTarget()
        {
            V3 p = _body.chunks[0].p, hd = _body.hdir; double r = _rig.def.stride * 0.5; V3 o;
            _body.surf.Project(p.x + hd.x * r, p.y + hd.y * r, p.z + hd.z * r, out o);
            return o.IsFinite() ? o : _body.skel.segs[0].o;
        }

        // somewhere to go: on the tower (true) or on the ground (false). With the tower up, a climber goes up it most of the time
        bool PickWander(bool tower)
        {
            V3 h = _body.skel.segs[0].o;
            if (tower && _rand.NextDouble() < 0.7)
            {
                double a = Math.Atan2(h.z - TowerZ, h.x - TowerX) + (_rand.NextDouble() - 0.5) * 1.6; bool roof = _rand.NextDouble() < 0.25;
                double y = roof ? TowerTopY : 0.8 + _rand.NextDouble() * (TowerTopY - 1.6), r = roof ? _rand.NextDouble() * TowerTopR * 0.7 : TowerRadiusAt(y);
                _body.target = new V3(TowerX + Math.Cos(a) * r, y, TowerZ + Math.Sin(a) * r);
                return true;
            }
            double tx = h.x, tz = h.z;
            for (int tries = 0; tries < 12; tries++)
            {
                double a = _rand.NextDouble() * Math.PI * 2, d = 2 + _rand.NextDouble() * 3.5;
                tx = Math.Max(-9, Math.Min(9, h.x + Math.Cos(a) * d)); tz = Math.Max(-9, Math.Min(9, h.z + Math.Sin(a) * d));
                if (terrain != WalkerTerrain.Tower || M.Hypot(tx - TowerX, tz - TowerZ) > TowerProfile[0] + 1) break;
            }
            _body.target = new V3(tx, _ground.Height(tx, tz), tz);
            return false;
        }

        static double TowerRadiusAt(double y)
        {
            var P = TowerProfile;
            for (int i = 0; i + 3 < P.Length; i += 2) if (P[i + 3] > P[i + 1] && y >= P[i + 1] && y <= P[i + 3]) return P[i] + ((y - P[i + 1]) / (P[i + 3] - P[i + 1])) * (P[i + 2] - P[i]);
            return P[0];
        }

        // WASD / arrows, polled. The Input System when the package is there, else the old Input class.
        static Vector2 ReadKeys()
        {
            float x = 0f, y = 0f;
#if FORGE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) y -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) y += 1f;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) y -= 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) y += 1f;
#endif
            return new Vector2(x, y);
        }

        // a left click this frame, and where (screen pixels)
        [NonSerialized] bool _wasDown;
        bool ReadClick(out Vector2 pos)
        {
            pos = Vector2.zero; bool down = false;
#if FORGE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var ms = UnityEngine.InputSystem.Mouse.current;
            if (ms != null) { down = ms.leftButton.isPressed; pos = ms.position.ReadValue(); }
#elif ENABLE_LEGACY_INPUT_MANAGER
            down = Input.GetMouseButton(0); pos = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
#endif
            bool click = down && !_wasDown;   // ticks may run more than once a frame: the edge is taken once
            _wasDown = down;
            return click;
        }

        // the camera rides along with the creature, keeping the angle and distance it was left at
        void FollowCamera(double dt)
        {
            if (followCamera == null || _body == null) return;
            var h = _body.skel.segs[0].o;
            float lift = terrain == WalkerTerrain.Tower ? 0.95f : 0.6f;
            Vector3 want = _toWorld.MultiplyPoint3x4(new Vector3((float)h.x, (float)h.y * lift, (float)h.z));
            if (!_camSet) { _camTarget = want; _camSet = true; return; }
            Vector3 step = (want - _camTarget) * Mathf.Min(1f, (float)dt * 2f);
            _camTarget += step;
            followCamera.transform.position += step;
        }

        /// <summary>Tell the view where its follow camera now looks (after the camera was moved by hand or framed).</summary>
        public void ResetFollow() { _camSet = false; }

        // ---- drawing ----
        void Draw()
        {
            var sk = _body.skel; var ms = _meshes;
            // bones: pieces, limbs, the world
            for (int i = 0; i < ms.pieceCount; i++) WalkerSkin.Piece(ref sk.segs[i], _world, _worldN, ref _boneData[i * 2], ref _boneData[i * 2 + 1]);
            for (int l = 0; l < sk.limbs.Length; l++)
            {
                var A = ms.limbArt[l]; if (A == null) continue;
                var L = sk.limbs[l]; int nb = L.jointCount - 1, b0 = ms.limbBone0[l];
                LimbBone.Frames(sk.joints, L.jointStart, nb, L.plane, L.side, A, _frames, 0);
                for (int b = 0; b < nb; b++) WalkerSkin.Limb(ref _frames[b], ms.limbStarts[l][b], _world, _worldN, ref _boneData[(b0 + b) * 2], ref _boneData[(b0 + b) * 2 + 1]);
            }
            WalkerSkin.World(_world, _worldN, ref _boneData[ms.worldBone * 2], ref _boneData[ms.worldBone * 2 + 1]);
            if (transposeBones) for (int i = 0; i < _boneData.Length; i++) _boneData[i] = _boneData[i].Transposed();
            _bones.SetData(_boneData);

            // the web's key light is fixed in its tank: toward (-0.3, -0.42, -0.86) there, which is (-0.3, 0.86, -0.42) in the walkers' space
            Vector3 light = _toWorld.MultiplyVector(new Vector3(-0.3f, 0.86f, -0.42f)).normalized;
            Fill(_props, light, _lineColor);
            Fill(_gridProps, light, new Color(0.165f, 0.188f, 0.18f));   // the body page's grid: #2a302e
            _gridProps.SetFloat(LineRaiseId, 0f);                        // the floor stays on the floor

            // bounds: round the body, with room for its legs and wings
            V3 a = sk.chunks[0].p, b2 = sk.chunks[sk.chunks.Length - 1].p;
            Vector3 mid = _toWorld.MultiplyPoint3x4(new Vector3((float)((a.x + b2.x) * 0.5), (float)((a.y + b2.y) * 0.5), (float)((a.z + b2.z) * 0.5)));
            float reach = (float)(_body.len0 * 2 + _rig.def.Lm * 3 + 2) * Mathf.Max(1e-4f, Mathf.Max(transform.lossyScale.x, Mathf.Max(transform.lossyScale.y, transform.lossyScale.z)));
            var bounds = new Bounds(mid, new Vector3(reach * 2f, reach * 2f, reach * 2f));

            _lineMat.SetFloat(LineWidthId, lineWidthPx);
            if (solids && ms.pieces != null) Render(ms.pieces, _coreMat, _props, bounds);
            if (legSolids)
            {
                if (gpuSkinning) { if (ms.legs != null) Render(ms.legs, _coreMat, _props, bounds); }
                else if (ms.legsCpu != null) { ms.PoseLegsOnCpu(sk); Render(ms.legsCpu, _coreMat, _props, bounds); }
            }
            if (lines && ms.lines != null) Render(ms.lines, _lineMat, _props, bounds);
            if (floorGrid && _gridMesh != null)
            {
                // The floor is drawn UNDER the walker, as the web draws its ground before the bodies: its own material, depth-tested, ahead of
                // the see-through solids and the walker's lines in the queue. (With the walker's line material it was drawn over the body.)
                _gridMat.SetFloat(LineWidthId, lineWidthPx);
                Vector3 c = _toWorld.MultiplyPoint3x4(new Vector3(0f, 4f, 0f));
                Render(_gridMesh, _gridMat, _gridProps, new Bounds(c, new Vector3(60f, 40f, 60f) * Mathf.Max(1e-4f, transform.lossyScale.x)));
            }
            if (showBones) DrawBones(light, bounds);
        }

        // ---- the body page's Show bones (BonesLook), as lines over everything: a camera rendered by hand shows no gizmos ----
        static readonly Color[] BoneColors = { new Color(0.36f, 0.78f, 0.88f), new Color(0.92f, 0.91f, 0.87f), new Color(0.91f, 0.69f, 0.29f), new Color(0.36f, 0.89f, 0.6f) };   // chunks, frames, bones, planted

        static void Seg(List<float> o, double ax, double ay, double az, double bx, double by, double bz)
        {
            o.Add((float)ax); o.Add((float)ay); o.Add((float)az); o.Add((float)bx); o.Add((float)by); o.Add((float)bz);
        }

        void DrawBones(Vector3 light, Bounds bounds)
        {
            if (_boneMat == null || _body == null) return;
            if (_boneMeshes == null)
            {
                _boneMeshes = new Mesh[4]; _boneProps = new MaterialPropertyBlock[4]; _boneSegs = new List<float>[4];
                for (int i = 0; i < 4; i++) { _boneProps[i] = new MaterialPropertyBlock(); _boneSegs[i] = new List<float>(); }
            }
            for (int i = 0; i < 4; i++) _boneSegs[i].Clear();
            var sk = _body.skel; List<float> A = _boneSegs[0], B = _boneSegs[1], C = _boneSegs[2], D = _boneSegs[3];
            // chunks: a level ring each, and the spine between them
            for (int i = 0; i < sk.chunks.Length; i++)
            {
                var ch = sk.chunks[i]; const int R = 16;
                for (int k = 0; k < R; k++)
                {
                    double a0 = (k / (double)R) * Math.PI * 2, a1 = ((k + 1) / (double)R) * Math.PI * 2;
                    Seg(A, ch.p.x + Math.Cos(a0) * ch.r, ch.p.y, ch.p.z + Math.Sin(a0) * ch.r, ch.p.x + Math.Cos(a1) * ch.r, ch.p.y, ch.p.z + Math.Sin(a1) * ch.r);
                }
                if (i > 0) { var q = sk.chunks[i - 1].p; Seg(A, q.x, q.y, q.z, ch.p.x, ch.p.y, ch.p.z); }
            }
            // each piece's frame: side, up, forward
            for (int i = 0; i < sk.segs.Length; i++)
            {
                var g = sk.segs[i]; const double s = 0.18;
                Seg(B, g.o.x, g.o.y, g.o.z, g.o.x + g.x.x * s, g.o.y + g.x.y * s, g.o.z + g.x.z * s);
                Seg(B, g.o.x, g.o.y, g.o.z, g.o.x + g.y.x * s, g.o.y + g.y.y * s, g.o.z + g.y.z * s);
                Seg(B, g.o.x, g.o.y, g.o.z, g.o.x + g.z.x * s, g.o.y + g.z.y * s, g.o.z + g.z.z * s);
            }
            // bones; a planted foot gets a cross on the ground
            for (int l = 0; l < sk.limbs.Length; l++)
            {
                var L = sk.limbs[l]; var o = L.planted ? D : C;
                for (int j = 0; j + 1 < L.jointCount; j++) { var a = sk.joints[L.jointStart + j]; var b = sk.joints[L.jointStart + j + 1]; Seg(o, a.x, a.y, a.z, b.x, b.y, b.z); }
                if (L.planted)
                {
                    var f = sk.joints[L.jointStart + L.jointCount - 1]; const double c = 0.04;
                    Seg(D, f.x - c, f.y + 0.005, f.z, f.x + c, f.y + 0.005, f.z); Seg(D, f.x, f.y + 0.005, f.z - c, f.x, f.y + 0.005, f.z + c);
                }
            }
            // where it is going
            {
                var t = _body.target;
                for (int k = 0; k < 24; k++)
                {
                    double a0 = k / 24.0 * Math.PI * 2, a1 = (k + 1) / 24.0 * Math.PI * 2;
                    Seg(C, t.x + Math.Cos(a0) * 0.115, t.y + 0.01, t.z + Math.Sin(a0) * 0.115, t.x + Math.Cos(a1) * 0.115, t.y + 0.01, t.z + Math.Sin(a1) * 0.115);
                }
            }
            _boneMat.SetFloat(LineWidthId, Mathf.Max(1f, lineWidthPx) * 2f);
            for (int i = 0; i < 4; i++)
            {
                if (_boneSegs[i].Count == 0) continue;
                _boneMeshes[i] = WalkerMeshes.FillLineMesh(_boneMeshes[i], "Walker bones " + i, _boneSegs[i], _meshes.worldBone);
                if (_boneMeshes[i] == null) continue;
                Fill(_boneProps[i], light, BoneColors[i]);
                _boneProps[i].SetFloat(LineRaiseId, 0f);
                Render(_boneMeshes[i], _boneMat, _boneProps[i], bounds);
            }
        }

        void Fill(MaterialPropertyBlock p, Vector3 light, Color lineColor)
        {
            p.SetBuffer(BonesId, _bones);
            p.SetBuffer(LooksId, _looks);
            p.SetFloat(TimeId, (float)_clock);
            p.SetFloat(IrisId, 0.95f);
            p.SetFloat(IrisModeId, 0f);
            p.SetFloat(CoreBrightId, 1f);
            p.SetVector(LightDirId, new Vector4(light.x, light.y, light.z, 0f));
            p.SetVector(WalkerColorId, new Vector4(_ownColor.r, _ownColor.g, _ownColor.b, 1f));
            p.SetFloat(WalkerBrightId, solidBrightness);
            p.SetFloat(WalkerFadeId, 1f);
            p.SetVector(LineColorId, new Vector4(lineColor.r, lineColor.g, lineColor.b, 1f));
            p.SetFloat(LineRaiseId, linesOverSolids ? 0f : (float)(0.5 * _rig.def.segs[0].h));
        }

        void Render(Mesh mesh, Material mat, MaterialPropertyBlock props, Bounds bounds)
        {
            var rp = new RenderParams(mat)
            {
                worldBounds = bounds,
                layer = gameObject.layer,
                matProps = props,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.identity);
        }

        // ---- building ----
        bool EnsureBuilt()
        {
            if (!_dirty) return _body != null && _meshes != null && !_failed;
            _dirty = false; _failed = false;
            try
            {
                if (database == null) return Fail("No ForgeDatabase assigned (Assets/Forge/Generated/ForgeDatabase.asset; run Forge/Import Data if it does not exist).");
                if (WalkerRoster.Find(walkerKey) == null) return Fail("No walker '" + walkerKey + "' in the roster.");
                bool stale = _rig == null || _body == null || _meshes == null || _bDatabase != database || _builtKey != walkerKey || _bTerrain != terrain ||
                             _bRes != solidRes || _bThin != thinLines || _bCarry != mawCarry || _bones == null;
                if (stale) BuildWalker();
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
            if (!_warned) { Debug.LogWarning("WalkerView: " + why, this); _warned = true; }
            Release(); _failed = true;
            return false;
        }

        void BuildWalker()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            // the kit, once per database
            var text = polys != null ? polys : Resources.Load<TextAsset>("ForgeWalkerPolys");
            if (_kit == null || _kitFor != database || _kitPolys != text)
            {
                var data = new List<KitPartData>();
                foreach (var p in database.parts) if (p != null && p.data != null) data.Add(p.data);
                if (data.Count == 0) throw new InvalidOperationException("the database has no kit parts (run Forge/Import Data)");
                _kit = new WalkerKit(data, text != null ? text.text : null); _kitFor = database; _kitPolys = text;
            }
            bool sameKey = _builtKey == walkerKey && _rig != null;
            var entry = WalkerRoster.Find(walkerKey);
            if (!sameKey || _solids == null || _bRes != solidRes)
            {
                _rig = WalkerRigBuilder.Build(walkerKey, _kit);
                _solids = WalkerSolidBuilder.Build(_rig, 0.45, solidRes);          // tenths of a second: the editor stalls while it runs
                _bakes = WalkerRigBuilder.BakeLegs(_rig);
            }
            var def = _rig.def;
            if (entry.kind == WalkerKind.Maw || entry.kind == WalkerKind.MawWraith) def.carry = mawCarry;   // read when the body is built

            // the floor, and the tower for those that climb
            _ground = terrain == WalkerTerrain.Flat ? (IHeightField)new FlatGround(0) : new Hills();
            bool tower = terrain == WalkerTerrain.Tower && def.climb;
            Surface surface = tower ? Surface.World(_ground, new[] { new TowerSpec { x = TowerX, z = TowerZ, profile = TowerProfile } }, null) : null;
            _body = new CreatureBody(def, new BodyOptions { H = _ground, surface = surface, startX = 0, startZ = 0, yaw = _rand.NextDouble() * Math.PI * 2 });
            _body.SetMode(mode);
            _lastHead = _body.skel.segs[0].o; _speedNow = 0; _wanderT = 0; _acc = 0; _camSet = false;
            _body.target = StandTarget();

            if (_meshes != null) _meshes.Dispose();
            _meshes = WalkerMeshes.Build(_rig, _body.skel, _solids, _bakes, _body.len0, thinLines);

            if (_bones != null) _bones.Dispose();
            _boneData = new BoneMat[_meshes.boneCount * 2];
            for (int i = 0; i < _boneData.Length; i++) _boneData[i] = BoneMat.Identity;
            _bones = new GraphicsBuffer(GraphicsBuffer.Target.Structured, _boneData.Length, BoneMat.Stride) { name = "ForgeWalkerBones" };
            _bones.SetData(_boneData);
            if (_looks == null) _looks = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, ForgeLookGpu.Stride) { name = "ForgeWalkerLook" };
            int maxBones = 1; foreach (var L in _body.skel.limbs) maxBones = Mathf.Max(maxBones, L.jointCount - 1);
            _frames = new LimbBone[maxBones];
            if (_props == null) { _props = new MaterialPropertyBlock(); _gridProps = new MaterialPropertyBlock(); }

            BuildGrid(tower);

            // each piece's own box (its solid; its drawing where nothing was made solid): what Extent frames a camera on
            int nsg = def.segs.Count; _pieceBox = new float[nsg * 6];
            for (int si = 0; si < nsg; si++)
            {
                float[] P = _solids != null && _solids.segs[si] != null ? _solids.segs[si].pos : WalkerLineArt.Piece(_rig, si);
                for (int k = 0; k < 3; k++) { _pieceBox[si * 6 + k] = P.Length >= 3 ? float.MaxValue : 0f; _pieceBox[si * 6 + 3 + k] = P.Length >= 3 ? float.MinValue : 0f; }
                for (int i = 0; i + 2 < P.Length; i += 3) for (int k = 0; k < 3; k++)
                {
                    float v = P[i + k]; if (float.IsNaN(v) || float.IsInfinity(v)) continue;
                    if (v < _pieceBox[si * 6 + k]) _pieceBox[si * 6 + k] = v;
                    if (v > _pieceBox[si * 6 + 3 + k]) _pieceBox[si * 6 + 3 + k] = v;
                }
                for (int k = 0; k < 3; k++) if (_pieceBox[si * 6 + k] > _pieceBox[si * 6 + 3 + k]) { _pieceBox[si * 6 + k] = 0f; _pieceBox[si * 6 + 3 + k] = 0f; }
            }

            // stand it: stepped in place until it rests on its legs, so the first frame drawn is a settled stance
            SettleBody(settleOnBuild);
            _builtKey = walkerKey; _bDatabase = database; _bTerrain = terrain; _bRes = solidRes; _bThin = thinLines; _bCarry = mawCarry;
            _buildMs = sw.Elapsed.TotalMilliseconds;
        }
        [NonSerialized] double _buildMs;

        // the body page's ground: a grid of lines over it, half a unit apart; and the tower's rings and ribs
        void BuildGrid(bool tower)
        {
            WalkerMeshes.Kill(_gridMesh); _gridMesh = null;
            var P = new List<float>(); const double R = 12, step = 0.5;
            for (double a = -R; a <= R + 1e-9; a += step) for (double b = -R; b < R - 1e-9; b += step)
            {
                P.Add((float)a); P.Add((float)_ground.Height(a, b)); P.Add((float)b); P.Add((float)a); P.Add((float)_ground.Height(a, b + step)); P.Add((float)(b + step));
                P.Add((float)b); P.Add((float)_ground.Height(b, a)); P.Add((float)a); P.Add((float)(b + step)); P.Add((float)_ground.Height(b + step, a)); P.Add((float)a);
            }
            if (tower)
            {
                var T = TowerProfile; const int N = 24;
                Action<double, double> ring = (r, y) =>
                {
                    for (int i = 0; i < N; i++)
                    {
                        double a0 = (i / (double)N) * Math.PI * 2, a1 = ((i + 1) / (double)N) * Math.PI * 2;
                        P.Add((float)(TowerX + Math.Cos(a0) * r)); P.Add((float)y); P.Add((float)(TowerZ + Math.Sin(a0) * r));
                        P.Add((float)(TowerX + Math.Cos(a1) * r)); P.Add((float)y); P.Add((float)(TowerZ + Math.Sin(a1) * r));
                    }
                };
                for (int i = 0; i + 3 < T.Length; i += 2)
                {
                    int n = Math.Max(1, (int)Math.Round(M.Hypot(T[i + 2] - T[i], T[i + 3] - T[i + 1]) / 0.5));
                    for (int k = 0; k <= n; k++) ring(T[i] + (T[i + 2] - T[i]) * (k / (double)n), T[i + 1] + (T[i + 3] - T[i + 1]) * (k / (double)n));
                }
                for (double r = TowerTopR - 0.4; r > 0.1; r -= 0.4) ring(r, TowerTopY);
                for (int i = 0; i < N; i++)
                {
                    double c = Math.Cos((i / (double)N) * Math.PI * 2), sn = Math.Sin((i / (double)N) * Math.PI * 2);
                    for (int j = 0; j + 3 < T.Length; j += 2)
                    {
                        P.Add((float)(TowerX + c * T[j])); P.Add((float)T[j + 1]); P.Add((float)(TowerZ + sn * T[j]));
                        P.Add((float)(TowerX + c * T[j + 2])); P.Add((float)T[j + 3]); P.Add((float)(TowerZ + sn * T[j + 2]));
                    }
                    P.Add((float)(TowerX + c * TowerTopR)); P.Add((float)TowerTopY); P.Add((float)(TowerZ + sn * TowerTopR)); P.Add((float)TowerX); P.Add((float)TowerTopY); P.Add((float)TowerZ);
                }
            }
            _gridMesh = WalkerMeshes.LineMesh("Walker floor", P, _meshes.worldBone);
        }

        // ---- the look ----
        bool ApplyLook()
        {
            var entry = WalkerRoster.Find(walkerKey);
            _ownColor = new Color(entry.r, entry.g, entry.b);
            LookDef lookDef = wearLook ? (lookOverride != null ? lookOverride : (entry.lookKey != null ? database.Look(entry.lookKey) : null)) : null;
            LookData look = lookDef != null ? lookDef.data : null;
            int keyword = 0; bool transparent = false; string lookNote;
            if (look != null && look.colors != null && look.colors.Length >= 5 && (look.material ?? "") != "own")
            {
                ForgeLookMaterial m = ParseMaterial(look.material, out lookNote);
                // web makeLook: seed = look.veinSeed ?? (the wearer's place in the web's SPECIES list + 1; 777 for the Maw)
                float seed = SpeciesDef.Has(look.present, "veinSeed") ? look.veinSeed : Mathf.Max(1f, entry.lookSeed);
                float opacity = look.opacity > 0f || SpeciesDef.Has(look.present, "opacity") ? look.opacity : 1f;
                float tint = (float)lookDef.Extra("tint").AsDouble;
                var gpu = ForgeLookGpu.FromLook(look.colors, m, ParsePattern(look.pattern), look.vein, look.veinSize > 0f ? look.veinSize : 1f, seed, look.fresnel, opacity, look.emissive, tint, 0f, 0.16f, true);
                _looks.SetData(new[] { gpu });
                keyword = (int)m + 1; transparent = opacity < 1f || m == ForgeLookMaterial.Glass;
                _lineColor = lookDef.GetColor(3);   // a walker's lines take its look's line colour
                if (string.IsNullOrEmpty(lookNote)) lookNote = "look: " + (string.IsNullOrEmpty(look.name) ? look.key : look.name) + " (" + look.material + ")";
            }
            else
            {
                _looks.SetData(new[] { ForgeLookGpu.FromLook(new[] { "#808080", "#202020", "#ffffff", "#ffffff", "#ffffff" }, ForgeLookMaterial.Plain, ForgeLookPattern.None, hasLook: false) });
                _lineColor = _ownColor;
                lookNote = !wearLook ? "look off: its own colour" : entry.lookKey == null ? "no look on the web: its own colour" : "no look '" + entry.lookKey + "' in the database: its own colour";
            }

            WalkerMeshes.Kill(_coreMat); WalkerMeshes.Kill(_lineMat); WalkerMeshes.Kill(_gridMat); WalkerMeshes.Kill(_boneMat);
            _coreMat = Copy(coreMaterial, "Forge/WalkerCore");
            _lineMat = Copy(lineMaterial, "Forge/WalkerLines");
            _gridMat = Copy(lineMaterial, "Forge/WalkerLines");
            _boneMat = Copy(lineMaterial, "Forge/WalkerLines");
            if (_coreMat == null || _lineMat == null || _gridMat == null || _boneMat == null)
                return Fail("Shader Forge/WalkerCore or Forge/WalkerLines not found (or it failed to compile: select the shader assets in Assets/Forge/Walkers/Shaders and read their errors).");
            ConfigureCore(_coreMat, keyword, transparent);
            _lineMat.SetFloat(ZTestId, (float)(linesOverSolids ? CompareFunction.Always : CompareFunction.LessEqual));
            _lineMat.SetFloat(LineWidthId, lineWidthPx);
            // the floor: hidden by what stands on it, and first of the see-through queue (after opaque solids, which hide it by depth;
            // before see-through solids, which are blended over it; before the walker's lines)
            _gridMat.SetFloat(ZTestId, (float)CompareFunction.LessEqual);
            _gridMat.SetFloat(LineWidthId, lineWidthPx);
            _gridMat.renderQueue = GridQueue;
            // the bones: over everything, last
            _boneMat.SetFloat(ZTestId, (float)CompareFunction.Always);
            _boneMat.renderQueue = BonesQueue;

            var ms = _meshes; int legs = 0, solidLegs = 0;
            for (int l = 0; l < _body.skel.limbs.Length; l++) if (_body.skel.limbs[l].kind == LimbKind.Leg) { legs++; if (ms.limbBake[l] != null) solidLegs++; }
            _status = _rig.name + ": " + _rig.def.segs.Count + " body pieces (" + _solids.made + " of " + _solids.parts + " parts solid, " + ms.pieceTris + " tris), " +
                      legs + " legs (" + solidLegs + " solid, " + ms.legTris + " tris), " + ms.lineSegments + " line segments, " + ms.boneCount + " bones; built in " + _buildMs.ToString("0") + " ms. " + lookNote +
                      (_kit != null && _kit.HeldCount == 0 ? ". ForgeWalkerPolys.json was not found: curved parts are close to the web's, not equal" : "") +
                      (_rig.notes.Count > 0 ? ". " + string.Join(". ", _rig.notes.ToArray()) : "");
            return true;
        }

        /// <summary>Render queues: the floor's grid (first of the see-through range), and the bones overlay (after the walker's lines at Transparent+10).</summary>
        public const int GridQueue = 2501, BonesQueue = 3020;

        static readonly string[] LookKeywords = { "_LOOK_CORE", "_LOOK_PLAIN", "_LOOK_SKIN", "_LOOK_GLASS", "_LOOK_EMBER", "_LOOK_SHELL" };

        // as CreatureGpuData.ConfigureCoreMaterial: the keyword and the blend state (see-through looks blend and do not write depth, as on the web)
        static void ConfigureCore(Material m, int keyword, bool blend)
        {
            for (int i = 0; i < LookKeywords.Length; i++) { if (i == keyword) m.EnableKeyword(LookKeywords[i]); else m.DisableKeyword(LookKeywords[i]); }
            m.SetFloat("_Look", keyword);
            m.SetFloat("_SrcBlend", (float)(blend ? BlendMode.SrcAlpha : BlendMode.One));
            m.SetFloat("_DstBlend", (float)(blend ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            m.SetFloat("_ZWrite", blend ? 0f : 1f);
            m.renderQueue = blend ? (int)RenderQueue.Transparent : (int)RenderQueue.Geometry;
            m.SetOverrideTag("RenderType", blend ? "Transparent" : "Opaque");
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

        // ---- the body page's Show bones (BonesLook), as gizmos too (the Scene view) ----
        void OnDrawGizmos()
        {
            if (!showBones || _body == null) return;
            var sk = _body.skel;
            Gizmos.matrix = _toWorld;
            Color cChunk = new Color(0.36f, 0.78f, 0.88f), cBone = new Color(0.91f, 0.69f, 0.29f), cPlanted = new Color(0.36f, 0.89f, 0.6f), cAxis = new Color(0.92f, 0.91f, 0.87f);
            // chunks: a ring each, level, and the spine between them
            Gizmos.color = cChunk;
            for (int i = 0; i < sk.chunks.Length; i++)
            {
                var ch = sk.chunks[i]; const int R = 16;
                for (int k = 0; k < R; k++)
                {
                    double a0 = (k / (double)R) * Math.PI * 2, a1 = ((k + 1) / (double)R) * Math.PI * 2;
                    Gizmos.DrawLine(new Vector3((float)(ch.p.x + Math.Cos(a0) * ch.r), (float)ch.p.y, (float)(ch.p.z + Math.Sin(a0) * ch.r)), new Vector3((float)(ch.p.x + Math.Cos(a1) * ch.r), (float)ch.p.y, (float)(ch.p.z + Math.Sin(a1) * ch.r)));
                }
                if (i > 0) Gizmos.DrawLine(U(sk.chunks[i - 1].p), U(ch.p));
            }
            // each piece's frame: side, up, forward
            Gizmos.color = cAxis;
            for (int i = 0; i < sk.segs.Length; i++)
            {
                var g = sk.segs[i]; const float s = 0.18f;
                Gizmos.DrawLine(U(g.o), U(g.o) + U(g.x) * s); Gizmos.DrawLine(U(g.o), U(g.o) + U(g.y) * s); Gizmos.DrawLine(U(g.o), U(g.o) + U(g.z) * s);
            }
            // bones; a planted foot gets a cross on the ground
            for (int l = 0; l < sk.limbs.Length; l++)
            {
                var L = sk.limbs[l]; Gizmos.color = L.planted ? cPlanted : cBone;
                for (int j = 0; j + 1 < L.jointCount; j++) Gizmos.DrawLine(U(sk.joints[L.jointStart + j]), U(sk.joints[L.jointStart + j + 1]));
                if (L.planted)
                {
                    Vector3 f = U(sk.joints[L.jointStart + L.jointCount - 1]); const float c = 0.04f; f.y += 0.005f;
                    Gizmos.DrawLine(f - new Vector3(c, 0f, 0f), f + new Vector3(c, 0f, 0f)); Gizmos.DrawLine(f - new Vector3(0f, 0f, c), f + new Vector3(0f, 0f, c));
                }
            }
            // where it is going
            Gizmos.color = new Color(0.91f, 0.69f, 0.29f);
            Vector3 t = U(_body.target); t.y += 0.01f;
            for (int k = 0; k < 24; k++)
            {
                float a0 = k / 24f * Mathf.PI * 2f, a1 = (k + 1) / 24f * Mathf.PI * 2f;
                Gizmos.DrawLine(t + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * 0.115f, t + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * 0.115f);
            }
            Gizmos.matrix = Matrix4x4.identity;
        }

        static Vector3 U(V3 v) { return new Vector3((float)v.x, (float)v.y, (float)v.z); }
    }
}
