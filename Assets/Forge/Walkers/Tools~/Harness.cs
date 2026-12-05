// Console check of Forge.Walkers' pure code against the web's JavaScript (gold/*.json from gen.mjs).
using System; using System.Collections.Generic; using System.IO; using System.Linq;
using Forge.Core; using Forge.Kit; using Forge.Kit.Bake; using Forge.Motion; using Forge.Walkers;
static class Harness
{
    static double worst;
    static void Max(ref double m, double a, double b) { double d = Math.Abs(a - b); if (double.IsNaN(d)) d = double.PositiveInfinity; if (d > m) m = d; }
    static string E(double v) { return v == 0 ? "0" : v.ToString("E1"); }
    static double[] Nums(JsonNode n) { var o = new double[n.Count]; for (int i = 0; i < o.Length; i++) o[i] = n[i].AsDouble; return o; }

    public static List<KitPartData> LoadKit(string dataDir)
    {
        var all = new List<KitPartData>();
        foreach (var f in Directory.GetFiles(Path.Combine(dataDir, "kit/parts"), "*.json"))
        {
            var root = ForgeJson.Parse(File.ReadAllText(f));
            foreach (var p in root["parts"].Items)
            {
                var d = new KitPartData { id = p["id"].AsString, sheet = p["sheet"].AsString, side = p["side"].AsString, w = p["w"].AsFloat, h = p["h"].AsFloat, ox = p["ox"].AsFloat, oy = p["oy"].AsFloat };
                foreach (var s in p["strokes"].Items) d.strokes.Add(new KitStroke { closed = s["closed"].AsBool, pts = s["pts"].ToFloatArray() });
                all.Add(d);
            }
        }
        return all;
    }

