// The port's constants against the web's source. Fixtures/maw.json "web" is read out of packages/maw/ecology-maw.js, ecology-maw-ai.js,
// packages/ecology/ecology-diet.js and the page that plays the Maw (world/forges/fish-tool/Cybernetic Ecology.html) by Tools~/maw-gold.mjs:
// a regular expression per line of numbers, matched in the source text (not the running objects).
using System;
using Forge.Core;
using NUnit.Framework;

namespace Forge.Maw.Tests
{
    public class MawWebNumbersTests
    {
        static int Same(string key, params double[] mine)
        {
            var w = MawFixtures.Load()["web"][key];
            Assert.AreEqual(mine.Length, w.Count, "numbers under '" + key + "'");
            for (int i = 0; i < mine.Length; i++) Assert.AreEqual(w[i].AsDouble, mine[i], 0, key + "[" + i + "]");
            return mine.Length;
        }

        [Test]
        public void TheRulesAreTheWebs()
        {
            int n = 0;
            n += Same("walk", MawRules.WalkAhead, MawRules.WalkSpeed, MawRules.WalkTop, MawRules.WalkTurn, MawRules.WalkFace, MawRules.WalkTail, MawRules.WalkBrake, MawRules.WalkHand0, MawRules.WalkHand1, MawRules.WalkGrip);
            n += Same("jaw", MawRules.Jaw, MawRules.Quiet);
            n += Same("lunge", MawRules.Coil, MawRules.MinCharge, MawRules.Strike0, MawRules.Strike1, MawRules.Out, MawRules.Hold, MawRules.Back, MawRules.Cone, MawRules.Rise, MawRules.Lead, MawRules.Struggle, MawRules.AngW, MawRules.Stick, MawRules.Assist, MawRules.Stop);
            n += Same("miss", MawRules.Miss, MawRules.Gate);
            n += Same("neck", MawRules.NeckRear, MawRules.NeckCoilRear, MawRules.NeckFlex, MawRules.NeckSway, MawRules.NeckSwayHz, MawRules.NeckWhip);
            n += Same("level", MawRules.LevelBase, MawRules.LevelGrow);
            n += Same("size", MawRules.U0, MawRules.Rmax0, MawRules.Rmax0);
            n += Same("capsule", MawRules.PreyRadiusMin, MawRules.PreyRadius);
            n += Same("cool", MawRules.Cool, MawRules.Cool);
            n += Same("speed", MawRules.SpeedK, MawRules.SpeedPow, MawRules.DefCadence);
            Assert.AreEqual(47, n, "numbers checked");
        }

        [Test]
        public void TheHeavyWalkAndTheTorsoAreTheWebs()
        {
            Same("heavy", MawHeavy.Legs, MawHeavy.RunAt, MawHeavy.Reach, MawHeavy.RunLift, MawHeavy.Stride, MawHeavy.Lift, MawHeavy.Height, MawHeavy.Cadence, MawHeavy.Accel, MawHeavy.Brake, MawHeavy.Surge, MawHeavy.SurgeDecay, MawHeavy.Kick, MawHeavy.Dip, MawHeavy.Shift, MawHeavy.Breathe);
            Same("torso", MawTorso.Go, MawTorso.Line, MawTorso.LineD, MawTorso.Face, MawTorso.FaceD, MawTorso.Loose, MawTorso.Wave, MawTorso.Per, MawTorso.Bend, MawTorso.Curl, MawTorso.TurnTo);
            Same("eye", MawEye.R, MawEye.Fwd);
        }

        [Test]
        public void TheCameraAndTheFeelAreThePages()
        {
            Same("camRate", MawCameraLogic.RateMax, MawCameraLogic.RateBase, MawCameraLogic.RateBySpeed);
            Same("camLead", MawCameraLogic.CoilLead, MawCameraLogic.AheadMax, MawCameraLogic.AheadBody);
            Same("camLock", MawCameraLogic.LockFrame, MawCameraLogic.LockRise, MawCameraLogic.LockEase, MawCameraLogic.LockUp, MawCameraLogic.LockPull, MawCameraLogic.LockUpSpan);
            Same("camTilt", MawCameraLogic.TiltBase, MawCameraLogic.TiltWall, MawCameraLogic.TiltUp, MawCameraLogic.WallFrom, MawCameraLogic.WallSpan);
            Same("camKick", MawCameraLogic.KickAmp, MawCameraLogic.KickIn, MawCameraLogic.KickDecay, MawFeel.KickMiss, MawRules.StopScale, MawCameraLogic.FovDeg);
        }

        [Test]
        public void TheAutopilotsNumbersAreTheWebs()
        {
            Same("ai", MawAutopilot.CatchSp, MawAutopilot.Lead, MawAutopilot.GiveUp, MawAutopilot.Ignore, MawAutopilot.HoldMax, MawAutopilot.StrikeFrac, MawAutopilot.MaxUp, MawAutopilot.S0, MawAutopilot.S1, MawAutopilot.MinCh);
        }

        [Test]
        public void TheBodyIsTheWebsMaw()
        {
            var meta = MawFixtures.Load()["meta"]; var maw = MawFixtures.NewMaw();
            Assert.AreEqual(meta["ia"].AsInt, maw.ia, "the shoulders' piece");
            Assert.AreEqual(meta["legs"].AsInt, maw.body.legs.Length, "legs");
            Assert.AreEqual(meta["neckLen"].AsDouble, maw.neckLen, 1e-12, "the neck's length");
            Assert.AreEqual(meta["jaw"].AsDouble, maw.JawW, 1e-12, "the open jaw's half-width");
            Assert.AreEqual(meta["reachFull"].AsDouble, maw.ReachAt(1), 1e-12, "the reach at full charge");
            for (int i = 0; i < maw.rest0.Length; i++) Assert.AreEqual(meta["rest0"][i].AsDouble, maw.rest0[i], 1e-12, "rest length " + i);
            var c0 = meta["chunks0"]; for (int i = 0; i < maw.body.chunks.Length; i++) { Assert.AreEqual(c0[i][0].AsDouble, maw.body.chunks[i].p.x, 1e-12, "chunk x"); Assert.AreEqual(c0[i][1].AsDouble, maw.body.chunks[i].p.y, 1e-12, "chunk y"); Assert.AreEqual(c0[i][2].AsDouble, maw.body.chunks[i].p.z, 1e-12, "chunk z"); }
            // its top speed is the web's formula on the kit's legs, not the longer heavy ones
            double Lm = meta["Lm"].AsDouble; Assert.AreEqual(MawRules.SpeedK * Math.Pow(Lm / MawHeavy.Legs, MawRules.SpeedPow), maw.def.speed, 1e-12, "def.speed = 2.6 x Lm^0.6");
        }
    }
}
