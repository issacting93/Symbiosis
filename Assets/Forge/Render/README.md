# Forge.Render — creature rendering for Symbiosis

A port of the web Forge creature renderer (`packages/render/ecology-render.js`, WebGL2) to Unity 6.6 / URP 17.6.
This folder has the shaders, the shared HLSL, and three C# pieces. Mesh building is done elsewhere
(`Forge.Specimen.SpeciesMeshBuilder`), and it must produce the vertex layouts below.

```
Render/
  ShaderLibrary/ForgeDeform.hlsl   spine frame, the web's per-vertex fin / wing / whisker rig, bones
  ShaderLibrary/ForgeLook.hlsl     materials, patterns, iris film, colour-space exits, Shader Graph entry points
  Shaders/CreatureCore.shader      Forge/CreatureCore   (solid cores: forward fallback + display pass)
  Shaders/CreatureLines.shader     Forge/CreatureLines  (mitred ribbons: forward fallback + display + hidden + glow passes)
  Shaders/ForgeDisplay.shader      Hidden/Forge/Display   (the display buffer laid over the camera colour)
  Shaders/LinesGlowBlur.shader     Hidden/Forge/LinesGlow (the halo's blur; composites for both features)
  CreatureGpuData.cs               owns the GraphicsBuffers, binds globals, draws runs
  ForgeDisplayFeature.cs           URP renderer feature: the web's display-referred buffer (exact blends, glow)
  LinesGlowFeature.cs              the older glow-only feature (superseded; do not run both)
  Forge.Render.asmdef
```

Web reference stills, how they were taken and what was measured on them: `reference/README.md` (outside
`Assets`, beside the project).

## Coordinates

* **World:** Unity world space, +Y up. Spine points are written in world space.
* **Handedness.** The web tank is right-handed (x, y in the plane, z down); Unity is left-handed. The map that
  does not mirror the picture is **web (x, y, z) -> Unity (-x, -z, y)**. (The first pass used (x, -z, y), which
  drew every creature, and the light on it, as its mirror image. The koi is nearly symmetric, so it hid.)
* **Spine frame at s** (web `frame3`): `T` is the tangent (head to tail, toward increasing s). `L` is
  `cross(T, +Y)` (web `(T.y, -T.x, 0)`): the drawing's +x. `U` is `cross(T, L)` forced upward. `L` and `U` are
  then rolled about `T` by the spine roll.
* **Offsets** are in that frame: **x = across (L), y = along (T), z = up (U)**, in the species' drawing units
  (web `aPos`); `ForgeCreature.scale` (body length / species length, times 1 + 0.45 puff) makes them world units.
* **s** runs from 0 at spine point 0 (the head) to 1 at point 19 (the tail). Values outside 0..1 clamp to the
  end segment, as on the web.
* **Light.** `_ForgeLightDir` points toward the web's fixed key light. The web's light is fixed in the tank,
  so it turns round a creature as the creature turns; `CreatureGpuData.WebLight(heading)` gives it for a
  creature drawn heading +Z.

## Vertex modes (TEXCOORD0.z)

| mode | meaning |
|------|---------|
| -1 | rides the spine only (a body part). POSITION = (x, 0, height); TEXCOORD0.x = the vertex's own s |
| -2 | **the web rig**: a fin, wing or whisker (groups 2 and 4+), moved per vertex exactly as the web's `FISH_VS`: `partAngle()` (beat + keyed pose + fold) with the phase lagging by the vertex's distance from the anchor, up to three parents, then the lift across the hinge with `|dx|`. POSITION = (x - anchorX, y - anchorY, height); TEXCOORD0.x = the part's spineY as s; TEXCOORD0.y = the part's row in `_ForgeParts` |
| >= 0 | a bone: POSITION is first transformed by `_ForgeBones[creature.boneBase + mode]` (a transform in the spine frame at s). For walkers' legs, posed on the CPU. `SpeciesCoreOptions.rigidAsBones` builds fins this way too |

## Vertex layout: `Forge/CreatureCore`

