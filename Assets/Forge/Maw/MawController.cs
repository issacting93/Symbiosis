// Forge.Maw: the Maw in a scene. The creature a person plays: a heavy predator that walks on a physics body and lunges with its mouth.
//
// What does what:
//   Forge.Maw.Logic.Maw     the game (the web's EcologyMaw): the body's walk under the hand, the neck, the lunge, the hit, the meal
//   Forge.Walkers.WalkerView  draws the body's pieces and its solid, bending legs. It is on the same object, held still (paused): each
//                           frame this component writes the Maw's skeleton into the view's, and the view draws that
//   this component          builds the two, reads the hand, steps the game at a fixed rate (with the hit-stop), and draws what the view
//                           does not: the mouth, the teeth, the eye, the strike's indicator (which is the hitbox) and the range's dummies
//
// The hand (Input System, polled): WASD / arrows / left stick walk, across the floor as the camera sees it; the pointer or the right stick
// aims; Space or the south button is held to coil and let go to strike.
//
// Space: the game keeps the web's axes; this transform (and the walker view's mirror, when it keeps the web's handedness) places it.
using System;
using System.Collections.Generic;
using Forge.Kit;
using Forge.Motion;
using Forge.Walkers;
using UnityEngine;
using UnityEngine.Rendering;
#if FORGE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Forge.Maw
{
    /// <summary>What drives it when the hand does not: nothing (the hand), or a script (for the menu's Advance and for stills).</summary>
    public enum MawScript { Hand = 0, WalkForward = 1, Stop = 2, LungeAtNearest = 3, Autopilot = 4 }

    [ExecuteAlways]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-200)]   // before the WalkerView that draws its body
    [RequireComponent(typeof(WalkerView))]
    [AddComponentMenu("Forge/Maw Controller")]
    public sealed class MawController : MonoBehaviour
    {
        [Header("What")]
        [Tooltip("Which body (WalkerRoster): maw (the serpent) or maw-wraith.")]
        public string body = "maw";
        [Tooltip("Stand the test range's dummies up in front of it when it is built.")]
        public bool range = true;
        [Tooltip("Seconds after a dummy is eaten before it stands again; 0: never.")]
        [Min(0f)] public float respawn = 3f;

        [Header("Play")]
        [Tooltip("Read the keyboard, pointer and gamepad (Play mode only).")]
        public bool readInput = true;
        [Tooltip("What drives it instead of the hand. The menu's Script items set this.")]
        public MawScript script = MawScript.Hand;
        [Tooltip("The camera the hand's directions are measured against, and the pointer's ray is cast from. Empty: the main camera.")]
        public Camera controlCamera;
        [Tooltip("The follow camera, carried along when Advance is called.")]
        public MawCamera followCamera;
        [Tooltip("Game ticks a second (the body substeps at 120 a second inside each).")]
        [Range(30, 120)] public int ticksPerSecond = 60;
        [Tooltip("Hold still: the game moves only when Advance is called.")]
        public bool paused = false;
        [Tooltip("Keep playing in Edit mode, without entering Play (scripts only: the hand is read in Play mode).")]
        public bool animateInEditMode = false;
        [Tooltip("A hit stops time for a moment (0.09 s at 0.06 of its rate), as on the web.")]
        public bool hitStop = true;

        [Header("Draw")]
        public bool drawMouth = true;
        public bool drawEye = true;
        [Tooltip("While coiled: the strike's capsule on the floor and the mark on what it would take. It is the hitbox.")]
        public bool drawIndicator = true;
        [Tooltip("The dummies: each one's body, and the circle each of its points counts as for a hit.")]
        public bool drawField = true;
        [Tooltip("State, charge, lock, the last strike and the last measured stop, on screen.")]
        public bool showReadout = true;
        [Tooltip("A Forge/MawMarks material. Empty: one is made from the shader.")]
        public Material marksMaterial;

        // the web's colours (INK, GOLD, HIT, NOHIT, CHARGE, THROAT), and two for the dummies
        static readonly Color32[] Inks =
        {
            Rgb(0.925f, 0.91f, 0.87f, 1f), Rgb(0.91f, 0.69f, 0.29f, 1f), Rgb(0.61f, 0.89f, 0.42f, 1f), Rgb(0.92f, 0.36f, 0.30f, 1f),
            Rgb(0.62f, 0.62f, 0.66f, 1f), Rgb(0.62f, 0.19f, 0.24f, 1f), Rgb(0.36f, 0.78f, 0.88f, 1f), Rgb(0.36f, 0.78f, 0.88f, 0.4f),
        };
        static Color32 Rgb(float r, float g, float b, float a) { return new Color32((byte)Mathf.RoundToInt(r * 255f), (byte)Mathf.RoundToInt(g * 255f), (byte)Mathf.RoundToInt(b * 255f), (byte)Mathf.RoundToInt(a * 255f)); }

        // ---- runtime state, none of it serialized ----
        [NonSerialized] WalkerView _view;
        [NonSerialized] WalkerRig _rigFor;
        [NonSerialized] Maw _maw;
        [NonSerialized] MawDummies _dummies;
        [NonSerialized] MawTeeth _teeth;
        [NonSerialized] readonly MawLines _lines = new MawLines();
        [NonSerialized] readonly MawFeel _feel = new MawFeel();
        [NonSerialized] MawAutopilot _ai;
        [NonSerialized] Mesh _lineMesh, _eyeMesh;
        [NonSerialized] Material _mat, _eyeMat;
        [NonSerialized] Vector3[] _pos = new Vector3[2048];
        [NonSerialized] Color32[] _col = new Color32[2048];
        [NonSerialized] int[] _idx = new int[2048];
        [NonSerialized] int _idxFilled;
        [NonSerialized] Matrix4x4 _toWorld = Matrix4x4.identity, _toWalker = Matrix4x4.identity;
        [NonSerialized] double _lastTime = -1, _acc, _clock;
        [NonSerialized] bool _warned, _failed, _dirty = true;
        [NonSerialized] string _status = "";
        [NonSerialized] string _builtBody, _triedBody;
        [NonSerialized] ForgeDatabase _triedDb;
        // the hand, as read this frame (walker space)
        [NonSerialized] bool _hMove, _hAim, _hHold; [NonSerialized] double _hMx, _hMz, _hAx, _hAz;
        // the scripts
        [NonSerialized] double _walkX, _walkZ = 1; [NonSerialized] readonly MawScripts _scripts = new MawScripts();
        // what the readout counts
        [NonSerialized] int _strikes, _hits, _misses; [NonSerialized] MawState _was; [NonSerialized] string _last = "-";
        [NonSerialized] bool _wasMoving, _timing; [NonSerialized] double _stopClock, _stopFrom, _lastStop = -1, _speed;
        [NonSerialized] GUIStyle _style;

        static readonly int ColorId = Shader.PropertyToID("_Color"), ZTestId = Shader.PropertyToID("_ZTest");

        // ---- what others read ----
        public Maw Maw { get { return _maw; } }
        public MawDummies Dummies { get { return _dummies; } }
        public MawFeel Feel { get { return _feel; } }
        public WalkerView View { get { return _view; } }
        public bool Ready { get { return _maw != null && !_failed; } }
        public string Status { get { return _status; } }
        /// <summary>Seconds it last took to brake from a walk to under a twentieth of its speed; -1 before any.</summary>
        public double LastStop { get { return _lastStop; } }
        public int Strikes { get { return _strikes; } }
        public int Hits { get { return _hits; } }
        public int Misses { get { return _misses; } }
        /// <summary>Seconds of game time played.</summary>
        public double Clock { get { return _clock; } }

        /// <summary>A point of the game's space in Unity's world, and a direction.</summary>
        public Vector3 ToWorld(double x, double y, double z) { return _toWorld.MultiplyPoint3x4(new Vector3((float)x, (float)y, (float)z)); }
        public Vector3 DirToWorld(double x, double y, double z) { return _toWorld.MultiplyVector(new Vector3((float)x, (float)y, (float)z)); }

        /// <summary>One line: state, charge, lock, the last strike, the counts, speed, the last stop.</summary>
        public string Readout
        {
            get
            {
                if (_maw == null) return "Maw: not built. " + _status;
                var m = _maw;
                string lockS = m.state == MawState.Coil ? (m.lockQ >= 0 ? "#" + m.lockQ + (m.hasLockAt && m.lockAt.hit ? " (would hit)" : " (out of reach)") : m.refuseQ >= 0 ? "none (#" + m.refuseQ + " refused)" : m.nearOut >= 0 ? "none (#" + m.nearOut + " too far)" : "none")
                    : m.state == MawState.Lunge ? (m.target >= 0 ? "#" + m.target : "none") : m.held >= 0 ? "holding #" + m.held : "-";
                return "state " + m.state + "  charge " + m.charge.ToString("0.00") + "  lock " + lockS + "  cool " + Math.Max(0, m.cool).ToString("0.0") + " s" +
                       "  last " + _last + "  strikes " + _strikes + " hits " + _hits + " misses " + _misses + "  meals " + m.meals +
                       "  speed " + _speed.ToString("0.00") + " (top " + m.def.speed.ToString("0.00") + ")" +
                       "  stop " + (_lastStop >= 0 ? _lastStop.ToString("0.00") + " s" : "-") + "  script " + script + "  t " + _clock.ToString("0.00");
            }
        }

        // ---- lifecycle ----
        void OnEnable() { _dirty = true; _failed = false; _warned = false; _lastTime = -1; }
        void OnDisable() { Release(); }
        void OnDestroy() { Release(); }
        void OnValidate() { if (_builtBody != body) _dirty = true; }

        void Release()
        {
            Kill(_lineMesh); _lineMesh = null; Kill(_eyeMesh); _eyeMesh = null; Kill(_mat); _mat = null; Kill(_eyeMat); _eyeMat = null;
            _maw = null; _dummies = null; _teeth = null; _rigFor = null; _builtBody = null;
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        /// <summary>Build now rather than at the next Update. False when it could not be built: see Status.</summary>
        public bool BuildNow() { _dirty = true; _warned = false; _failed = false; if (!EnsureBuilt()) return false; Present(); return true; }

        /// <summary>The range stood up afresh and the Maw back where it began, at rest.</summary>
        public void ResetRange() { _rigFor = null; BuildNow(); }

        bool EnsureBuilt()
        {
            if (_view == null) _view = GetComponent<WalkerView>();
            if (_view == null) return Fail("No WalkerView on this object.");
            // it failed, and nothing it is built from has changed since: do not try (and warn) again every frame
            if (_failed && !_dirty && _triedDb == _view.database && _triedBody == body) return false;
            _triedDb = _view.database; _triedBody = body;
            // the view draws the Maw's body, held still: this component moves it
            bool was = _view.walkerKey == body && _view.paused && _view.steering == WalkerSteering.Stand && _view.settleOnBuild == 0f && _view.mawCarry == 0f && _view.terrain == WalkerTerrain.Flat && _view.followCamera == null;
            if (!was)
            {
                _view.walkerKey = body; _view.paused = true; _view.steering = WalkerSteering.Stand; _view.settleOnBuild = 0f; _view.mawCarry = 0f;
                _view.terrain = WalkerTerrain.Flat; _view.mode = MoveMode.Walk; _view.run = "none"; _view.followCamera = null;
                _view.Rebuild();
            }
            if (_view.Rig == null || _view.Body == null || !was) { if (!_view.BuildNow()) { _dirty = false; return Fail("The walker view did not build: " + _view.Status); } }
            if (_maw != null && _rigFor == _view.Rig && !_dirty && !_failed) return true;
            _dirty = false;
            try { Build(); _failed = false; _warned = false; return true; }
            catch (Exception e)
            {
                _status = "Build failed: " + e.Message;
                if (!_warned) { Debug.LogException(e, this); _warned = true; }
                _maw = null; _failed = true; return false;
            }
        }

        bool Fail(string why)
        {
            _status = why; _failed = true; _maw = null;
            if (!_warned) { Debug.LogWarning("MawController: " + why, this); _warned = true; }
            return false;
        }

        void Build()
        {
            var rig = _view.Rig; var def = rig.def;
            // the head row's half-width (def.segs[0].half on the web): its centre part is arched over half of it (WalkerRigBuilder: archH = half * 0.5)
            double headHalf = 0.2;
            if (rig.pieces != null && rig.pieces.Length > 0 && rig.pieces[0] != null && rig.pieces[0].Length > 0 && rig.pieces[0][0] != null && rig.pieces[0][0].rise == PieceRise.Arch) headHalf = rig.pieces[0][0].archH * 2;
            // it stands at the origin facing -z: up the screen, away from the follow camera (which stands on the +z side)
            _maw = new Maw(def, headHalf, new BodyOptions { H = new FlatGround(0), startX = 0, startZ = 0, yaw = Math.PI });
            for (int i = 0; i < 60; i++) { _maw.Input(0, 0, false, 0, 0, false, false); _maw.Step(1.0 / 60); }   // a second, standing: it sinks onto its legs
            _dummies = new MawDummies(16);
            if (range) MawRange.Fill(_dummies, _maw, respawn);
            _maw.field = _dummies;
            // the teeth: the kit's own, drawn from their parts' lines
            _teeth = null;
            if (_view.database != null)
            {
                var data = new List<KitPartData>();
                foreach (var p in _view.database.parts) if (p != null && p.data != null) data.Add(p.data);
                var text = _view.polys != null ? _view.polys : Resources.Load<TextAsset>("ForgeWalkerPolys");
                var kit = new WalkerKit(data, text != null ? text.text : null);
                _teeth = new MawTeeth(id => kit.Part(id) != null ? kit.Lines(id) : null);
            }
            _ai = new MawAutopilot(1);
            _feel.Reset(_maw.fxN);
            _rigFor = rig; _builtBody = body; _acc = 0; _clock = 0; _lastTime = -1;
            _strikes = _hits = _misses = 0; _was = MawState.Walk; _last = "-"; _lastStop = -1; _timing = false; _wasMoving = false; _speed = 0;
            _walkX = _maw.body.hdir.x; _walkZ = _maw.body.hdir.z; _scripts.Reset();
            _status = "The Maw (" + body + "): " + _maw.body.chunks.Length + " pieces, " + _maw.body.legs.Length + " legs, neck " + _maw.neckLen.ToString("0.00") + ", reach at full charge " + _maw.ReachAt(1).ToString("0.00") +
                      ", jaw " + _maw.JawW.ToString("0.00") + ", top speed " + def.speed.ToString("0.00") + "; " + _dummies.Count + " dummies.";
        }

        // ---- scripts ----
        /// <summary>Hand it to a script (or back to the hand). Walk Forward walks the way it faces now.</summary>
        public void SetScript(MawScript s)
        {
            script = s; _scripts.Reset();
            if (_maw != null) { _walkX = _maw.body.hdir.x; _walkZ = _maw.body.hdir.z; }
        }

        void ScriptInput(double h)
        {
            var m = _maw;
            switch (script)
            {
                case MawScript.WalkForward: m.Input(_walkX, _walkZ, true, 0, 0, false, false); break;
                case MawScript.Autopilot: _ai.Step(m, h); break;
                case MawScript.LungeAtNearest: _scripts.LungeAtNearest(m); if (_scripts.lungeDone) { script = MawScript.Stop; _scripts.Reset(); } break;
                default: m.Input(0, 0, false, 0, 0, false, false); break;
            }
        }

        // ---- the hand ----
        void ReadHand()
        {
            _hMove = _hAim = _hHold = false; _hMx = _hMz = _hAx = _hAz = 0;
            if (!readInput || !Application.isPlaying || _maw == null) return;
            float ix = 0f, iy = 0f, rx = 0f, ry = 0f; bool hold = false, mouse = false; Vector2 mp = Vector2.zero;
#if FORGE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) ix -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) ix += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) iy -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) iy += 1f;
                if (kb.spaceKey.isPressed) hold = true;
            }
            var pad = Gamepad.current;
            if (pad != null)
            {
                Vector2 l = pad.leftStick.ReadValue(), r = pad.rightStick.ReadValue();
                ix += l.x; iy += l.y; rx = r.x; ry = r.y;
                if (pad.buttonSouth.isPressed) hold = true;
            }
            var ms = Mouse.current;
            if (ms != null) { mp = ms.position.ReadValue(); mouse = true; }
#elif ENABLE_LEGACY_INPUT_MANAGER
            ix = Input.GetAxisRaw("Horizontal"); iy = Input.GetAxisRaw("Vertical");
            hold = Input.GetKey(KeyCode.Space);
            mp = new Vector2(Input.mousePosition.x, Input.mousePosition.y); mouse = true;
#endif
            _hHold = hold;
            // across the floor, as the camera sees it: up the screen is away from the camera
            var cam = controlCamera != null ? controlCamera : Camera.main;
            Vector3 up = transform.up, right = transform.right, fwd = transform.forward;
            if (cam != null)
            {
                right = Vector3.ProjectOnPlane(cam.transform.right, up); fwd = Vector3.ProjectOnPlane(cam.transform.forward, up);
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(cam.transform.up, up);   // looking straight down
                right = right.normalized; fwd = fwd.normalized;
            }
            if (ix * ix + iy * iy > 0.04f)
            {
                Vector3 d = _toWalker.MultiplyVector(right * ix + fwd * iy);
                _hMove = true; _hMx = d.x; _hMz = d.z;
            }
            if (rx * rx + ry * ry > 0.0625f)
            {   // the right stick: a direction on screen
                Vector3 d = _toWalker.MultiplyVector(right * rx + fwd * ry);
                _hAim = true; _hAx = d.x; _hAz = d.z;
            }
            else if (mouse && cam != null)
            {   // the pointer, where its ray meets the floor at the Maw's own height: the aim is from the body's middle to there
                MawView v; _maw.View(out v);
                Vector3 origin = ToWorld(v.x, v.y, v.z); Ray ray = cam.ScreenPointToRay(new Vector3(mp.x, mp.y, 0f));
                float den = Vector3.Dot(ray.direction, up);
                if (Mathf.Abs(den) > 1e-5f)
                {
                    float t = Vector3.Dot(origin - ray.origin, up) / den;
                    if (t > 0f)
                    {
                        Vector3 hit = _toWalker.MultiplyPoint3x4(ray.origin + ray.direction * t);
                        double ax = hit.x - v.x, az = hit.z - v.z;
                        if (ax * ax + az * az > 1e-6) { _hAim = true; _hAx = ax; _hAz = az; }
                    }
                }
            }
        }

        // ---- per frame ----
        void Update()
        {
            if (!EnsureBuilt()) return;
            UpdateSpace();
            double now = Time.realtimeSinceStartupAsDouble;
            double dt = _lastTime < 0 ? 0 : Math.Max(0, Math.Min(0.05, now - _lastTime));   // capped as the web caps it
            _lastTime = now;
            if (paused || (!Application.isPlaying && !animateInEditMode)) dt = 0;
            // hit-stop: the game all but freezes for a moment when the jaw connects, so the hit is felt
            double scale = _feel.Frame(_maw.fxN, _maw.fx, dt); if (!hitStop) scale = 1;
            ReadHand();
            double h = 1.0 / Mathf.Clamp(ticksPerSecond, 30, 120);
            _acc += dt * scale; int ticks = 0;
            while (_acc >= h && ticks < 4) { _acc -= h; ticks++; Tick(h, true); }
            if (ticks == 4) _acc = 0;   // a long hitch: drop the backlog
            Present();
        }

        /// <summary>Step the game by this much game time in one call, whatever the frame rate and even while paused: the same every time from
        /// the same start. The hand is not read (the script drives it, or nothing does). The follow camera is carried along. False when not built.</summary>
        public bool Advance(double seconds)
        {
            if (!(seconds > 0) || !EnsureBuilt()) return false;
            UpdateSpace();
            double h = 1.0 / Mathf.Clamp(ticksPerSecond, 30, 120);
            int n = Math.Max(1, (int)Math.Round(seconds / h));
            for (int i = 0; i < n; i++) Tick(h, false);
            _feel.Reset(_maw.fxN); _acc = 0; _lastTime = -1;
            Present();
            if (followCamera != null) followCamera.Follow(n * h);
            return true;
        }

        // one game tick: the field, the hand or the script, the Maw; then what the readout counts
        void Tick(double h, bool hand)
        {
            var m = _maw;
            if (_dummies != null) _dummies.Step(h, m);
            bool moving;
            if (script != MawScript.Hand || !hand) { ScriptInput(h); moving = script == MawScript.WalkForward; }
            else { m.Input(_hMx, _hMz, _hMove, _hAx, _hAz, _hAim, _hHold); moving = _hMove; }
            m.Step(h);
            _clock += h;
            var st = m.state;
            if (_was == MawState.Coil && st == MawState.Lunge) { _strikes++; _last = "thrown"; }
            if (_was == MawState.Lunge && (st == MawState.Hold || st == MawState.Chew)) { _hits++; _last = "HIT"; }
            if (_was == MawState.Lunge && st == MawState.Miss) { _misses++; _last = m.fx == MawFx.Stung ? "stung" : "miss"; }
            _was = st;
            // the stop: from the tick the hand lets go of a walk until the torso is under a twentieth of the speed it had
            MawView v; m.View(out v); _speed = Math.Sqrt(v.velX * v.velX + v.velZ * v.velZ);
            if (_wasMoving && !moving && _speed > 0.5 * m.def.speed) { _timing = true; _stopClock = 0; _stopFrom = _speed; }
            else if (moving) _timing = false;
            if (_timing) { _stopClock += h; if (_speed <= 0.05 * _stopFrom) { _lastStop = _stopClock; _timing = false; } }
            _wasMoving = moving;
        }

        void UpdateSpace()
        {
            _toWorld = transform.localToWorldMatrix;
            if (_view != null && _view.webHandedness) _toWorld = _toWorld * Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));
            _toWalker = _toWorld.inverse;
        }

        /// <summary>Write the Maw's skeleton into the view that draws its body, and issue this component's own draws (the mouth, the teeth, the
        /// eye, the indicator, the dummies) for this frame. Called by Update; an editor tool rendering a camera by hand calls it once, then
        /// the view's DrawNow.</summary>
        public void Present()
        {
            if (_maw == null || _view == null) return;
            UpdateSpace();
            var src = _maw.body.skel; var vb = _view.Body;
            if (vb != null)
            {
                var dst = vb.skel;
                if (dst.segs.Length == src.segs.Length && dst.chunks.Length == src.chunks.Length && dst.limbs.Length == src.limbs.Length && dst.joints.Length == src.joints.Length)
                {
                    Array.Copy(src.segs, dst.segs, src.segs.Length); Array.Copy(src.chunks, dst.chunks, src.chunks.Length);
                    Array.Copy(src.limbs, dst.limbs, src.limbs.Length); Array.Copy(src.joints, dst.joints, src.joints.Length);
                    dst.t = src.t; dst.mode = src.mode; dst.feel = src.feel;
                }
            }
            DrawOwn();
        }

        void DrawOwn()
        {
            var m = _maw;
            _lines.Clear();
            if (drawField && m.field != null) _lines.Field(m.field, 0.01);
            if (drawMouth) _lines.Mouth(m, _teeth);
            if (drawEye) _lines.Eye(m);
            if (drawIndicator) _lines.Indicator(m);
            if (!EnsureMaterials()) return;
            MawView v; m.View(out v);
            float ext = (float)(v.len * 12 + 40) * Mathf.Max(1e-4f, Mathf.Abs(transform.lossyScale.x));
            var bounds = new Bounds(ToWorld(v.x, v.y, v.z), new Vector3(ext, ext, ext));
            int n = _lines.verts;
            if (n > 0)
            {
                if (_pos.Length < n) { int cap = Mathf.Max(n, _pos.Length * 2); _pos = new Vector3[cap]; _col = new Color32[cap]; }
                if (_idx.Length < _pos.Length) Array.Resize(ref _idx, _pos.Length);
                for (; _idxFilled < _idx.Length; _idxFilled++) _idx[_idxFilled] = _idxFilled;
                var P = _lines.pos; var I = _lines.ink;
                for (int i = 0; i < n; i++) { _pos[i] = _toWorld.MultiplyPoint3x4(new Vector3(P[i * 3], P[i * 3 + 1], P[i * 3 + 2])); _col[i] = Inks[I[i]]; }
                if (_lineMesh == null) { _lineMesh = new Mesh { name = "Maw lines", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 }; _lineMesh.MarkDynamic(); }
                _lineMesh.Clear(true);
                _lineMesh.SetVertices(_pos, 0, n);
                _lineMesh.SetColors(_col, 0, n);
                _lineMesh.SetIndices(_idx, 0, n, MeshTopology.Lines, 0, false);
                _lineMesh.bounds = bounds;
                var rp = new RenderParams(_mat) { worldBounds = bounds, layer = gameObject.layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                Graphics.RenderMesh(rp, _lineMesh, 0, Matrix4x4.identity);
            }
            if (drawEye)
            {   // the one glowing mark on the head: a ball, a little flattened, in the head's frame
                if (_eyeMesh == null) _eyeMesh = EyeBall();
                double ey, ez, er; MawLines.EyeSpot(m, out ey, out ez, out er);
                var g = m.body.skel.segs[0]; var head = Matrix4x4.identity;
                head.SetColumn(0, new Vector4((float)g.x.x, (float)g.x.y, (float)g.x.z, 0f)); head.SetColumn(1, new Vector4((float)g.y.x, (float)g.y.y, (float)g.y.z, 0f));
                head.SetColumn(2, new Vector4((float)g.z.x, (float)g.z.y, (float)g.z.z, 0f)); head.SetColumn(3, new Vector4((float)g.o.x, (float)g.o.y, (float)g.o.z, 1f));
                var mtx = _toWorld * head * Matrix4x4.Translate(new Vector3(0f, (float)ey, (float)ez)) * Matrix4x4.Scale(new Vector3((float)er, (float)(er * 0.7), (float)er));
                var rp = new RenderParams(_eyeMat) { worldBounds = bounds, layer = gameObject.layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                Graphics.RenderMesh(rp, _eyeMesh, 0, mtx);
            }
        }

        bool EnsureMaterials()
        {
            if (_mat != null && _eyeMat != null) return true;
            Shader sh = marksMaterial != null && marksMaterial.shader != null && marksMaterial.shader.name == "Forge/MawMarks" ? marksMaterial.shader : Shader.Find("Forge/MawMarks");
            if (sh == null)
            {
                if (!_warned) { Debug.LogWarning("MawController: shader Forge/MawMarks not found (Assets/Forge/Maw/Shaders/MawMarks.shader): the mouth and the indicator are not drawn.", this); _warned = true; }
                return false;
            }
            _mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            _mat.SetFloat(ZTestId, (float)CompareFunction.Always);
            _eyeMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            _eyeMat.SetFloat(ZTestId, (float)CompareFunction.LessEqual);
            _eyeMat.SetColor(ColorId, new Color(0.91f, 0.69f, 0.29f, 1f));   // GOLD
            return true;
        }

        // a unit sphere (the web's eyeBall: 14 round, 8 down)
        static Mesh EyeBall()
        {
            const int NU = 14, NV = 8; var pos = new List<Vector3>(); var idx = new List<int>();
            for (int v = 0; v <= NV; v++) for (int u = 0; u <= NU; u++)
            {
                float th = v / (float)NV * Mathf.PI, ph = u / (float)NU * Mathf.PI * 2f;
                pos.Add(new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph)));
            }
            for (int v = 0; v < NV; v++) for (int u = 0; u < NU; u++) { int a = v * (NU + 1) + u, b = a + NU + 1; idx.Add(a); idx.Add(b); idx.Add(a + 1); idx.Add(a + 1); idx.Add(b); idx.Add(b + 1); }
            var mesh = new Mesh { name = "Maw eye", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(pos); mesh.SetTriangles(idx, 0, true);
            return mesh;
        }

        // ---- the readout ----
        void OnGUI()
        {
            if (!showReadout || _maw == null) return;
            if (_style == null) { _style = new GUIStyle(GUI.skin.label) { fontSize = 14 }; _style.normal.textColor = new Color(0.925f, 0.91f, 0.87f, 1f); }
            GUI.Label(new Rect(12f, 10f, Screen.width - 24f, 22f), Readout, _style);
            GUI.Label(new Rect(12f, 32f, Screen.width - 24f, 22f), "WASD / left stick: walk    pointer / right stick: aim    hold Space / south button: coil, let go: strike", _style);
        }
    }
}
