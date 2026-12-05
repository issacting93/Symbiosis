// Move: the swimmers' movement. Ported from games/the-maw/engine/src/mover.rs (`move_one`, `follow_chain`, `trail_3d`,
// `solid_near`), which is `phMove` of ecology-sim.js operation for operation. What steering wished for (a force)
// becomes velocity, a turn no sharper than the creature can make, a new position kept out of solid things, the spine
// that trails behind the head, and the eased body state the drawing reads (bank, tuck, puff, glide, wing beat).
//
// Keep the order of arithmetic when editing: a regrouped sum rounds differently, and the golden fixtures notice.
// The engine copies each creature into a scratch row and back; here the same numbers are read from and written to the
// creature's own columns.

using System;

namespace Forge.Sim
{
    /// <summary>The tank's settings a step of movement reads (mover.rs Tank).</summary>
    public struct MoveTank
    {
        public double MaxSp, MaxF;
        /// <summary>Creatures behave by their species (the tank's "beh" is on).</summary>
        public bool Personal;
        public double Size, Speed, Bank, Flex, Depth;
    }

    public static class Mover
    {
        public const int K = CreatureRows.K;
        /// <summary>Numbers per solid: x, y, x0, y0, x1, y1, is-a-wall (1) or a post (0), radius, top.</summary>
        public const int Solid = 9;

        // bits of the mover's flags
        public const uint FDashing = 1, FTarget = 2, FPuffs = 4, FChaseDash = 8, FCloaks = 16, FPulses = 32;

