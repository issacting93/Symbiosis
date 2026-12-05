// ForgeLook.hlsl — the Forge creature "look": five materials, procedural patterns (veins mirrored across
// the spine), fresnel rim, emissive, opacity, and the thin-film "iris" used by lines and bare cores.
//
// Ported from packages/render/ecology-render.js (web Forge, WebGL2):
//   FILM / IRIS blocks  -> ForgeFilm / ForgeIris          (exact)
//   LOOK block: lh/ln2/lfbm/ridge/pattern/look()          (exact for plain, skin, glass, ember, shell and
//                                                          all six patterns; golem, energy, overgrowth
//                                                          and the "painted" layer are NOT ported)
//   CORE_FS non-look branch -> ForgeCoreBare               (exact)
//
// Self-contained: no URP include needed, so a Shader Graph Custom Function node can include this file
// on its own (see the *_float entry points at the bottom).
//
// COLOUR SPACE. The web shades in display (sRGB-encoded) values: the look colours are hex values / 255 used
// straight, the result goes into an 8-bit buffer unconverted, and every blend (glass over what is behind it,
// the additive glow) is done on those display values. To keep every constant (0.78, 0.556, the 0.74 + 0.26 cos
// film, etc.) meaning what it meant, all maths here runs in sRGB-encoded space. Two ways out:
//   * the "ForgeDisplay" passes write the display values as they are into ForgeDisplayFeature's 8-bit buffer,
//     blended there exactly as the web blends them; the feature converts to the camera's space once. EXACT.
//   * the forward fallback passes convert per fragment: ForgeToOutput() for opaque colour (exact), and
//     ForgeForwardBlend() for see-through solids (exact for a solid's two layers over black, close otherwise).
//
// AXES. The web tank's up is -z; Unity's is +y. Every "n.z" in the web maths that meant "facing up" is n.y here
// (with the sign flipped accordingly). The light direction is a global (_ForgeLightDir), defaulting in
// CreatureGpuData to the web's fixed key light normalize(-0.3, -0.42, -0.86) re-expressed for a creature that
// heads along world +Z as (0.3, 0.86, -0.42): web (x, y, z) -> Unity (-x, -z, y), see ForgeDeform.hlsl. On the
// web the light is fixed in the TANK, so it swings round a creature as the creature turns; SpecimenView turns
// _ForgeLightDir against the swimmer's heading to keep that.

#ifndef FORGE_LOOK_INCLUDED
#define FORGE_LOOK_INCLUDED

#define FORGE_MAT_PLAIN 0
#define FORGE_MAT_SKIN  1
#define FORGE_MAT_GLASS 2
#define FORGE_MAT_EMBER 3
#define FORGE_MAT_SHELL 4

#define FORGE_PAT_NONE   0
#define FORGE_PAT_SPOTS  1
#define FORGE_PAT_BANDS  2
#define FORGE_PAT_VEINS  3
#define FORGE_PAT_KOI    4
#define FORGE_PAT_SCALES 5

// One entry per species. Must match Forge.Render.ForgeLookGpu (C#), stride 128 bytes.
struct ForgeLookData
{
    float4 colors[5];   // rgb in sRGB-encoded 0..1 (hex / 255), a unused. 0 body, 1 shade, 2 glow, 3 line, 4 accent
    float  vein;        // pattern strength (web uVein, default 0.6)
    float  veinSize;    // pattern scale    (web uVSize, default 1)
    float  veinSeed;    // pattern seed     (web uSeedL; look.veinSeed ?? species index + 1)
    float  fresnel;     // rim strength     (web uFres, default 0.5)
    float  opacity;     // web uOpac, default 1
    float  emissive;    // web uEmis, default 0
    float  pattern;     // FORGE_PAT_*      (web uPat)
    float  tint;        // glass tint       (web uTint, default 0)
    float  lineRaise;   // lines are lifted toward the camera by this (world units at scale 1) so they lie on the core (web uRaise = core.H * 1.05)
    float  iris;        // multiplier on _ForgeIris for this species' lines (web: 0.16 for a species wearing a look, 1 without)
    float  material;    // FORGE_MAT_*, informational for shaders (the core shader uses keywords); Shader Graph path reads it
    float  hasLook;     // 1: shade the core with the look; 0: the bare iris-tinted dark core (web uLook). With 0, colors[1] is the lines' own lo colour (a hue's lo)
};

