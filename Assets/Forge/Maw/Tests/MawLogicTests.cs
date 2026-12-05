// What the Maw should do, measured on the port itself (and, where the fixture has the same run, on the web's record beside it): it walks
// like something heavy, turns at once, stops in about 0.4 s, and a lunge moves only the mouth.
using System;
using Forge.Core;
using Forge.Motion;
using NUnit.Framework;

namespace Forge.Maw.Tests
{
    public class MawLogicTests
    {
        const double Dt = 1.0 / 60;

        static double Speed(Maw maw) { MawView v; maw.View(out v); return Math.Sqrt(v.velX * v.velX + v.velZ * v.velZ); }
        static void Walk(Maw maw, double mx, double mz, int frames) { for (int i = 0; i < frames; i++) { maw.Input(mx, mz, true, 0, 0, false, false); maw.Step(Dt); } }
        static void Stand(Maw maw, int frames) { for (int i = 0; i < frames; i++) { maw.Input(0, 0, false, 0, 0, false, false); maw.Step(Dt); } }

        public struct Stop { public double cruise, defSpeed, toHalf, toTenth, to5pc, dist, toSpeed; }

        /// <summary>A 4 second walk, then the hand lets go: the cruise speed (the torso's, averaged over the last second), and how long it
        /// takes to fall under a half, a tenth and a twentieth of it.</summary>
        public static Stop MeasureStop()
        {
            var maw = MawFixtures.NewMaw(); Stand(maw, 20);
            var r = new Stop { defSpeed = maw.def.speed }; int up = -1; double sum = 0; double[] sp = new double[240];
            for (int i = 0; i < 240; i++) { Walk(maw, 0, 1, 1); sp[i] = Speed(maw); if (i >= 180) sum += sp[i]; }
            r.cruise = sum / 60; for (int i = 0; i < 240 && up < 0; i++) if (sp[i] >= r.cruise * 0.9) up = i; r.toSpeed = (up + 1) * Dt;
            MawView v0; maw.View(out v0); r.toHalf = r.toTenth = r.to5pc = -1;
            for (int i = 0; i < 120; i++)
            {
                Stand(maw, 1); double s = Speed(maw), tt = (i + 1) * Dt;
                if (r.toHalf < 0 && s <= r.cruise * 0.5) r.toHalf = tt; if (r.toTenth < 0 && s <= r.cruise * 0.1) r.toTenth = tt; if (r.to5pc < 0 && s <= r.cruise * 0.05) r.to5pc = tt;
            }
            MawView v1; maw.View(out v1); r.dist = Math.Sqrt((v1.x - v0.x) * (v1.x - v0.x) + (v1.z - v0.z) * (v1.z - v0.z));
            return r;
        }

        [Test]
        public void ItBrakesToAStopInAboutFourTenthsOfASecond()
        {
            var r = MeasureStop();
            Assert.Greater(r.to5pc, 0.25, "it does not stop on the spot (no mass)"); Assert.LessOrEqual(r.to5pc, 0.5, "under a twentieth of its speed within half a second");
            Assert.Less(r.dist, 1.5, "and it comes to rest within a stride or so");
            // the web's own record of the same run says the same
            var fr = MawFixtures.Run("stop")["frames"]; double c = 0; for (int i = 200; i < 260; i++) c += Math.Sqrt(Math.Pow(fr[i]["n"][16].AsDouble, 2) + Math.Pow(fr[i]["n"][17].AsDouble, 2)) / 60;
            int k = 260; while (k < fr.Count && Math.Sqrt(Math.Pow(fr[k]["n"][16].AsDouble, 2) + Math.Pow(fr[k]["n"][17].AsDouble, 2)) > c * 0.05) k++;
            Assert.AreEqual((k - 260 + 1) * Dt, r.to5pc, Dt * 1.5, "the web's stop and the port's");
            Assert.AreEqual(c, r.cruise, 0.02 * c, "the web's cruise speed and the port's");
        }

