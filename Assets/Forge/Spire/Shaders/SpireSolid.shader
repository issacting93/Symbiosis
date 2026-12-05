// Forge/SpireSolid — a tower's kit parts as solids (web: spire-solid.js's mesh; there it wears the creatures' surface shader).
//
// Vertex layout (Forge.Spire.SpireMeshes.Solid):
//   POSITION   float3  tower space, metres
//   NORMAL     float3  the surface's normal
//   TEXCOORD0  float4  x ao (1 open .. 0.35 deep in a crease), y how thick the part stands here (metres), z join (how much of what it
//                      stands on to light it by: 1 at a relief's foot, 0 at its crown), w section (SpireSolidSink.Secs; 16 = a pane)
//   TEXCOORD1  float4  xyz the normal of what the part stands on (the wall under a relief; straight out from the axis at a fin's root)
//
// One mesh is drawn for every place its ornament repeats round the axis (SpireCommon.hlsl: _SpireTurns).
// A style recipe: the same flat bands as the body, darker in a crease (ao), so an ornament reads as the wall's own stone with its
// drawing on it. A pane (the opening behind a bay's holes) is a window: most are lit warm, the rest dark.
// The Dark look: dark stone lit from one side. The web's stone bump, growth, wet sheen and light through thin parts are not here.
// Opaque, depth written, no culling. Passes as Forge/FloraTubes.
Shader "Forge/SpireSolid"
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

        struct SpireSolidAttributes
        {
            float3 pos   : POSITION;
            float3 nrm   : NORMAL;
            float4 misc  : TEXCOORD0;
            float4 blend : TEXCOORD1;
            uint instanceID : SV_InstanceID;
        };

        struct SpireSolidVaryings
        {
            float4 positionCS : SV_POSITION;
            float4 n    : TEXCOORD0;   // xyz the normal in world space (leaning to what the part stands on at its foot), w fog (Dark look)
            float4 w    : TEXCOORD1;   // xyz the world point, w ao
            float4 misc : TEXCOORD2;   // x section, y the instance's own number, zw unused
        };

        SpireSolidVaryings SpireSolidVert(SpireSolidAttributes v)
        {
            SpireSolidVaryings o;
            float4 t = SpireTurn(v.instanceID);
            float3 p = SpireTurned(v.pos, t);
            float3 n = SpireTurned(normalize(lerp(v.nrm, v.blend.xyz, saturate(v.misc.z) * 0.6) + 1e-6), t);
            float3 W = SpireWorld(p);
            o.positionCS = TransformWorldToHClip(W);
            o.n = float4(normalize(SpireWorldDir(n) + 1e-6), SpireFogAt(o.positionCS.w));
            o.w = float4(W, v.misc.x);
            o.misc = float4(v.misc.w, t.z, 0.0, 0.0);
            return o;
        }

        float3 SpireSolidShade(SpireSolidVaryings i)
        {
            float3 n = normalize(i.n.xyz);
            float ao = saturate(i.w.w);
            float3 warm = SpireWarm();
            float3 col = float3(0.0, 0.0, 0.0);
            if (i.misc.x > 15.5)
            {   // a pane behind a bay's holes: a window
                float isLit = step(0.4, frac(i.misc.y * 7.31 + _SpireParams.z * 0.37));
                float3 dark = _StKind.y > 0.5 ? _StInk.rgb * 0.7 : _SpireDark.rgb;
                col = lerp(dark, warm, lerp(0.06, 0.92, isLit));
                if (_StKind.y < 0.5) col = lerp(col, _SpireSky.rgb, i.n.w);
                return saturate(col);
            }
            if (_StKind.y > 0.5)
                col = StShade(i.w.xyz, n, 0.0, _SpireParams.x + (ao - 1.0) * 0.4, -1.0, i.positionCS.xy);
            else
            {
                float d = 0.5 + 0.5 * dot(n, normalize(float3(-0.45, 0.6, -0.55)));
                col = _SpireStone.rgb * (0.35 + 0.85 * d * d) * (0.35 + 0.65 * ao);
                col = lerp(col, _SpireSky.rgb, i.n.w);
            }
            return saturate(col);
        }
        ENDHLSL

        Pass
        {
            Name "SpireSolid"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            SpireSolidVaryings vert(SpireSolidAttributes v)
            {
                SpireSolidVaryings o = SpireSolidVert(v);
                o.positionCS = ForgeForwardOnly(o.positionCS);
                return o;
            }
            half4 frag(SpireSolidVaryings i) : SV_Target { return half4(ForgeToOutput(SpireSolidShade(i)), 1.0); }
            ENDHLSL
        }

        Pass
        {
            Name "SpireSolidDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            SpireSolidVaryings vert(SpireSolidAttributes v) { return SpireSolidVert(v); }
            half4 frag(SpireSolidVaryings i) : SV_Target { return half4(SpireSolidShade(i), 1.0); }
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
            float4 vert(SpireSolidAttributes v) : SV_POSITION { return SpireSolidVert(v).positionCS; }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
