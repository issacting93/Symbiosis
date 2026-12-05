// Forge/CreatureLines — a creature's line art as mitred ribbons, coloured by the iris film
// (web: FISH_VS with aNorm + LINE_FS in packages/render/ecology-render.js; the ribbons are
// packages/kit/ecology-species.js SPECIES_LINES build()).
//
// As on the web:
//  * The ribbon is ONE strip per stroke: every stroke point twice, pushed out along its mitre (TEXCOORD2, the
//    web's aNorm) IN THE DRAWING'S PLANE, before the vertex is deformed. So a line lies flat on the creature:
//    it narrows where a fin lifts away from the eye and bends with the body. (The first pass drew a separate
//    screen-facing quad per segment: blunt, overlapping ends at every corner, and the same width at any tilt.)
//  * Width. The web's half-width is "one CSS pixel at the depth the camera looks at", in tank units
//    (onePx(cam, dpr) = cam.px * dpr * 0.5). Here: _LineWidthPx DEVICE pixels of the camera's target, measured
//    at the depth of the creature's own middle (which is where the Specimen camera looks). The caller sets
//    _LineWidthPx = CSS pixels x the screen's scale (2 on a Retina display); SpecimenView does.
//    _LineWidthWorld > 0 (Forge.Tank's TankView sets it): the whole width in world units instead, the same for every
//    creature, which is the web's rule in a tank. 0 (the default, and Specimen): by pixels as above.
//  * Opaque, depth-tested, drawn a hair nearer than its own core (lineRaise + the per-part depth bias).
//  * No anti-aliasing on the web (it draws into an un-multisampled buffer). Leave MSAA off to match.
//
// Passes
//   ForgeLines         LightMode UniversalForwardOnly  the fallback when the ForgeDisplay renderer feature is not
//                      installed: converts the web's display values to linear and writes the camera target.
//                      Draws nothing while the feature is running (_ForgeDisplayActive).
//   ForgeLinesDisplay  LightMode ForgeDisplay          drawn only by Forge.Render.ForgeDisplayFeature into its
//                      display-referred buffer: the web's values, unconverted (the feature converts once).
//   ForgeLinesHidden   LightMode SRPDefaultUnlit       ZTest Greater: the part of a line hidden behind a solid,
//                      dimmed by _HiddenDim (0 = off). Not a web pass. Forward only.
//   DepthOnly
//   ForgeLinesGlow     LightMode ForgeLinesGlow        the halo: no depth test, BlendOp Max, alpha 0.22, x6 width
//                      (web: gl.blendEquation(gl.MAX), onePx * 6). Drawn by ForgeDisplayFeature / LinesGlowFeature.
Shader "Forge/CreatureLines"
{
    Properties
    {
        _LineWidthPx ("Line width (device pixels)", Float) = 2
        _LineWidthWorld ("Line width (world units; 0: by pixels at each creature's depth)", Float) = 0
        _LineAlpha ("Line alpha (web uAlpha)", Range(0, 1)) = 0.9
        _HiddenDim ("Hidden-behind-solid dim (0 off)", Range(0, 1)) = 0
        _GlowWidth ("Glow width (x line width)", Float) = 6
        _GlowAlpha ("Glow alpha (web 0.22)", Range(0, 1)) = 0.22
    }

    SubShader
    {
        // Drawn after the cores (queue 2000) so the hidden pass can test against their depth.
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+10" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeDeform.hlsl"
        #include "Assets/Forge/Render/ShaderLibrary/ForgeLook.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _LineWidthPx;
            float _LineWidthWorld;
            float _LineAlpha;
            float _HiddenDim;
            float _GlowWidth;
            float _GlowAlpha;
        CBUFFER_END

        struct LineAttributes
        {
            float3 offset    : POSITION;    // this point: body (x, 0, 0) at its own s; rig / bone part (x - anchorX, y - anchorY, 0) at the part's s. Species units
            float4 spine     : TEXCOORD0;   // x: s, y: part id, z: mode (-1 spine, -2 web rig, >= 0 bone), w: g (0 head end of the part .. 1 tail end; web vG)
            float4 mitre     : TEXCOORD2;   // xy: the mitre normal in the drawing's plane, already signed for this side and scaled by the mitre (web aNorm); zw unused
            float4 rest      : TEXCOORD3;   // x: rest s = the point's own place down the body, 0..1 (web vS); yzw unused
            uint   instanceID : SV_InstanceID;
        };

        struct LineVaryings
        {
            float4 positionCS : SV_POSITION;
            float4 data       : TEXCOORD0;   // g, s, angle, face
            nointerpolation float4 crea : TEXCOORD1;   // species, dim, alert, unused
        };

        // widthPx: the ribbon's whole width in pixels of the camera target (_ScreenParams).
        LineVaryings LineVert(LineAttributes v, float widthPx)
        {
            uint creature = ForgeCreatureIndex(v.instanceID);
            ForgeCreature cr = ForgeGetCreature(creature);
            ForgeLookData L = ForgeGetLook(cr.species);
            float sc = ForgeCreatureScale(cr);

            // one pixel in world units at the depth of the creature's middle (web cam.px at the look-at depth)
            float4 cc = TransformWorldToHClip(ForgeCreatureCentre(creature));
            float worldPerPx = 2.0 * max(abs(cc.w), 1e-4) / (max(abs(UNITY_MATRIX_P._m11), 1e-6) * max(_ScreenParams.y, 1.0));
            float halfW = 0.5 * widthPx * worldPerPx / max(sc, 1e-9);   // species units (web uLineW / sc)
            // A tank of many creatures (Forge.Tank): the web's own rule, one width in world units for every creature (its onePx at
            // the depth the camera looks at), so far creatures get thinner lines. widthPx / _LineWidthPx keeps the glow pass's x6.
            if (_LineWidthWorld > 0.0)
                halfW = 0.5 * _LineWidthWorld * (widthPx / max(_LineWidthPx, 1e-6)) / max(sc, 1e-9);

            float3 off = v.offset;
            float s = v.spine.x;
            ForgeWidenLine(off, s, v.mitre.xy, halfW, v.spine.z, cr.species);
            ForgeDeformed a = ForgeDeformPart(creature, off, float3(0.0, 0.0, 1.0), s, v.spine.z, v.spine.y);

            // web: w += normalize(uCam - w) * uRaise * sc — lift the drawing onto the core it outlines
            float3 w = a.positionWS + normalize(_WorldSpaceCameraPos - a.positionWS) * (L.lineRaise * sc);

            LineVaryings o;
            o.positionCS = ForgeDepthBias(TransformWorldToHClip(w), v.spine.y, 1.0);   // lines: layer 1 (web uLayer)
            float face = abs(dot(a.upWS, normalize(_WorldSpaceCameraPos - w)));          // web vFace
            o.data = float4(v.spine.w, v.rest.x, a.angle, face);
            o.crea = float4((float)cr.species, cr.dim, cr.alert, 0.0);
            return o;
        }

        float3 LineShade(LineVaryings i, float alpha)
        {
            ForgeLookData L = ForgeGetLook((uint)(i.crea.x + 0.5));
            return ForgeLineColor(L, i.data.x, i.data.z, i.data.y, i.crea.y, i.crea.z, i.data.w, alpha);
        }
        ENDHLSL

        // ---------------------------------------------------------------------------------------------------
        Pass
        {
            Name "ForgeLines"
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            LineVaryings vert(LineAttributes v)
            {
                LineVaryings o = LineVert(v, _LineWidthPx);
                o.positionCS = ForgeForwardOnly(o.positionCS);
                return o;
            }
            half4 frag(LineVaryings i) : SV_Target { return half4(ForgeToOutput(saturate(LineShade(i, _LineAlpha))), 1.0); }
            ENDHLSL
        }

        // ---------------------------------------------------------------------------------------------------
        // Display-referred (the web's own values), into ForgeDisplayFeature's buffer. Alpha 1 = covered.
        Pass
        {
            Name "ForgeLinesDisplay"
            Tags { "LightMode" = "ForgeDisplay" }
            Cull Off
            ZTest LEqual
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            LineVaryings vert(LineAttributes v) { return LineVert(v, _LineWidthPx); }
            half4 frag(LineVaryings i) : SV_Target { return half4(saturate(LineShade(i, _LineAlpha)), 1.0); }
            ENDHLSL
        }

        // ---------------------------------------------------------------------------------------------------
        Pass
        {
            Name "ForgeLinesHidden"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZTest Greater
            ZWrite Off
            Blend One One          // GUESS: the web has no such pass. Additive keeps a dimmed line from
                                   // overwriting the solid in front of it; tune _HiddenDim to taste.

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            LineVaryings vert(LineAttributes v)
            {
                LineVaryings o = LineVert(v, _LineWidthPx);
                o.positionCS = ForgeForwardOnly(o.positionCS);
                return o;
            }
            half4 frag(LineVaryings i) : SV_Target
            {
                if (_HiddenDim <= 0.0) discard;
                return half4(ForgeToOutput(saturate(LineShade(i, _LineAlpha))) * _HiddenDim, 0.0);
            }
            ENDHLSL
        }

        // ---------------------------------------------------------------------------------------------------
        // Depth prepass / depth texture (same ribbon, so URP depth priming's ZTest Equal still matches).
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
            float4 vertDepth(LineAttributes v) : SV_POSITION { return LineVert(v, _LineWidthPx).positionCS; }
            half fragDepth() : SV_Target { return 0; }
            ENDHLSL
        }

        // ---------------------------------------------------------------------------------------------------
        // The halo's source. Drawn only by a renderer feature, into its own small buffer. Display-referred
        // values (the web's glow chain ran entirely on them).
        Pass
        {
            Name "ForgeLinesGlow"
            Tags { "LightMode" = "ForgeLinesGlow" }
            Cull Off
            ZTest Always
            ZWrite Off
            BlendOp Max
            Blend One One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            LineVaryings vert(LineAttributes v) { return LineVert(v, _LineWidthPx * _GlowWidth); }
            half4 frag(LineVaryings i) : SV_Target { return half4(saturate(LineShade(i, _GlowAlpha)), 1.0); }
            ENDHLSL
        }
    }
    FallBack Off
}
