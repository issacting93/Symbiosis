// EditMode tests: the C# bake against the web bake's golden fixtures (Tests/Fixtures, written by running part-solid.js and skin-leg.js
// in Node), plus invariants of the MeshData conversion and the optional bake steps.
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace Forge.Kit.Bake.Tests
{
    public class PartSolidGoldenTests
    {
        static IEnumerable<string> PartSolidCases() { foreach (var f in GoldenFixtures.PartSolidFixtures()) yield return Path.GetFileName(f); }
        static IEnumerable<string> SkinLegCases() { foreach (var f in GoldenFixtures.SkinLegFixtures()) yield return Path.GetFileName(f); }

        [Test]
        public void FixturesArePresent()
        {
            Assert.That(GoldenFixtures.PartSolidFixtures().Length, Is.GreaterThanOrEqualTo(3), "fixtures in " + GoldenFixtures.FixtureDir);
            Assert.That(GoldenFixtures.SkinLegFixtures().Length, Is.GreaterThanOrEqualTo(1));
        }

        [TestCaseSource(nameof(PartSolidCases))]
        public void PartSolidMatchesWeb(string file)
        {
            var r = GoldenFixtures.CheckPartSolid(Path.Combine(GoldenFixtures.FixtureDir, file));
            Assert.That(r.failures, Is.Empty, r.Summary());
        }

        [TestCaseSource(nameof(SkinLegCases))]
        public void SkinLegMatchesWeb(string file)
        {
            var r = GoldenFixtures.CheckSkinLeg(Path.Combine(GoldenFixtures.FixtureDir, file));
            Assert.That(r.failures, Is.Empty, r.Summary());
        }
    }

    public class BakeStepTests
    {
        static PartDrawing Fixture(string name, out SolidOptions opts)
        {
            var fx = MiniJson.Parse(File.ReadAllText(Path.Combine(GoldenFixtures.FixtureDir, name)));
            opts = GoldenFixtures.OptionsOf(fx);
            return KitPartReader.ReadSvg(MiniJson.Text(fx, "svg"));
        }

        [Test]
        public void MeshDataChannelsLineUp()
        {
            SolidOptions o; var part = Fixture("partsolid_P516_body_belly.json", out o);
            var r = PartSolid.Build(part, o);
            var m = SolidMesh.ToMeshData(r, 7);
            int n = m.VertexCount;
            Assert.AreEqual(r.verts, n);
            Assert.AreEqual(n, m.Normals.Length); Assert.AreEqual(n, m.Uvs.Length); Assert.AreEqual(n, m.Spine.Length);
            Assert.AreEqual(n, m.Local2D.Length); Assert.AreEqual(n, m.PartId.Length); Assert.AreEqual(n, m.Ao.Length);
            foreach (var i in m.Indices) Assert.That(i, Is.InRange(0, n - 1));
            for (int i = 0; i < n; i++)
            {
                Assert.AreEqual(7f, m.PartId[i]);
                Assert.That(m.Spine[i], Is.InRange(-1e-4f, 1 + 1e-4f));
                Assert.That(m.Normals[i].Length, Is.EqualTo(1).Within(1e-4));
                // outward: a vertex off the plane has a normal pointing away from it
                if (Math.Abs(m.Positions[i].z) > 1e-6) Assert.That(m.Normals[i].z * m.Positions[i].z, Is.GreaterThanOrEqualTo(0));
                // Local2D is the drawing point
                Assert.That(m.Local2D[i].x, Is.EqualTo(r.cx + m.Positions[i].x).Within(1e-3));
                Assert.That(m.Local2D[i].y, Is.EqualTo(r.cy - m.Positions[i].y).Within(1e-3));
            }
        }

        [Test]
        public void AllThreeModesRiseDifferently()
        {
            SolidOptions o; var part = Fixture("partsolid_P149_claw_blade_tank.json", out o);
            var heights = new List<double>();
            foreach (RiseMode mode in Enum.GetValues(typeof(RiseMode)))
            {
                var oo = o.Clone(); oo.mode = mode;
                var r = PartSolid.Build(part, oo);
                Assert.That(r.tris, Is.GreaterThan(0));
                Assert.That(r.height, Is.GreaterThan(r.edge));
                foreach (var v in r.positions) Assert.False(float.IsNaN(v));
                heights.Add(r.height);
            }
            Assert.AreNotEqual(heights[0], heights[1]); Assert.AreNotEqual(heights[1], heights[2]);
        }

        [Test]
        public void CreaseShadowDarkensCreases()
        {
            SolidOptions o; var part = Fixture("partsolid_P012_halo_plate_creases.json", out o);
            var m = SolidMesh.ToMeshData(PartSolid.Build(part, o));
            CreaseShadow.Bake(m, new CreaseShadowOptions { aoStrength = 1, cavity = 0.5f });
            Assert.AreEqual(m.VertexCount, m.Colors.Length);
            float lo = 1; for (int i = 0; i < m.VertexCount; i++) { Assert.That(m.Colors[i].x, Is.InRange(0.35f - 1e-6f, 1f)); lo = Math.Min(lo, m.Colors[i].x); }
            Assert.That(lo, Is.LessThan(0.95f), "some vertex sits in a crease");
        }

        [Test]
        public void JointNormalsBlendAcrossParts()
        {
            SolidOptions o; var part = Fixture("partsolid_P149_claw_blade_tank.json", out o);
            var r = PartSolid.Build(part, o);
            var a = SolidMesh.ToMeshData(r, 0); var b = SolidMesh.ToMeshData(r, 1);
            // the second part, shifted to overlap the first by a little: a joint
            for (int i = 0; i < b.VertexCount; i++) b.Positions[i] = new Vec3(b.Positions[i].x + (float)(0.3 * r.size), b.Positions[i].y, b.Positions[i].z);
            var m = MeshData.Combine(new[] { a, b });
            var before = (Vec3[])m.Normals.Clone();
            int changed = JointNormals.Blend(m, new JointBlendOptions { radius = (float)(0.05 * r.size) });
            Assert.That(changed, Is.GreaterThan(0));
            for (int i = 0; i < m.VertexCount; i++) Assert.That(m.Normals[i].Length, Is.EqualTo(1).Within(1e-4));
            int far = 0; for (int i = 0; i < m.VertexCount; i++) if (Math.Abs(m.Positions[i].x) > 0.45 * r.size && before[i].x == m.Normals[i].x) far++;
            Assert.That(far, Is.GreaterThan(0), "vertices far from the joint are left alone");
        }

        [Test]
        public void SkinLegMeshHasTwoBonesAtMost()
        {
            var f = GoldenFixtures.SkinLegFixtures()[0];
            var fx = MiniJson.Parse(File.ReadAllText(f));
            var src = new LegSource { fracs = MiniJson.Nums(MiniJson.Arr(fx, "fracs")), L = MiniJson.Num(fx, "L"), parts = new List<List<double[]>>() };
            foreach (var p in MiniJson.Arr(fx, "parts")) { var l = new List<double[]>(); foreach (var q in (List<object>)p) l.Add(MiniJson.Nums(q)); src.parts.Add(l); }
            var B = SkinLeg.Bake(src, new SkinLegOptions());
            Assert.NotNull(B);
            var m = SkinLeg.ToMeshData(B);
            int shared = 0;
            for (int i = 0; i < m.VertexCount; i++)
            {
                Assert.That(m.Weight1[i], Is.InRange(0f, 0.5f));
                Assert.That(Math.Abs(m.Bone1[i] - m.Bone0[i]), Is.LessThanOrEqualTo(1));
                if (m.Weight1[i] > 0)
                {
                    shared++;
                    // shared only within knee * leg length of a joint
                    double t = m.Positions[i].x, nearest = double.PositiveInfinity;
                    for (int b = 1; b < B.starts.Length; b++) nearest = Math.Min(nearest, Math.Abs(t - B.starts[b]));
                    Assert.That(nearest, Is.LessThanOrEqualTo(0.1 * B.Ls + 1e-3));
                }
                Assert.That(m.DetailFade[i], Is.EqualTo(B.detail * (1 - 2 * m.Weight1[i])).Within(1e-5));
                Assert.That(m.Normals[i].Length, Is.EqualTo(1).Within(1e-4));
            }
            Assert.That(shared, Is.GreaterThan(0));
        }
    }
}
