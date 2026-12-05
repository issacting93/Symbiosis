// Forge.Specimen: one swimmer, enough of the web's tank to move a spine as it does there.
//
// Ported from packages/ecology/ecology-sim.js (followChain, trail3D's roll, the phase advance in the move phase) and
// packages/render/ecology-render.js writeSpines (the body wave laid across the chain) and FISH_VS (partAngle, keyed, the wing lift).
// The maths runs in the web's own units (a tank where cfg.size = 75, so a body is 75 * swim.len long) and is scaled to the body length
// asked for when the spine is written out.
//
// What is NOT the sim: there are no boids, prey, depth or dashes. The head is driven along a gently wandering heading at a set share
// of the species' cruise speed, which is all the Specimen page shows of a creature swimming alone.
using System;
using Forge.Kit;
using UnityEngine;

namespace Forge.Specimen
{
    public sealed class SpecimenSwimmer
    {
        public const int K = 20;                       // spine points, pinned (ecology-sim.js K, ecology-render.js K)

        // Specimen.html's sim settings: S = { size: 75, speed: 1, wiggle: 0.03, flex: 18, bank: 0.6, ... }
        const double Size = 75, CfgSpeed = 1, Wiggle = 0.03, Flex = 18, Bank = 0.6, Deg = Math.PI / 180;

        public readonly double[] chain = new double[K * 2];   // the web's f.chain: x, y per point, in the tank's plane
        public readonly double[] croll = new double[K];       // f.croll
        public double x, y, ang = Math.PI / 2, phase, turnS, simT, seed = 1.7;
        public double speed, maxSpeed;                        // this step's speed and the tank's maxSp
        public float flap = 1f, tuck, glide, puff;            // the web's mood values (nothing chases it here: only a pulsing species tucks)
        public double pulseT;                                 // f.pulseT: a pulsing species' clock
        public float tuckGoal;                                // f.tuckGoal: the pulse's stroke, 0..1

        /// <summary>The web's heading of the creature in its tank (whereIs().ang): atan2 of the nose from the body's middle.</summary>
        public double HeadingAngle
        {
            get { return Math.Atan2(chain[1] - chain[(K >> 1) * 2 + 1], chain[0] - chain[(K >> 1) * 2]); }
        }

        public double BodyLen(SpeciesData sp) { return Size * Math.Max(0.05, sp.swim != null && sp.swim.len > 0 ? sp.swim.len : 1); }   // bodyLen(): cfg.size * f.scale * f.depth * swim.len, scale = depth = 1

        public void Reset(SpeciesData sp)
        {
            x = 0; y = 0; ang = Math.PI / 2; phase = 0; turnS = 0; simT = 0;
            pulseT = 0; tuckGoal = 0; tuck = 0; puff = 0;
            glide = sp.beh != null ? Mathf.Clamp01(sp.beh.glide) : 0f;
            flap = 1f - 0.6f * glide;
            // resetChain(): a straight body behind the head
            double L = BodyLen(sp) / (K - 1), dx = -Math.Cos(ang), dy = -Math.Sin(ang);
            for (int i = 0; i < K; i++) { chain[i * 2] = x + dx * L * i; chain[i * 2 + 1] = y + dy * L * i; croll[i] = 0; }
        }

        /// <summary>
        /// The Compare pose: a straight body heading the tank's +y (PI / 2), nothing tucked, turned or rolled, the glide and flap of a
        /// creature at rest, and the swim phase given. The web reference stills (reference/README.md) are taken in the same pose.
        /// </summary>
        public void SetComparePose(SpeciesData sp, double comparePhase)
        {
            Reset(sp);
            phase = comparePhase;
        }

