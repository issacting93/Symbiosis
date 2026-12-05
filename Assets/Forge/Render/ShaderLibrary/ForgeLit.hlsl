// ForgeLit.hlsl — the optional "Lit" look for Forge creature cores: the same vertices, the same deformation
// (ForgeDeform.hlsl) and the same per-species look (five colours, pattern, fresnel, opacity, emissive, material:
// ForgeLook.hlsl's ForgeLookData), but shaded by URP's real lights instead of the web's one fixed light.
//
// NOT part of the web replica. Forge/CreatureCore + ForgeLook.hlsl stay as they are; this file only reads them.
//
// The picture it is after (second pass; the first one came out as an even, chalky fill):
//   * The body stays DARK. A surface only reflects a dark version of its body colour; what reads as colour is
//     LIGHT: the look's emissive along its pattern (in the accent colour, as the replica draws its veins), light
//     that comes THROUGH thin parts from behind (in the glow colour), and the rim.
//   * Thickness is the sculpting tool. The creatures are nearly flat and seen from above, so normals alone give
//     little form. Every vertex knows its height above its part's own plane; relH = that height over the
//     creature's greatest height (0 at a part's rim .. 1 at the thickest point of the body). Thin = lets light
//     through (Beer-Lambert), thick = dark and dense, a part's rim = a crease under front light.
//   * A see-through look (glass, opacity < 1) is drawn in several unsorted layers. Its surface is weighed by its
//     coverage, its light is not; and a bright layer covers what is behind it, so a stack of layers settles
//     instead of adding up without end.
//   * Nothing is tonemapped (the lit scene's Volume uses Tonemapping: None, so the line art keeps the web's
//     exact values). What is brighter than white leans toward the species' LINE colour (_Heat) before it clips.
//   * _LitAmount 1 -> 0 blends all of it back to the replica's flat graphic shading (ForgeLookShade).
//
// What URP gives here: the main light with its shadow map (and cookie), every additional light (the Forward+
// cluster loop or the Forward per-object loop), ambient from the ambient probe / light probes (SampleSH),
// screen-space AO when the renderer has the feature, the camera's opaque and depth textures.
//
// COLOUR. The five look colours are sRGB hex values; here they are converted to linear ONCE and everything is
// computed and written in linear HDR. Colours are mixed in sRGB first where the web mixed them, then converted.
//
// REQUIRES, included before this file (see CreatureCoreLit.shader):
//   URP Core.hlsl, Lighting.hlsl, DeclareDepthTexture.hlsl, DeclareOpaqueTexture.hlsl, ForgeDeform.hlsl, ForgeLook.hlsl
// and FORGE_LIT_MAT defined to a FORGE_MAT_* value or -1 (the bare core) before ForgeLitFragment is compiled.

#ifndef FORGE_LIT_INCLUDED
#define FORGE_LIT_INCLUDED

CBUFFER_START(UnityPerMaterial)
    float _Look;
    float _SrcBlend;
    float _DstBlend;
    float _ZWrite;
    float _LitTransparent;   // 1: blended (glass, or opacity < 1): alpha is written, screen-space AO is skipped
    float _Flatten;          // 0..1 scale on each material's own normal flattening
    float _Transmission;     // light through thin parts
    float _RimBoost;         // fresnel rim
    float _EmissiveHDR;      // emissive / ember veins multiplier (above 1 so Bloom sees it)
    float _CreaseAO;         // darkening at part rims
    float _ShadeFloor;       // how much of the look's shade colour shows with no light at all
    float _SpecBoost;        // highlights
    float _Refraction;       // glass: 0 off; > 0 bends the camera's opaque texture (needs Opaque Texture on the URP asset)
    float _DepthFade;        // blended looks: world units over which they fade into what is behind (needs Depth Texture); 0 off
    float _LitAmount;        // 1: fully lit; 0: the replica's flat shading (ForgeLookShade)
    float _Heat;             // how far light brighter than white leans toward the species' line colour
    float _LitVersion;       // not read here: which pass of tuning a saved material's sliders belong to (ForgeLit.cs)