        [Test]
        public void ItWalksLikeSomethingHeavy()
        {
            var maw = MawFixtures.NewMaw(); Stand(maw, 20);
            double lo = 1e9, hi = 0, sum = 0; int falls = 0; bool[] was = new bool[maw.body.legs.Length];
            for (int i = 0; i < 300; i++)
            {
                Walk(maw, 0, 1, 1);
                for (int l = 0; l < was.Length; l++) { bool s = maw.body.legs[l].stepping; if (was[l] && !s && i >= 120) falls++; was[l] = s; }
                if (i >= 120) { double s = Speed(maw); lo = Math.Min(lo, s); hi = Math.Max(hi, s); sum += s; }
            }
            double mean = sum / 180;
            Assert.Greater((hi - lo) / mean, 0.1, "its speed swings with each stride (a stride, not a glide)");
            Assert.Less(falls / 3.0, 9, "fewer than 9 footfalls a second (it does not scurry)"); Assert.Greater(falls / 3.0, 2, "and it does step");
            var r = MeasureStop(); Assert.Greater(r.toSpeed, 0.2, "it takes more than a fifth of a second to reach its speed (it has mass)");
        }

        [Test]
        public void ItTurnsAtOnce()
        {
            var maw = MawFixtures.NewMaw(); Stand(maw, 20); Walk(maw, 0, 1, 120);
            Walk(maw, 1, 0, 8);   // a quarter turn: 14 rad/s takes 0.112 s
            Assert.Greater(maw.body.hdir.x, 0.999, "its heading is the new one inside 8 frames");
            Walk(maw, 1, 0, 22); MawView v; maw.View(out v); double s = Math.Sqrt(v.velX * v.velX + v.velZ * v.velZ);
            Assert.Greater(v.velX / s, 0.9, "and half a second on it is going that way, not skating on the way it was");
        }

        [Test]
        public void ALungeMovesOnlyTheMouth()
        {
            var maw = MawFixtures.NewMaw(); var F = new MawDummies(); maw.field = F; Stand(maw, 30);
            V3 sh0 = maw.body.chunks[maw.ia].p, tl0 = maw.body.chunks[maw.body.chunks.Length - 1].p, m0 = maw.MouthAt();
            for (int i = 0; i < 60; i++) { maw.Input(0, 0, false, 0, 1, true, true); maw.Step(Dt); }
            Assert.AreEqual(1.0, maw.charge, 1e-9, "coiled to full in 0.85 s");
            double far = 0, body = 0;
            for (int i = 0; i < 40; i++)
            {
                maw.Input(0, 0, false, 0, 1, true, false); maw.Step(Dt);
                V3 m = maw.MouthAt(), sh = maw.body.chunks[maw.ia].p, tl = maw.body.chunks[maw.body.chunks.Length - 1].p;
                far = Math.Max(far, Math.Sqrt((m.x - m0.x) * (m.x - m0.x) + (m.z - m0.z) * (m.z - m0.z)));
                body = Math.Max(body, Math.Max(sh.Dist(sh0), tl.Dist(tl0)));
            }
            Assert.Greater(far, maw.ReachAt(1) * 0.9, "the mouth travels the reach");
            Assert.Less(body, 0.08 * far, "while the shoulders and the tail stay where they stand");
        }

        [Test]
        public void TheLungeIsASkillshot()
        {
            // the same dummy, the same charge: aimed at it the strike takes it; aimed 60 degrees off, it does not
            for (int pass = 0; pass < 2; pass++)
            {
                var maw = MawFixtures.NewMaw(); var F = new MawDummies(); maw.field = F; Stand(maw, 20);
                V3 sh = maw.body.chunks[maw.ia].p; double d = (maw.neckLen + maw.ReachAt(1)) * 0.6;
                F.Add(sh.x, 0.25, sh.z + d, 0.3, 1, 0.9);
                double a = Math.PI / 2 + (pass == 0 ? 0 : 1.2), ax = Math.Cos(a), az = Math.Sin(a);
                for (int i = 0; i < 60; i++) { F.Step(Dt, maw); maw.Input(0, 0, false, ax, az, true, true); maw.Step(Dt); }
                bool locked = maw.lockQ == 0;
                for (int i = 0; i < 200; i++) { F.Step(Dt, maw); maw.Input(0, 0, false, ax, az, true, false); maw.Step(Dt); }
                if (pass == 0) { Assert.IsTrue(locked, "aimed at it: locked"); Assert.AreEqual(1, maw.meals, "and eaten"); }
                else { Assert.IsFalse(locked, "aimed away: not locked"); Assert.AreEqual(0, maw.meals, "and not eaten"); Assert.IsTrue(F.Alive(0), "it lives"); }
            }
        }

