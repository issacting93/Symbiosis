// WalkerDeform.hlsl - how a walker's vertices are moved: two bones and a weight, read from the bone buffer.
// Include after Assets/Forge/Render/ShaderLibrary/ForgeDeform.hlsl (it declares _ForgeBones, the StructuredBuffer<float4x4>
// the Forge creature shaders keep for bones; a walker binds its own buffer under that name, per draw).
//
// A walker is not a spine creature: it has no _ForgeSpine and no ForgeCreature record. Its bones are world matrices:
//   _ForgeBones[2 * bone]       M: rest position -> world
//   _ForgeBones[2 * bone + 1]   N: normal -> world (the inverse transpose of M's 3 x 3)
// A body piece's vertices name their piece's bone twice with weight 0. A leg's vertices (SkinLeg) name the bone they ride and,
// within a tenth of the leg of a joint, the bone across it with a weight up to one half: the knee bends through the solid.
//
// The same arithmetic, in C#, is Forge.Walkers.WalkerSkin.EmulateGpu, which is checked against the web's SkinLeg.pose.
#ifndef FORGE_WALKER_DEFORM_INCLUDED
#define FORGE_WALKER_DEFORM_INCLUDED

float4x4 WalkerBoneM(float bone) { return _ForgeBones[(uint)(bone + 0.5) * 2u]; }
float4x4 WalkerBoneN(float bone) { return _ForgeBones[(uint)(bone + 0.5) * 2u + 1u]; }

float3 WalkerSafeNormalize(float3 v, float3 fallback)
{
    float l = length(v);
    return l > 1e-12 ? v / l : fallback;
}

// A point that rides one bone (line art).
float3 WalkerBonePoint(float3 p, float bone)
{
    return mul(WalkerBoneM(bone), float4(p, 1.0)).xyz;
}

struct WalkerSkinned
{
    float3 positionWS;
    float3 normalWS;
};

// p, n: rest position and rest normal. detail: xyz the carved detail's normal in the same rest frame, w how much of it shows
// (0 for a body piece; for a leg: detail amount * (1 - 2 * weight), so it fades out at the joints).
// skin: x bone 0, y bone 1, z the weight of bone 1 (0 .. 0.5), w d(weight) / d(rest x): how fast the weight changes along the leg.
WalkerSkinned WalkerSkin(float3 p, float3 n, float4 detail, float4 skin)
{
    float4x4 M0 = WalkerBoneM(skin.x);
    float4x4 M1 = WalkerBoneM(skin.y);
    float w = skin.z;

    float3 p0 = mul(M0, float4(p, 1.0)).xyz;
    float3 p1 = mul(M1, float4(p, 1.0)).xyz;

    WalkerSkinned o;
    o.positionWS = lerp(p0, p1, w);

    // The normal of the bent surface itself. The surface moves by x' = mix(M0 x, M1 x, w(x)), and w changes only along rest x, so
    // its Jacobian is J = mix(A0, A1, w) + (p1 - p0) (dw/dx, 0, 0); a normal goes by the cofactor of J (signed, so a mirrored
    // walker keeps its normals pointing out).
    float3 c0 = lerp(float3(M0._m00, M0._m10, M0._m20), float3(M1._m00, M1._m10, M1._m20), w) + (p1 - p0) * skin.w;
    float3 c1 = lerp(float3(M0._m01, M0._m11, M0._m21), float3(M1._m01, M1._m11, M1._m21), w);
    float3 c2 = lerp(float3(M0._m02, M0._m12, M0._m22), float3(M1._m02, M1._m12, M1._m22), w);
    float3 k0 = cross(c1, c2);
    float3 k1 = cross(c2, c0);
    float3 k2 = cross(c0, c1);
    float sg = dot(c0, k0) < 0.0 ? -1.0 : 1.0;
    float3 nw = WalkerSafeNormalize((k0 * n.x + k1 * n.y + k2 * n.z) * sg, float3(0.0, 1.0, 0.0));

    // The detail's normal, turned with its bones, blended in where one bone holds the vertex (web: skin-leg.js pose()).
    if (detail.w > 1e-5)
    {
        float3x3 N0 = (float3x3)WalkerBoneN(skin.x);
        float3x3 N1 = (float3x3)WalkerBoneN(skin.y);
        float3 d = WalkerSafeNormalize(mul(N0, detail.xyz) * (1.0 - w) + mul(N1, detail.xyz) * w, nw);
        nw = WalkerSafeNormalize(lerp(nw, d, detail.w), nw);
    }
    o.normalWS = nw;
    return o;
}

#endif // FORGE_WALKER_DEFORM_INCLUDED