        /// <summary>cruise: the share of the species' top cruise speed (the sim's sc.cruise, there set by the boids). wander: 0 swims dead straight.</summary>
        public void Step(SpeciesData sp, double dt, double cruise, double wander)
        {
            if (dt <= 0) return;
            var sw = sp.swim ?? new SwimData { len = 1, waves = 1, amp = 1, ampPow = 1.5f, bend = 1, speed = 1 };
            var b = sp.beh;
            simT += dt;
            double bl = BodyLen(sp), L = bl / (K - 1);
            double maxSp = Size * 1.6 * CfgSpeed;
            double speedMul = b != null && b.speedMul > 0 ? b.speedMul : 1, swSpeed = sw.speed > 0 ? sw.speed : 1;
            double turn = b != null && b.turn > 0 ? b.turn : 120;        // degrees a second
            double minSp = maxSp * (b != null && SpeciesDef.Has(b.present, "minSp") ? b.minSp : 0.35);
            // cap = maxSp * (0.85 + 0.3 * f.scale) * sw.speed * speedMul * cruise (no dash, no threat), and never under minSp
            double sp1 = Math.Max(minSp, maxSp * 1.15 * swSpeed * speedMul * Math.Max(0, cruise));
            speed = sp1; maxSpeed = maxSp;

            // APPROXIMATION: the heading wanders on two slow sines instead of the sim's steering forces; the turn cap is the sim's.
            double omega = wander * Math.Min(turn, 300) * Deg * 0.3 * (Math.Sin(simT * 0.43 + seed) + 0.5 * Math.Sin(simT * 1.07 + seed * 2.3));
            double maxTurn = turn * Deg * dt, dA = Math.Max(-maxTurn, Math.Min(maxTurn, omega * dt));
            ang += dA;
            x += Math.Cos(ang) * sp1 * dt; y += Math.Sin(ang) * sp1 * dt;

            // followChain(): each point trails the one before at a segment's length, the bend between segments capped
            {
                double maxBend = Flex * Deg * (sw.bend > 0 ? sw.bend : 1) * 11.0 / (K - 1);
                chain[0] = x; chain[1] = y;
                double prevAng = Math.Atan2(-Math.Sin(ang), -Math.Cos(ang));   // atan2(-vy, -vx)
                for (int i = 1; i < K; i++)
                {
                    double px = chain[(i - 1) * 2], py = chain[(i - 1) * 2 + 1];
                    double a = Math.Atan2(chain[i * 2 + 1] - py, chain[i * 2] - px);
                    double d = Math.Atan2(Math.Sin(a - prevAng), Math.Cos(a - prevAng));
                    if (d > maxBend) a = prevAng + maxBend; else if (d < -maxBend) a = prevAng - maxBend;
                    chain[i * 2] = px + Math.Cos(a) * L; chain[i * 2 + 1] = py + Math.Sin(a) * L;
                    prevAng = a;
                }
            }

            // turnS, then trail3D()'s roll: banking into a turn, the roll running down the body
            double turnRate = dA / dt / (Math.Min(turn, 300) * Deg);
            turnS = Smooth(turnS, Math.Max(-1, Math.Min(1, turnRate)), 6, dt);
            {
                double k = Math.Max(0, Math.Min(1, sp1 * dt / Math.Max(1, L) * 1.2));
                double rollGoal = Math.Max(-1.1, Math.Min(1.1, -turnS * Bank * (1 + 0.6 * sp.wing) * 1.3));
                croll[0] += (rollGoal - croll[0]) * Math.Min(1, dt * 5);
                for (int i = 1; i < K; i++) croll[i] += (croll[i - 1] - croll[i]) * k;
            }

            // a pulsing species (a jelly): ecology-sim.js steer — f.pulseT += dt; pz = max(0, sin(pulseT * 2 PI / period))^4; f.tuckGoal = pz.
            // (The pulse's push on the body, maxF * gain * pz, is not applied: the swimmer holds its cruise speed.)
            bool pulse = b != null && b.pulse != null && b.pulse.period > 0f;
            if (pulse)
            {
                pulseT += dt;
                tuckGoal = (float)Math.Pow(Math.Max(0, Math.Sin(pulseT * 2 * Math.PI / b.pulse.period)), 4);
            }
            else tuckGoal = 0f;
            // f.tuck = smooth(f.tuck, dashing ? 1 : (f.tuckGoal || 0), dashing ? 10 : 4, dt)   (no dashes here)
            tuck = (float)Smooth(tuck, tuckGoal, 4, dt);
            // glide: the sim's own goal for a creature with no glide of its own is max(0, 0.6 - sp / cap) * 0.5 = 0 at its cap; a glider keeps b.glide.
            // f.glide = smooth(f.glide, glideGoal, 2, dt)
            glide = (float)Smooth(glide, b != null ? Mathf.Clamp01(b.glide) : 0f, 2, dt);
            flap = (1f - 0.6f * glide) * (1f - 0.4f * tuck) * (1f + 0.6f * puff);
            // beat = b.pulse ? 2 + 10 * (f.tuckGoal || 0) : 3 + 9 * sp / maxSp;
            // f.phase += dt * beat * sqrt(cfg.speed) / sqrt(f.scale * max(0.6, sw.len / sw.waves))
            double beat = pulse ? 2 + 10 * tuckGoal : 3 + 9 * sp1 / maxSp;
            double waves = sw.waves > 0 ? sw.waves : 1, len = sw.len > 0 ? sw.len : 1;
            phase += dt * beat * Math.Sqrt(CfgSpeed) / Math.Sqrt(Math.Max(0.6, len / waves));

            // keep the numbers small: the creature is drawn about its own middle, so where it is in the tank does not matter
            if (Math.Abs(x) > 4096 || Math.Abs(y) > 4096)
            {
                double ox = x, oy = y; x = 0; y = 0;
                for (int i = 0; i < K; i++) { chain[i * 2] -= ox; chain[i * 2 + 1] -= oy; }
            }
        }