        [Test]
        public void TheIndicatorIsTheHitbox()
        {
            // while coiled, lockAt.hit is the hit test itself on the capsule that is drawn: mouth -> where the mouth will be
            var maw = MawFixtures.NewMaw(); var F = new MawDummies(); maw.field = F; Stand(maw, 20);
            V3 sh = maw.body.chunks[maw.ia].p; F.Add(sh.x + 0.4, 0.25, sh.z + 3.0, 0.3, 1, 0.9);
            for (int i = 0; i < 40; i++) { F.Step(Dt, maw); maw.Input(0, 0, false, 0, 1, true, true); maw.Step(Dt); }
            Assert.AreEqual(0, maw.lockQ, "locked");
            var L = maw.lockAt; double miss = maw.MissBy(0, new V3(L.ax, 0, L.az), new V3(L.mx, L.my, L.mz), MawRules.Assist);
            Assert.AreEqual(miss <= 0, L.hit, "the capsule drawn and the hit agree");
        }

        [Test]
        public void TheCooldownHoldsTheNextLunge()
        {
            var maw = MawFixtures.NewMaw(); maw.field = new MawDummies(); Stand(maw, 20);
            for (int i = 0; i < 30; i++) { maw.Input(0, 0, false, 0, 1, true, true); maw.Step(Dt); }
            maw.Input(0, 0, false, 0, 1, true, false); maw.Step(Dt); Assert.AreEqual((int)MawState.Lunge, (int)maw.state, "thrown");
            Assert.AreEqual(MawRules.Cool, maw.cool, 1e-12, "the cooldown starts at 2.5 s");
            double tWalk = -1, tCoil = -1;
            for (int i = 0; i < 240; i++) { maw.Input(0, 0, false, 0, 1, true, true); maw.Step(Dt); double tt = (i + 1) * Dt; if (tWalk < 0 && maw.state == MawState.Walk) tWalk = tt; if (tCoil < 0 && maw.state == MawState.Coil) tCoil = tt; }
            Assert.AreEqual(MawRules.Out + MawRules.Hold + MawRules.Back + MawRules.Miss, tWalk, 3 * Dt, "a miss costs out + hold + back + miss = 1.05 s");
            Assert.AreEqual(MawRules.Cool, tCoil, 3 * Dt, "and the key held down coils again only when 2.5 s have passed");
        }

        [Test]
        public void NothingIsAllocatedByAStep()
        {
            var run = MawFixtures.Run("stick"); var maw = MawFixtures.NewMaw(); var F = MawFixtures.Dummies(run); maw.field = F; F.respawn = 2;
            var ai = new MawAutopilot(7); var cam = new MawCameraLogic(); var feel = new MawFeel(); MawView v;
            for (int i = 0; i < 600; i++) { F.Step(Dt, maw); ai.Step(maw, Dt); maw.Step(Dt); maw.View(out v); feel.Frame(v.fxN, v.fx, Dt); cam.Step(ref v, feel, Dt); }
            GC.Collect(); int g0 = GC.CollectionCount(0); long m0 = GC.GetTotalMemory(false);
            for (int i = 0; i < 20000; i++) { F.Step(Dt, maw); ai.Step(maw, Dt); maw.Step(Dt); maw.View(out v); feel.Frame(v.fxN, v.fx, Dt); cam.Step(ref v, feel, Dt); }
            long m1 = GC.GetTotalMemory(false);
            Assert.AreEqual(0, GC.CollectionCount(0) - g0, "no collection in 20000 steps");
            Assert.LessOrEqual(m1 - m0, 8192, "the heap did not grow");
            Assert.Greater(maw.meals, 3, "and it was hunting the while");
        }

