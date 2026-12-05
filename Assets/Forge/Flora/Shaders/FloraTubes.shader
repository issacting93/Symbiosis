// Forge/FloraTubes — a grown plant's thick limbs as solid tubes (web: TUBE_VS + TUBE_FS in packages/flora/flora-gpu.js).
//
// Vertex layout (Forge.Flora.FloraMeshes): rings of 6, 5 or 4 points round each limb point, by level of detail.
//   POSITION   float3  the limb's centre there (across, back, up: thousandths of the plant's height)     web aCen
//   NORMAL     float3  from the centre out to this vertex: direction x thickness                          web aOff
//   TEXCOORD0  float4  x born (0..1: when in the growing the limb reaches here)                            web aBorn
//
// A limb not yet grown has no thickness: the offset is scaled up from 0 as growing passes its born. Plain look: bark lit from one
// fixed direction, faded to the sky. A style recipe: its own depth bands and lantern (FloraCommon.hlsl StShade).
// Opaque, depth written, no culling. Passes as Forge/FloraLines.
Shader "Forge/FloraTubes"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeLook.hlsl"
        #include "Assets/Forge/Flora/Shaders/FloraCommon.hlsl"

        struct FloraTubeAttributes
        {
            float3 cen  : POSITION;
            float3 off  : NORMAL;
            float4 misc : TEXCOORD0;
            uint instanceID : SV_InstanceID;
        };

        struct FloraTubeVaryings
        {
            float4 positionCS : SV_POSITION;
            float4 n : TEXCOORD0;   // xyz the normal in field space, w fog
            float3 w : TEXCOORD1;   // the field point
        };

        FloraTubeVaryings FloraTubeVert(FloraTubeAttributes v)
        {
            FloraTubeVaryings o;
            FloraInstance I = FloraGet(v.instanceID);
            float g = saturate((FloraShown(I) - v.misc.x) * 12.0);
            float2 xd = float2(0.0, 0.0);
            float3 W = FloraStand(I, v.cen + v.off * g, xd);
            o.positionCS = TransformWorldToHClip(FloraWorld(W));
            float c = cos(I.A.w), s = sin(I.A.w);
            float3 n = normalize(v.off + 1e-5);
            o.n = float4(n.x * c - n.y * s, n.x * s + n.y * c, -n.z, FloraFogAt(o.positionCS.w));
            o.w = W;
            return o;
        }

        float3 FloraTubeShade(FloraTubeVaryings i)
        {
            float3 n = normalize(i.n.xyz);
            if (_StKind.y > 0.5) return saturate(FloraMarked(StShade(i.w, n, 0.0, -0.06, -1.0, i.positionCS.xy)));
            float d = 0.5 + 0.5 * dot(n, normalize(float3(-0.35, 0.4, -0.85)));
            return saturate(lerp(FloraMarked(_FloraBark.rgb) * (0.45 + 0.75 * d * d), _FloraSky.rgb, i.n.w));
        }
        ENDHLSL

        Pass
        {
            Name "FloraTubes"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            FloraTubeVaryings vert(FloraTubeAttributes v)
            {
                FloraTubeVaryings o = FloraTubeVert(v);
                o.positionCS = ForgeForwardOnly(o.positionCS);
                return o;
            }
            half4 frag(FloraTubeVaryings i) : SV_Target { return half4(ForgeToOutput(FloraTubeShade(i)), 1.0); }
            ENDHLSL
        }

        Pass
        {
            Name "FloraTubesDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            FloraTubeVaryings vert(FloraTubeAttributes v) { return FloraTubeVert(v); }
            half4 frag(FloraTubeVaryings i) : SV_Target { return half4(FloraTubeShade(i), 1.0); }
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
            float4 vert(FloraTubeAttributes v) : SV_POSITION { return FloraTubeVert(v).positionCS; }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
