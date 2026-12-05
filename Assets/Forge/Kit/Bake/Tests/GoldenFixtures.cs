// Golden comparisons between the C# bake and the web bake (fixtures written by running part-solid.js / skin-leg.js in Node).
// Used by the NUnit EditMode tests and by a plain console harness (no Unity needed), so the logic lives here, engine-free.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;

namespace Forge.Kit.Bake.Tests
{
    public sealed class GoldenReport
    {
        public string name;
        public readonly List<string> failures = new List<string>();
        public double maxPosError, maxAoError, maxNormalError;
        public string Summary()
        {
            return name + ": " + (failures.Count == 0 ? "OK" : "FAILED (" + failures.Count + ")") +
                   string.Format(CultureInfo.InvariantCulture, "  max |dpos| {0:G3}, max |dao| {1:G3}, max |dnrm| {2:G3}", maxPosError, maxAoError, maxNormalError) +
                   (failures.Count > 0 ? "\n    " + string.Join("\n    ", failures.ToArray()) : "");
        }
    }

    public static class GoldenFixtures
    {
        /// <summary>Relative tolerance on positions, as a share of the part's size (the port matches to float precision; this leaves room for libm exp()).</summary>
        public const double PosTol = 1e-4;
        public const double AoTol = 1e-4;
        public const double NormalTol = 2e-3;

        static string _dir;
        public static string FixtureDir
        {
            get
            {
                if (_dir != null) return _dir;
                var here = Here();
                var cands = new List<string>();
                if (!string.IsNullOrEmpty(here)) cands.Add(Path.Combine(Path.GetDirectoryName(here), "Fixtures"));
                cands.Add(Path.Combine(Directory.GetCurrentDirectory(), "Assets/Forge/Kit/Bake/Tests/Fixtures"));
                var env = Environment.GetEnvironmentVariable("FORGE_BAKE_FIXTURES"); if (!string.IsNullOrEmpty(env)) cands.Insert(0, env);
                foreach (var c in cands) if (Directory.Exists(c)) return _dir = c;
                return _dir = cands[cands.Count - 1];
            }
            set { _dir = value; }
        }
        static string Here([CallerFilePath] string p = "") { return p; }

        public static string[] PartSolidFixtures() { var f = Directory.GetFiles(FixtureDir, "partsolid_*.json"); Array.Sort(f, StringComparer.Ordinal); return f; }
        public static string[] SkinLegFixtures() { var f = Directory.GetFiles(FixtureDir, "skinleg_*.json"); Array.Sort(f, StringComparer.Ordinal); return f; }

        static void Eq(GoldenReport r, string what, double expected, double actual, double tol)
        {
            if (double.IsNaN(actual) || Math.Abs(expected - actual) > tol)
                r.failures.Add(string.Format(CultureInfo.InvariantCulture, "{0}: expected {1:R}, got {2:R} (tol {3:G3})", what, expected, actual, tol));
        }

        public static SolidOptions OptionsOf(object fx)
        {
            var o = MiniJson.Obj(fx, "options"); var s = new SolidOptions();
            if (MiniJson.Has(o, "mode")) s.mode = SolidOptions.ParseMode(MiniJson.Text(o, "mode"));
            s.thick = MiniJson.NumOr(o, "thick", 1); s.inner = MiniJson.NumOr(o, "inner", 0.35); s.crease = MiniJson.NumOr(o, "crease", 0.5);
            s.edge = MiniJson.NumOr(o, "edge", 0.04); s.res = MiniJson.NumOr(o, "res", 64); s.grid = MiniJson.NumOr(o, "grid", 224); s.holes = MiniJson.NumOr(o, "holes", 0);
            return s;
        }

