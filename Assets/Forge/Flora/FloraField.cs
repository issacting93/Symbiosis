// Forge.Flora: grown plants drawn by the graphics card — uploaded once, stood many times, swayed in the vertex shader.
// A port of packages/flora/flora-gpu.js (FloraGPU: create, set, choose, draw).
//
// A recipe's lines and limbs go to the card once (Set), at three levels of detail; each standing plant is one small record (where,
// how big, which way it faces, its colour, when it starts growing: the web's 11 numbers, padded to 12, and its own push: 16) in one GraphicsBuffer; and the
// card draws every copy and does the bending. Each frame costs the CPU a few numbers a plant (is any of it in view and nearer than
// the fog's end; how tall it stands on screen, which picks its level) and a few draw calls, whatever the number of plants.
//
//   var field = new FloraField(linesShader, tubesShader, groundShader);
//   field.Set(stood.list);                         // from FloraPlanting.Stand / FloraForest.Compose, or your own list
//   field.Draw(camera, ref frame);                 // every frame; camera: the one the plants are culled for (null: nothing is culled)
//   field.Dispose();
//
// SPACE. A plant stands in the web's tank space ("the field": x, y on the floor, z down, tank units; see Shaders/FloraCommon.hlsl).
// frame.fieldToWorld takes a field point to Unity world space; FieldToWorld(...) builds it for a field of W x H tank units centred on
// a transform, by the creature renderer's map: web (x, y, z) -> Unity (-x, -z, y).
//
// DRAWING. Graphics.RenderMeshPrimitives, one call for each recipe, level and part (tubes, fills, lines) that has plants this frame:
// the run's first record goes in a MaterialPropertyBlock (_FloraBase), as the creature renderer passes _ForgeCreatureBase.
// Order, as on the web: sky, floor, tubes, leaf fills (all opaque), then the lines (blended, no depth written).
//
// One plant can be pushed over or shaken while it stays instanced (SetPush: two numbers in its own record; the web does this on
// its CPU path, ecology-flora.js p.bx / p.by).
// Not ported from FloraGPU.draw: uPush (up to four creatures walking through, each leaning every plant near it away), clear (a tall plant between the eye and a followed creature left
// out), caustics, inPlace / shift (drawing inside another page's frame).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Flora
{
    /// <summary>What one Draw is told (the web's FloraGPU.draw options).</summary>
    public struct FloraFrame
    {
        public Matrix4x4 fieldToWorld;
        public float time;                 // seconds
        public float grow;                 // seconds since growing began; 1e6: grown
        public Vector2 view;               // toward the camera along the floor, in field space (web view)
        public Vector2 fog;                // where the fade to the sky begins and ends: view depth in WORLD units (web fog, which is in tank units)
        public float cullFar;              // how far (tank units) a plant is kept before it is left out; <= 0: never
        public Color ink, bark, sky, ground;   // display (sRGB) values, as the web's; a style recipe uses its own instead
        public bool drawGround; public float groundX, groundY, groundSpan;   // the floor: a square of 2 x span round (x, y), field space
        public bool fill;                  // leaves as filled shapes too
        public float alpha, tint, lift;    // web alpha (0.95), tint (0.7: how much of a plant's own leaf colour shows through a flat recipe), lift
        public float widthPx;              // a line's width in pixels of the camera's target (the web: 1 device pixel)
        public bool full;                  // every plant at full detail, nothing culled (web detail: "full")
        public bool showLevels;            // tint each plant by the level it was drawn at (near: as it is; middle: blue; far: red)
        public float bias;                 // > 1 keeps detail further out (web bias)
        public float wind, gust; public Vector2 gustDir;   // wind: multiplies every plant's sway (not on the web: 1 there); gust: the front's strength
        public FloraStyle style;           // a style recipe (the Route looks), or null for the plain look
        public Vector3 styleCam, styleUp, styleSun; public float styleNear, styleFar; public float horizon; public bool drawSky;
        public Vector4[] lights;           // up to 8 lanterns: x, y, z, radius (field space); null: none
        public int layer;
        public Camera onlyCamera;          // draw into this camera only (null: every camera, the Scene view too)
    }

    /// <summary>One standing plant as the card reads it: the web's 11 numbers and one spare, and the plant's own push. Must match FloraInstance in Shaders/FloraCommon.hlsl (64 bytes).</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct FloraInstanceGpu
    {
        public float x, y, size, turn;          // where on the floor (tank units), tank units per thousandth of its height, which way it faces
        public float phase, delay, sway, dz;    // where in the sway it starts, seconds before it grows, how much it moves, its foot above (-) or below the floor
        public float r, g, b, spare;            // its leaf colour (display values)
        public float pushX, pushY, shake, spare2;   // this plant pushed over (field x, y: thousandths of its height at its top), and shivering (thousandths); 0: as it stands. See FloraField.SetPush
        public const int Stride = 64;
    }

    public sealed class FloraField : IDisposable
    {

        public struct Stats { public int plants, kinds, drawn, culled, near, middle, far, segments, triangles, calls; public long meshVertices; }
        public Stats stats;

        sealed class Kind
        {
            public PlantDef def; public int n; public FloraInstanceGpu[] rec; public sbyte[] level; public float tall, reach, wide;
            public readonly Mesh[] line = new Mesh[3], fill = new Mesh[3], tube = new Mesh[3];
            public readonly int[] lineSegs = new int[3], fillTris = new int[3], tubeTris = new int[3];
            public readonly int[] count = new int[3], start = new int[3], put = new int[3];
        }

        // where each plant of the list given to Set went: its recipe's place in _kinds and its place in that recipe's records (-1: it was left out)
        int[] _kindOf = new int[0], _slotOf = new int[0]; int _plants;
        readonly List<Kind> _kinds = new List<Kind>();
        readonly Dictionary<PlantDef, Kind> _byDef = new Dictionary<PlantDef, Kind>();
        readonly List<MaterialPropertyBlock> _blocks = new List<MaterialPropertyBlock>();
        int _blocksUsed;
        GraphicsBuffer _buf; FloraInstanceGpu[] _data = new FloraInstanceGpu[1];
        Material _lineMat, _fillMat, _tubeMat, _groundMat, _skyMat;
        Mesh _groundMesh, _skyMesh; readonly Vector3[] _groundVerts = new Vector3[4]; float _gx = float.NaN, _gy, _gs;
        readonly double[] _vp = new double[16], _planes = new double[24];
        readonly Vector4[] _lights = new Vector4[8];
        Vector3 _boxMin, _boxMax;

        static readonly int BaseId = Shader.PropertyToID("_FloraBase"), MarkId = Shader.PropertyToID("_FloraMark"), InstancesId = Shader.PropertyToID("_FloraInstances"),
            ToWorldId = Shader.PropertyToID("_FloraToWorld"), TimeId = Shader.PropertyToID("_FloraTime"), GrowId = Shader.PropertyToID("_FloraGrow"), ViewId = Shader.PropertyToID("_FloraView"),
            FogId = Shader.PropertyToID("_FloraFog"), SkyId = Shader.PropertyToID("_FloraSky"), WindId = Shader.PropertyToID("_FloraWind"), InkId = Shader.PropertyToID("_FloraInk"),
            BarkId = Shader.PropertyToID("_FloraBark"), GroundId = Shader.PropertyToID("_FloraGround"), LineId = Shader.PropertyToID("_FloraLine"), WidthId = Shader.PropertyToID("_FloraWidthPx"),
            StInkId = Shader.PropertyToID("_StInk"), StFogId = Shader.PropertyToID("_StFog"), StLineId = Shader.PropertyToID("_StLine"), StWarmId = Shader.PropertyToID("_StWarm"),
            StCamId = Shader.PropertyToID("_StCam"), StUpId = Shader.PropertyToID("_StUp"), StSunId = Shader.PropertyToID("_StSun"), StLightsId = Shader.PropertyToID("_StLights"),
            StDepthId = Shader.PropertyToID("_StDepth"), StLightId = Shader.PropertyToID("_StLight"), StKindId = Shader.PropertyToID("_StKind"),
            StSkyTopId = Shader.PropertyToID("_StSkyTop"), StSkyMidId = Shader.PropertyToID("_StSkyMid"), StSkyLowId = Shader.PropertyToID("_StSkyLow"), StHorizonId = Shader.PropertyToID("_StHorizon"),
            IsSkyId = Shader.PropertyToID("_FloraIsSky"), SrcBlendId = Shader.PropertyToID("_SrcBlend"), DstBlendId = Shader.PropertyToID("_DstBlend"), ZWriteId = Shader.PropertyToID("_ZWrite");

        // near: as it is; middle: blue; far: red (web MARK)
        static readonly Vector4[] Mark = { new Vector4(0f, 0f, 0f, 0f), new Vector4(0.25f, 0.55f, 1f, 0f), new Vector4(1f, 0.3f, 0.25f, 0f) };

        public bool Ready { get { return _lineMat != null && _tubeMat != null && _groundMat != null; } }

        public FloraField(Shader lines, Shader tubes, Shader ground)
        {
            if (lines != null)
            {
                _lineMat = NewMaterial(lines, "FloraLines", (int)RenderQueue.Transparent);
                _lineMat.SetFloat(SrcBlendId, (float)BlendMode.SrcAlpha); _lineMat.SetFloat(DstBlendId, (float)BlendMode.OneMinusSrcAlpha); _lineMat.SetFloat(ZWriteId, 0f);
                _fillMat = NewMaterial(lines, "FloraFills", (int)RenderQueue.Geometry + 1);
                _fillMat.SetFloat(SrcBlendId, (float)BlendMode.One); _fillMat.SetFloat(DstBlendId, (float)BlendMode.Zero); _fillMat.SetFloat(ZWriteId, 1f);
                _fillMat.SetOverrideTag("RenderType", "Opaque");
            }
            if (tubes != null) _tubeMat = NewMaterial(tubes, "FloraTubes", (int)RenderQueue.Geometry);
            if (ground != null)
            {
                _groundMat = NewMaterial(ground, "FloraGround", (int)RenderQueue.Geometry - 10); _groundMat.SetFloat(IsSkyId, 0f);
                _skyMat = NewMaterial(ground, "FloraSky", (int)RenderQueue.Geometry - 20); _skyMat.SetFloat(IsSkyId, 1f);
            }
            _groundMesh = new Mesh { name = "FloraGround", hideFlags = HideFlags.HideAndDontSave }; _groundMesh.MarkDynamic();
            _skyMesh = new Mesh { name = "FloraSky", hideFlags = HideFlags.HideAndDontSave };
            _skyMesh.SetVertices(new[] { new Vector3(-1f, -1f, 0f), new Vector3(3f, -1f, 0f), new Vector3(-1f, 3f, 0f) });
            _skyMesh.SetIndices(new[] { 0, 1, 2 }, MeshTopology.Triangles, 0, false);
            _skyMesh.bounds = new Bounds(Vector3.zero, new Vector3(1e6f, 1e6f, 1e6f));
        }

        static Material NewMaterial(Shader s, string name, int queue)
        {
            return new Material(s) { name = name, hideFlags = HideFlags.HideAndDontSave, renderQueue = queue };
        }

        /// <summary>The matrix from a field of W x H tank units, its middle on `on`'s origin and its floor on `on`'s XZ plane, to world space:
        /// web (x, y, z) -> local (-(x - W/2), -z, y - H/2) x unitsPerTankUnit.</summary>
        public static Matrix4x4 FieldToWorld(Matrix4x4 on, float W, float H, float unitsPerTankUnit)
        {
            float u = unitsPerTankUnit; var a = new Matrix4x4();
            a.m00 = -u; a.m01 = 0f; a.m02 = 0f; a.m03 = W * 0.5f * u;
            a.m10 = 0f; a.m11 = 0f; a.m12 = -u; a.m13 = 0f;
            a.m20 = 0f; a.m21 = u; a.m22 = 0f; a.m23 = -H * 0.5f * u;
            a.m30 = 0f; a.m31 = 0f; a.m32 = 0f; a.m33 = 1f;
            return on * a;
        }

        // ---- the plants to draw: grouped by recipe, each recipe one set of meshes and one list of records ----
        public void Set(IList<FloraStand> plants)
        {
            ReleaseKinds();
            stats = new Stats();
            _plants = 0;
            if (plants == null) return;
            for (int i = 0; i < plants.Count; i++)
            {
                var def = plants[i].def; if (def == null || FloraGeometry.Of(def) == null) continue;
                Kind K; if (!_byDef.TryGetValue(def, out K)) { K = new Kind { def = def }; _byDef[def] = K; _kinds.Add(K); }
                K.n++;
            }
            float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f, top = 0f;
            foreach (var K in _kinds)
            {
                var def = K.def; K.rec = new FloraInstanceGpu[K.n]; K.level = new sbyte[K.n]; K.n = 0;
                K.tall = Mathf.Min(1000f, def.tall > 0 ? def.tall : 1000f); K.reach = Mathf.Max(K.tall, def.wide / 2f) * 0.62f; K.wide = Mathf.Max(0f, def.wide);
                var g = def.gpu;
                for (int L = 0; L < 3; L++)
                {
                    string name = (def.key ?? "plant") + " L" + L;
                    K.line[L] = FloraMeshes.Lines(g[L].lines, name + " lines"); K.lineSegs[L] = g[L].LineVerts / 2;
                    K.fill[L] = FloraMeshes.Fills(g[L].fills, name + " fills"); K.fillTris[L] = g[L].FillVerts / 3;
                    K.tube[L] = FloraMeshes.Tubes(g[L].tube, g[L].idx, name + " tubes"); K.tubeTris[L] = g[L].idx.Length / 3;
                    stats.meshVertices += (long)K.lineSegs[L] * 4 + g[L].FillVerts + g[L].TubeVerts;
                }
            }
            // every plant's record: what the card needs (the web's 11 numbers), which is also what the culling needs
            _plants = plants.Count;
            if (_kindOf.Length < _plants) { _kindOf = new int[_plants]; _slotOf = new int[_plants]; }
            for (int i = 0; i < plants.Count; i++)
            {
                _kindOf[i] = -1; _slotOf[i] = -1;
                var p = plants[i]; Kind K; if (p.def == null || !_byDef.TryGetValue(p.def, out K)) continue;
                _kindOf[i] = _kinds.IndexOf(K); _slotOf[i] = K.n;
                K.rec[K.n] = new FloraInstanceGpu { x = (float)p.x, y = (float)p.y, size = (float)p.size, turn = (float)p.yaw, phase = (float)p.phase, delay = (float)p.delay, sway = (float)p.sway, dz = (float)p.dz, r = p.r, g = p.g, b = p.b };
                K.n++;
                float rad = Mathf.Max(K.reach, K.wide * 0.5f) * (float)p.size, h = K.tall * (float)p.size * 1.3f;
                x0 = Mathf.Min(x0, (float)p.x - rad); x1 = Mathf.Max(x1, (float)p.x + rad); y0 = Mathf.Min(y0, (float)p.y - rad); y1 = Mathf.Max(y1, (float)p.y + rad); top = Mathf.Max(top, h - (float)p.dz);
                stats.plants++;
            }
            stats.kinds = _kinds.Count;
            if (stats.plants == 0) { x0 = y0 = 0f; x1 = y1 = 1f; }
            _boxMin = new Vector3(x0, y0, -top); _boxMax = new Vector3(x1, y1, 1f);   // field space: z is down, so the plants' tops are at -top
            int need = Mathf.Max(1, stats.plants);
            if (_data.Length < need) _data = new FloraInstanceGpu[need];
            if (_buf != null) { _buf.Dispose(); _buf = null; }
            _buf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, need, FloraInstanceGpu.Stride) { name = "FloraInstances" };
        }

        /// <summary>How many plants the last Set was given (SetPush's `plant` counts through that list).</summary>
        public int PlantCount { get { return _plants; } }

        /// <summary>
        /// One plant pushed over and shivering, while it stays one of the instanced many: the web's CPU path (packages/flora/
        /// ecology-flora.js swayOf: bendX = the wind + p.bx, and "shake") as two more numbers in that plant's record. `plant`: its
        /// place in the list given to Set. pushX, pushY: how far its top is pushed, in thousandths of its height, along the field's
        /// x and y (the bend grows with the square of the height, as the wind's does); shake: the size of a quick shiver of its
        /// upper half, thousandths. The record goes to the card with the next Draw. False: no such plant.
        /// </summary>
        public bool SetPush(int plant, float pushX, float pushY, float shake = 0f)
        {
            if (plant < 0 || plant >= _plants) return false;
            int k = _kindOf[plant]; if (k < 0) return false;
            var rec = _kinds[k].rec; int s = _slotOf[plant];
            rec[s].pushX = pushX; rec[s].pushY = pushY; rec[s].shake = shake;
            return true;
        }

        /// <summary>Every plant upright again.</summary>
        public void ClearPush()
        {
            foreach (var K in _kinds) for (int i = 0; i < K.n; i++) { K.rec[i].pushX = 0f; K.rec[i].pushY = 0f; K.rec[i].shake = 0f; }
        }

        // which plants are drawn this frame, and at which level: each recipe's levels get their plants' records, side by side in the one buffer
        void Choose(Camera cam, ref FloraFrame f)
        {
            bool full = f.full || cam == null; double ex = 0, ey = 0, ez = 0, far = f.cullFar > 0f ? f.cullFar : 1e30, bias = f.bias > 0f ? f.bias : 1.0;
            if (!full)
            {
                var m = cam.projectionMatrix * cam.worldToCameraMatrix * f.fieldToWorld;
                _vp[0] = m.m00; _vp[1] = m.m01; _vp[2] = m.m02; _vp[3] = m.m03; _vp[4] = m.m10; _vp[5] = m.m11; _vp[6] = m.m12; _vp[7] = m.m13;
                _vp[8] = m.m20; _vp[9] = m.m21; _vp[10] = m.m22; _vp[11] = m.m23; _vp[12] = m.m30; _vp[13] = m.m31; _vp[14] = m.m32; _vp[15] = m.m33;
                FloraCull.Sides(_vp, _planes);
                var eye = f.fieldToWorld.inverse.MultiplyPoint3x4(cam.transform.position); ex = eye.x; ey = eye.y; ez = eye.z;
                // the levels' thresholds are for the web's 40-degree view: a narrower view shows a plant bigger
                if (!cam.orthographic) bias *= Math.Tan(20.0 * Math.PI / 180.0) / Math.Max(1e-4, Math.Tan(cam.fieldOfView * 0.5 * Math.PI / 180.0));
            }
            stats.drawn = 0; stats.culled = 0; stats.near = 0; stats.middle = 0; stats.far = 0; stats.segments = 0; stats.triangles = 0;
            int cursor = 0;
            for (int k = 0; k < _kinds.Count; k++)
            {
                var K = _kinds[k]; var R = K.rec; K.count[0] = K.count[1] = K.count[2] = 0;
                for (int i = 0; i < K.n; i++)
                {
                    int L = 0;
                    if (!full)
                    {
                        double size = R[i].size, h = K.tall * size, rad = K.reach * size;
                        L = FloraCull.Level(_planes, R[i].x, R[i].y, R[i].dz - h * 0.5, h, rad, ex, ey, ez, far, bias);
                    }
                    K.level[i] = (sbyte)L;
                    if (L < 0) stats.culled++; else K.count[L]++;
                }
                for (int L = 0; L < 3; L++) { K.start[L] = cursor; K.put[L] = cursor; cursor += K.count[L]; }
                for (int i = 0; i < K.n; i++)
                {
                    int L = K.level[i]; if (L < 0) continue;
                    _data[K.put[L]++] = R[i];
                }
                stats.near += K.count[0]; stats.middle += K.count[1]; stats.far += K.count[2];
                for (int L = 0; L < 3; L++)
                {
                    stats.segments += K.lineSegs[L] * K.count[L];
                    stats.triangles += (K.tubeTris[L] + (f.fill ? K.fillTris[L] : 0)) * K.count[L];
                }
            }
            stats.drawn = cursor;
            if (cursor > 0) _buf.SetData(_data, 0, 0, cursor);
        }

        static Vector4 V(Color c) { return new Vector4(c.r, c.g, c.b, 1f); }
        static Vector4 V(float[] c) { return new Vector4(c[0], c[1], c[2], 1f); }

        void Common(Material m, ref FloraFrame f)
        {
            if (m == null) return;
            m.SetBuffer(InstancesId, _buf);
            m.SetMatrix(ToWorldId, f.fieldToWorld);
            m.SetFloat(TimeId, f.time); m.SetFloat(GrowId, f.grow);
            m.SetVector(ViewId, new Vector4(f.view.x, f.view.y, 0f, 0f));
            m.SetVector(FogId, new Vector4(f.fog.x, f.fog.y, 0f, 0f));
            m.SetVector(SkyId, V(f.sky)); m.SetVector(InkId, V(f.ink)); m.SetVector(BarkId, V(f.bark)); m.SetVector(GroundId, V(f.ground));
            var gd = f.gustDir; if (gd.x == 0f && gd.y == 0f) gd = new Vector2(0.876f, 0.482f);
            m.SetVector(WindId, new Vector4(f.wind, f.gust, gd.x, gd.y));
            m.SetFloat(WidthId, Mathf.Max(0.25f, f.widthPx));
            var s = f.style;
            if (s == null) { m.SetVector(StKindId, Vector4.zero); m.SetVectorArray(StLightsId, _lights); return; }
            m.SetVector(StInkId, V(s.ink)); m.SetVector(StFogId, V(s.fog)); m.SetVector(StLineId, V(s.line)); m.SetVector(StWarmId, V(s.warm));
            m.SetVector(StCamId, new Vector4(f.styleCam.x, f.styleCam.y, f.styleCam.z, 0f)); m.SetVector(StUpId, new Vector4(f.styleUp.x, f.styleUp.y, f.styleUp.z, 0f)); m.SetVector(StSunId, new Vector4(f.styleSun.x, f.styleSun.y, f.styleSun.z, 0f));
            m.SetVectorArray(StLightsId, _lights);
            m.SetVector(StDepthId, new Vector4(f.styleNear, f.styleFar, s.bands, s.curve));
            m.SetVector(StLightId, new Vector4(s.roof, s.steps, s.light, s.lineStr));
            m.SetVector(StKindId, new Vector4(s.kindIndex, 1f, s.hatch > 0f ? s.hatch : 6f, 0f));
            m.SetVector(StSkyTopId, V(s.sky[0])); m.SetVector(StSkyMidId, V(s.sky[1])); m.SetVector(StSkyLowId, V(s.sky[2]));
            m.SetFloat(StHorizonId, f.horizon);
        }

        MaterialPropertyBlock Block(int start, int level, bool show)
        {
            if (_blocksUsed == _blocks.Count) _blocks.Add(new MaterialPropertyBlock());
            var b = _blocks[_blocksUsed++];   // one block per draw this frame: Unity may read it after this call returns
            b.SetFloat(BaseId, start); b.SetVector(MarkId, show ? Mark[level] : Mark[0]);
            return b;
        }

        void Call(Mesh mesh, Material mat, MaterialPropertyBlock block, int count, ref FloraFrame f, Bounds bounds)
        {
            if (mesh == null || mat == null || count <= 0) return;
            var rp = new RenderParams(mat) { worldBounds = bounds, layer = f.layer, camera = f.onlyCamera, matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMeshPrimitives(rp, mesh, 0, count);
            stats.calls++;
        }

        /// <summary>Draws the field for this frame. cullCamera: the camera the plants are culled and their levels chosen for (null: all, at full detail).</summary>
        public void Draw(Camera cullCamera, ref FloraFrame f)
        {
            stats.calls = 0; _blocksUsed = 0;
            if (!Ready || _buf == null) return;
            Choose(cullCamera, ref f);

            for (int i = 0; i < 8; i++) _lights[i] = f.style != null && f.lights != null && i < f.lights.Length ? f.lights[i] : new Vector4(0f, 0f, 0f, 0f);
            Common(_tubeMat, ref f); Common(_lineMat, ref f); Common(_fillMat, ref f); Common(_groundMat, ref f); Common(_skyMat, ref f);
            // web: fills are drawn with alpha 1 and filled 1; lines with the page's alpha (0.95) and filled 0
            _fillMat.SetVector(LineId, new Vector4(1f, f.tint, 1f, f.lift));
            _lineMat.SetVector(LineId, new Vector4(f.alpha, f.tint, 0f, f.lift));

            // the field's box in world space: what Unity culls each draw by
            var bounds = WorldBounds(f.fieldToWorld);
            var everywhere = new Bounds(bounds.center, new Vector3(1e6f, 1e6f, 1e6f));

            if (f.style != null && f.drawSky) Call(_skyMesh, _skyMat, Block(0, 0, false), 1, ref f, everywhere);
            if (f.drawGround)
            {
                if (f.groundX != _gx || f.groundY != _gy || f.groundSpan != _gs)
                {
                    _gx = f.groundX; _gy = f.groundY; _gs = f.groundSpan; float s = _gs;
                    // a hair below the floor (the web: fz + 0.5), so what lies flat on it shows
                    _groundVerts[0] = new Vector3(_gx - s, _gy - s, 0.5f); _groundVerts[1] = new Vector3(_gx + s, _gy - s, 0.5f); _groundVerts[2] = new Vector3(_gx - s, _gy + s, 0.5f); _groundVerts[3] = new Vector3(_gx + s, _gy + s, 0.5f);
                    _groundMesh.Clear(); _groundMesh.SetVertices(_groundVerts); _groundMesh.SetIndices(GroundIdx, MeshTopology.Triangles, 0, false); _groundMesh.bounds = new Bounds(Vector3.zero, new Vector3(1e6f, 1e6f, 1e6f));
                }
                Call(_groundMesh, _groundMat, Block(0, 0, false), 1, ref f, everywhere);
            }
            for (int k = 0; k < _kinds.Count; k++)
            {
                var K = _kinds[k];
                for (int L = 0; L < 3; L++)
                {
                    int n = K.count[L]; if (n == 0) continue;
                    if (K.tube[L] != null) Call(K.tube[L], _tubeMat, Block(K.start[L], L, f.showLevels), n, ref f, bounds);
                    if (f.fill && K.fill[L] != null) Call(K.fill[L], _fillMat, Block(K.start[L], L, f.showLevels), n, ref f, bounds);
                    if (K.line[L] != null) Call(K.line[L], _lineMat, Block(K.start[L], L, f.showLevels), n, ref f, bounds);
                }
            }
        }
        static readonly int[] GroundIdx = { 0, 1, 2, 2, 1, 3 };

        Bounds WorldBounds(Matrix4x4 m)
        {
            Vector3 lo = new Vector3(1e30f, 1e30f, 1e30f), hi = new Vector3(-1e30f, -1e30f, -1e30f);
            for (int i = 0; i < 8; i++)
            {
                var p = m.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? _boxMin.x : _boxMax.x, (i & 2) == 0 ? _boxMin.y : _boxMax.y, (i & 4) == 0 ? _boxMin.z : _boxMax.z));
                lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p);
            }
            return new Bounds((lo + hi) * 0.5f, (hi - lo) * 1.1f);
        }

        // ---- cleaning up ----
        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }
        void ReleaseKinds()
        {
            foreach (var K in _kinds) for (int L = 0; L < 3; L++) { Kill(K.line[L]); Kill(K.fill[L]); Kill(K.tube[L]); }
            _kinds.Clear(); _byDef.Clear();
        }
        public void Dispose()
        {
            ReleaseKinds();
            if (_buf != null) { _buf.Dispose(); _buf = null; }
            Kill(_lineMat); Kill(_fillMat); Kill(_tubeMat); Kill(_groundMat); Kill(_skyMat); Kill(_groundMesh); Kill(_skyMesh);
            _lineMat = _fillMat = _tubeMat = _groundMat = _skyMat = null; _groundMesh = _skyMesh = null;
        }
    }
}
