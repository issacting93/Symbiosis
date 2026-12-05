// ForgeDeform.hlsl — the ONE deformation include for every Forge creature shader.
//
// Ported from packages/render/ecology-render.js (SP3 block: S4 / tanAt / frame3; FISH_VS: rot, rigid, keyed,
// partAngle and main(); CORE_VS's CORE_BODY / CORE_RIGID insertions).
//
// A creature is a spine of FORGE_SPINE_K (20) points written every frame by the CPU (or later a compute
// pass). A vertex does not have a model-space position; it has:
//   s        its spine parameter, 0 at the head (spine point 0) .. 1 at the tail (point K-1)
//   offset   where it sits in the spine frame at s: x across (the frame's L), y along (the frame's T, toward
//            increasing s), z up (the frame's U, its back). SPECIES DRAWING UNITS (the web's aPos), turned into
//            world units by ForgeCreature.scale.
//   part     the part id (its row in _ForgeParts; also the depth bias between overlapping parts)
//   mode     how the vertex moves:
//              -1  FORGE_MODE_SPINE  rides the spine only (the web's body parts). offset = (x, 0, height),
//                                     s = the vertex's own place down the body.
//              -2  FORGE_MODE_RIG    a fin, wing or whisker, moved PER VERTEX exactly as the web's FISH_VS does:
//                                     turned about its anchor by partAngle() (beat + keyed pose + fold), whose
//                                     phase lags with the vertex's distance from the anchor (a whisker whips, a
//                                     wing ripples), then about up to three parents' anchors, then lifted across
//                                     the hinge by |dx| (both sides of the anchor fold the same way).
//                                     offset = (x - anchorX, y - anchorY, height), s = the part's spineY.
//                                     Needs _ForgeParts / _ForgeRigs and the creature's mood values.
//             >= 0  a bone index     rigid: offset is first transformed by _ForgeBones[creature.boneBase + mode],
//                                     a transform IN THE SPINE FRAME at s. Kept for walkers (legs posed on the CPU).
//
// Spine frame (web frame3):
//   P = lerp of the two spine points around s, T = normalized lerp of their tangents (stored; the web took the
//   central difference on the GPU, CreatureGpuData.ComputeTangents does the same on the CPU), roll likewise.
//   L0 = the horizontal perpendicular of T, U0 = the perpendicular that points up, both rolled about T.
//
// HANDEDNESS. The web tank is right-handed (x, y in the plane, z down); Unity is left-handed with y up. The
// map that does not mirror the picture is web (x, y, z) -> Unity (-x, -z, y). So the web's
// L0 = (T.y, -T.x, 0) is cross(T, +Y) here. (It was cross(+Y, T) in the first pass: that drew every creature,
// and the light on it, as its mirror image.)

#ifndef FORGE_DEFORM_INCLUDED
#define FORGE_DEFORM_INCLUDED

#define FORGE_SPINE_K 20
#define FORGE_MODE_SPINE -1.0
#define FORGE_MODE_RIG   -2.0

// Must match Forge.Render.ForgeSpinePoint (C#), stride 32 bytes. Index: creature * FORGE_SPINE_K + k.
struct ForgeSpinePoint
{
    float3 position;   // world space
    float  roll;       // radians, about the tangent (web croll)
    float3 tangent;    // world space, need not be normalized (head -> tail)
    float  pad;
};

// Must match Forge.Render.ForgeCreatureGpu (C#), stride 64 bytes. One per live creature.
struct ForgeCreature
{
    float scale;      // world units per offset unit (web prm.z: body length / species LEN)
    float dim;        // brightness 0..1 (web prm.w: depth gloom, blink, cloak, fade)
    float alert;      // 0..1 red alert tint (web mood.w)
    float fade;       // 0..1 alpha of the solid (web uFade)
    uint  species;    // index into _ForgeLooks and _ForgeRigs
    uint  boneBase;   // first bone of this creature in _ForgeBones
    float phase;      // swim phase (web prm.x): drives the fins' beat
    float seed;       // per-creature random (web prm.y)
    float tuck;       // web mood.x  (fins folded back: a dash, a jelly's pulse)
    float turn;       // web mood.y  (turnS, -1..1: the inside fins fold into a turn)
    float puff;       // web mood.z  (a puffer swelling: the body grows by 45%, fins spread)
    float glide;      // web mood2.x (wings held out and still)
    float flap;       // web mood2.y (how hard the wings beat; 1 = full)
    float wings;      // web render.wings (1): scales the species' wing lift
    float pad0;
    float pad1;
};

