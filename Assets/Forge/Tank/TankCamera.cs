// Forge.Tank: the camera over a TankView. Put it on the Camera.
//
//   Tank    the tank page's view (Cybernetic Ecology.html updateCamera / ecology-render.js buildCamera): the whole tank framed,
//           looked at 45% of the way down, tilted 38 degrees off straight down, yaw 0, zoom 1; Orbit turns it slowly (0.06 rad/s).
//   Follow  the tank page's Follow: rides behind one creature, easing after it; nearer for a small one, quicker for a quick one.
//   Combat  the combat page's view (games/the-maw/combat/index.html): tilt 34, yaw 0 (a direction on screen is a direction in the
//           tank), looking at the floor near the player, 1.8 arenas of the tank's plane in view (3.2 with Far).
//
// The web's camera, for a point c of the tank looked at from `dist` away:
//     eye = c + (sin yaw sin tilt, cos yaw sin tilt, -cos tilt) dist,   up = (-sin yaw, -cos yaw, -0.25),   fov 40 degrees
// re-expressed through TankView's map (web (x, y, z) -> (-x, -z, y)). It also tells the TankView how wide a line is: one CSS pixel
// at the depth looked at (the web's onePx).
using System;
using Forge.Sim;
using UnityEngine;

namespace Forge.Tank
{
    public enum TankCameraMode { Tank, Follow, Combat }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    [AddComponentMenu("Forge/Tank Camera")]
    public sealed class TankCamera : MonoBehaviour
    {
        public const float Fov = 40f;

        public TankView view;
        [Tooltip("Follow and Combat look at the player's creature when there is one.")]
        public TankPlayer player;
        public TankCameraMode mode = TankCameraMode.Tank;

        [Header("Tank and Follow (the tank page's sliders)")]
        [Tooltip("Degrees off straight down (the tank page: 38; its Top view: 0).")]
        [Range(0f, 72f)] public float tilt = 38f;
        [Range(-180f, 180f)] public float yaw = 0f;
        [Range(0.6f, 2.5f)] public float zoom = 1f;
        [Tooltip("Turn slowly round the tank (or the creature followed).")]
        public bool orbit = false;

        [Header("Combat (the combat page)")]
        [Range(0f, 72f)] public float combatTilt = 34f;
        [Tooltip("The arena's radius in tank units; the view shows 1.8 of them top to bottom (Far: 3.2). The web's is 150 x the Maw's length / 50.")]
        [Min(10f)] public float arena = 500f;
        public bool far = false;

        // the eased state (tank units, radians)
        [NonSerialized] double _tilt = double.NaN, _yaw = double.NaN, _yawT;
        [NonSerialized] double _fx, _fy, _fz, _fyaw, _ftilt = double.NaN, _fdist = double.NaN;
        [NonSerialized] bool _fHas;
        [NonSerialized] int _followSlot = -1;
        [NonSerialized] uint _followId;
        [NonSerialized] double _cx = double.NaN, _cy, _vis = 900.0;
        [NonSerialized] Camera _cam;

        /// <summary>Tank units from the eye to the point looked at, last frame.</summary>
        public double Distance { get; private set; }

        /// <summary>
        /// Combat: at the next LateUpdate look straight at where the camera should, with the view it should have, instead of easing
        /// there: for when the scene has been moved on by a jump of its own time (TankView.StepNow).
        /// </summary>
        public void Snap() { _cx = double.NaN; _snap = true; }
        [NonSerialized] bool _snap;

        /// <summary>Follow this creature (a slot of the TankView's world).</summary>
        public void Follow(int slot)
        {
            var w = view != null ? view.World : null;
            if (w == null || slot < 0 || slot >= w.R.Count) return;
            _followSlot = slot; _followId = w.R.Id[slot];
            mode = TankCameraMode.Follow;
        }

        /// <summary>Follow another creature, picked at random among those in the light (the tank page's "Follow another").</summary>
        public void FollowAnother()
        {
            PickFollow();
            mode = TankCameraMode.Follow;
        }

        void OnEnable()
        {
            _cam = GetComponent<Camera>();
            if (view == null) view = FindAnyObjectByType<TankView>();
            if (player == null) player = FindAnyObjectByType<TankPlayer>();
        }

        static double Ease(double v, double target, double k) { return double.IsNaN(v) ? target : v + (target - v) * k; }

        void PickFollow()
        {
            var w = view.World; var r = w.R;
            int was = _followSlot;
            _followSlot = -1;
            int n = w.N, seen = 0;
            // one pass, each lit creature (but the one followed till now) as likely as another
            for (int p = 0; p < n; p++)
            {
                int s = w.Ord[p];
                if (s == was || r.Fade[s] <= 0.5 || r.DarkRoll[s] < view.dark || (r.Skip[s] & SkipBits.Dead) != 0) continue;
                seen++;
                if (UnityEngine.Random.Range(0, seen) == 0) { _followSlot = s; _followId = r.Id[s]; }
            }
        }