        public static GoldenReport CheckPartSolid(string path)
        {
            var fx = MiniJson.Parse(File.ReadAllText(path));
            var r = new GoldenReport { name = Path.GetFileNameWithoutExtension(path) };
            var part = KitPartReader.ReadSvg(MiniJson.Text(fx, "svg"));
            var rd = MiniJson.Obj(fx, "read");
            Eq(r, "read.outer", MiniJson.Num(rd, "outer"), part.outer.Count, 0);
            Eq(r, "read.inner", MiniJson.Num(rd, "inner"), part.inner.Count, 0);
            Eq(r, "read.lines", MiniJson.Num(rd, "lines"), part.lines.Count, 0);
            Eq(r, "read.joined", MiniJson.Num(rd, "joined"), part.joined, 0);
            var bx = MiniJson.Obj(rd, "box");
            Eq(r, "box.x", MiniJson.Num(bx, "x"), part.box.x, 1e-9); Eq(r, "box.w", MiniJson.Num(bx, "w"), part.box.w, 1e-9);

            var m = PartSolid.Build(part, OptionsOf(fx));
            var o = MiniJson.Obj(fx, "out");
            double size = MiniJson.Num(o, "size"), ptol = PosTol * size;
            Eq(r, "verts", MiniJson.Num(o, "verts"), m.verts, 0);
            Eq(r, "tris", MiniJson.Num(o, "tris"), m.tris, 0);
            Eq(r, "indexCount", MiniJson.Num(o, "indexCount"), m.indices.Length, 0);
            Eq(r, "holes", MiniJson.Num(o, "holes"), m.holes, 0);
            Eq(r, "cutCount", MiniJson.Num(o, "cutCount"), m.cutIndices.Length, 0);
            Eq(r, "size", size, m.size, 1e-9);
            Eq(r, "cx", MiniJson.Num(o, "cx"), m.cx, 1e-9); Eq(r, "cy", MiniJson.Num(o, "cy"), m.cy, 1e-9);
            Eq(r, "edge", MiniJson.Num(o, "edge"), m.edge, ptol);
            Eq(r, "height", MiniJson.Num(o, "height"), m.height, ptol);
            if (r.failures.Count > 0) return r;   // the topology differs: the rest would only repeat it

            double isum = 0; for (int i = 0; i < m.indices.Length; i++) isum += (double)m.indices[i] * ((i % 7) + 1);
            Eq(r, "indexChecksum", MiniJson.Num(o, "indexChecksum"), isum, 0);
            var fi = MiniJson.Nums(MiniJson.Arr(o, "firstIndices"));
            for (int i = 0; i < fi.Length; i++) if (fi[i] != m.indices[i]) { r.failures.Add("firstIndices[" + i + "]: expected " + fi[i] + ", got " + m.indices[i]); break; }

            var P = m.positions; int n = P.Length / 3;
            double[] mn = { 1e9, 1e9, 1e9 }, mx = { -1e9, -1e9, -1e9 }; double psum = 0, pabs = 0;
            for (int i = 0; i < n; i++) for (int c = 0; c < 3; c++) { double v = P[i * 3 + c]; mn[c] = Math.Min(mn[c], v); mx[c] = Math.Max(mx[c], v); psum += v; pabs += Math.Abs(v); }
            var emn = MiniJson.Nums(MiniJson.Arr(o, "boundsMin")); var emx = MiniJson.Nums(MiniJson.Arr(o, "boundsMax"));
            for (int c = 0; c < 3; c++) { Eq(r, "boundsMin[" + c + "]", emn[c], mn[c], ptol); Eq(r, "boundsMax[" + c + "]", emx[c], mx[c], ptol); }
            Eq(r, "posAbsSum", MiniJson.Num(o, "posAbsSum"), pabs, ptol * n);
            double aoSum = 0; foreach (var v in m.ao) aoSum += v;
            Eq(r, "aoSum", MiniJson.Num(o, "aoSum"), aoSum, AoTol * m.ao.Length);
            Eq(r, "linesCount", MiniJson.Num(o, "linesCount"), m.lines.Length, 0);
            var si = MiniJson.Nums(MiniJson.Arr(o, "sampleIdx")); var sp = MiniJson.Arr(o, "samplePos"); var sa = MiniJson.Nums(MiniJson.Arr(o, "sampleAo"));
            for (int k = 0; k < si.Length; k++)
            {
                int i = (int)si[k]; var e = MiniJson.Nums(sp[k]);
                for (int c = 0; c < 3; c++) { double d = Math.Abs(e[c] - P[i * 3 + c]); r.maxPosError = Math.Max(r.maxPosError, d); if (d > ptol) r.failures.Add("pos[" + i + "][" + c + "]: expected " + e[c].ToString("R", CultureInfo.InvariantCulture) + ", got " + P[i * 3 + c].ToString("R", CultureInfo.InvariantCulture)); }
                double da = Math.Abs(sa[k] - m.ao[i]); r.maxAoError = Math.Max(r.maxAoError, da); if (da > AoTol) r.failures.Add("ao[" + i + "]: expected " + sa[k] + ", got " + m.ao[i]);
            }
            return r;
        }

