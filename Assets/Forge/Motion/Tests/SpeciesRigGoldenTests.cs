// SpeciesRig against the web's (Fixtures/species_rig.json): every plan in PLANS stood up from the kit's own outlines, and the
// quad mech both ways. Compared: every piece (height, gap, origin, front and back cuts), which parts ride which piece, every
// leg (angle, length, bone shares, reach, hip), every wing (mount, rest, length, beat), and the def's own numbers.
// Within 1e-12: it is arithmetic on the sheet's numbers except one pow (the speed) and the hips' square roots.
using NUnit.Framework;
using Forge.Core;
using Forge.Motion;

namespace Forge.Motion.Tests
{
    public class SpeciesRigGoldenTests
    {
        public const double Tol = 1e-12;

        static void Arr(Compare cmp, JsonNode want, double[] got, string at)
        {
            cmp.Int(want.Count, got == null ? -1 : got.Length, at + " length");
            if (got != null) for (int i = 0; i < got.Length && i < want.Count; i++) cmp.Num(want[i].AsDouble, got[i], at + "[" + i + "]");
        }

        static void SameDef(Compare cmp, JsonNode want, WalkerDef got, string name)
        {
            cmp.Num(want["speed"].AsDouble, got.speed, name + " speed"); cmp.Num(want["stride"].AsDouble, got.stride, name + " stride"); cmp.Num(want["lift"].AsDouble, got.lift, name + " lift");
            cmp.Num(want["turn"].AsDouble, got.turn, name + " turn"); cmp.Num(want["Lm"].AsDouble, got.Lm, name + " Lm");
            if (want.Has("bob")) cmp.Num(want["bob"].AsDouble, got.bob, name + " bob");
            cmp.Flag(want["climb"].AsBool, got.climb, name + " climb"); cmp.Flag(want["smooth"].AsBool, got.smooth, name + " smooth"); cmp.Flag(want["frame"].AsBool, got.frame, name + " frame");
            if (want.Has("flatLimbs")) cmp.Flag(want["flatLimbs"].AsBool, got.flatLimbs, name + " flatLimbs");
            cmp.Flag(want["float"].Kind == JsonKind.Object, got.floatDef != null, name + " float");
            if (want["float"].Kind == JsonKind.Object && got.floatDef != null)
            {
                var f = want["float"]; var g = got.floatDef;
                Opt(cmp, f["rise"], g.rise, name + " float.rise"); Opt(cmp, f["fold"], g.fold, name + " float.fold"); Opt(cmp, f["lag"], g.lag, name + " float.lag"); Opt(cmp, f["at"], g.at, name + " float.at");
                var w = f["swim"]; var s = g.swim ?? new WalkerSwim();
                Opt(cmp, w["waves"], s.waves, name + " swim.waves"); Opt(cmp, w["amp"], s.amp, name + " swim.amp"); Opt(cmp, w["ampPow"], s.ampPow, name + " swim.ampPow"); Opt(cmp, w["bend"], s.bend, name + " swim.bend"); Opt(cmp, w["speed"], s.speed, name + " swim.speed");
            }
            cmp.Int(want["segs"].Count, got.segs.Count, name + " seg count");
            for (int i = 0; i < got.segs.Count && i < want["segs"].Count; i++)
            {
                var w = want["segs"][i]; var g = got.segs[i]; string at = name + " seg " + i;
                cmp.Num(w["h"].AsDouble, g.h, at + " h"); cmp.Num(w["gap"].AsDouble, g.gap, at + " gap");
                if (w.Has("cy")) cmp.Num(w["cy"].AsDouble, g.cy, at + " cy");
                Opt(cmp, w["zF"], g.zF, at + " zF"); Opt(cmp, w["zB"], g.zB, at + " zB");
                cmp.Int(w["parts"].Count, g.parts.Count, at + " part count");
                for (int k = 0; k < g.parts.Count && k < w["parts"].Count; k++)
                {
                    var wp = w["parts"][k]; var gp = g.parts[k]; string pa = at + " part " + k;
                    cmp.Flag(true, wp["id"].AsString == gp.id || !wp.Has("id"), pa + " id (" + wp["id"].AsString + " / " + gp.id + ")");
                    cmp.Num(wp["cx"].AsDouble, gp.cx, pa + " cx"); cmp.Num(wp["cy"].AsDouble, gp.cy, pa + " cy"); cmp.Num(wp["k"].AsDouble, gp.k, pa + " k"); cmp.Flag(wp["mirror"].AsBool, gp.mirror, pa + " mirror");
                    cmp.Num(wp["y"].AsDouble, gp.y, pa + " y"); cmp.Num(wp["z"].AsDouble, gp.z, pa + " z");
                }
                cmp.Int(w["legs"].Count, g.legs.Count, at + " leg count");
                for (int k = 0; k < g.legs.Count && k < w["legs"].Count; k++)
                {
                    var wl = w["legs"][k]; var gl = g.legs[k]; string la = at + " leg " + k;
                    cmp.Num(wl["ang"].AsDouble, gl.ang, la + " ang"); cmp.Num(wl["len"].AsDouble, gl.len, la + " len"); cmp.Num(wl["reach"].AsDouble, gl.reach, la + " reach");
                    Arr(cmp, wl["fracs"], gl.fracs, la + " fracs"); Arr(cmp, wl["hip"], gl.hip, la + " hip");
                }
                cmp.Int(w["arms"].Count, g.arms.Count, at + " arm count");
                for (int k = 0; k < g.arms.Count && k < w["arms"].Count; k++)
                {
                    var wa = w["arms"][k]; var ga = g.arms[k]; string aa = at + " arm " + k;
                    cmp.Flag(true, wa["art"].AsString == ga.art, aa + " art"); cmp.Num(wa["len"].AsDouble, ga.len, aa + " len");
                    Arr(cmp, wa["fracs"], ga.fracs, aa + " fracs"); Arr(cmp, wa["mount"], ga.mount, aa + " mount"); Arr(cmp, wa["rest"], ga.rest, aa + " rest");
                    var wf = wa["flap"]; var gf = ga.flap; cmp.Flag(wf.Kind == JsonKind.Object, gf != null, aa + " flap");
                    if (gf != null) { cmp.Num(wf["rate"].AsDouble, gf.rate, aa + " rate"); cmp.Num(wf["phase"].AsDouble, gf.phase, aa + " phase"); Opt(cmp, wf["ground"], gf.ground, aa + " ground"); Arr(cmp, wf["amps"], gf.amps, aa + " amps"); Arr(cmp, wf["lags"], gf.lags, aa + " lags"); }
                }
            }
        }