        /// <summary>Move the creature in slot s. flags: the F* bits; b: its behaviour's row in `beh`.</summary>
        public static void MoveOne(CreatureRows r, SpeciesTable species, double[] beh, int b, int s, uint flags, double[] solids, int nSolids, double dt, in MoveTank t)
        {
            bool dashing = (flags & FDashing) != 0, target = (flags & FTarget) != 0;
            bool personal = t.Personal;
            double cruise = r.WCruise[s], threat = r.WThreat[s];
            double scale = r.Scale[s], depth = r.Depth[s];
            int sp_ = r.Species[s];
            double swSpeed = species.Speed[sp_], swLen = species.Length[sp_], swWaves = species.Waves[sp_], swBend = species.Bend[sp_], wing = species.Wing[sp_];
            double speedMul = beh[b + BehaviourTable.SpeedMul], dashMult = beh[b + BehaviourTable.DashMult], minSpB = beh[b + BehaviourTable.MinSp], turn = beh[b + BehaviourTable.Turn], bGlide = beh[b + BehaviourTable.Glide];

            // the wish, capped, into velocity
            double fx = r.WFx[s], fy = r.WFy[s];
            double fm = EcoMath.Hypot(fx, fy);
            double fcap = t.MaxF * (dashing ? 6.0 : 3.0);
            if (fm > fcap) { fx *= fcap / fm; fy *= fcap / fm; }
            double vx = r.Vx[s] + fx * dt, vy = r.Vy[s] + fy * dt;
            double sp = EcoMath.Hypot(vx, vy);
            double cap = t.MaxSp * (0.85 + 0.3 * scale) * swSpeed * speedMul * (dashing ? dashMult : cruise) * (1.0 + 0.45 * EcoMath.Min(1.0, threat + r.Alarm[s] * 0.5));
            double minSp = t.MaxSp * minSpB;
            if (sp > cap)
            {
                double k = dashing ? cap / sp : 1.0 - EcoMath.Min(1.0, dt * 3.0) * (1.0 - cap / sp);
                vx *= k; vy *= k;
                sp = EcoMath.Hypot(vx, vy);
            }
            if (sp < minSp)
            {
                double k = minSp / EcoMath.Or(sp, 1.0);
                vx *= k; vy *= k;
                sp = minSp;
            }

            // turn toward where it is going, no faster than it can
            double ang0 = r.Ang[s];
            double want = EcoMath.Atan2(vy, vx);
            double dA = EcoMath.Wrap(want - ang0);
            double maxTurn = turn * EcoMath.Deg * dt * (r.SpinT[s] > 0.0 ? 3.0 : 1.0);
            if (Math.Abs(dA) > maxTurn)
            {
                dA = EcoMath.Sign(dA) * maxTurn;
                double a = ang0 + dA;
                vx = EcoMath.Cos(a) * sp;
                vy = EcoMath.Sin(a) * sp;
            }
            double ang = EcoMath.Wrap(ang0 + dA);
            double x = r.X[s] + vx * dt * depth, y = r.Y[s] + vy * dt * depth, z = r.Z[s];

            // it cannot be inside a solid: coming down onto the top it lands there, from the side it is put back out
            for (int q = 0; q < nSolids; q++)
            {
                int so = q * Solid;
                double radius = solids[so + 7], zTop = solids[so + 8];
                if (z <= zTop) continue;
                double d, nx, ny;
                SolidNear(solids, so, x, y, out d, out nx, out ny);
                if (d >= radius) continue;
                if (z - zTop < 0.04) { z = zTop; continue; }
                double push = radius - d;
                x += nx * push; y += ny * push;
                double vn = vx * nx + vy * ny;
                if (vn < 0.0) { vx -= vn * nx; vy -= vn * ny; }
            }

            // the spine follows the head, and its depth and roll trail the same way
            double bodyLen = t.Size * scale * depth * swLen;
            double seg = bodyLen / (K - 1.0);
            double maxBend = t.Flex * EcoMath.Deg * swBend * 11.0 / (K - 1.0);
            FollowChain(r.Chain, s * K * 2, x, y, vx, vy, seg, maxBend);
            Trail3D(r.Cz, r.Croll, s * K, z, t.Depth, sp, dt, seg, bodyLen, r.TurnS[s], t.Bank, wing);

            // the eased body state the drawing reads
            double tuckGoal = EcoMath.Or(r.TuckGoal[s], 0.0);
            double turnRate = dt > 0.0 ? dA / dt / (EcoMath.Min(turn, 300.0) * EcoMath.Deg) : 0.0;
            double turnS = EcoMath.Smooth(r.TurnS[s], EcoMath.Max(-1.0, EcoMath.Min(1.0, turnRate)), 6.0, dt);
            double tuck = EcoMath.Smooth(r.Tuck[s], personal ? (dashing ? 1.0 : tuckGoal) : 0.0, dashing ? 10.0 : 4.0, dt);
            double puff = EcoMath.Smooth(r.Puff[s], personal && (flags & FPuffs) != 0 ? EcoMath.Min(1.0, threat * 1.6) : 0.0, threat > 0.1 ? 5.0 : 0.7, dt);
            double alert = EcoMath.Smooth(r.Alert[s], personal && (((flags & FChaseDash) != 0 && target) || (dashing && target)) ? 1.0 : 0.0, 4.0, dt);
            double cloak = EcoMath.Smooth(r.Cloak[s], personal && (flags & FCloaks) != 0 && target && !dashing ? 1.0 : 0.0, dashing ? 8.0 : 0.8, dt);
            double glideGoal = personal
                ? (bGlide != 0.0 && !double.IsNaN(bGlide) ? bGlide * (dashing ? 0.0 : 1.0) : EcoMath.Max(0.0, 0.6 - sp / EcoMath.Max(1.0, cap)) * 0.5)
                : 0.0;
            double glide = EcoMath.Smooth(r.Glide[s], glideGoal, 2.0, dt);
            double flap = (1.0 - 0.6 * glide) * (1.0 - 0.4 * tuck) * (1.0 + 0.6 * puff) * (1.0 - 0.7 * EcoMath.Or(r.Ground[s], 0.0));
            double beat = (flags & FPulses) != 0 ? 2.0 + 10.0 * tuckGoal : 3.0 + 9.0 * sp / t.MaxSp;
            double phase = r.Phase[s] + dt * beat * Math.Sqrt(t.Speed) / Math.Sqrt(scale * EcoMath.Max(0.6, swLen / swWaves));
            if (r.Fade[s] < 1.0) r.Fade[s] = EcoMath.Min(1.0, r.Fade[s] + dt * 0.8);

            r.X[s] = x; r.Y[s] = y; r.Z[s] = z; r.Vx[s] = vx; r.Vy[s] = vy; r.Ang[s] = ang;
            r.TurnS[s] = turnS; r.Tuck[s] = tuck; r.Puff[s] = puff; r.Alert[s] = alert; r.Cloak[s] = cloak;
            r.Glide[s] = glide; r.Flap[s] = flap; r.Phase[s] = phase;
        }