| Attribute | Type   | Meaning |
|-----------|--------|---------|
| POSITION  | float3 | offset, by mode (above) |
| NORMAL    | float3 | normal in the drawing's frame (web `aN`: across, along, up) |
| TEXCOORD0 | float4 | x = **s**, y = **part id**, z = **mode**, w = unused |
| TEXCOORD1 | float4 | xyz = **rest point in body lengths**: (across *signed*, along = the vertex's own `(y - spineY0) / spineLength`, height). The web's `vP3` / `vX` / `vS`: drives the patterns and the iris. w = unused |

The patterns read `q = (|across|, s)`, so veins, spots, bands and scales mirror across the spine. Koi reads the
signed `across`. Triangles, 16- or 32-bit indices, no culling (the fragment shader turns the normal to the eye).

## Vertex layout: `Forge/CreatureLines`

**One mitred ribbon per stroke**, as the web builds them (`ecology-species.js` `SPECIES_LINES build()`): every
stroke point twice, the two pushed apart along the point's mitre; consecutive points share their vertices.

| Attribute | Type   | Meaning |
|-----------|--------|---------|
| POSITION  | float3 | the stroke point's offset, by mode (height 0: `lineRaise` lifts the drawing onto the core) |
| TEXCOORD0 | float4 | x = **s**, y = **part id**, z = **mode**, w = **g**: 0 at the head end of the part, 1 at the tail end (web `vG`, the hi-to-lo colour ramp) |
| TEXCOORD2 | float4 | xy = the **mitre normal** in the drawing's plane (web `aNorm`): the bisector of the directions in and out, scaled by `min(2.5, 1 / max(0.2, cos))`, negated for the second vertex of the pair. zw unused |
| TEXCOORD3 | float4 | x = **rest s**: the point's own place down the body (web `vS`, drives the iris band). yzw unused |

For points i and i+1 of a stroke (vertices 2i, 2i+1, 2i+2, 2i+3): indices `2i, 2i+1, 2i+2,  2i+2, 2i+1, 2i+3`.
A species with no line art gets the rim of its fill as separate quads with the edge's normal (web `buildOutline`).

The vertex shader widens the ribbon **in the drawing's plane, before deforming it** (web
`p = aPos + aNorm * (uLineW / sc)`), so a line lies flat on the creature. `_LineWidthPx` is the whole width in
device pixels, measured at the depth of the creature's middle (the web: one CSS pixel at the depth the camera
looks at). Set it to CSS pixels x the screen's scale: 2 on a Retina display. `SpecimenView` does.

## Buffers (all `StructuredBuffer`, bound globally by `CreatureGpuData.BindGlobals`)

| Global | Element (bytes) | Index | Fields |
|--------|-----------------|-------|--------|
| `_ForgeSpine` | `ForgeSpinePoint` (32) | `creature * 20 + k` | float3 position, float roll, float3 tangent, float pad |
| `_ForgeCreatures` | `ForgeCreature` (64) | creature | float scale, dim, alert, fade; uint species, boneBase; float phase, seed; float tuck, turn, puff, glide; float flap, wings, pad, pad |
| `_ForgeBones` | `float4x4` (64) | `boneBase + bone` | C# `Matrix4x4`. `mul(M, float4(p,1))` equals `M.MultiplyPoint(p)` |
| `_ForgeLooks` | `ForgeLookData` (128) | species | float4 colors[5] (body, shade, glow, line, accent; sRGB values, **not** linearized); vein, veinSize, veinSeed, fresnel; opacity, emissive, pattern, tint; lineRaise, iris, material, hasLook |
| `_ForgeRigs` | `ForgeRig` (48) | species | float4 keyT; float by0, len, wing, keyN; uint partBase, partCount; pad, pad |
| `_ForgeParts` | `ForgePart` (64) | `rig.partBase + part` | float4 A (group, side, anchor x, y); B (grad y0, y1, -, -); R (beat amp, beat phase, parent, spineY); pose[4] |

`ForgeCreatureGpu.flap` and `.wings` are factors: a creature left at 0 has still fins. Start from
`ForgeCreatureGpu.Calm(scale)`. `SetRig(species, rig, parts)` must be called for every species drawn (the lines
read `rig.len` even for a creature with no fins).

