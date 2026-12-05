// ForgeDisplayFeature — draws the Forge creatures the way the web page does: into a buffer of DISPLAY values.
//
// Why. The web renderer (packages/render/ecology-render.js frame()) draws every creature into an 8-bit RGBA
// buffer cleared to (0, 0, 0, 0), in sRGB display values, and blends there: a glass core over whatever is behind
// it (SRC_ALPHA, ONE_MINUS_SRC_ALPHA), the halo added on top (ONE, ONE). A linear HDR camera target cannot
// reproduce those blends per fragment: half-transparent glass comes out about half as bright again, and an
// added glow far too strong. This feature gives the creatures the web's buffer:
//
//   0. "begin": sets _ForgeDisplayActive, so the creature shaders' forward fallback passes draw nothing
//   1. (glow > 0) the lines' "ForgeLinesGlow" pass into a 1/4-size buffer: x6 width, alpha 0.22, BlendOp Max;
//      then the web's blur, H V H V with the step doubled the second time
//   2. every "ForgeDisplay" pass (Forge/CreatureLines, Forge/CreatureCore) into an R8G8B8A8_UNorm buffer the
//      size of the camera target, depth-tested and depth-written against the CAMERA's depth (so the scene hides
//      a creature, and a creature's lines sit on its own core): opaque queue, then transparent queue
//   3. (glow > 0) the blurred halo added into that buffer: c = glow * gain; c / (1 + c)   (web GLOW_COMP_FS)
//   4. the buffer laid over the camera colour, converted once: rgb = sRGB -> linear, and the scene behind is
//      dimmed by (1 - coverage)^2.2. Over the Specimen scene's black background this is exactly the web's
//      picture; over a lit scene the creatures' own colours and blends are still the web's, and only the mix
//      with the scene at half-covered pixels is approximate.
//   5. "end": clears _ForgeDisplayActive (cameras drawn by a renderer without this feature use the fallback).
//
// The glow amount is the shader global _ForgeGlow (web render.glow; Specimen: 0 Off, 0.4 Soft, 1.1 Full), set by
// CreatureGpuData.BindGlobals from CreatureGpuData.Glow. 0 skips steps 1 and 3.
//
// URP 17 RenderGraph only. Add it to the Universal Renderer Data asset (Forge/Specimen/Install Display Feature
// does it) and keep an intermediate colour texture (HDR on the camera, or post-processing, gives one): when the
// camera draws straight to the back buffer the feature stands aside and the fallback passes draw.
// It replaces LinesGlowFeature: do not run both, or the halo is added twice.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Forge.Render
{
    public sealed class ForgeDisplayFeature : ScriptableRendererFeature
    {
        [System.Serializable]
        public sealed class Settings
        {
            [Tooltip("Only renderers on these layers are drawn into the display buffer.")]
            public LayerMask layers = ~0;
            [Tooltip("Halo buffer size = camera size / this. The web uses 4.")]
            [Range(1, 8)] public int glowDownsample = 4;
            [Tooltip("Hidden/Forge/Display. Assign it so the shader is included in player builds.")]
            public Shader displayShader;
            [Tooltip("Hidden/Forge/LinesGlow (the halo's blur). Assign it so the shader is included in player builds.")]
            public Shader glowShader;
        }

        public Settings settings = new Settings();

        public static readonly int ActiveId = Shader.PropertyToID("_ForgeDisplayActive");
        public static readonly int GlowId = Shader.PropertyToID("_ForgeGlow");

        /// <summary>Time.frameCount of the last frame a camera was drawn through this feature (0: never). For status text only.</summary>
        public static int LastFrameUsed;

        Material _display, _glow;
        FlagPass _begin, _end;
        DisplayPass _pass;

        public override void Create()
        {
            if (settings.displayShader == null) settings.displayShader = Shader.Find("Hidden/Forge/Display");
            if (settings.glowShader == null) settings.glowShader = Shader.Find("Hidden/Forge/LinesGlow");
            if (settings.displayShader != null && (_display == null || _display.shader != settings.displayShader))
            {
                CoreUtils.Destroy(_display);
                _display = CoreUtils.CreateEngineMaterial(settings.displayShader);
            }
            if (settings.glowShader != null && (_glow == null || _glow.shader != settings.glowShader))
            {
                CoreUtils.Destroy(_glow);
                _glow = CoreUtils.CreateEngineMaterial(settings.glowShader);
            }
            _begin = new FlagPass(1f, "Forge Display: begin") { renderPassEvent = RenderPassEvent.BeforeRenderingOpaques };
            _pass = new DisplayPass { renderPassEvent = RenderPassEvent.AfterRenderingTransparents };
            _end = new FlagPass(0f, "Forge Display: end") { renderPassEvent = RenderPassEvent.AfterRenderingTransparents };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (_display == null || _pass == null) return;
            _pass.Setup(_display, _glow, settings, Mathf.Max(0f, Shader.GetGlobalFloat(GlowId)));
            renderer.EnqueuePass(_begin);
            renderer.EnqueuePass(_pass);
            renderer.EnqueuePass(_end);   // same event as the display pass, enqueued after it: runs after it
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_display);
            CoreUtils.Destroy(_glow);
            _display = null;
            _glow = null;
        }

        // The begin, display and end passes must agree on whether this camera is drawn through the buffer.
        static bool Skips(UniversalCameraData cameraData, UniversalResourceData resources)
        {
            if (cameraData.cameraType == CameraType.Preview || cameraData.cameraType == CameraType.Reflection) return true;
            return resources.isActiveTargetBackBuffer;   // nothing to read back from or blend into
        }

        // -----------------------------------------------------------------------------------------------------
        // Sets _ForgeDisplayActive for the passes that follow.
        sealed class FlagPass : ScriptableRenderPass
        {
            readonly float _value;
            readonly string _name;

            public FlagPass(float value, string name)
            {
                _value = value;
                _name = name;
            }

            sealed class FlagData
            {
                public float value;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var cameraData = frameData.Get<UniversalCameraData>();
                if (Skips(cameraData, resources)) return;

                using (var builder = renderGraph.AddUnsafePass<FlagData>(_name, out var data))
                {
                    data.value = _value;
                    builder.AllowPassCulling(false);
                    builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc((FlagData d, UnsafeGraphContext ctx) => ctx.cmd.SetGlobalFloat(ActiveId, d.value));
                }
            }
        }

        // -----------------------------------------------------------------------------------------------------
        sealed class DisplayPass : ScriptableRenderPass
        {
            static readonly ShaderTagId DisplayTag = new ShaderTagId("ForgeDisplay");
            static readonly ShaderTagId GlowTag = new ShaderTagId("ForgeLinesGlow");
            static readonly int TexelId = Shader.PropertyToID("_ForgeGlowTexel");
            static readonly int GainId = Shader.PropertyToID("_ForgeGlowGain");

            // Hidden/Forge/LinesGlow passes
            const int PassBlurH1 = 0, PassBlurV1 = 1, PassBlurH2 = 2, PassBlurV2 = 3, PassGlowToDisplay = 5;
            // Hidden/Forge/Display passes
            const int PassComposite = 0;

            Material _display, _glow;
            Settings _settings;
            float _glowAmount;

            public void Setup(Material display, Material glow, Settings settings, float glowAmount)
            {
                _display = display;
                _glow = glow;
                _settings = settings;
                _glowAmount = glowAmount;
            }

            sealed class DrawData
            {
                public RendererListHandle first;
                public RendererListHandle second;
                public bool two;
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

                if (_display == null || Skips(cameraData, resources)) return;
                LastFrameUsed = Time.frameCount;

                // the display buffer: the camera target's size and sample count (it shares the camera's depth), 8 bits
                // a channel and NOT an sRGB format, so what the shaders write is what is stored and blended (the web's canvas)
                var desc = cameraData.cameraTargetDescriptor;
                desc.depthBufferBits = 0;
                desc.colorFormat = RenderTextureFormat.ARGB32;
                desc.sRGB = false;
                TextureHandle display = UniversalRenderer.CreateRenderGraphTexture(renderGraph, desc, "_ForgeDisplay", true, FilterMode.Point, TextureWrapMode.Clamp);

                bool glowOn = _glowAmount > 0f && _glow != null;
                TextureHandle glowA = TextureHandle.nullHandle;
                if (glowOn)
                {
                    var gdesc = desc;
                    int ds = Mathf.Max(1, _settings.glowDownsample);
                    gdesc.width = Mathf.Max(1, desc.width / ds);
                    gdesc.height = Mathf.Max(1, desc.height / ds);
                    gdesc.msaaSamples = 1;
                    glowA = UniversalRenderer.CreateRenderGraphTexture(renderGraph, gdesc, "_ForgeGlowA", true, FilterMode.Bilinear, TextureWrapMode.Clamp);
                    TextureHandle glowB = UniversalRenderer.CreateRenderGraphTexture(renderGraph, gdesc, "_ForgeGlowB", false, FilterMode.Bilinear, TextureWrapMode.Clamp);

                    _glow.SetVector(TexelId, new Vector4(1f / gdesc.width, 1f / gdesc.height, gdesc.width, gdesc.height));
                    _glow.SetFloat(GainId, _glowAmount * 1.1f);

                    // 1. the lines, wide and faint, into glowA (cleared to black on first use); no depth
                    using (var builder = renderGraph.AddRasterRenderPass<DrawData>("Forge Display: glow lines", out var data))
                    {
                        var drawing = RenderingUtils.CreateDrawingSettings(GlowTag, renderingData, cameraData, lightData, SortingCriteria.None);
                        var filtering = new FilteringSettings(RenderQueueRange.all, _settings.layers);
                        data.first = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, filtering));
                        data.two = false;
                        builder.UseRendererList(data.first);
                        builder.SetRenderAttachment(glowA, 0, AccessFlags.Write);
                        builder.SetRenderFunc((DrawData d, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(d.first));
                    }
                    AddBlit(renderGraph, "Forge Display: glow blur H1", glowA, glowB, _glow, PassBlurH1, AccessFlags.Write);
                    AddBlit(renderGraph, "Forge Display: glow blur V1", glowB, glowA, _glow, PassBlurV1, AccessFlags.Write);
                    AddBlit(renderGraph, "Forge Display: glow blur H2", glowA, glowB, _glow, PassBlurH2, AccessFlags.Write);
                    AddBlit(renderGraph, "Forge Display: glow blur V2", glowB, glowA, _glow, PassBlurV2, AccessFlags.Write);
                }

                // 2. the creatures, against the camera's depth: the web's order is lines, then solids, with depth LESS;
                //    here the opaque queue (opaque cores, then the lines at Geometry+10), then the see-through cores
                using (var builder = renderGraph.AddRasterRenderPass<DrawData>("Forge Display: creatures", out var data))
                {
                    var opaque = RenderingUtils.CreateDrawingSettings(DisplayTag, renderingData, cameraData, lightData, SortingCriteria.CommonOpaque);
                    var transparent = RenderingUtils.CreateDrawingSettings(DisplayTag, renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
                    data.first = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, opaque,
                        new FilteringSettings(RenderQueueRange.opaque, _settings.layers)));
                    data.second = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, transparent,
                        new FilteringSettings(RenderQueueRange.transparent, _settings.layers)));
                    data.two = true;
                    builder.UseRendererList(data.first);
                    builder.UseRendererList(data.second);
                    builder.SetRenderAttachment(display, 0, AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.ReadWrite);
                    builder.SetRenderFunc((DrawData d, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.DrawRendererList(d.first);
                        if (d.two) ctx.cmd.DrawRendererList(d.second);
                    });
                }

                // 3. the halo, added in display values
                if (glowOn) AddBlit(renderGraph, "Forge Display: glow add", glowA, display, _glow, PassGlowToDisplay, AccessFlags.ReadWrite);

                // 4. over the camera colour, converted once (ReadWrite: keep what the camera has drawn)
                AddBlit(renderGraph, "Forge Display: composite", display, resources.activeColorTexture, _display, PassComposite, AccessFlags.ReadWrite);
            }

            static void AddBlit(RenderGraph renderGraph, string name, TextureHandle source, TextureHandle destination, Material material, int pass, AccessFlags destinationAccess)
            {
                using (var builder = renderGraph.AddRasterRenderPass<BlitData>(name, out var data))
                {
                    data.source = source;
                    data.material = material;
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