StructuredBuffer<ForgeLookData> _ForgeLooks;

// Globals, set by CreatureGpuData.BindGlobals().
float  _ForgeTime;        // seconds (web uTimeF / uTimeL)
float  _ForgeIris;        // 0..1 iris film strength (web render.iris, default 0.95)
float  _ForgeIrisMode;    // 0 soft cosine film, 1 four-stop, 2 three-stop (web render.irisMode)
float4 _ForgeLightDir;    // xyz: unit vector TOWARD the key light, world space
float  _ForgeCoreBright;  // web render.cores (0..1, how bright the solids are)
float  _ForgeDisplayActive;   // 1 while ForgeDisplayFeature is drawing this camera: the forward fallback passes draw nothing

// ---------------------------------------------------------------------------------------------------------
// small helpers

float  ForgeMod(float x, float y)  { return x - y * floor(x / y); }   // GLSL mod (HLSL fmod differs for negatives)

float3 ForgeSRGBToLinear(float3 c)
{
    c = max(c, 0.0);
    float3 lo = c / 12.92;
    float3 hi = pow((c + 0.055) / 1.055, 2.4);
    return lerp(hi, lo, step(c, 0.04045));
}

// The web wrote display values straight to the canvas. Convert for a linear-colour-space project.
float3 ForgeToOutput(float3 srgb)
{
#if defined(UNITY_COLORSPACE_GAMMA)
    return srgb;
#else
    return ForgeSRGBToLinear(srgb);
#endif
}

// A forward fallback pass draws nothing while the display feature draws the creature instead: every vertex
// goes to one point outside the clip volume.
float4 ForgeForwardOnly(float4 positionCS)
{
    return _ForgeDisplayActive > 0.5 ? float4(2.0, 2.0, 2.0, 1.0) : positionCS;
}

// The forward fallback for a blended solid. In: the web's display colour and its blend alpha. Out: premultiplied
// colour and alpha for "Blend One OneMinusSrcAlpha" in the project's colour space.
// Gamma projects: the plain premultiplied blend, which IS the web's blend.
// Linear projects: the web's result for one layer over a backdrop D is f(S a + D (1 - a)) (f = sRGB -> linear),
// which no fixed blend gives. A core is a closed solid drawn two-sided without depth, so there are always two
// layers; over black the web's two blends give f(S a (2 - a)). With t = (1 - a)^2.2 as each layer's backdrop
// factor (two layers then dim the backdrop by (1 - a)^4.4 = f((1 - a)^2), also the web's), a layer colour of
// f(S a (2 - a)) / (1 + t) makes the two layers add up to exactly that. An opaque look (a = 1) comes out as f(S).
float4 ForgeForwardBlend(float3 srgb, float a)
{
    srgb = saturate(srgb);
    a = saturate(a);
#if defined(UNITY_COLORSPACE_GAMMA)
    return float4(srgb * a, a);
#else
    float t = pow(max(1.0 - a, 0.0), 2.2);
    return float4(ForgeSRGBToLinear(srgb * (a * (2.0 - a))) / (1.0 + t), 1.0 - t);
#endif
}

ForgeLookData ForgeGetLook(uint species) { return _ForgeLooks[species]; }

// ---------------------------------------------------------------------------------------------------------
// FILM + IRIS (web FILM / IRIS blocks, verbatim maths)

