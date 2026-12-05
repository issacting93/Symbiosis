// Forge/CreatureCore — the solid "core" of a creature (web: CORE_VS + CORE_FS in packages/render/ecology-render.js).
// The outline of each part rounded into a height (built on the CPU, see README), deformed along the spine by
// ForgeDeform.hlsl (fins and wings per vertex, as the web's rig does) and shaded by ForgeLook.hlsl.
//
// Material = keyword (_LOOK_*); colours and every look number come from _ForgeLooks[species], so all creatures
// that share a material batch. _LOOK_CORE is the bare core (web uLook = 0): near-black, lit in the species'
// line colour, iris colour where the skin turns away.
//
// Opaque by default. Glass (and any look with opacity < 1) is blended and does not write depth —
// CreatureGpuData.ConfigureCoreMaterial() sets that. A core is a closed solid drawn two-sided with no depth
// write, so a see-through one is blended TWICE at every pixel (its far side, then its near side), as on the web.
//
// Passes
//   ForgeCore         LightMode UniversalForwardOnly  the fallback when the ForgeDisplay renderer feature is not
//                     installed. The web blends its display (sRGB) values; a linear target cannot do that with a
//                     fixed blend, so this pass writes premultiplied linear colour chosen so that the two layers
//                     of a see-through solid over black come out exactly as on the web (ForgeForwardBlend).
//                     Draws nothing while the feature is running.
//   ForgeCoreDisplay  LightMode ForgeDisplay          drawn only by Forge.Render.ForgeDisplayFeature into its
//                     display-referred buffer, with the web's own blend (SRC_ALPHA, ONE_MINUS_SRC_ALPHA): exact.
//   DepthOnly
Shader "Forge/CreatureCore"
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

        struct ForgeCoreAttributes
        {
            float3 offset   : POSITION;    // body: (x, 0, height) at its own s; rig / bone part: (x - anchorX, y - anchorY, height) at the part's s. Species units
            float3 normalF  : NORMAL;      // in the drawing's frame (web aN: across, along, up)
            float4 spine    : TEXCOORD0;   // x: s, y: part id, z: mode (-1 spine, -2 web rig, >= 0 bone), w: unused
            float4 rest     : TEXCOORD1;   // xyz: rest point in body lengths (across signed, along = the vertex's own s (web vS), height); w unused
            uint   instanceID : SV_InstanceID;
        };

        struct ForgeCoreVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS   : TEXCOORD1;
            float3 rest       : TEXCOORD2;   // body-length rest point (web vP3)
            float2 sAng       : TEXCOORD3;   // s (web vS), part angle (web vAng)
            nointerpolation float4 crea : TEXCOORD4;   // species, dim, alert, fade
        };

        ForgeCoreVaryings ForgeCoreVert(ForgeCoreAttributes v)
        {
            uint creature = ForgeCreatureIndex(v.instanceID);
            ForgeCreature cr = ForgeGetCreature(creature);
            ForgeDeformed d = ForgeDeformPart(creature, v.offset, v.normalF, v.spine.x, v.spine.z, v.spine.y);

            ForgeCoreVaryings o;
            o.positionCS = ForgeDepthBias(TransformWorldToHClip(d.positionWS), v.spine.y, 0.0);   // cores: layer 0
            o.positionWS = d.positionWS;
            o.normalWS   = d.normalWS;
            o.rest       = v.rest.xyz;
            o.sAng       = float2(v.rest.y, d.angle);   // web vS = (aPos.y - uBY0) / uLEN: the vertex's OWN place down the body
            o.crea       = float4((float)cr.species, cr.dim, cr.alert, cr.fade);
            return o;
        }
        // The look's material comes from the pass's _LOOK_* keyword (none declared, as in DepthOnly: the bare core).
        #if defined(_LOOK_PLAIN)
            #define FORGE_CORE_MAT FORGE_MAT_PLAIN
        #elif defined(_LOOK_SKIN)
            #define FORGE_CORE_MAT FORGE_MAT_SKIN
        #elif defined(_LOOK_GLASS)
            #define FORGE_CORE_MAT FORGE_MAT_GLASS
        #elif defined(_LOOK_EMBER)
            #define FORGE_CORE_MAT FORGE_MAT_EMBER
        #elif defined(_LOOK_SHELL)
            #define FORGE_CORE_MAT FORGE_MAT_SHELL
        #else
            #define FORGE_CORE_MAT -1          // bare core
        #endif

        // web CORE_FS main(): rgb in the web's display values (not clamped), a = the blend alpha
        float4 ForgeCoreShade(ForgeCoreVaryings i)
        {
            ForgeLookData L = ForgeGetLook((uint)(i.crea.x + 0.5));
            float dim = i.crea.y, alert = i.crea.z, fade = i.crea.w;
            float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
            float3 n = normalize(i.normalWS);
            if (dot(n, V) < 0.0) n = -n;

            float3 c;
            float a;
        #if FORGE_CORE_MAT >= 0
            float4 lk = ForgeLookShade(FORGE_CORE_MAT, L, n, V, ForgeLookQ(i.rest.x, i.sAng.x, L), dim);
            c = lerp(lk.rgb, float3(0.3, 0.06, 0.05), alert * 0.4);
            c *= _ForgeCoreBright;
            a = lk.a * fade;
        #else
            c = ForgeCoreBare(L.colors[3].rgb, n, V, i.sAng.y, i.sAng.x, _ForgeIris * L.iris);
            c = lerp(c, float3(0.3, 0.06, 0.05), alert * 0.4);
            c *= _ForgeCoreBright * (0.55 + 0.45 * dim);
            a = fade;
        #endif
            return float4(c, a);
        }
        ENDHLSL

        // ---------------------------------------------------------------------------------------------------
        Pass
        {
            Name "ForgeCore"
            // ForwardOnly so it also renders when the renderer is Deferred (no GBuffer pass here).
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off                       // the web draws cores two-sided and flips n toward the eye
            ZTest LEqual
            ZWrite [_ZWrite]
            Blend One OneMinusSrcAlpha     // premultiplied; an opaque look writes alpha 1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            // multi_compile (6 variants), not shader_feature: materials made at runtime by ConfigureCoreMaterial
            // would otherwise find their variant stripped from the build.
            #pragma multi_compile_local _LOOK_CORE _LOOK_PLAIN _LOOK_SKIN _LOOK_GLASS _LOOK_EMBER _LOOK_SHELL

            ForgeCoreVaryings vert(ForgeCoreAttributes v)
            {
                ForgeCoreVaryings o = ForgeCoreVert(v);
                o.positionCS = ForgeForwardOnly(o.positionCS);
                return o;
            }

            half4 frag(ForgeCoreVaryings i) : SV_Target
            {
                float4 c = ForgeCoreShade(i);
                return half4(ForgeForwardBlend(c.rgb, c.a));
            }
            ENDHLSL
        }

        // ---------------------------------------------------------------------------------------------------
        // Display-referred (the web's own values and its own blend), into ForgeDisplayFeature's buffer.
        // Alpha blends as coverage (One, OneMinusSrcAlpha) so the feature can lay the buffer over the scene.
        Pass
        {
            Name "ForgeCoreDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest LEqual
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _LOOK_CORE _LOOK_PLAIN _LOOK_SKIN _LOOK_GLASS _LOOK_EMBER _LOOK_SHELL

            ForgeCoreVaryings vert(ForgeCoreAttributes v) { return ForgeCoreVert(v); }

            half4 frag(ForgeCoreVaryings i) : SV_Target
            {
                float4 c = ForgeCoreShade(i);
                return half4(saturate(c.rgb), saturate(c.a));
            }
            ENDHLSL
        }

        // ---------------------------------------------------------------------------------------------------
        // Depth prepass / depth texture. Same deformation, no shading. (Transparent-queue materials are not
        // drawn by URP's depth prepass, so glass never writes here.)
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

            float4 vertDepth(ForgeCoreAttributes v) : SV_POSITION
            {
                uint creature = ForgeCreatureIndex(v.instanceID);
                ForgeDeformed d = ForgeDeformPart(creature, v.offset, v.normalF, v.spine.x, v.spine.z, v.spine.y);
                return ForgeDepthBias(TransformWorldToHClip(d.positionWS), v.spine.y, 0.0);
            }

            half fragDepth() : SV_Target { return 0; }
            ENDHLSL
        }

        // No ShadowCaster: the web creatures cast no shadows. Add one (same vertex function, URP
        // ApplyShadowBias) if Symbiosis wants them.
    }
    FallBack Off
}
