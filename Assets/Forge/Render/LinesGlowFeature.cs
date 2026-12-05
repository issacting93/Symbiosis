// LinesGlowFeature — the creature lines' bloom (web frame(): render.glow).
//
//   1. draw every renderer whose shader has a "ForgeLinesGlow" pass (Forge/CreatureLines) into a downsampled
//      buffer cleared to black, no depth test, BlendOp Max, x6 width, alpha 0.22
//   2. blur it: the web's separable 5-tap Gaussian, H V H V with the step doubled the second time
//   3. composite onto the camera colour additively: c = glow * gain; c / (1 + c)
//
// SUPERSEDED by ForgeDisplayFeature, which adds the halo in display values as the web does (this one adds it
// in linear, which is stronger than the web's). Do not run both. Kept for a renderer that cannot run the display
// feature. Its glow now defaults to 0 (the Specimen page's default is Off).
//
// URP 17 RenderGraph only (RecordRenderGraph). Add it to the Universal Renderer Data asset and assign
// "Hidden/Forge/LinesGlow" (Shaders/LinesGlowBlur.shader) to Blur Shader so it is included in builds.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Forge.Render
{
    public sealed class LinesGlowFeature : ScriptableRendererFeature
    {
        [System.Serializable]
        public sealed class Settings
        {
            public RenderPassEvent passEvent = RenderPassEvent.AfterRenderingTransparents;
            [Tooltip("Only renderers on these layers glow.")]
            public LayerMask layers = ~0;
            [Tooltip("Glow buffer size = camera size / this. The web used 4; the agreed Unity design is 2 (half res).")]
            [Range(1, 8)] public int downsample = 2;
            [Tooltip("web render.glow; the composite gain is glow * 1.1. The Specimen page's default is 0 (Off); Soft is 0.4, Full 1.1.")]
            [Min(0f)] public float glow = 0f;
            [Tooltip("Hidden/Forge/LinesGlow. Assign it so the shader is included in player builds.")]
            public Shader blurShader;
        }

        public Settings settings = new Settings();

        Material _material;
        LinesGlowPass _pass;

        public override void Create()
        {
            if (settings.blurShader == null) settings.blurShader = Shader.Find("Hidden/Forge/LinesGlow");
            if (settings.blurShader != null && (_material == null || _material.shader != settings.blurShader))
            {
                CoreUtils.Destroy(_material);
                _material = CoreUtils.CreateEngineMaterial(settings.blurShader);
            }
            _pass = new LinesGlowPass { renderPassEvent = settings.passEvent };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (_material == null || _pass == null || settings.glow <= 0f) return;
            _pass.renderPassEvent = settings.passEvent;
            _pass.Setup(_material, settings);
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_material);
            _material = null;
        }

        // -----------------------------------------------------------------------------------------------------
        sealed class LinesGlowPass : ScriptableRenderPass
        {
            static readonly ShaderTagId GlowTag = new ShaderTagId("ForgeLinesGlow");
            static readonly int TexelId = Shader.PropertyToID("_ForgeGlowTexel");
            static readonly int GainId = Shader.PropertyToID("_ForgeGlowGain");

            const int PassBlurH1 = 0, PassBlurV1 = 1, PassBlurH2 = 2, PassBlurV2 = 3, PassComposite = 4;

            Material _material;
            Settings _settings;

            public void Setup(Material material, Settings settings)
            {
                _material = material;
                _settings = settings;
            }

            sealed class DrawData
            {
                public RendererListHandle list;
            }

            sealed class BlitData
            {
                public TextureHandle source;
                public Material material;
                public int pass;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var cameraData = frameData.Get<UniversalCameraData>();
                var renderingData = frameData.Get<UniversalRenderingData>();
                var lightData = frameData.Get<UniversalLightData>();

                if (_material == null) return;
                if (cameraData.cameraType == CameraType.Preview || cameraData.cameraType == CameraType.Reflection) return;
                if (resources.isActiveTargetBackBuffer) return;   // cannot blend into the back buffer from here

                // the glow buffer: downsampled, no depth, no MSAA, HDR-capable so MAX keeps values > 1 in check
                var desc = cameraData.cameraTargetDescriptor;
                int ds = Mathf.Max(1, _settings.downsample);
                desc.width = Mathf.Max(1, desc.width / ds);
                desc.height = Mathf.Max(1, desc.height / ds);
                desc.msaaSamples = 1;
                desc.depthBufferBits = 0;
                desc.colorFormat = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
                    ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;

                TextureHandle glowA = UniversalRenderer.CreateRenderGraphTexture(renderGraph, desc, "_ForgeGlowA", true, FilterMode.Bilinear, TextureWrapMode.Clamp);
                TextureHandle glowB = UniversalRenderer.CreateRenderGraphTexture(renderGraph, desc, "_ForgeGlowB", false, FilterMode.Bilinear, TextureWrapMode.Clamp);

                _material.SetVector(TexelId, new Vector4(1f / desc.width, 1f / desc.height, desc.width, desc.height));
                _material.SetFloat(GainId, _settings.glow * 1.1f);

                // 1. the lines, wide and faint, into glowA (cleared to black on first use)
                using (var builder = renderGraph.AddRasterRenderPass<DrawData>("Forge Lines Glow: draw", out var data))
                {
                    var drawing = RenderingUtils.CreateDrawingSettings(GlowTag, renderingData, cameraData, lightData, SortingCriteria.None);
                    var filtering = new FilteringSettings(RenderQueueRange.all, _settings.layers);
                    var listParams = new RendererListParams(renderingData.cullResults, drawing, filtering);
                    data.list = renderGraph.CreateRendererList(listParams);
                    builder.UseRendererList(data.list);
                    builder.SetRenderAttachment(glowA, 0, AccessFlags.Write);
                    builder.SetRenderFunc((DrawData d, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(d.list));
                }

                // 2. blur: A -> B (H1), B -> A (V1), A -> B (H2), B -> A (V2)
                AddBlit(renderGraph, "Forge Lines Glow: blur H1", glowA, glowB, PassBlurH1, AccessFlags.Write);
                AddBlit(renderGraph, "Forge Lines Glow: blur V1", glowB, glowA, PassBlurV1, AccessFlags.Write);
                AddBlit(renderGraph, "Forge Lines Glow: blur H2", glowA, glowB, PassBlurH2, AccessFlags.Write);
                AddBlit(renderGraph, "Forge Lines Glow: blur V2", glowB, glowA, PassBlurV2, AccessFlags.Write);

                // 3. composite, additive, over what the camera has drawn so far (ReadWrite: keep its contents)
                AddBlit(renderGraph, "Forge Lines Glow: composite", glowA, resources.activeColorTexture, PassComposite, AccessFlags.ReadWrite);
            }

            void AddBlit(RenderGraph renderGraph, string name, TextureHandle source, TextureHandle destination, int pass, AccessFlags destinationAccess)
            {
                using (var builder = renderGraph.AddRasterRenderPass<BlitData>(name, out var data))
                {
                    data.source = source;
                    data.material = _material;
                    data.pass = pass;
                    builder.UseTexture(source, AccessFlags.Read);
                    builder.SetRenderAttachment(destination, 0, destinationAccess);
                    builder.SetRenderFunc((BlitData d, RasterGraphContext ctx) =>
                        Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), d.material, d.pass));
                }
            }
        }
    }
}