CBUFFER_END

// Set by a lighting rig (SpecimenLightRig). Both are written so that unset (0) means no change:
float _ForgeLitEmissiveRig;   // added to 1: the rig's gain on emissive
float _ForgeLitFlatRig;       // 1 - the rig's lit amount: 0 fully lit, 1 the replica's flat shading

struct ForgeLitAttributes
{
    float3 offset     : POSITION;
    float3 normalF    : NORMAL;
    float4 color      : COLOR;       // optional baked crease AO in red. A mesh with no colours reads as white
    float4 spine      : TEXCOORD0;   // x: s, y: part id, z: mode, w: unused
    float4 rest       : TEXCOORD1;   // xyz: rest point in body lengths (across signed, along, height)
    uint   instanceID : SV_InstanceID;
};

struct ForgeLitVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS   : TEXCOORD1;
    float3 smoothWS   : TEXCOORD2;   // the smoothed ("soap bar") normal
    float4 rest       : TEXCOORD3;   // xyz: rest point in body lengths; w: 1 for a fin / wing / whisker (a membrane), 0 for the body
    float4 sAngAo     : TEXCOORD4;   // s, part angle, baked AO, relH (height over the creature's greatest height, 0..1)
    nointerpolation float4 crea : TEXCOORD5;   // species, dim, alert, fade
};

ForgeLitVaryings ForgeLitVert(ForgeLitAttributes v)
{
    ForgeLitVaryings o = (ForgeLitVaryings)0;
    uint creature = ForgeCreatureIndex(v.instanceID);
    ForgeCreature cr = ForgeGetCreature(creature);
    ForgeDeformed d = ForgeDeformPart(creature, v.offset, v.normalF, v.spine.x, v.spine.z, v.spine.y);

    float mode = v.spine.z;
    float membrane = (mode < -1.5 || mode > -0.5) ? 1.0 : 0.0;
    // which side of the part's own plane the vertex is on, eased through zero at the rim
    float hz = clamp(v.rest.z * 60.0, -1.0, 1.0);
    float3 smoothN = d.upWS * hz;
    if (membrane < 0.5)
    {
        // the body as ONE rounded mass: up on its back, turning sideways toward its flanks
        float3 P, T, Lf, U;
        ForgeSpineFrame(creature, v.spine.x, P, T, Lf, U);
        smoothN = U * hz + Lf * (clamp(v.rest.x * 6.0, -1.0, 1.0) * 0.8);
    }
    smoothN = normalize(smoothN + d.normalWS * 0.2 + float3(0.0, 1e-6, 0.0));

    o.positionCS = ForgeDepthBias(TransformWorldToHClip(d.positionWS), v.spine.y, 0.0);
    o.positionWS = d.positionWS;
    o.normalWS   = d.normalWS;
    o.smoothWS   = smoothN;
    o.rest       = float4(v.rest.xyz, membrane);
    // the creature's greatest height in body lengths: SpecimenView stores it (x 1.05) as the look's line raise
    ForgeLookData Lv = ForgeGetLook(cr.species);
    ForgeRig rg = ForgeGetRig(cr.species);
    float hmax = Lv.lineRaise / (1.05 * max(rg.len, 1e-6));
    float relH = saturate(abs(v.rest.z) / (hmax > 1e-5 ? hmax : 0.035));
    o.sAngAo     = float4(v.rest.y, d.angle, v.color.r, relH);
    o.crea       = float4((float)cr.species, cr.dim, cr.alert, cr.fade);
    return o;
}

