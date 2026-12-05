// Forge.Core.Clock against the TypeScript core (src/core/clock.ts): each step's dt, the running T and the step
// count, compared as IEEE bits. Three clocks (240/12, 60/4, 1000/50), 300 steps each, with Fixed steps mixed in
// and Scale set to 0.5 at step 100 and back to 1 at step 200 (as golden.mts does).
using System;
using NUnit.Framework;

namespace Forge.Core.Tests
{
    public class ClockGoldenTests
    {
        static J G => J.Load("core-golden.json");
        static long Bits(double x) => BitConverter.DoubleToInt64Bits(x);

        [TestCase(0)] [TestCase(1)] [TestCase(2)]
        public void Sequence(int k)
        {
            var g = G["clock"][k];
            var c = new Clock(g["quanta"].D, g["maxQ"].D);
            var steps = g["steps"];
            for (int i = 0; i < steps.Count; i++)
            {
                if (i == 100) c.Scale = 0.5;
                if (i == 200) c.Scale = 1.0;
                var s = steps[i];
                double dt = s["op"].Str == "fixed" ? c.Fixed(s["n"].D) : c.Advance(s["wallBits"].Bits);
                string at = "clock " + k + " step " + i + " (" + s["op"].Str + ")";
                Assert.AreEqual(Bits(s["dt"].Bits), Bits(dt), at + ": dt " + dt.ToString("R") + " want " + s["dt"].Bits.ToString("R"));
                Assert.AreEqual(Bits(s["t"].Bits), Bits(c.T), at + ": T");
                Assert.AreEqual(s["steps"].U, c.Steps, at + ": Steps");
            }
        }
    }
}
