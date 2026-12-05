// ForgeLit — the C# side of the optional lit look (Forge/CreatureCoreLit + ShaderLibrary/ForgeLit.hlsl).
// Additive: nothing here is used unless a view asks for the lit look, and the web replica path
// (CreatureGpuData.Draw / ConfigureCoreMaterial, Forge/CreatureCore) is not touched.
//
// URP asset / renderer settings the lit look uses (Forge/Specimen/Lighting/Report URP Settings lists which are off):
//   HDR on                      emissive veins and rims above 1 are what Bloom picks up
//   Main Light: Per Pixel, Cast Shadows on, Soft Shadows on; a short Shadow Distance (about 8 to 10 for a
//                               1-unit creature) or the shadow map is too coarse for fins
//   Additional Lights: Per Pixel (Forward) or the Forward+ rendering path; the rim and fill lights are additional lights
//   Opaque Texture on           only for glass refraction (_Refraction > 0)
//   Depth Texture on            only for the depth fade of see-through looks (_DepthFade > 0)
//   Post-processing on the camera + a Volume with Bloom (threshold above 1) and Tonemapping set to NONE: the line art is laid
//                               over the picture before post-processing, and Neutral or ACES would dull it (a line at 1.0 comes
//                               out at 0.63 through Neutral). The lit cores roll their own highlights off (_Heat).
// Not supported: the Screen Space Shadows renderer feature (the cores then get no main-light shadow), light layers,
// Adaptive Probe Volumes (ambient comes from the ambient probe / SampleSH), fog.
//
// If the shader fails to compile, look first at: the URP include paths in CreatureCoreLit.shader; the
// LIGHT_LOOP_BEGIN / USE_CLUSTER_LIGHT_LOOP block in ForgeLit.hlsl (Unity 6.1+ names); GetMainLight(shadowCoord,
// positionWS, shadowMask); AmbientOcclusionFactor / GetScreenSpaceAmbientOcclusion; _LightDirection / _LightPosition
// declared in the ShadowCaster pass (delete those two lines if URP reports them as already defined).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Render
{
    public static class ForgeLit
    {
        public const string CoreShaderName = "Forge/CreatureCoreLit";

        public static readonly int EmissiveRigId = Shader.PropertyToID("_ForgeLitEmissiveRig");
        /// <summary>Global: 1 - a rig's lit amount (0, also when unset: fully lit; 1: the replica's flat shading). Multiplies the material's _LitAmount.</summary>
        public static readonly int FlatRigId = Shader.PropertyToID("_ForgeLitFlatRig");

        /// <summary>The tuning pass the material sliders below belong to. A saved material from an earlier pass is reset by <see cref="ApplyTuning"/>.</summary>
        public const float TuningVersion = 2f;

        /// <summary>
        /// Sets a Forge/CreatureCoreLit material's sliders to this pass's values (the shader's own defaults) and stamps it. Returns false,
        /// and changes nothing, when the material already carries this pass's stamp (so hand-tuned sliders are kept) unless force is set.
        /// </summary>
        public static bool ApplyTuning(Material m, bool force = false)
        {
            if (m == null || !m.HasProperty("_LitVersion")) return false;
            if (!force && m.GetFloat("_LitVersion") >= TuningVersion) return false;
            m.SetFloat("_Flatten", 1f);
            m.SetFloat("_Transmission", 1f);
            m.SetFloat("_CreaseAO", 0.7f);
            m.SetFloat("_ShadeFloor", 0.05f);
            m.SetFloat("_LitAmount", 1f);
            m.SetFloat("_RimBoost", 1f);
            m.SetFloat("_SpecBoost", 1f);
            m.SetFloat("_EmissiveHDR", 1f);
            m.SetFloat("_Heat", 0.45f);
            // off: with refraction each front layer of a see-through look REPLACES what is behind it (it writes alpha 1), which
            // flattens a creature drawn in several layers; over black there is nothing to bend anyway. For world scenes, by hand.
            m.SetFloat("_Refraction", 0f);
            m.SetFloat("_LitVersion", TuningVersion);
            return true;
        }

        static readonly string[] LookKeywords = { "_LOOK_CORE", "_LOOK_PLAIN", "_LOOK_SKIN", "_LOOK_GLASS", "_LOOK_EMBER", "_LOOK_SHELL" };

        /// <summary>True when the lit core shader exists in the project (it may still have compile errors: select the shader asset to see them).</summary>
        public static bool Available { get { return Shader.Find(CoreShaderName) != null; } }

        /// <summary>
        /// Sets a Forge/CreatureCoreLit material up for a look: the keyword and the blend state. Glass, or any look with
        /// opacity &lt; 1 (transparent = true), blends premultiplied and does not write depth. material null: the bare core.
        /// The material's own sliders (flattening, transmission, refraction, ...) are left as they are.
        /// </summary>
        public static void ConfigureCoreMaterial(Material m, ForgeLookMaterial? material, bool transparent = false)
        {
            if (m == null) return;
            int index = material.HasValue ? (int)material.Value + 1 : 0;
            for (int i = 0; i < LookKeywords.Length; i++)
            {
                if (i == index) m.EnableKeyword(LookKeywords[i]);
                else m.DisableKeyword(LookKeywords[i]);
            }
            m.SetFloat("_Look", index);
            bool blend = IsBlended(material, transparent);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)(blend ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            m.SetFloat("_ZWrite", blend ? 0f : 1f);
            m.SetFloat("_LitTransparent", blend ? 1f : 0f);
            m.renderQueue = blend ? (int)RenderQueue.Transparent : (int)RenderQueue.Geometry;
            m.SetOverrideTag("RenderType", blend ? "Transparent" : "Opaque");
        }

        /// <summary>Whether a look is drawn blended (and so casts no shadow).</summary>
        public static bool IsBlended(ForgeLookMaterial? material, bool transparent)
        {
            return transparent || material == ForgeLookMaterial.Glass;
        }

        // one property block per draw in a frame: Unity may read a block after the draw call returns
        static readonly List<MaterialPropertyBlock> Blocks = new List<MaterialPropertyBlock>();
        static int _blocksUsed, _blocksFrame = -1;

        /// <summary>
        /// CreatureGpuData.Draw for the lit look: the same run of creatures (creatureBase .. creatureBase + count - 1, buffers
        /// bound by CreatureGpuData.BindGlobals), but the draw may cast shadows and takes part in light probes.
        /// </summary>
        public static void Draw(Mesh mesh, Material material, int creatureBase, int count, Bounds worldBounds,
            int layer = 0, bool castShadows = true, Camera camera = null, int submesh = 0)
        {
            if (mesh == null || material == null || count <= 0) return;
            if (_blocksFrame != Time.frameCount) { _blocksFrame = Time.frameCount; _blocksUsed = 0; }
            if (_blocksUsed >= 64) _blocksUsed = 0;   // several updates inside one frame (a still being rendered): reuse
            if (_blocksUsed == Blocks.Count) Blocks.Add(new MaterialPropertyBlock());
            var mpb = Blocks[_blocksUsed++];
            mpb.SetFloat(CreatureGpuData.CreatureBaseId, creatureBase);
            var rp = new RenderParams(material)
            {
                worldBounds = worldBounds,
                layer = layer,
                camera = camera,
                matProps = mpb,
                shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                receiveShadows = true,
            };
            Graphics.RenderMeshPrimitives(rp, mesh, submesh, count);
        }
    }
}
