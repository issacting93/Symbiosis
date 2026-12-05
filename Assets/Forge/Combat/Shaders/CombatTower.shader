// Forge/CombatTower — the body of the tower in the combat tank (Forge.Combat.CombatTower): a flat, unlit solid in one dark
// colour, depth-tested and depth-writing, so a creature behind the tower is hidden by it and one in front is not. The tower's
// lines (ten uprights, the rings, the cap) are marks, drawn over everything by Forge/TankMarks, as the combat page draws them.
//
// _Color is a display (sRGB) value, as the web's. The two passes are TankMarks.shader's, with the depth test on:
//   CombatTowerDisplay  LightMode ForgeDisplay: into ForgeDisplayFeature's display buffer, as it is.
//   CombatTower         the forward pass, when the feature is not running: converted to the project's colour space. Draws
//                       nothing while the feature runs (_ForgeDisplayActive).
Shader "Forge/CombatTower"
{
    Properties
    {
        _Color ("Colour (display value)", Color) = (0.05, 0.052, 0.06, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        float _ForgeDisplayActive;   // global, set by ForgeDisplayFeature while it draws a camera
        float4 _Color;

        struct TowerAttributes
        {
            float3 positionOS : POSITION;
        };

        struct TowerVaryings
        {
            float4 positionCS : SV_POSITION;
        };

        TowerVaryings TowerVert(TowerAttributes v)
        {
            TowerVaryings o;
            o.positionCS = TransformObjectToHClip(v.positionOS);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "CombatTower"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            TowerVaryings vert(TowerAttributes v)
            {
                TowerVaryings o = TowerVert(v);
                if (_ForgeDisplayActive > 0.5) o.positionCS = float4(2.0, 2.0, 2.0, 1.0);   // the display pass draws it instead
                return o;
            }
            half4 frag(TowerVaryings i) : SV_Target
            {
                float3 c = saturate(_Color.rgb);
            #if !defined(UNITY_COLORSPACE_GAMMA)
                c = c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4);   // sRGB to linear
            #endif
                return half4(c, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "CombatTowerDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex TowerVert
            #pragma fragment frag
            half4 frag(TowerVaryings i) : SV_Target { return half4(saturate(_Color.rgb), 1.0); }
            ENDHLSL
        }
    }
    FallBack Off
}
