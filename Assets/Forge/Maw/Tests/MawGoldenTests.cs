// The port against the web: every run of the fixture is played through Forge.Maw.Logic, frame for frame, and every recorded number compared.
using System;
using System.Collections.Generic;
using Forge.Core;
using Forge.Motion;
using NUnit.Framework;

namespace Forge.Maw.Tests
{
    public class MawGoldenTests
    {
        /// <summary>Numbers within this of the web's, over a whole run (up to 9 seconds).</summary>
        public const double Tol = 1e-9;
        /// <summary>... and within this over the first second, where a last bit of libm has had little time to grow.</summary>
        public const double TolFirst = 1e-11;

        public struct Result { public double worst, worstFirst; public int frames, numbers; public string where; }

        static readonly string[] NUM = { "charge", "ext", "mouth open", "cool", "st", "hsp", "surge", "bendSide", "hdir.x", "hdir.z", "mouth.x", "mouth.y", "mouth.z",
            "view.x", "view.z", "view.y", "view.velX", "view.velZ", "view.len", "view.wall", "aim.x", "aim.z", "head.x", "head.y", "head.z", "shoulders.x", "shoulders.y", "shoulders.z", "tail.x", "tail.y", "tail.z",
            "reachMax", "strikeTo.x", "strikeTo.y", "strikeTo.z", "wph", "Rmax", "neckLen" };

        public static Result Play(string name, bool assert = true)
        {
            var run = MawFixtures.Run(name); var maw = MawFixtures.NewMaw(); var F = MawFixtures.Dummies(run); maw.field = F;
            var script = MawFixtures.Script(run); double dt = run["dt"].AsDouble; var frames = run["frames"];
            var res = new Result { where = "" }; MawView v; var num = new double[NUM.Length];
            Assert.AreEqual(script.Count, frames.Count, name + ": frames in the script and the record");
            for (int f = 0; f < script.Count; f++)
            {
                MawFixtures.Frame(maw, F, script[f], dt);
                var fr = frames[f]; var s = fr["s"]; var nn = fr["n"];
                // states and creatures, exactly
                int[] mine = { (int)maw.state, maw.lockQ, maw.hasLockAt && maw.lockQ >= 0 && maw.lockAt.hit ? 1 : 0, maw.target, maw.held, maw.fxN, FxOf(maw.fx), maw.refuseQ, maw.nearOut, maw.meals, maw.xp, maw.lvls, maw.owed };
                string[] what = { "state", "lock", "lock hits", "target", "held", "fx n", "fx kind", "refused", "near but out", "meals", "xp", "levels", "owed" };
                for (int i = 0; i < mine.Length; i++)
                    if (s[i].AsInt != mine[i]) { string msg = name + " frame " + f + ": " + what[i] + " is " + mine[i] + ", the web's " + s[i].AsInt; if (assert) Assert.Fail(msg); res.where = msg; res.worst = double.PositiveInfinity; return res; }
                // numbers, within the tolerance
                maw.View(out v); V3 mo = maw.MouthAt(); var C = maw.body.chunks; int N = C.Length; V3 hp = maw.body.skel.chunks[0].p, sh = C[maw.ia].p, tl = C[N - 1].p;
                int k = 0;
                num[k++] = maw.charge; num[k++] = maw.ext; num[k++] = maw.m; num[k++] = Math.Max(0, maw.cool); num[k++] = maw.st; num[k++] = maw.hsp; num[k++] = maw.surge; num[k++] = maw.bendSide;
                num[k++] = maw.body.hdir.x; num[k++] = maw.body.hdir.z; num[k++] = mo.x; num[k++] = mo.y; num[k++] = mo.z;
                num[k++] = v.x; num[k++] = v.z; num[k++] = v.y; num[k++] = v.velX; num[k++] = v.velZ; num[k++] = v.len; num[k++] = v.wall; num[k++] = v.aimX; num[k++] = v.aimZ;
                num[k++] = hp.x; num[k++] = hp.y; num[k++] = hp.z; num[k++] = sh.x; num[k++] = sh.y; num[k++] = sh.z; num[k++] = tl.x; num[k++] = tl.y; num[k++] = tl.z;
                num[k++] = maw.reachMax; num[k++] = maw.hasStrikeTo ? maw.strikeTo.x : 0; num[k++] = maw.hasStrikeTo ? maw.strikeTo.y : 0; num[k++] = maw.hasStrikeTo ? maw.strikeTo.z : 0; num[k++] = maw.wph; num[k++] = maw.Rmax; num[k++] = maw.neckLen;
                bool first = (f + 1) * dt <= 1.0;
                for (int i = 0; i < k; i++) Cmp(ref res, nn[i].AsDouble, num[i], first, name, f, NUM[i], assert);
                if (fr.Has("c"))
                {
                    var c = fr["c"]; for (int i = 0; i < N; i++) { Cmp(ref res, c[i * 3].AsDouble, C[i].p.x, first, name, f, "chunk " + i + " x", assert); Cmp(ref res, c[i * 3 + 1].AsDouble, C[i].p.y, first, name, f, "chunk " + i + " y", assert); Cmp(ref res, c[i * 3 + 2].AsDouble, C[i].p.z, first, name, f, "chunk " + i + " z", assert); }
                    var g = fr["g"]; var sg = maw.body.skel.segs[0]; double[] gm = { sg.o.x, sg.o.y, sg.o.z, sg.x.x, sg.x.y, sg.x.z, sg.y.x, sg.y.y, sg.y.z, sg.z.x, sg.z.y, sg.z.z };
                    for (int i = 0; i < 12; i++) Cmp(ref res, g[i].AsDouble, gm[i], first, name, f, "head frame " + i, assert);
                    var ft = fr["f"]; for (int l = 0; l < maw.body.legs.Length; l++) if ((ft[l].AsInt != 0) != maw.body.legs[l].stepping) { string msg = name + " frame " + f + ": leg " + l + " stepping differs"; if (assert) Assert.Fail(msg); res.where = msg; res.worst = double.PositiveInfinity; return res; }
                    var pr = fr["p"]; for (int q = 0; q < F.Count; q++) { V3 p = F.Point(q, 0); Cmp(ref res, pr[q][0].AsDouble, p.x, first, name, f, "prey " + q + " x", assert); Cmp(ref res, pr[q][1].AsDouble, p.z, first, name, f, "prey " + q + " z", assert); Cmp(ref res, pr[q][2].AsDouble, p.y, first, name, f, "prey " + q + " y", assert); if ((pr[q][3].AsInt != 0) == F.Alive(q)) { if (assert) Assert.Fail(name + " frame " + f + ": prey " + q + " alive differs"); } }
                }
                res.frames++;
            }
            return res;
        }