    static int Main(string[] argv)
    {
        string data = argv[0], gold = argv[1], overFile = argv[2];
        var parts = LoadKit(data);
        // shuffle, to show the order the database hands them over in does not matter
        var rnd = new Random(7); parts = parts.OrderBy(_ => rnd.Next()).ToList();
        string over = File.ReadAllText(overFile);
        var kit = new WalkerKit(parts, over); var bare = new WalkerKit(parts, null);

        // ---- 1. polylines against PartLib.lines ----
        var lines = ForgeJson.Parse(File.ReadAllText(Path.Combine(gold, "lines.json")));
        int total = 0, exactKit = 0, exactBare = 0, heldN = 0, approxN = 0, dims = 0, shapeDiff = 0; var far = new List<double>();
        foreach (var p in lines["parts"].Items)
        {
            total++; string id = p["id"].AsString; var web = WalkerDefJson.Polys(p["polys"]);
            if (Same(web, kit.Lines(id))) exactKit++;
            var b = bare.Lines(id);
            if (Same(web, b)) exactBare++;
            else
            {
                bool sh = web.Length == b.Length; if (sh) for (int i = 0; i < web.Length; i++) if (web[i].Length != b[i].Length) sh = false; if (!sh) shapeDiff++;
                // how far the strokes' outline is from the web's: each web point to the nearest point ON the strokes' polylines
                double worstPt = 0;
                foreach (var pl in web) for (int i = 0; i < pl.Length; i += 2)
                {
                    double bd = 1e18;
                    foreach (var q in b) for (int j = 0; j + 3 < q.Length; j += 2)
                    {
                        double ax = q[j], ay = q[j + 1], ex = q[j + 2] - ax, ey = q[j + 3] - ay, l2 = ex * ex + ey * ey, u = l2 > 0 ? Math.Max(0, Math.Min(1, ((pl[i] - ax) * ex + (pl[i + 1] - ay) * ey) / l2)) : 0;
                        double d = Math.Sqrt((pl[i] - ax - ex * u) * (pl[i] - ax - ex * u) + (pl[i + 1] - ay - ey * u) * (pl[i + 1] - ay - ey * u)); if (d < bd) bd = d;
                    }
                    if (bd < 1e17 && bd > worstPt) worstPt = bd;
                }
                far.Add(worstPt);
            }
            if (kit.IsHeld(id)) heldN++; if (kit.IsApprox(id)) approxN++;
            if (kit.W(id) == p["w"].AsDouble && kit.H(id) == p["h"].AsDouble && kit.Ox(id) == p["ox"].AsDouble && kit.Oy(id) == p["oy"].AsDouble) dims++;
        }
        far.Sort();
        Console.WriteLine("LINES  parts " + total + " | from kit strokes alone equal to PartLib.lines: " + exactBare + " | with ForgeWalkerPolys.json: " + exactKit + " (held " + heldN + ", listed approx " + approxN + ")");
        if (far.Count > 0) Console.WriteLine("       of the " + far.Count + " that differ from strokes alone: " + shapeDiff + " have another point count (curves: 10 steps against 8). A web point's distance from the strokes' outline, worst per part: median " + far[far.Count / 2].ToString("0.###") + ", 90% under " + far[far.Count * 9 / 10].ToString("0.###") + ", max " + far[far.Count - 1].ToString("0.###") + " sheet units; over 1 unit: " + far.Count(v => v > 1) + " parts");
        Console.WriteLine("       w, h, ox, oy equal the web's for " + dims + " of " + total);

        // ---- 2. the roster ----
        var G = ForgeJson.Parse(File.ReadAllText(Path.Combine(gold, "walkers.json")));
        var map = new Dictionary<string, string> { { "quad", "quad-seg" }, { "quad-plain", "quad" } };
        int bad = 0;
        foreach (var e in WalkerRoster.All)
        {
            string gk = map.ContainsKey(e.key) ? map[e.key] : e.key; var g = G[gk];
            if (g.IsNone) { Console.WriteLine(e.key + ": no gold"); bad++; continue; }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var rig = WalkerRigBuilder.Build(e.key, kit); double tRig = sw.Elapsed.TotalMilliseconds;
            var def = rig.def;
            // def
            double dDef = 0; string defNote = CompareDef(def, WalkerDefJson.Read(g["def"]), g["def"], ref dDef);
            // art
            double dArt = 0; int artSegs = 0; bool artShape = true; int li = 0;
            for (int si = 0; si < def.segs.Count; si++) for (int j = 0; j < def.segs[si].legs.Count; j++, li++)
            {
                var ga = g["legs"][li]; var A = rig.legs[si][j];
                if (ga["seg"].AsInt != si || ga["src"].AsInt != j || A == null) { artShape = false; continue; }
                Max(ref dArt, A.cut.L, ga["L"].AsDouble); if (A.faceUp != ga["faceUp"].AsBool) artShape = false;
                for (int b = 0; b < A.cut.bones.Length; b++) { var wb = Nums(ga["bones"][b]); if (wb.Length != A.cut.bones[b].Length) { artShape = false; continue; } artSegs += wb.Length / 4; for (int q = 0; q < wb.Length; q++) Max(ref dArt, wb[q], A.cut.bones[b][q]); }
                if (ga["spine"].Kind == JsonKind.Array) { var ws = ga["spine"]; if (ws.Count * 2 != A.cut.spine.Length) artShape = false; else for (int q = 0; q < ws.Count; q++) { Max(ref dArt, ws[q][0].AsDouble, A.cut.spine[q * 2]); Max(ref dArt, ws[q][1].AsDouble, A.cut.spine[q * 2 + 1]); } }
            }
            // body
            var body = new CreatureBody(def, new BodyOptions { H = new FlatGround(0), startX = 0, startZ = 0, yaw = 0 });
            var sk = body.skel;
            // wings (gold lists them by limb)
            foreach (var gw in g["wings"].Items)
            {
                var L = sk.limbs[gw["limb"].AsInt]; var A = rig.wings[L.seg][L.src];
                if (A == null) { artShape = false; continue; }
                Max(ref dArt, A.cut.L, gw["L"].AsDouble); Max(ref dArt, A.len, gw["len"].AsDouble); if (A.faceUp != gw["faceUp"].AsBool) artShape = false;
                for (int b = 0; b < A.cut.bones.Length; b++) { var wb = Nums(gw["bones"][b]); if (wb.Length != A.cut.bones[b].Length) { artShape = false; continue; } artSegs += wb.Length / 4; for (int q = 0; q < wb.Length; q++) Max(ref dArt, wb[q], A.cut.bones[b][q]); }
            }
            // piece lines
            double dPl = 0; bool plShape = true; int plVerts = 0;
            for (int si = 0; si < def.segs.Count; si++) { var P = WalkerLineArt.Piece(rig, si); plVerts += P.Length / 3; if (P.Length / 3 != g["pieceLineVerts"][si].AsInt) plShape = false; double s = 0; foreach (var v in P) s += Math.Abs(v); Max(ref dPl, s / Math.Max(1, P.Length), g["pieceLineSum"][si].AsDouble / Math.Max(1, P.Length)); }
            int thinVerts = 0;
            for (int si = 0; si < def.segs.Count; si++) { var P = WalkerLineArt.Thin(WalkerLineArt.Piece(rig, si), 0.005); thinVerts += P.Length / 3; if (P.Length / 3 != g["thinVerts"][si].AsInt) plShape = false; double s = 0; foreach (var v in P) s += Math.Abs(v); Max(ref dPl, s / Math.Max(1, P.Length), g["thinSum"][si].AsDouble / Math.Max(1, P.Length)); }
            // solids
            sw.Restart(); var S = WalkerSolidBuilder.Build(rig); double tSolid = sw.Elapsed.TotalMilliseconds;
            double dSol = 0, dSolN = 0; bool solShape = S.parts == g["solid"]["parts"].AsInt && S.made == g["solid"]["made"].AsInt && S.tris == g["solid"]["tris"].AsInt;
            for (int si = 0; si < S.segs.Length; si++)
            {
                var m = S.segs[si]; var gm = g["solid"]["segs"][si];
                if ((m == null) != gm.IsNull) { solShape = false; continue; } if (m == null) continue;
                long chk = 0; for (int i = 0; i < m.idx.Length; i++) chk += (long)m.idx[i] * ((i % 7) + 1);
                if (m.Verts != gm["n"].AsInt || m.idx.Length != gm["idx"].AsInt || (double)chk != gm["chk"].AsDouble) { solShape = false; continue; }
                var si2 = gm["si"]; for (int q = 0; q < si2.Count; q++) { int i = si2[q].AsInt; var sp = gm["sp"][q]; for (int c = 0; c < 3; c++) { Max(ref dSol, m.pos[i * 3 + c], sp[c].AsDouble); Max(ref dSolN, m.nrm[i * 3 + c], sp[3 + c].AsDouble); } }
                double ps = 0, pa = 0, ns = 0; foreach (var v in m.pos) { ps += v; pa += Math.Abs(v); } foreach (var v in m.nrm) ns += v;
                Max(ref dSol, ps / m.Verts, gm["posSum"].AsDouble / m.Verts); Max(ref dSol, pa / m.Verts, gm["posAbs"].AsDouble / m.Verts); Max(ref dSolN, ns / m.Verts, gm["nrmSum"].AsDouble / m.Verts);
            }
            // walk it as the web did
            body.target = new V3(1.5, 0, 4);
            for (int f = 0; f < 150; f++) { if (f == 60) body.Poke(0, new V3(1.2, 0.8, 0)); body.Step(1.0 / 60); }
            double dSk = 0; bool skShape = sk.segs.Length == g["skel"]["segs"].Count && sk.limbs.Length == g["skel"]["limbs"].Count;
            if (skShape)
            {
                for (int i = 0; i < sk.segs.Length; i++) { var w = Nums(g["skel"]["segs"][i]); var s = sk.segs[i]; double[] mine = { s.o.x, s.o.y, s.o.z, s.x.x, s.x.y, s.x.z, s.y.x, s.y.y, s.y.z, s.z.x, s.z.y, s.z.z }; for (int q = 0; q < 12; q++) Max(ref dSk, w[q], mine[q]); }
                for (int i = 0; i < sk.limbs.Length; i++) { var gl = g["skel"]["limbs"][i]; var L = sk.limbs[i]; if (gl["joints"].Count != L.jointCount || gl["seg"].AsInt != L.seg || gl["src"].AsInt != L.src || gl["side"].AsInt != L.side) { skShape = false; continue; }
                    Max(ref dSk, gl["plane"][0].AsDouble, L.plane.x); Max(ref dSk, gl["plane"][1].AsDouble, L.plane.y); Max(ref dSk, gl["plane"][2].AsDouble, L.plane.z);
                    for (int q = 0; q < L.jointCount; q++) { var J = sk.joints[L.jointStart + q]; Max(ref dSk, gl["joints"][q][0].AsDouble, J.x); Max(ref dSk, gl["joints"][q][1].AsDouble, J.y); Max(ref dSk, gl["joints"][q][2].AsDouble, J.z); } }
            }
            // limb lines, laid along the bones
            var fr = new LimbBone[8]; double limbSum = 0; int limbVerts = 0; double dFrames = 0;
            for (int i = 0; i < sk.limbs.Length; i++)
            {
                var L = sk.limbs[i]; var A = L.kind == LimbKind.Leg ? rig.legs[L.seg][L.src] : rig.wings[L.seg][L.src]; if (A == null) continue;
                LimbBone.Frames(sk.joints, L.jointStart, L.jointCount - 1, L.plane, L.side, A, fr, 0);
                for (int b = 0; b < A.cut.bones.Length; b++) { var sg = A.cut.bones[b]; var f = fr[b];
                    for (int q = 0; q < sg.Length; q += 2) { double s = sg[q] * f.ks, v = sg[q + 1] * f.k; limbSum += Math.Abs((float)(f.ax + f.dx * s + f.px * v)) + Math.Abs((float)(f.ay + f.dy * s + f.py * v)) + Math.Abs((float)(f.az + f.dz * s + f.pz * v)); limbVerts++; } }
            }
            bool limbShape = limbVerts == g["limbLineVerts"].AsInt; double dLimb = Math.Abs(limbSum - g["limbLineSum"].AsDouble) / Math.Max(1, limbVerts * 3);
            // legs, solid
            sw.Restart(); var bakes = WalkerRigBuilder.BakeLegs(rig); double tBake = sw.Elapsed.TotalMilliseconds;
            double dBake = 0, dPose = 0, dPoseN = 0, dGpu = 0, gpuNrmWorst = 0, gpuNrmMean = 0, rigidWorst = 0, rigidMean = 0; long gpuN = 0, rigidN = 0, over10 = 0, rigidOver10 = 0; bool bakeShape = true; int nb = 0, bi2 = 0;
            for (int i = 0; i < sk.limbs.Length; i++)
            {
                var L = sk.limbs[i]; if (L.kind != LimbKind.Leg) continue;
                var gb = g["bakes"][bi2++]; var B = bakes[L.seg][L.src]; var A = rig.legs[L.seg][L.src];
                if (gb["limb"].AsInt != i || (B == null) != gb["none"].AsBool) { bakeShape = false; continue; } if (B == null) continue; nb++;
                long chk = 0; for (int q = 0; q < B.I.Length; q++) chk += (long)B.I[q] * ((q % 7) + 1);
                if (B.n != gb["n"].AsInt || B.I.Length != gb["idx"].AsInt || (double)chk != gb["chk"].AsDouble) { bakeShape = false; continue; }
                Max(ref dBake, B.Ls, gb["Ls"].AsDouble); Max(ref dBake, B.L, gb["L"].AsDouble); Max(ref dBake, B.hmax, gb["hmax"].AsDouble);
                double ra = 0, ds = 0, ws = 0; foreach (var v in B.rec) ra += Math.Abs(v); foreach (var v in B.dn) ds += v; foreach (var v in B.w) ws += v;
                Max(ref dBake, ra / B.n, gb["recAbs"].AsDouble / B.n); Max(ref dBake, ds / B.n, gb["dnSum"].AsDouble / B.n); Max(ref dBake, ws / B.n, gb["wSum"].AsDouble / B.n);
                var st = A.cut.Starts(); for (int q = 0; q < st.Length; q++) Max(ref dBake, st[q], B.starts[q]);
                // the web's pose, on the CPU
                var limb = new Limb { joints = new V3d[L.jointCount], plane = new V3d(L.plane.x, L.plane.y, L.plane.z), side = L.side };
                for (int q = 0; q < L.jointCount; q++) { var J = sk.joints[L.jointStart + q]; limb.joints[q] = new V3d(J.x, J.y, J.z); }
                var ld = new LegDef { len = A.len, fracs = A.fracs, faceUp = A.faceUp, upright = A.upright };
                float[] pos = null, nrm = null; SkinLeg.Pose(B, limb, ld, ref pos, ref nrm);
                var si2 = gb["si"]; for (int q = 0; q < si2.Count; q++) { int v = si2[q].AsInt; var sp = gb["sp"][q]; for (int c = 0; c < 3; c++) { Max(ref dPose, pos[v * 3 + c], sp[c].AsDouble); Max(ref dPoseN, nrm[v * 3 + c], sp[3 + c].AsDouble); } }
                double psum = 0, nsum = 0; foreach (var v in pos) psum += v; foreach (var v in nrm) nsum += v;
                Max(ref dPose, psum / B.n, gb["posSum"].AsDouble / B.n); Max(ref dPoseN, nsum / B.n, gb["nrmSum"].AsDouble / B.n);
                // my frames against SkinLeg.Frames
                var F = SkinLeg.Frames(B, limb, ld); LimbBone.Frames(sk.joints, L.jointStart, L.jointCount - 1, L.plane, L.side, A, fr, 0);
                for (int q = 0; q < F.Length; q++) { Max(ref dFrames, F[q].dx, fr[q].dx); Max(ref dFrames, F[q].py, fr[q].py); Max(ref dFrames, F[q].nz, fr[q].nz); Max(ref dFrames, F[q].ks, fr[q].ks); Max(ref dFrames, F[q].k, fr[q].k); Max(ref dFrames, F[q].ax, fr[q].ax); }
                // the GPU path, in floats as the shader does it: two bone matrices and their normal matrices, mixed by the weight
                var gp = new float[B.n * 3]; var gn = new float[B.n * 3];
                WalkerSkin.EmulateGpu(B, fr, A, gp, gn);
                for (int q = 0; q < B.n * 3; q++) Max(ref dGpu, gp[q], pos[q]);
                for (int v = 0; v < B.n; v++) { double dot = (double)gn[v * 3] * nrm[v * 3] + (double)gn[v * 3 + 1] * nrm[v * 3 + 1] + (double)gn[v * 3 + 2] * nrm[v * 3 + 2]; double ang = Math.Acos(Math.Max(-1, Math.Min(1, dot))) * 180 / Math.PI; gpuNrmMean += ang; gpuN++; if (ang > gpuNrmWorst) gpuNrmWorst = ang; if (ang > 10) over10++; if (B.w[v] == 0) { rigidMean += ang; rigidN++; if (ang > rigidWorst) rigidWorst = ang; if (ang > 10) rigidOver10++; } }
            }
            bool ok = defNote == "" && artShape && plShape && solShape && skShape && limbShape && bakeShape;
            if (!ok) bad++;
            Console.WriteLine((ok ? "OK   " : "BAD  ") + e.key.PadRight(11) + " def " + E(dDef) + (defNote == "" ? "" : " [" + defNote + "]") + " | art " + artSegs + " segs " + E(dArt) + (artShape ? "" : " SHAPE") +
                " | piece lines " + plVerts + " verts (thinned " + thinVerts + ") " + E(dPl) + (plShape ? "" : " SHAPE") + " | solids " + S.made + "/" + S.parts + " " + S.tris + " tris pos " + E(dSol) + " nrm " + E(dSolN) + (solShape ? "" : " SHAPE") +
                " | skel@150 " + E(dSk) + (skShape ? "" : " SHAPE") + " | limb lines " + limbVerts + " " + E(dLimb) + (limbShape ? "" : " SHAPE") +
                " | bakes " + nb + " " + E(dBake) + (bakeShape ? "" : " SHAPE") + " pose pos " + E(dPose) + " nrm " + E(dPoseN) + " | frames " + E(dFrames) +
                " | gpu pos " + E(dGpu) + " nrm mean " + (gpuN > 0 ? (gpuNrmMean / gpuN).ToString("0.00") : "-") + " worst " + gpuNrmWorst.ToString("0.0") + " deg, >10deg " + (gpuN > 0 ? (100.0 * over10 / gpuN).ToString("0.00") : "-") + "% (one-bone verts: mean " + (rigidN > 0 ? (rigidMean / rigidN).ToString("0.00") : "-") + " worst " + rigidWorst.ToString("0.0") + " >10deg " + (rigidN > 0 ? (100.0 * rigidOver10 / rigidN).ToString("0.00") : "-") + "% of " + rigidN + "/" + gpuN + ")" +
                " | ms rig " + tRig.ToString("0") + " solids " + tSolid.ToString("0") + " bakes " + tBake.ToString("0") + (rig.notes.Count > 0 ? " | notes: " + string.Join("; ", rig.notes.ToArray()) : ""));
            worst = Math.Max(worst, Math.Max(dDef, Math.Max(dArt, Math.Max(dSk, dBake))));
        }
        Console.WriteLine("sliceSpine: mended " + LimbArt.Mended + ", dropped " + LimbArt.Dropped);
        Console.WriteLine(bad == 0 ? "ALL OK" : bad + " BAD");
        return bad == 0 ? 0 : 1;
    }

