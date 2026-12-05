// FloraCommon.hlsl — what the Forge/Flora* shaders share: a standing plant's record, the vertex stage's whole-plant bend, the growing,
// the fog, and the style recipes' shading (the Route looks).
//
// Ported from packages/flora/flora-gpu.js (COMMON, LINE_VS / LINE_FS, TUBE_VS / TUBE_FS, GROUND_FS, SKY_FS) and
// packages/render/style-recipes.js (GLSL: stBand, stLamp, stShade), WebGL2 -> HLSL, with the same constants.
//
// SPACE. All the maths runs in the web's own space, so every constant means what it meant:
//   a plant's point P = (across, back, up) in thousandths of the plant's height
//   the field = the web's tank: x, y in the floor's plane, z DOWN, the floor at z = 0 (the web's uFz), in tank units (a body is 75)
// and one matrix, _FloraToWorld, takes a field point to Unity world space (FloraField builds it: web (x, y, z) -> Unity (-x, -z, y),
// the creature renderer's map, times the units and the view's transform). "W" below is always a field point.
//
// COLOUR. As the creature shaders (Render/README.md): everything is shaded in display (sRGB) values. The "ForgeDisplay" passes
// write them as they are into ForgeDisplayFeature's buffer; the forward passes convert once with ForgeToOutput.
//
// A plant's own push (FloraInstance.D) is the web's CPU path (ecology-flora.js p.bx, p.by, shake), put in the record so a pushed
// plant stays instanced.
// NOT here: the web's uPush (up to four creatures walking through lean every plant near them away) and the page's own view
// offsets uShift / uShiftX.

#ifndef FLORA_COMMON_INCLUDED
#define FLORA_COMMON_INCLUDED

// One standing plant: the web's 11 numbers (FloraGPU.set), padded to 12, and its own push. Must match Forge.Flora.FloraField (64 bytes).
struct FloraInstance
{
    float4 A;   // x, y (the floor, tank units), size (tank units per thousandth of its height), turn
    float4 B;   // sway phase, growth delay (seconds), sway amount, foot height (dz: above (-) or below the flat floor)
    float4 C;   // leaf tint rgb (display values), unused
    float4 D;   // xy: this plant pushed over (field x, y; thousandths of its height at its top), z: a shiver of its upper half (thousandths), w: unused
};
StructuredBuffer<FloraInstance> _FloraInstances;

// per draw (MaterialPropertyBlock)
float  _FloraBase;        // the first record of this draw's run: record = _FloraBase + SV_InstanceID
float4 _FloraMark;        // rgb: tints a plant by the level it was drawn at (web uMark; black: off)

// per field (set on the field's own materials each frame)
float4x4 _FloraToWorld;
float  _FloraTime;        // seconds (web uT)
float  _FloraGrow;        // seconds since growing began (web uGrow; 1e6: grown)
float4 _FloraView;        // xy: toward the camera along the floor (web uView): a plant's far side is drawn dimmer
float4 _FloraFog;         // x, y: where the fade to the sky begins and ends, in view depth, world units (web uFog)
float4 _FloraSky;         // what far things fade into (web uSky)
float4 _FloraWind;        // x: all sway is multiplied by this; y: the gust front's strength (web uGust); zw: its direction (web uGustDir)
float4 _FloraInk;         // the colour of wood lines (web uInk); a leaf line takes its plant's tint
float4 _FloraBark;        // tubes (web uBark)
float4 _FloraGround;      // the floor (web uGround)
float4 _FloraLine;        // x: alpha (web uAlpha), y: tint (web uTint), z: filled (web uFilled), w: lift (web uLift)
float  _FloraWidthPx;     // a line's whole width in pixels of the camera's target

// style recipe (web uSt*). _StKind.y = 1 when a recipe is worn, 0 for the plain look
float4 _StInk, _StFog, _StLine, _StWarm, _StCam, _StUp, _StSun;
float4 _StLights[8];
float4 _StDepth;          // near, far, bands, curve
float4 _StLight;          // roof, steps, light strength, line strength
float4 _StKind;           // kind (0 flat, 1 glow, 2 engraving, 3 relief), styled (0 | 1), hatch, unused
float4 _StSkyTop, _StSkyMid, _StSkyLow;
float  _StHorizon;

FloraInstance FloraGet(uint instanceID) { return _FloraInstances[(uint)(_FloraBase + 0.5) + instanceID]; }

// how far through its growing a plant is (web shown())
float FloraShown(FloraInstance I) { return saturate((_FloraGrow - I.B.y) / 2.6); }