// The clip-space position alone (depth, depth-normals and shadow passes use the same deformation).
float3 ForgeLitPositionWS(ForgeLitAttributes v, out float3 normalWS)
{
    uint creature = ForgeCreatureIndex(v.instanceID);
    ForgeDeformed d = ForgeDeformPart(creature, v.offset, v.normalF, v.spine.x, v.spine.z, v.spine.y);
    normalWS = d.normalWS;
    return d.positionWS;
}

// ---------------------------------------------------------------------------------------------------------
// light gathering

struct ForgeLitSurface
{
    float3 N;          // shading normal (flattened toward the smoothed one), facing the eye
    float3 Nd;         // the true normal, facing the eye: highlights, pores
    float3 V;
    float  wrap;       // 0: plain Lambert; 1: light reaches all the way round
    float  specPower;
};

struct ForgeLitSums
{
    float3 diffuse;    // wrapped diffuse light
    float3 band;       // light in the terminator band only
    float3 spec;       // highlight
    float3 through;    // light arriving from behind (the surface's own thinness is applied by the caller)
    float3 edge;       // light that catches the rim (stronger from behind)
    float  strong;     // how hard the surface is lit directly (pores, glints)
};

void ForgeLitAddLight(inout ForgeLitSums sum, ForgeLitSurface s, Light light, float directAO)
{
    float3 Ld = light.direction;
    float3 unshadowed = light.color * light.distanceAttenuation;
    float3 radiance = unshadowed * (light.shadowAttenuation * directAO);
    // a thin part is not a wall: most of the light still comes through where the shadow map says "dark"
    float3 soft = unshadowed * lerp(1.0, light.shadowAttenuation, 0.35);

    float ndl = dot(s.N, Ld);
    float w = saturate((ndl + s.wrap) / (1.0 + s.wrap));
    sum.diffuse += radiance * w;
    sum.band    += radiance * (smoothstep(0.0, 0.22, w) * (1.0 - smoothstep(0.22, 0.6, w)));

    float3 H = normalize(Ld + s.V + float3(0.0, 1e-6, 0.0));
    float ndh = max(dot(s.Nd, H), 1e-4);
    sum.spec += radiance * (pow(ndh, s.specPower) * saturate(ndl * 4.0 + 0.5));

    // from behind: the far side being lit, plus the eye looking toward the lamp through the part
    float behind = saturate(dot(-s.V, Ld));          // 1: the eye looks straight into the light
    float back = 0.45 * saturate(dot(-s.N, Ld)) + 0.55 * behind * behind;
    sum.through += soft * back;

    sum.edge   += soft * (0.2 + 0.8 * behind);
    sum.strong += dot(radiance, float3(0.2126, 0.7152, 0.0722)) * saturate(ndl) * saturate(ndl);
}

// The name and type `InputData inputData` are what URP's LIGHT_LOOP_BEGIN macro needs in scope (Forward+).
ForgeLitSums ForgeLitGather(InputData inputData, ForgeLitSurface s, float4 shadowCoord, float directAO)
{
    ForgeLitSums sum = (ForgeLitSums)0;
    half4 shadowMask = half4(1.0, 1.0, 1.0, 1.0);

    Light mainLight = GetMainLight(shadowCoord, inputData.positionWS, shadowMask);
    ForgeLitAddLight(sum, s, mainLight, directAO);

#if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
    uint pixelLightCount = GetAdditionalLightsCount();

    #if defined(USE_CLUSTER_LIGHT_LOOP) && USE_CLUSTER_LIGHT_LOOP
    // Forward+: directional lights other than the main one are not in the clusters
    UNITY_LOOP for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        Light dirLight = GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask);
        ForgeLitAddLight(sum, s, dirLight, directAO);
    }
    #endif

    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light addLight = GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask);
        ForgeLitAddLight(sum, s, addLight, directAO);
    LIGHT_LOOP_END
#endif
    return sum;
}

// ---------------------------------------------------------------------------------------------------------

float3 ForgeLitLin(float3 srgb) { return ForgeSRGBToLinear(saturate(srgb)); }
float  ForgeLitLum(float3 c)    { return dot(c, float3(0.2126, 0.7152, 0.0722)); }