        /// <summary>How far (x, y) is from a solid's centre line, and the way out of it.</summary>
        public static void SolidNear(double[] solids, int so, double x, double y, out double d, out double nx, out double ny)
        {
            double qx = solids[so], qy = solids[so + 1];
            if (solids[so + 6] != 0.0)
            {
                double x0 = solids[so + 2], y0 = solids[so + 3];
                double ex = solids[so + 4] - x0, ey = solids[so + 5] - y0;
                double l2 = ex * ex + ey * ey;
                double u = l2 != 0.0 && !double.IsNaN(l2) ? ((x - x0) * ex + (y - y0) * ey) / l2 : 0.0;
                u = EcoMath.Max(0.0, EcoMath.Min(1.0, u));
                qx = x0 + ex * u; qy = y0 + ey * u;
            }
            double dx = x - qx, dy = y - qy;
            d = EcoMath.Hypot(dx, dy);
            if (d > 1e-6) { nx = dx / d; ny = dy / d; } else { nx = 1.0; ny = 0.0; }
        }

        /// <summary>The spine follows the head: each point keeps its distance from the one before and bends no more than it may (the page's followChain). o: where the creature's K points start in `chain`.</summary>
        public static void FollowChain(float[] chain, int o, double x, double y, double vx, double vy, double seg, double maxBend)
        {
            chain[o] = (float)x;
            chain[o + 1] = (float)y;
            double prev = EcoMath.Atan2(-vy, -vx);
            for (int i = 1; i < K; i++)
            {
                double px = chain[o + (i - 1) * 2], py = chain[o + (i - 1) * 2 + 1];
                double a = EcoMath.Atan2(chain[o + i * 2 + 1] - py, chain[o + i * 2] - px);
                double d = EcoMath.Atan2(EcoMath.Sin(a - prev), EcoMath.Cos(a - prev));
                if (d > maxBend) a = prev + maxBend;
                else if (d < -maxBend) a = prev - maxBend;
                chain[o + i * 2] = (float)(px + EcoMath.Cos(a) * seg);
                chain[o + i * 2 + 1] = (float)(py + EcoMath.Sin(a) * seg);
                prev = a;
            }
        }

        /// <summary>The spine's depth and roll trail the head (the page's trail3D); the roll banks into the turn, by last step's turn rate. td is the tank's depth, sp the speed.</summary>
        public static void Trail3D(float[] cz, float[] croll, int o, double z, double td, double sp, double dt, double seg, double bodyLen, double turnS, double bank, double wing)
        {
            double k = EcoMath.Max(0.0, EcoMath.Min(1.0, sp * dt / EcoMath.Max(1.0, seg) * 1.2));
            double rollGoal = EcoMath.Max(-1.1, EcoMath.Min(1.1, -turnS * bank * (1.0 + 0.6 * wing) * 1.3));
            double maxSpan = bodyLen * 1.2;
            cz[o] = (float)(z * td);
            croll[o] = (float)((double)croll[o] + (rollGoal - (double)croll[o]) * EcoMath.Min(1.0, dt * 5.0));
            for (int i = 1; i < K; i++)
            {
                cz[o + i] = (float)((double)cz[o + i] + ((double)cz[o + i - 1] - (double)cz[o + i]) * k);
                double d = (double)cz[o + i] - (double)cz[o];
                if (d > maxSpan) cz[o + i] = (float)((double)cz[o] + maxSpan);
                else if (d < -maxSpan) cz[o + i] = (float)((double)cz[o] - maxSpan);
                croll[o + i] = (float)((double)croll[o + i] + ((double)croll[o + i - 1] - (double)croll[o + i]) * k);
            }
        }
    }
}