        static double Smooth(double v, double target, double rate, double dt) { return v + (target - v) * Math.Min(1, dt * rate); }

        /// <summary>
        /// The spine as writeSpines() writes it (the chain with the body wave laid across it), about the creature's own middle and turned
        /// so it heads along local +Z: x across, y up (0), z forward. One body is bodyLength long. Rolls as the web's croll.
        /// The web tank is right-handed (x, y, z down) and Unity left-handed, so the map that keeps the creature's left on its left
        /// is web (x, y, z) -> Unity (-x, -z, y) once the heading is turned to +Z (the first pass used (x, -z, y): a mirror image).
        /// </summary>
        public void WriteLocal(SpeciesData sp, float bodyLength, Vector3[] points, float[] rolls)
        {
            var sw = sp.swim ?? new SwimData { len = 1, waves = 1, amp = 1, ampPow = 1.5f };
            double bl = BodyLen(sp), A = Wiggle * bl * sw.amp, scale = bodyLength / bl;
            // Specimen whereIs(): the middle of head and tail, and the heading from the body's middle to its head
            double mx = (chain[0] + chain[(K - 1) * 2]) / 2, my = (chain[1] + chain[(K - 1) * 2 + 1]) / 2;
            double ha = Math.Atan2(chain[1] - chain[(K >> 1) * 2 + 1], chain[0] - chain[(K >> 1) * 2]);
            double ch = Math.Cos(ha), sh = Math.Sin(ha);
            for (int k = 0; k < K; k++)
            {
                double s = (double)k / (K - 1);
                int k0 = Math.Max(0, k - 1), k1 = Math.Min(K - 1, k + 1);
                double tx = chain[k1 * 2] - chain[k0 * 2], ty = chain[k1 * 2 + 1] - chain[k0 * 2 + 1];
                double tl = Math.Sqrt(tx * tx + ty * ty); if (tl == 0) tl = 1;
                tx /= tl; ty /= tl;
                double off = A * (0.12 + 0.88 * Math.Pow(s, sw.ampPow)) * Math.Sin(phase - s * Math.PI * 2 * sw.waves);
                double px = chain[k * 2] + ty * off - mx, py = chain[k * 2 + 1] - tx * off - my;
                // heading to +Z without mirroring: X = -d . (sin, -cos), Z = d . (cos, sin)
                points[k] = new Vector3((float)(-(px * sh - py * ch) * scale), 0f, (float)((px * ch + py * sh) * scale));
                rolls[k] = (float)croll[k];
            }
        }

        // ---- rigid parts (FISH_VS partAngle / keyed / lift), one matrix per bone ---------------------------------------------

        static float SmoothStep(float a, float b, float v) { float t = Mathf.Clamp01((v - a) / (b - a)); return t * t * (3f - 2f * t); }

        // web keyed(k, u): the part's four pose angles, eased between the species' key times
        static float Keyed(float[] pose, float[] keyT, float u)
        {
            int n = keyT != null ? Mathf.Min(4, keyT.Length) : 0;
            if (n == 0 || pose == null || pose.Length < 4) return 0f;
            if (n == 1) return pose[0];
            int i1 = 0;
            for (int i = 0; i < 4; i++) if (i < n && keyT[i] <= u) i1 = i + 1;
            int i0 = (i1 + n - 1) % n; i1 = i1 % n;
            float t0 = keyT[i0], t1 = keyT[i1];
            float span = t1 - t0; if (span <= 0f) span += 1f;
            float f = u - t0; if (f < 0f) f += 1f;
            float e = 0.5f - 0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(f / span));
            return Mathf.Lerp(pose[i0], pose[i1], e);
        }

        // web partAngle(i, ph, d, mood, mood2)
        float PartAngle(SpeciesData sp, RigPart p, float d)
        {
            float side = p.sideSign == 0f ? 1f : p.sideSign, g = p.group, ph = (float)phase;
            float beat = g < 2.5f
                ? p.beatAmp * Mathf.Sin(ph * 0.7f - p.phase - d * 0.004f) * SmoothStep(0f, 300f, d)
                : p.beatAmp * flap * Mathf.Sin(ph * 0.5f - p.phase - d * 0.0009f);
            float fold = Mathf.Abs(p.sideSign) * side * (0.65f * tuck + 0.45f * Mathf.Max(0f, (float)turnS * side) - 0.3f * glide - 0.55f * puff);
            float u = ph * 0.5f / 6.2831853f; u -= Mathf.Floor(u);
            return beat + Keyed(p.pose, sp.keyT, u) + (g < 2.5f ? fold * 0.4f : fold);
        }