float3 ForgeFilm(float t)
{
    t = frac(t);
    if (_ForgeIrisMode < 0.5)
        return 0.74 + 0.26 * cos(6.2831853 * (t + float3(0.0, 0.33, 0.67)));
    if (_ForgeIrisMode < 1.5)
    {
        float3 a = float3(0.35, 0.9, 1.0), b = float3(0.58, 0.48, 1.0), c = float3(1.0, 0.5, 0.86), d = float3(1.0, 0.66, 0.3);
        float s = t * 4.0;
        return s < 1.0 ? lerp(a, b, s) : (s < 2.0 ? lerp(b, c, s - 1.0) : (s < 3.0 ? lerp(c, d, s - 2.0) : lerp(d, a, s - 3.0)));
    }
    float3 a3 = float3(0.1, 0.95, 0.95), b3 = float3(0.2, 0.35, 1.0), c3 = float3(1.0, 0.15, 0.8);
    return t < 0.333 ? lerp(a3, b3, t * 3.0) : (t < 0.666 ? lerp(b3, c3, (t - 0.333) * 3.0) : lerp(c3, a3, (t - 0.666) * 3.0));
}

float ForgeIrHash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
float ForgeIrNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    float a = ForgeIrHash(i), b = ForgeIrHash(i + float2(1.0, 0.0)), c = ForgeIrHash(i + float2(0.0, 1.0)), d = ForgeIrHash(i + float2(1.0, 1.0));
    float2 u = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}
float ForgeIrFbm(float2 p)
{
    float s = 0.0, a = 0.5;
    [unroll] for (int i = 0; i < 3; i++) { s += a * ForgeIrNoise(p); p = p * 2.1 + float2(1.7, 9.2); a *= 0.5; }
    return s;
}

// c: base colour; ang: the part's flap angle (radians); s: spine parameter 0 head .. 1 tail; seed: 0 on the web;
// amount: web uIris (global iris * species factor)
float3 ForgeIris(float3 c, float ang, float s, float seed, float amount)
{
    float t  = _ForgeTime;
    float sp = frac(t * 0.12 + seed * 0.13) * 1.6 - 0.3;
    float bd = (s - sp) * 6.0;
    float band = exp(-bd * bd);                 // web: exp(-pow((s - sp) * 6.0, 2.0)); squared explicitly (HLSL pow of a negative base is NaN)
    float2 fq = float2(ang * 0.8, s * 3.2) + float2(t * 0.07, -t * 0.05) + seed * 5.0;
    float n = ForgeIrFbm(fq);
    float th = ang * 1.4 + s * 0.9 - t * 0.05 + seed * 0.07 + band * 0.35 + (n - 0.5) * 0.9;
    float3 f = ForgeFilm(th) * (0.75 + 0.6 * band);
    float2 cell = floor(float2(ang * 30.0, s * 60.0) + seed * 17.0);
    float gseed = ForgeIrHash(cell);
    float tw = pow(0.5 + 0.5 * sin(t * (2.0 + gseed * 5.0) + gseed * 60.0), 8.0);
    f += step(0.975, gseed) * tw * 1.6;
    return lerp(c, f * max(max(c.r, c.g), c.b) * 1.25, amount * (0.55 + 0.45 * band));
}

// ---------------------------------------------------------------------------------------------------------
// LOOK noise + patterns (web lh / ln2 / lfbm / ridge / pattern, verbatim; uSeedL passed explicitly)

float ForgeLh(float2 p, float seed) { return frac(sin(dot(p, float2(127.1, 311.7)) + seed * 17.0) * 43758.5453); }
float ForgeLn2(float2 p, float seed)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(ForgeLh(i, seed), ForgeLh(i + float2(1.0, 0.0), seed), f.x),
                lerp(ForgeLh(i + float2(0.0, 1.0), seed), ForgeLh(i + float2(1.0, 1.0), seed), f.x), f.y);
}
float ForgeLfbm(float2 p, float seed) { return ForgeLn2(p, seed) * 0.55 + ForgeLn2(p * 2.1 + 3.7, seed) * 0.3 + ForgeLn2(p * 4.3 + 9.1, seed) * 0.15; }
float ForgeRidge(float2 p, float seed) { return abs(ForgeLfbm(p, seed) * 2.0 - 1.0); }