        [Test]
        public void TheAutopilotHunts()
        {
            var maw = MawFixtures.NewMaw(); var F = new MawDummies(); maw.field = F; var ai = new MawAutopilot(3);
            V3 sh = maw.body.chunks[maw.ia].p;
            F.Add(sh.x + 1, 0.25, sh.z + 3, 0.3, 1, 0.9); F.Add(sh.x - 9, 0.25, sh.z + 12, 1, 0.2, 0.9); F.Add(sh.x + 14, 0.25, sh.z - 6, 1, 0.2, 1.1, 0.4, 0.2, false, 4);
            for (int i = 0; i < 60 * 40 && maw.meals < 3; i++) { F.Step(Dt, maw); ai.Step(maw, Dt); maw.Step(Dt); }
            Assert.AreEqual(3, maw.meals, "three dummies, three meals inside 40 s (strikes " + ai.strikes + ", misses " + ai.misses + ")");
            Assert.AreEqual(1, maw.lvls, "two meals make the first level"); Assert.AreEqual(1, maw.owed, "one mutation owed");
        }

        [Test]
        public void TheRangeAndTheLungeScript()
        {
            var maw = MawFixtures.NewMaw(); Stand(maw, 60); var F = new MawDummies(16); int n = MawRange.Fill(F, maw, 0); maw.field = F;
            Assert.AreEqual(8, n, "the range's dummies"); Assert.IsFalse(maw.Edible(5), "one of them is too big for the mouth"); Assert.IsTrue(maw.Edible(0));
            var sc = new MawScripts(); double tt = 0;
            while (!sc.lungeDone && tt < 12) { F.Step(Dt, maw); sc.LungeAtNearest(maw); maw.Step(Dt); tt += Dt; }
            Assert.IsTrue(sc.lungeDone, "the script ends"); Assert.AreEqual(0, sc.lungeAt, "it went for the nearest"); Assert.AreEqual(1, maw.meals, "and ate it"); Assert.IsFalse(F.Alive(0));
            Assert.Less(tt, 4.0, "inside four seconds (coil, strike, the struggle's second, chewing)");
            // the next nearest is beyond a strike: it walks in first, and still takes it
            sc.Reset(); tt = 0; V3 at0 = maw.body.chunks[maw.ia].p;
            while (!sc.lungeDone && tt < 20) { F.Step(Dt, maw); sc.LungeAtNearest(maw); maw.Step(Dt); tt += Dt; }
            Assert.AreEqual(2, maw.meals, "a second meal (it went for #" + sc.lungeAt + ")");
        }

        [Test]
        public void TheDrawingIsTheWebsMouthAndTheHitbox()
        {
            var maw = MawFixtures.NewMaw(); var F = new MawDummies(); maw.field = F; Stand(maw, 20);
            var teeth = new MawTeeth(null); Assert.AreEqual(12, teeth.teeth.Count, "twelve teeth, one on every 30 degree ray");
            Assert.AreEqual(Math.PI / 12, teeth.teeth[0].a, 1e-12); Assert.AreEqual(32, teeth.teeth[0].len, 0); Assert.AreEqual(18, teeth.teeth[1].len, 0); Assert.AreEqual(28, teeth.teeth[2].len, 0);
            var L = new MawLines(); L.Mouth(maw, teeth);
            int shut = L.verts; Assert.AreEqual(28 * 2 + 12 + 12 * 6, shut, "shut: the ring, six spokes, twelve teeth (a spike each, with no kit)");
            // a tooth's drawing is laid along its long axis, thick end at the root
            var art = MawTeeth.Art(new[] { new double[] { 0, 0, 10, 1, 10, -1, 0, 0 }, new double[] { 8, 2, 12, 2, 12, -2, 8, -2, 8, 2 } });
            double smin = 1, smax = 0; for (int i = 0; i < art.Length; i += 2) { smin = Math.Min(smin, art[i]); smax = Math.Max(smax, art[i]); }
            Assert.AreEqual(0, smin, 1e-6); Assert.AreEqual(1, smax, 1e-6); Assert.Greater(art[0], 0.5, "the wide end (x 8 to 12) is the root, so the thin end at x = 0 reads as the tip");
            // coiled on a dummy in reach: the capsule is drawn in the hit colour, from the mouth to where the mouth will be
            V3 sh = maw.body.chunks[maw.ia].p; F.Add(sh.x, 0.25, sh.z + 3.0, 0.3, 1, 0.9);
            for (int i = 0; i < 40; i++) { F.Step(Dt, maw); maw.Input(0, 0, false, 0, 1, true, true); maw.Step(Dt); }
            L.Clear(); Assert.IsTrue(L.Indicator(maw), "an indicator while coiled"); Assert.IsTrue(maw.lockAt.hit);
            Assert.AreEqual((byte)MawInk.Hit, L.ink[0], "green: it would be taken");
            V3 mo = maw.MouthAt(); double W = maw.JawW;
            // its first segment is one side of the capsule: jaw-width off the line from the mouth to where the mouth will be
            double ux = maw.lockAt.mx - mo.x, uz = maw.lockAt.mz - mo.z, ul = Math.Sqrt(ux * ux + uz * uz); ux /= ul; uz /= ul;
            Assert.AreEqual(mo.x - uz * W, L.pos[0], 1e-5); Assert.AreEqual(mo.z + ux * W, L.pos[2], 1e-5); Assert.AreEqual(maw.lockAt.mx - uz * W, L.pos[3], 1e-5); Assert.AreEqual(maw.lockAt.mz + ux * W, L.pos[5], 1e-5);
            L.Clear(); L.Field(F, 0); Assert.Greater(L.verts, 0, "the dummies are drawn");
        }

