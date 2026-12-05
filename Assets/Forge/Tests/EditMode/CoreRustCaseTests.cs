// The Rust engine's own unit tests for rng.rs and clock.rs, case for case.
using System;
using NUnit.Framework;

namespace Forge.Core.Tests
{
    public class CoreRustCaseTests
    {
        // ---- rng.rs ----

        [Test]
        public void SameSeedSameStream()
        {
            var a = new Rng(4242); var b = new Rng(4242);
            for (int i = 0; i < 1000; i++) Assert.AreEqual(BitConverter.DoubleToInt64Bits(a.Next()), BitConverter.DoubleToInt64Bits(b.Next()));
        }

        [Test]
        public void StaysInUnitRange()
        {
            var r = new Rng(7);
            for (int i = 0; i < 10000; i++) { double v = r.Next(); Assert.IsTrue(v >= 0.0 && v < 1.0, "draw " + i + " = " + v); }
        }

        [Test]
        public void ZeroSeedIsReplaced() => Assert.AreEqual(0x9e3779b9u, new Rng(0).State);

        [Test]
        public void IntIsInclusive()
        {
            var r = new Rng(1); bool lo = false, hi = false;
            for (int i = 0; i < 2000; i++) { int v = r.Int(2, 5); Assert.IsTrue(v >= 2 && v <= 5); lo |= v == 2; hi |= v == 5; }
            Assert.IsTrue(lo && hi);
        }

        [Test]
        public void SeedOfWordsIsFnv1a()
        {
            Assert.AreEqual(2166136261u, Rng.SeedOf(""));
            Assert.AreEqual(0xe40c292cu, Rng.SeedOf("a"));
        }

        // ---- clock.rs ----

        [Test]
        public void StepsAreWholeQuanta()
        {
            var c = new Clock(240, 12);
            double dt = c.Advance(1.0 / 60.0);
            Assert.Less(Math.Abs(dt * 240.0 - Math.Round(dt * 240.0)), 1e-9);
            Assert.AreEqual(1u, c.Steps);
        }

        [Test]
        public void TooShortAFrameWaits()
        {
            var c = new Clock(240, 12);
            Assert.AreEqual(0.0, c.Advance(0.001));
            Assert.AreEqual(0u, c.Steps);
            Assert.Greater(c.Advance(0.004), 0.0);
        }

        [Test]
        public void ABacklogIsDropped()
        {
            var c = new Clock(240, 12);
            Assert.AreEqual(12.0 / 240.0, c.Advance(5.0));
            Assert.AreEqual(0.0, c.Advance(0.0));
        }

        [Test]
        public void ScaleSlowsTheStep()
        {
            var c = new Clock(240, 12) { Scale = 0.5 };
            Assert.AreEqual(4.0 / 240.0 * 0.5, c.Fixed(4.0));
        }
    }
}