// q: (across, along) in body lengths. q.x is |across| (mirrored across the spine) for every pattern but koi,
// which gets the signed value — the caller decides (see ForgeLookQ).
float ForgePattern(float2 q, ForgeLookData L)
{
    float pat = L.pattern, seed = L.veinSeed;
    if (pat < 0.5) return 0.0;
    if (pat < 1.5)
    {   // spots: one in about every other cell of a grid, each its own size
        float2 g = q * 20.0, c = floor(g);
        float best = 1.0;
        [unroll] for (int j = -1; j <= 1; j++)
        [unroll] for (int i = -1; i <= 1; i++)
        {
            float2 o = c + float2(i, j), pt = o + float2(ForgeLh(o, seed), ForgeLh(o + 7.3, seed));
            best = min(best, lerp(1.0, length(g - pt) / (0.22 + 0.3 * ForgeLh(o + 1.7, seed)), step(0.5, ForgeLh(o + 3.1, seed))));
        }
        return 1.0 - smoothstep(0.7, 1.0, best);
    }
    if (pat < 2.5)   // bands across the body, wavering
        return smoothstep(0.5, 0.72, 0.5 + 0.5 * sin(q.y * 30.0 + ForgeLfbm(q * float2(7.0, 3.0), seed) * 4.0 + q.x * 5.0));
    if (pat > 3.5)
    {
        float2 v = q / max(0.15, L.veinSize);
        if (pat < 4.5)   // koi: a few large patches, body only (fins and tail plain)
            return smoothstep(0.56, 0.59, ForgeLfbm(v * float2(3.0, 2.2) + seed * 0.37, seed))
                 * (1.0 - smoothstep(0.1, 0.13, abs(q.x))) * (1.0 - smoothstep(0.66, 0.72, q.y));
        // scales: overlapping arcs in offset rows, each open toward the tail
        float2 g = v * float2(24.0, 30.0);
        float row = floor(g.y);
        g.x += ForgeMod(row, 2.0) * 0.5;
        float2 c = frac(g) - float2(0.5, 0.0);
        float d = length(c * float2(1.0, 1.2));
        return smoothstep(0.36, 0.44, d) * (1.0 - smoothstep(0.48, 0.56, d));
    }
    // veins: the creases of a noise
    float2 v = q / max(0.15, L.veinSize);
    return 1.0 - smoothstep(0.0, 0.03 + 0.14 * L.vein, min(ForgeRidge(v * 13.0, seed), ForgeRidge(v * 29.0 + 4.2, seed) * 1.7));
}

// The web's q: (pattern == koi ? signed across : |across|, along). across = rest x in body lengths, along = s.
float2 ForgeLookQ(float acrossBL, float s, ForgeLookData L)
{
    bool koi = L.pattern > 3.5 && L.pattern < 4.5;
    return float2(koi ? acrossBL : abs(acrossBL), s);
}

// ---------------------------------------------------------------------------------------------------------
// the look itself. n: unit normal facing the viewer; V: unit vector to the eye; q: see ForgeLookQ;
// dim: the creature's brightness (web vDim / prm.w). mat: FORGE_MAT_* — pass a literal and the compiler drops
// the other branches. Returns sRGB-encoded rgb and alpha (alpha only matters for glass / opacity < 1).

