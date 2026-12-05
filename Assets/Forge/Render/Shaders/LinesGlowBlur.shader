// Hidden/Forge/LinesGlow — the blur and composite used by Forge.Render.LinesGlowFeature
// (web: BLUR_FS and GLOW_COMP_FS in packages/render/ecology-render.js).
//
// Passes 0..4 are LinesGlowFeature's (4 = its composite straight onto a linear camera target, an approximation).
// Pass 5 is ForgeDisplayFeature's: the same halo added into its display-referred buffer, which is what the web does.
//
// Blur: the web's 5-tap separable Gaussian (linear-sampled offsets 1.385 / 3.231, weights 0.227 / 0.316 / 0.070),
// run twice, the second time with the step doubled: H(1) V(1) H(2) V(2) -> passes 0..3.
// Composite (pass 4): c = glow * gain; c / (1 + c), added on top of the camera colour (Blend One One).
Shader "Hidden/Forge/LinesGlow"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        float4 _ForgeGlowTexel;   // xy: 1 / glow buffer size
        float  _ForgeGlowGain;    // web: render.glow * 1.1 (1.32 at the default glow 1.2)

        float3 ForgeGlowBlur(float2 uv, float2 dir)
        {
            float3 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb * 0.227;
            c += (SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + dir * 1.385).rgb
                + SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - dir * 1.385).rgb) * 0.316;
            c += (SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + dir * 3.231).rgb
                + SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - dir * 3.231).rgb) * 0.070;
            return c;
        }

        half4 FragH1(Varyings i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return half4(ForgeGlowBlur(i.texcoord, float2(_ForgeGlowTexel.x, 0.0)),       1.0); }
        half4 FragV1(Varyings i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return half4(ForgeGlowBlur(i.texcoord, float2(0.0, _ForgeGlowTexel.y)),       1.0); }
        half4 FragH2(Varyings i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return half4(ForgeGlowBlur(i.texcoord, float2(_ForgeGlowTexel.x * 2.0, 0.0)), 1.0); }
        half4 FragV2(Varyings i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return half4(ForgeGlowBlur(i.texcoord, float2(0.0, _ForgeGlowTexel.y * 2.0)), 1.0); }

        half4 FragComposite(Varyings i) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
            float3 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, i.texcoord).rgb * _ForgeGlowGain;
            c = c / (1.0 + c);   // web GLOW_COMP_FS: Reinhard, on display values
        #if !defined(UNITY_COLORSPACE_GAMMA)
            c = SRGBToLinear(c); // GUESS: the web added this in sRGB; converting first and adding in linear is close but not identical
        #endif
            return half4(c, 0.0);
        }

        half4 FragGlowToDisplay(Varyings i) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
            float3 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, i.texcoord).rgb * _ForgeGlowGain;
            c = c / (1.0 + c);   // web GLOW_COMP_FS, left in display values
            return half4(c, max(max(c.r, c.g), c.b));
        }
        ENDHLSL

        Pass
        {
            Name "BlurH1"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragH1
            ENDHLSL
        }
        Pass
        {
            Name "BlurV1"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragV1
            ENDHLSL
        }
        Pass
        {
            Name "BlurH2"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragH2
            ENDHLSL
        }
        Pass
        {
            Name "BlurV2"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragV2
            ENDHLSL
        }
        Pass
        {
            Name "Composite"
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite
            ENDHLSL
        }
        // Pass 5, for ForgeDisplayFeature: the halo added into the display-referred creature buffer, exactly as the web
        // adds it into its own (gl.blendFunc(ONE, ONE) on display values). Alpha carries the halo's coverage.
        Pass
        {
            Name "GlowToDisplay"
            Blend One One, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragGlowToDisplay
            ENDHLSL
        }
    }
    FallBack Off
}