        static float A0(float[] a, int i) { return a != null && i < a.Length ? a[i] : 0f; }

        /// <summary>
        /// The bone of one rigid part, in the spine frame at the part's spineY (x across, y along, z up), for vertices given relative to the
        /// part's anchor. animate false: the rest pose (a plain translation to the anchor).
        ///
        /// Only for meshes built with SpeciesCoreOptions.rigidAsBones (mode = bone index). The default meshes (mode -2) are moved per
        /// vertex in ForgeDeform.hlsl from the same numbers, exactly as on the web, and need no bone.
        ///
        /// APPROXIMATION of FISH_VS: the web bends a part per vertex (its angle and lift depend on each vertex's distance d from the anchor,
        /// which is what makes a whisker whip and a wing ripple); a bone is rigid, so d is the part's mean distance (RigidBone.reach). The
        /// lift also folds both sides of the anchor upward on the web (|dx|); here the whole part tilts the way its middle lies.
        /// </summary>
        public Matrix4x4 BoneMatrix(SpeciesData sp, RigidBone bone, bool animate)
        {
            var p = sp.parts[bone.part];
            float ax = A0(p.anchor, 0), ay = A0(p.anchor, 1);
            if (!animate) return Matrix4x4.Translate(new Vector3(ax, ay - p.spineY, 0f));

            float uWing = sp.wing > 0f ? sp.wing : 0.25f;   // ecology-render.js buildSpeciesEntry: (ES.WING[key]) || 0.25, times render.wings = 1
            float d = bone.reach;
            float ang = PartAngle(sp, p, d);
            float lift = Mathf.Clamp((p.group < 2.5f ? 0.5f : 2.2f) * Mathf.Abs(p.beatAmp) * flap * Mathf.Sin((float)phase * 0.5f - p.phase - d * 0.0009f) * (0.25f + 1.2f * uWing)
                                     + uWing * (0.25f * glide - 0.45f * tuck), -1.1f, 1.1f);

            // p = rot(p, anc, ang * (1 - 0.55 * uWing)), then about each parent's anchor in turn (up to three), in the drawing's plane
            Matrix4x4 M = RotAbout(ax, ay, ang * (1f - 0.55f * uWing));
            Vector3 c = M.MultiplyPoint3x4(new Vector3(bone.centreX, bone.centreY, 0f));
            int j = p.parent < -0.5f ? -1 : (int)(p.parent + 0.5f);
            for (int n = 0; n < 3; n++)
            {
                if (j < 0 || j >= sp.parts.Count) break;
                var pj = sp.parts[j];
                float jx = A0(pj.anchor, 0), jy = A0(pj.anchor, 1);
                float aj = PartAngle(sp, pj, Mathf.Sqrt((c.x - jx) * (c.x - jx) + (c.y - jy) * (c.y - jy)));
                var Rj = RotAbout(jx, jy, aj);
                M = Rj * M; c = Rj.MultiplyPoint3x4(c);
                j = pj.parent < -0.5f ? -1 : (int)(pj.parent + 0.5f);
            }
            // w = P + L * (anc.x + dx * cos(lift)) + U * |dx| * sin(lift) + T * (p.y - R.w), Uf = U cos(lift) - L sign(dx) sin(lift):
            // a fold about the along axis through the anchor's x, by lift toward the side the part lies on
            float sg = c.x - ax >= 0f ? 1f : -1f, cl = Mathf.Cos(lift), sl = Mathf.Sin(lift) * sg;
            var fold = Matrix4x4.identity;
            fold.m00 = cl; fold.m02 = -sl;
            fold.m20 = sl; fold.m22 = cl;
            // mesh offset (relative to the anchor) -> drawing point -> posed -> about the anchor's x -> folded -> back out, along measured from spineY
            return Matrix4x4.Translate(new Vector3(ax, -p.spineY, 0f)) * fold * Matrix4x4.Translate(new Vector3(-ax, 0f, 0f)) * M * Matrix4x4.Translate(new Vector3(ax, ay, 0f));
        }

        // web rot(p, c, a): d = p - c; c + (d.x cos a - d.y sin a, d.x sin a + d.y cos a)
        static Matrix4x4 RotAbout(float cx, float cy, float a)
        {
            float cs = Mathf.Cos(a), sn = Mathf.Sin(a);
            var m = Matrix4x4.identity;
            m.m00 = cs; m.m01 = -sn; m.m03 = cx - cx * cs + cy * sn;
            m.m10 = sn; m.m11 = cs;  m.m13 = cy - cx * sn - cy * cs;
            return m;
        }
    }
}