float4 ForgeLookShade(int mat, ForgeLookData L, float3 n, float3 V, float2 q, float dim)
{
    float3 Ld = normalize(_ForgeLightDir.xyz);
    float3 pal0 = L.colors[0].rgb, pal1 = L.colors[1].rgb, pal2 = L.colors[2].rgb, pal4 = L.colors[4].rgb;
    float pat0 = ForgePattern(q, L) * min(1.0, L.vein * 1.7);

    float d = max(0.0, dot(n, Ld)), ndv = saturate(dot(n, V)), fr = pow(1.0 - ndv, 2.6);   // web max(0, .): saturate keeps pow's base >= 0
    float wrap = d * 0.75 + 0.25 * (0.5 + 0.5 * n.y);          // web: 0.5 - 0.5 * n.z, its up being -z
    float pat = pat0, koi = step(3.5, L.pattern) * step(L.pattern, 4.5);
    float rim = pow(1.0 - ndv, 3.0) * L.fresnel;
    float spec = pow(max(0.0, dot(reflect(-Ld, n), V)), 26.0);
    float a = 1.0;
    float3 body = lerp(pal0, pal4, pat * lerp(mat == FORGE_MAT_SKIN ? 0.55 : 0.8, 0.96, koi));   // koi patches are solid colour
    float3 c;

    if (mat == FORGE_MAT_PLAIN)
    {   // matte, no highlight; a soft sheen of the glow colour toward the edge, like velvet
        float w = dot(n, Ld) * 0.5 + 0.5;
        c = lerp(pal1, body, smoothstep(0.1, 0.95, w)) + pal2 * pow(1.0 - ndv, 1.6) * 0.55;
    }
    else if (mat == FORGE_MAT_SKIN)
    {   // one soft mass: light wraps round it, turns warm toward shade, pores show only in strong light
        float w = dot(n, Ld) * 0.5 + 0.5, lit = smoothstep(0.6, 0.95, w);
        float3 fl = lerp(body, body * 0.78 + pal2 * 0.22, ForgeLfbm(q * 9.0, L.veinSeed));
        c = lerp(pal1, fl, smoothstep(0.15, 1.0, w));
        c += lerp(pal4, float3(0.6, 0.1, 0.06), 0.55) * smoothstep(0.2, 0.46, w) * (1.0 - smoothstep(0.46, 0.8, w)) * 0.4;
        c *= 1.0 - 0.2 * ForgeLn2(q * 240.0, L.veinSeed) * lit;
        c += spec * 0.1 * lit + pal2 * fr * 0.22;
    }
    else if (mat == FORGE_MAT_GLASS)
    {   // clear face-on, bright at the rim; the pattern and a slow noise are where it is denser
        a = saturate((0.08 + 0.5 * pat + 0.22 * ForgeLfbm(q * 5.0, L.veinSeed)) * 0.7 + fr * 0.95);
        c = lerp(body * 0.7, pal2, fr) + spec * 0.7 + pal2 * fr * fr * 0.6;
        if (L.tint > 0.0)
        {   // tinted glass: the body colour shows through it
            a = max(a, L.tint * (0.62 + 0.3 * pat));
            c = lerp(c, body * (1.35 + 0.5 * fr), L.tint * 0.9);
        }
    }
    else if (mat == FORGE_MAT_EMBER)
    {   // dark, lit from inside along the pattern (or veins of its own), a pulse running down the body
        float pulse = 0.5 + 0.5 * sin(q.y * 9.0 - _ForgeTime * 1.6);
        float vein = L.pattern > 0.5 ? pat : 1.0 - smoothstep(0.0, 0.12, ForgeRidge(q * 12.0, L.veinSeed));
        c = lerp(pal1 * 0.5, pal1 * 1.7 + pal0 * 0.14, wrap) + pal2 * vein * (0.5 + 1.0 * pulse * pulse) + pal4 * fr * 0.5;
    }
    else // FORGE_MAT_SHELL
    {   // a beetle's back: dark face-on; the colour turns with the view angle: body, accent, then glow at the edge
        float th = ndv * 1.6 + ForgeLfbm(q * 6.0, L.veinSeed) * 0.5;
        float3 film = lerp(body, pal4, smoothstep(0.25, 0.75, 0.5 + 0.5 * sin(th * 6.2831)));
        film = lerp(film, pal2, pow(1.0 - ndv, 1.5));
        c = lerp(pal1, film, 0.3 + 0.7 * wrap) * (0.55 + 0.75 * fr) + pow(spec, 3.0) * 0.5;
    }

    // Fresnel: the edge turning from the eye takes the glow colour (growth m = 0: not ported)
    c += lerp(pal2, float3(1.0, 1.0, 1.0), 0.25) * rim * 1.5;
    a = min(1.0, a + rim * 0.6);
    // emissive: its own light, the same in shade as in light; opacity last
    c += lerp(body, pal2, 0.55) * L.emissive * 1.3;
    a *= L.opacity;
    return float4(c * (0.55 + 0.45 * dim), a);
}

