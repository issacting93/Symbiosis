// Forge/SpireBody — a tower's lathed body (web: the occluder of creature-spire.js, drawn there for depth only), and the ground under it.
//
// Vertex layout (Forge.Spire.SpireMeshes.Body):
//   POSITION   float3  tower space, metres
//   NORMAL     float3  the frustum's own normal (a side's leans with its slope; a cap's is straight up or down)
//   TEXCOORD0  float2  x metres up its wall, y the wall's height in metres; 0, 0 where the side is not a steep wall
//
// A style recipe: flat bands by distance, ink to fog, _SpireParams.x paler, the lantern's warm light; windows in any wall over 5 m
// (spire-look.js: slots with a round head, the room behind seen through the opening, some of them lit warm). The Dark look: near black, the
// windows still lit. The web's stone (noise bump, masonry courses) and far walls (relief mapping) are not here.
// The ground: the same shader with _SpireIsGround = 1 (a flat disc; no windows).
// Opaque, depth written, no culling. Passes as Forge/FloraTubes.
Shader "Forge/SpireBody"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeLook.hlsl"
        #include "Assets/Forge/Flora/Shaders/FloraCommon.hlsl"
        #include "Assets/Forge/Spire/Shaders/SpireCommon.hlsl"

        struct SpireBodyAttributes
        {
            float3 pos  : POSITION;
            float3 nrm  : NORMAL;
            float4 wall : TEXCOORD0;
            uint instanceID : SV_InstanceID;
        };

        struct SpireBodyVaryings
        {
            float4 positionCS : SV_POSITION;
            float4 n    : TEXCOORD0;   // xyz the normal in world space, w |normal.y| in tower space
            float4 w    : TEXCOORD1;   // xyz the world point, w fog (Dark look)
            float4 rest : TEXCOORD2;   // xyz the point in tower space, w unused
            float4 wall : TEXCOORD3;   // x metres up the wall, y the wall's height
        };

        SpireBodyVaryings SpireBodyVert(SpireBodyAttributes v)
        {
            SpireBodyVaryings o;
            float4 t = SpireTurn(v.instanceID);
            float3 p = SpireTurned(v.pos, t), n = SpireTurned(v.nrm, t);
            float3 W = SpireWorld(p);
            o.positionCS = TransformWorldToHClip(W);
            o.n = float4(normalize(SpireWorldDir(n) + 1e-6), abs(n.y));
            o.w = float4(W, SpireFogAt(o.positionCS.w));
            o.rest = float4(p, 0.0);
            o.wall = float4(v.wall.xy, 0.0, 0.0);
            return o;
        }

        float3 SpireBodyShade(SpireBodyVaryings i)
        {
            float3 n = normalize(i.n.xyz);
            if (_SpireIsGround > 0.5)
            {
                if (_StKind.y > 0.5) return saturate(StShade(i.w.xyz, n, 0.0, _SpireParams.x * 0.5, -1.0, i.positionCS.xy));
                return saturate(lerp(_SpireGroundCol.rgb, _SpireSky.rgb, i.w.w));
            }
            float surround = 0.0, jamb = 0.0, inside = 0.0, glow = 0.0;
            SpireWindows(i.rest.xyz, i.n.w, i.wall.xy, surround, jamb, inside, glow);
            float3 warm = SpireWarm();
            float3 col = float3(0.0, 0.0, 0.0);
            if (_StKind.y > 0.5)
            {
                col = StShade(i.w.xyz, n, 0.0, _SpireParams.x + 0.06 * surround - 0.2 * jamb, -1.0, i.positionCS.xy);
                col = lerp(col, lerp(_StInk.rgb * 0.7, warm, glow), inside);
                col = lerp(col, warm, jamb * glow * 0.6);
            }
            else
            {
                col = _SpireDark.rgb * (1.0 + 0.6 * surround - 0.5 * jamb);
                col = lerp(col, warm * glow, inside);
                col = lerp(col, _SpireSky.rgb, i.w.w);
            }
            return saturate(col);
        }
        ENDHLSL

        Pass
        {
            Name "SpireBody"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            SpireBodyVaryings vert(SpireBodyAttributes v)
            {
                SpireBodyVaryings o = SpireBodyVert(v);
                o.positionCS = ForgeForwardOnly(o.positionCS);
                return o;
            }
            half4 frag(SpireBodyVaryings i) : SV_Target { return half4(ForgeToOutput(SpireBodyShade(i)), 1.0); }
            ENDHLSL
        }

        Pass
        {
            Name "SpireBodyDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            SpireBodyVaryings vert(SpireBodyAttributes v) { return SpireBodyVert(v); }
            half4 frag(SpireBodyVaryings i) : SV_Target { return half4(SpireBodyShade(i), 1.0); }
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
            float4 vert(SpireBodyAttributes v) : SV_POSITION { return SpireBodyVert(v).positionCS; }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
