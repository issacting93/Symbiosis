// Forge/WalkerCore - a walker's solids: its body pieces (kit parts made solid, one bone a piece) and its legs (SkinLeg: one
// solid a leg, bending at the knee through two-bone skinning, the drawing's detail in its normals).
// Web: SOLID_VS + SOLID_FS in packages/render/ecology-render.js (EcologyRender.solids), fed by EcologyWalkers.solids.
//
// The look's material is a keyword (_LOOK_*), its numbers come from _ForgeLooks[0] (the walker binds a one-look buffer per
// draw), and the shading is ForgeLook.hlsl's, the same as a swimming creature's core. _LOOK_CORE is "no look": the web's
// plain solid, lit in the walker's own colour (_WalkerColor).
//
// Vertex layout (Forge.Walkers.WalkerMeshes):
//   POSITION   rest position: a body piece's own frame (x side, y up, z forward), or a leg's frame (along, across, off its plane)
//   NORMAL     rest normal, facing out
//   TANGENT    xyz the detail normal in the rest frame, w how much of it shows (0 on body pieces)
//   TEXCOORD0  x bone 0, y bone 1, z weight of bone 1, w d(weight) / d(rest x)
//   TEXCOORD1  xyz the rest point in body lengths (across signed, along, height): what the patterns read. w unused
//
// Passes, as Forge/CreatureCore: a forward fallback (draws nothing while ForgeDisplayFeature runs), the display pass the feature
// draws into its display-referred buffer, and DepthOnly.
Shader "Forge/WalkerCore"
{
    Properties
    {
        [KeywordEnum(Core, Plain, Skin, Glass, Ember, Shell)] _Look ("Look material", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend (display pass)", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend (display pass)", Float) = 0
        [Enum(Off, 0, On, 1)] _ZWrite ("Z Write", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeDeform.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeLook.hlsl"
        #include "Assets/Forge/Walkers/Shaders/WalkerDeform.hlsl"

        // Per draw (MaterialPropertyBlock), set by WalkerView.
        float4 _WalkerColor;    // rgb: the walker's own colour (display values), for a solid with no look
        float  _WalkerBright;   // how bright the solids are (1)
        float  _WalkerFade;     // the solid's alpha (web uFade; 1)

        struct WalkerCoreAttributes
        {
            float3 positionRS : POSITION;
            float3 normalRS   : NORMAL;
            float4 detail     : TANGENT;
            float4 skin       : TEXCOORD0;
            float4 rest       : TEXCOORD1;
        };

        struct WalkerCoreVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS   : TEXCOORD1;
            float3 rest       : TEXCOORD2;
        };

        WalkerCoreVaryings WalkerCoreVert(WalkerCoreAttributes v)
        {
            WalkerSkinned s = WalkerSkin(v.positionRS, v.normalRS, v.detail, v.skin);
            WalkerCoreVaryings o;
            o.positionCS = TransformWorldToHClip(s.positionWS);
            o.positionWS = s.positionWS;
            o.normalWS   = s.normalWS;
            o.rest       = v.rest.xyz;
            return o;
        }

        #if defined(_LOOK_PLAIN)
            #define WALKER_CORE_MAT FORGE_MAT_PLAIN
        #elif defined(_LOOK_SKIN)
            #define WALKER_CORE_MAT FORGE_MAT_SKIN
        #elif defined(_LOOK_GLASS)
            #define WALKER_CORE_MAT FORGE_MAT_GLASS
        #elif defined(_LOOK_EMBER)
            #define WALKER_CORE_MAT FORGE_MAT_EMBER
        #elif defined(_LOOK_SHELL)
            #define WALKER_CORE_MAT FORGE_MAT_SHELL
        #else
            #define WALKER_CORE_MAT -1          // no look
        #endif

        // web SOLID_FS main(): rgb in the web's display values, a = the blend alpha
        float4 WalkerCoreShade(WalkerCoreVaryings i)
        {
            float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
            float3 n = WalkerSafeNormalize(i.normalWS, float3(0.0, 1.0, 0.0));
            if (dot(n, V) < 0.0) n = -n;

        #if WALKER_CORE_MAT >= 0
            // web: o = look(n, V, vQ, 1.0), vQ = (|x|, z) * qk
            ForgeLookData L = ForgeGetLook(0u);
            float4 lk = ForgeLookShade(WALKER_CORE_MAT, L, n, V, float2(abs(i.rest.x), i.rest.y), 1.0);
            return float4(lk.rgb * _WalkerBright, lk.a * _WalkerFade);
        #else
            // web: the solid in the walker's own colour
            float3 col = _WalkerColor.rgb;
            float3 Ld = normalize(_ForgeLightDir.xyz);
            float d = max(0.0, dot(n, Ld));
            float ndv = saturate(dot(n, V));
            float wrap = d * 0.75 + 0.25 * (0.5 + 0.5 * n.y);          // web: 0.5 - 0.5 * n.z, its up being -z
            float3 c = lerp(col * 0.07 + float3(0.012, 0.012, 0.02), col * 0.62 + 0.05, wrap * wrap);
            c += col * (pow(1.0 - ndv, 2.4) * 0.35) + pow(max(0.0, dot(reflect(-Ld, n), V)), 26.0) * 0.3;
            return float4(c * _WalkerBright, _WalkerFade);
        #endif
        }
        ENDHLSL

        // ---------------------------------------------------------------------------------------------------
        Pass
        {
            Name "WalkerCore"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off                       // two-sided; the fragment turns the normal to the eye, as the web does
            ZTest LEqual
            ZWrite [_ZWrite]
            Blend One OneMinusSrcAlpha     // premultiplied; an opaque look writes alpha 1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _LOOK_CORE _LOOK_PLAIN _LOOK_SKIN _LOOK_GLASS _LOOK_EMBER _LOOK_SHELL

            WalkerCoreVaryings vert(WalkerCoreAttributes v)
            {
                WalkerCoreVaryings o = WalkerCoreVert(v);
                o.positionCS = ForgeForwardOnly(o.positionCS);
                return o;
            }

            half4 frag(WalkerCoreVaryings i) : SV_Target
            {
                float4 c = WalkerCoreShade(i);
                return half4(ForgeForwardBlend(c.rgb, c.a));
            }
            ENDHLSL
        }

        // ---------------------------------------------------------------------------------------------------
        // Display-referred (the web's own values and its own blend), into ForgeDisplayFeature's buffer.
        Pass
        {
            Name "WalkerCoreDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest LEqual
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _LOOK_CORE _LOOK_PLAIN _LOOK_SKIN _LOOK_GLASS _LOOK_EMBER _LOOK_SHELL

            WalkerCoreVaryings vert(WalkerCoreAttributes v) { return WalkerCoreVert(v); }

            half4 frag(WalkerCoreVaryings i) : SV_Target
            {
                float4 c = WalkerCoreShade(i);
                return half4(saturate(c.rgb), saturate(c.a));
            }
            ENDHLSL
        }

        // ---------------------------------------------------------------------------------------------------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Off
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth

            float4 vertDepth(WalkerCoreAttributes v) : SV_POSITION
            {
                WalkerSkinned s = WalkerSkin(v.positionRS, v.normalRS, v.detail, v.skin);
                return TransformWorldToHClip(s.positionWS);
            }

            half fragDepth() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