Other globals: `_ForgeTime` (seconds), `_ForgeIris` (0.95), `_ForgeIrisMode` (0, 1 or 2), `_ForgeLightDir`,
`_ForgeCoreBright` (web `render.cores`), `_ForgeGlow` (web `render.glow`, 0 = off), `_ForgeDisplayActive` (set by
the display feature while it draws a camera).

**Per draw:** `_ForgeCreatureBase` (a float). The creature for a vertex is `_ForgeCreatureBase + SV_InstanceID`.
Draw one run of same-species creatures per call, which is the web's `uRow0 + gl_InstanceID`:

```csharp
gpu.SetRig(speciesIndex, SpeciesMeshBuilder.Rig(sp, geo), SpeciesMeshBuilder.RigParts(sp));   // once
gpu.BeginFrame();
// ... write spines (SetSpine), creatures (SetCreature, with the mood values), bones (SetBone) if any
gpu.Upload(creatureCount, boneCount);
gpu.BindGlobals(time);
gpu.Draw(coreMesh,  coreMaterial,  runStart, runCount, worldBounds);
gpu.Draw(lineMesh,  lineMaterial,  runStart, runCount, worldBounds);
```

## Colour: two ways to the screen

The web shades in display (sRGB) values, writes them unconverted into an 8-bit buffer cleared to (0,0,0,0), and
does every blend there: glass over what is behind it, the glow added on top. Then that buffer goes to an opaque
black canvas. A linear HDR camera target cannot reproduce those blends per fragment.

1. **`ForgeDisplayFeature` (exact).** Add it to the Universal Renderer Data asset (`Forge/Specimen/Install
   Display Feature`). It draws the shaders' `ForgeDisplay` passes into an `R8G8B8A8_UNorm` buffer with the
   camera's depth, with the web's own blend states, adds the halo there (`_ForgeGlow` > 0), and lays the buffer
   over the camera colour once: `sRGBToLinear(C) + dst * (1 - A)^2.2`. Over a black background that is the web's
   picture. While it runs it sets `_ForgeDisplayActive`, and the forward passes below draw nothing. It stands
   aside when the camera draws straight to the back buffer (keep HDR or post-processing on for an intermediate
   texture) and for preview / reflection cameras.
2. **Forward fallback** (no feature installed). Lines and opaque cores: `sRGBToLinear` of the web's value,
   exact. See-through cores (glass, opacity < 1): premultiplied linear colour chosen so that a solid's two
   layers over black add up to the web's result (`ForgeForwardBlend`); where see-through parts overlap each other
   or a lit scene it is close, not exact. No glow.

