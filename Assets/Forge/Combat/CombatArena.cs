// Forge.Combat: the arena — "The Maw: combat patterns" (games/the-maw/combat/index.html) beside a TankView. Put it on the Tank
// object (Forge/Combat/Create Combat Scene does). It only runs in Play mode.
//
// It owns nothing of the fight's rules: those are Forge.Combat.Logic (CombatSession, the patterns). Here is what the page's shell
// did round them:
//   the rack      pattern, chase style, size, pace, stack, "Maw: Auto", far view: the fields below (the Inspector, or the
//                 Forge/Combat menu, or 1..9 on the keyboard)
//   the tick      TankView.Stepped: after every step of the tank the player's creature is read, the patterns run, and their
//                 guests are written over the tank's own idea of them, before anything is drawn
//   the marks     the session's mark commands, replayed through TankMarks every frame (line by line, each at its own height above
//                 the floor: a dome, the spray off a hole, the line down from the tower); the arena's edge in dashed ink
//   the tower     CombatTower, made the first time a fight needs it (the Hanging Drop; or every fight with Tower Always on, as on
//                 the page): its lines and its body, while the session has the tower standing as a solid of the tank
//   the plants    CombatFlora, made the first time a pattern stands plants (the False Plant's eight and their grass, the Cloak
//                 Stalk's eighteen): grown by FloraGrow, stood through FloraField, bent as the fight bends them
//   Advance       the whole arena moved on by so many seconds of the tank's time in one call (60 steps a second, the autopilot's
//                 hand on the player each step), for driving it from a menu while frames come slowly
//   the impact    hitstop (the tank is paused 0.11 s), the camera's knock (CombatCamera), and in OnGUI the two impact frames, the
//                 speed lines and the red frame; none of it but the red frame with Reduced Motion on
//   the readout   pattern, who, rule, counter; hits, seconds clean, health; what the pattern is doing, and its phase
//
// The player is the creature TankPlayer steers: WASD / arrows / left stick to walk, Space (or a gamepad's south button) held to
// coil and let go to lunge. With Autopilot on and no hand on the stick it walks the page's figure of eight.
using System;
using System.Collections.Generic;
using Forge.Sim;
using Forge.Tank;
using UnityEngine;
#if FORGE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Forge.Combat
{
    /// <summary>The seventeen, in the page's order (Patterns.All).</summary>
    public enum CombatPattern
    {
        Charge = 0, SpinSweep = 1, SummonAdds = 2, TeleportStrike = 3, RageSpeedUp = 4, ShockwaveSlam = 5, PackCutOff = 6, UnderTheFloor = 7, OrbitAndSpit = 8,
        FalsePlant = 9, HangingDrop = 10, PlayingDead = 11, Gaze = 12, FalsePrey = 13, AlarmChain = 14, Thief = 15, CloakStalk = 16,
    }

    public enum CombatSize { X1 = 0, X1_5 = 1, X2_5 = 2 }

    /// <summary>The pattern clock against the tank's: the page's Maw 0.47 (its Maw walks 51 px/s where the clip's player walked 110), Fast 0.7, Clip 1.</summary>
    public enum CombatPace { Maw = 0, Fast = 1, Clip = 2 }

    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]   // after TankView and TankPlayer: this frame's step is done when the marks are handed to TankMarks
    [AddComponentMenu("Forge/Combat Arena")]
    public sealed class CombatArena : MonoBehaviour
    {
        public TankView view;
        public TankPlayer player;
        public TankMarks marks;
        public TankCamera cameraRig;
        [Tooltip("On the Tank Camera: the knock, the lean toward the attacker, and Save Still. Empty: found on the camera rig's object.")]
        public CombatCamera combatCamera;

        [Header("The rack")]
        public CombatPattern pattern = CombatPattern.Charge;
        [Tooltip("More patterns at once, up to two beside the first (the page's Stack: three in all).")]
        public List<CombatPattern> stack = new List<CombatPattern>();
        public ChaseStyle chase = ChaseStyle.Rush;
        [Tooltip("A creature k times as long reaches, winds up and turns as the square root of k.")]
        public CombatSize size = CombatSize.X1;
        public CombatPace pace = CombatPace.Maw;
        [Tooltip("Maw: Auto. With no hand on the stick the player walks the page's figure of eight (and stands for the Gaze). Touch the stick and it is yours.")]
        public bool autopilot = true;
        [Tooltip("View: Far. 3.2 arenas in view, looking near the middle, instead of 1.8 round the player.")]
        public bool farView = false;

        [Header("The player")]
        [Tooltip("The player's creature is made this long, in tank units. Every distance of every pattern is a fiftieth of it (the page's u0). The page's Maw: 181.63.")]
        [Min(20f)] public float playerLength = 181.63f;
        [Tooltip("Hits before the fight starts again (not the page's: it only counts hits). 0: no bar.")]
        [Range(0, 20)] public int health = 5;
        public uint seed = 1;
        [Tooltip("Nothing in the tank bites on its own: the fight's hits are the patterns', the only eating is the lunge (World.CatchMode 0).")]
        public bool noBitesOfItsOwn = true;

        [Header("Impact")]
        [Tooltip("No hitstop, impact frames, speed lines or camera knock: only the red frame round the screen (the page's prefers-reduced-motion).")]
        public bool reducedMotion = false;
        [Tooltip("The camera leans from the player toward what is after it (0.4 of the way, at most 0.55 of the view), so the tell is on screen before it lands.")]
        public bool leanToAttacker = true;

        [Header("The tower and the plants")]
        [Tooltip("The tower stands in every fight, as on the page (a solid of the tank, 400 up from the middle). Off: only while a pattern that hangs from it plays (the Hanging Drop).")]
        public bool towerAlways = false;
        [Tooltip("The tower's dark body, which hides what is behind it. Off: lines alone, as the page draws it.")]
        public bool towerBody = true;
        [Tooltip("Forge/CombatTower, for the tower's body. Forge/Combat/Create Combat Scene assigns it; empty: found by name.")]
        public Shader towerShader;
        [Tooltip("Assets/Forge/Data/flora/flora.json, for the plants of the False Plant and the Cloak Stalk. Forge/Combat/Create Combat Scene assigns it.")]
        public TextAsset floraJson;
        [Tooltip("Forge/FloraLines, Forge/FloraTubes, Forge/FloraGround, for the plants. Forge/Combat/Create Combat Scene assigns them; empty: found by name.")]
        public Shader floraLinesShader, floraTubesShader, floraGroundShader;
        [Tooltip("How strongly the plants are drawn. The page: 0.55, so the creatures read in front of them.")]
        [Range(0f, 1f)] public float floraAlpha = (float)CombatSession.FloraAlpha;

        [Header("Readout")]
        public bool hud = true;
        [Range(0.5f, 3f)] public float hudScale = 1f;

        // ---- runtime ----
        [NonSerialized] World _world;
        [NonSerialized] WorldStage _stage;
        [NonSerialized] CombatSession _s;
        [NonSerialized] readonly ImpactState _impact = new ImpactState();
        [NonSerialized] uint _playerId;
        [NonSerialized] bool _lunge, _holding, _wasPaused, _subscribed;
        [NonSerialized] readonly List<int> _applied = new List<int>();
        [NonSerialized] readonly List<int> _want = new List<int>();
        [NonSerialized] CombatSize _appliedSize;
        [NonSerialized] int _appliedHealth = -1;
        [NonSerialized] float _lookK = -1f; [NonSerialized] int _lookSpecies = -1;
        [NonSerialized] double _leanX, _leanY;
        [NonSerialized] string _note = "";
        [NonSerialized] GUIStyle _label, _title, _big, _state;
        [NonSerialized] Material _gl, _glInvert, _glBleach;
        [NonSerialized] TankPlayer.MoveFilterFn _filter;
        [NonSerialized] bool _autoLunge;
        [NonSerialized] CombatTower _tower;
        [NonSerialized] CombatFlora _flora;
        [NonSerialized] MarkList.Line _drawLine;
        [NonSerialized] Action _beforeStep;
        [NonSerialized] bool _appliedTowerAlways;

        /// <summary>The tower's view (null until a fight has needed it) and the plants' (null until a pattern has stood some).</summary>
        public CombatTower Tower { get { return _tower; } }
        public CombatFlora Flora { get { return _flora; } }

        /// <summary>The fight (null until the tank has a world and the player a creature).</summary>
        public CombatSession Session { get { return _s; } }
        public ImpactState Impact { get { return _impact; } }
        /// <summary>The first pattern in play, as the page names it ("charge"), for a still's file name.</summary>
        public string PatternId { get { return Patterns.All[Mathf.Clamp((int)pattern, 0, Patterns.All.Length - 1)].Id; } }

        // ---- the rack, by menu or by key ----

        /// <summary>The next (or the one before) of the ported patterns, alone.</summary>
        public void StepPattern(int by)
        {
            var all = Patterns.All; int n = all.Length, i = (int)pattern;
            for (int k = 0; k < n; k++)
            {
                i = ((i + by) % n + n) % n;
                if (all[i].Ported) break;
            }
            pattern = (CombatPattern)i; stack.Clear();
        }

        public void StepChase(int by = 1) { int n = Chase.Styles.Length; chase = (ChaseStyle)((((int)chase + by) % n + n) % n); }
        public void StepSize(int by = 1) { size = (CombatSize)((((int)size + by) % 3 + 3) % 3); }
        public void StepPace(int by = 1) { pace = (CombatPace)((((int)pace + by) % 3 + 3) % 3); }
        public void ToggleAutopilot() { autopilot = !autopilot; }

        /// <summary>The page's pick with Stack on: add this pattern to those in play, or drop it; the oldest goes when a fourth is picked.</summary>
        public void StackPattern(CombatPattern p)
        {
            if (!Patterns.All[(int)p].Ported) return;
            if (p == pattern) { if (stack.Count > 0) { pattern = stack[0]; stack.RemoveAt(0); } return; }
            if (stack.Remove(p)) return;
            if (stack.Count >= CombatSession.MaxStack - 1) { pattern = stack[0]; stack.RemoveAt(0); }
            stack.Add(p);
        }

        /// <summary>One whole lunge without a key: it coils to the full (waiting out the cooldown first) and lets go. For driving the arena from a menu.</summary>
        public void LungeOnce() { _autoLunge = true; }

        /// <summary>A hit from nowhere, to see the impact.</summary>
        public void HitNow() { if (_s != null) _s.HurtNow(); }

        // ---- lifecycle ----

        void OnEnable()
        {
            if (view == null) view = FindAnyObjectByType<TankView>();
            if (player == null) player = FindAnyObjectByType<TankPlayer>();
            if (marks == null) marks = FindAnyObjectByType<TankMarks>();
            if (cameraRig == null) cameraRig = FindAnyObjectByType<TankCamera>();
            if (combatCamera == null && cameraRig != null) combatCamera = cameraRig.GetComponent<CombatCamera>();
            if (view != null && !_subscribed) { view.Stepped += OnStepped; _subscribed = true; }
            if (_filter == null) _filter = FilterMove;
            if (player != null) player.MoveFilter = _filter;
            if (marks != null) marks.demo = false;   // the arena's marks, not TankMarks' demonstration
        }

        void OnDisable()
        {
            if (view != null && _subscribed) { view.Stepped -= OnStepped; _subscribed = false; }
            if (player != null && ReferenceEquals(player.MoveFilter, _filter)) player.MoveFilter = null;
            ReleaseHold();
            CoolLook();
            if (_s != null && _world != null && view != null && ReferenceEquals(view.World, _world)) _s.Close();   // its creatures, its plants and the tower leave the tank
            _s = null; _stage = null; _world = null; _playerId = 0;
            if (combatCamera != null) combatCamera.Offset = Vector3.zero;
            Kill(_gl); Kill(_glInvert); Kill(_glBleach); _gl = _glInvert = _glBleach = null;
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        void ReleaseHold()
        {
            if (_holding && view != null) view.paused = _wasPaused;
            _holding = false;
        }

        // The session is made when the tank has a world and the hand a creature; made again if either is replaced (TankView.Restart).
        bool EnsureSession()
        {
            if (view == null || player == null) return false;
            var w = view.World;
            if (w == null) return false;
            if (!ReferenceEquals(w, _world))
            {
                _world = w;
                _stage = new WorldStage(w, view.Data != null ? view.Data.Keys : null);
                if (noBitesOfItsOwn) _stage.NoBitesOfItsOwn();
                _s = new CombatSession(_stage, seed);
                _s.Hit += OnHit;
                _playerId = 0; _applied.Clear(); _lookK = -1f; _lookSpecies = -1;
                if (cameraRig != null) cameraRig.mode = TankCameraMode.Combat;
            }
            int slot = player.Slot;
            if (slot < 0) return false;
            if (w.R.Id[slot] != _playerId)
            {
                _playerId = w.R.Id[slot];
                _stage.TakeInHand(slot, playerLength);
                _stage.KeepOnFloor(slot);
                var r = w.R;
                _s.P.Reset(r.X[slot], r.Y[slot], w.BodyLength(slot), Math.Cos(r.Ang[slot]), Math.Sin(r.Ang[slot]));
                _applied.Clear();   // start the fight round the new player
            }
            return true;
        }

        void Wanted(List<int> into)
        {
            into.Clear();
            var all = Patterns.All;
            int first = Mathf.Clamp((int)pattern, 0, all.Length - 1);
            into.Add(first);
            for (int i = 0; i < stack.Count && into.Count < CombatSession.MaxStack; i++)
            {
                int p = Mathf.Clamp((int)stack[i], 0, all.Length - 1);
                if (!into.Contains(p)) into.Add(p);
            }
        }

        static bool Same(List<int> a, List<int> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        void ApplyRack()
        {
            _s.Move = chase;
            _s.Pace = pace == CombatPace.Maw ? CombatSession.MawPace : pace == CombatPace.Fast ? CombatSession.FastPace : CombatSession.ClipPace;
            _s.Player.MaxHealth = health; _s.RestartOnFall = health > 0;
            _impact.ReducedMotion = reducedMotion;
            Wanted(_want);
            if (Same(_want, _applied) && _appliedSize == size && _appliedHealth == health && _appliedTowerAlways == towerAlways) return;
            CoolLook();
            _s.Size = CombatSession.Sizes[(int)size];
            _s.TowerAlways = towerAlways;
            _s.Start(_want);
            _applied.Clear(); _applied.AddRange(_want); _appliedSize = size; _appliedHealth = health; _appliedTowerAlways = towerAlways;
            _note = "";
            var all = Patterns.All;
            for (int i = 0; i < _want.Count; i++)
            {
                var d = all[_want[i]];
                bool playing = false;
                for (int k = 0; k < _s.Act.Count; k++) if (ReferenceEquals(_s.Act[k].Def, d)) playing = true;
                if (playing) continue;
                _note += (_note.Length > 0 ? "\n" : "") + (d.Make == null ? d.Name + " is not ported. It needs " + d.Needs + "." : d.Name + ": the tank has no species '" + d.SpeciesKey + "'.");
            }
            int ps = player.Slot;
            if (ps >= 0 && view.Data != null)
            {
                string mine = view.Data.Keys[_world.R.Species[ps]];
                for (int k = 0; k < _s.Act.Count; k++)
                    if (_s.Act[k].Def.Id == "rage" && _s.Act[k].Def.SpeciesKey == mine)
                        _note += (_note.Length > 0 ? "\n" : "") + "The player is a " + _s.Act[k].Def.Who + " too: the Rage recolours the whole species, the player with it. Give TankPlayer another species.";
            }
            if (_note.Length > 0) Debug.LogWarning("CombatArena: " + _note, this);
        }

        // ---- the tick: straight after every step of the tank ----

        void OnStepped(double dt)
        {
            if (_s == null || _stage == null || player == null || !isActiveAndEnabled) return;
            var w = view.World;
            if (!ReferenceEquals(w, _world)) return;
            int s = player.Slot;
            if (s < 0 || w.R.Id[s] != _playerId) return;
            try
            {
                _stage.KeepOnFloor(s);
                var r = w.R;
                _s.ReadPlayer(r.X[s], r.Y[s], w.BodyLength(s), Math.Cos(r.Ang[s]), Math.Sin(r.Ang[s]), dt);
                _s.Tick(dt, _lunge);
            }
            catch (Exception e)
            {
                // a fault in a pattern must not stop the tank (TankView would take it for its own and stop stepping): the arena stands down
                Debug.LogException(e, this);
                Debug.LogError("CombatArena: the fight stopped on an error and the arena has switched itself off. The tank runs on.", this);
                enabled = false;
            }
        }

        void OnHit(HitInfo h) { _impact.Start(h.Ax, h.Ay, h.Seed); }

        // the hand's direction, before it reaches the creature: the autopilot, the arena's edge, the lunge's root
        void FilterMove(ref double dx, ref double dy)
        {
            if (_s == null || !isActiveAndEnabled) return;
            if (dx != 0 || dy != 0) autopilot = false;   // as the page: touch the keys and the Maw is yours
            double dt = view != null && !view.paused ? Math.Min(0.05, Time.deltaTime) * view.pace : 0.0;
            _s.Steer(autopilot, dt, ref dx, ref dy);
        }

        // ---- per frame ----

        void Update()
        {
            if (!Application.isPlaying) return;
            if (!EnsureSession()) return;
            ApplyRack();
            ReadKeys();

            // the impact runs on real time, through the stop
            bool hold = _impact.Advance(Mathf.Min(0.05f, Time.unscaledDeltaTime));
            if (hold && !_holding) { _wasPaused = view.paused; view.paused = true; _holding = true; }
            else if (!hold && _holding) ReleaseHold();

            if (cameraRig != null) { cameraRig.arena = (float)_s.Arena; cameraRig.far = farView; }
            DrawMarks();
            ShowTower();
            ShowPlants();
            ShowHeat();
            MoveCamera();
        }

        // ---- the tower and the plants: made when a fight first needs them ----

        void ShowTower()
        {
            if (!_s.TowerUp) return;
            if (_tower == null)
            {
                _tower = GetComponent<CombatTower>();
                if (_tower == null) _tower = gameObject.AddComponent<CombatTower>();
                _tower.view = view; _tower.marks = marks;
                if (_tower.shader == null) _tower.shader = towerShader;
            }
            _tower.body = towerBody;
            _tower.Show(_s);
        }

        void ShowPlants()
        {
            if (_flora == null)
            {
                if (_s.Plants.Count == 0) return;
                _flora = GetComponent<CombatFlora>();
                if (_flora == null) _flora = gameObject.AddComponent<CombatFlora>();
                _flora.view = view;
                if (_flora.floraJson == null) _flora.floraJson = floraJson;
                if (_flora.linesShader == null) _flora.linesShader = floraLinesShader;
                if (_flora.tubesShader == null) _flora.tubesShader = floraTubesShader;
                if (_flora.groundShader == null) _flora.groundShader = floraGroundShader;
            }
            _flora.alpha = floraAlpha;
            if (_flora.cullCamera == null && cameraRig != null) _flora.cullCamera = cameraRig.GetComponent<Camera>();
            _flora.Show(_s);
        }

        // ---- moving the whole arena on by a known amount of its own time, in one call ----

        /// <summary>
        /// Play mode: step the tank `seconds` of its own time now (60 steps a second, each a sixtieth), with everything a frame
        /// would do round each step: the autopilot's (or the last) hand on the player, the patterns' ticks, the impact's clock. A
        /// hitstop does not hold it. The same call from the same state gives the same fight: nothing in it reads the wall clock.
        /// What is on screen changes with the next frame (the camera looks straight at where it should then, not eased); a still
        /// asked for after this shows it. Returns the steps taken (0: not playing, or the arena is not ready yet).
        /// </summary>
        public int Advance(double seconds)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || view == null || player == null) return 0;
            if (!EnsureSession()) return 0;
            ApplyRack();
            ReleaseHold();
            if (_beforeStep == null) _beforeStep = BeforeStep;
            int n = Mathf.Max(1, Mathf.RoundToInt((float)(seconds * 60.0)));
            int done = view.StepNow(n, _beforeStep);
            // the camera: where it should be, at once
            if (cameraRig != null) cameraRig.Snap();
            double lx, ly; Lean(out lx, out ly); _leanX = lx; _leanY = ly;
            return done;
        }

        // before each step of an Advance: what Update, ReadKeys and FilterMove do before a frame's steps
        void BeforeStep()
        {
            const double dt = 1.0 / 60.0;
            double dx = 0, dy = 0;
            _s.Steer(autopilot, dt, ref dx, ref dy);
            double l = Math.Sqrt(dx * dx + dy * dy);
            if (l > 1.0) { dx /= l; dy /= l; l = 1.0; }
            var hand = player.Player;
            hand.X = dx; hand.Y = dy; hand.Keep = player.keepsHunting; hand.Active = l > 0.05 || !player.freeWhenIdle;
            _lunge = false;
            AutoLunge();
            _impact.Advance(dt);
        }

        void ReadKeys()
        {
            int digit = -1;
#if FORGE_INPUT_SYSTEM
            var kb = Keyboard.current; var pad = Gamepad.current;
            _lunge = (kb != null && kb.spaceKey.isPressed) || (pad != null && pad.buttonSouth.isPressed);
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) digit = 0; else if (kb.digit2Key.wasPressedThisFrame) digit = 1; else if (kb.digit3Key.wasPressedThisFrame) digit = 2;
                else if (kb.digit4Key.wasPressedThisFrame) digit = 3; else if (kb.digit5Key.wasPressedThisFrame) digit = 4; else if (kb.digit6Key.wasPressedThisFrame) digit = 5;
                else if (kb.digit7Key.wasPressedThisFrame) digit = 6; else if (kb.digit8Key.wasPressedThisFrame) digit = 7; else if (kb.digit9Key.wasPressedThisFrame) digit = 8;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            _lunge = Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.JoystickButton0);
            for (int i = 0; i < 9; i++) if (Input.GetKeyDown(KeyCode.Alpha1 + i)) digit = i;
