// Forge/FloraLines — a grown plant's line work, and its leaves as filled shapes (web: LINE_VS + LINE_FS in packages/flora/flora-gpu.js).
//
// One shader, two materials (FloraField makes them):
//   lines   each segment a quad, widened on screen to _FloraWidthPx pixels (the web draws GL lines one device pixel wide). Blended
//           (alpha 0.95, less in the fog), depth-tested LEqual, no depth written: queue Transparent.
//   fills   the closed leaves again as triangles: opaque, depth written, _FloraLine.z (filled) = 1: queue Geometry.
// _SrcBlend / _DstBlend / _ZWrite carry the difference.
//
// Vertex layout (Forge.Flora.FloraMeshes):
//   POSITION   float3  this point of the plant (across, back, up: thousandths of its height)            web aPos
//   NORMAL     float3  its flutter: how far a leaf's point moves about the leaf's foot                   web aFlut
//   TEXCOORD0  float4  x phase, y born (0..1: when in the growing it appears), z leaf (1) or wood (0)    web aMisc
//                      w side: -1 | +1 across the segment (a line's quad), 0 (a fill's triangle)
//   TEXCOORD1  float4  xyz the segment's OTHER end, w +1 on the segment's first end, -1 on its second (so both ends agree which way the
//                      segment runs); a fill: unused
//   TEXCOORD2  float4  xyz the other end's flutter
//
// In the vertex stage, as on the web: a leaf flutters about its foot; the whole plant bends by height (FloraStand); it turns to its own
// facing; it shows as far as it has grown (hidden per fragment: moving a point away drew a streak from a half-grown line); the colour
// is the ink (wood) or the plant's tint (leaf), dimmer on the plant's far side, and fades to the sky with distance.
//
// Passes: FloraLines (UniversalForwardOnly: the fallback, converts display values to the camera's space; draws nothing while
// ForgeDisplayFeature runs), FloraLinesDisplay (LightMode ForgeDisplay: the display values as they are), DepthOnly (fills only matter).
Shader "Forge/FloraLines"
{
    Properties
    {
        [HideInInspector] _SrcBlend ("Src blend", Float) = 5
        [HideInInspector] _DstBlend ("Dst blend", Float) = 10
        [HideInInspector] _ZWrite ("Depth write", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeLook.hlsl"
        #include "Assets/Forge/Flora/Shaders/FloraCommon.hlsl"

        struct FloraLineAttributes
        {
            float3 pos   : POSITION;
            float3 flut  : NORMAL;
            float4 misc  : TEXCOORD0;
            float4 other : TEXCOORD1;
            float4 oflut : TEXCOORD2;
            uint instanceID : SV_InstanceID;
        };

        struct FloraLineVaryings
        {
            float4 positionCS : SV_POSITION;
            float4 col  : TEXCOORD0;   // rgb the plain look's colour, a fog
            float4 w    : TEXCOORD1;   // xyz the field point, w leaf
            float4 tint : TEXCOORD2;   // rgb the plant's tint, a hide (not grown yet)
        };

        // a leaf flutters about its foot (each leaf at its own rate, by its phase)
        float3 FloraFlutter(float3 P, float3 flut, float ph, float sway)
        {
            return P + flut * sin(_FloraTime * (1.5 + ph * 0.22) + ph * 7.0) * min(1.0, P.z / 400.0 + 0.25) * sway;
        }

        FloraLineVaryings FloraLineVert(FloraLineAttributes v)
        {
            FloraLineVaryings o;
            FloraInstance I = FloraGet(v.instanceID);
            float ph = v.misc.x, leaf = v.misc.z, side = v.misc.w, sway = I.B.z * _FloraWind.x;

            float2 xd = float2(0.0, 0.0), xdOther = float2(0.0, 0.0);
            float3 W = FloraStand(I, FloraFlutter(v.pos, v.flut, ph, sway), xd);
            float4 cs = TransformWorldToHClip(FloraWorld(W));
            float viewDepth = cs.w;

            // a line's quad: pushed across the segment's direction on screen, half the width each side
            if (abs(side) > 0.5)
            {
                float3 W2 = FloraStand(I, FloraFlutter(v.other.xyz, v.oflut.xyz, ph, sway), xdOther);
                float4 cs2 = TransformWorldToHClip(FloraWorld(W2));
                float2 a = cs.xy / max(cs.w, 1e-5), b = cs2.xy / max(cs2.w, 1e-5);
                float2 d = (b - a) * _ScreenParams.xy * v.other.w;
                float len = length(d);
                d = len > 1e-6 ? d / len : float2(1.0, 0.0);
                float2 across = float2(-d.y, d.x);
                cs.xy += across * side * (_FloraWidthPx / _ScreenParams.xy) * cs.w;
            }
            o.positionCS = cs;

            float3 c = lerp(_FloraInk.rgb, I.C.rgb, leaf) * clamp(0.8 + dot(xd, _FloraView.xy) * 0.0005, 0.5, 1.0);
            c = FloraMarked(c);
            // lift: low in a plant darker, each leaf a little apart
            c *= lerp(1.0, (0.5 + 0.65 * saturate(v.pos.z / 1000.0)) * (1.0 + 0.16 * sin(ph * 5.3)), _FloraLine.w);
            o.col = float4(c, FloraFogAt(viewDepth));
            o.w = float4(W, leaf);
            o.tint = float4(I.C.rgb, step(FloraShown(I), v.misc.y - 0.0001));
            return o;
        }

        // the display colour and its alpha (web LINE_FS). The fragment functions below first discard what has not grown yet (tint.a)
        float4 FloraLineShade(FloraLineVaryings i)
        {
            float alpha = _FloraLine.x, tintAmount = _FloraLine.y, filled = _FloraLine.z;
            if (_StKind.y < 0.5)
                return float4(saturate(lerp(i.col.rgb, _FloraSky.rgb, i.col.a)), alpha * (1.0 - 0.5 * i.col.a));

            float3 W = i.w.xyz;
            float3 c = StShade(W, float3(1.0, 0.0, 0.0), 1.0 - filled, -0.04, -1.0, i.positionCS.xy);
            if (i.w.w > 0.5 && _StKind.x < 0.5)
            {   // a leaf keeps some of its own colour, faded by the same bands
                float band = StBand(W, -1.0), L = StLamp(W);
                float3 t = lerp(i.tint.rgb, _StFog.rgb, saturate(pow(max(band, 0.0), _StDepth.w) * 0.95));
                t = lerp(t, _StWarm.rgb * lerp(0.55, 1.0, L), L * 0.62);
                c = lerp(c, t, tintAmount);
            }
            else if (i.w.w > 0.5 && _StKind.x < 1.5)
                c = lerp(c, i.tint.rgb * (1.2 - StBand(W, -1.0) * 0.7), tintAmount * 0.8);
            return float4(saturate(FloraMarked(c)), alpha);
        }
        ENDHLSL

        Pass
        {
            Name "FloraLines"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            ZTest LEqual
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            FloraLineVaryings vert(FloraLineAttributes v)
            {
                FloraLineVaryings o = FloraLineVert(v);
                o.positionCS = ForgeForwardOnly(o.positionCS);
                return o;
            }
            half4 frag(FloraLineVaryings i) : SV_Target
            {
                if (i.tint.a > 0.001) discard;
                float4 c = FloraLineShade(i);
                return half4(ForgeToOutput(c.rgb), c.a);
            }
            ENDHLSL
        }

        // Display-referred (the web's own values), into ForgeDisplayFeature's buffer, blended there as the web blends.
        Pass
        {
            Name "FloraLinesDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest LEqual
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            FloraLineVaryings vert(FloraLineAttributes v) { return FloraLineVert(v); }
            half4 frag(FloraLineVaryings i) : SV_Target
            {
                if (i.tint.a > 0.001) discard;
                float4 c = FloraLineShade(i);
                return half4(c.rgb, c.a);
            }
            ENDHLSL
        }

        // Depth prepass / depth texture: only the opaque fills are in it (URP's prepass takes the opaque queue).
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
            FloraLineVaryings vert(FloraLineAttributes v) { return FloraLineVert(v); }
            half frag(FloraLineVaryings i) : SV_Target { if (i.tint.a > 0.001) discard; return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
