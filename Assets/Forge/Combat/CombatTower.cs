// Forge.Combat: the tower in the combat tank — the combat page's TWR (games/the-maw/combat/index.html), the Drape Vampire's
// perch: a post 55 tank units across, 400 up the tank from its middle, its top at depth 0.15, with a wider cap.
//
// Three things make a tower:
//   the solid     in the tank's simulation, so its creatures steer round it and cannot stand in it: CombatSession stands it
//                 (ICombatStage.SetTower, World.Solids) while a pattern that hangs from it plays, or always (TowerAlways)
//   the lines     as the page draws it (towerMarks): ten uprights to 0.93 of its height, rings at 0, 0.24, 0.48, 0.72 and 0.93
//                 of it, and the cap's two rings 1.14 as wide at 0.96 and at the top; ink, through TankMarks, over everything
//   the body      a solid of revolution of the same profile in one dark colour (Forge/CombatTower), so that what is behind the
//                 tower is hidden by it. The page has no body: its tower is lines alone. `body` off gives the page's.
//
// CombatArena makes this component the first time a fight needs the tower and calls Show every frame while it stands. It keeps
// nothing of the fight: where the tower is and how high come from the session (CombatSession.TowerX, TowerY, TowerHeight).
using System;
using Forge.Tank;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Combat
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Forge/Combat Tower")]
    public sealed class CombatTower : MonoBehaviour
    {
        public TankView view;
        public TankMarks marks;
        [Tooltip("Forge/CombatTower. Empty: found by name (assign it so a build includes it).")]
        public Shader shader;
        [Tooltip("The dark body that hides what is behind the tower. Off: lines alone, as the page draws it.")]
        public bool body = true;
        [Tooltip("The body's colour, a display value: a little lighter than the background, so the tower reads as a thing.")]
        public Color bodyColor = new Color(0.05f, 0.052f, 0.06f, 1f);
        public bool lines = true;

        /// <summary>The page's rings: how far up the tower (a share of its height) and how wide (a share of its radius).</summary>
        public static readonly double[] RingAt = { 0.0, 0.24, 0.48, 0.72, 0.93, 0.96, 1.0 }, RingWide = { 1.0, 1.0, 1.0, 1.0, 1.0, 1.14, 1.14 };
        public const int Uprights = 10, Sides = 32;
        public const double UprightTo = 0.93, CapWide = 1.14;

        [NonSerialized] Mesh _mesh;
        [NonSerialized] Material _mat;
        [NonSerialized] double _mx = double.NaN, _my, _mr, _mh, _mtd, _ms;
        [NonSerialized] bool _warned;

        /// <summary>The height of the rim the Drape Vampire hangs from, above the floor the marks are drawn on, tank units (the cap's top).</summary>
        public static double RimHeight(CombatSession s) { return s.TowerHeight; }
        /// <summary>How far out from the tower's middle the rim is, tank units (the cap: 1.14 of its radius).</summary>
        public static double RimRadius { get { return CombatSession.TowerRadius * CapWide; } }

        void OnEnable()
        {
            if (view == null) view = GetComponent<TankView>();
            if (view == null) view = FindAnyObjectByType<TankView>();
            if (marks == null) marks = FindAnyObjectByType<TankMarks>();
        }

        void OnDisable()
        {
            Kill(_mesh); _mesh = null; Kill(_mat); _mat = null; _mx = double.NaN;
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        /// <summary>Draw the tower for this frame: its lines to TankMarks, its body to the renderer. Call every frame while it stands.</summary>
        public void Show(CombatSession s)
        {
            if (s == null || view == null || !isActiveAndEnabled) return;
            Show(s.TowerX, s.TowerY, CombatSession.TowerRadius, s.TowerHeight);
        }

        /// <summary>A tower at (x, y) of the tank, r across, h tank units high above the floor the marks are drawn on.</summary>
        public void Show(double x, double y, double r, double h)
        {
            if (view == null) return;
            if (lines && marks != null && marks.isActiveAndEnabled)
            {
                const double TAU = Math.PI * 2.0;
                for (int i = 0; i < Uprights; i++)
                {
                    double a = i / (double)Uprights * TAU, px = x + Math.Cos(a) * r, py = y + Math.Sin(a) * r;
                    marks.Seg3(MarkColor.Ink, px, py, 0.0, px, py, h * UprightTo);
                }
                for (int i = 0; i < RingAt.Length; i++) marks.Ring(MarkColor.Ink, x, y, r * RingWide[i], false, h * RingAt[i]);
            }
            if (!body) return;
            if (_mat == null)
            {
                var sh = shader != null ? shader : Shader.Find("Forge/CombatTower");
                if (sh == null)
                {
                    if (!_warned) { Debug.LogWarning("CombatTower: shader Forge/CombatTower not found (Assets/Forge/Combat/Shaders/CombatTower.shader): the tower is drawn as lines alone.", this); _warned = true; }
                    return;
                }
                _mat = new Material(sh) { name = "CombatTower", hideFlags = HideFlags.HideAndDontSave };
            }
            _mat.SetColor("_Color", bodyColor);
            double td = view.TankDepth, sc = view.unitsPerTankUnit;
            if (_mesh == null || x != _mx || y != _my || r != _mr || h != _mh || td != _mtd || sc != _ms) { Build(x, y, r, h); _mx = x; _my = y; _mr = r; _mh = h; _mtd = td; _ms = sc; }
            float ext = (float)(Math.Max(view.TankW, view.TankH) * view.unitsPerTankUnit) * 2f;
            var rp = new RenderParams(_mat)
            {
                worldBounds = new Bounds(view.transform.position, new Vector3(ext, ext, ext) * Mathf.Max(1f, Mathf.Abs(view.transform.lossyScale.x))),
                layer = gameObject.layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
            };
            Graphics.RenderMesh(rp, _mesh, 0, view.transform.localToWorldMatrix);
        }

        // The profile, turned round the tower's axis: the wall to 0.93 of the height, out to the cap by 0.96, the cap to the top, and a
        // lid. In the tank view's own space (TankView.LocalFromTank), a hair inside the lines so they are not buried in it.
        void Build(double x, double y, double r, double h)
        {
            if (_mesh == null) { _mesh = new Mesh { name = "CombatTower", hideFlags = HideFlags.HideAndDontSave }; _mesh.MarkDynamic(); }
            double[] at = { 0.0, UprightTo, 0.96, 1.0 }, wide = { 1.0, 1.0, CapWide, CapWide };
            const double inset = 0.985;
            double floor = TankMarks.Floor * view.TankDepth - 2.0;   // the depth the marks' floor is at (TankMarks)
            int rings = at.Length, n = Sides;
            var v = new Vector3[rings * n + 1];
            for (int k = 0; k < rings; k++)
                for (int i = 0; i < n; i++)
                {
                    double a = i / (double)n * Math.PI * 2.0, rr = r * wide[k] * inset;
                    v[k * n + i] = view.LocalFromTank(x + Math.Cos(a) * rr, y + Math.Sin(a) * rr, floor - h * at[k]);
                }
            v[rings * n] = view.LocalFromTank(x, y, floor - h);
            var idx = new int[(rings - 1) * n * 6 + n * 3];
            int o = 0;
            for (int k = 0; k + 1 < rings; k++)
                for (int i = 0; i < n; i++)
                {
                    int a0 = k * n + i, a1 = k * n + (i + 1) % n, b0 = a0 + n, b1 = a1 + n;
                    idx[o++] = a0; idx[o++] = b0; idx[o++] = a1; idx[o++] = a1; idx[o++] = b0; idx[o++] = b1;
                }
            int top = (rings - 1) * n;
            for (int i = 0; i < n; i++) { idx[o++] = top + i; idx[o++] = rings * n; idx[o++] = top + (i + 1) % n; }
            _mesh.Clear();
            _mesh.vertices = v;
            _mesh.triangles = idx;
            _mesh.RecalculateBounds();
        }
    }
}
