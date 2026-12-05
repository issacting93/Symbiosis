// Forge/CreatureCoreLit — the OPTIONAL lit look for a creature's solid core. Same mesh, same deformation and
// same per-species look data as Forge/CreatureCore, shaded by URP's lights (ForgeLit.hlsl) instead of the web's
// fixed light. The web replica (Forge/CreatureCore) is untouched; SpecimenView draws with this shader only when
// its `lit` box is ticked.
//
// How it reaches the screen
//   * Cores: URP's ordinary forward pass, linear HDR, so URP Bloom, tonemapping, shadows, fog-free.
//     This shader has NO "ForgeDisplay" pass and ignores _ForgeDisplayActive.
//   * Lines stay Forge/CreatureLines, drawn on top:
//       - ForgeDisplayFeature installed: the lines go into its display buffer, depth-tested against the camera
//         depth these cores wrote, and are laid over the picture after the transparents (before post-processing).
//       - no feature: the lines' own forward pass (opaque queue Geometry+10, after opaque cores).
//     Either way the line colours are the web's; a Volume's tonemapping and bloom then apply to them as to
//     everything else. So the lit scene's Volume uses Tonemapping: NONE (Neutral takes a line at 1.0 down to
//     0.63: gold turns brown) and a Bloom threshold above 1. The cores do their own roll-off (_Heat).
//
// Passes: ForgeCoreLit (UniversalForwardOnly), ShadowCaster, DepthOnly, DepthNormals (for SSAO).
// Opaque by default; glass and any look with opacity < 1 blend premultiplied and do not write depth
// (Forge.Render.ForgeLit.ConfigureCoreMaterial sets that, and the _LOOK_* keyword).
//
// NOT COMPILED where it was written (no Unity there). Render/ForgeLit.cs lists the URP settings it needs and what to check first.
Shader "Forge/CreatureCoreLit"
{
    Properties
    {
        [KeywordEnum(Core, Plain, Skin, Glass, Ember, Shell)] _Look ("Look material", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 0
        [Enum(Off, 0, On, 1)] _ZWrite ("Z Write", Float) = 1
        [HideInInspector] _LitTransparent ("Blended (set by code)", Float) = 0
        [HideInInspector] _LitVersion ("Tuning version (set by code)", Float) = 0

        [Header(Shape of the light)]
        _Flatten ("Normal flattening (soap bar)", Range(0, 1.2)) = 1
        _Transmission ("Light through thin parts", Range(0, 3)) = 1
        _CreaseAO ("Crease darkening", Range(0, 1)) = 0.7
        _ShadeFloor ("Shade colour with no light", Range(0, 0.5)) = 0.05
        _LitAmount ("Lit amount (0: the replica's flat shading)", Range(0, 1)) = 1
        [Header(Edges and glow)]
        _RimBoost ("Fresnel rim", Range(0, 3)) = 1
        _SpecBoost ("Highlights", Range(0, 3)) = 1
        _EmissiveHDR ("Emissive brightness (HDR)", Range(0, 12)) = 1
        _Heat ("Over-white leans to the line colour", Range(0, 1)) = 0.45
        [Header(Blended looks)]
        _Refraction ("Glass refraction (needs Opaque Texture)", Range(0, 1)) = 0
        _DepthFade ("Depth fade distance (needs Depth Texture; 0 off)", Range(0, 0.5)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeDeform.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeLook.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeLit.hlsl"

        #if defined(_LOOK_PLAIN)
            #define FORGE_LIT_MAT FORGE_MAT_PLAIN
        #elif defined(_LOOK_SKIN)
            #define FORGE_LIT_MAT FORGE_MAT_SKIN
        #elif defined(_LOOK_GLASS)
            #define FORGE_LIT_MAT FORGE_MAT_GLASS
        #elif defined(_LOOK_EMBER)
            #define FORGE_LIT_MAT FORGE_MAT_EMBER
        #elif defined(_LOOK_SHELL)
            #define FORGE_LIT_MAT FORGE_MAT_SHELL
        #else
            #define FORGE_LIT_MAT -1
        #endif
        ENDHLSL

        // ---------------------------------------------------------------------------------------------------
        Pass
        {
            Name "ForgeCoreLit"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off                       // two-sided; the fragment turns the normals to the eye
            ZTest LEqual
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend]  // One Zero (opaque) or One OneMinusSrcAlpha (premultiplied)

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _LOOK_CORE _LOOK_PLAIN _LOOK_SKIN _LOOK_GLASS _LOOK_EMBER _LOOK_SHELL
            // URP lighting. (_MAIN_LIGHT_SHADOWS_SCREEN is left out on purpose: with the Screen Space Shadows
            // feature on, these cores are lit without the main light's shadow.)
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES

            ForgeLitVaryings vert(ForgeLitAttributes v) { return ForgeLitVert(v); }

            half4 frag(ForgeLitVaryings i) : SV_Target
            {
                float4 c = ForgeLitShade(FORGE_LIT_MAT, i);
                return half4(c);
            }
            ENDHLSL
        }

        // ---------------------------------------------------------------------------------------------------
        // The creature's shadow, from the deformed positions. Drawn only when the draw asks for shadow casting
        // (ForgeLit.Draw; see-through looks do not cast).
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            // set by URP's shadow caster passes
            float3 _LightDirection;
            float3 _LightPosition;

            float4 vertShadow(ForgeLitAttributes v) : SV_POSITION
            {
                float3 normalWS = float3(0.0, 1.0, 0.0);
                float3 positionWS = ForgeLitPositionWS(v, normalWS);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return positionCS;
            }

            half4 fragShadow() : SV_Target { return 0; }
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

            float4 vertDepth(ForgeLitAttributes v) : SV_POSITION
            {
                float3 normalWS = float3(0.0, 1.0, 0.0);
                float3 positionWS = ForgeLitPositionWS(v, normalWS);
                return ForgeDepthBias(TransformWorldToHClip(positionWS), v.spine.y, 0.0);
            }

            half fragDepth() : SV_Target { return 0; }
            ENDHLSL
        }

        // ---------------------------------------------------------------------------------------------------
        // Depth + normals: what URP's SSAO reads when its Source is Depth Normals.
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vertDN
            #pragma fragment fragDN

            struct ForgeLitDNVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            ForgeLitDNVaryings vertDN(ForgeLitAttributes v)
            {
                ForgeLitDNVaryings o = (ForgeLitDNVaryings)0;
                float3 normalWS = float3(0.0, 1.0, 0.0);
                float3 positionWS = ForgeLitPositionWS(v, normalWS);
                o.positionCS = ForgeDepthBias(TransformWorldToHClip(positionWS), v.spine.y, 0.0);
                o.normalWS = normalWS;
                o.positionWS = positionWS;
                return o;
            }

            half4 fragDN(ForgeLitDNVaryings i) : SV_Target
            {
                float3 n = normalize(i.normalWS + float3(0.0, 1e-6, 0.0));
                if (dot(n, GetWorldSpaceNormalizeViewDir(i.positionWS)) < 0.0) n = -n;
                return half4(n, 0.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