// The bare core (web CORE_FS with uLook == 0): a lit body in the line colour, dark where it turns from the
// light, the iris colour where the skin turns away, a small highlight. colHi = the species' line colour.
float3 ForgeCoreBare(float3 colHi, float3 n, float3 V, float ang, float s, float irisAmount)
{
    float3 Ld = normalize(_ForgeLightDir.xyz);
    float ndv = dot(n, V), d = max(0.0, dot(n, Ld));
    float wrap = d * 0.75 + 0.25 * (0.5 + 0.5 * n.y);   // web: 0.5 + 0.5 * n.z * -1.0
    float3 c = lerp(colHi * 0.07 + float3(0.012, 0.012, 0.02), colHi * 0.62 + 0.05, wrap * wrap);
    c += ForgeIris(colHi, ang, s, 0.0, irisAmount) * pow(saturate(1.0 - ndv), 2.4) * 0.45;
    c += pow(max(0.0, dot(reflect(-Ld, n), V)), 26.0) * 0.3;
    return c;
}

// The line colour (web LINE_FS, uLineFlat = 0, no pick). g: 0..1 along the part (head end hi, tail end lo);
// face: |dot(frame up, to eye)|; alpha: web uAlpha (0.9 normal pass, 0.22 glow pass).
float3 ForgeLineColor(ForgeLookData L, float g, float ang, float s, float dim, float alert, float face, float alpha)
{
    float3 hi = L.colors[3].rgb;
    float3 lo = L.hasLook > 0.5 ? hi * 0.556 : L.colors[1].rgb;   // web setLook: colLo = colHi * 0.556; with no look, the species' own lo
    float3 c = lerp(hi, lo, smoothstep(0.0, 0.55, g));
    c = ForgeIris(c, ang, s, 0.0, _ForgeIris * L.iris);
    c = lerp(c, float3(0.25, 0.42, 0.75), (1.0 - dim) * 0.7);
    c = lerp(c, float3(1.0, 0.36, 0.3), alert * 0.75);
    return c * alpha * dim * (0.45 + 0.65 * face);
}

// ---------------------------------------------------------------------------------------------------------
// Shader Graph Custom Function entry points (Type: File, this asset). All outputs in the project's colour
// space (already converted with ForgeToOutput) unless the name says Srgb.

// Full look. Material: FORGE_MAT_* as float (dynamic branch), or < 0 to use the species' own look.material.
// AcrossBL: rest position across the body, in body lengths, signed. S: spine parameter (0 head .. 1 tail).
void ForgeLook_float(float3 NormalWS, float3 PositionWS, float AcrossBL, float S, float Species, float Material, float Dim,
                     out float3 Color, out float Alpha)
{
    ForgeLookData L = ForgeGetLook((uint)(Species + 0.5));
    float3 V = normalize(_WorldSpaceCameraPos - PositionWS);
    float3 n = normalize(NormalWS);
    if (dot(n, V) < 0.0) n = -n;
    int mat = (int)((Material < 0.0 ? L.material : Material) + 0.5);
    float4 o = ForgeLookShade(mat, L, n, V, ForgeLookQ(AcrossBL, S, L), Dim);
    Color = ForgeToOutput(saturate(o.rgb * _ForgeCoreBright));
    Alpha = o.a;
}

// The pattern alone (veins / spots / ...), 0..1, mirrored across the spine as the look uses it.
void ForgePattern_float(float AcrossBL, float S, float Species, out float Out)
{
    ForgeLookData L = ForgeGetLook((uint)(Species + 0.5));
    Out = ForgePattern(ForgeLookQ(AcrossBL, S, L), L) * min(1.0, L.vein * 1.7);
}

// The iris film over a colour (sRGB in, sRGB out — the film is defined on display values).
void ForgeIrisSrgb_float(float3 ColorSrgb, float Angle, float S, float Seed, float Amount, out float3 Out)
{
    Out = ForgeIris(ColorSrgb, Angle, S, Seed, Amount);
}

// One of the species' five colours, converted to the project's colour space.
void ForgeLookColor_float(float Species, float Index, out float3 Out)
{
    ForgeLookData L = ForgeGetLook((uint)(Species + 0.5));
    Out = ForgeToOutput(L.colors[clamp((int)(Index + 0.5), 0, 4)].rgb);
}

#endif // FORGE_LOOK_INCLUDED
