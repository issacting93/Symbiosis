// Hidden/Forge/Display — lays ForgeDisplayFeature's display-referred creature buffer over the camera colour.
//
// The buffer holds what the web's canvas holds: sRGB display values, premultiplied by coverage (it was cleared to
// (0, 0, 0, 0) and everything was blended into it), with the coverage in alpha.
//   gamma project:   out = C + dst * (1 - A)                         (the web's own composite)
//   linear project:  out = sRGBToLinear(C) + dst * (1 - A)^2.2       (exact wherever the pixel is fully covered or
//                    the scene behind is black; the power is the display curve applied to "dst seen through 1 - A")
Shader "Hidden/Forge/Display"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        Pass
        {
            Name "Composite"
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            half4 FragComposite(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float4 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, i.texcoord);
                float3 rgb = saturate(c.rgb);
                float a = saturate(c.a);
            #if !defined(UNITY_COLORSPACE_GAMMA)
                rgb = SRGBToLinear(rgb);
                a = 1.0 - pow(max(1.0 - a, 0.0), 2.2);
            #endif
                return half4(rgb, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