        static void Opt(Compare cmp, JsonNode want, double? got, string at)
        {
            cmp.Flag(want.Kind == JsonKind.Number, got.HasValue, at + " given");
            if (want.Kind == JsonKind.Number && got.HasValue) cmp.Num(want.AsDouble, got.Value, at);
        }

        [TestCase("puffer")]
        [TestCase("strider")]
        [TestCase("pincer")]
        [TestCase("centiwyrm")]
        [TestCase("leech")]
        [TestCase("wisp")]
        [TestCase("koi")]
        [TestCase("serpent")]
        [TestCase("jelly")]
        [TestCase("manta")]
        [TestCase("lancer")]
        public void PlanStandsUpAsOnTheWeb(string key)
        {
            var fx = MotionFixtures.Load("species_rig.json")["plans"][key];
            var rig = SpeciesRig.Def(SpeciesRig.Plans()[key], MotionFixtures.RigParts());
            var cmp = new Compare();
            SameDef(cmp, fx["def"], rig.def, key);
            cmp.Num(fx["k"].AsDouble, rig.k, key + " k");
            foreach (var l in fx["lifts"].Items) cmp.Num(l[2].AsDouble, rig.Lift(l[0].AsDouble, l[1].AsDouble), key + " lift(" + l[0].AsDouble + ", " + l[1].AsDouble + ")");
            for (int i = 0; i < rig.def.segs.Count && i < fx["partIds"].Count; i++)
                for (int k = 0; k < rig.def.segs[i].parts.Count && k < fx["partIds"][i].Count; k++)
                    cmp.Flag(true, fx["partIds"][i][k].AsString == rig.def.segs[i].parts[k].id + (rig.def.segs[i].parts[k].mirror ? "*" : ""), key + " seg " + i + " part " + k + " is " + fx["partIds"][i][k].AsString);
            Assert.IsTrue(cmp.flagsBad == 0 && cmp.max <= Tol, cmp.Summary(key));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void QuadStandsUpAsOnTheWeb(bool segmented)
        {
            var fx = MotionFixtures.Load("species_rig.json")["quad"][segmented ? "segmented" : "plain"];
            var cmp = new Compare();
            SameDef(cmp, fx, SpeciesRig.Quad(MotionFixtures.RigParts(), segmented), "quad");
            Assert.IsTrue(cmp.flagsBad == 0 && cmp.max <= Tol, cmp.Summary("quad " + (segmented ? "segmented" : "plain")));
        }
    }
}
