// Forge.Maw.Logic: the Maw's camera and the feel of a strike, from the page that plays it (world/forges/fish-tool/Cybernetic Ecology.html:
// camUpdate's "third" branch, mawFeel, and the hit-stop in loop()).
//
// The camera keeps its heading, so a direction on screen is a direction on the ground, and trails the Maw: it follows quicker the quicker
// the Maw goes (2.2 to 5 a second), looks ahead of where it walks (at most half a body), leans toward the aim while it coils, moves 40% of
// the way to a locked prey and pulls back to hold both, and on a wall comes round to face the wall and lowers.
//
// Axes here are the body's: y up. The page's tank has z down and the camera on the +y side; so here the eye stands on the +z side of the
// Maw and looks toward -z at yaw 0.
using System;
using Forge.Motion;

namespace Forge.Maw
{
    /// <summary>mawFeel() and the hit-stop: a catch stops time for a moment and punches the camera in; a miss gives a smaller jolt.</summary>
    public sealed class MawFeel
    {
        public const double KickMiss = 0.35;
        public double stop, kick; int seen;

        /// <summary>Once a frame with the Maw's fx counter and kind; returns the scale of game time for this frame (MawRules.StopScale while a hit stops time).</summary>
        public double Frame(int fxN, MawFx kind, double realDt)
        {
            if (fxN != seen) { seen = fxN; if (kind == MawFx.Hit) { stop = MawRules.Stop; kick = 1; } else kick = Math.Max(kick, KickMiss); }
            double scale = stop > 0 ? MawRules.StopScale : 1; stop -= realDt; return scale;
        }
        public void Reset(int fxN) { seen = fxN; stop = 0; kick = 0; }
    }

    public sealed class MawCameraLogic
    {
        // the page's numbers
        public const double RateBase = 2.2, RateBySpeed = 2.2, RateMax = 5;
        public const double AheadBody = 0.45, AheadMax = 0.5, CoilLead = 0.35;
        public const double LockFrame = 0.4, LockRise = 0.3, LockEase = 4, LockPull = 2.1, LockUp = 0.7, LockUpSpan = 1.5;
        public const double TiltBase = 40, TiltWall = 32, TiltUp = 16, WallFrom = 0.15, WallSpan = 0.5;
        public const double KickAmp = 0.035, KickIn = 0.07, KickDecay = 7, UpBack = 0.25, FovDeg = 40;

        /// <summary>How far back the camera stands, in body lengths. The page works this from its tank's creature-size setting S.size:
        /// max(0.9 S, 6 S (0.9 len / S)^1.25) / zoom x 0.8 (landscape). With the page's defaults (S.size 75, zoom 1) and its first Maw
        /// (181.6 tank units long) that is 953.6 tank units: 5.25 body lengths. There is no tank size here, so it is that number.</summary>
        public double distance = 5.25;

        // what it has eased to
        public bool has; public double fcX, fcY, fcZ, fyaw, ftilt, fdist, lockW, lockSep, lockUp, clock;
        // the shot: where it looks, from how far, at what angles (radians), and from where
        public double cx, cy, cz, yaw, tilt, dist, eyeX, eyeY, eyeZ, upX, upY, upZ, followRate;

        public void Reset() { has = false; lockW = lockSep = lockUp = 0; fyaw = 0; clock = 0; }

        /// <summary>A frame: the Maw's view, the feel (its kick shakes the shot and decays here), seconds of real time.</summary>
        public void Step(ref MawView v, MawFeel feel, double dt)
        {
            const double DEG = Math.PI / 180;
            double mSpd = M.Hypot(v.velX, v.velZ), len = v.len;
            followRate = Math.Min(RateMax, RateBase + RateBySpeed * mSpd / Math.Max(1, len));   // a quicker camera for a quicker subject
            double goalDist = len * distance;
            // lock-on framing: while it aims at a prey, the shot moves toward the prey and pulls back to hold both, and rises if the prey is above
            double lw = 0, lsep = 0, lup = 0;
            if (v.hasLock) { lsep = M.Hypot(v.lockX - v.x, v.lockZ - v.z); lup = Math.Max(0, v.lockY - v.y); lw = 1; }
            lockW += (lw - lockW) * Math.Min(1, dt * LockEase); if (lw != 0) { lockSep = lsep; lockUp = lup; }
            // the body's middle on the ground; leans toward the aim while it coils; looks half a second ahead of where it walks, at most half a body
            double lead = len * CoilLead * v.coil * (1 - lockW), vl = Math.Min(AheadMax, len * AheadBody / Math.Max(1e-6, mSpd));
            double gx = v.x + v.aimX * lead + v.velX * vl, gz = v.z + v.aimZ * lead + v.velZ * vl, gy = v.y;
            if (v.hasLock) { gx += (v.lockX - gx) * LockFrame; gz += (v.lockZ - gz) * LockFrame; gy += (Math.Max(v.lockY, gy) - gy) * LockRise; }
            if (!has) { fcX = gx; fcY = gy; fcZ = gz; }
            double k = Math.Min(1, dt * followRate);
            fcX += (gx - fcX) * k; fcY += (gy - fcY) * k; fcZ += (gz - fcZ) * k;
            // on a wall the camera comes round to face the wall and lowers, so the Maw is seen on its surface and not edge-on
            double wallW = Math.Min(1, Math.Max(0, (v.wall - WallFrom) / WallSpan)), wallYaw = wallW != 0 ? M.Atan2(v.nx, v.nz) : 0;
            double want = M.Atan2(M.Sin(wallYaw) * wallW, M.Cos(wallYaw) * wallW + (1 - wallW)), dy = M.Atan2(M.Sin(want - fyaw), M.Cos(want - fyaw));
            fyaw += dy * Math.Min(1, dt * followRate * 0.5);
            double upT = Math.Min(1, lockUp / Math.Max(1e-6, len * LockUpSpan)) * lockW;
            double goalTilt = (TiltBase + TiltWall * wallW + TiltUp * upT * (1 - wallW)) * DEG;
            double goalD = Math.Max(goalDist, goalDist * (1 - lockW) + lockW * (lockSep + lockUp * LockUp) * LockPull);
            if (!has) { ftilt = goalTilt; fdist = goalD; has = true; }
            ftilt += (goalTilt - ftilt) * k; fdist += (goalD - fdist) * k;
            cx = fcX; cy = fcY; cz = fcZ; yaw = fyaw; tilt = ftilt; dist = fdist;
            clock += dt;
            if (feel != null && feel.kick > 0.01)
            {   // the punch: in a little and a short shake, fading fast
                double kk = feel.kick, ph = clock * 1000 * 0.06, amp = len * KickAmp * kk;
                cx += M.Sin(ph * 1.7) * amp; cz += M.Cos(ph * 2.3) * amp; dist *= 1 - KickIn * kk;
                feel.kick *= M.Exp(-dt * KickDecay);
            }
            eyeX = cx + M.Sin(yaw) * M.Sin(tilt) * dist; eyeZ = cz + M.Cos(yaw) * M.Sin(tilt) * dist; eyeY = cy + M.Cos(tilt) * dist;
            upX = -M.Sin(yaw); upZ = -M.Cos(yaw); upY = UpBack;
        }
    }
}