// One row of a species' part table (web uParts, a row of 4 texels). Must match Forge.Render.ForgePartGpu, 64 bytes.
struct ForgePart
{
    float4 A;      // group (0 plate, 1 head, 2 whisker, 3 tail, 4+ fin / wing / leg), side sign (-1, 0, +1), anchor x, anchor y
    float4 B;      // gradient y0, gradient y1, (two floats the web keeps but does not read here)
    float4 R;      // beat amplitude (radians), beat phase, parent part or -1, spineY (where on the spine it rides)
    float4 pose;   // four keyed pose angles (used when the species has key times)
};

// Per species. Must match Forge.Render.ForgeRigGpu, 48 bytes. Index: ForgeCreature.species.
struct ForgeRig
{
    float4 keyT;       // key times 0..1 (web uKeyT)
    float  by0;        // web uBY0: bounds[1]
    float  len;        // web uLEN: bounds[3] - bounds[1]
    float  wing;       // web uWing before render.wings: ES.WING[key] or 0.25
    float  keyN;       // how many key times (web uKeyN, 0..4)
    uint   partBase;   // first part of this species in _ForgeParts
    uint   partCount;
    float  pad0;
    float  pad1;
};

StructuredBuffer<ForgeSpinePoint> _ForgeSpine;
StructuredBuffer<float4x4>        _ForgeBones;      // C# Matrix4x4[]: mul(M, float4(p, 1)) == M.MultiplyPoint(p)
StructuredBuffer<ForgeCreature>   _ForgeCreatures;
StructuredBuffer<ForgePart>       _ForgeParts;
StructuredBuffer<ForgeRig>        _ForgeRigs;

// Per draw (MaterialPropertyBlock / RenderParams.matProps): the creature index of instance 0 of this draw.
// One draw per run of same-species creatures, as the web does (uRow0 + gl_InstanceID). Declared float so
// SetFloat / SetInt / SetInteger all work.
float _ForgeCreatureBase;

uint ForgeCreatureIndex(uint instanceID)
{
    return (uint)(_ForgeCreatureBase + 0.5) + instanceID;
}

ForgeCreature ForgeGetCreature(uint creature) { return _ForgeCreatures[creature]; }
ForgeRig      ForgeGetRig(uint species)       { return _ForgeRigs[species]; }

// web: sc = prm.z * (1.0 + 0.45 * mood.z)
float ForgeCreatureScale(ForgeCreature cr) { return cr.scale * (1.0 + 0.45 * cr.puff); }

// web frame3(s, P, T, L, U)
void ForgeSpineFrame(uint creature, float s, out float3 P, out float3 T, out float3 L, out float3 U)
{
    float f  = s * (float)(FORGE_SPINE_K - 1);
    int   i0 = clamp((int)floor(f), 0, FORGE_SPINE_K - 2);
    float t  = saturate(f - (float)i0);
    uint  base = creature * (uint)FORGE_SPINE_K;
    ForgeSpinePoint a = _ForgeSpine[base + (uint)i0];
    ForgeSpinePoint b = _ForgeSpine[base + (uint)i0 + 1u];

    P = lerp(a.position, b.position, t);
    T = normalize(lerp(normalize(a.tangent + float3(1e-5, 0.0, 0.0)), normalize(b.tangent + float3(1e-5, 0.0, 0.0)), t));
    float roll = lerp(a.roll, b.roll, t);

    float3 L0 = normalize(cross(T, float3(0.0, 1.0, 0.0)) + float3(1e-6, 0.0, 0.0));   // web: (T.y, -T.x, 0)
    float3 U0 = normalize(cross(T, L0));
    if (U0.y < 0.0) U0 = -U0;                       // web: if (U0.z > 0.0) U0 = -U0 (its up is -z)
    float c = cos(roll), sn = sin(roll);
    L =  L0 * c + U0 * sn;
    U = -L0 * sn + U0 * c;
}

// The middle of the creature (head and tail averaged): where the web's Specimen camera looks.
float3 ForgeCreatureCentre(uint creature)
{
    uint base = creature * (uint)FORGE_SPINE_K;
    return 0.5 * (_ForgeSpine[base].position + _ForgeSpine[base + (uint)(FORGE_SPINE_K - 1)].position);
}

// ---------------------------------------------------------------------------------------------------------
// the web rig: rot / keyed / partAngle

// web rot(p, c, a)
float2 ForgeRot(float2 p, float2 c, float a)
{
    float2 d = p - c;
    float cs = cos(a), sn = sin(a);
    return c + float2(d.x * cs - d.y * sn, d.x * sn + d.y * cs);
}

float ForgePick4(float4 v, int i) { return i <= 0 ? v.x : (i == 1 ? v.y : (i == 2 ? v.z : v.w)); }

