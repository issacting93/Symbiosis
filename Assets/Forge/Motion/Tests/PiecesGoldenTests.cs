// The small pieces on their own, against the web's (Fixtures/pieces.json): IK, the gait rules and clock, the surface
// (ground, towers, walls, and worlds of them), and the skeleton's helpers.
// IK and the surface use acos, cos, sin and exp: compared within 1e-12 (their inputs are of order 1). The gait clock is
// arithmetic only: within 1e-15.
using System;
using NUnit.Framework;
using Forge.Core;
using Forge.Motion;

namespace Forge.Motion.Tests
{
    public class PiecesGoldenTests
    {
        static V3 V(JsonNode n) { return new V3(n[0].AsDouble, n[1].AsDouble, n[2].AsDouble); }

        [Test]
        public void TwoBoneMatches()
        {
            var cmp = new Compare(); int i = 0;
            foreach (var c in MotionFixtures.Load("pieces.json")["ik"]["two"].Items)
            {
                V3 knee, end; IK.TwoBone(V(c["root"]), V(c["target"]), c["l1"].AsDouble, c["l2"].AsDouble, V(c["pole"]), out knee, out end);
                cmp.Nums(c["knee"], 0, knee, "two " + i + " knee"); cmp.Nums(c["end"], 0, end, "two " + i + " end"); i++;
            }
            Assert.IsTrue(i == 60 && cmp.flagsBad == 0 && cmp.max <= 1e-12, cmp.Summary("twoBone"));
        }

        [Test]
        public void FabrikMatches()
        {
            var cmp = new Compare(); int i = 0;
            foreach (var c in MotionFixtures.Load("pieces.json")["ik"]["fab"].Items)
            {
                var lens = WalkerDefJson.Nums(c["lens"]); int n = lens.Length; var J = new V3[n + 3];   // offset by 1 into a longer array, as a body's flat joints are
                for (int k = 0; k <= n; k++) J[k + 1] = new V3(c["J0"][k * 3].AsDouble, c["J0"][k * 3 + 1].AsDouble, c["J0"][k * 3 + 2].AsDouble);
                for (int rep = 0; rep < c["out"].Count; rep++)
                {
                    IK.Fabrik(J, 1, lens, 0, n, V(c["root"]), V(c["target"]), V(c["pole"]), c["bias"].AsDouble);
                    for (int k = 0; k <= n; k++) cmp.Nums(c["out"][rep], k, J[k + 1], "fabrik " + i + " rep " + rep + " joint " + k);
                }
                i++;
            }
            Assert.IsTrue(i == 40 && cmp.flagsBad == 0 && cmp.max <= 1e-12, cmp.Summary("fabrik"));
        }

        [Test]
        public void GaitClockMatches()
        {
            var g = MotionFixtures.Load("pieces.json")["gaits"]; var cmp = new Compare(); int n = 0;
            foreach (var c in g["swing"].Items)
            {
                var set = Gaits.ByName(c[0].AsString); RunGait gt = c[1].AsString == "slow" ? set.slow : set.fast;
                cmp.Num(c[6].AsDouble, Gaits.Swing(ref gt, c[5].AsDouble, c[3].AsInt, c[4].AsInt, c[2].AsInt), "swing " + c[0].AsString + "." + c[1].AsString + " rows " + c[2].AsInt + " row " + c[3].AsInt + " side " + c[4].AsInt + " phase " + c[5].AsDouble);
                n++;
            }
            foreach (var c in g["pick"].Items) cmp.Int(c[2].AsInt, Gaits.Pick(Gaits.ByName(c[0].AsString), c[1].AsDouble), "pick " + c[0].AsString + " " + c[1].AsDouble);
            foreach (var name in new[] { "horse", "cat", "strider" })
            {
                var s = g["sets"][name]; var set = Gaits.ByName(name);
                cmp.Num(s["walkBelow"].AsDouble, set.walkBelow, name); cmp.Num(s["fastAbove"].AsDouble, set.fastAbove, name); cmp.Num(s["slowAt"].AsDouble, set.slowAt, name); cmp.Num(s["fastAt"].AsDouble, set.fastAt, name);
                for (int w = 0; w < 2; w++)
                {
                    var j = s[w == 0 ? "slow" : "fast"]; RunGait gt = w == 0 ? set.slow : set.fast;
                    cmp.Flag(true, j["name"].AsString == gt.name, name + " gait name");
                    cmp.Num(j["duty"].AsDouble, gt.duty, name); cmp.Num(j["reach"].AsDouble, gt.reach, name); cmp.Num(j["lift"].AsDouble, gt.lift, name);
                    cmp.Num(j["bounce"].AsDouble, gt.bounce, name); cmp.Num(j["rock"].AsDouble, gt.rock, name); cmp.Int(j["beats"].AsInt, gt.beats, name + " beats");
                }
            }
            Assert.IsTrue(Gaits.Auto(2) == Gaits.Horse && Gaits.Auto(3) == Gaits.Strider && Gaits.Auto(4) == Gaits.Strider && Gaits.Auto(5) == null && Gaits.Auto(1) == null, "Gaits.Auto");
            Assert.IsTrue(n > 600 && cmp.flagsBad == 0 && cmp.max <= 1e-15, cmp.Summary("gait clock"));
        }