#endif
            if (digit >= 0 && Patterns.All[digit].Ported) { pattern = (CombatPattern)digit; stack.Clear(); }
            AutoLunge();
        }

        // LungeOnce: hold the lunge until the coil is full, then let go
        void AutoLunge()
        {
            if (!_autoLunge) return;
            var pl = _s.Player;
            if ((pl.State == LungeState.Coil && pl.Charge >= 1.0) || (pl.State != LungeState.Coil && pl.State != LungeState.Walk)) _autoLunge = false;   // full: let go
            else _lunge = true;
        }

        static MarkColor ColorOf(MarkTint t, bool hatch)
        {
            switch (t)
            {
                case MarkTint.Amber: return hatch ? MarkColor.AmberFaint : MarkColor.Amber;
                case MarkTint.Red: return hatch ? MarkColor.RedFaint : MarkColor.Red;
                default: return MarkColor.Ink;
            }
        }

        // The session's marks stand until the next tick (through a hitstop); TankMarks forgets its own every frame.
        void DrawMarks()
        {
            if (marks == null || !marks.isActiveAndEnabled) return;
            // every command as the page's own lines (MarkList.Expand: what the golden tests count against the page's buffers), each end
            // at its height above the floor
            if (_drawLine == null) _drawLine = DrawLine;
            _s.Marks.Expand(_drawLine);
            // the arena's edge (the page's stillMarks): 1.25 arenas, dashed ink
            marks.Ring(MarkColor.Ink, _s.Centre, _s.Centre, _s.Arena * CombatSession.EdgeOfArena, true);
        }

        void DrawLine(MarkTint tint, bool faint, double x0, double y0, double h0, double x1, double y1, double h1)
        {
            marks.Seg3(ColorOf(tint, faint), x0, y0, h0, x1, y1, h1);
        }

        // ---- a look that changes with a creature's state: cold steel when fed, through amber, to its own red at full rage ----

        static readonly string[] Cold = { "#3b4a5e", "#1f2733", "#86a8cc", "#9db3c9", "#49e6e9" }, Warm = { "#a06a26", "#4e3a5e", "#f2b866", "#e8b04a", "#49e6e9" };
        [NonSerialized] readonly string[] _mixed = new string[5];

        static string Mix(string a, string b, float k)
        {
            Color p, q;
            if (!ColorUtility.TryParseHtmlString(a, out p) || !ColorUtility.TryParseHtmlString(b, out q)) return a;
            return "#" + ColorUtility.ToHtmlStringRGB(new Color(p.r + (q.r - p.r) * k, p.g + (q.g - p.g) * k, p.b + (q.b - p.b) * k));
        }

        void ShowHeat()
        {
            PatternRunner hot = null;
            for (int i = 0; i < _s.Act.Count; i++) if (!double.IsNaN(_s.Act[i].Heat)) { hot = _s.Act[i]; break; }
            if (hot == null || view.Data == null || view.database == null) { CoolLook(); return; }
            int sp = view.Data.IndexOf(hot.Def.SpeciesKey);
            if (sp < 0) return;
            float k = Mathf.Clamp01((float)hot.Heat);
            if (sp == _lookSpecies && Mathf.Abs(k - _lookK) < 0.012f) return;
            var lookDef = view.database.Look(hot.Def.SpeciesKey);
            var look = lookDef != null ? lookDef.data : null;
            if (look == null || look.colors == null || look.colors.Length < 5) return;
            for (int i = 0; i < 5; i++) _mixed[i] = k < 0.5f ? Mix(Cold[i], Warm[i], k * 2f) : Mix(Warm[i], look.colors[i], k * 2f - 1f);
            if (view.OverrideLook(sp, _mixed, 0.15f + 0.75f * k * k)) { _lookK = k; _lookSpecies = sp; }
        }

        void CoolLook()
        {
            if (_lookSpecies >= 0 && view != null) view.OverrideLook(_lookSpecies, null, -1f);
            _lookSpecies = -1; _lookK = -1f;
        }

        // ---- the camera: knocked away from a blow, and leant toward what is after the player ----

        void MoveCamera()
        {
            if (combatCamera == null) return;
            double kx, ky; _impact.Knock(_s.U0, out kx, out ky);
            double lx, ly; Lean(out lx, out ly);
            double k = Math.Min(1.0, Math.Min(0.05, Time.unscaledDeltaTime) * 3.0);
            _leanX += (lx - _leanX) * k; _leanY += (ly - _leanY) * k;
            combatCamera.Offset = view.WorldDirFromTank(_leanX + kx, _leanY + ky, 0.0) * view.WorldScale;
        }

        // where the camera leans to: 0.4 of the way from the player to what is after it, at most 0.22 of the view
        void Lean(out double lx, out double ly)
        {
            lx = 0; ly = 0;
            if (!leanToAttacker || farView || _s == null || _s.Act.Count == 0) return;
            var b = _s.Act[0].B;
            if (b == null || b.Hidden || b.Dead) return;
            lx = b.X - _s.P.X; ly = b.Y - _s.P.Y;
            double d = Math.Sqrt(lx * lx + ly * ly), most = _s.Arena * 1.8 * 0.22 / 0.4;
            if (d > most) { lx *= most / d; ly *= most / d; }
            lx *= 0.4; ly *= 0.4;
        }

        // ---- the readout and the impact's frames (IMGUI) ----

        static readonly Color Ink = new Color(0.925f, 0.91f, 0.87f), Ink2 = new Color(0.55f, 0.54f, 0.5f), Amber = new Color(0.91f, 0.69f, 0.29f), Red = new Color(1f, 0.3f, 0.37f);

        void Styles()
        {
            if (_label != null) return;
            _label = new GUIStyle(GUI.skin.label) { fontSize = 12, richText = true, wordWrap = true };
            _label.normal.textColor = Ink2;
            _title = new GUIStyle(_label) { fontSize = 17, wordWrap = false };
            _title.normal.textColor = Ink;
            _big = new GUIStyle(_label) { fontSize = 30, wordWrap = false };
            _big.normal.textColor = Amber;
            _state = new GUIStyle(_label) { fontSize = 14, wordWrap = false, alignment = TextAnchor.UpperRight };
        }

        bool Gl()
        {
            if (_gl != null) return true;
            var sh = Shader.Find("Hidden/Internal-Colored");
            if (sh == null) return false;
            _gl = Plain(sh, UnityEngine.Rendering.BlendMode.SrcAlpha, UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _glInvert = Plain(sh, UnityEngine.Rendering.BlendMode.OneMinusDstColor, UnityEngine.Rendering.BlendMode.Zero);     // white drawn so is the negative of what is there
            _glBleach = Plain(sh, UnityEngine.Rendering.BlendMode.DstColor, UnityEngine.Rendering.BlendMode.One);              // what is there, and as much again
            return true;
        }

        static Material Plain(Shader sh, UnityEngine.Rendering.BlendMode src, UnityEngine.Rendering.BlendMode dst)
        {
            var m = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            m.SetFloat("_SrcBlend", (float)src); m.SetFloat("_DstBlend", (float)dst);
            m.SetFloat("_Cull", 0f); m.SetFloat("_ZWrite", 0f); m.SetFloat("_ZTest", 8f);   // CullMode.Off, CompareFunction.Always
            return m;
        }

        static void Quad(float x0, float y0, float x1, float y1, float w, Color c)
        {
            float dx = x1 - x0, dy = y1 - y0, l = Mathf.Sqrt(dx * dx + dy * dy);
            if (l < 1e-4f) return;
            float nx = -dy / l * w * 0.5f, ny = dx / l * w * 0.5f;
            GL.Color(c);
            GL.Vertex3(x0 + nx, y0 + ny, 0); GL.Vertex3(x1 + nx, y1 + ny, 0); GL.Vertex3(x1 - nx, y1 - ny, 0); GL.Vertex3(x0 - nx, y0 - ny, 0);
        }

        static void Box(float x, float y, float w, float h, Color c)
        {
            GL.Color(c);
            GL.Vertex3(x, y, 0); GL.Vertex3(x + w, y, 0); GL.Vertex3(x + w, y + h, 0); GL.Vertex3(x, y + h, 0);
        }

        // Where the player is on screen (GUI space: y down), and the tank's (ax, ay) as a direction there.
        bool PlayerOnScreen(out Vector2 at, out Vector2 dir)
        {
            at = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f); dir = new Vector2(1f, 0f);
            Camera cam = cameraRig != null ? cameraRig.GetComponent<Camera>() : Camera.main;
            if (cam == null || _s == null || view == null || view.World == null) return false;
            double z = 0.9 * view.TankDepth;
            Vector3 a = cam.WorldToScreenPoint(view.WorldFromTank(_s.P.X, _s.P.Y, z));
            Vector3 b = cam.WorldToScreenPoint(view.WorldFromTank(_s.P.X + _impact.Ax * _s.P.Len, _s.P.Y + _impact.Ay * _s.P.Len, z));
            at = new Vector2(a.x, Screen.height - a.y);
            Vector2 d = new Vector2(b.x - a.x, -(b.y - a.y));
            float l = Mathf.Sqrt(d.x * d.x + d.y * d.y);
            if (l > 1e-3f) dir = new Vector2(d.x / l, d.y / l);
            return a.z > 0f;
        }

        void DrawImpact()
        {
            if (!Gl()) return;
            float W = Screen.width, H = Screen.height; double t = _impact.T;
            int frame = _impact.Frame;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, W, H, 0);
            // the two impact frames: a hard negative, then a bleached frame
            if (frame == 1) { _glInvert.SetPass(0); GL.Begin(GL.QUADS); Box(0, 0, W, H, Color.white); GL.End(); }
            else if (frame == 2) { _glBleach.SetPass(0); GL.Begin(GL.QUADS); Box(0, 0, W, H, new Color(0.8f, 0.8f, 0.8f, 1f)); GL.End(); }
            _gl.SetPass(0);
            GL.Begin(GL.QUADS);
            if (_impact.LinesOn)
            {
                Vector2 at, dir; PlayerOnScreen(out at, out dir);
                float k = (float)(t / ImpactState.LinesEnd), R0 = Mathf.Max(W, H) * 0.75f, px = Mathf.Max(1f, H / 800f);
                float back = Mathf.Atan2(-dir.y, -dir.x);   // the side the blow came from
                Color c = t < 0.1 ? (t < 0.05 ? new Color(0.04f, 0.04f, 0.04f, 0.95f) : new Color(1f, 1f, 1f, 0.9f)) : new Color(1f, 0.3f, 0.37f, 0.75f * (1f - k));
                for (int i = 0; i < ImpactState.Lines; i++)
                {
                    double ang, near, far, f; _impact.Line(i, out ang, out near, out far, out f);
                    float a = back + (float)ang, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    float lw = (t < 0.1 ? 1.6f + 2.4f * (float)f : 1f + 1.2f * (float)f) * px;
                    Quad(at.x + ca * (float)near * R0, at.y + sa * (float)near * R0, at.x + ca * (float)far * R0, at.y + sa * (float)far * R0, lw, c);
                }
                // a ring bursting off the player
                float rr = (14f + 140f * Mathf.Sqrt(k)) * px, rw = (2f * (1f - k) + 0.5f) * px; Color rc = new Color(1f, 1f, 1f, 0.9f * (1f - k));
                for (int i = 0; i < 48; i++)
                {
                    float a0 = i / 48f * Mathf.PI * 2f, a1 = (i + 1) / 48f * Mathf.PI * 2f;
                    Quad(at.x + Mathf.Cos(a0) * rr, at.y + Mathf.Sin(a0) * rr, at.x + Mathf.Cos(a1) * rr, at.y + Mathf.Sin(a1) * rr, rw, rc);
                }
                // a cracked star at the point of the blow
                if (t < 0.18)
                {
                    Color sc = t < 0.05 ? new Color(0.04f, 0.04f, 0.04f, 1f) : Red;
                    float hx = at.x + Mathf.Cos(back) * 16f * px, hy = at.y + Mathf.Sin(back) * 16f * px;
                    for (int i = 0; i < 7; i++)
                    {
                        float a = back + Mathf.PI + (i - 3) * 0.42f, l = (26f + 18f * ((i * 5) % 3)) * px;
                        Quad(hx, hy, hx - Mathf.Cos(a) * l, hy - Mathf.Sin(a) * l, 2f * px, sc);
                    }
                }
            }
            // the red frame round the screen: there at the blow, fading
            float e = (float)_impact.Edge;
            if (e > 0f)
            {
                Color ec = new Color(1f, 0.3f, 0.37f, e); float b = Mathf.Max(3f, H / 270f);
                Box(0, 0, W, b, ec); Box(0, H - b, W, b, ec); Box(0, 0, b, H, ec); Box(W - b, 0, b, H, ec);
                Color g0 = new Color(1f, 0.3f, 0.37f, 0.35f * e), g1 = new Color(1f, 0.3f, 0.37f, 0f); float gw = H * 0.11f;
                GL.Color(g0); GL.Vertex3(0, 0, 0); GL.Vertex3(W, 0, 0); GL.Color(g1); GL.Vertex3(W, gw, 0); GL.Vertex3(0, gw, 0);
                GL.Color(g0); GL.Vertex3(0, H, 0); GL.Vertex3(W, H, 0); GL.Color(g1); GL.Vertex3(W, H - gw, 0); GL.Vertex3(0, H - gw, 0);
                GL.Color(g0); GL.Vertex3(0, 0, 0); GL.Vertex3(0, H, 0); GL.Color(g1); GL.Vertex3(gw, H, 0); GL.Vertex3(gw, 0, 0);
                GL.Color(g0); GL.Vertex3(W, 0, 0); GL.Vertex3(W, H, 0); GL.Color(g1); GL.Vertex3(W - gw, H, 0); GL.Vertex3(W - gw, 0, 0);
            }
            GL.End();
            GL.PopMatrix();
        }

        void OnGUI()
        {
            if (!Application.isPlaying || _s == null) return;
            if (Event.current.type != EventType.Repaint) return;
            if (_impact.T < 0.5) DrawImpact();
            if (!hud) return;
            Styles();
            float k = hudScale * Mathf.Max(1f, Screen.height / 800f);
            _label.fontSize = Mathf.RoundToInt(12 * k); _title.fontSize = Mathf.RoundToInt(17 * k); _big.fontSize = Mathf.RoundToInt(30 * k); _state.fontSize = Mathf.RoundToInt(14 * k);
            float x = 16 * k, y = 12 * k, w = Mathf.Min(360 * k, Screen.width * 0.42f);
            var all = Patterns.All; var pl = _s.Player;

            // the plate: number, who, name, rule, counter
            string names = "", who = ""; PatternDef last = null;
            for (int i = 0; i < _s.Act.Count; i++) { var d = _s.Act[i].Def; names += (i > 0 ? " + " : "") + d.Name.ToUpperInvariant(); who += (i > 0 ? " + " : "") + d.Who; last = d; }
            int first = _s.Act.Count > 0 ? _s.Act[0].Def.Number : (int)pattern + 1;
            GUI.Label(new Rect(x, y, 80 * k, 40 * k), first.ToString("00"), _big);
            _label.normal.textColor = Ink2;
            GUI.Label(new Rect(x + 56 * k, y + 16 * k, w, 20 * k), "/ " + all.Length + "   " + who.ToUpperInvariant() + (size != CombatSize.X1 ? "  ·  " + CombatSession.Sizes[(int)size].ToString(System.Globalization.CultureInfo.InvariantCulture) + "×" : ""), _label);
            y += 42 * k;
            GUI.Label(new Rect(x, y, Screen.width * 0.7f, 24 * k), names.Length > 0 ? names : all[Mathf.Clamp((int)pattern, 0, all.Length - 1)].Name.ToUpperInvariant(), _title);
            y += 26 * k;
            if (last != null)
            {
                string rule = (_s.Act.Count > 1 ? "<b>" + last.Name + "</b> " : "") + last.Rule(_s.Secs);
                float h = _label.CalcHeight(new GUIContent(rule), w);
                GUI.Label(new Rect(x, y, w, h), rule, _label); y += h + 4 * k;
                string counter = "<b>Counter</b> " + last.Counter;
                h = _label.CalcHeight(new GUIContent(counter), w);
                GUI.Label(new Rect(x, y, w, h), counter, _label); y += h + 4 * k;
            }
            if (_note.Length > 0)
            {
                _label.normal.textColor = Amber;
                float h = _label.CalcHeight(new GUIContent(_note), w);
                GUI.Label(new Rect(x, y, w, h), _note, _label); y += h + 4 * k;
                _label.normal.textColor = Ink2;
            }
            // the rack, in a line
            string lunge = pl.State == LungeState.Coil ? "coil " + Mathf.RoundToInt((float)pl.Charge * 100f) + "%" : pl.State != LungeState.Walk ? pl.State.ToString().ToLowerInvariant() : pl.CoolT > 0 ? "ready in " + pl.CoolT.ToString("0.0") : "ready";
            string rack = "Chase <b>" + Chase.Of(chase).Name + "</b>   Pace <b>" + pace + "</b>   Maw <b>" + (autopilot ? "Auto" : "Mine") + "</b>   Lunge <b>" + lunge + "</b>" + (reducedMotion ? "   Reduced motion" : "");
            GUI.Label(new Rect(x, Screen.height - 46 * k, Screen.width - 2 * x, 20 * k), rack, _label);
            GUI.Label(new Rect(x, Screen.height - 26 * k, Screen.width - 2 * x, 20 * k), "WASD / stick: walk    Space / south button: hold to coil, let go to lunge    1-9: pattern    Forge > Combat: the rest", _label);

            // the readout: hits, clean, health, what it is doing
            float rx = Screen.width - 16 * k - 260 * k; y = 12 * k;
            _state.normal.textColor = Ink;
            string pips = "";
            for (int i = 0; i < pl.MaxHealth; i++) pips += i < pl.Health ? "■" : "□";
            GUI.Label(new Rect(rx, y, 260 * k, 22 * k), "HITS <b>" + pl.Hits + "</b>    CLEAN <b>" + Mathf.FloorToInt((float)pl.Clean) + "</b> s", _state); y += 22 * k;
            if (pl.MaxHealth > 0) { GUI.Label(new Rect(rx, y, 260 * k, 22 * k), "HEALTH " + pips + (pl.Falls > 0 ? "   falls " + pl.Falls : ""), _state); y += 22 * k; }
            _state.normal.textColor = _s.Tone == "hurt" ? Red : _s.Tone == "tell" ? Amber : Ink2;
            GUI.Label(new Rect(rx - 200 * k, y, 460 * k, 22 * k), _s.Say.Length > 0 ? _s.Say.ToUpperInvariant() : " ", _state); y += 22 * k;
            for (int i = 0; i < _s.Act.Count; i++)
            {
                var a = _s.Act[i]; PhaseKind kind = a.Kind;
                _state.normal.textColor = kind == PhaseKind.Strike ? Red : kind == PhaseKind.Tell || kind == PhaseKind.WindUp ? Amber : Ink2;
                GUI.Label(new Rect(rx - 200 * k, y, 460 * k, 22 * k), a.Def.Name + ": " + Words(kind) + " (" + a.Phase.Id + (a.Phase.Duration > 0 ? " " + a.T.ToString("0.0") + " / " + a.Phase.Duration.ToString("0.0#") : "") + ")", _state);
                y += 20 * k;
            }
        }

        static string Words(PhaseKind k)
        {
            switch (k)
            {
                case PhaseKind.Tell: return "tell";
                case PhaseKind.WindUp: return "wind-up";
                case PhaseKind.Strike: return "strike";
                case PhaseKind.Recover: return "recover";
                default: return "idle";
            }
        }
    }
}
