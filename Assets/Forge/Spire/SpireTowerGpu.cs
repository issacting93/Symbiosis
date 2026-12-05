// Forge.Spire: one stood tower on the GPU. Owns its meshes, its materials and the buffer of turns, and draws them each frame.
//
// A tower's ornament repeats round its axis: a frieze row is one part forty times, a rib is spun into eight fins. SpireBuild marks
// each such run as a group whose placements are the first one turned about the axis (SpirePlacement.turn), so here a group that
// repeats at least `minInstances` times is ONE mesh (its first placement's lines, or its solid and the drawing on it) and a run of
// records in _SpireTurns; it is drawn with Graphics.RenderMeshPrimitives, one call a mesh. Everything else (the level lines, the spun
// edges, the gate's frame, ornament that stands once or twice) is gathered into one line mesh and one solid mesh, drawn once with
// record 0, which is "not turned". With instancing off everything goes into those two meshes: the web's own buffers.
// A lighthouse as solids is 234k triangles all told, and 23k as groups.
//
//   var gpu = new SpireTowerGpu(bodyShader, solidShader, linesShader);
//   gpu.Set(def, instanced: true);         // when the tower changes
//   gpu.Draw(ref frame);                   // every frame
//   gpu.Dispose();
//
// Colour and passes: see Shaders/SpireCommon.hlsl and Render/README.md.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Spire
{
    /// <summary>What a frame's draw needs to know.</summary>
    public struct SpireFrame
    {
        /// <summary>Tower space (metres) to world.</summary>
        public Matrix4x4 toWorld;
        /// <summary>The camera in tower space (the windows are seen into from it).</summary>
        public Vector3 cameraInTower;
        public Bounds worldBounds;
        public int layer; public Camera onlyCamera;

        /// <summary>A style recipe, or null for the Dark look.</summary>
        public SpireStyle style;
        /// <summary>World space: where the bands are measured from, and where they begin and end.</summary>
        public Vector3 styleCam; public float styleNear, styleFar;
        /// <summary>Up to 8 lanterns: xyz world, w radius (0: none).</summary>
        public Vector4[] lights;

        /// <summary>The body paler (+) or darker (-) than its band.</summary>
        public float tone;
        /// <summary>Multiplies the recipe's line strength for the line work.</summary>
        public float lineStrength;
        public float lineAlpha, lineWidthPx, lineOwnColour, lineLift;
        public bool windows; public float seed;
        public bool drawGround, drawLines;

        // the Dark look
        public Color dark, stone, groundColour, sky, warm; public Vector2 fog;
    }

    public sealed class SpireTowerGpu : IDisposable
    {
        public struct Stats { public int calls, groupsInstanced, instances, uniqueTriangles, uniqueSegments, drawnTriangles, drawnSegments, bodyTriangles; public double meshMs; }
        public Stats stats;

        struct Call { public Mesh mesh; public bool lines; public int first, count, primitives; }

        readonly Material _bodyMat, _groundMat, _solidMat, _lineMat;
        readonly List<Call> _calls = new List<Call>(); readonly List<Mesh> _meshes = new List<Mesh>();
        readonly List<MaterialPropertyBlock> _blocks = new List<MaterialPropertyBlock>(); int _blocksUsed;
        Mesh _bodyMesh, _groundMesh; float _groundRadius = -1f;
        GraphicsBuffer _turns; Vector4[] _turnData = new Vector4[1]; int _turnCount = 1, _turnCapacity = 0;
        readonly Vector4[] _lights = new Vector4[8];

        static readonly int TurnsId = Shader.PropertyToID("_SpireTurns"), BaseId = Shader.PropertyToID("_SpireBase"), ToWorldId = Shader.PropertyToID("_SpireToWorld"),
            CamTowerId = Shader.PropertyToID("_SpireCamTower"), ParamsId = Shader.PropertyToID("_SpireParams"), DarkId = Shader.PropertyToID("_SpireDark"), StoneId = Shader.PropertyToID("_SpireStone"),
            GroundColId = Shader.PropertyToID("_SpireGroundCol"), SkyId = Shader.PropertyToID("_SpireSky"), FogId = Shader.PropertyToID("_SpireFog"), LineId = Shader.PropertyToID("_SpireLine"),
            WarmId = Shader.PropertyToID("_SpireWarm"), IsGroundId = Shader.PropertyToID("_SpireIsGround"),
            StInkId = Shader.PropertyToID("_StInk"), StFogId = Shader.PropertyToID("_StFog"), StLineId = Shader.PropertyToID("_StLine"), StWarmId = Shader.PropertyToID("_StWarm"),
            StCamId = Shader.PropertyToID("_StCam"), StUpId = Shader.PropertyToID("_StUp"), StSunId = Shader.PropertyToID("_StSun"), StLightsId = Shader.PropertyToID("_StLights"),
            StDepthId = Shader.PropertyToID("_StDepth"), StLightId = Shader.PropertyToID("_StLight"), StKindId = Shader.PropertyToID("_StKind");

        public bool Ready { get { return _bodyMat != null && _solidMat != null && _lineMat != null; } }

        public SpireTowerGpu(Shader body, Shader solid, Shader lines)
        {
            if (body != null)
            {
                _bodyMat = NewMaterial(body, "SpireBody", (int)RenderQueue.Geometry); _bodyMat.SetFloat(IsGroundId, 0f);
                _groundMat = NewMaterial(body, "SpireGround", (int)RenderQueue.Geometry - 10); _groundMat.SetFloat(IsGroundId, 1f);
            }
            if (solid != null) _solidMat = NewMaterial(solid, "SpireSolid", (int)RenderQueue.Geometry + 1);
            if (lines != null) _lineMat = NewMaterial(lines, "SpireLines", (int)RenderQueue.Transparent);
        }

        static Material NewMaterial(Shader s, string name, int queue)
        {
            return new Material(s) { name = name, hideFlags = HideFlags.HideAndDontSave, renderQueue = queue };
        }

        void ReleaseMeshes()
        {
            foreach (var m in _meshes) Kill(m);
            _meshes.Clear(); _calls.Clear(); _bodyMesh = null;
        }
        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }

        Mesh Keep(Mesh m) { if (m != null) _meshes.Add(m); return m; }

        /// <summary>Builds the tower's meshes. instanced: draw repeated ornament as one mesh and its turns; minInstances: how often it must repeat for that.</summary>
        public void Set(SpireDef def, bool instanced, int minInstances = 3)
        {
            var t0 = System.Diagnostics.Stopwatch.StartNew();
            ReleaseMeshes(); stats = new Stats();
            _bodyMesh = Keep(SpireMeshes.Body(def.body, "SpireBody")); stats.bodyTriangles = def.body.indices.Length / 3;

            // the placements of each group, in order
            var groups = new List<List<SpirePlacement>>(def.groups);
            for (int i = 0; i < def.groups; i++) groups.Add(null);
            foreach (var p in def.placements) { if (groups[p.group] == null) groups[p.group] = new List<SpirePlacement>(); groups[p.group].Add(p); }

            var turns = new List<Vector4> { new Vector4(1f, 0f, 0f, 0f) };   // record 0: not turned
            var staticSolid = new SpireSolidSoup(); var staticLines = new SpireLineSoup();
            var own = def.options.color; var m = def.solid;
            Func<SpirePlacement, Vector4> solidLineColour = (p) => new Vector4(Mathf.Min(1f, own[0] * (float)p.weight), Mathf.Min(1f, own[1] * (float)p.weight), Mathf.Min(1f, own[2] * (float)p.weight), (float)p.weight);

            foreach (var g in groups)
            {
                if (g == null) continue;
                var f = g[0];
                bool repeat = instanced && g.Count >= Mathf.Max(2, minInstances);
                if (!repeat)
                {
                    foreach (var p in g)
                    {
                        if (p.solid) { staticSolid.Add(m, p.vertexStart, p.vertexCount, p.indexStart, p.indexCount); staticLines.Add(m.lines, p.solidLineStart, p.solidLineCount, solidLineColour(p)); }
                        else staticLines.Add(def.linePositions, def.lineColors, p.lineStart, p.lineCount, (float)p.weight);
                    }
                    continue;
                }
                int first = turns.Count;
                for (int i = 0; i < g.Count; i++)
                {
                    double t = g[i].turn - f.turn;
                    turns.Add(new Vector4((float)Math.Cos(t), (float)Math.Sin(t), (float)((i * 0.61803398875) % 1.0), 0f));
                }
                stats.groupsInstanced++; stats.instances += g.Count;
                var lines = new SpireLineSoup();
                if (f.solid)
                {
                    var solid = new SpireSolidSoup(); solid.Add(m, f.vertexStart, f.vertexCount, f.indexStart, f.indexCount);
                    var sm = Keep(solid.ToMesh("SpireSolid " + f.sec + " " + f.part.id));
                    if (sm != null) { _calls.Add(new Call { mesh = sm, lines = false, first = first, count = g.Count, primitives = solid.Triangles }); stats.uniqueTriangles += solid.Triangles; stats.drawnTriangles += solid.Triangles * g.Count; }
                    lines.Add(m.lines, f.solidLineStart, f.solidLineCount, solidLineColour(f));
                }
                else lines.Add(def.linePositions, def.lineColors, f.lineStart, f.lineCount, (float)f.weight);
                var lm = Keep(lines.ToMesh("SpireLines " + f.sec + " " + f.part.id));
                if (lm != null) { _calls.Add(new Call { mesh = lm, lines = true, first = first, count = g.Count, primitives = lines.Segments }); stats.uniqueSegments += lines.Segments; stats.drawnSegments += lines.Segments * g.Count; }
            }

            // the lines no placement owns: level lines, spun edges, arches, the gate's frame, plain pilasters and drops
            int at = 0, total = def.linePositions.Length / 6;
            foreach (var p in def.placements)
            {
                if (p.lineStart > at) staticLines.Add(def.linePositions, def.lineColors, at, p.lineStart - at, 0.8f);
                at = Math.Max(at, p.lineStart + p.lineCount);
            }
            if (total > at) staticLines.Add(def.linePositions, def.lineColors, at, total - at, 0.8f);

            var ss = Keep(staticSolid.ToMesh("SpireSolid rest"));
            if (ss != null) { _calls.Insert(0, new Call { mesh = ss, lines = false, first = 0, count = 1, primitives = staticSolid.Triangles }); stats.uniqueTriangles += staticSolid.Triangles; stats.drawnTriangles += staticSolid.Triangles; }
            var sl = Keep(staticLines.ToMesh("SpireLines rest"));
            if (sl != null) { _calls.Add(new Call { mesh = sl, lines = true, first = 0, count = 1, primitives = staticLines.Segments }); stats.uniqueSegments += staticLines.Segments; stats.drawnSegments += staticLines.Segments; }

            _turnCount = turns.Count;
            if (_turnData.Length < _turnCount) { int cap = 64; while (cap < _turnCount) cap *= 2; _turnData = new Vector4[cap]; }
            turns.CopyTo(_turnData, 0);
            if (_turns == null || _turnCapacity < _turnData.Length)
            {
                if (_turns != null) _turns.Dispose();
                _turnCapacity = _turnData.Length;
                _turns = new GraphicsBuffer(GraphicsBuffer.Target.Structured, _turnCapacity, 16) { name = "SpireTurns" };
            }
            _turns.SetData(_turnData, 0, 0, _turnCount);
            stats.meshMs = t0.Elapsed.TotalMilliseconds;
        }

        static Vector4 V(Color c) { return new Vector4(c.r, c.g, c.b, 1f); }
        static Vector4 V(float[] c) { return new Vector4(c[0], c[1], c[2], 1f); }

        void Common(Material mat, ref SpireFrame f, bool lineWork)
        {
            if (mat == null) return;
            mat.SetBuffer(TurnsId, _turns);
            mat.SetMatrix(ToWorldId, f.toWorld);
            mat.SetVector(CamTowerId, new Vector4(f.cameraInTower.x, f.cameraInTower.y, f.cameraInTower.z, 0f));
            mat.SetVector(ParamsId, new Vector4(f.tone, f.windows ? 1f : 0f, f.seed, f.lineLift));
            mat.SetVector(DarkId, V(f.dark)); mat.SetVector(StoneId, V(f.stone)); mat.SetVector(GroundColId, V(f.groundColour)); mat.SetVector(SkyId, V(f.sky)); mat.SetVector(WarmId, V(f.warm));
            mat.SetVector(FogId, new Vector4(f.fog.x, f.fog.y, 0f, 0f));
            mat.SetVector(LineId, new Vector4(f.lineAlpha, Mathf.Max(0.25f, f.lineWidthPx), f.lineOwnColour, 0f));
            var s = f.style;
            if (s == null) { mat.SetVector(StKindId, Vector4.zero); mat.SetVectorArray(StLightsId, _lights); return; }
            mat.SetVector(StInkId, V(s.ink)); mat.SetVector(StFogId, V(s.fog)); mat.SetVector(StLineId, V(s.line)); mat.SetVector(StWarmId, V(s.warm));
            mat.SetVector(StCamId, new Vector4(f.styleCam.x, f.styleCam.y, f.styleCam.z, 0f)); mat.SetVector(StUpId, new Vector4(0f, 1f, 0f, 0f)); mat.SetVector(StSunId, new Vector4(-0.45f, 0.6f, -0.55f, 0f));
            mat.SetVectorArray(StLightsId, _lights);
            mat.SetVector(StDepthId, new Vector4(f.styleNear, f.styleFar, s.bands, s.curve));
            mat.SetVector(StLightId, new Vector4(s.roof, s.steps, s.light, lineWork ? Mathf.Clamp01(s.lineStr * Mathf.Max(0f, f.lineStrength)) : s.lineStr));
            mat.SetVector(StKindId, new Vector4(s.kindIndex, 1f, s.hatch > 0f ? s.hatch : 6f, 0f));
        }

        MaterialPropertyBlock Block(int first)
        {
            if (_blocksUsed == _blocks.Count) _blocks.Add(new MaterialPropertyBlock());
            var b = _blocks[_blocksUsed++];   // one block per draw this frame: Unity may read it after this call returns
            b.SetFloat(BaseId, first);
            return b;
        }

        void Issue(Mesh mesh, Material mat, int first, int count, ref SpireFrame f)
        {
            if (mesh == null || mat == null || count <= 0) return;
            var rp = new RenderParams(mat) { worldBounds = f.worldBounds, layer = f.layer, camera = f.onlyCamera, matProps = Block(first), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMeshPrimitives(rp, mesh, 0, count);
            stats.calls++;
        }

        /// <summary>Issues this frame's draws. groundRadius: the ground disc's radius in metres of tower space (used when frame.drawGround).</summary>
        public void Draw(ref SpireFrame f, float groundRadius)
        {
            if (!Ready || _turns == null) return;
            for (int i = 0; i < 8; i++) _lights[i] = f.lights != null && i < f.lights.Length ? f.lights[i] : Vector4.zero;
            Common(_bodyMat, ref f, false); Common(_groundMat, ref f, false); Common(_solidMat, ref f, false); Common(_lineMat, ref f, true);
            _blocksUsed = 0; stats.calls = 0;
            if (f.drawGround)
            {
                if (_groundMesh == null || Mathf.Abs(_groundRadius - groundRadius) > 1e-3f) { Kill(_groundMesh); _groundMesh = SpireMeshes.Ground(groundRadius, "SpireGround"); _groundRadius = groundRadius; }
                var gf = f; float r = groundRadius * 2.2f; gf.worldBounds = new Bounds(f.worldBounds.center, new Vector3(r, r, r) + f.worldBounds.size);
                Issue(_groundMesh, _groundMat, 0, 1, ref gf);
            }
            Issue(_bodyMesh, _bodyMat, 0, 1, ref f);
            foreach (var c in _calls)
            {
                if (c.lines && !f.drawLines) continue;
                Issue(c.mesh, c.lines ? _lineMat : _solidMat, c.first, c.count, ref f);
            }
        }

        public void Dispose()
        {
            ReleaseMeshes();
            Kill(_groundMesh); _groundMesh = null;
            if (_turns != null) { _turns.Dispose(); _turns = null; }
            Kill(_bodyMat); Kill(_groundMat); Kill(_solidMat); Kill(_lineMat);
        }
    }
}