        [Test]
        public void TheCameraFollowsByTheWebsRules()
        {
            var cam = new MawCameraLogic(); var feel = new MawFeel();
            var v = new MawView { x = 0, y = 1, z = 0, len = 5, aimX = 0, aimZ = 1, ny = 1 };
            cam.Step(ref v, feel, Dt);
            Assert.AreEqual(2.2, cam.followRate, 1e-12, "standing: 2.2 a second"); Assert.AreEqual(40 * Math.PI / 180, cam.tilt, 1e-12, "tilt 40 degrees"); Assert.AreEqual(5 * cam.distance, cam.dist, 1e-9);
            Assert.Greater(cam.eyeZ, 0, "the eye stands on the +z side, above"); Assert.Greater(cam.eyeY, 1);
            v.velZ = 5; cam.Step(ref v, feel, Dt); Assert.AreEqual(4.4, cam.followRate, 1e-12, "a body length a second: 4.4");
            v.velZ = 50; cam.Step(ref v, feel, Dt); Assert.AreEqual(5, cam.followRate, 1e-12, "never over 5");
            // look-ahead: at most half a body ahead of where it walks
            var c2 = new MawCameraLogic(); v.velZ = 50; c2.Step(ref v, feel, Dt); Assert.AreEqual(5 * 0.45, c2.cz, 1e-9, "half a second at most, at most 0.45 of a body");
            // lock-on: 40% of the way to the prey
            var c3 = new MawCameraLogic(); var w = new MawView { x = 0, y = 1, z = 0, len = 5, ny = 1, hasLock = true, lockX = 10, lockY = 1, lockZ = 0 };
            c3.Step(ref w, feel, Dt); Assert.AreEqual(4, c3.cx, 1e-9, "the shot moves 40% toward the prey");
            // a wall: it lowers and comes round
            var c4 = new MawCameraLogic(); var q = new MawView { len = 5, nx = 1, ny = 0, nz = 0, wall = 1 };
            for (int i = 0; i < 600; i++) c4.Step(ref q, feel, Dt);
            Assert.AreEqual(72 * Math.PI / 180, c4.tilt, 1e-3, "on a wall the tilt goes to 40 + 32 degrees"); Assert.AreEqual(Math.PI / 2, c4.yaw, 1e-3, "and the camera comes round to face the wall");
            // the feel: a hit stops time for 0.09 s at 0.06 and kicks; a miss kicks less
            var f2 = new MawFeel(); Assert.AreEqual(MawRules.StopScale, f2.Frame(1, MawFx.Hit, Dt), 0, "a hit: time all but stops"); Assert.AreEqual(1, f2.kick, 0);
            double real = Dt; while (f2.Frame(1, MawFx.Hit, Dt) < 1) real += Dt; Assert.AreEqual(MawRules.Stop, real, Dt, "for 0.09 s of real time");
            var f3 = new MawFeel(); Assert.AreEqual(1, f3.Frame(1, MawFx.Miss, Dt), 0); Assert.AreEqual(0.35, f3.kick, 0, "a miss: a smaller jolt, no stop");
        }
    }
}
