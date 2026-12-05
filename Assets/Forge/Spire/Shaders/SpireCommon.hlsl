// SpireCommon.hlsl — what the Forge/Spire* shaders share: a tower's place in the world, the turn of a repeated ornament, the two ways
// of shading (a style recipe, or the Dark look), and the windows in a body wall.
//
// SPACE. A tower's meshes are in the tower's own space, in metres: x, y up, z; the axis is x = z = 0, the ground y = 0 (Forge.Spire.Logic
// SpireDef; the web's built.lines / occluder / solid). _SpireToWorld takes that to Unity world space (the view's transform).
// An ornament that repeats round the axis is one mesh drawn many times: instance i is the mesh turned about the axis by the angle in
// _SpireTurns[_SpireBase + i] (its cosine and sine): (x, z) -> (x cos + z sin, -x sin + z cos). Record 0 is "not turned".
//
// COLOUR. As the creature and flora shaders (Render/README.md): everything is shaded in display (sRGB) values. The "ForgeDisplay" passes
// write them as they are into ForgeDisplayFeature's buffer; the forward passes convert once with ForgeToOutput.
//
// SHADING. With a style recipe (_StKind.y = 1) everything goes through StShade (Flora/Shaders/FloraCommon.hlsl: the port of
// packages/render/style-recipes.js): flat bands by distance from the camera, from the recipe's ink (near) to its fog (far), one warm
// lantern. Here the recipe's "field" is Unity world space: _StCam, _StLights and _StDepth are in world units, _StUp is +y.
// Without one (the Dark look) the body is near black, the solids dark stone lit from one side, the lines their own colours: the web's
// tower drawing on its occluder.
//
// Include after Core.hlsl, ForgeLook.hlsl and FloraCommon.hlsl.

#ifndef SPIRE_COMMON_INCLUDED
#define SPIRE_COMMON_INCLUDED

StructuredBuffer<float4> _SpireTurns;   // x cos, y sin of an instance's turn; z a number of its own in 0..1; w unused

// per draw (MaterialPropertyBlock)
float _SpireBase;          // the first record of this draw's run: record = _SpireBase + SV_InstanceID

// per tower (set on the tower's own materials each frame)
float4x4 _SpireToWorld;    // tower space (metres) -> world
float4 _SpireCamTower;     // the camera in tower space
float4 _SpireParams;       // x tone: the body paler (+) or darker (-) than its band; y windows (0 | 1); z seed; w lift: metres a line is brought toward the camera
float4 _SpireDark;         // Dark look: the body
float4 _SpireStone;        // Dark look: the solids
float4 _SpireGroundCol;    // Dark look: the ground
float4 _SpireSky;          // Dark look: what distance fades into
float4 _SpireFog;          // Dark look: x, y where the fade begins and ends (view depth, world units)
float4 _SpireLine;         // x alpha, y width in pixels of the camera's target, z how much of a line's own colour a style recipe keeps, w unused
float4 _SpireWarm;         // Dark look: the lit windows' colour
float  _SpireIsGround;     // the body shader draws the ground with this at 1

float4 SpireTurn(uint instanceID) { return _SpireTurns[(uint)(_SpireBase + 0.5) + instanceID]; }

float3 SpireTurned(float3 p, float4 t) { return float3(p.x * t.x + p.z * t.y, p.y, -p.x * t.y + p.z * t.x); }

float3 SpireWorld(float3 p) { return mul(_SpireToWorld, float4(p, 1.0)).xyz; }
float3 SpireWorldDir(float3 d) { return mul(_SpireToWorld, float4(d, 0.0)).xyz; }

float SpireFogAt(float viewDepth) { return smoothstep(_SpireFog.x, _SpireFog.y, viewDepth); }

float3 SpireWarm() { return _StKind.y > 0.5 ? _StWarm.rgb : _SpireWarm.rgb; }

// solid-look.js h3: a hash of a point, 0..1
float SpireH3(float3 p)
{
    p = frac(p * 0.3183099 + float3(0.71, 0.113, 0.419) + _SpireParams.z * 0.013);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

// spire-look.js sWin: a window, a slot with a round head, 0.64 m wide and 1.47 m tall; negative inside
float SpireWin(float2 p)
{
    return p.y > 0.35 ? length(float2(p.x, p.y - 0.35)) - 0.32 : max(abs(p.x) - 0.32, -(p.y + 0.8));
}

// spire-look.js, "windows in a tall wall of the body": rows up it, a ring of them round it, in any wall over 5 m tall. Behind the opening
// the view ray is carried a wall's thickness in: if it is still inside the opening there, it sees the room (lit, or dark); if not, the
// stone of the jamb (interior mapping, cut down to one plane). Some are blind, some unlit.
//   sp: the fragment in tower space; nUp: |normal.y| in tower space; wall: metres up the wall, the wall's height
//   out: surround 0..1 (the frame round the opening), jamb 0 | 1 (the stone of the reveal), inside 0 | 1 (the room is seen), glow 0..1 (how bright the room is)
void SpireWindows(float3 sp, float nUp, float2 wall, out float surround, out float jamb, out float inside, out float glow)
{
    surround = 0.0; jamb = 0.0; inside = 0.0; glow = 0.0;
    float sR = length(sp.xz), sA = atan2(sp.x, sp.z);
    float isWall = 1.0 - smoothstep(0.45, 0.75, nUp);
    if (_SpireParams.y > 0.5 && wall.y > 5.0 && sR > 1.0 && isWall > 0.5)
    {
        float3 Tw = float3(cos(sA), 0.0, -sin(sA));
        float3 E = normalize(_SpireCamTower.xyz - sp);
        float en = max(dot(E, float3(sin(sA), 0.0, cos(sA))), 0.3);
        float nrow = max(1.0, floor(wall.y / 4.6)), chh = wall.y / nrow, rowI = floor(wall.x / chh), nwin = clamp(floor(6.2831853 * sR / 3.4), 3.0, 14.0);
        float cxn = sA / 6.2831853 * nwin + 0.5 * fmod(rowI, 2.0), colI = floor(cxn + 0.5);
        float2 wp = float2((cxn - colI) * 6.2831853 * sR / nwin, wall.x - (rowI + 0.5) * chh);
        float d = SpireWin(wp), id = SpireH3(float3(colI, rowI, floor(sR * 3.0) + 5.0));
        if (id > 0.22)
        {   // some bays of the wall are left blind
            surround = (1.0 - smoothstep(0.05, 0.11, d)) * step(0.0, d);   // the web: smoothstep(0.11, 0.05, d)
            if (d < 0.0)
            {
                float2 wq = wp - float2(dot(E, Tw), E.y) * (0.34 / en);
                float d2 = SpireWin(wq), isLit = step(0.45, SpireH3(float3(colI, rowI, 9.0)));
                if (d2 < 0.0)
                {
                    float bar = max(1.0 - smoothstep(0.02, 0.035, abs(wq.x)), 1.0 - smoothstep(0.02, 0.035, abs(wq.y - 0.1)));
                    inside = 1.0; glow = lerp(0.06, 0.95, isLit) * (1.0 - 0.8 * bar);
                }
                else { jamb = 1.0; glow = 0.1 * isLit; }
            }
        }
    }
}

#endif
