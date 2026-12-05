// Forge.Sim.Web against engine/src/web.rs and src/core/web.ts. web-golden.json: 628 cases (hand cases at the band's
// edges and at zero weights, then random bodies under two rule sets); ratio as IEEE bits, verdict, eats, fears and
// refusal. Rust wrote the cases; Node re-ran each through web.ts and found no difference before writing the file.
using System;
using Forge.Core.Tests;
using NUnit.Framework;

namespace Forge.Sim.Tests
{
    public class WebGoldenTests
    {
        static Body BodyOf(J x)
        {
            var b = Body.Of(x["kind"].I, x["length"].D);
            b.Weight = x["weight"].Bits;   // the hand cases set weights directly
            b.Plate = x["plate"].Bool; b.Claw = x["claw"].Bool; b.Jaw = x["jaw"].D;
            b.Sieve = x["sieve"].Bool; b.Schools = x["schools"].Bool; b.Hunts = x["hunts"].Bool;
            return b;
        }

        static WebRules RulesOf(J r) => new WebRules(r["band"][0].D, r["band"][1].D, r["plate"].D, r["claw"].D);

        [Test]
        public void AllCases()
        {
            var g = J.Load("web-golden.json");
            var rules = new[] { RulesOf(g["rules"][0]), RulesOf(g["rules"][1]) };
            Assert.AreEqual(WebRules.Default.BandLo, rules[0].BandLo);
            var cases = g["cases"];
            int bad = 0; string first = null;
            for (int i = 0; i < cases.Count; i++)
            {
                var c = cases[i];
                var a = BodyOf(c["a"]); var b = BodyOf(c["b"]); var r = rules[c["rules"].I];
                double got = Web.Ratio(a, b, r), want = c["ratio"].Bits;
                // 0/0 is NaN on every machine, but its sign bit differs between Intel (where the fixtures were made) and Apple Silicon
                bool ok = ((double.IsNaN(got) && double.IsNaN(want)) || BitConverter.DoubleToInt64Bits(got) == BitConverter.DoubleToInt64Bits(want))
                    && (int)Web.Verdict(a, b, r) == c["verdict"].I
                    && Web.Eats(a, b, r) == c["eats"].Bool
                    && Web.Fears(b, a, r) == c["fearsBA"].Bool
                    && Web.Refusal(a, b, r) == c["refusal"].Str;
                if (!ok) { bad++; if (first == null) first = "case " + i; }
            }
            Assert.AreEqual(0, bad, bad + " of " + cases.Count + " cases differ, first " + first);
        }

        // ---- web.rs's own unit tests ----

        static Body B(int kind, double length) => Body.Of(kind, length);
        static readonly WebRules W = WebRules.Default;

        [Test]
        public void TheBand()
        {
            var big = B(1, 2.2);
            Assert.IsTrue(Web.Eats(big, B(2, 1.0), W));
            Assert.IsFalse(Web.Eats(big, B(2, 2.0), W));
            Assert.AreEqual(Verdict.TooBig, Web.Verdict(big, B(2, 2.0), W));
            Assert.AreEqual(Verdict.TooSmall, Web.Verdict(B(1, 10.0), B(2, 1.0), W));
        }

        [Test]
        public void NothingEatsItsOwnKind() => Assert.AreEqual(Verdict.OwnKind, Web.Verdict(B(3, 3.0), B(3, 1.0), W));

        [Test]
        public void PlateCountsHeavier()
        {
            var hunter = B(1, 1.4); var prey = B(2, 1.0);
            Assert.IsTrue(Web.Eats(hunter, prey, W));
            prey.Plate = true;
            Assert.IsFalse(Web.Eats(hunter, prey, W));
        }

        [Test]
        public void ClawsAndJawTakeTheBetter()
        {
            var hunter = B(1, 1.1); var prey = B(2, 1.0);
            Assert.IsFalse(Web.Eats(hunter, prey, W));
            hunter.Claw = true;
            Assert.IsTrue(Web.Eats(hunter, prey, W));
            hunter.Jaw = 0.35;
            Assert.Less(Math.Abs(Web.Ratio(hunter, prey, W) - 1.331 / 0.35), 1e-9);
        }

        [Test]
        public void SievesAndSchoolsReachPastTheBand()
        {
            var whale = B(1, 10.0); var krill = B(2, 1.0);
            Assert.IsFalse(Web.Eats(whale, krill, W));
            whale.Sieve = true;
            Assert.IsTrue(Web.Eats(whale, krill, W));
            whale.Sieve = false; krill.Schools = true;
            Assert.IsTrue(Web.Eats(whale, krill, W));
        }

        [Test]
        public void FearFollowsTheWeb()
        {
            var hunter = B(1, 2.2); var prey = B(2, 1.0);
            Assert.IsFalse(Web.Fears(prey, hunter, W));
            hunter.Hunts = true;
            Assert.IsTrue(Web.Fears(prey, hunter, W));
            Assert.IsFalse(Web.Fears(hunter, prey, W));
        }

        [Test]
        public void RefusalWords()
        {
            Assert.AreEqual("", Web.Refusal(B(1, 2.2), B(2, 1.0), W));
            Assert.AreEqual("own kind", Web.Refusal(B(1, 2.2), B(1, 1.0), W));
            Assert.AreEqual("too big", Web.Refusal(B(1, 1.0), B(2, 1.0), W));
            Assert.AreEqual("too small", Web.Refusal(B(1, 10.0), B(2, 1.0), W));
        }
    }
}
