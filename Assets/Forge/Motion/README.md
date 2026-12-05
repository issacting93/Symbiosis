# Forge.Motion

How bodies move, ported from the web's `packages/motion` (and `packages/core/surface.js`). Everything is procedural: there are no clips. A body is a few Verlet chunks steered by a heading and a speed; feet are planted by gait rules (or a gait clock when it runs); legs are solved by IK; and all of it is written into one skeleton that a look reads.

Pure C# (`noEngineReferences`, references `Forge.Core` only). Doubles throughout, as the web's numbers are. Nothing is allocated after a body is built, there is no LINQ, and the state is arrays of structs with flat side arrays, so it can move to jobs later (see "Toward Burst").

| File | Web source | What |
| --- | --- | --- |
| `Skeleton.cs` | `skeleton.js` | The skeleton, format v1, and `Check()` |
| `IK.cs` | `ik.js` | `TwoBone`, `Fabrik` |
| `Gaits.cs` | `gaits.js` | Which feet may lift (`MayStep`), the running gaits and their clock (`Swing`, `Pick`, `Auto`) |
| `Surface.cs` | `core/surface.js` | Ground, towers (solids of revolution), walls: `Sample`, `Project`, `GroundOnly` |
| `CreatureBody.cs` | `creature-body.js` | The physics body: chunks, forces, Verlet, joints, feet that carry it, running, water and flight, slither, climbing |
| `SpeciesRig.cs` | `species-rig.js` | A species sheet stood up as a def (`Def`), the quad mech (`Quad`), the `PLANS` table |
| `WalkerDef.cs` | (the def's shape) | The plain data a body is built from, and a JSON reader for it |
| `V3.cs` | `creature-body.js` V3 | The vector, and the JavaScript `Math` functions the code leans on |

```csharp
var def  = SpeciesRig.Def(SpeciesRig.Plans()["centiwyrm"], rigParts).def;   // or WalkerDefJson.Read(json), or built by hand
var body = new CreatureBody(def, new BodyOptions { H = ground, surface = world, startX = 0, startZ = 0, yaw = 0 });
body.target = new V3(4, 0, 6);          // the AI's only handle: where to go. Speed is S.speed
body.Step(dt);                          // substeps of 1/120 s inside; then read body.skel
body.Poke(1, new V3(3, 2, -1));         // a shove
body.Lift(1.2);                         // pick it up and let it drop
body.SetMode(MoveMode.Swim);            // or Fly, Walk
body.SetRun(Gaits.Cat);                 // feet on a clock above the set's speed
body.steer = new BodySteer { on = true, x = 0.8, z = -0.6 };   // a hand on it
```

## The skeleton contract

`body.skel` is rewritten at the end of every `Step`. Its arrays keep their size and order for the body's life.

| Field | Meaning |
| --- | --- |
| `v` | 1 |
| `t` | Seconds of simulated time |
| `mode` | `Walk`, `Swim` or `Fly` |
| `segs[i]` | One rigid piece of body, in the order of `def.segs` (head first): `o` origin, `x` side axis (toward the creature's left: the side the legs called +1 hang on), `y` up axis, `z` forward axis (toward the head). Unit and square. A point of the piece's drawing goes to `o + x*lx + y*ly + z*lz` |
| `chunks[i]` | The body as a chain of round masses, head first: `p`, `r`. One per piece, or three for a body in one piece |
| `limbs[i]` | `kind` (`Leg`, `Wing`), `seg`, `side` (+1 left, -1 right), `i` (pair index, front first), `src` (which of `def.segs[seg].legs`, or `.arms` for a wing, it came from), `plane` (unit hinge axis), `planted` (the foot is down and holding). Its joints are `joints[jointStart .. jointStart + jointCount - 1]`, hip to foot: bones + 1 points |
| `joints[]` | Every limb's joints in one flat array (the web has one array per limb) |
| `feel` | `pace` 0..1, `grip` 0..1 (share of feet planted), `air` 0..1 (how far off the ground): for secondary motion, never needed to draw |

**Units.** World units, as the web's: a def's lengths (`len`, `h`, `gap`, `stride`) are world units, speeds are units a second, angles in a def are degrees, time is seconds.

**Axes.** The pure code keeps the web's axes unchanged: y up, a heading of yaw `a` faces `(sin a, 0, cos a)`, and a piece's `x` is `y cross z`. The fixtures hold web numbers, and nothing in this assembly converts.

Unity is also +Y up, so the simplest mapping is none: use x, y, z as they are. `Quaternion.LookRotation(z, y)` on a piece's axes gives its rotation (its x column comes out as the skeleton's `x`), and yaw `a` is `Quaternion.Euler(0, a * Mathf.Rad2Deg, 0)`. Because the web is right-handed and Unity left-handed, the result is the web's scene seen in a mirror: a `side = +1` limb, the creature's left on the web, is on its right in Unity. Every walker is built from mirrored pairs, so this shows only in asymmetric art. The kit meshes already come across this way (`MeshDataUnity`, `flipZ` off), so skeleton and meshes agree with no conversion. To have the web's handedness exactly, negate z of every point and axis and flip the meshes with it (`flipZ`); do that in the Unity layer, not here.

## How a renderer reads it

**Body pieces, by frame.** For piece `i`, place its drawing with `segs[i]`. A part `e` of `def.segs[i].parts` drawn at sheet point `(sx, sy)` sits at local `lx = (cx - sx) * k`, `ly = e.y + lift(sx, sy)`, `lz = e.z + (e.cy - sy) * k` (`cx` 0 reads as 200, `k` is `e.k * e.s` with `s` 0 reading as 1). A part with `mirror` is drawn twice, the second with `lx` negated. `lift` is `RigDef.Lift` for a species rig, 0 otherwise. A baked part solid (`Forge.Kit.Bake.PartSolid`) is placed the same way: one transform per piece.

**Leg solids, by limb.** For limb `l` of kind `Leg`, take its def leg `def.segs[limb.seg].legs[limb.src]` and fill the kit's types:

```csharp
var limb = new Forge.Kit.Bake.Limb { joints = /* skel.joints[jointStart .. +jointCount) as V3d */, plane = /* limb.plane */, side = skel.limbs[l].side };
var ld   = new Forge.Kit.Bake.LegDef { len = leg.len, fracs = leg.fracs };
SkinLeg.Frames(bake, limb, ld);              // one frame per bone, for GPU skinning
SkinLeg.Pose(bake, limb, ld, ref pos, ref nrm);   // or the posed vertices on the CPU
```

`bake` is `SkinLeg.Bake` of the leg's drawing, made once. Reuse the `Limb` and its `joints` array each frame (copy the numbers in); `Forge.Motion.V3` and the kit's `V3d` are both three doubles. Wings (`kind = Wing`) are read the same way from `def.segs[seg].arms[src]`.

**Soft bodies and shadows** can use `chunks` alone. `planted` going from false to true is a footfall.

## What a def needs

`WalkerDef` is plain data (`WalkerDef.cs` lists the fields). Three ways to get one:

- `WalkerDefJson.Read(node)`: a def as the web serialises it (`JSON.stringify(def)`); art fields are skipped.
- `SpeciesRig.Def(plan, parts)`: needs kit data. `parts` are the sheet's parts with `polys` exactly as the web's `PartLib.lines(part)` gives them: each SVG path flattened at 8 steps a curve and rounded to 0.1, in sheet units. The joint and tip of each blade (`LimbArt.jointAndTip`) are worked out here. Not produced: a leg's `artObj` (the drawing cut into bones, `LimbArt.sliceSpine` over `medialSpine`). The leg carries what that needs instead: `artPolys`, `artJ`, `artT`.
- `SpeciesRig.Quad(parts)`: the kit quad mech; `parts` is looked up by id.

## Fidelity, and the golden tests

Kept from the web so numbers match: every constant, the order of every sum and product, `divideScalar` as a multiply by the reciprocal, V8's `Math.hypot` (scaled, Kahan-summed), stable sorts, and the web's quirks. Two quirks worth knowing: `Teleport` moves only the head chunk (the web measures each chunk's offset from the head while it is moving the head) and the joints pull the rest after it; and a leg left mid-swing when running is switched off finishes that swing as an ordinary step.

Randomness: none. The web's `creature-body.js`, `ik.js`, `gaits.js`, `skeleton.js`, `surface.js` and `species-rig.js` never call `Math.random`, so `Forge.Core.Rng` is not used here. (`Math.random` does appear in `walker.js`, `walker-brain.js` and `world-brain.js`, none of which is ported.)

`Tests/` holds NUnit EditMode tests against fixtures recorded from the web's own JavaScript in Node (`Tests/Tools~/generate-fixtures.mjs`). Fixtures are found at `Assets/Forge/Motion/Tests/Fixtures` under the working directory (the Unity project root), or at `FORGE_MOTION_FIXTURES` if set.

Six bodies run 600 frames each with a scripted path, changes of speed and gait, a shove and a drop: the quad mech (runs on the gait clock), the centiwyrm (eight legs, seven pieces, swims), the leech (legless: slithers, swims, is carried by a hand), the pincer crawler climbing a tower, a made-up walker with a four-bone leg, and a made-up winged body that flies. Every tenth frame, every number of the body and its skeleton is compared.

| What | Tolerance | Measured (x86, Mono 6.8) |
| --- | --- | --- |
| Body runs, all 600 frames | 1e-9, flags equal | Worst 2.2e-11 (leech); others 4e-16 to 1.2e-11; every flag equal |
| Body runs, first 60 frames | 1e-11, flags equal | Worst 8.9e-14 |
| IK, surface | 1e-12 | Pass |
| Gait clock; `MayStep` | 1e-15; exact | Pass |
| Species rigs (11 plans, quad both ways) | 1e-12 | Pass |

The port is exact wherever it is arithmetic. The differences that remain come from `sin`, `cos`, `atan2`, `acos`, `exp` and `pow`: V8 and Mono's libm disagree in the last bit on roughly 3 to 15 percent of calls, and a body feeds each substep into the next. With every such call deliberately nudged by one unit in the last place, the worst difference over a run was 5.5e-11 with every flag still equal, so 1e-9 leaves room for another machine's libm. Not measured: Apple Silicon itself. If its JIT fused multiply-adds, or a foot's step decision fell within a last bit of its threshold, a long run could differ by more than 1e-9; the first-second tests would still hold and show whether the port or the machine is at fault.

## Not ported

- `walker.js` (the older IK Walker and its `skeleton()`), `creature-walk.js` (the flat sheet walker for 2D pages), `ground-walkers.js`.
- Brains and worlds: `walker-brain.js`, `world-brain.js`, `world-gen.js`.
- Looks and art: `looks.js`, `solid-look.js`, `skin-leg.js` (already in `Forge.Kit.Bake`), `appendage-solid.js`, `creature-sprites.js`, `creature-rig.js`, `shots.js`.
- Built creatures: `creatures/` (chain creatures, the qilins, the beasts). Their defs load through `WalkerDefJson` if exported from the web as JSON.
- The bridge to the Rust engine (`EcoEngine.Body`): the JavaScript path is what was ported; the Rust is the same arithmetic.
- From `gaits.js`, nothing is missing, but a gait's `offset` is one of three shapes with two numbers rather than a closure, which covers the web's six gaits.
- From `species-rig.js`: a leg's `artObj`, and `quad`'s `dome` and `appendages` options (art only).

## Toward Burst

State is already struct arrays (`Chunk[]`, `Leg[]`, `Arm[]`) with flat side arrays. What would have to change: `IHeightField` (an interface call per sample) becomes a sampled grid or a function pointer; `Surface` keeps a small scratch array for blending normals, so one surface cannot be sampled from two threads; `WalkerDef` and `BodySettings` are classes read at build time and each substep. Compile with `FloatMode.Strict` and no fused multiply-add, or the golden tests will no longer hold to 1e-9.
