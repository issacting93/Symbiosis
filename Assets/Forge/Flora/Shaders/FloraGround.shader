// Forge/FloraGround — the floor under a planting, and the style recipe's sky behind it (web: GROUND_VS / GROUND_FS and SKY_VS / SKY_FS
// in packages/flora/flora-gpu.js). One shader, two materials: _FloraIsSky = 0 the floor, 1 the sky.
//
// The floor: a quad in field space (POSITION = a field point: x, y on the floor, z a hair below it). Plain look: the ground colour in
// faint 9-unit tiles, faded to the sky. A style recipe: its own depth bands, the floor counted as facing up (StShade).
// The sky: one triangle over the whole view at the far plane (POSITION.xy = clip position), the recipe's three colours from the horizon
// up. Only a style recipe has one; the plain looks leave the camera's background colour.
// The web's caustics (light through moving water on the floor, the Maw's stage) are not ported.
Shader "Forge/FloraGround"
{
    Properties
    {
        [HideInInspector] _FloraIsSky ("Sky", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry-10" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeLook.hlsl"
        #include "Assets/Forge/Flora/Shaders/FloraCommon.hlsl"

        float _FloraIsSky;

        struct FloraGroundAttributes { float3 pos : POSITION; };
        struct FloraGroundVaryings
        {
            float4 positionCS : SV_POSITION;
            float4 w : TEXCOORD0;   // xyz the field point (the sky: y = how far up the view, 0..1), w fog
        };

        FloraGroundVaryings FloraGroundVert(FloraGroundAttributes v)
        {
            FloraGroundVaryings o;
            if (_FloraIsSky > 0.5)
            {
                float up = v.pos.y * 0.5 + 0.5;
                // a target drawn upside down (Unity flips the projection for some render targets): keep "up" up
                float y = _ProjectionParams.x < 0.0 ? -v.pos.y : v.pos.y;
                o.positionCS = float4(v.pos.x, y, UNITY_RAW_FAR_CLIP_VALUE, 1.0);
                o.w = float4(0.0, up, 0.0, 0.0);
            }
            else
            {
                o.positionCS = TransformWorldToHClip(FloraWorld(v.pos));
                o.w = float4(v.pos, FloraFogAt(o.positionCS.w));
            }
            return o;
        }

        float3 FloraGroundShade(FloraGroundVaryings i)
        {
            if (_FloraIsSky > 0.5)
            {
                float t = saturate((i.w.y - _StHorizon) / max(0.05, 1.0 - _StHorizon));
                return t < 0.5 ? lerp(_StSkyLow.rgb, _StSkyMid.rgb, t * 2.0) : lerp(_StSkyMid.rgb, _StSkyTop.rgb, t * 2.0 - 1.0);
            }
            if (_StKind.y > 0.5) return saturate(StShade(i.w.xyz, _StUp.xyz, 0.0, 0.1, -1.0, i.positionCS.xy));
            float h = frac(sin(dot(floor(i.w.xy / 9.0), float2(12.9898, 78.233))) * 43758.5453);
            return saturate(lerp(_FloraGround.rgb * (0.9 + 0.2 * h), _FloraSky.rgb, i.w.w));
        }
        ENDHLSL

        Pass
        {
            Name "FloraGround"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            FloraGroundVaryings vert(FloraGroundAttributes v)
            {
                FloraGroundVaryings o = FloraGroundVert(v);
                o.positionCS = ForgeForwardOnly(o.positionCS);
                return o;
            }
            half4 frag(FloraGroundVaryings i) : SV_Target { return half4(ForgeToOutput(FloraGroundShade(i)), 1.0); }
            ENDHLSL
        }

        Pass
        {
            Name "FloraGroundDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            FloraGroundVaryings vert(FloraGroundAttributes v) { return FloraGroundVert(v); }
            half4 frag(FloraGroundVaryings i) : SV_Target { return half4(FloraGroundShade(i), 1.0); }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Off
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(FloraGroundAttributes v) : SV_POSITION { return FloraGroundVert(v).positionCS; }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