// The replica's flat shading for this fragment (the 0 end of the lit amount), as the forward fallback of
// Forge/CreatureCore writes it: linear, premultiplied, with its alpha.
float4 ForgeLitFlat(int mat, ForgeLookData L, ForgeLitVaryings i, float3 Nd, float3 V, float2 q, bool blended)
{
    float dim = i.crea.y, alert = i.crea.z, fade = i.crea.w;
    float3 c = float3(0.0, 0.0, 0.0);
    float a = 1.0;
    if (mat >= 0)
    {
        float4 lk = ForgeLookShade(mat, L, Nd, V, q, dim);
        c = lerp(lk.rgb, float3(0.3, 0.06, 0.05), alert * 0.4) * _ForgeCoreBright;
        a = lk.a * fade;
    }
    else
    {
        c = ForgeCoreBare(L.colors[3].rgb, Nd, V, i.sAngAo.y, i.sAngAo.x, _ForgeIris * L.iris);
        c = lerp(c, float3(0.3, 0.06, 0.05), alert * 0.4) * (_ForgeCoreBright * (0.55 + 0.45 * dim));
        a = fade;
    }
    if (blended) return ForgeForwardBlend(c, a);
    return float4(ForgeToOutput(saturate(c)), 1.0);
}

// Returns linear HDR colour, PREMULTIPLIED by alpha, and alpha (1 for an opaque look).
// mat: FORGE_MAT_* or -1 for the bare core (a literal, so the other branches compile away).
float4 ForgeLitShade(int mat, ForgeLitVaryings i)
{
    ForgeLookData L = ForgeGetLook((uint)(i.crea.x + 0.5));
    float dim = i.crea.y, alert = i.crea.z, fade = i.crea.w;
    float membrane = saturate(i.rest.w);
    float relH = saturate(i.sAngAo.w);                              // 0 at a part's rim .. 1 at the creature's thickest point
    bool blended = _LitTransparent > 0.5;

    float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
    float3 Nd = normalize(i.normalWS + float3(0.0, 1e-6, 0.0));
    bool backFace = dot(Nd, V) < 0.0;
    if (backFace) Nd = -Nd;
    float3 Ns = normalize(i.smoothWS + float3(0.0, 1e-6, 0.0));
    if (dot(Ns, V) < 0.0) Ns = -Ns;

    // per material: how far the light sees the smoothed mass, how far it wraps, how tight the highlight is
    float flatten = 0.2, wrap = 0.3, specPower = 40.0;
    if (mat == FORGE_MAT_SKIN)       { flatten = 0.85; wrap = 0.6;  specPower = 18.0; }
    else if (mat == FORGE_MAT_PLAIN) { flatten = 0.5;  wrap = 0.45; specPower = 12.0; }
    else if (mat == FORGE_MAT_GLASS) { flatten = 0.2;  wrap = 0.35; specPower = 90.0; }
    else if (mat == FORGE_MAT_EMBER) { flatten = 0.35; wrap = 0.25; specPower = 30.0; }
    else if (mat == FORGE_MAT_SHELL) { flatten = 0.1;  wrap = 0.15; specPower = 70.0; }
    flatten = saturate(flatten * _Flatten);

    ForgeLitSurface s;
    s.Nd = Nd;
    s.N = normalize(lerp(Nd, Ns, flatten));
    s.V = V;
    s.wrap = wrap;
    s.specPower = specPower;

    // thickness: the thick middle of the body; how much light gets through (Beer-Lambert over the part's own
    // thickness; a fin or wing always lets some through)
    float mass = smoothstep(0.12, 0.75, relH) * (1.0 - membrane);
    float thin = saturate(max(exp(-14.0 * relH), membrane * 0.22)) * _Transmission;

    float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
    InputData inputData = (InputData)0;
    inputData.positionWS = i.positionWS;
    inputData.normalWS = s.N;
    inputData.viewDirectionWS = V;
    inputData.normalizedScreenSpaceUV = screenUV;

#if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
    float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
#else
    float4 shadowCoord = float4(0.0, 0.0, 0.0, 0.0);
#endif
    inputData.shadowCoord = shadowCoord;

    // occlusion: the crease where a body part's height runs out at its rim (parts meet there), any baked
    // vertex AO, and URP's screen-space AO for opaque looks
    float crease = lerp(1.0, smoothstep(0.0, 0.22, relH), 0.75 * (1.0 - membrane));
    crease = lerp(1.0, crease * saturate(i.sAngAo.z), saturate(_CreaseAO));
    float aoDirect = 1.0, aoIndirect = 1.0;
#if defined(_SCREEN_SPACE_OCCLUSION)
    if (!blended)
    {
        AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);
        aoDirect = aoFactor.directAmbientOcclusion;
        aoIndirect = aoFactor.indirectAmbientOcclusion;
    }
