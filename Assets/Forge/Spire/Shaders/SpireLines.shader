// Forge/SpireLines — a tower's line art: the kit parts' own drawings stood in the round, the level lines, the spun edges of walls, roofs
// and domes, and the drawing lying on each solid (web: built.lines of creature-spire.js, GL lines; and solid.lines of spire-solid.js).
//
// Each segment is a quad of four vertices, widened on screen to _SpireLine.y pixels (the web draws GL lines one device pixel wide), as
// the flora lines are.
//
// Vertex layout (Forge.Spire.SpireMeshes.Lines):
//   POSITION   float3  this end, tower space, metres
//   TEXCOORD2  float4  rgb the line's own colour (the part's stroke x the section's weight: display values), a the section's weight
//   TEXCOORD0  float4  xyz the segment's OTHER end, w side: -1 | +1 across the segment
//   TEXCOORD1  float4  x +1 on the segment's first end, -1 on its second (so both ends agree which way the segment runs)
//
// One mesh is drawn for every place its ornament repeats round the axis (SpireCommon.hlsl: _SpireTurns).
// Each end is brought _SpireParams.w metres (and a little more with distance) toward the camera before it is projected, so a line lying
// on a wall or on a solid is in front of it, and a line behind the tower is hidden by it.
// The Dark look: the line's own colour (the web's picture). A style recipe: the recipe's line colour over the band's own (StShade as line
// work), keeping _SpireLine.z of the line's own colour.
// Blended, depth-tested LEqual, no depth written: queue Transparent. Passes as Forge/FloraLines (no DepthOnly: nothing here is opaque).
Shader "Forge/SpireLines"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeLook.hlsl"
        #include "Assets/Forge/Flora/Shaders/FloraCommon.hlsl"
        #include "Assets/Forge/Spire/Shaders/SpireCommon.hlsl"

        struct SpireLineAttributes
        {
            float3 pos   : POSITION;
            float4 color : TEXCOORD2;
            float4 other : TEXCOORD0;
            float4 dir   : TEXCOORD1;
            uint instanceID : SV_InstanceID;
        };

        struct SpireLineVaryings
        {
            float4 positionCS : SV_POSITION;
            float4 col : TEXCOORD0;   // rgb the line's own colour, a its weight
            float4 w   : TEXCOORD1;   // xyz the world point, w fog (Dark look)
        };

        // a point of the tower in world space, brought a little toward the camera
        float3 SpireLineLifted(float3 p, float4 t)
        {
            float3 W = SpireWorld(SpireTurned(p, t));
            float3 toCam = _WorldSpaceCameraPos - W;
            float dist = length(toCam);
            return W + toCam / max(dist, 1e-4) * min(dist * 0.5, _SpireParams.w + dist * 0.0015);
        }

        SpireLineVaryings SpireLineVert(SpireLineAttributes v)
        {
            SpireLineVaryings o;
            float4 t = SpireTurn(v.instanceID);
            float3 W = SpireLineLifted(v.pos, t), W2 = SpireLineLifted(v.other.xyz, t);
            float4 cs = TransformWorldToHClip(W), cs2 = TransformWorldToHClip(W2);

            // the quad: pushed across the segment's direction on screen, half the width each side
            float2 a = cs.xy / max(cs.w, 1e-5), b = cs2.xy / max(cs2.w, 1e-5);
            float2 d = (b - a) * _ScreenParams.xy * v.dir.x;
            float len = length(d);
            d = len > 1e-6 ? d / len : float2(1.0, 0.0);
            float2 across = float2(-d.y, d.x);
            cs.xy += across * v.other.w * (_SpireLine.y / _ScreenParams.xy) * cs.w;

            o.positionCS = cs;
            o.col = v.color;
            o.w = float4(W, SpireFogAt(cs.w));
            return o;
        }

        float4 SpireLineShade(SpireLineVaryings i)
        {
            float alpha = _SpireLine.x * saturate(0.35 + 0.65 * i.col.a);
            if (_StKind.y < 0.5)
                return float4(saturate(lerp(i.col.rgb, _SpireSky.rgb, i.w.w)), alpha * (1.0 - 0.5 * i.w.w));
            float3 c = StShade(i.w.xyz, float3(1.0, 0.0, 0.0), 1.0, _SpireParams.x, -1.0, i.positionCS.xy);
            if (_StKind.x < 0.5)
            {   // keep a little of the line's own colour, faded by the same bands
                float band = StBand(i.w.xyz, -1.0);
                float3 own = lerp(i.col.rgb, _StFog.rgb, saturate(pow(max(band, 0.0), _StDepth.w) * 0.95));
                c = lerp(c, own, _SpireLine.z);
            }
            return float4(saturate(c), alpha);
        }
        ENDHLSL

        Pass
        {
            Name "SpireLines"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            ZTest LEqual
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            SpireLineVaryings vert(SpireLineAttributes v)
            {
                SpireLineVaryings o = SpireLineVert(v);
                o.positionCS = ForgeForwardOnly(o.positionCS);
                return o;
            }
            half4 frag(SpireLineVaryings i) : SV_Target
            {
                float4 c = SpireLineShade(i);
                return half4(ForgeToOutput(c.rgb), c.a);
            }
            ENDHLSL
        }

        // Display-referred (the web's own values), into ForgeDisplayFeature's buffer, blended there as the web blends.
        Pass
        {
            Name "SpireLinesDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest LEqual
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            SpireLineVaryings vert(SpireLineAttributes v) { return SpireLineVert(v); }
            half4 frag(SpireLineVaryings i) : SV_Target
            {
                float4 c = SpireLineShade(i);
                return half4(c.rgb, c.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
