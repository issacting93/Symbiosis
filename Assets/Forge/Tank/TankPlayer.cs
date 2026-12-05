// Forge.Tank: a hand on one creature — WASD / the arrow keys / a gamepad's left stick steer it. A stand-in for the Maw, so the
// combat prototype has something to drive: the simulation's own "steered" creature (CreatureFlags.Steer, the web's f.steer), which
// goes where it is sent and bites what it meets.
//
// It is the tank's IHost (TankView.Host): World.Step asks it once at the start of each step (Sync) and it writes the hand into the
// creature's row. Everything else is answered as an empty tank answers (NoHost). When the game has a host of its own, call
// Player.Sync from that host's Sync instead.
//
// Up on the stick is up the screen: the direction is taken from the camera, flattened onto the tank's plane.
using System;
using Forge.Sim;
using UnityEngine;
#if FORGE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Forge.Tank
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Forge/Tank Player")]
    public sealed class TankPlayer : MonoBehaviour
    {
        public TankView view;
        [Tooltip("The camera the stick's directions are read against. Empty: Camera.main.")]
        public Camera controlCamera;
        [Tooltip("The species steered: one already in the tank, or a new one put in the middle when there is none.")]
        public string speciesKey = "hunter";
        [Tooltip("Still hunts on its own while steered (CreatureFlags.Keep: a looser hand). Off: it goes only where it is sent.")]
        public bool keepsHunting = false;
        [Tooltip("With no input it is let go and swims as its species does. Off: it holds still.")]
        public bool freeWhenIdle = false;
        [Tooltip("Draw the ring the combat page draws round the Maw (a dashed ink circle, 0.22 body lengths), when the scene has a TankMarks.")]
        public bool ring = true;
        public TankMarks marks;

        /// <summary>The hand: NoHost, but for Sync.</summary>
        public sealed class Hand : NoHost
        {
            public int Slot = -1;
            public uint Id;
            public double X, Y;
            public bool Active, Keep;

            public override void Sync(World world)
            {
                if (!world.IsAlive(Slot, Id)) return;
                var r = world.R;
                if (Active)
                {
                    r.Cf[Slot] |= CreatureFlags.Steer;
                    if (Keep) r.Cf[Slot] |= CreatureFlags.Keep; else r.Cf[Slot] &= ~CreatureFlags.Keep;
                    r.SteerX[Slot] = X; r.SteerY[Slot] = Y;
                }
                else r.Cf[Slot] &= ~(CreatureFlags.Steer | CreatureFlags.Keep);
            }
        }

        /// <summary>The hand's direction in the tank's plane (length at most 1; (0, 0): no input), for whoever may change it before it is used.</summary>
        public delegate void MoveFilterFn(ref double dx, ref double dy);
        /// <summary>
        /// Asked every frame with what the stick says, before it reaches the creature: an autopilot walks it when the hand is idle,
        /// an arena turns it back at its edge, a lunge roots it. Null: the stick as it is.
        /// </summary>
        [NonSerialized] public MoveFilterFn MoveFilter;

        [NonSerialized] readonly Hand _hand = new Hand();

        public Hand Player { get { return _hand; } }
        /// <summary>The steered creature's slot in the TankView's world, or -1.</summary>
        public int Slot { get { return view != null && view.World != null && view.World.IsAlive(_hand.Slot, _hand.Id) ? _hand.Slot : -1; } }
        /// <summary>The stick this frame, in the tank's plane (length at most 1).</summary>
        public Vector2 Move { get { return new Vector2((float)_hand.X, (float)_hand.Y); } }

        void OnEnable()
        {
            if (view == null) view = FindAnyObjectByType<TankView>();
            if (marks == null) marks = FindAnyObjectByType<TankMarks>();
            if (view != null && view.Host == null) view.Host = _hand;
        }

        void OnDisable()
        {
            if (view == null) return;
            var w = view.World;
            if (w != null && w.IsAlive(_hand.Slot, _hand.Id)) w.R.Cf[_hand.Slot] &= ~(CreatureFlags.Steer | CreatureFlags.Keep);
            if (ReferenceEquals(view.Host, _hand)) view.Host = null;
            _hand.Slot = -1; _hand.Id = 0;
        }

        /// <summary>Take this creature in hand.</summary>
        public void Take(int slot)
        {
            var w = view != null ? view.World : null;
            if (w == null || slot < 0 || slot >= w.R.Count) return;
            if (w.IsAlive(_hand.Slot, _hand.Id)) w.R.Cf[_hand.Slot] &= ~(CreatureFlags.Steer | CreatureFlags.Keep);
            _hand.Slot = slot; _hand.Id = w.R.Id[slot];
            w.R.DarkRoll[slot] = 1.0;   // never a shadow fish: the one you steer is lit (the combat page does the same for its own)
        }

        void Update()
        {
            if (view == null) return;
            var w = view.World;
            if (w == null) return;
            if (view.Host == null) view.Host = _hand;

            // between steps: find the creature, or put one in
            if (!w.IsAlive(_hand.Slot, _hand.Id))
            {
                _hand.Slot = -1;
                int sp = view.Data.IndexOf(speciesKey);
                if (sp < 0) sp = 0;
                int found = -1;
                for (int p = 0; p < w.N; p++) { int s = w.Ord[p]; if (w.R.Species[s] == sp && (w.R.Skip[s] & SkipBits.Dead) == 0) { found = s; break; } }
                if (found < 0) found = w.Spawn(sp, w.Config.W * 0.5, w.Config.H * 0.5, 0.5);
                Take(found);
            }

            // the stick
            float ix = 0f, iy = 0f;
            ReadInput(ref ix, ref iy);
            float len = Mathf.Sqrt(ix * ix + iy * iy);
            if (len > 1f) { ix /= len; iy /= len; len = 1f; }
            double dx = 0, dy = 0;
            if (len > 0.05f)
            {
                var cam = controlCamera != null ? controlCamera : Camera.main;
                Vector3 right = Vector3.right, fwd = Vector3.forward;
                if (cam != null)
                {
                    Vector3 up = view.transform.up;
                    right = Vector3.ProjectOnPlane(cam.transform.right, up);
                    fwd = Vector3.ProjectOnPlane(cam.transform.forward, up);
                    if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(cam.transform.up, up);   // looking straight down
                    right = right.normalized; fwd = fwd.normalized;
                }
                view.TankDirFromWorld(right * ix + fwd * iy, out dx, out dy);
            }
            if (MoveFilter != null)
            {
                MoveFilter(ref dx, ref dy);
                double fl = Math.Sqrt(dx * dx + dy * dy);
                if (fl > 1.0) { dx /= fl; dy /= fl; fl = 1.0; }
                len = (float)fl;
            }
            _hand.X = dx; _hand.Y = dy;
            _hand.Keep = keepsHunting;
            _hand.Active = len > 0.05f || !freeWhenIdle;

            if (ring && marks != null && marks.isActiveAndEnabled)
            {
                var r = w.R; int s = _hand.Slot;
                marks.Arc(MarkColor.Ink, r.X[s], r.Y[s], w.BodyLength(s) * 0.22, 0.0, Math.PI * 2.0, true);
            }
        }

        static void ReadInput(ref float x, ref float y)
        {
#if FORGE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) y -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) y += 1f;
            }
            var pad = Gamepad.current;
            if (pad != null)
            {
                Vector2 v = pad.leftStick.ReadValue();
                x += v.x; y += v.y;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            x = Input.GetAxisRaw("Horizontal");
            y = Input.GetAxisRaw("Vertical");
#endif
        }
    }
}