    static bool Same(double[][] a, double[][] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) { if (a[i].Length != b[i].Length) return false; for (int j = 0; j < a[i].Length; j++) if (a[i][j] != b[i][j]) return false; }
        return true;
    }

    static string CompareDef(WalkerDef a, WalkerDef w, JsonNode raw, ref double d)
    {
        var bad = new List<string>();
        if (a.segs.Count != w.segs.Count) return "segs " + a.segs.Count + " vs " + w.segs.Count;
        Max(ref d, a.speed, w.speed); Max(ref d, a.stride, w.stride); Max(ref d, a.lift, w.lift); Max(ref d, a.turn, w.turn); Max(ref d, a.cadence, w.cadence); Max(ref d, a.Lm, w.Lm); Max(ref d, a.bob, w.bob);
        if (a.climb != w.climb) bad.Add("climb"); if (a.smooth != w.smooth) bad.Add("smooth"); if (a.frame != w.frame) bad.Add("frame"); if (a.flatLimbs != w.flatLimbs) bad.Add("flatLimbs");
        if ((a.floatDef == null) != (w.floatDef == null)) bad.Add("float");
        for (int i = 0; i < a.segs.Count; i++)
        {
            var x = a.segs[i]; var y = w.segs[i]; var rs = raw["segs"][i];
            Max(ref d, x.h, y.h); Max(ref d, x.gap, y.gap); if (y.zF.HasValue) Max(ref d, x.zF ?? double.NaN, y.zF.Value); if (y.zB.HasValue) Max(ref d, x.zB ?? double.NaN, y.zB.Value);
            if (x.parts.Count != y.parts.Count) { bad.Add("seg" + i + " parts " + x.parts.Count + "/" + y.parts.Count); continue; }
            for (int j = 0; j < x.parts.Count; j++)
            {
                var p = x.parts[j]; var q = y.parts[j]; var rp = rs["parts"][j]["polys"];
                Max(ref d, p.cx != 0 ? p.cx : 200, q.cx != 0 ? q.cx : 200); Max(ref d, p.cy, q.cy); Max(ref d, p.k, q.k); Max(ref d, p.y, q.y); Max(ref d, p.z, q.z); if (p.mirror != q.mirror) bad.Add("mirror");
                int len = 0; double sum = 0; foreach (var pl in p.polys) { len += pl.Length; foreach (var v in pl) sum += v; }
                if (p.polys.Length != rp["n"].AsInt || len != rp["len"].AsInt) bad.Add("seg" + i + " part" + j + " polys"); else Max(ref d, sum / Math.Max(1, len), rp["sum"].AsDouble / Math.Max(1, len));
            }
            if (x.legs.Count != y.legs.Count) { bad.Add("seg" + i + " legs"); continue; }
            for (int j = 0; j < x.legs.Count; j++)
            {
                var p = x.legs[j]; var q = y.legs[j];
                Max(ref d, p.ang, q.ang); Max(ref d, p.len, q.len); Max(ref d, p.reach, q.reach);
                for (int c = 0; c < 3; c++) Max(ref d, p.hip[c], q.hip[c]); for (int c = 0; c < q.fracs.Length; c++) Max(ref d, p.fracs[c], q.fracs[c]);
                if ((p.pole == null) != (q.pole == null)) bad.Add("pole"); else if (p.pole != null) { Max(ref d, p.pole[0], q.pole[0]); Max(ref d, p.pole[1], q.pole[1]); }
            }
            if (x.arms.Count != y.arms.Count) { bad.Add("seg" + i + " arms"); continue; }
            for (int j = 0; j < x.arms.Count; j++)
            {
                var p = x.arms[j]; var q = y.arms[j];
                Max(ref d, p.len, q.len); for (int c = 0; c < 3; c++) { Max(ref d, p.mount[c], q.mount[c]); Max(ref d, p.rest[c], q.rest[c]); }
                for (int c = 0; c < q.fracs.Length; c++) Max(ref d, p.fracs[c], q.fracs[c]);
                if ((p.flap == null) != (q.flap == null)) bad.Add("flap"); else if (p.flap != null) { Max(ref d, p.flap.rate, q.flap.rate); Max(ref d, p.flap.phase, q.flap.phase); Max(ref d, p.flap.ground ?? 1, q.flap.ground ?? 1); for (int c = 0; c < q.flap.amps.Length; c++) { Max(ref d, p.flap.amps[c], q.flap.amps[c]); Max(ref d, p.flap.lags[c], q.flap.lags[c]); } }
            }
        }
        return string.Join(",", bad.ToArray());
    }
}
