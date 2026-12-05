// Forge.Tank: marks on the tank's floor — what an attack pattern draws to say what is coming: tells in amber, what hurts in red,
// the rest in ink; an area is filled with faint hatching. The combat page's marks (games/the-maw/combat/index.html: seg, seg3, arc,
// lane, disc, fan, thick, head), drawn as it draws them: one-pixel lines over everything (EcologyRender.lines).
//
// IMMEDIATE: call the drawing methods every frame from Update (any component); the marks are drawn in this component's LateUpdate
// and then forgotten. Everything is in the tank's own units (the sim's x, y; angles in radians, measured as the sim measures
// Ang: atan2(y, x)), on the floor: at depth 0.97 x TankDepth, raised 2 units, plus `lift`, plus Lift (a height for the marks
// being drawn: the web's LIFT), plus a Seg3's own two heights.
//
//     marks.Ring(MarkColor.Amber, x, y, 120);                 // a tell
//     marks.Disc(MarkColor.RedFaint, x, y, 120);              // the area it will hurt, hatched
//     marks.Lane(MarkColor.Red, x, y, ang, 600, 40);          // a charge's lane, hatched in the faint red
//
// No allocations once its buffers have grown to the most marks drawn in a frame.
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Tank
{
    /// <summary>The combat page's colours: INKC, AMB, RED at alpha 0.95, and the two "f" lists (hatching) at 0.3.</summary>
    public enum MarkColor { Ink = 0, Amber = 1, Red = 2, AmberFaint = 3, RedFaint = 4 }

    [DisallowMultipleComponent]
    [AddComponentMenu("Forge/Tank Marks")]
    public sealed class TankMarks : MonoBehaviour
    {
        public TankView view;
        [Tooltip("Marks are drawn this far above the floor, in tank units (the web's LIFT).")]
        public float lift = 0f;
        [Tooltip("A Forge/TankMarks material. Empty: one is made from the shader.")]
        public Material material;
        [Tooltip("Show the demonstration: the arena's edge in ink, and in the middle a ring that swells in amber, then turns red over a hatched disc.")]
        public bool demo = true;
        [Tooltip("The demonstration's arena radius, in tank units (TankCamera's arena).")]
        [Min(10f)] public float demoArena = 500f;

        public const double Floor = 0.97;   // the combat page's FLOOR, a share of the tank's depth

        static readonly Color32[] Colors =
        {
            Rgba(0.55f, 0.54f, 0.5f, 0.95f), Rgba(0.91f, 0.69f, 0.29f, 0.95f), Rgba(1f, 0.3f, 0.37f, 0.95f),
            Rgba(0.91f, 0.69f, 0.29f, 0.3f), Rgba(1f, 0.3f, 0.37f, 0.3f),
        };

        static Color32 Rgba(float r, float g, float b, float a)
        {
            return new Color32((byte)Mathf.RoundToInt(r * 255f), (byte)Mathf.RoundToInt(g * 255f), (byte)Mathf.RoundToInt(b * 255f), (byte)Mathf.RoundToInt(a * 255f));
        }

        [NonSerialized] Vector3[] _pos = new Vector3[1024];
        [NonSerialized] Color32[] _col = new Color32[1024];
        [NonSerialized] int[] _idx = new int[1024];
        [NonSerialized] int _n, _idxFilled;
        [NonSerialized] Mesh _mesh;
        [NonSerialized] Material _mat;
        [NonSerialized] bool _warned;
        // the tank's frame for this frame's marks
        [NonSerialized] double _hw, _hh, _floor, _s;
        [NonSerialized] int _frame = -1;

        /// <summary>Line segments waiting to be drawn this frame.</summary>
        public int SegmentCount { get { return _n / 2; } }
        /// <summary>Line segments handed to the renderer the last time marks were drawn (LateUpdate), and the frame that was.</summary>
        public int LastDrawnSegments { get; private set; }
        public int LastDrawnFrame { get; private set; }

        /// <summary>
        /// The web's LIFT: every mark drawn while this is set stands this many tank units above the floor (on top of `lift`): a
        /// ring up a tower, the rings of a swelling in the ground. Set it, draw, set it back to 0. Seg3 adds its own two heights to it.
        /// </summary>
        [NonSerialized] public double Lift;

        /// <summary>A line on the floor, raised h tank units (as setting Lift for one call).</summary>
        public void Seg(MarkColor c, double x0, double y0, double x1, double y1, double h) { Seg3(c, x0, y0, h, x1, y1, h); }
        /// <summary>An arc raised h tank units above the floor.</summary>
        public void Arc(MarkColor c, double x, double y, double r, double a0, double a1, bool dash, double h)
        {
            double was = Lift; Lift = was + h;
            Arc(c, x, y, r, a0, a1, dash);
            Lift = was;
        }
        /// <summary>A whole circle raised h tank units above the floor.</summary>
        public void Ring(MarkColor c, double x, double y, double r, bool dash, double h) { Arc(c, x, y, r, 0.0, Math.PI * 2.0, dash, h); }

        void OnEnable() { if (view == null) view = FindAnyObjectByType<TankView>(); }

        void OnDisable()
        {
            Kill(_mesh); _mesh = null;
            Kill(_mat); _mat = null;
            _n = 0;
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        void Frame()
        {
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;
            _hw = view.TankW * 0.5; _hh = view.TankH * 0.5; _s = view.unitsPerTankUnit;
            _floor = view.TankDepth - (Floor * view.TankDepth - 2.0);   // height above the tank's floor plane, tank units
        }

        void Push(MarkColor c, double x, double y, double h)
        {
            if (_n == _pos.Length)
            {
                Array.Resize(ref _pos, _n * 2);
                Array.Resize(ref _col, _n * 2);
            }
            _pos[_n] = new Vector3((float)(-(x - _hw) * _s), (float)((_floor + lift + Lift + h) * _s), (float)((y - _hh) * _s));
            _col[_n] = Colors[(int)c];
            _n++;
        }

        // ---- the drawing (the combat page's own, by the same names) -------------------------------------------------------------

        /// <summary>A line on the floor.</summary>
        public void Seg(MarkColor c, double x0, double y0, double x1, double y1)
        {
            if (view == null) return;
            Frame();
            Push(c, x0, y0, 0); Push(c, x1, y1, 0);
        }

        /// <summary>A line whose ends stand h0 and h1 tank units above the floor (a mark up a wall, a drop's line).</summary>
        public void Seg3(MarkColor c, double x0, double y0, double h0, double x1, double y1, double h1)
        {
            if (view == null) return;
            Frame();
            Push(c, x0, y0, h0); Push(c, x1, y1, h1);
        }

        /// <summary>An arc from angle a0 to a1; dash: every other piece is left out.</summary>
        public void Arc(MarkColor c, double x, double y, double r, double a0, double a1, bool dash = false)
        {
            int n = Math.Max(4, (int)Math.Ceiling(Math.Abs(a1 - a0) / 0.09));
            for (int i = 0; i < n; i++)
            {
                if (dash && (i & 1) != 0) continue;
                double a = a0 + (a1 - a0) * i / n, b = a0 + (a1 - a0) * (i + 1) / n;
                Seg(c, x + Math.Cos(a) * r, y + Math.Sin(a) * r, x + Math.Cos(b) * r, y + Math.Sin(b) * r);
            }
        }

        /// <summary>A whole circle.</summary>
        public void Ring(MarkColor c, double x, double y, double r, bool dash = false) { Arc(c, x, y, r, 0.0, Math.PI * 2.0, dash); }

        /// <summary>A lane from (x, y) along ang: its two sides and far end, hatched in the colour's faint twin (Amber and Red have one).</summary>
        public void Lane(MarkColor c, double x, double y, double ang, double len, double half)
        {
            double cx = Math.Cos(ang), sy = Math.Sin(ang), nx = -sy * half, ny = cx * half;
            Seg(c, x + nx, y + ny, x + cx * len + nx, y + sy * len + ny);
            Seg(c, x - nx, y - ny, x + cx * len - nx, y + sy * len - ny);
            Seg(c, x + cx * len + nx, y + sy * len + ny, x + cx * len - nx, y + sy * len - ny);
            if (c != MarkColor.Amber && c != MarkColor.Red) return;
            MarkColor f = c == MarkColor.Amber ? MarkColor.AmberFaint : MarkColor.RedFaint;
            for (double d = half; d < len; d += half * 1.6)
                Seg(f, x + cx * d + nx, y + sy * d + ny, x + cx * (d - half) - nx, y + sy * (d - half) - ny);
        }

        /// <summary>A disc, hatched (fifteen diagonal lines). Use a faint colour for a fill.</summary>
        public void Disc(MarkColor c, double x, double y, double r)
        {
            const double k = 0.70710678118654752;
            for (int i = -7; i <= 7; i++)
            {
                double o = i / 7.5 * r, h = Math.Sqrt(r * r - o * o);
                Seg(c, x + o * k - h * k, y - o * k - h * k, x + o * k + h * k, y - o * k + h * k);
            }
        }

        /// <summary>A wedge of a circle: n + 1 spokes from a0 to a1.</summary>
        public void Fan(MarkColor c, double x, double y, double r, double a0, double a1, int n)
        {
            if (n < 1) n = 1;
            for (int i = 0; i <= n; i++)
            {
                double a = a0 + (a1 - a0) * i / n;
                Seg(c, x, y, x + Math.Cos(a) * r, y + Math.Sin(a) * r);
            }
        }

        /// <summary>A line drawn three wide (w apart).</summary>
        public void Thick(MarkColor c, double x0, double y0, double x1, double y1, double w)
        {
            double a = Math.Atan2(y1 - y0, x1 - x0), nx = -Math.Sin(a) * w, ny = Math.Cos(a) * w;
            for (int k = -1; k <= 1; k++) Seg(c, x0 + nx * k, y0 + ny * k, x1 + nx * k, y1 + ny * k);
        }

        /// <summary>An arrow head at (x, y) pointing along ang.</summary>
        public void Head(MarkColor c, double x, double y, double ang, double size)
        {
            Seg(c, x, y, x - Math.Cos(ang - 0.5) * size, y - Math.Sin(ang - 0.5) * size);
            Seg(c, x, y, x - Math.Cos(ang + 0.5) * size, y - Math.Sin(ang + 0.5) * size);
        }

        // ---- the frame's draw -------------------------------------------------------------------------------------------------

        void Demo()
        {
            double cx = view.TankW * 0.5, cy = view.TankH * 0.5, A = demoArena;
            Ring(MarkColor.Ink, cx, cy, A * 1.25, true);   // the arena's edge, as the combat page marks it
            // a three second round: the tell swells for two seconds (amber, with the gaps a slam's ring leaves ticked), then it lands (red)
            double t = Time.time % 3.0, R = A * 0.45;
            if (t < 2.0)
            {
                double k = t / 2.0;
                Ring(MarkColor.Amber, cx, cy, R * (0.25 + 0.75 * k), true);
                Ring(MarkColor.Amber, cx, cy, R);
                for (int g = 0; g < 3; g++)
                {
                    double a = g * Math.PI * 2.0 / 3.0 + 0.4;
                    Seg(MarkColor.Amber, cx + Math.Cos(a) * R * 0.9, cy + Math.Sin(a) * R * 0.9, cx + Math.Cos(a) * R * 1.1, cy + Math.Sin(a) * R * 1.1);
                }
            }
            else
            {
                Ring(MarkColor.Red, cx, cy, R);
                Disc(MarkColor.RedFaint, cx, cy, R);
                Lane(MarkColor.Red, cx + R * 1.2, cy, 0.0, A * 0.6, A * 0.06);
                Head(MarkColor.Red, cx + R * 1.2 + A * 0.6, cy, 0.0, A * 0.08);
            }
        }

        void LateUpdate()
        {
            if (view == null) return;
            if (demo && Application.isPlaying) Demo();
            if (_n == 0) return;
            if (_mat == null)
            {
                if (material != null && material.shader != null && material.shader.name == "Forge/TankMarks") _mat = new Material(material);
                else { var sh = Shader.Find("Forge/TankMarks"); if (sh != null) _mat = new Material(sh); }
                if (_mat == null)
                {
                    if (!_warned) { Debug.LogWarning("TankMarks: shader Forge/TankMarks not found (Assets/Forge/Tank/Shaders/TankMarks.shader).", this); _warned = true; }
                    _n = 0;
                    return;
                }
                _mat.hideFlags = HideFlags.HideAndDontSave;
            }
            if (_mesh == null)
            {
                _mesh = new Mesh { name = "TankMarks", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
                _mesh.MarkDynamic();
            }
            if (_idx.Length < _pos.Length) { Array.Resize(ref _idx, _pos.Length); }
            for (; _idxFilled < _n; _idxFilled++) _idx[_idxFilled] = _idxFilled;

            _mesh.Clear(true);
            _mesh.SetVertices(_pos, 0, _n);
            _mesh.SetColors(_col, 0, _n);
            _mesh.SetIndices(_idx, 0, _n, MeshTopology.Lines, 0, false);
            float ext = (float)(Math.Max(view.TankW, view.TankH) * view.unitsPerTankUnit) * 2f;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(ext, ext, ext));

            var rp = new RenderParams(_mat)
            {
                worldBounds = new Bounds(view.transform.position, new Vector3(ext, ext, ext) * Mathf.Max(1f, Mathf.Abs(view.transform.lossyScale.x))),
                layer = gameObject.layer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderMesh(rp, _mesh, 0, view.transform.localToWorldMatrix);
            LastDrawnSegments = _n / 2; LastDrawnFrame = Time.frameCount;
            _n = 0;
        }
    }
}