#endif

    ForgeLitSums lit = ForgeLitGather(inputData, s, shadowCoord, aoDirect * lerp(1.0, crease, 0.6));
    float3 ambient = max(SampleSH(s.N), 0.0) * (aoIndirect * crease);

    // the look
    float3 pal0 = L.colors[0].rgb, pal1 = L.colors[1].rgb, pal2 = L.colors[2].rgb, pal3 = L.colors[3].rgb, pal4 = L.colors[4].rgb;
    float2 q = ForgeLookQ(i.rest.x, i.sAngAo.x, L);
    float pat = ForgePattern(q, L) * min(1.0, L.vein * 1.7);
    float koi = step(3.5, L.pattern) * step(L.pattern, 4.5);
    float seed = L.veinSeed;

    float ndv = saturate(dot(Nd, V));
    float fr = pow(1.0 - ndv, 2.6);
    float3 bodyS = lerp(pal0, pal4, pat * lerp(mat == FORGE_MAT_SKIN ? 0.55 : 0.8, 0.96, koi));
    float3 body = ForgeLitLin(bodyS), shade = ForgeLitLin(pal1), glow = ForgeLitLin(pal2), accent = ForgeLitLin(pal4);
    float3 light = lit.diffuse + ambient;                 // everything that lights a matte surface
    float3 edge = lit.edge + ambient;                     // what a rim can catch
    float emis = _EmissiveHDR * (1.0 + _ForgeLitEmissiveRig);
    float cloud = ForgeLfbm(q * 5.0, seed);               // a slow noise: where glass is denser, where the glow gathers
    // light that came through the part takes the creature's own colour; the lamp's colour only tints it
    float3 thr = (0.8 * ForgeLitLum(lit.through) + 0.2 * lit.through) * thin;
    float strong = smoothstep(0.35, 1.1, lit.strong);

    float3 c = float3(0.0, 0.0, 0.0);      // the surface: what it reflects
    float3 add = float3(0.0, 0.0, 0.0);    // light: through, rim, highlight, emissive
    float a = 1.0;

    if (mat == FORGE_MAT_PLAIN)
    {   // matte; a velvet sheen of the glow colour toward the edge, which light from behind brightens
        c = body * light * 0.7 + shade * _ShadeFloor;
        add += glow * pow(1.0 - ndv, 1.6) * (0.06 + 0.5 * edge) * _RimBoost;
        add += lerp(body, glow, 0.5) * thr * 0.7;
    }
    else if (mat == FORGE_MAT_SKIN)
    {   // one soft mass: light wraps round it; a warm band where it turns to shade; pores and the veins' glint
        // only in strong direct light; light from behind glows through the thin parts
        float3 flesh = ForgeLitLin(lerp(bodyS, bodyS * 0.78 + pal2 * 0.22, ForgeLfbm(q * 9.0, seed)));
        float3 warm = ForgeLitLin(lerp(pal4, float3(0.6, 0.1, 0.06), 0.55));
        c = flesh * light * 0.8 + shade * _ShadeFloor;
        c += warm * lit.band * 0.4;
        c *= 1.0 - 0.28 * ForgeLn2(q * 240.0, seed) * strong;
        add += lit.spec * (0.12 * strong * _SpecBoost);
        add += accent * (pat * strong * 0.35);
        add += (flesh * 0.35 + warm * 0.9 + glow * 0.35) * thr;
        add += glow * (fr * 0.25) * (0.1 + edge) * _RimBoost;
    }
    else if (mat == FORGE_MAT_GLASS)
    {   // clear and dark face-on, denser and deeper in colour where the body is thick, a bright rim; light
        // from behind fills the thin parts, mottled, with the pattern's veins standing dark in it
        a = saturate((0.08 + 0.5 * pat + 0.22 * cloud) * 0.7 + fr * 0.95 + mass * 0.4);
        float3 inside = ForgeLitLin(bodyS * 0.7);
        float3 deep = ForgeLitLin(lerp(bodyS, pal2, 0.45)) * 0.3;
        c = lerp(lerp(inside, deep, mass), glow, fr) * (0.03 + light);
        add += lerp(float3(1.0, 1.0, 1.0), glow, 0.5) * lit.spec * (0.3 * _SpecBoost);
        add += glow * (fr * fr) * (0.25 + 1.6 * edge) * _RimBoost;
        float mottle = 0.3 + 0.7 * smoothstep(0.32, 0.68, ForgeLfbm(q * 11.0, seed));
        add += lerp(glow, accent, 0.6 * pat) * thr * ((1.0 - 0.8 * pat) * mottle * 0.75);
        if (L.tint > 0.0)
        {   // tinted glass: the body colour shows through it
            a = max(a, L.tint * (0.62 + 0.3 * pat));
            c = lerp(c, body * (0.6 + 0.3 * fr) * (0.03 + light), L.tint * 0.9);
        }
    }
    else if (mat == FORGE_MAT_EMBER)
    {   // a dark crust, lit from inside along the pattern (or veins of its own); a pulse runs head to tail.
        // The veins are well above white, so Bloom takes them
        float wave = 0.5 + 0.5 * sin(q.y * 9.0 - _ForgeTime * 1.6);
        float vein = L.pattern > 0.5 ? pat : 1.0 - smoothstep(0.0, 0.12, ForgeRidge(q * 12.0, seed));
        float3 crust = ForgeLitLin(pal1 * 1.2 + pal0 * 0.14);
        c = crust * light * 0.8 + shade * (_ShadeFloor * 0.5);
        float heat = vein * (0.3 + 1.7 * wave * wave * wave);
        add += (glow * 3.0 + accent * (1.5 * vein * vein)) * (heat * emis);
        add += accent * (fr * 0.5) * (0.1 + edge) * _RimBoost;
        add += glow * thr * 0.5;
    }
    else if (mat == FORGE_MAT_SHELL)
    {   // a beetle's back: the colour turns with the view angle (body, accent, then glow at the edge) and
        // again with each light's highlight
        float th = ndv * 1.6 + ForgeLfbm(q * 6.0, seed) * 0.5;
        float3 filmS = lerp(bodyS, pal4, smoothstep(0.25, 0.75, 0.5 + 0.5 * sin(th * 6.2831)));
        filmS = lerp(filmS, pal2, pow(1.0 - ndv, 1.5));
        float3 film = ForgeLitLin(filmS);
        c = film * light * (0.45 + 0.75 * fr) + shade * _ShadeFloor;
        add += lerp(accent, glow, fr) * lit.spec * (2.2 * _SpecBoost);
        add += film * fr * edge * (0.6 * _RimBoost);
        add += glow * thr * 0.25;
    }
    else
    {   // the bare core: near-black, lit in the species' line colour, the iris colour where the skin turns away
        float3 hi = ForgeLitLin(pal3);
        float3 iris = ForgeLitLin(ForgeIris(pal3, i.sAngAo.y, i.sAngAo.x, 0.0, _ForgeIris * L.iris));
        c = hi * 0.25 * light + hi * (_ShadeFloor * 0.25);
        add += iris * pow(1.0 - ndv, 2.4) * 0.45 * (0.1 + edge) * _RimBoost;
        add += lit.spec * (0.2 * _SpecBoost);
        add += hi * thr * 0.5;
    }

    if (mat >= 0)
    {
        // the look's fresnel rim in the glow colour: partly its own light (so it reads on black), partly caught light
        float rim = pow(1.0 - ndv, 3.0) * L.fresnel;
        add += lerp(glow, float3(1.0, 1.0, 1.0), 0.25) * rim * (0.3 + 1.5 * edge) * _RimBoost;
        a = min(1.0, a + rim * 0.6);
        // emissive, the creature's own light: a faint fill, more in the thick of the body where the slow noise
        // gathers it, and the pattern drawn in the accent colour (the replica's veins)
        float em = L.emissive * 1.3 * emis;
        add += ForgeLitLin(lerp(bodyS, pal2, 0.8)) * (em * (0.02 + 0.3 * mass * cloud));
        add += accent * (em * 0.55 * pat * pat);
    }

    c = max(c, 0.0);
    add = max(add, 0.0);
    // heat: light brighter than white leans toward the species' line colour instead of clipping to a flat primary
    add += ForgeLitLin(pal3) * (max(max(add.r, max(add.g, add.b)) - 1.0, 0.0) * _Heat);

    float grade = (0.55 + 0.45 * dim) * _ForgeCoreBright;
    float3 alertC = float3(0.073, 0.005, 0.004);
    float4 o;
    if (blended)
    {   // the surface is weighed by its coverage, its light is not; a bright layer covers what is behind it
        float op = (mat >= 0 ? L.opacity : 1.0) * fade;
        float cover = saturate(max(a, saturate(max(add.r, max(add.g, add.b)) * 0.8)) * op);
        float3 rgb = lerp(c * (a * op) + add * op, alertC * cover, alert * 0.4) * grade;
        o = float4(rgb, cover);
    }
    else
    {
        o = float4(lerp(c + add, alertC, alert * 0.4) * grade, 1.0);
    }

    // the dial: toward the replica's flat graphic shading
    float amount = saturate(_LitAmount * (1.0 - _ForgeLitFlatRig));
    if (amount < 0.999)
        o = lerp(ForgeLitFlat(mat, L, i, Nd, V, q, blended), o, amount);
    o = max(o, 0.0);

    if (!blended) return float4(o.rgb, 1.0);

    // blended looks -------------------------------------------------------------------------------------
    if (_DepthFade > 0.0)
    {   // fade out where this surface meets whatever is already in the depth texture (a floor, a rock, another creature)
        float sceneZ = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
        float fragZ = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
        o *= saturate((sceneZ - fragZ) / _DepthFade);
    }
    if (mat == FORGE_MAT_GLASS && _Refraction > 0.0)
    {   // the scene behind, bent by the surface and tinted by the body where it is thick. Front faces only: the
        // far side would be overwritten anyway
        if (backFace) discard;
        float3 nV = mul((float3x3)UNITY_MATRIX_V, Nd);
        float2 uv = saturate(screenUV + nV.xy * (_Refraction * 0.05 * (1.0 - ndv * 0.5)));
        float3 behind = SampleSceneColor(uv) * lerp(float3(1.0, 1.0, 1.0), saturate(body * 1.6 + 0.15), mass * 0.8);
        return float4(o.rgb + behind * (1.0 - o.a), 1.0);
    }
    return o;
}

#endif // FORGE_LIT_INCLUDED