        static int FxOf(MawFx fx) { return fx == MawFx.Hit ? 1 : fx == MawFx.Miss ? 2 : fx == MawFx.Stung ? 3 : 0; }

        static void Cmp(ref Result r, double web, double mine, bool first, string name, int f, string what, bool assert)
        {
            Assert.IsFalse(double.IsNaN(mine) || double.IsInfinity(mine), name + " frame " + f + ": " + what + " is not a number");
            double d = Math.Abs(web - mine); r.numbers++;
            if (d > r.worst) { r.worst = d; r.where = name + " frame " + f + " " + what; }
            if (first && d > r.worstFirst) r.worstFirst = d;
            if (assert && d > (first ? TolFirst : Tol)) Assert.Fail(name + " frame " + f + ": " + what + " is " + mine.ToString("R") + ", the web's " + web.ToString("R") + " (off by " + d.ToString("E2") + ")");
        }

        [Test] public void Walk_TurnAtOnce_TurnAbout_LetGo() { Play("walk"); }
        [Test] public void Stop_ALongWalkThenLetGo() { Play("stop"); }
        [Test] public void Hit_CoilStrikeHoldStruggleChew() { Play("hit"); }
        [Test] public void Miss_IntoTheAir_AndTheCooldown() { Play("miss"); }
        [Test] public void Far_OutOfReach_AndATapTooShort() { Play("far"); }
        [Test] public void Stick_TheLockKeepsToTheOneItHas() { Play("stick"); }
        [Test] public void Moving_LeadAndHoming() { Play("moving"); }
        [Test] public void Gulp_SwallowedAtOnce() { Play("gulp"); }
        [Test] public void Big_TooBigForTheMouthIsRefused() { Play("big"); }
        [Test] public void Side_CoiledItTurnsToFaceTheAim() { Play("side"); }
        [Test] public void WalkIn_ThenStrike() { Play("walk-in"); }
    }
}
