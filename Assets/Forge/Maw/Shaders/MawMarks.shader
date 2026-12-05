// Forge/MawMarks — the Maw's own drawing (Forge.Maw.MawController): the mouth, the teeth, the eye and the strike's indicator, as plain
// lines in a flat colour over everything, the way the web draws them (gl.LINES, no depth test, SRC_ALPHA / ONE_MINUS_SRC_ALPHA). The eye's
// ball is drawn with the same shader, depth-tested (_ZTest LessEqual).
//
// The vertex colour (times _Color) is the web's display (sRGB) value and its alpha, unconverted. Two passes, as Forge/TankMarks has them:
//   MawMarksDisplay   LightMode ForgeDisplay: into ForgeDisplayFeature's display buffer, with the web's own blend.
//   MawMarks          the forward pass, when the feature is not running: premultiplied in the project's colour space. Draws nothing
//                     while the feature runs (_ForgeDisplayActive).
Shader "Forge/MawMarks"
{
    Properties
    {
        _Color ("Colour (times the vertex colour)", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth test (Always: over everything, as on the web)", Float) = 8
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+100" }

        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        float _ForgeDisplayActive;   // global, set by ForgeDisplayFeature while it draws a camera

        CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float _ZTest;
        CBUFFER_END

        struct MarkAttributes
        {
            float3 positionOS : POSITION;
            float4 color      : COLOR;
        };

        struct MarkVaryings
        {
            float4 positionCS : SV_POSITION;
            float4 color      : COLOR0;
        };

        MarkVaryings MarkVert(MarkAttributes v)
        {
            MarkVaryings o;
            o.positionCS = TransformObjectToHClip(v.positionOS);
            o.color = v.color * _Color;
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "MawMarks"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            ZTest [_ZTest]
            ZWrite Off
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            MarkVaryings vert(MarkAttributes v)
            {
                MarkVaryings o = MarkVert(v);
                if (_ForgeDisplayActive > 0.5) o.positionCS = float4(2.0, 2.0, 2.0, 1.0);   // the display pass draws it instead
                return o;
            }
            half4 frag(MarkVaryings i) : SV_Target
            {
                float3 c = saturate(i.color.rgb) * saturate(i.color.a);   // the web's value over black
            #if !defined(UNITY_COLORSPACE_GAMMA)
                c = c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4);   // sRGB to linear
            #endif
                return half4(c, saturate(i.color.a));
            }
            ENDHLSL
        }

        Pass
        {
            Name "MawMarksDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest [_ZTest]
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex MarkVert
            #pragma fragment frag
            half4 frag(MarkVaryings i) : SV_Target { return half4(saturate(i.color.rgb), saturate(i.color.a)); }
            ENDHLSL
        }
    }
    FallBack Off
}
