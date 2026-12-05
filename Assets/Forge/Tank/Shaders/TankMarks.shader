// Forge/TankMarks — the marks on the tank's floor (Forge.Tank.TankMarks): plain one-pixel lines in a flat colour, over
// everything, as the combat page draws them with EcologyRender.lines (gl.LINES, no depth test, SRC_ALPHA /
// ONE_MINUS_SRC_ALPHA, straight onto the canvas after the creatures).
//
// The vertex colour is the web's display (sRGB) value and its alpha, unconverted.
//   TankMarksDisplay  LightMode ForgeDisplay: into ForgeDisplayFeature's display buffer, with the web's own blend. Queue
//                     Transparent+100, so it is drawn after every creature there.
//   TankMarks         the forward pass, when the feature is not running: premultiplied in the project's colour space, which over
//                     black is the web's result exactly. Draws nothing while the feature runs (_ForgeDisplayActive).
Shader "Forge/TankMarks"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+100" }

        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        float _ForgeDisplayActive;   // global, set by ForgeDisplayFeature while it draws a camera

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
            o.color = v.color;
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "TankMarks"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            ZTest Always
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
            Name "TankMarksDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest Always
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