Nothing after that may touch the colours: the camera should have post-processing off (no tonemapping, bloom or
grading), no MSAA / FXAA / SMAA / TAA (the web's lines are not anti-aliased) and no dithering.
`SpecimenSceneMenu.SetUpCamera` sets that; the background is black, as the web's canvas is.

## Materials

* One `Forge/CreatureCore` material per look material, not per species: the colours come from the buffer.
  `CreatureGpuData.ConfigureCoreMaterial(mat, ForgeLookMaterial.Glass)`, or `null` for the bare core. Glass, or
  any look with opacity < 1 (`transparent: true`), blends and does not write depth.
* One `Forge/CreatureLines` material for everything: `_LineWidthPx` (device pixels), `_LineWidthWorld` (0; a
  tank sets the width in world units here instead, the web's rule for many creatures: `Forge.Tank.TankView`), `_LineAlpha` (0.9),
  `_HiddenDim` (0 = off), `_GlowWidth` (6), `_GlowAlpha` (0.22).
* **Shader Graph:** a Custom Function node of type File on `ForgeLook.hlsl` (`ForgeLook_float`,
  `ForgePattern_float`, `ForgeIrisSrgb_float`, `ForgeLookColor_float`) or on `ForgeDeform.hlsl`
  (`ForgeDeform_float`: InstanceID, Offset, NormalF, S, Mode, Part — vertex stage).

## What was ported and how faithfully

* **Ported exactly** (same constants, apart from the axis map):
  * the spine frame (`frame3`) and the tangent central difference (`tanAt`, done on the CPU)
  * the fin / wing / whisker rig: `rot`, `rigid`, `keyed`, `partAngle`, the parent chain, the lift and fold
    (`FISH_VS main()`), and the core's own normal and thickness on a lifted wing (`CORE_RIGID`)
  * the mitred line ribbons and their in-plane widening; the lines' raise onto the core; the depth bias
  * the iris film (all three `irisMode`s), the twinkle, and the 16% rule for a species wearing a look
  * `lh`, `ln2`, `lfbm`, `ridge`; all six patterns and the |x| mirroring; the vein seed (species index + 1)
  * the plain, skin, glass (with tint), ember and shell lighting; fresnel rim, emissive, opacity, dim
  * the bare core (`CORE_FS` with `uLook = 0`); the line colour (`LINE_FS`), with a hue's own lo colour
  * with the display feature: the blends, the 8-bit clamp, the halo (x6 lines, MAX, the blur, Reinhard, added
    in display values, quarter-size buffer)
* **Approximated or changed:**
  * **Line width** is one CSS pixel at the depth of each creature's own middle. The web uses the depth the
    camera looks at: the same thing in Specimen, different in a tank of many creatures (there the web's far
    creatures get thinner lines).
  * **Forward fallback** for see-through cores, and the display buffer's mix with a non-black scene (above).
  * **The hidden-line pass** is new (additive, dimmed, forward only). There was no web equivalent.
* **Not ported:**
  * golem and energy materials, golem lumps, overgrowth (moss, frost, rust, fungus) and the painted layer
  * walking legs (`EcologyWalk`)
  * the shimmer points (tiny twinkles along the lines, `render.shimmer = 0.1` on the page), trail and ghost
    passes, the "backing" darkening pass, the fade-in of a newly built core, editor pick and wire, snow, terrain
  * shadows (the cores have no ShadowCaster pass)

## Checked against the web, and not

* **Checked against real web stills** (`reference/`): the framing, the handedness, the body wave, the per-vertex
  fin and wing motion at two phases (koi, manta), the ribbon widening and the line width — by a numpy
  transcription of the Unity code drawn over the stills (`reference/capture/emu.py`): bounding boxes agree to
  1-2 px in 2560 x 1600 and 99.7% of the web koi's line pixels fall inside the emulated ribbons.
* **Not run anywhere** (no Unity here): every shader and `ForgeDisplayFeature`. The C# was type-checked against
  hand-written API stubs only.

## Known risks (couldn't be compiled here)

* **`ForgeDisplayFeature`** uses `AddUnsafePass`, `AllowGlobalStateModification`, `SetRenderAttachmentDepth` and
  `UniversalResourceData.activeDepthTexture` beyond what `LinesGlowFeature` already used. If it does not compile
  or misbehaves, delete `ForgeDisplayFeature.cs` (and remove the feature from the renderer): everything else
  works without it through the forward fallback.
* **Matrix packing.** `float4x4` in a StructuredBuffer is assumed column-major, so it matches `Matrix4x4[]`
  (bone path only).
* **Depth priming.** URP's Depth Priming forces ZTest Equal on opaque forward passes. Both shaders have DepthOnly
  passes so the main passes still draw, but the lines' hidden pass (ZTest Greater) would be overridden.
* **Renderer lists.** Both features pick the creatures up through their own renderer lists (tags `ForgeDisplay`,
  `ForgeLinesGlow`). This assumes `Graphics.RenderMeshPrimitives` draws appear in the camera's culling results
  like any renderer. Check `worldBounds`, or the run is culled from every pass.
* **`_ScreenParams` in the glow pass** is assumed to stay the camera target's size while the quarter-size halo
  buffer is drawn (the halo's width is computed from it). If the halo comes out twice too wide, that is why.
* **MSAA.** The display buffer takes the camera target's sample count so it can share the camera's depth. With
  MSAA on the lines are anti-aliased, which the web's are not.
