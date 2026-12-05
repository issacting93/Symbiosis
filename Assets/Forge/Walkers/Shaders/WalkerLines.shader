// Forge/WalkerLines - a walker's line art: its body pieces' drawings in their pieces' frames and its legs' and wings' blades
// laid along their bones (web: KitLook in packages/motion/looks.js, drawn in the tank by EcologyRender.lines), and the floor's grid.
//
// As on the web:
//  * Plain line segments in one flat colour (the look's line colour, or the walker's own), no iris film and no shading.
//  * Drawn after the solids with no depth test, so the drawing lies over the solid body it belongs to (the web turns the depth
//    test off after its solids). _ZTest can be set to LessEqual instead (lines hidden by anything in front), with _WalkerLineRaise
//    lifting them toward the eye so they clear their own solid.
//  * The web's are GL lines, one device pixel wide. Here each segment is a quad widened on screen to _LineWidthPx device pixels.
//
// Vertex layout (Forge.Walkers.WalkerMeshes): four vertices a segment.
//   POSITION   this end of the segment, in its bone's rest frame
//   NORMAL     the other end
//   TEXCOORD0  x the bone, y which side of the segment this vertex is pushed to (+1 / -1)
Shader "Forge/WalkerLines"
{
    Properties
    {
        _LineWidthPx ("Line width (device pixels)", Float) = 1
        _GlowWidth ("Glow width (x line width)", Float) = 6
        _GlowAlpha ("Glow alpha (web 0.22)", Range(0, 1)) = 0.22
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth test (Always: over the solids, as on the web)", Float) = 8
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Transparent+10" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeDeform.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeLook.hlsl"
        #include "Assets/Forge/Walkers/Shaders/WalkerDeform.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _LineWidthPx;
            float _GlowWidth;
            float _GlowAlpha;
            float _ZTest;
        CBUFFER_END

        // Per draw (MaterialPropertyBlock), set by WalkerView.
        float4 _WalkerLineColor;   // rgb: display values; a: strength (1)
        float  _WalkerLineRaise;   // world units toward the eye (0 with the depth test off)

        struct WalkerLineAttributes
        {
            float3 positionRS : POSITION;
            float3 otherRS    : NORMAL;
            float4 skin       : TEXCOORD0;
        };

        struct WalkerLineVaryings
        {
            float4 positionCS : SV_POSITION;
        };

        // widthPx: the line's whole width in pixels of the camera target.
        WalkerLineVaryings WalkerLineVert(WalkerLineAttributes v, float widthPx)
        {
            float3 a = WalkerBonePoint(v.positionRS, v.skin.x);
            float3 b = WalkerBonePoint(v.otherRS, v.skin.x);
            a += WalkerSafeNormalize(_WorldSpaceCameraPos - a, float3(0.0, 1.0, 0.0)) * _WalkerLineRaise;
            b += WalkerSafeNormalize(_WorldSpaceCameraPos - b, float3(0.0, 1.0, 0.0)) * _WalkerLineRaise;

            float4 ca = TransformWorldToHClip(a);
            float4 cb = TransformWorldToHClip(b);
            float2 screen = max(_ScreenParams.xy, float2(1.0, 1.0));
            float2 sa = ca.xy / max(abs(ca.w), 1e-5);
            float2 sb = cb.xy / max(abs(cb.w), 1e-5);
            float2 dir = (sb - sa) * screen;
            float len = length(dir);
            dir = len > 1e-6 ? dir / len : float2(1.0, 0.0);
            float2 perp = float2(-dir.y, dir.x);

            WalkerLineVaryings o;
            o.positionCS = ca;
            o.positionCS.xy += perp * (v.skin.y * widthPx) / screen * ca.w;   // half the width each way: w / 2 px = w / screen in clip units
            return o;
        }

        float3 WalkerLineShade(float alpha)
        {
            return _WalkerLineColor.rgb * (_WalkerLineColor.a * alpha);
        }
        ENDHLSL

        // ---------------------------------------------------------------------------------------------------
        Pass
        {
            Name "WalkerLines"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            ZTest [_ZTest]
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            WalkerLineVaryings vert(WalkerLineAttributes v)
            {
                WalkerLineVaryings o = WalkerLineVert(v, _LineWidthPx);
                o.positionCS = ForgeForwardOnly(o.positionCS);
                return o;
            }
            half4 frag(WalkerLineVaryings i) : SV_Target { return half4(ForgeToOutput(saturate(WalkerLineShade(1.0))), 1.0); }
            ENDHLSL
        }

        // ---------------------------------------------------------------------------------------------------
        // Display-referred (the web's own values), into ForgeDisplayFeature's buffer. Alpha 1 = covered.
        Pass
        {
            Name "WalkerLinesDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest [_ZTest]
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            WalkerLineVaryings vert(WalkerLineAttributes v) { return WalkerLineVert(v, _LineWidthPx); }
            half4 frag(WalkerLineVaryings i) : SV_Target { return half4(saturate(WalkerLineShade(1.0)), 1.0); }
            ENDHLSL
        }

        // ---------------------------------------------------------------------------------------------------
        // The halo's source (only when ForgeDisplayFeature's glow is on): as Forge/CreatureLines' glow pass.
        Pass
        {
            Name "WalkerLinesGlow"
            Tags { "LightMode" = "ForgeLinesGlow" }
            Cull Off
            ZTest Always
            ZWrite Off
            BlendOp Max
            Blend One One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            WalkerLineVaryings vert(WalkerLineAttributes v) { return WalkerLineVert(v, _LineWidthPx * _GlowWidth); }
            half4 frag(WalkerLineVaryings i) : SV_Target { return half4(saturate(WalkerLineShade(_GlowAlpha)), 1.0); }
            ENDHLSL
        }
    }
    FallBack Off
}
