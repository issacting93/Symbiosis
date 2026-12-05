// The physics body against the web's own (packages/motion/creature-body.js run in Node by Tests/Tools~/generate-fixtures.mjs; see the Motion
// README): six bodies, 600 frames each, a scripted path with changes of speed and gait, a shove, a drop, and whatever else the
// body can do (running on the gait clock, swimming, flying, a hand on it, a teleport, climbing a tower).
//
//   quad          the kit quad mech: four legs under one rigid piece (three chunks); it runs (the cat's lope, then bound)
//   centiwyrm     the Pearl-chasing Centiwyrm: eight legs on a spine of seven pieces; ripple and wave gaits; swims and comes out
//   leech         the Studded Leech: no legs, ten pieces; slithers, swims, is carried by a hand
//   pincer_climb  the Pincer Crawler, a climber: walks to a tower and up it over a ledge, with a wall in the world too
//   syn_walker    a made-up jointed walker: a four-bone leg (FABRIK), a knee pole, a carried spine, uneven frame times, a teleport
//   syn_winged    a made-up rigid body with two pairs of wings: walks, flies over a ceiling, lands
//
// Every frame recorded (each tenth) is compared: every chunk's position, last position, normal, forward, distance, support and
// grip; every foot, its planted and stepping flags and step state; the heading, pace, wave phase, slopes; and the whole
// skeleton (piece frames, chunks, every joint, hinge planes, feel).
//
// Tolerance: 1e-9 over the whole run for every number; flags must be equal. On the machine the fixtures were made on the port
// agrees far more closely than that (see the Motion README for the measured numbers). The margin is for another machine's
// sin / cos / atan2 / acos / exp / pow rounding a last bit differently, which a body carries forward through its substeps.
using NUnit.Framework;

namespace Forge.Motion.Tests
{
    public class CreatureBodyGoldenTests
    {
        /// <summary>Every number of every recorded frame, over the whole run.</summary>
        public const double Tol = 1e-9;
        /// <summary>Over the first 60 frames (one second), where nothing has had time to grow: tighter.</summary>
        public const double TolShort = 1e-11;

        [TestCase("quad")]
        [TestCase("centiwyrm")]
        [TestCase("leech")]
        [TestCase("pincer_climb")]
        [TestCase("syn_walker")]
        [TestCase("syn_winged")]
        public void BodyMatchesTheWeb(string name)
        {
            var c = BodyGolden.Run(name, false);
            Assert.IsTrue(c.flagsBad == 0, c.Summary(name));
            Assert.IsTrue(c.max <= Tol, c.Summary(name));
        }

        [TestCase("quad")]
        [TestCase("centiwyrm")]
        [TestCase("leech")]
        [TestCase("pincer_climb")]
        [TestCase("syn_walker")]
        [TestCase("syn_winged")]
        public void BodyMatchesTheWebOverTheFirstSecond(string name)
        {
            var c = BodyGolden.Run(name, false, 60);
            Assert.IsTrue(c.flagsBad == 0, c.Summary(name));
            Assert.IsTrue(c.max <= TolShort, c.Summary(name));
        }

        /// <summary>End to end: the def stood up by the C# SpeciesRig from the kit's outlines, then the same run.</summary>
        [TestCase("quad")]
        [TestCase("centiwyrm")]
        [TestCase("leech")]
        [TestCase("pincer_climb")]
        public void BodyFromTheCSharpRigMatchesTheWeb(string name)
        {
            var c = BodyGolden.Run(name, true);
            Assert.IsTrue(c.flagsBad == 0, c.Summary(name));
            Assert.IsTrue(c.max <= Tol, c.Summary(name));
        }

        /// <summary>The fixtures did what they say: the runner ran, the climber climbed, the swimmers swam (read from what the web recorded).</summary>
        [Test]
        public void TheFixturesCoverWhatTheyClaim()
        {
            Assert.IsTrue(MotionFixtures.Load("body_quad.json")["info"]["ranSteps"].AsInt > 100, "the quad ran");
            Assert.IsTrue(MotionFixtures.Load("body_pincer_climb.json")["info"]["clingMax"].AsDouble > 0.9, "the pincer was on a wall");
            Assert.IsTrue(MotionFixtures.Load("body_pincer_climb.json")["info"]["head"][1].AsDouble > 3, "the pincer climbed");
            Assert.IsTrue(MotionFixtures.Load("body_centiwyrm.json")["info"]["swumSteps"].AsInt > 100, "the centiwyrm swam");
            Assert.IsTrue(MotionFixtures.Load("body_leech.json")["info"]["swumSteps"].AsInt > 100, "the leech swam");
            foreach (var n in new[] { "quad", "centiwyrm", "leech", "pincer_climb", "syn_walker", "syn_winged" })
                Assert.IsTrue(MotionFixtures.Load("body_" + n + ".json")["info"]["check"].Count == 0, n + ": the web's skeleton was sound");
        }
    }
}