        void LateUpdate()
        {
            if (view == null || _cam == null) return;
            var w = view.World;
            double TW = view.TankW, TH = view.TankH, TD = view.TankDepth;
            double dt = Math.Max(0.0, Math.Min(0.05, Time.deltaTime));
            const double DEG = Math.PI / 180.0;
            double tanHalf = Math.Tan(Fov * 0.5 * DEG), aspect = _cam.aspect > 0.01f ? _cam.aspect : 16.0 / 9.0;

            if (orbit) _yawT += dt * 0.06;
            double baseK = Math.Min(1.0, dt * 5.0);
            _tilt = Ease(_tilt, tilt * DEG, baseK);
            _yaw = Ease(_yaw, yaw * DEG + _yawT, baseK);

            double frameDist = Math.Max(TH / 2.0 / tanHalf, TW / 2.0 / (tanHalf * aspect)) * 1.08;
            double camTilt = _tilt, camYaw = _yaw, dist = frameDist / zoom;
            double cx = TW / 2.0, cy = TH / 2.0, cz = TD * 0.45;

            int playerSlot = player != null && player.isActiveAndEnabled ? player.Slot : -1;

            if (mode == TankCameraMode.Follow && w != null)
            {
                if (playerSlot >= 0) { _followSlot = playerSlot; _followId = w.R.Id[playerSlot]; }
                if (!w.IsAlive(_followSlot, _followId)) PickFollow();
                int f = _followSlot;
                if (f >= 0)
                {
                    var r = w.R;
                    double size = w.Config.Size, bl = w.BodyLength(f);
                    // further back than in proportion for a creature bigger than a koi, nearer for a smaller one
                    double sizeNorm = bl / Math.Max(1.0, size);
                    double goalDist = Math.Max(size * 0.9, size * 6.0 * Math.Pow(Math.Max(0.05, sizeNorm), 1.25)) / zoom;
                    // the camera tracks faster for a faster subject (in body lengths a second)
                    double relSpd = EcoMath.Hypot(r.Vx[f], r.Vy[f]) / Math.Max(1.0, bl);
                    double rate = Math.Min(6.0, Math.Max(1.4, relSpd * 1.1 + 1.3));
                    int q = (TankView.K >> 2) * 2;
                    double gx = r.Chain[f * TankView.K * 2 + q], gy = r.Chain[f * TankView.K * 2 + q + 1], gz = r.Z[f] * TD;
                    if (!_fHas) { _fx = gx; _fy = gy; _fz = gz; _fHas = true; }
                    double k = Math.Min(1.0, dt * rate);
                    _fx += (gx - _fx) * k; _fy += (gy - _fy) * k; _fz += (gz - _fz) * k;
                    // swing round to sit behind its heading
                    double want = Math.Atan2(-Math.Cos(r.Ang[f]), -Math.Sin(r.Ang[f]));
                    double dy = Math.Atan2(Math.Sin(want - _fyaw), Math.Cos(want - _fyaw));
                    _fyaw += dy * Math.Min(1.0, dt * rate * 0.5);
                    _ftilt = Ease(_ftilt, Math.Max(_tilt, 30.0 * DEG), k);
                    _fdist = Ease(_fdist, goalDist, k);
                    cx = _fx; cy = _fy; cz = _fz;
                    camYaw = _fyaw + yaw * DEG + _yawT; camTilt = _ftilt; dist = _fdist;
                }
            }
            else if (mode == TankCameraMode.Combat)
            {
                double px = TW / 2.0, py = TH / 2.0;
                if (w != null && playerSlot >= 0) { px = w.R.X[playerSlot]; py = w.R.Y[playerSlot]; }
                double k = Math.Min(1.0, dt * 3.0), C = TW / 2.0;
                double tx = far ? C + (px - C) * 0.35 : px, ty = far ? TH / 2.0 + (py - TH / 2.0) * 0.35 : py;
                if (double.IsNaN(_cx)) { _cx = tx; _cy = ty; }
                if (_snap) { _vis = far ? arena * 3.2 : arena * 1.8; _snap = false; }
                _cx += (tx - _cx) * k; _cy += (ty - _cy) * k;
                _vis += ((far ? arena * 3.2 : arena * 1.8) - _vis) * k;
                cx = _cx; cy = _cy; cz = 0.97 * TD;          // the combat page's FLOOR
                camTilt = combatTilt * DEG; camYaw = 0.0;
                dist = _vis * 0.5 / tanHalf;                  // _vis tank units of the plane fill the view's height where it looks
            }

            Distance = dist;
            double st = Math.Sin(camTilt), ct = Math.Cos(camTilt), sy = Math.Sin(camYaw), cyw = Math.Cos(camYaw);
            Vector3 centre = view.WorldFromTank(cx, cy, cz);
            Vector3 eye = centre + view.WorldDirFromTank(sy * st, cyw * st, -ct) * ((float)dist * view.WorldScale);
            Vector3 up = view.WorldDirFromTank(-sy, -cyw, -0.25);
            var tr = transform;
            tr.position = eye;
            tr.rotation = Quaternion.LookRotation(centre - eye, up);

            float ws = view.WorldScale;
            _cam.fieldOfView = Fov;
            _cam.nearClipPlane = Mathf.Max(0.01f, (float)(dist * 0.1) * ws);
            _cam.farClipPlane = (float)(Math.Max(dist, frameDist) * 4.0 + TD * 2.0) * ws;

            // web onePx: one CSS pixel at the depth looked at, in world units (cam.px x dpr)
            int h = Mathf.Max(1, _cam.pixelHeight);
            view.LineWidthWorld = (float)(tanHalf * dist / (h * 0.5)) * ws * view.ScreenScale();
        }

        void OnDisable() { if (view != null) view.LineWidthWorld = 0f; }
    }
}
