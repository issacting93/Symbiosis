// CreatureGpuData — owns the GPU buffers every Forge creature shader reads, and binds them globally.
//
//   _ForgeSpine      StructuredBuffer<ForgeSpinePoint>  maxCreatures * 20      (rewritten every frame)
//   _ForgeCreatures  StructuredBuffer<ForgeCreature>    maxCreatures           (rewritten every frame)
//   _ForgeBones      StructuredBuffer<float4x4>         maxBones               (rewritten every frame)
//   _ForgeLooks      StructuredBuffer<ForgeLookData>    maxSpecies             (rewritten when a look changes)
//   _ForgeRigs       StructuredBuffer<ForgeRig>         maxSpecies             (rewritten when a rig changes)
//   _ForgeParts      StructuredBuffer<ForgePart>        maxParts               (rewritten when a rig changes)
//
// Layouts must match ForgeDeform.hlsl / ForgeLook.hlsl; see README.md. Plain class (no MonoBehaviour) so the
// simulation side can own it; call Dispose() when done.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Render
{
    public enum ForgeLookMaterial { Plain = 0, Skin = 1, Glass = 2, Ember = 3, Shell = 4 }
    public enum ForgeLookPattern { None = 0, Spots = 1, Bands = 2, Veins = 3, Koi = 4, Scales = 5 }

    [StructLayout(LayoutKind.Sequential)]
    public struct ForgeSpinePoint
    {
        public Vector3 position;   // world space
        public float roll;         // radians about the tangent
        public Vector3 tangent;    // world space, head -> tail, need not be normalized
        public float pad;
        public const int Stride = 32;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ForgeCreatureGpu
    {
        public float scale;        // world units per mesh offset unit
        public float dim;          // 0..1 brightness (web prm.w)
        public float alert;        // 0..1
        public float fade;         // 0..1 alpha of the solid
        public uint species;       // index into the look buffer and the rig buffer
        public uint boneBase;      // first bone in the bone buffer
        public float phase;        // web prm.x: the swim phase the fins beat on
        public float seed;
        // the web's mood values (FISH_VS mood / mood2), read by the per-vertex fin and wing motion (mode -2 vertices).
        // NOTE flap and wings are factors: a creature left at 0 has still fins. Use ForgeCreatureGpu.Calm() as the base.
        public float tuck;         // mood.x
        public float turn;         // mood.y (turnS, -1..1)
        public float puff;         // mood.z
        public float glide;        // mood2.x
        public float flap;         // mood2.y (1: full beat)
        public float wings;        // render.wings (1)
        public float pad0, pad1;
        public const int Stride = 64;

        /// <summary>A creature at rest in the open: full brightness, opaque, fins beating at full, nothing tucked.</summary>
        public static ForgeCreatureGpu Calm(float scale, uint species = 0, float phase = 0f, float seed = 0f)
        {
            return new ForgeCreatureGpu { scale = scale, dim = 1f, fade = 1f, species = species, phase = phase, seed = seed, flap = 1f, wings = 1f };
        }
    }

    /// <summary>One row of a species' part table (the web's uParts row; SpeciesData.parts[i]). Matches ForgePart in ForgeDeform.hlsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ForgePartGpu
    {
        public Vector4 A;      // group, side sign, anchor x, anchor y
        public Vector4 B;      // gradient y0, gradient y1, tex1[0], tex1[1]
        public Vector4 R;      // beat amplitude, beat phase, parent (-1 none), spineY
        public Vector4 pose;   // four keyed pose angles
        public const int Stride = 64;
    }

    /// <summary>A species' rig constants (the web's uBY0, uLEN, uKeyT, uKeyN, uWing). Matches ForgeRig in ForgeDeform.hlsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ForgeRigGpu
    {
        public Vector4 keyT;
        public float by0, len, wing, keyN;
        public uint partBase, partCount;
        public float pad0, pad1;
        public const int Stride = 48;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ForgeLookGpu
    {
        // sRGB-encoded 0..1 (hex / 255), NOT linearized: the shader does its maths on display values like the web.
        public Vector4 body, shade, glow, line, accent;
        public float vein, veinSize, veinSeed, fresnel;
        public float opacity, emissive, pattern, tint;
        public float lineRaise, iris, material, hasLook;
        public const int Stride = 128;

        static Vector4 Hex(string h)
        {
            if (!string.IsNullOrEmpty(h) && h[0] != '#') h = "#" + h;
            // TryParseHtmlString returns the raw 0..1 values with no colour-space conversion: what we want.
            return ColorUtility.TryParseHtmlString(h, out var c) ? new Vector4(c.r, c.g, c.b, 1f) : new Vector4(1f, 0f, 1f, 1f);
        }

        /// <summary>
        /// A look as packages/kit/data/creature-looks.json stores it. Defaults are the web's makeLook() defaults
        /// (vein 0.6, veinSize 1, fresnel 0.5, opacity 1, emissive 0, tint 0; seed = veinSeed ?? species index + 1).
        /// colors: body, shade, glow, line, accent as "#rrggbb". lineRaise: the core's deepest height * 1.05
        /// (world units at scale 1), 0 when the species has no core. iris: 0.16 for a species wearing a look
        /// (web render.lookIris), 1 for a bare core.
        /// </summary>
        public static ForgeLookGpu FromLook(string[] colors, ForgeLookMaterial material, ForgeLookPattern pattern,
            float vein = 0.6f, float veinSize = 1f, float veinSeed = 1f, float fresnel = 0.5f, float opacity = 1f,
            float emissive = 0f, float tint = 0f, float lineRaise = 0f, float iris = 0.16f, bool hasLook = true)
        {
            if (colors == null || colors.Length < 5) throw new ArgumentException("a look needs five colours", nameof(colors));
            return new ForgeLookGpu
            {
                body = Hex(colors[0]), shade = Hex(colors[1]), glow = Hex(colors[2]), line = Hex(colors[3]), accent = Hex(colors[4]),
                vein = vein, veinSize = veinSize, veinSeed = veinSeed, fresnel = fresnel,
                opacity = opacity, emissive = emissive, pattern = (float)pattern, tint = tint,
                lineRaise = lineRaise, iris = iris, material = (float)material, hasLook = hasLook ? 1f : 0f,
            };
        }
    }

    public sealed class CreatureGpuData : IDisposable
    {
        public const int SpineK = 20;   // pinned, as on the web (ecology-render.js K)

        public static readonly int SpineId = Shader.PropertyToID("_ForgeSpine");
        public static readonly int CreaturesId = Shader.PropertyToID("_ForgeCreatures");
        public static readonly int BonesId = Shader.PropertyToID("_ForgeBones");
        public static readonly int LooksId = Shader.PropertyToID("_ForgeLooks");
        public static readonly int CreatureBaseId = Shader.PropertyToID("_ForgeCreatureBase");
        public static readonly int TimeId = Shader.PropertyToID("_ForgeTime");
        public static readonly int IrisId = Shader.PropertyToID("_ForgeIris");
        public static readonly int IrisModeId = Shader.PropertyToID("_ForgeIrisMode");
        public static readonly int LightDirId = Shader.PropertyToID("_ForgeLightDir");
        public static readonly int CoreBrightId = Shader.PropertyToID("_ForgeCoreBright");
        public static readonly int RigsId = Shader.PropertyToID("_ForgeRigs");
        public static readonly int PartsId = Shader.PropertyToID("_ForgeParts");
        public static readonly int GlowId = Shader.PropertyToID("_ForgeGlow");

        // render knobs (web frame() render.* defaults)
        public float Iris = 0.95f;
        public int IrisMode = 0;
        public float CoreBrightness = 1f;
        /// <summary>The lines' halo (web render.glow; Specimen: 0 Off, 0.4 Soft, 1.1 Full). Read by ForgeDisplayFeature.</summary>
        public float Glow = 0f;
        /// <summary>
        /// Unit vector TOWARD the key light. Default: the web's fixed light (-0.3, -0.42, -0.86) for a creature heading along
        /// world +Z (web (x, y, z) -> Unity (-x, -z, y)). Use WebLight() for another heading.
        /// </summary>
        public Vector3 LightDirection = new Vector3(0.3f, 0.86f, -0.42f).normalized;

        /// <summary>
        /// The web's key light in the frame of a creature drawn heading along +Z, when the web creature heads at
        /// headingRadians in the tank (atan2(dy, dx) of its nose from its middle). The web's light is fixed in the tank,
        /// so it turns round the creature as the creature turns. heading = PI / 2 gives the default.
        /// </summary>
        public static Vector3 WebLight(double headingRadians)
        {
            const double lx = -0.3, ly = -0.42, lz = -0.86;
            double ch = System.Math.Cos(headingRadians), sh = System.Math.Sin(headingRadians);
            return new Vector3((float)-(lx * sh - ly * ch), (float)-lz, (float)(lx * ch + ly * sh)).normalized;
        }

        public readonly int MaxCreatures, MaxBones, MaxSpecies, MaxParts;
        public readonly ForgeSpinePoint[] Spine;
        public readonly ForgeCreatureGpu[] Creatures;
        public readonly Matrix4x4[] Bones;
        public readonly ForgeLookGpu[] Looks;
        public readonly ForgeRigGpu[] Rigs;
        public readonly ForgePartGpu[] Parts;

        GraphicsBuffer _spine, _creatures, _bones, _looks, _rigs, _parts;
        bool _looksDirty = true, _rigsDirty = true;
        readonly List<MaterialPropertyBlock> _blocks = new List<MaterialPropertyBlock>();
        int _blocksUsed;

        public GraphicsBuffer SpineBuffer => _spine;
        public GraphicsBuffer CreatureBuffer => _creatures;
        public GraphicsBuffer BoneBuffer => _bones;
        public GraphicsBuffer LookBuffer => _looks;

        public CreatureGpuData(int maxCreatures, int maxBones, int maxSpecies, int maxParts = 256)
        {
            MaxParts = Mathf.Max(1, maxParts);
            Rigs = new ForgeRigGpu[Mathf.Max(1, maxSpecies)];
            Parts = new ForgePartGpu[MaxParts];
            for (int i = 0; i < Rigs.Length; i++) Rigs[i].len = 1f;
            MaxCreatures = Mathf.Max(1, maxCreatures);
            MaxBones = Mathf.Max(1, maxBones);
            MaxSpecies = Mathf.Max(1, maxSpecies);
            Spine = new ForgeSpinePoint[MaxCreatures * SpineK];
            Creatures = new ForgeCreatureGpu[MaxCreatures];
            Bones = new Matrix4x4[MaxBones];
            for (int i = 0; i < Bones.Length; i++) Bones[i] = Matrix4x4.identity;
            Looks = new ForgeLookGpu[MaxSpecies];

            _spine = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Spine.Length, ForgeSpinePoint.Stride) { name = "ForgeSpine" };
            _creatures = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxCreatures, ForgeCreatureGpu.Stride) { name = "ForgeCreatures" };
            _bones = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxBones, 64) { name = "ForgeBones" };
            _looks = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxSpecies, ForgeLookGpu.Stride) { name = "ForgeLooks" };
            Debug.Assert(Marshal.SizeOf<ForgeSpinePoint>() == ForgeSpinePoint.Stride);
            Debug.Assert(Marshal.SizeOf<ForgeCreatureGpu>() == ForgeCreatureGpu.Stride);
            Debug.Assert(Marshal.SizeOf<ForgeLookGpu>() == ForgeLookGpu.Stride);
            _rigs = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Rigs.Length, ForgeRigGpu.Stride) { name = "ForgeRigs" };
            _parts = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxParts, ForgePartGpu.Stride) { name = "ForgeParts" };
            Debug.Assert(Marshal.SizeOf<ForgeRigGpu>() == ForgeRigGpu.Stride);
            Debug.Assert(Marshal.SizeOf<ForgePartGpu>() == ForgePartGpu.Stride);
            _bones.SetData(Bones);
            _rigs.SetData(Rigs);
            _parts.SetData(Parts);
        }

        // ---- writing -------------------------------------------------------------------------------------

        public void SetSpinePoint(int creature, int k, Vector3 position, Vector3 tangent, float roll)
        {
            Spine[creature * SpineK + k] = new ForgeSpinePoint { position = position, tangent = tangent, roll = roll };
        }

        /// <summary>Positions only; tangents by central difference, exactly as the web's tanAt() did on the GPU.</summary>
        public void SetSpine(int creature, Vector3[] positions, float[] rolls)
        {
            int b = creature * SpineK;
            for (int k = 0; k < SpineK; k++)
            {
                Spine[b + k].position = positions[k];
                Spine[b + k].roll = rolls != null ? rolls[k] : 0f;
            }
            ComputeTangents(creature);
        }

        /// <summary>web tanAt(i) = normalize(S(i+1) - S(i-1) + (1e-5, 0, 0)), indices clamped to the spine.</summary>
        public void ComputeTangents(int creature)
        {
            int b = creature * SpineK;
            for (int k = 0; k < SpineK; k++)
            {
                Vector3 t = Spine[b + Mathf.Min(SpineK - 1, k + 1)].position - Spine[b + Mathf.Max(0, k - 1)].position;
                t.x += 1e-5f;
                Spine[b + k].tangent = t.normalized;
            }
        }

        public void SetCreature(int creature, in ForgeCreatureGpu data) => Creatures[creature] = data;
        public void SetBone(int index, in Matrix4x4 m) => Bones[index] = m;

        public void SetLook(int species, in ForgeLookGpu look)
        {
            Looks[species] = look;
            _looksDirty = true;
        }

        /// <summary>
        /// A species' rig: its constants and its part rows, written at partBase .. partBase + parts.Length - 1 of the part
        /// buffer (rig.partBase and rig.partCount are set here). Needed by every mode -2 (web rig) vertex and by the lines.
        /// </summary>
        public void SetRig(int species, ForgeRigGpu rig, ForgePartGpu[] parts, int partBase = 0)
        {
            int n = parts != null ? parts.Length : 0;
            if (partBase < 0 || partBase + n > MaxParts) throw new ArgumentException("the part buffer holds " + MaxParts + " parts; this rig needs " + (partBase + n), nameof(parts));
            for (int i = 0; i < n; i++) Parts[partBase + i] = parts[i];
            rig.partBase = (uint)partBase;
            rig.partCount = (uint)n;
            if (!(rig.len > 0f)) rig.len = 1f;
            Rigs[species] = rig;
            _rigsDirty = true;
        }

        // ---- per frame -----------------------------------------------------------------------------------

        /// <summary>Uploads the first creatureCount creatures, boneCount bones, and the looks if changed.</summary>
        public void Upload(int creatureCount, int boneCount)
        {
            creatureCount = Mathf.Clamp(creatureCount, 0, MaxCreatures);
            boneCount = Mathf.Clamp(boneCount, 0, MaxBones);
            if (creatureCount > 0)
            {
                _spine.SetData(Spine, 0, 0, creatureCount * SpineK);
                _creatures.SetData(Creatures, 0, 0, creatureCount);
            }
            if (boneCount > 0) _bones.SetData(Bones, 0, 0, boneCount);
            if (_looksDirty)
            {
                _looks.SetData(Looks);
                _looksDirty = false;
            }
            if (_rigsDirty)
            {
                _rigs.SetData(Rigs);
                _parts.SetData(Parts);
                _rigsDirty = false;
            }
        }

        /// <summary>Binds every buffer and render knob as shader globals. time: seconds (the web's t).</summary>
        public void BindGlobals(float time)
        {
            Shader.SetGlobalBuffer(SpineId, _spine);
            Shader.SetGlobalBuffer(CreaturesId, _creatures);
            Shader.SetGlobalBuffer(BonesId, _bones);
            Shader.SetGlobalBuffer(LooksId, _looks);
            Shader.SetGlobalBuffer(RigsId, _rigs);
            Shader.SetGlobalBuffer(PartsId, _parts);
            Shader.SetGlobalFloat(GlowId, Mathf.Max(0f, Glow));
            Shader.SetGlobalFloat(TimeId, time);
            Shader.SetGlobalFloat(IrisId, Iris);
            Shader.SetGlobalFloat(IrisModeId, IrisMode);
            Shader.SetGlobalFloat(CoreBrightId, CoreBrightness);
            Vector3 l = LightDirection.sqrMagnitude > 1e-8f ? LightDirection.normalized : Vector3.up;
            Shader.SetGlobalVector(LightDirId, new Vector4(l.x, l.y, l.z, 0f));
        }

        // ---- drawing -------------------------------------------------------------------------------------

        /// <summary>Call once per frame before the Draw calls (recycles the per-draw property blocks).</summary>
        public void BeginFrame() => _blocksUsed = 0;

        /// <summary>
        /// One draw of `count` creatures that share a mesh and material, creatures creatureBase .. creatureBase+count-1
        /// (the web's "run" of same-species creatures: uRow0 + gl_InstanceID). worldBounds must enclose them all —
        /// the mesh's own bounds mean nothing, its vertices are spine-frame offsets.
        /// </summary>
        public void Draw(Mesh mesh, Material material, int creatureBase, int count, Bounds worldBounds,
            int layer = 0, Camera camera = null, int submesh = 0)
        {
            if (mesh == null || material == null || count <= 0) return;
            if (_blocksUsed == _blocks.Count) _blocks.Add(new MaterialPropertyBlock());
            var mpb = _blocks[_blocksUsed++];   // one block per draw this frame: Unity may read it after this call returns
            mpb.SetFloat(CreatureBaseId, creatureBase);
            var rp = new RenderParams(material)
            {
                worldBounds = worldBounds,
                layer = layer,
                camera = camera,
                matProps = mpb,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderMeshPrimitives(rp, mesh, submesh, count);
        }

        // ---- materials -----------------------------------------------------------------------------------

        static readonly string[] LookKeywords = { "_LOOK_CORE", "_LOOK_PLAIN", "_LOOK_SKIN", "_LOOK_GLASS", "_LOOK_EMBER", "_LOOK_SHELL" };

        /// <summary>
        /// Sets a Forge/CreatureCore material up for a look: the keyword, and the blend state. Glass, or any look
        /// with opacity &lt; 1 or a creature fading (pass transparent = true), is blended over and does not write depth,
        /// as on the web. _SrcBlend / _DstBlend are the display pass's (the web's own blend); the forward fallback pass
        /// always writes premultiplied colour. material null => the bare core (_LOOK_CORE).
        /// </summary>
        public static void ConfigureCoreMaterial(Material m, ForgeLookMaterial? material, bool transparent = false)
        {
            int index = material.HasValue ? (int)material.Value + 1 : 0;
            for (int i = 0; i < LookKeywords.Length; i++)
            {
                if (i == index) m.EnableKeyword(LookKeywords[i]);
                else m.DisableKeyword(LookKeywords[i]);
            }
            m.SetFloat("_Look", index);
            bool blend = transparent || material == ForgeLookMaterial.Glass;
            m.SetFloat("_SrcBlend", (float)(blend ? BlendMode.SrcAlpha : BlendMode.One));
            m.SetFloat("_DstBlend", (float)(blend ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            m.SetFloat("_ZWrite", blend ? 0f : 1f);
            m.renderQueue = blend ? (int)RenderQueue.Transparent : (int)RenderQueue.Geometry;
            m.SetOverrideTag("RenderType", blend ? "Transparent" : "Opaque");
        }

        public void Dispose()
        {
            _spine?.Dispose(); _spine = null;
            _creatures?.Dispose(); _creatures = null;
            _bones?.Dispose(); _bones = null;
            _looks?.Dispose(); _looks = null;
            _rigs?.Dispose(); _rigs = null;
            _parts?.Dispose(); _parts = null;
        }
    }
}
