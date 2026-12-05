// Forge.Core.Rng against the TypeScript core (src/core/rng.ts), bit for bit. The fixture is core-golden.json,
// written by Fixtures/~gen/golden.mts in Node; the Rust engine (engine/src/rng.rs) was checked against it too.
// Draws are kept as the u32 behind them (next() is u / 2^32 exactly), so the expected double is built here without
// parsing one: the comparison is of IEEE bits.
using System;
using NUnit.Framework;

namespace Forge.Core.Tests
{
    public class RngGoldenTests
    {
        static J G => J.Load("core-golden.json");
        static double FromU(J u) => u.L / 4294967296.0;
        static long Bits(double x) => BitConverter.DoubleToInt64Bits(x);

        [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(3)]
        public void First1000Draws(int k)
        {
            var g = G["next"][k];
            var r = new Rng(g["seed"].U);
            var u = g["u"];
            Assert.AreEqual(1000, u.Count);
            for (int i = 0; i < u.Count; i++)
            {
                double got = r.Next();
                if (Bits(got) != Bits(FromU(u[i])))
                    Assert.Fail("seed " + g["seed"].S + " draw " + i + ": got " + got.ToString("R") + ", want " + FromU(u[i]).ToString("R"));
            }
            Assert.AreEqual(g["stateAfter"].U, r.State, "state after 1000 draws");
        }

        [Test]
        public void Forks()
        {
            var fs = G["fork"];
            Assert.Greater(fs.Count, 0);
            for (int k = 0; k < fs.Count; k++)
            {
                var g = fs[k];
                var r = new Rng(g["seed"].U);
                for (int i = 0; i < g["draws"].I; i++) r.Next();
                var f = r.Fork(g["salt"].U);
                string at = "seed " + g["seed"].S + " salt " + g["salt"].S;
                Assert.AreEqual(g["state"].U, f.State, at + ": forked state");
                var first = g["first"];
                for (int i = 0; i < first.Count; i++)
                    Assert.AreEqual(Bits(FromU(first[i])), Bits(f.Next()), at + ": draw " + i);
            }
        }

        [Test]
        public void ForkLeavesTheParentAlone()
        {
            var a = new Rng(4242); var b = new Rng(4242);
            a.Fork(7); a.Fork(8);
            for (int i = 0; i < 16; i++) Assert.AreEqual(Bits(b.Next()), Bits(a.Next()));
        }

        [Test]
        public void SeedOfWords()
        {
            var ss = G["seedOf"];
            for (int k = 0; k < ss.Count; k++)
                Assert.AreEqual(ss[k]["seed"].U, Rng.SeedOf(ss[k]["words"].Str), "seedOf \"" + ss[k]["words"].Str + "\"");
        }

        [Test]
        public void RangeIntChance()
        {
            var g = G["draws"][0];
            var r = new Rng(g["seed"].U);
            var seq = g["seq"];
            for (int i = 0; i < seq.Count; i++)
            {
                var s = seq[i];
                switch (s["op"].Str)
                {
                    case "range": Assert.AreEqual(Bits(s["bits"].Bits), Bits(r.Range(s["a"].D, s["b"].D)), "range at " + i); break;
                    case "int": Assert.AreEqual(s["v"].I, r.Int(s["a"].I, s["b"].I), "int at " + i); break;
                    case "chance": Assert.AreEqual(s["v"].Bool, r.Chance(s["p"].D), "chance at " + i); break;
                    default: Assert.Fail("unknown op " + s["op"].Str); break;
                }
            }
        }
    }
}