        [Test]
        public void MayStepMatches()
        {
            var cmp = new Compare(); int n = 0;
            foreach (var c in MotionFixtures.Load("pieces.json")["gaits"]["may"].Items)
            {
                var legs = new Leg[c["legs"].Count];
                for (int l = 0; l < legs.Length; l++) legs[l] = new Leg { i = c["legs"][l][0].AsInt, side = c["legs"][l][1].AsInt, group = c["legs"][l][2].AsInt, stepping = c["legs"][l][3].AsInt != 0 };
                var gait = Gaits.StepGaitOf(c["gait"].AsString);
                for (int l = 0; l < legs.Length; l++) { cmp.Flag(c["out"][l].AsInt != 0, Gaits.MayStep(gait, l, legs, legs.Length), "mayStep " + c["gait"].AsString + " case " + n + " leg " + l); }
                n++;
            }
            Assert.IsTrue(n == 400 && cmp.flagsBad == 0, cmp.Summary("mayStep"));
        }

        [TestCase("world")]
        [TestCase("ground")]
        [TestCase("tower")]
        [TestCase("wall")]
        [TestCase("groundOnly")]
        [TestCase("soft")]
        public void SurfaceMatches(string which)
        {
            var s = MotionFixtures.Load("pieces.json")["surface"];
            var H = MotionFixtures.Ground(s["ground"]); var towers = MotionFixtures.Towers(s["towers"]); var walls = MotionFixtures.Walls(s["walls"]);
            Surface W;
            switch (which)
            {
                case "world": W = Surface.World(H, towers, walls); break;
                case "ground": W = Surface.Heightfield(H); break;
                case "tower": W = Surface.Tower(towers[1]); break;
                case "wall": W = Surface.Wall(walls[0]); break;
                case "groundOnly": W = Surface.World(H, towers, walls).GroundOnly(); break;
                default: W = Surface.World(H, towers, walls, s["soft"]["soft"].AsDouble, s["soft"]["cull"].AsDouble); break;
            }
            var cmp = new Compare(); var pts = s["pts"]; var want = s["out"][which];
            for (int i = 0; i < pts.Count; i++)
            {
                double x = pts[i][0].AsDouble, y = pts[i][1].AsDouble, z = pts[i][2].AsDouble; SurfaceSample o; V3 p;
                W.Sample(x, y, z, out o); W.Project(x, y, z, out p);
                string at = which + " point " + i + " (" + x + ", " + y + ", " + z + ")";
                cmp.Num(BodyGolden.NumNode(want[i][0]).AsDouble, o.d, at + " d"); cmp.Num(want[i][1].AsDouble, o.nx, at + " nx"); cmp.Num(want[i][2].AsDouble, o.ny, at + " ny"); cmp.Num(want[i][3].AsDouble, o.nz, at + " nz");
                cmp.Num(want[i][4].AsDouble, p.x, at + " project.x"); cmp.Num(want[i][5].AsDouble, p.y, at + " project.y"); cmp.Num(want[i][6].AsDouble, p.z, at + " project.z");
            }
            Assert.IsTrue(pts.Count > 400 && cmp.flagsBad == 0 && cmp.max <= 1e-12, cmp.Summary("surface " + which));
        }

        [Test]
        public void SkeletonHelpersMatch()
        {
            var j = MotionFixtures.Load("pieces.json")["skel"];
            var sk = Skeleton.Create(2, 3, new[] { new LimbSpec { kind = LimbKind.Leg, seg = 0, side = 1, i = 0, src = 0, bones = 3 }, new LimbSpec { kind = LimbKind.Wing, seg = 1, side = -1, i = 1, src = 2, bones = 2 } });
            Assert.IsTrue(sk.v == 1 && sk.joints.Length == 7 && sk.limbs[1].jointStart == 4 && sk.limbs[1].jointCount == 3 && sk.chunks[0].r == 0.1 && sk.feel.grip == 1, "Skeleton.Create");
            sk.segs[1].o = new V3(1, 2, 3); sk.segs[1].x = new V3(0, 0, -1); sk.segs[1].y = new V3(0, 1, 0); sk.segs[1].z = new V3(1, 0, 0);
            var m = new double[16]; Skeleton.Matrix(ref sk.segs[1], m); var cmp = new Compare();
            for (int i = 0; i < 16; i++) cmp.Num(j["matrix"][i].AsDouble, m[i], "matrix " + i);
            cmp.Nums(j["toWorld"], 0, Skeleton.ToWorld(ref sk.segs[1], 0.3, -0.2, 0.7), "toWorld");
            Assert.IsTrue(cmp.max == 0, cmp.Summary("skeleton"));
            Same(j["check0"], sk.Check(), "sound");
            sk.segs[1].x = new V3(0, 0.2, -1); Same(j["check1"], sk.Check(), "bent axis");
            sk.chunks[2].r = 0; sk.joints[sk.limbs[1].jointStart + 1].x = double.NaN; sk.v = 2; Same(j["check2"], sk.Check(), "broken");
        }

        static void Same(JsonNode want, System.Collections.Generic.List<string> got, string what)
        {
            Assert.IsTrue(want.Count == got.Count, what + ": " + want.Count + " problems on the web, " + got.Count + " here (" + string.Join("; ", got.ToArray()) + ")");
            for (int i = 0; i < got.Count; i++) Assert.IsTrue(want[i].AsString == got[i], what + ": want '" + want[i].AsString + "' got '" + got[i] + "'");
        }
    }
}