// web keyed(k, u): the part's pose angles, eased between the species' key times
float ForgeKeyed(float4 k, ForgeRig rig, float u)
{
    int n = (int)(rig.keyN + 0.5);
    if (n <= 0) return 0.0;
    if (n == 1) return k.x;
    n = min(n, 4);
    int i1 = 0;
    if (0 < n && rig.keyT.x <= u) i1 = 1;
    if (1 < n && rig.keyT.y <= u) i1 = 2;
    if (2 < n && rig.keyT.z <= u) i1 = 3;
    if (3 < n && rig.keyT.w <= u) i1 = 4;
    int i0 = (i1 + n - 1) % n;
    i1 = i1 % n;
    float t0 = ForgePick4(rig.keyT, i0), t1 = ForgePick4(rig.keyT, i1);
    float span = t1 - t0;
    if (span <= 0.0) span += 1.0;
    float f = u - t0;
    if (f < 0.0) f += 1.0;
    float e = 0.5 - 0.5 * cos(3.14159265 * saturate(f / span));
    return lerp(ForgePick4(k, i0), ForgePick4(k, i1), e);
}

// web partAngle(i, ph, d, mood, mood2). d: the vertex's distance from the part's anchor, species units.
float ForgePartAngle(ForgePart pt, ForgeRig rig, ForgeCreature cr, float d)
{
    float side = pt.A.y == 0.0 ? 1.0 : pt.A.y, g = pt.A.x, ph = cr.phase;
    float beat;
    if (g < 2.5) beat = pt.R.x * sin(ph * 0.7 - pt.R.y - d * 0.004) * smoothstep(0.0, 300.0, d);   // a whisker: still at its root, whipping toward its tip
    else         beat = pt.R.x * cr.flap * sin(ph * 0.5 - pt.R.y - d * 0.0009);                    // a fin or wing: the beat runs out along it
    float fold = abs(pt.A.y) * side * (0.65 * cr.tuck + 0.45 * max(0.0, cr.turn * side) - 0.3 * cr.glide - 0.55 * cr.puff);
    float u = frac(ph * 0.5 / 6.2831853);
    return beat + ForgeKeyed(pt.pose, rig, u) + (g < 2.5 ? fold * 0.4 : fold);
}

// ---------------------------------------------------------------------------------------------------------

struct ForgeDeformed
{
    float3 positionWS;
    float3 normalWS;    // the vertex normal carried through the frame (and the rig / bone)
    float3 upWS;        // the part's own "up" (web Uf): the frame's U, tilted by the lift for a rig part
    float  angle;       // the part's in-plane angle (web vAng), feeds the iris. 0 for spine-only parts
};

// creature: ForgeCreatureIndex(instanceID). offset / normalF: in the frame at s (x across, y along, z up).
ForgeDeformed ForgeDeformPart(uint creature, float3 offset, float3 normalF, float s, float mode, float part)
{
    ForgeCreature cr = _ForgeCreatures[creature];
    float sc = ForgeCreatureScale(cr);
    float3 P, T, L, U;
    ForgeSpineFrame(creature, s, P, T, L, U);

    ForgeDeformed d;
    d.positionWS = P;
    d.normalWS   = U;
    d.upWS       = U;
    d.angle      = 0.0;

    if (mode < -1.5)
    {
        // ---- the web's rigid() branch, per vertex -------------------------------------------------------
        ForgeRig  rig = _ForgeRigs[cr.species];
        ForgePart pt  = _ForgeParts[rig.partBase + (uint)(part + 0.5)];
        float2 anc = pt.A.zw;
        float2 p   = offset.xy + anc;
        float grp  = pt.A.x, ph = cr.phase;
        float uWing = rig.wing * cr.wings;
        float dist = distance(p, anc);
        float ang  = ForgePartAngle(pt, rig, cr, dist);
        float lift = clamp((grp < 2.5 ? 0.5 : 2.2) * abs(pt.R.x) * cr.flap * sin(ph * 0.5 - pt.R.y - dist * 0.0009) * (0.25 + 1.2 * uWing)
                           + uWing * (0.25 * cr.glide - 0.45 * cr.tuck), -1.1, 1.1);
        p = ForgeRot(p, anc, ang * (1.0 - 0.55 * uWing));
        int j = pt.R.z < -0.5 ? -1 : (int)(pt.R.z + 0.5);
        [unroll] for (int n = 0; n < 3; n++)
        {
            if (j >= 0)
            {
                ForgePart pj = _ForgeParts[rig.partBase + (uint)j];
                float aj = ForgePartAngle(pj, rig, cr, distance(p, pj.A.zw));
                p = ForgeRot(p, pj.A.zw, aj);
                ang += aj;
                j = pj.R.z < -0.5 ? -1 : (int)(pj.R.z + 0.5);
            }
        }
        float dx = (p.x - anc.x) * sc;
        float lim = max(rig.len, 1e-6) * sc * 0.6;
        float liftDisp = clamp(abs(dx) * sin(lift), -lim, lim);
        float sg = sign(dx), cl = cos(lift), sl = sin(lift);
        float3 Uf = normalize(U * cl - L * (sg * sl));
        float3 Lr = normalize(L * cl + U * (sg * sl));
        // web: w = P + L * (anc.x * sc + dx * cos(lift)) + U * liftDisp + T * (p.y - R.w) * sc;  core: w += Uf * aH * sc
        d.positionWS = P + L * (anc.x * sc + dx * cl) + U * liftDisp + T * ((p.y - pt.R.w) * sc) + Uf * (offset.z * sc);
        float2 nr = ForgeRot(normalF.xy, float2(0.0, 0.0), ang * (1.0 - 0.55 * uWing));
        d.normalWS = normalize(Lr * nr.x + T * nr.y + Uf * normalF.z + float3(0.0, 1e-7, 0.0));
        d.upWS     = Uf;
        d.angle    = ang;
    }
    else
    {
        float3 o = offset, nrm = normalF, upF = float3(0.0, 0.0, 1.0);
        if (mode > -0.5)
        {
            // ---- a CPU-posed bone (walkers) --------------------------------------------------------------
            float4x4 Bm = _ForgeBones[cr.boneBase + (uint)(mode + 0.5)];
            o   = mul(Bm, float4(o, 1.0)).xyz;
            nrm = mul((float3x3)Bm, nrm);        // assumes rigid bones (no non-uniform scale)
            upF = mul((float3x3)Bm, upF);
            d.angle = atan2(Bm._m10, Bm._m00);   // the bone's turn within the frame's (across, along) plane
        }
        d.positionWS = P + (L * o.x + T * o.y + U * o.z) * sc;
        d.normalWS   = normalize(L * nrm.x + T * nrm.y + U * nrm.z + float3(0.0, 1e-7, 0.0));
        d.upWS       = normalize(L * upF.x + T * upF.y + U * upF.z + float3(0.0, 1e-7, 0.0));
    }
    return d;
}