        static List<double[]> Polys(object list) { var o = new List<double[]>(); foreach (var p in (List<object>)list) o.Add(MiniJson.Nums(p)); return o; }

        public static GoldenReport CheckSkinLeg(string path)
        {
            var fx = MiniJson.Parse(File.ReadAllText(path));
            var r = new GoldenReport { name = Path.GetFileNameWithoutExtension(path) };
            var src = new LegSource { fracs = MiniJson.Nums(MiniJson.Arr(fx, "fracs")), L = MiniJson.Num(fx, "L") };
            if (MiniJson.Text(fx, "kind") == "parts") { src.parts = new List<List<double[]>>(); foreach (var p in MiniJson.Arr(fx, "parts")) src.parts.Add(Polys(p)); }
            else
            {
                src.polys = Polys(MiniJson.Arr(fx, "polys"));
                src.spine = new List<P2>(); foreach (var q in MiniJson.Arr(fx, "spine")) { var a = MiniJson.Nums(q); src.spine.Add(new P2(a[0], a[1])); }
            }
            var oo = MiniJson.Obj(fx, "options");
            var opts = new SkinLegOptions { thick = MiniJson.NumOr(oo, "thick", 0.55), detail = MiniJson.NumOr(oo, "detail", 0.75), knee = MiniJson.NumOr(oo, "knee", 0.1), res = MiniJson.NumOr(oo, "res", 36) };
            var B = SkinLeg.Bake(src, opts);
            if (B == null) { r.failures.Add("bake returned null"); return r; }
            var e = MiniJson.Obj(fx, "bake");
            Eq(r, "n", MiniJson.Num(e, "n"), B.n, 0);
            Eq(r, "indexCount", MiniJson.Num(e, "indexCount"), B.I.Length, 0);
            if (r.failures.Count > 0) return r;
            double isum = 0; for (int i = 0; i < B.I.Length; i++) isum += (double)B.I[i] * ((i % 7) + 1);
            Eq(r, "indexChecksum", MiniJson.Num(e, "indexChecksum"), isum, 0);
            Eq(r, "Ls", MiniJson.Num(e, "Ls"), B.Ls, 1e-9);
            var st = MiniJson.Nums(MiniJson.Arr(e, "starts")); for (int i = 0; i < st.Length; i++) Eq(r, "starts[" + i + "]", st[i], B.starts[i], 1e-9);
            double scale = B.Ls, ptol = PosTol * scale;
            Eq(r, "hmax", MiniJson.Num(e, "hmax"), B.hmax, ptol);
            int shared = 0; double ws = 0; for (int i = 0; i < B.n; i++) { if (B.w[i] > 0) shared++; ws += B.w[i]; }
            Eq(r, "shared", MiniJson.Num(e, "shared"), shared, 0);
            Eq(r, "wSum", MiniJson.Num(e, "wSum"), ws, 1e-4 * B.n);
            var si = MiniJson.Nums(MiniJson.Arr(e, "sampleIdx")); var sr = MiniJson.Arr(e, "sampleRec"); var sd = MiniJson.Arr(e, "sampleDn");
            var sb0 = MiniJson.Nums(MiniJson.Arr(e, "sampleB0")); var sb1 = MiniJson.Nums(MiniJson.Arr(e, "sampleB1")); var sw = MiniJson.Nums(MiniJson.Arr(e, "sampleW"));
            for (int k = 0; k < si.Length; k++)
            {
                int i = (int)si[k]; var er = MiniJson.Nums(sr[k]); var ed = MiniJson.Nums(sd[k]);
                for (int c = 0; c < 3; c++)
                {
                    double d = Math.Abs(er[c] - B.rec[i * 3 + c]); r.maxPosError = Math.Max(r.maxPosError, d); if (d > ptol) r.failures.Add("rec[" + i + "][" + c + "]: expected " + er[c] + ", got " + B.rec[i * 3 + c]);
                    double dn = Math.Abs(ed[c] - B.dn[i * 3 + c]); r.maxNormalError = Math.Max(r.maxNormalError, dn); if (dn > NormalTol) r.failures.Add("dn[" + i + "][" + c + "]: expected " + ed[c] + ", got " + B.dn[i * 3 + c]);
                }
                Eq(r, "b0[" + i + "]", sb0[k], B.b0[i], 0); Eq(r, "b1[" + i + "]", sb1[k], B.b1[i], 0); Eq(r, "w[" + i + "]", sw[k], B.w[i], 1e-5);
            }
            int pi = 0;
            foreach (var po in MiniJson.Arr(fx, "poses"))
            {
                var lj = MiniJson.Obj(po, "limb"); var ldj = MiniJson.Obj(po, "ld");
                var joints = new List<V3d>(); foreach (var j in MiniJson.Arr(lj, "joints")) joints.Add(new V3d(MiniJson.Num(j, "x"), MiniJson.Num(j, "y"), MiniJson.Num(j, "z")));
                var pl = MiniJson.Obj(lj, "plane");
                var limb = new Limb { joints = joints.ToArray(), plane = new V3d(MiniJson.Num(pl, "x"), MiniJson.Num(pl, "y"), MiniJson.Num(pl, "z")), side = MiniJson.Num(lj, "side") };
                var ld = new LegDef { len = MiniJson.Num(ldj, "len"), fracs = MiniJson.Nums(MiniJson.Arr(ldj, "fracs")), faceUp = MiniJson.Has(ldj, "faceUp") && (bool)((Dictionary<string, object>)ldj)["faceUp"], upright = MiniJson.NumOr(ldj, "upright", 0) };
                float[] P = null, N = null; SkinLeg.Pose(B, limb, ld, ref P, ref N);
                var eo = MiniJson.Obj(po, "out"); var esp = MiniJson.Arr(eo, "samplePos"); var esn = MiniJson.Arr(eo, "sampleNrm");
                double qtol = PosTol * ld.len;
                for (int k = 0; k < si.Length; k++)
                {
                    int i = (int)si[k]; var ep = MiniJson.Nums(esp[k]); var en = MiniJson.Nums(esn[k]);
                    for (int c = 0; c < 3; c++)
                    {
                        double d = Math.Abs(ep[c] - P[i * 3 + c]); r.maxPosError = Math.Max(r.maxPosError, d); if (d > qtol) r.failures.Add("pose" + pi + ".pos[" + i + "][" + c + "]: expected " + ep[c] + ", got " + P[i * 3 + c]);
                        double dn = Math.Abs(en[c] - N[i * 3 + c]); r.maxNormalError = Math.Max(r.maxNormalError, dn); if (dn > NormalTol) r.failures.Add("pose" + pi + ".nrm[" + i + "][" + c + "]: expected " + en[c] + ", got " + N[i * 3 + c]);
                    }
                }
                pi++;
            }
            return r;
        }
    }
}