// A point of the plant (across, back, up: thousandths of its height) to the field. The whole plant bends by height squared
// (after Crysis' vegetation: one bend for the whole plant by height). xd: the point turned to the plant's facing, for the shade.
float3 FloraStand(FloraInstance I, float3 P, out float2 xd)
{
    float c = cos(I.A.w), s = sin(I.A.w), yf = P.z / 1000.0, ph = I.B.x, sway = I.B.z * _FloraWind.x;
    float T = _FloraTime;
    float gust = 0.6 + 0.4 * sin(T * 0.23 + I.A.x * 0.004);
    xd = float2(P.x * c - P.y * s, P.x * s + P.y * c);
    float2 bend = float2(sin(T * 0.7 + ph) + 0.45 * sin(T * 1.63 + ph * 2.1), sin(T * 0.53 + ph + 1.7) + 0.4 * sin(T * 1.31 + ph)) * gust * float2(30.0, 24.0) * sway * yf * yf;
    // a slow front of wind crossing the field
    float front = 0.5 + 0.5 * sin(dot(I.A.xy, _FloraWind.zw * 0.0024) - T * 0.55);
    bend += _FloraWind.zw * (front * front * front * front * front) * _FloraWind.y * 120.0 * yf * yf * sway;
    // this plant's own push and shiver (FloraField.SetPush; ecology-flora.js swayOf: bendX = the wind + p.bx, by height squared;
    // shake x top, top = max(0, yf - 0.45) / 0.55). Zeros leave the plant exactly as it was.
    bend += I.D.xy * (yf * yf);
    bend.x += I.D.z * sin(T * 43.0 + ph) * (max(0.0, yf - 0.45) / 0.55);
    return float3(I.A.x + (xd.x + bend.x) * I.A.z, I.A.y + (xd.y + bend.y) * I.A.z, I.B.w - (P.z - 0.0006 * dot(bend, bend) * yf) * I.A.z);
}

float3 FloraWorld(float3 W) { return mul(_FloraToWorld, float4(W, 1.0)).xyz; }

float FloraFogAt(float viewDepth) { return smoothstep(_FloraFog.x, _FloraFog.y, viewDepth); }

float3 FloraMarked(float3 c) { return lerp(c, _FloraMark.rgb, step(0.001, dot(_FloraMark.rgb, float3(1.0, 1.0, 1.0))) * 0.75); }

// ---- the style recipe's shading (packages/render/style-recipes.js GLSL) ----------------------------------------------------

float StBand(float3 w, float fix)
{
    if (fix >= 0.0) return fix;
    float d = saturate((length(w - _StCam.xyz) - _StDepth.x) / max(1.0, _StDepth.y - _StDepth.x));
    return _StDepth.z > 0.5 ? floor(d * _StDepth.z + 0.5) / _StDepth.z : d;
}

float StLamp(float3 w)
{
    float L = 0.0;
    for (int i = 0; i < 8; i++)
    {
        float4 lamp = _StLights[i];
        if (lamp.w > 0.0) L = max(L, 1.0 - distance(w, lamp.xyz) / lamp.w);
    }
    L = saturate(L);
    float steps = _StLight.y;
    return (steps > 0.5 ? saturate(floor(L * steps + 0.35) / steps) : L) * _StLight.z;
}

// w: a field point; n: the surface's normal in field space (never zero here: the web takes one from screen derivatives when it is);
// isLine: 1 for line work; tone: paler (+) or darker (-); fix >= 0 pins a whole layer (the floor) to one band; fragXY: SV_POSITION.xy
float3 StShade(float3 w, float3 n, float isLine, float tone, float fix, float2 fragXY)
{
    float band = StBand(w, fix), L = StLamp(w);
    float3 nn = normalize(n);
    float roof = (fix < 0.0 && abs(dot(nn, _StUp.xyz)) > 0.7) ? _StLight.x : 0.0;   // a pinned layer (floor) stays its one band
    float kind = _StKind.x, lineStr = _StLight.w;
    float3 ink = _StInk.rgb, fog = _StFog.rgb, lineC = _StLine.rgb, warm = _StWarm.rgb;
    float3 col = float3(0.0, 0.0, 0.0);
    if (kind < 0.5)
    {                                                      // flat (Route Zero)
        col = lerp(ink, fog, saturate(pow(max(band, 0.0), _StDepth.w) * 0.95 + tone + roof));
        col = lerp(col, warm * lerp(0.55, 1.0, L), L * 0.62);
        if (isLine > 0.5) col = lerp(col, lerp(lineC, warm, L * 0.5), saturate(lineStr * (0.6 + 0.4 * (1.0 - band))));
    }
    else if (kind < 1.5)
    {                                                      // glow
        col = lerp(ink, fog, band * 0.55 + tone * 0.5) + warm * L * 0.3;
        if (isLine > 0.5) col = lerp(lineC, warm, L * 0.75) * (1.35 - band * 0.8) * lineStr;
    }
    else if (kind < 2.5)
    {                                                      // engraving
        if (isLine > 0.5) col = lerp(fog, ink, saturate(lineStr * 2.0));
        else
        {
            float dark = saturate((1.0 - band) * 0.5 - tone * 0.6 - roof) * (1.0 - L * 0.9);
            if (fix >= 0.0) dark *= 0.45;                  // a pinned layer (floor, ridge) is ground, not subject: keep it light
            float sp = max(2.0, _StKind.z), h1 = frac((fragXY.x + fragXY.y) / sp), h2 = frac((fragXY.x - fragXY.y) / sp);
            float inked = step(h1, dark * 0.3);            // one diagonal, thicker toward the viewer
            if (dark > 0.42) inked = max(inked, step(h2, (dark - 0.42) * 0.5));   // cross-hatch only the nearest, darkest band
            col = lerp(fog, ink, inked);
        }
    }
    else
    {                                                      // relief
        if (dot(nn, _StCam.xyz - w) < 0.0) nn = -nn;
        float sh = 0.12 + 0.88 * max(dot(nn, normalize(_StSun.xyz)), 0.0);
        col = lerp(ink, fog, saturate(sh + tone));
        col = lerp(col, fog, band * 0.3);
        col = lerp(col, warm, L * 0.4);
        if (isLine > 0.5) col *= 1.0 - saturate(lineStr);
    }
    return col;
}

#endif
