// Forge.Specimen: a species' two meshes, built from its SpeciesData in the layouts Forge/CreatureLines and Forge/CreatureCore read
// (Assets/Forge/Render/README.md).
//
//   lines  the species' strokes as mitred ribbons: every stroke point twice, each with its mitre normal (the web:
//          ecology-species.js SPECIES_LINES build(), drawn by ecology-render.js FISH_VS as aPos + aNorm * width)
//   core   the solid under the lines: a port of ecology-render.js computeCore() (outline -> PartSolid -> height + normals)
//
// UNITS. Mesh offsets are in the species' own drawing units (the web's aPos), so ForgeCreature.scale must be
// bodyLength / spineLength (the web's prm.z = bodyLen / LEN). A body vertex sits at s = (y - spineY0) / spineLength with only
// an across offset; a rigid part's vertices (a fin, a wing, a whisker: group 2 or 4 and up) are given relative to the part's anchor
// and sit at the part's spineY. How they move is the vertex's mode (TEXCOORD0.z):
//   -2  the web's own per-vertex motion, done in ForgeDeform.hlsl from the part table (RigParts / Rig below). The default.
//   >=0 one CPU-posed bone per rigid part (SpeciesCoreOptions.rigidAsBones; SpecimenSwimmer.BoneMatrix): the first pass's
//       approximation, kept because walkers' legs will be posed that way.
//
// The build is in two steps so the first (plain arrays, no engine objects) can be checked outside Unity: Build() then LineMesh() / CoreMesh().
using System;
using System.Collections.Generic;
using System.Text;
using Forge.Kit;
using Forge.Kit.Bake;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Specimen
{
    /// <summary>The web's render.core options (computeCore's opts). null: the species' shape decides, then the tank default.</summary>
    public sealed class SpeciesCoreOptions
    {
        /// <summary>false: wings and fins stay lines (web opts.wings). null: the shape's own setting (default: solid, thin).</summary>
        public bool? wings;
        public double? thick;       // web opts.thick (default 0.7)
        public double? wingThick;   // web opts.wingThick (default 0.3)
        public double? res;         // web opts.res (default 40)
        public double? grid;        // web opts.grid (default 224 scaled by the part's size)
        /// <summary>Specimen's "Light" detail: small parts get coarser meshes.</summary>
        public bool light;
        /// <summary>true: rigid parts ride one bone each (mode = bone index) instead of the web's per-vertex motion (mode -2).</summary>
        public bool rigidAsBones;
    }

    /// <summary>What became of each part (the web's tally).</summary>
    public sealed class CoreTally
    {
        public int parts, cored, reused, rigid, thin, frame, open, failed, lines, fromLines;
        public List<int> openParts = new List<int>();
        /// <summary>Triangles of the core per part (0: the part is not solid, it is drawn as lines). The Shape tab shows it for the picked part.</summary>
        public int[] partTris = new int[0];
        public override string ToString()
        {
            return "parts " + parts + ", cored " + cored + " (reused " + reused + "), rigid " + rigid + ", thin " + thin + ", frame " + frame +
                   ", open " + open + ", failed " + failed + ", as lines " + lines;
        }
    }

    /// <summary>One rigid part's bone: what SpecimenRig needs to pose it.</summary>
    public struct RigidBone
    {
        public int part;          // index into SpeciesData.parts
        public float reach;       // the mean distance of the part's drawing from its anchor (stands in for the web's per-vertex d)
        public float centreX, centreY;   // the middle of the part's drawing, species units
    }

    public sealed class LineData
    {
        public List<Vector3> pos = new List<Vector3>();
        public List<Vector4> uv0 = new List<Vector4>();   // s, part, mode, g
        public List<Vector4> uv2 = new List<Vector4>();   // mitre normal x, y (web aNorm: signed for the side, scaled by the mitre), 0, 0
        public List<Vector4> uv3 = new List<Vector4>();   // rest s, 0, 0, 0
        public List<int> idx = new List<int>();
        public int segments;
    }

    public sealed class CoreData
    {
        public List<Vector3> pos = new List<Vector3>();
        public List<Vector3> nrm = new List<Vector3>();
        public List<Vector4> uv0 = new List<Vector4>();   // s, part, mode, 0
        public List<Vector4> uv1 = new List<Vector4>();   // rest point in body lengths
        public List<int> idx = new List<int>();
        /// <summary>The deepest the core stands (species units): the lines are raised by H * 1.05 so they lie on it.</summary>
        public float H;
        public CoreTally tally = new CoreTally();
    }

    public sealed class SpeciesGeometry
    {
        public string key;
        public float by0, len, span;      // spineY0, spineLength, bounds width
        public int[] boneOfPart;          // per part: its bone, or -1 (rides the spine)
        public RigidBone[] bones;
        public float[] modeOfPart;        // per part: the vertex mode written to TEXCOORD0.z (-1 spine, -2 web rig, >= 0 bone)
        public bool rigidAsBones;
        public LineData lines = new LineData();
        public CoreData core;             // null when not built
        public double buildMs;
    }

    public static class SpeciesMeshBuilder
    {
        /// <summary>web FISH_VS rigid(): groups 2 (whisker) and 4 and up (leg, fin, wing) swing about their anchor.</summary>
        public static bool IsRigid(float g) { return (g > 1.5f && g < 2.5f) || g > 3.5f; }

        public static SpeciesGeometry Build(SpeciesData sp, ShapeData shape, SpeciesCoreOptions opts, bool buildCore)
        {
            if (sp == null) throw new ArgumentNullException("sp");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var g = new SpeciesGeometry { key = sp.key };
            g.by0 = sp.bounds != null && sp.bounds.Length >= 4 ? sp.bounds[1] : sp.spineY0;
            g.len = sp.bounds != null && sp.bounds.Length >= 4 ? sp.bounds[3] - sp.bounds[1] : sp.spineLength;
            if (!(g.len > 0)) g.len = 1;
            g.span = sp.bounds != null && sp.bounds.Length >= 4 ? sp.bounds[2] - sp.bounds[0] : g.len;

            int np = sp.parts.Count;
            var strokes = StrokesByPart(sp, np);
            var fillSegs = (sp.strokes == null || sp.strokes.Count == 0) && HasFill(sp);

            // bones: one per rigid part, in part order
            g.boneOfPart = new int[np];
            var bones = new List<RigidBone>();
            for (int pi = 0; pi < np; pi++)
            {
                var p = sp.parts[pi];
                if (!IsRigid(p.group)) { g.boneOfPart[pi] = -1; continue; }
                g.boneOfPart[pi] = bones.Count;
                double ax = At(p.anchor, 0), ay = At(p.anchor, 1), sd = 0, sx = 0, sy = 0; int n = 0;
                List<double[]> own;
                if (strokes.TryGetValue(pi, out own))
                    foreach (var pl in own) for (int i = 0; i + 1 < pl.Length; i += 2) { sd += JsMath.Hypot(pl[i] - ax, pl[i + 1] - ay); sx += pl[i]; sy += pl[i + 1]; n++; }
                if (n == 0 && fillSegs)
                    for (int i = 0; i + 2 < sp.fill.verts.Length; i += 3)
                        if ((int)Math.Round(sp.fill.verts[i + 2]) == pi) { double x = sp.fill.verts[i], y = sp.fill.verts[i + 1]; sd += JsMath.Hypot(x - ax, y - ay); sx += x; sy += y; n++; }
                bones.Add(new RigidBone { part = pi, reach = n > 0 ? (float)(sd / n) : 0f, centreX = n > 0 ? (float)(sx / n) : (float)ax, centreY = n > 0 ? (float)(sy / n) : (float)ay });
            }
            g.bones = bones.ToArray();
            g.rigidAsBones = opts != null && opts.rigidAsBones;
            g.modeOfPart = new float[np];
            for (int pi = 0; pi < np; pi++) g.modeOfPart[pi] = g.boneOfPart[pi] < 0 ? -1f : (g.rigidAsBones ? g.boneOfPart[pi] : -2f);

            BuildLines(sp, g, fillSegs);
            if (buildCore) g.core = ComputeCore(sp, shape, opts ?? new SpeciesCoreOptions(), g, strokes);
            g.buildMs = watch.Elapsed.TotalMilliseconds;
            return g;
        }

        // ---- shared ------------------------------------------------------------------------------------------------------

        static double At(float[] a, int i) { return a != null && i < a.Length ? a[i] : 0; }
        static bool HasFill(SpeciesData sp) { return sp.fill != null && sp.fill.verts != null && sp.fill.tris != null && sp.fill.tris.Length >= 3 && sp.fill.verts.Length >= 9; }

        // The drawing per part, as the web's strokesOf() gives it: flat polylines, a closed one ending where it starts.
        // APPROXIMATION: the web reads these back out of its ribbon triangles (readStrokes), which can chain two strokes of a part that
        // touch at a point into one; here the exported strokes are used as they are (the exporter decodes the same sp.strokes).
        static Dictionary<int, List<double[]>> StrokesByPart(SpeciesData sp, int np)
        {
            var map = new Dictionary<int, List<double[]>>();
            if (sp.strokes == null) return map;
            foreach (var s in sp.strokes)
            {
                if (s == null || s.pts == null) continue;
                int n = s.pts.Length / 2;
                if (n < 2 || (s.closed && n < 3)) continue;          // ecology-species.js build(): such runs make no ribbon
                if (s.part < 0 || s.part >= np) continue;
                bool shut = s.closed && !(s.pts[0] == s.pts[n * 2 - 2] && s.pts[1] == s.pts[n * 2 - 1]);
                var pl = new double[(n + (shut ? 1 : 0)) * 2];
                for (int i = 0; i < n * 2; i++) pl[i] = s.pts[i];
                if (shut) { pl[n * 2] = s.pts[0]; pl[n * 2 + 1] = s.pts[1]; }
                List<double[]> list;
                if (!map.TryGetValue(s.part, out list)) map.Add(s.part, list = new List<double[]>());
                list.Add(pl);
            }
            return map;
        }

        // ---- lines -------------------------------------------------------------------------------------------------------

        static void BuildLines(SpeciesData sp, SpeciesGeometry g, bool fillSegs)
        {
            int np = sp.parts.Count;
            if (sp.strokes != null)
                foreach (var s in sp.strokes)
                {
                    if (s == null || s.pts == null || s.part < 0 || s.part >= np) continue;
                    int n = s.pts.Length / 2;
                    if (n < 2 || (s.closed && n < 3)) continue;
                    Ribbon(sp, g, s.part, s.pts, n, s.closed);
                }
            if (fillSegs)
            {
                // a species with no line art (jelly, puffer, dragon): the rim of its fill is its line (web buildOutline: edges one
                // triangle uses, each its own quad with the edge's normal — no mitre)
                var V = sp.fill.verts; var I = sp.fill.tris; int nv = V.Length / 3;
                var count = new Dictionary<long, int>(); var order = new List<long>(); var first = new Dictionary<long, long>();
                for (int t = 0; t + 2 < I.Length; t += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        int a = I[t + e], b = I[t + (e + 1) % 3];
                        if (a < 0 || b < 0 || a >= nv || b >= nv) continue;
                        long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                        int c;
                        if (count.TryGetValue(k, out c)) count[k] = c + 1; else { count.Add(k, 1); order.Add(k); first.Add(k, ((long)a << 32) | (uint)b); }
                    }
                var L = g.lines;
                foreach (long k in order)
                {
                    if (count[k] != 1) continue;
                    long ab = first[k];   // the edge as the triangle wound it (web edgeAB)
                    int a = (int)(ab >> 32), b = (int)(ab & 0xffffffffL);
                    int pa = (int)Math.Round(V[a * 3 + 2]), pb = (int)Math.Round(V[b * 3 + 2]);
                    if (pa < 0 || pa >= np || pb < 0 || pb >= np) continue;
                    float ax = V[a * 3], ay = V[a * 3 + 1], bx = V[b * 3], by = V[b * 3 + 1];
                    double dx = bx - ax, dy = by - ay, d = JsMath.Hypot(dx, dy); if (d == 0) d = 1;
                    dx /= d; dy /= d;
                    float nx = (float)-dy, ny = (float)dx;
                    int v0 = L.pos.Count;
                    Vertex(sp, g, pa, ax, ay, nx, ny); Vertex(sp, g, pa, ax, ay, -nx, -ny);     // each end keeps its own part, as on the web
                    Vertex(sp, g, pb, bx, by, nx, ny); Vertex(sp, g, pb, bx, by, -nx, -ny);
                    L.idx.Add(v0); L.idx.Add(v0 + 2); L.idx.Add(v0 + 1);
                    L.idx.Add(v0 + 1); L.idx.Add(v0 + 2); L.idx.Add(v0 + 3);
                    L.segments++;
                }
            }
        }

        // One stroke as one ribbon: ecology-species.js SPECIES_LINES build(), line for line. Every point twice, the two pushed apart
        // along the mitre of the directions in and out of the point (no longer than 2.5 widths, and at a hairpin just the normal).
        static void Ribbon(SpeciesData sp, SpeciesGeometry g, int part, float[] P, int n, bool closed)
        {
            var L = g.lines;
            int bas = L.pos.Count;
            for (int i = 0; i < n; i++)
            {
                int ip = closed ? (i - 1 + n) % n : Math.Max(0, i - 1), inx = closed ? (i + 1) % n : Math.Min(n - 1, i + 1);
                double ax, ay, bx, by;   // the directions in and out of the point
                if (i == 0 && !closed) { ax = P[2] - P[0]; ay = P[3] - P[1]; } else { ax = P[i * 2] - P[ip * 2]; ay = P[i * 2 + 1] - P[ip * 2 + 1]; }
                if (i == n - 1 && !closed) { bx = P[(n - 1) * 2] - P[(n - 2) * 2]; by = P[(n - 1) * 2 + 1] - P[(n - 2) * 2 + 1]; }
                else { bx = P[inx * 2] - P[i * 2]; by = P[inx * 2 + 1] - P[i * 2 + 1]; }
                double l = JsMath.Hypot(ax, ay); if (l == 0) l = 1; ax /= l; ay /= l;
                l = JsMath.Hypot(bx, by); if (l == 0) l = 1; bx /= l; by /= l;
                double nx = -(ay + by), ny = ax + bx; l = JsMath.Hypot(nx, ny);
                if (l < 1e-6) { nx = -by; ny = bx; }
                else { nx /= l; ny /= l; double c = nx * -by + ny * bx, m = Math.Min(2.5, 1 / Math.Max(0.2, c)); nx *= m; ny *= m; }
                Vertex(sp, g, part, P[i * 2], P[i * 2 + 1], (float)nx, (float)ny);
                Vertex(sp, g, part, P[i * 2], P[i * 2 + 1], (float)-nx, (float)-ny);
            }
            int segs = closed ? n : n - 1;
            for (int i = 0; i < segs; i++)
            {
                int p = bas + 2 * i, q = bas + 2 * ((i + 1) % n);
                L.idx.Add(p); L.idx.Add(p + 1); L.idx.Add(q);
                L.idx.Add(q); L.idx.Add(p + 1); L.idx.Add(q + 1);
            }
            L.segments += segs;
        }

        // one ribbon vertex (Render/README.md "Vertex layout: Forge/CreatureLines")
        static void Vertex(SpeciesData sp, SpeciesGeometry g, int part, float x, float y, float nx, float ny)
        {
            var L = g.lines; var p = sp.parts[part];
            float mode = g.modeOfPart[part];
            Vector3 pos; float s;
            if (mode != -1f)
            {
                // rigid: relative to the anchor, riding the spine where the part does (web: frame3((R.w - uBY0) / uLEN), p - anchor)
                pos = new Vector3(x - (float)At(p.anchor, 0), y - (float)At(p.anchor, 1), 0f);
                s = (p.spineY - g.by0) / g.len;
            }
            else
            {
                // body: across only; the point's own y places it on the spine (web: frame3((p.y - uBY0) / uLEN), L * p.x)
                pos = new Vector3(x, 0f, 0f);
                s = (y - g.by0) / g.len;
            }
            // web vG = clamp((aPos.y - B.x) / max(1.0, B.y - B.x), 0, 1): the part's hi-to-lo colour ramp
            float g0 = (float)At(p.grad, 0), gd = Mathf.Max(1f, (float)At(p.grad, 1) - g0);
            L.pos.Add(pos);
            L.uv0.Add(new Vector4(s, part, mode, Mathf.Clamp01((y - g0) / gd)));
            L.uv2.Add(new Vector4(nx, ny, 0f, 0f));
            L.uv3.Add(new Vector4((y - g.by0) / g.len, 0f, 0f, 0f));   // web vS: the point's own place down the body, rigid or not
        }

        // ---- the rig for the GPU (ForgeDeform.hlsl ForgePart / ForgeRig) ------------------------------------------------------

        /// <summary>The species' part table as the web uploads it (uParts): one row a part, in part order.</summary>
        public static Forge.Render.ForgePartGpu[] RigParts(SpeciesData sp)
        {
            int np = sp.parts != null ? sp.parts.Count : 0;
            var rows = new Forge.Render.ForgePartGpu[np];
            for (int i = 0; i < np; i++)
            {
                var p = sp.parts[i];
                rows[i] = new Forge.Render.ForgePartGpu
                {
                    A = new Vector4(p.group, p.sideSign, (float)At(p.anchor, 0), (float)At(p.anchor, 1)),
                    B = new Vector4((float)At(p.grad, 0), (float)At(p.grad, 1), (float)At(p.tex1, 0), (float)At(p.tex1, 1)),
                    R = new Vector4(p.beatAmp, p.phase, p.parent, p.spineY),
                    pose = new Vector4((float)At(p.pose, 0), (float)At(p.pose, 1), (float)At(p.pose, 2), (float)At(p.pose, 3)),
                };
            }
            return rows;
        }

        /// <summary>The species' rig constants (web uBY0, uLEN, uKeyT, uKeyN, uWing = ES.WING[key] || 0.25).</summary>
        public static Forge.Render.ForgeRigGpu Rig(SpeciesData sp, SpeciesGeometry g)
        {
            int kn = sp.keyT != null ? Math.Min(4, sp.keyT.Length) : 0;
            return new Forge.Render.ForgeRigGpu
            {
                keyT = new Vector4((float)At(sp.keyT, 0), (float)At(sp.keyT, 1), (float)At(sp.keyT, 2), (float)At(sp.keyT, 3)),
                by0 = g.by0, len = g.len, wing = sp.wing > 0f ? sp.wing : 0.25f, keyN = kn,
            };
        }

        // ---- core: ecology-render.js computeCore(), line for line where it matters ------------------------------------------

        sealed class Edge { public int n, a, b; public long ka, kb; }
        sealed class Baked { public double[] P; public int[] I; public double[] N; public double bx, by; }

        static long Quant(double x, double y) { return ((long)(int)JsMath.Round(x * 4) << 32) ^ (uint)(int)JsMath.Round(y * 4); }

        static CoreData ComputeCore(SpeciesData sp, ShapeData SH, SpeciesCoreOptions opts, SpeciesGeometry g, Dictionary<int, List<double[]>> strokes)
        {
            double LEN = g.len, SPAN = g.span;
            int np = sp.parts.Count;
            bool hasFill = HasFill(sp);
            float[] fillV = hasFill ? sp.fill.verts : new float[0];
            int[] fillI = hasFill ? sp.fill.tris : new int[0];
            var tris = new Dictionary<int, List<int>>();
            for (int t = 0; t + 2 < fillI.Length; t += 3)
            {
                int pi = (int)JsMath.Round(fillV[fillI[t] * 3 + 2]);
                List<int> a;
                if (!tris.TryGetValue(pi, out a)) tris.Add(pi, a = new List<int>());
                a.Add(fillI[t]); a.Add(fillI[t + 1]); a.Add(fillI[t + 2]);
            }
            var fixedOutlines = new Dictionary<int, List<double[]>>();   // outlines closed for a part whose drawing leaves it open (core-outlines.json)
            if (sp.coreOutlines != null)
                foreach (var co in sp.coreOutlines)
                {
                    if (co == null || co.outline == null || co.outline.Length < 6) continue;
                    var pl = new double[co.outline.Length]; for (int i = 0; i < pl.Length; i++) pl[i] = co.outline[i];
                    List<double[]> l;
                    if (!fixedOutlines.TryGetValue(co.part, out l)) fixedOutlines.Add(co.part, l = new List<double[]>());
                    l.Add(pl);
                }

            var outv = new List<double>();   // x, y, part, height, nx, ny, nz
            var idx = new List<int>();
            var core = new CoreData(); var tally = core.tally; tally.parts = np;
            var bakes = new Dictionary<string, Baked>(StringComparer.Ordinal);
            bool shHas = SH != null;
            double CAP = (shHas ? SH.cap : 0.07) * LEN;
            if (!(CAP > 0)) CAP = 0.07 * LEN;
            double H = 0; int nv = 0;

            for (int pi = 0; pi < np; pi++)
            {
                var rp = sp.parts[pi];
                ShapePartData ps = null;
                if (shHas && SH.parts != null) foreach (var q in SH.parts) if (q != null && q.name == rp.id) { ps = q; break; }
                string psAs = ps != null ? (ps.@as ?? "") : "";
                if (psAs == "lines") { tally.lines++; continue; }   // left as its drawing
                bool isRigid = IsRigid(rp.group);
                if (isRigid)
                {
                    tally.rigid++;
                    // web: (SH.wings ?? opts.wings) === false. A species' own shape wins; without one, the option; default solid
                    bool wingsOff = (shHas && SpeciesDef.Has(SH.present, "wings")) ? !SH.wings : (opts.wings.HasValue ? !opts.wings.Value : (shHas && !SH.wings));
                    if (wingsOff && psAs != "solid") continue;
                }
                List<int> T; if (!tris.TryGetValue(pi, out T)) T = new List<int>();
                var loops = new List<double[]>();
                // the rim of the fill: edges used by one triangle, by position (the fill repeats vertices), chained into loops
                if (T.Count > 0)
                {
                    var E = new Dictionary<string, Edge>(StringComparer.Ordinal); var Eo = new List<Edge>();
                    for (int t = 0; t < T.Count; t += 3)
                        for (int e = 0; e < 3; e++)
                        {
                            int a = T[t + e], b = T[t + (e + 1) % 3];
                            long ka = Quant(fillV[a * 3], fillV[a * 3 + 1]), kb = Quant(fillV[b * 3], fillV[b * 3 + 1]);
                            if (ka == kb) continue;
                            string k = ka < kb ? ka + "|" + kb : kb + "|" + ka;
                            Edge h;
                            if (E.TryGetValue(k, out h)) h.n++;
                            else { h = new Edge { n = 1, a = a, b = b, ka = ka, kb = kb }; E.Add(k, h); Eo.Add(h); }
                        }
                    var nx = new Dictionary<long, List<Edge>>();
                    foreach (var e in Eo)
                        if (e.n == 1)
                        {
                            List<Edge> l;
                            if (!nx.TryGetValue(e.ka, out l)) nx.Add(e.ka, l = new List<Edge>()); l.Add(e);
                            if (!nx.TryGetValue(e.kb, out l)) nx.Add(e.kb, l = new List<Edge>()); l.Add(e);
                        }
                    var used = new HashSet<Edge>();
                    foreach (var e0 in Eo)
                    {
                        if (e0.n != 1 || used.Contains(e0)) continue;
                        var pts = new List<double> { fillV[e0.a * 3], fillV[e0.a * 3 + 1] };
                        long at = e0.kb; int vi = e0.b;
                        used.Add(e0);
                        for (int guard = 0; guard < 20000; guard++)
                        {
                            pts.Add(fillV[vi * 3]); pts.Add(fillV[vi * 3 + 1]);
                            if (at == e0.ka) break;
                            Edge nxt = null; List<Edge> l;
                            if (nx.TryGetValue(at, out l)) foreach (var q in l) if (!used.Contains(q)) { nxt = q; break; }
                            if (nxt == null) break;
                            used.Add(nxt);
                            if (nxt.ka == at) { at = nxt.kb; vi = nxt.b; } else { at = nxt.ka; vi = nxt.a; }
                        }
                        if (pts.Count >= 8) loops.Add(pts.ToArray());
                    }
                }
                List<double[]> own; if (!strokes.TryGetValue(pi, out own)) own = new List<double[]>();
                List<double[]> drawn = own, fx;
                if (fixedOutlines.TryGetValue(pi, out fx)) { drawn = new List<double[]>(fx); drawn.AddRange(own); }
                var tries = new List<List<double[]>>();
                if (drawn.Count > 0) tries.Add(drawn);
                if (loops.Count > 0) tries.Add(loops);
                if (tries.Count == 0) { tally.open++; continue; }

                double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
                foreach (var l in tries[0])
                    for (int i = 0; i + 1 < l.Length; i += 2)
                    {
                        x0 = Math.Min(x0, l[i]); x1 = Math.Max(x1, l[i]);
                        y0 = Math.Min(y0, l[i + 1]); y1 = Math.Max(y1, l[i + 1]);
                    }
                bool psThick = ps != null && SpeciesDef.Has(ps.present, "thick");
                if (psAs != "solid" && (psAs == "tube" || Math.Min(x1 - x0, y1 - y0) < 0.012 * LEN))
                {
                    // a thread (a barbel, a tendril): too thin to round from its outline, so a thin tube is run along each of its strokes
                    double r = Math.Max(0.003 * LEN, Math.Min(0.008 * LEN, Math.Min(x1 - x0, y1 - y0) * 0.5)) * (psThick ? ps.thick : 1);
                    const int SIDES = 6;
                    int made = 0;
                    foreach (var pl in tries[0])
                    {
                        int m = pl.Length / 2, st = Math.Max(1, (int)Math.Ceiling(m / 48.0));
                        var pts = new List<double[]>();
                        for (int i = 0; i < m; i += st) pts.Add(new[] { pl[i * 2], pl[i * 2 + 1] });
                        var last = new[] { pl[m * 2 - 2], pl[m * 2 - 1] };
                        if (pts[pts.Count - 1][0] != last[0] || pts[pts.Count - 1][1] != last[1]) pts.Add(last);
                        if (pts.Count < 2) continue;
                        int bas = nv;
                        for (int q = 0; q < pts.Count; q++)
                        {
                            var a = pts[Math.Max(0, q - 1)]; var b = pts[Math.Min(pts.Count - 1, q + 1)];
                            double tx = b[0] - a[0], ty = b[1] - a[1];
                            double tl = JsMath.Hypot(tx, ty); if (tl == 0) tl = 1;
                            tx /= tl; ty /= tl;
                            double taper = q == 0 || q == pts.Count - 1 ? 0.35 : 1;
                            for (int k2 = 0; k2 < SIDES; k2++)
                            {
                                double an = (double)k2 / SIDES * Math.PI * 2, c = Math.Cos(an), sn = Math.Sin(an);
                                Push(outv, pts[q][0] - ty * c * r * taper, pts[q][1] + tx * c * r * taper, pi, sn * r * taper, -ty * c, tx * c, sn);
                            }
                            nv += SIDES;
                        }
                        for (int q = 0; q + 1 < pts.Count; q++)
                            for (int k2 = 0; k2 < SIDES; k2++)
                            {
                                int a = bas + q * SIDES + k2, b = bas + q * SIDES + (k2 + 1) % SIDES, c = a + SIDES, d = b + SIDES;
                                idx.Add(a); idx.Add(b); idx.Add(c); idx.Add(b); idx.Add(d); idx.Add(c);
                            }
                        made++;
                        H = Math.Max(H, r);
                    }
                    if (made > 0) tally.thin++; else tally.open++;
                    continue;
                }
                if (x1 - x0 > 0.9 * SPAN && y1 - y0 > 0.9 * LEN) { tally.frame++; continue; }   // as big as the whole creature: a frame round it, not a body

                // what PartSolid is asked for: the part's own setting, else the species', else the tank's
                string modeS = ps != null && !string.IsNullOrEmpty(ps.mode) ? ps.mode : (shHas && !string.IsNullOrEmpty(SH.mode) ? SH.mode : "belly");
                double thick = psThick ? ps.thick : (shHas && SpeciesDef.Has(SH.present, "thick") ? SH.thick : (opts.thick ?? (shHas ? SH.thick : 0.7)));
                double inner = ps != null && SpeciesDef.Has(ps.present, "inner") ? ps.inner : (shHas ? SH.inner : 0.2);
                double crease = ps != null && SpeciesDef.Has(ps.present, "crease") ? ps.crease : (shHas ? SH.crease : 0.3);
                double edge = ps != null && SpeciesDef.Has(ps.present, "edge") ? ps.edge : (shHas ? SH.edge : 0.05);
                double rk = ps != null && SpeciesDef.Has(ps.present, "res") ? ps.res : (shHas && SH.res > 0 ? SH.res : 1);
                string bk = "#" + modeS + "," + R(thick) + "," + R(inner) + "," + R(crease) + "," + R(edge) + "," + R(rk);

                // the same drawing again in this species (a repeated segment or stud), or its mirror (the other side's part): its solid is reused, moved, or flipped
                string kA = ShapeKey(tries[0], false, x0, x1, y0) + bk;
                Baked seen; bool flip = false;
                if (!bakes.TryGetValue(kA, out seen))
                {
                    if (bakes.TryGetValue(ShapeKey(tries[0], true, x0, x1, y0) + bk, out seen)) flip = true;
                }
                if (seen != null)
                {
                    tally.cored++; tally.reused++;
                    var P = seen.P; var N = seen.N; int n = P.Length / 3;
                    for (int i = 0; i < n; i++)
                    {
                        double u = P[i * 3] - seen.bx;
                        Push(outv, flip ? x1 - u : x0 + u, y0 + P[i * 3 + 1] - seen.by, pi, P[i * 3 + 2], flip ? -N[i * 3] : N[i * 3], N[i * 3 + 1], N[i * 3 + 2]);
                        H = Math.Max(H, Math.Abs(P[i * 3 + 2]));
                    }
                    for (int t = 0; t < seen.I.Length; t++) idx.Add(seen.I[t] + nv);
                    nv += n;
                    continue;
                }

                SolidResult so = null; bool hadOutline = false;
                foreach (var polys in tries)
                {
                    try
                    {
                        // joining loose strokes into an outline costs the square of their number: not for a drawing of a thousand strokes
                        var part = KitPartReader.ReadPolylines(polys, new ReadOptions { join = polys.Count <= 240 });
                        if (part.outer.Count > 0)
                        {
                            hadOutline = true;
                            double big = Math.Max(x1 - x0, y1 - y0);
                            double baseRes = opts.res ?? (opts.light ? Math.Max(14, Math.Min(40, 40 * Math.Sqrt(big / (0.25 * LEN)))) : 40);
                            so = PartSolid.Build(part, new SolidOptions
                            {
                                mode = SolidOptions.ParseMode(modeS), thick = thick, inner = inner, crease = crease, edge = edge,
                                res = Math.Max(8, JsMath.Round(rk * baseRes)),
                                grid = opts.grid ?? 224 * Math.Sqrt(big / (0.25 * LEN)),   // a part a quarter of the body long or more gets the full 224 cells
                                lines = false,                                               // the drawing laid on the surface is not used here
                            });
                            if (so != null && (so.empty || so.positions == null || so.positions.Length == 0)) so = null;
                        }
                    }
                    catch (Exception) { so = null; }
                    if (so != null) { if (ReferenceEquals(polys, drawn)) tally.fromLines++; break; }
                }
                if (so == null && !hadOutline) { tally.open++; tally.openParts.Add(pi); continue; }
                if (so == null) { tally.failed++; continue; }
                tally.cored++;
                {
                    var P = so.positions; var I = so.indices; int n = P.Length / 3; var N = new double[n * 3];
                    // no deeper than CAP (7% of the body's length): a wide plate would otherwise swell into a slab as deep as it is wide
                    double zm = 0;
                    for (int i = 2; i < P.Length; i += 3) zm = Math.Max(zm, Math.Abs(P[i]));
                    if (zm > CAP) { float zk = (float)(CAP / zm); for (int i = 2; i < P.Length; i += 3) P[i] *= zk; }
                    if (isRigid)
                    {
                        // a wing or fin is a membrane, not a body
                        float wk = (float)(shHas && SpeciesDef.Has(SH.present, "wingThick") ? SH.wingThick : (opts.wingThick ?? (shHas && SH.wingThick > 0 ? SH.wingThick : 0.3)));
                        for (int i = 2; i < P.Length; i += 3) P[i] *= wk;
                    }
                    for (int t = 0; t + 2 < I.Length; t += 3)
                    {
                        int a = I[t] * 3, b = I[t + 1] * 3, c = I[t + 2] * 3;   // normals in (sheet x, sheet y, height): sheet y is cy - Y
                        double ux = P[b] - P[a], uy = -(P[b + 1] - P[a + 1]), uz = P[b + 2] - P[a + 2],
                               vx = P[c] - P[a], vy = -(P[c + 1] - P[a + 1]), vz = P[c + 2] - P[a + 2];
                        double qx = uy * vz - uz * vy, qy = uz * vx - ux * vz, qz = ux * vy - uy * vx;
                        N[a] += qx; N[a + 1] += qy; N[a + 2] += qz;
                        N[b] += qx; N[b + 1] += qy; N[b + 2] += qz;
                        N[c] += qx; N[c + 1] += qy; N[c + 2] += qz;
                    }
                    var Q = new double[n * 3]; var M = new double[n * 3];   // kept for a repeat: each point's (x, y, height) and normal, as placed here
                    for (int i = 0; i < n; i++)
                    {
                        double ax = N[i * 3], ay = N[i * 3 + 1], az = N[i * 3 + 2];
                        double l = JsMath.Hypot(ax, ay, az); if (l == 0) l = 1;
                        ax /= l; ay /= l; az /= l;
                        if (az * P[i * 3 + 2] < 0) { ax = -ax; ay = -ay; az = -az; }   // outward: away from the plane
                        double X = so.cx + P[i * 3], Y = so.cy - P[i * 3 + 1], Z = P[i * 3 + 2];
                        Push(outv, X, Y, pi, Z, ax, ay, az);
                        Q[i * 3] = X; Q[i * 3 + 1] = Y; Q[i * 3 + 2] = Z;
                        M[i * 3] = ax; M[i * 3 + 1] = ay; M[i * 3 + 2] = az;
                        H = Math.Max(H, Math.Abs(Z));
                    }
                    bakes[kA] = new Baked { P = Q, I = I, N = M, bx = x0, by = y0 };
                    for (int t = 0; t < I.Length; t++) idx.Add(I[t] + nv);
                    nv += n;
                }
            }

            // the web's (x, y, part, height, normal) record into the Unity layout (Render/README.md "Vertex layout: Forge/CreatureCore")
            for (int v = 0; v < nv; v++)
            {
                int o = v * 7;
                float x = (float)outv[o], y = (float)outv[o + 1], h = (float)outv[o + 3];
                int pi = (int)outv[o + 2];
                var n3 = new Vector3((float)outv[o + 4], (float)outv[o + 5], (float)outv[o + 6]);
                var rp = sp.parts[pi];
                float mode = g.modeOfPart[pi];
                if (mode != -1f)
                {
                    core.pos.Add(new Vector3(x - (float)At(rp.anchor, 0), y - (float)At(rp.anchor, 1), h));
                    core.uv0.Add(new Vector4((rp.spineY - g.by0) / g.len, pi, mode, 0f));
                }
                else
                {
                    core.pos.Add(new Vector3(x, 0f, h));
                    core.uv0.Add(new Vector4((y - g.by0) / g.len, pi, -1f, 0f));
                }
                core.nrm.Add(n3);
                core.uv1.Add(new Vector4(x / g.len, (y - g.by0) / g.len, h / g.len, 0f));   // web vP3 = vec3(aPos.x, aPos.y - uBY0, aH) / uLEN
            }
            core.idx = idx;
            core.H = (float)H;
            tally.partTris = new int[np];
            for (int t = 0; t + 2 < idx.Count; t += 3) { int pi = (int)core.uv0[idx[t]].y; if (pi >= 0 && pi < np) tally.partTris[pi]++; }
            return core;
        }

        static void Push(List<double> o, double x, double y, int part, double h, double nx, double ny, double nz)
        {
            o.Add(x); o.Add(y); o.Add(part); o.Add(h); o.Add(nx); o.Add(ny); o.Add(nz);
        }

        static string R(double v) { return v.ToString("R", System.Globalization.CultureInfo.InvariantCulture); }

        // web: tries[0].map(f => rounded points relative to the box, optionally mirrored).sort().join('|')
        static string ShapeKey(List<double[]> polys, bool mirror, double x0, double x1, double y0)
        {
            var keys = new List<string>(polys.Count);
            var sb = new StringBuilder();
            foreach (var f in polys)
            {
                sb.Length = 0;
                for (int i = 0; i + 1 < f.Length; i += 2)
                {
                    sb.Append((long)JsMath.Round(mirror ? x1 - f[i] : f[i] - x0)).Append(',').Append((long)JsMath.Round(f[i + 1] - y0)).Append(';');
                }
                keys.Add(sb.ToString());
            }
            keys.Sort(StringComparer.Ordinal);
            return string.Join("|", keys.ToArray());
        }

        // ---- meshes ------------------------------------------------------------------------------------------------------

        // The vertices are spine-frame offsets, so the mesh's own bounds mean nothing: the draw passes world bounds (CreatureGpuData.Draw).
        static readonly Bounds Huge = new Bounds(Vector3.zero, new Vector3(1e6f, 1e6f, 1e6f));

        public static Mesh LineMesh(SpeciesGeometry g, Mesh mesh = null)
        {
            var L = g.lines;
            if (mesh == null) mesh = new Mesh(); else mesh.Clear();
            mesh.name = "ForgeLines " + g.key;
            mesh.indexFormat = L.pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(L.pos);
            mesh.SetUVs(0, L.uv0);
            mesh.SetUVs(2, L.uv2);
            mesh.SetUVs(3, L.uv3);
            mesh.SetTriangles(L.idx, 0, false);
            mesh.bounds = Huge;
            mesh.UploadMeshData(false);
            return mesh;
        }

        public static Mesh CoreMesh(SpeciesGeometry g, Mesh mesh = null) { return CoreMesh(g, mesh, 1f); }

        /// <summary>
        /// The core with its heights scaled by rise (the web's render.edit.rise: 0 lies the fill flat, 1 is the solid as built). The Shape
        /// tab's Stages use it; the normals are left as built, as on the web (its uFlat only moves the vertices).
        /// </summary>
        public static Mesh CoreMesh(SpeciesGeometry g, Mesh mesh, float rise)
        {
            var C = g.core;
            if (C == null || C.pos.Count == 0) return null;
            if (mesh == null) mesh = new Mesh(); else mesh.Clear();
            mesh.name = "ForgeCore " + g.key;
            mesh.indexFormat = C.pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(Risen(C.pos, rise));
            mesh.SetNormals(C.nrm);
            mesh.SetUVs(0, C.uv0);
            mesh.SetUVs(1, C.uv1);
            mesh.SetTriangles(C.idx, 0, false);
            mesh.bounds = Huge;
            mesh.UploadMeshData(false);
            return mesh;
        }

        /// <summary>The core's points with their height (z, in every vertex mode) times rise. rise 1: the list itself.</summary>
        public static List<Vector3> Risen(List<Vector3> pos, float rise)
        {
            if (rise >= 0.9999f) return pos;
            var r = new List<Vector3>(pos.Count);
            float k = Mathf.Max(0f, rise);
            for (int i = 0; i < pos.Count; i++) { var p = pos[i]; r.Add(new Vector3(p.x, p.y, p.z * k)); }
            return r;
        }

        /// <summary>The core's edges, each once, as pairs of vertex indices (the web's wire index: every triangle's three edges).</summary>
        public static List<int> WireEdges(List<int> tris)
        {
            var seen = new HashSet<long>(); var e = new List<int>();
            for (int t = 0; t + 2 < tris.Count; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = tris[t + k], b = tris[t + (k + 1) % 3];
                    if (a == b) continue;
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (seen.Add(key)) { e.Add(a); e.Add(b); }
                }
            return e;
        }

        /// <summary>
        /// The mesh's edges over the solid (the web's render.edit.wire), in the layout Forge/CreatureLines reads but as LINE primitives:
        /// the core's own vertices with no mitre normal, so the line shader places each point and widens nothing (one pixel wide).
        /// null when there is no core.
        /// </summary>
        public static Mesh WireMesh(SpeciesGeometry g, Mesh mesh, float rise)
        {
            var C = g.core;
            if (C == null || C.pos.Count == 0) return null;
            if (mesh == null) mesh = new Mesh(); else mesh.Clear();
            mesh.name = "ForgeWire " + g.key;
            mesh.indexFormat = C.pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            int n = C.pos.Count;
            var uv0 = new List<Vector4>(n); var uv2 = new List<Vector4>(n); var uv3 = new List<Vector4>(n);
            for (int i = 0; i < n; i++)
            {
                var u = C.uv0[i];
                uv0.Add(new Vector4(u.x, u.y, u.z, 0f));            // g 0: the head end's colour all along
                uv2.Add(Vector4.zero);
                uv3.Add(new Vector4(C.uv1[i].y, 0f, 0f, 0f));
            }
            mesh.SetVertices(Risen(C.pos, rise));
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(2, uv2);
            mesh.SetUVs(3, uv3);
            mesh.SetIndices(WireEdges(C.idx).ToArray(), MeshTopology.Lines, 0, false);
            mesh.bounds = Huge;
            mesh.UploadMeshData(false);
            return mesh;
        }

        /// <summary>The ribbons of one part only, out of the species' line data (for lighting the picked part). null: the part has no lines.</summary>
        public static LineData PartLines(SpeciesGeometry g, int part)
        {
            var L = g.lines; var o = new LineData();
            var map = new Dictionary<int, int>();
            for (int t = 0; t + 2 < L.idx.Count; t += 3)
            {
                int a = L.idx[t];
                if ((int)(L.uv0[a].y + 0.5f) != part) continue;
                for (int k = 0; k < 3; k++)
                {
                    int v = L.idx[t + k], m;
                    if (!map.TryGetValue(v, out m))
                    {
                        m = o.pos.Count; map.Add(v, m);
                        o.pos.Add(L.pos[v]); o.uv0.Add(L.uv0[v]); o.uv2.Add(L.uv2[v]); o.uv3.Add(L.uv3[v]);
                    }
                    o.idx.Add(m);
                }
            }
            o.segments = o.idx.Count / 6;
            return o.pos.Count > 0 ? o : null;
        }

        public static Mesh PartLineMesh(SpeciesGeometry g, int part, Mesh mesh = null)
        {
            var L = part >= 0 ? PartLines(g, part) : null;
            if (L == null) return null;
            if (mesh == null) mesh = new Mesh(); else mesh.Clear();
            mesh.name = "ForgePick " + g.key + " " + part;
            mesh.indexFormat = L.pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(L.pos);
            mesh.SetUVs(0, L.uv0);
            mesh.SetUVs(2, L.uv2);
            mesh.SetUVs(3, L.uv3);
            mesh.SetTriangles(L.idx, 0, false);
            mesh.bounds = Huge;
            mesh.UploadMeshData(false);
            return mesh;
        }
    }
}