// The older entry point (no part id): spine-only and bone vertices. A rig vertex needs ForgeDeformPart.
ForgeDeformed ForgeDeform(uint creature, float3 offset, float3 normalF, float s, float bone)
{
    return ForgeDeformPart(creature, offset, normalF, s, max(bone, -1.0), 0.0);
}

// A line's ribbon is widened in the DRAWING's plane before it is deformed, as on the web
// (p = aPos + aNorm * (uLineW / sc)). n: the vertex's mitre normal (web aNorm), w: half the width in species
// units. A spine vertex's along-coordinate is its s, so that moves instead of offset.y.
void ForgeWidenLine(inout float3 offset, inout float s, float2 n, float w, float mode, uint species)
{
    if (mode < -1.5 || mode > -0.5)
    {
        offset.xy += n * w;
    }
    else
    {
        offset.x += n.x * w;
        s += n.y * w / max(_ForgeRigs[species].len, 1e-6);
    }
}

// The web's depth bias: each part a hair nearer than the one before so coplanar parts do not z-fight
// (gl_Position.z -= (aPart * 2.0 + uLayer) * 1.5e-6 * gl_Position.w). Handles reversed Z.
float4 ForgeDepthBias(float4 positionCS, float part, float layer)
{
    float b = (part * 2.0 + layer) * 1.5e-6 * positionCS.w;
#if UNITY_REVERSED_Z
    positionCS.z += b;
#else
    positionCS.z -= b;
#endif
    return positionCS;
}

// Shader Graph Custom Function entry point (vertex stage). InstanceID from the Instance ID node.
// Mode: -1 spine, -2 web rig, >= 0 bone (TEXCOORD0.z of the Forge meshes); Part: TEXCOORD0.y.
// Outputs world-space position and normal; feed them through a Transform node (World -> Object) if the graph
// expects object space, and set the renderer's matrix to identity (RenderMeshPrimitives does so).
void ForgeDeform_float(float InstanceID, float3 Offset, float3 NormalF, float S, float Mode, float Part,
                       out float3 PositionWS, out float3 NormalWS, out float Angle, out float Species, out float Dim)
{
    uint creature = ForgeCreatureIndex((uint)(InstanceID + 0.5));
    ForgeDeformed d = ForgeDeformPart(creature, Offset, NormalF, S, Mode, Part);
    ForgeCreature cr = _ForgeCreatures[creature];
    PositionWS = d.positionWS;
    NormalWS   = d.normalWS;
    Angle      = d.angle;
    Species    = (float)cr.species;
    Dim        = cr.dim;
}

#endif // FORGE_DEFORM_INCLUDED
