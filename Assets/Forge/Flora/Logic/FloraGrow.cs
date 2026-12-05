// Forge.Flora.Logic: plants grown by rule. A port of packages/flora/flora-grow.js (FloraGrow), method for method, with the same
// constants and the same order of random draws, so a recipe and a seed give the same plant here as on the web.
//
// A recipe is data (FloraValue): { method, seed, ...numbers, key, name, kind, role, eco }. Five methods:
//   lsystem      a string rewritten by rules, then walked by a turtle (Lindenmayer; Prusinkiewicz and Lindenmayer 1990)
//   colonize     branches grow toward points scattered in a crown and use them up (Runions, Lane, Prusinkiewicz 2007);
//                a limb is as thick as what it carries (the pipe model, exponent 2.4)
//   phyllotaxis  one leaf every 137.5 degrees (Vogel 1979): a floor rosette, a head on a stalk, or a spiral of leaves up a stem
//   branching    stems that bear stems, each level with its own numbers (Honda 1971; Weber and Penn 1995; ez-tree: gnarl, force,
//                trellis), with clump, whorl and flare
//   tuft         one drawn shape repeated, each copy with its own lean, height and turn: grass
//
//   var def = FloraGrow.Grow(recipe, shapes);      // shapes: FloraLibrary.Shapes (the kit's plant parts and the drawn shapes)
//
// The random stream is Forge.Core.Rng (mulberry32, the web's own rng()), seeded as the web seeds it: (recipe.seed || 1) * 2654435761,
// taken as an unsigned 32-bit number. There is no Math.random anywhere in flora-grow.js.
//
// EXACTNESS. Whole-number results (which rule a bud took, how many points a crown got, which limb a twig joined, how many lines)
// come from the random stream and from + - * / and square roots, which are the same on every machine, so they match the web
// exactly. Coordinates pass through sin, cos, atan2, acos, exp and pow, which may differ from V8's in the last bit; a line's points
// are then rounded to whole thousandths, so they agree except where a value sits on a rounding edge (one unit).
// The statements below keep the web's order of operations on purpose: do not tidy the arithmetic.
using System;
using System.Collections.Generic;
using System.Text;
using Forge.Core;

namespace Forge.Flora
{
    public static class FloraGrow
    {
        const double TAU = FloraMath.TAU, DEG = FloraMath.DEG, GOLD = FloraMath.GOLD, PI = Math.PI;
        static double Sin(double x) { return FloraMath.Sin(x); }
        static double Cos(double x) { return FloraMath.Cos(x); }
        static double Hyp(double a, double b) { return FloraMath.Hypot(a, b); }
        static double Hyp(double a, double b, double c) { return FloraMath.Hypot(a, b, c); }

        /// <summary>The web's rng(seed): the seed as an unsigned 32-bit number, 1 when that is 0.</summary>
        public sealed class Rand
        {
            Rng r;
            public Rand(double seed)
            {
                double t = double.IsNaN(seed) || double.IsInfinity(seed) ? 0 : Math.Truncate(seed);
                double m = t - Math.Floor(t / 4294967296.0) * 4294967296.0;
                uint u = (uint)m; if (u == 0) u = 1;
                r = new Rng(u);
            }
            public double N() { return r.Next(); }
        }

        struct At { public double x, d, z; public At(double x, double d, double z) { this.x = x; this.d = d; this.z = z; } }
        struct LimbPt { public double x, d, z, r; public LimbPt(At a, double r) { x = a.x; d = a.d; z = a.z; this.r = r; } }
        sealed class Ln { public double[] p; public double[] f; public double r; public string id; public int still; }
        sealed class Limb { public LimbPt[] pts; public double r; public double step; }

        // ---- what a method draws into. A place is { x, d, z }: across, back, up. A direction is [x, d, z] ----
        sealed class Builder
        {
            public readonly List<Ln> L = new List<Ln>();
            public readonly List<Limb> M = new List<Limb>();
            readonly FloraShapes shapes;
            public Builder(FloraShapes s) { shapes = s; }

            // from a plane's angle round the upright (phi), a heading in it (th up from level) and a roll about that heading: the heading, and what is across it
            public static void Axes(double phi, double th, double roll, double[] H, double[] A)
            {
                double c = Cos(th), s = Sin(th), cp = Cos(phi), sp = Sin(phi), cr = Cos(roll), sr = Sin(roll);
                H[0] = c * cp; H[1] = c * sp; H[2] = s;
                A[0] = -s * cp * cr - sp * sr; A[1] = -s * sp * cr + cp * sr; A[2] = c * cr;
            }
            // a shape: its root at O, its length along H, its width along A; side -1 mirrors it; rank: when it grew; r: a stem's thickness, for a shape that fits it
            public void Put(string id, At O, double[] H, double[] A, double len, double side, double rank, double r)
            {
                var S = shapes.Shape(id); double m = side < 0 ? -1 : 1, bw = S.fit && r != 0 && !double.IsNaN(r) ? r * 1.12 : len;   // a fitted shape stands just proud of the solid stem, so its edges show
                foreach (var l in S.lines)
                {
                    var o = new double[l.Length];
                    for (int j = 0; j + 1 < l.Length; j += 2) { o[j] = l[j] * len; o[j + 1] = l[j + 1] * bw * m; }
                    L.Add(new Ln { p = o, f = new[] { O.x, O.d, O.z, H[0], H[1], H[2], A[0], A[1], A[2] }, r = rank, id = id });
                }
            }
            // the same, by angles: in the upright plane at phi, pointing th up from level, rolled about its own length
            public void Part(string id, At at, double phi, double th, double len, double side, double rank, double roll = 0, double r = 0)
            {
                var H = new double[3]; var A = new double[3]; Axes(phi, th, roll, H, A); Put(id, at, H, A, len, side, rank, r);
            }
            // a stem piece drawn twice, crossed, so it reads from every side
            public void Cross(string id, At at, double phi, double th, double len, double rank, double r = 0)
            {
                Part(id, at, phi, th, len, 1, rank, 0, r); Part(id, at, phi, th, len, 1, rank, PI / 2, r);
            }
            // a leaf to each side of a stem heading (phi, th): the pair's own plane is rolled about the stem, so roll 90 degrees lays them level
            public void Pair(string id, At at, double phi, double th, double roll, double la, double len, double rank)
            {
                var H = new double[3]; var A = new double[3]; Axes(phi, th, roll, H, A); double c = Cos(la), s = Sin(la);
                for (int q = 0; q < 2; q++)
                {
                    double g = q == 0 ? 1 : -1;
                    Put(id, at, new[] { H[0] * c + g * A[0] * s, H[1] * c + g * A[1] * s, H[2] * c + g * A[2] * s }, new[] { A[0] * c - g * H[0] * s, A[1] * c - g * H[1] * s, A[2] * c - g * H[2] * s }, len, g, rank, 0);
                }
            }
            // a plain line: points [u, z, ...] in the upright plane through the place (u along the plane from it, z up from the ground)
            public void Stroke(double[] pts, At at, double phi, double rank)
            {
                L.Add(new Ln { p = pts, f = new[] { at.x, at.d, 0, Cos(phi), Sin(phi), 0, 0, 0, 1 }, r = rank, still = 1 });
            }
            // from a place, a step of len in the plane phi at th up from level
            public static At Step(At at, double phi, double th, double len)
            {
                return new At(at.x + Cos(th) * Cos(phi) * len, at.d + Cos(th) * Sin(phi) * len, at.z + Sin(th) * len);
            }
            // a limb to be made solid: from its foot to its tip, r its thickness there
            public void AddLimb(LimbPt[] pts, double rank, double step) { if (pts.Length > 1) M.Add(new Limb { pts = pts, r = rank, step = step }); }
            // a line that is not part of the plant (a trellis bar): drawn, never made solid, never hidden
            public void Frame(double[] pts, At at, double phi) { Stroke(pts, at, phi, -1); L[L.Count - 1].still = 2; }
        }

        static string Pick(FloraValue v, Rand R)
        {
            if (v.IsList) { int n = v.Count; return v[(int)Math.Floor(R.N() * n) % n].AsString; }
            return v.IsNull ? null : v.AsString;
        }

        // ---- the record. Upright plants: thousandths of their height, from the foot. Flat ones (a floor rosette): thousandths of their width, no frames ----
        static PlantDef Finish(Builder B, FloraValue recipe, bool flat)
        {
            int nL = B.L.Count; var ord = new int[nL]; for (int i = 0; i < nL; i++) ord[i] = i;
            var src = B.L;
            Array.Sort(ord, (a, b) => { int c = src[a].r.CompareTo(src[b].r); return c != 0 ? c : a.CompareTo(b); });   // a stable sort, as the web's is
            var L = new Ln[nL]; for (int i = 0; i < nL; i++) L[i] = src[ord[i]];
            double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9, far = 0;
            var W = new float[nL][];
            for (int i = 0; i < nL; i++)
            {
                var l = L[i]; var f = l.f; var o = new float[l.p.Length / 2 * 3];
                for (int j = 0, q = 0; j + 1 < l.p.Length; j += 2, q += 3)
                {
                    double a = l.p[j], b = l.p[j + 1];
                    o[q] = (float)(f[0] + a * f[3] + b * f[6]); o[q + 1] = (float)(f[1] + a * f[4] + b * f[7]); o[q + 2] = (float)(f[2] + a * f[5] + b * f[8]);
                    x0 = Math.Min(x0, o[q]); x1 = Math.Max(x1, o[q]); y0 = Math.Min(y0, o[q + 2]); y1 = Math.Max(y1, o[q + 2]); far = Math.Max(far, Hyp(o[q], o[q + 1]));
                }
                W[i] = o;
            }
            // an upright plant is measured by its height, unless it lies so low that its width says more (fallen leaves)
            double k = 1000 / Math.Max(1e-6, flat ? Math.Max(x1 - x0, y1 - y0) : Math.Max(y1 - y0, far * 0.6)),
                   cx = flat ? (x0 + x1) / 2 : 0, bas = flat ? (y0 + y1) / 2 : y0;
            // which shapes are this plant's leaves (and blades, heads, tips): whatever its recipe names as one. The rest is wood
            var leafy = new HashSet<string>(StringComparer.Ordinal);
            Names(recipe, leafy); var lv = recipe["levels"]; for (int i = 0; i < lv.Count; i++) Names(lv[i], leafy);
            var lines = new List<int[]>(nL); var frame = new List<float>(nL * 9); var still = new List<byte>(nL); var ranks = new List<double>(nL); var role = new List<byte>(nL);
            var a2 = new List<int>(64); bool anyStill = false; int segs = 0;
            for (int i = 0; i < nL; i++)
            {
                var l = L[i]; var w = W[i]; a2.Clear();
                for (int j = 0, q = 0; j + 1 < l.p.Length; j += 2, q += 3)
                {
                    int x = (int)FloraMath.Round(flat ? (w[q] - cx) * k : l.p[j] * k), y = (int)FloraMath.Round(flat ? (w[q + 2] - bas) * k : l.p[j + 1] * k);
                    if (a2.Count < 2 || a2[a2.Count - 2] != x || a2[a2.Count - 1] != y) { a2.Add(x); a2.Add(y); }
                }
                if (a2.Count < 4) continue;
                lines.Add(a2.ToArray()); segs += a2.Count / 2 - 1; still.Add((byte)l.still); if (l.still != 0) anyStill = true; ranks.Add(l.r); role.Add((byte)(l.id != null && leafy.Contains(l.id) ? 1 : 0));
                var f = l.f;
                frame.Add((float)(f[0] * k)); frame.Add((float)(f[1] * k)); frame.Add((float)((f[2] - bas) * k));
                for (int q = 3; q < 9; q++) frame.Add((float)f[q]);
            }
            // limbs, in the same units: [x, depth, y, thickness, born] a point, born being how far through the growing (0 to 1) it appears
            float[][] limbs = null;
            if (!flat && B.M.Count > 0)
            {
                limbs = new float[B.M.Count][];
                for (int mi = 0; mi < limbs.Length; mi++)
                {
                    var m = B.M[mi]; var o = new float[m.pts.Length * 5];
                    for (int i = 0; i < m.pts.Length; i++)
                    {
                        var p = m.pts[i];
                        o[i * 5] = (float)((p.x - cx) * k); o[i * 5 + 1] = (float)(p.d * k); o[i * 5 + 2] = (float)((p.z - bas) * k); o[i * 5 + 3] = (float)(p.r * k);
                        o[i * 5 + 4] = (float)Born(ranks, m.r + i * m.step);
                    }
                    limbs[mi] = o;
                }
            }
            var eco = recipe["eco"].IsObject ? recipe["eco"].Clone() : FloraValue.NewObject();
            if (flat) eco.Set("flat", FloraValue.Of(true));
            string key = recipe.Str("key", null);
            return new PlantDef
            {
                key = key, name = recipe["name"].Truthy ? recipe["name"].AsString : key, kind = recipe["kind"].Truthy ? recipe["kind"].AsString : "food",
                role = recipe["role"].Truthy ? recipe["role"].AsString : "", eco = eco, kit = new string[0],   // the web's list of kit parts used is always empty (the line that fills it sits inside a comment)
                grown = recipe.Str("method", ""), flat = flat,
                wide = (int)FloraMath.Round(flat ? (x1 - x0) * k : 2 * far * k), tall = (int)FloraMath.Round((y1 - y0) * k), segs = segs,
                lines = lines.ToArray(), frame = flat ? null : frame.ToArray(), still = anyStill ? still.ToArray() : null, leafLine = role.ToArray(), limbs = limbs, recipe = recipe,
            };
        }
        static readonly string[] LeafKeys = { "leaf", "head", "heart", "tip", "shapes", "seedShape" };
        static void Names(FloraValue o, HashSet<string> leafy)
        {
            foreach (string k in LeafKeys)
            {
                var v = o[k]; if (!v.Truthy) continue;
                if (v.IsList) { for (int i = 0; i < v.Count; i++) leafy.Add(v[i].AsString); } else leafy.Add(v.AsString);
            }
        }
        static double Born(List<double> ranks, double r)
        {
            int a = 0, b = ranks.Count;
            while (a < b) { int m = (a + b) >> 1; if (ranks[m] < r) a = m + 1; else b = m; }
            return a / (double)Math.Max(1, ranks.Count);
        }

        // ---- 1. L-system: rewrite a string by rules, then a turtle walks it ----
        //   F a stem piece forward    + - turn in its plane    / twist the plane round the upright (by o.twist)    [ ] a side shoot: remember, come back
        //   L a leaf pair (o.leaf)    l one leaf, on the side last turned to    K a head (o.head)    ! shorter from here    any other letter: a bud, drawn as nothing
        //   A rule is a string, or a list of [chance, string] of which one is drawn each time.
        struct Turtle { public At at; public double phi, th, len, n, side; }
        static bool LSystem(FloraValue o, Rand R, Builder B)
        {
            string s = o.Str("axiom", ""); var rules = o["rules"]; double times = o.Num("n", 0);
            for (int i = 0; i < times; i++)
            {
                var sb = new StringBuilder(s.Length * 3);
                foreach (char ch in s)
                {
                    var r = rules[ch.ToString()];
                    if (r.IsNull) { sb.Append(ch); continue; }
                    if (r.IsString) { sb.Append(r.AsString); continue; }
                    double sum = 0; for (int q = 0; q < r.Count; q++) sum = sum + r[q][0].AsNumber;
                    double u = R.N() * sum; string got = r[r.Count - 1][1].AsString;
                    for (int q = 0; q < r.Count; q++) { if ((u -= r[q][0].AsNumber) <= 0) { got = r[q][1].AsString; break; } }
                    sb.Append(got);
                }
                s = sb.ToString(); if (s.Length > 6000) break;
            }
            if (o["close"].Truthy)      // the buds left at the end become a leaf pair or a head
            {
                string close = o["close"].AsString; var sb = new StringBuilder(s.Length);
                foreach (char ch in s) { if (!rules[ch.ToString()].IsNull) sb.Append(close); else sb.Append(ch); }
                s = sb.ToString();
            }
            double ang = o.NumOr("angle", 25) * DEG, jit = o.Num("jitter", 0.15);
            double radius = o.Num("radius", 0.11), lean = o.NumOr("lean", 0), twist = o.Num("twist", 137.5), shrink = o.Num("shrink", 0.8), shoot = o.Num("shoot", 0.7);
            double leafAngle = o.Num("leafAngle", 55), leafSize = o.Num("leafSize", 1.6), leafRoll = o.NumOr("leafRoll", 0), headSize = o.Num("headSize", 1.5);
            bool cross = !(o["cross"].Kind == FloraKind.Bool && !o["cross"].AsBool);
            FloraValue stem = o["stem"], leaf = o["leaf"], head = o["head"];
            var stack = new List<Turtle>();
            var T = new Turtle { at = new At(0, 0, 0), phi = 0, th = PI / 2, len = 1, n = 0, side = 1 };
            foreach (char ch in s)
            {
                if (ch == 'F')
                {
                    double len = T.len * (1 + (R.N() - 0.5) * jit); At a0 = T.at; double r = radius * T.len;
                    if (!cross) B.Part(Pick(stem, R), T.at, T.phi, T.th, len * 1.06, 1, T.n); else B.Cross(Pick(stem, R), T.at, T.phi, T.th, len * 1.06, T.n);
                    T.at = Builder.Step(T.at, T.phi, T.th, len);
                    B.AddLimb(new[] { new LimbPt(a0, r), new LimbPt(T.at, r * 0.9) }, T.n, 0); T.n += 1;
                    T.th += lean * DEG * Cos(T.th) + (R.N() - 0.5) * jit * 0.3;                                   // lean: a side shoot bends up (+) or droops (-) as it goes
                }
                else if (ch == '+' || ch == '-') { T.side = ch == '+' ? 1 : -1; T.th -= T.side * ang * (1 + (R.N() - 0.5) * jit); }
                else if (ch == '/') T.phi += twist * DEG;
                else if (ch == '!') T.len *= shrink;
                else if (ch == '[') { stack.Add(T); T.len *= shoot; }
                else if (ch == ']') { T = stack[stack.Count - 1]; stack.RemoveAt(stack.Count - 1); }
                else if (ch == 'L' || ch == 'l')
                {
                    double la = leafAngle * DEG, len = T.len * leafSize; string id = Pick(leaf, R);
                    if (ch == 'L') B.Pair(id, T.at, T.phi, T.th, leafRoll * DEG + (R.N() - 0.5) * 0.5, la, len, T.n + 0.5);
                    else B.Part(id, T.at, T.phi, T.th - la * T.side, len, T.side, T.n + 0.5, leafRoll * DEG + (R.N() - 0.5) * 0.5);      // one leaf, on the side the shoot last turned to
                }
                else if (ch == 'K') B.Cross(Pick(head, R), T.at, T.phi, T.th, T.len * headSize, T.n + 1);
            }
            return false;
        }

        // ---- 2. Space colonization: scatter points where the crown should be; every step each point pulls its nearest branch end toward it,
        //         and a point a branch has reached is used up. The limbs' thickness comes from what they carry (the pipe model) ----
        sealed class Node { public double px, py, pz; public int par; public List<int> kids = new List<int>(2); public double r, w; }
        struct Job { public int i; public At at; public double len; }
        static bool Colonize(FloraValue o, Rand R, Builder B)
        {
            double H = 1, h0 = o.Num("crownFrom", 0.35), rx = o.Num("spread", 0.42), di = o.Num("reach", 0.3), dk = o.Num("kill", 0.07), st = o.Num("step", 0.035);
            double cz = (h0 + H) / 2, rz = (H - h0) / 2; string crown = o.Str("crown", ""); double want = o.NumOr("points", 260);
            var pts = new List<double[]>();
            for (int tries = 0; pts.Count < want && tries < 20000; tries++)
            {
                double x = (R.N() * 2 - 1), d = (R.N() * 2 - 1), z = (R.N() * 2 - 1), q = x * x + d * d + z * z; if (q > 1) continue; double t = (z + 1) / 2;
                if (crown == "cone" && Hyp(x, d) > 1 - t) continue;                    // wide at the bottom, a point at the top
                if (crown == "umbrella" && (q < 0.45 || z < -0.1)) continue;           // a shell: the upper outside only
                if (crown == "lean" && x < -0.2 + z * 0.3) continue;                   // blown to one side
                pts.Add(new[] { x * rx, d * rx, cz + z * rz });
            }
            var N = new List<Node> { new Node { par = -1 } };
            double wander = o.Num("wander", 0.25), lift = o.Num("lift", 0.2);
            for (int i = 0, top = 0; i < 200; i++)
            {
                double m = 1e9; var tp = N[top];
                foreach (var a in pts) m = Math.Min(m, Hyp(a[0] - tp.px, a[1] - tp.py, a[2] - tp.pz));
                if (m < di) break;
                double nx = tp.px + (R.N() - 0.5) * st * wander, ny = tp.py + (R.N() - 0.5) * st * wander, nz = tp.pz + st;
                top = AddNode(N, top, nx, ny, nz);
            }
            var pullKeys = new List<int>(); var pullV = new Dictionary<int, double[]>();
            for (int it = 0; it < 160 && pts.Count > 0 && N.Count < 2600; it++)
            {
                pullKeys.Clear(); pullV.Clear();
                foreach (var a in pts)
                {
                    double dist; int b = Near(N, a, out dist); if (dist > di) continue;
                    var p = N[b]; double[] v;
                    if (!pullV.TryGetValue(b, out v)) { v = new double[3]; pullV[b] = v; pullKeys.Add(b); }
                    v[0] += (a[0] - p.px) / dist; v[1] += (a[1] - p.py) / dist; v[2] += (a[2] - p.pz) / dist;
                }
                if (pullKeys.Count == 0) break; int grew = 0;
                foreach (int b in pullKeys)
                {
                    var v = pullV[b]; v[2] += lift;
                    double l = Hyp(v[0], v[1], v[2]); if (l == 0 || double.IsNaN(l)) l = 1;
                    var p = N[b]; double qx = p.px + v[0] / l * st, qy = p.py + v[1] / l * st, qz = p.pz + v[2] / l * st;
                    bool close = false;
                    foreach (int kk in p.kids) { var c = N[kk]; if (Hyp(c.px - qx, c.py - qy, c.pz - qz) < st * 0.3) { close = true; break; } }
                    if (close) continue;
                    AddNode(N, b, qx, qy, qz); grew++;
                }
                if (grew == 0) break;
                for (int i = pts.Count - 1; i >= 0; i--) { double dist; Near(N, pts[i], out dist); if (dist < dk) pts.RemoveAt(i); }
            }
            // thickness: a tip is o.twig thick; a limb is as thick as what it carries, summed with the pipe exponent
            double e = o.Num("pipe", 2.4), r0 = o.Num("twig", 0.004);
            for (int i = N.Count - 1; i >= 0; i--)
            {
                var n = N[i];
                if (n.kids.Count > 0) { double s = 0; foreach (int kk in n.kids) s = s + FloraMath.Pow(N[kk].r, e); n.r = FloraMath.Pow(s, 1 / e); } else n.r = r0;
                double w = 1; foreach (int kk in n.kids) w = w + N[kk].w; n.w = w;
            }
            // limbs: from each start, follow the heaviest child; the others start limbs of their own. Each limb is drawn in one upright plane
            double thin = o.Num("thin", 0.007); var todo = new List<Job> { new Job { i = 0, at = new At(0, 0, 0), len = 0 } };
            double leafyP = o["leafy"].Truthy ? o["leafy"].AsNumber : 0, leaves = o.Num("leaves", 2), leafSize = o.Num("leafSize", 0.085), fruit = o["fruit"].Truthy ? o["fruit"].AsNumber : 0;
            FloraValue leaf = o["leaf"], head = o["head"];
            var chain = new List<int>();
            while (todo.Count > 0)
            {
                var job = todo[todo.Count - 1]; todo.RemoveAt(todo.Count - 1); chain.Clear(); chain.Add(job.i);
                for (int c = job.i; N[c].kids.Count > 0;)
                {
                    var kids = N[c].kids; int best = kids[0];
                    foreach (int kk in kids) if (N[kk].w > N[best].w) best = kk;
                    c = best; chain.Add(c);
                }
                int cn = chain.Count; Node na = N[chain[0]], nb = N[chain[cn - 1]];
                double phi = FloraMath.Atan2(nb.py - na.py, nb.px - na.px); if (double.IsNaN(phi)) phi = 0;
                double cp = Cos(phi), sp = Sin(phi);
                var U = new double[cn]; var Z = new double[cn]; At at = job.at;
                for (int j = 0; j < cn; j++) { var c = N[chain[j]]; U[j] = (c.px - na.px) * cp + (c.py - na.py) * sp; Z[j] = job.at.z + c.pz - na.pz; }
                for (int j = 0; j + 1 < cn; j += 4)
                {                          // in runs of four pieces, so it grows a run at a time
                    int end = Math.Min(cn - 1, j + 4), cnt = end - j + 1; var left = new double[cnt * 2]; var right = new double[cnt * 2]; var mid = new double[cnt * 2]; bool fat = true;
                    for (int q = j, w = 0; q <= end; q++, w += 2)
                    {
                        int p0 = Math.Max(0, q - 1), p1 = Math.Min(cn - 1, q + 1); double tx = U[p1] - U[p0], tz = Z[p1] - Z[p0], tl = Hyp(tx, tz), r = N[chain[q]].r;
                        if (tl == 0 || double.IsNaN(tl)) tl = 1;
                        if (r < thin) fat = false;
                        left[w] = U[q] - tz / tl * r; left[w + 1] = Z[q] + tx / tl * r; right[w] = U[q] + tz / tl * r; right[w + 1] = Z[q] - tx / tl * r; mid[w] = U[q]; mid[w + 1] = Z[q];
                    }
                    double rank = job.len + j;
                    if (fat) { B.Stroke(left, at, phi, rank); B.Stroke(right, at, phi, rank); } else B.Stroke(mid, at, phi, rank);
                }
                {
                    var lp = new LimbPt[cn];
                    for (int j = 0; j < cn; j++) lp[j] = new LimbPt(new At(at.x + U[j] * cp, at.d + U[j] * sp, Z[j]), N[chain[j]].r);
                    B.AddLimb(lp, job.len, 1);
                }
                for (int j = 0; j < cn; j++)
                {
                    var n = N[chain[j]]; int next = j + 1 < cn ? chain[j + 1] : -1; var place = new At(at.x + U[j] * cp, at.d + U[j] * sp, Z[j]);
                    foreach (int kk in n.kids) if (kk != next) todo.Add(new Job { i = kk, at = place, len = job.len + j });
                    bool tip = n.kids.Count == 0, bare = !tip && leafyP != 0 && n.r < thin * 1.2 && R.N() < leafyP;
                    if (tip || bare)
                    {
                        int p0 = Math.Max(0, j - 1); double th = FloraMath.Atan2(Z[j] - Z[p0], U[j] - U[p0]), n2 = tip ? leaves : 1;
                        for (int q = 0; q < n2; q++)
                        {
                            string id = Pick(leaf, R); double a1 = phi + (R.N() - 0.5) * 2.2, a2 = th + (R.N() - 0.5) * 1.3, a3 = leafSize * (0.75 + R.N() * 0.5), a4 = R.N() < 0.5 ? 1 : -1, a5 = R.N() * PI;
                            B.Part(id, place, a1, a2, a3, a4, job.len + j + 3, a5);
                        }
                        if (tip && fruit != 0 && R.N() < fruit) B.Part(Pick(head, R), place, phi, -PI / 2, leafSize * 0.9, 1, job.len + j + 5);
                    }
                }
            }
            return false;
        }
        static int AddNode(List<Node> N, int par, double x, double y, double z) { N.Add(new Node { px = x, py = y, pz = z, par = par }); N[par].kids.Add(N.Count - 1); return N.Count - 1; }
        static int Near(List<Node> N, double[] a, out double dist)
        {
            int b = -1; double bd = 1e9, ax = a[0], ay = a[1], az = a[2];
            for (int i = 0, n = N.Count; i < n; i++) { var p = N[i]; double dx = p.px - ax, dy = p.py - ay, dz = p.pz - az, q = dx * dx + dy * dy + dz * dz; if (q < bd) { bd = q; b = i; } }
            dist = Math.Sqrt(bd); return b;
        }

        // ---- 3. Phyllotaxis: leaf n sits 137.5 degrees round from leaf n - 1 (Vogel). Three ways to stand it ----
        //   form 'floor'  a rosette lying on the ground, r = c * sqrt(n): a trap you walk onto
        //   form 'head'   the same disc face on, on a stalk
        //   form 'spiral' leaves up a short stem, each in its own upright plane: young and steep in the middle, old and low outside
        static bool Phyllotaxis(FloraValue o, Rand R, Builder B)
        {
            double n = o.NumOr("count", 34), div = o.Num("divergence", 137.508) * DEG; var org = new At(0, 0, 0);
            FloraValue stemPart = o["stemPart"].Truthy ? o["stemPart"] : FloraValue.Of("P704"), leaf = o["leaf"], headV = o["head"], heart = o["heart"];
            string form = o.Str("form", "");
            if (form == "spiral")
            {
                double h = o.Num("stem", 0.25), low = o.Num("low", 8), steep = o.Num("steep", 82), open = o.Num("open", 1.4), leafSize = o.Num("leafSize", 0.8), leafRoll = o.Num("leafRoll", 60);
                for (int i = 0; i < Math.Ceiling(h / 0.09); i++) B.Cross(Pick(stemPart, R), new At(0, 0, i * 0.09), 0, PI / 2, 0.1, i * 0.1);
                double nm = n - 1; if (nm == 0) nm = 1;
                for (int i = 0; i < n; i++)
                {
                    double t = i / nm, th = (low + (steep - low) * FloraMath.Pow(t, open)) * DEG, len = leafSize * (1 - 0.55 * t) * (0.9 + R.N() * 0.2);
                    string id = Pick(leaf, R);
                    B.Part(id, new At(0, 0, h * (0.15 + 0.85 * t)), i * div, th, len, i % 2 != 0 ? 1 : -1, 1 + i, (R.N() - 0.5) * leafRoll * DEG);
                }
                if (headV.Truthy) B.Cross(Pick(headV, R), new At(0, 0, h), 0, PI / 2, o.Num("headSize", 0.5), n + 2);
                return false;
            }
            bool flat = form != "head"; double c = 1 / Math.Sqrt(n); At top = org;
            if (!flat)
            {
                double segs = o.Num("stalk", 7), nod = o.Num("nod", 0.05); double th = PI / 2;
                for (int i = 0; i < segs; i++) { B.Cross(Pick(stemPart, R), top, 0, th, 0.2 * 1.06, i * 0.2); top = Builder.Step(top, 0, th, 0.2); th += nod * (i - segs * 0.4); }
            }
            double r0 = o.Num("core", 0.16), radius = o.Num("radius", 0.5), lsz = o.Num("leafSize", 0.5), opn = o.Num("open", 1);
            if (flat)
            {
                if (heart.Truthy) B.Part(Pick(heart, R), new At(0, 0, -r0 * 1.15), 0, PI / 2, r0 * 2.3, 1, 2);
                for (int i = 1; i <= n; i++)
                {
                    double a = i * div, r = r0 + (1 - r0) * c * Math.Sqrt(i) * radius, t = i / n, len = lsz * (0.35 + 0.65 * FloraMath.Pow(t, opn)) * (0.92 + R.N() * 0.16);
                    B.Part(Pick(leaf, R), new At(Cos(a) * r, 0, Sin(a) * r), 0, a, len, i % 2 != 0 ? 1 : -1, 2 + t * 6);
                }
                return true;
            }
            // a head on a stalk: the disc leans back (tilt) and each petal lifts out of it (cup), more toward the middle, so the head is a bowl, not a plate
            double tl = o.Num("tilt", 35) * DEG, cupDeg = o.Num("cup", 40);
            double[] Uv = { 1, 0, 0 }, V = { 0, -Sin(tl), Cos(tl) }, Nn = { 0, Cos(tl), Sin(tl) };
            if (heart.Truthy) for (int g = 0; g < 2; g++) B.Put(Pick(heart, R), new At(top.x, top.d - V[1] * r0 * 1.15, top.z - V[2] * r0 * 1.15), V, g != 0 ? Nn : Uv, r0 * 2.3, 1, 2, 0);
            for (int i = 1; i <= n; i++)
            {
                double a = i * div, r = r0 + (1 - r0) * c * Math.Sqrt(i) * radius, t = i / n, len = lsz * (0.35 + 0.65 * FloraMath.Pow(t, opn)) * (0.92 + R.N() * 0.16);
                double ca = Cos(a), sa = Sin(a);
                double[] outv = { ca * Uv[0] + sa * V[0], ca * Uv[1] + sa * V[1], ca * Uv[2] + sa * V[2] }, side = { -sa * Uv[0] + ca * V[0], -sa * Uv[1] + ca * V[1], -sa * Uv[2] + ca * V[2] };
                double cup = cupDeg * DEG * (1 - 0.6 * t), cc = Cos(cup), cs = Sin(cup);
                B.Put(Pick(leaf, R), new At(top.x + outv[0] * r, top.d + outv[1] * r, top.z + outv[2] * r), new[] { outv[0] * cc + Nn[0] * cs, outv[1] * cc + Nn[1] * cs, outv[2] * cc + Nn[2] * cs }, side, len, i % 2 != 0 ? 1 : -1, 2 + t * 6, 0);
            }
            return false;
        }

        // ---- 4. Branching by level: a stem bears the next level's stems, each level with its own count, angle, length and curve.
        //         Off an upright stem the children go round it 137.5 degrees apart; off a leaning one they fan to either side and lift.
        //         Three things after ez-tree (Daniel Greenheck, MIT), all of them stronger on a thin stem than a thick one:
        //           gnarl    each piece's heading is knocked a little off (level.gnarl, times o.gnarl)
        //           force    every piece turns toward a direction: o.force { x, d, z, strength }; a negative strength turns it away (down for a pine)
        //           trellis  every piece within reach turns toward the nearest bar of a grid: o.trellis { d, width, height, spacing, reach, strength, falloff } ----
        static double[] Norm(double x, double y, double z) { double l = Hyp(x, y, z); if (l == 0 || double.IsNaN(l)) l = 1; return new[] { x / l, y / l, z / l }; }
        // turn a toward b by ang (never past it); a negative ang turns it away
        static double[] Toward(double[] a, double[] b, double ang)
        {
            double dot = Math.Max(-1, Math.Min(1, a[0] * b[0] + a[1] * b[1] + a[2] * b[2])), full = FloraMath.Acos(dot); var t = Norm(b[0] - a[0] * dot, b[1] - a[1] * dot, b[2] - a[2] * dot);
            if (full < 1e-4 || PI - full < 1e-4) return a;
            double g = ang > 0 ? Math.Min(ang, full) : Math.Max(ang, full - PI + 0.05), c = Cos(g), sn = Sin(g);
            return Norm(a[0] * c + t[0] * sn, a[1] * c + t[1] * sn, a[2] * c + t[2] * sn);
        }
        sealed class Trellis { public double d, width, height, spacing, reach, strength, falloff; }
        static double NearBar(Trellis T, At p, double[] q)
        {
            double h = T.height, w = T.width, sp = T.spacing, x = Math.Max(-w / 2, Math.Min(w / 2, p.x)), z = Math.Max(0, Math.Min(h, p.z)), d = T.d;
            double bz = Math.Max(0, Math.Min(h, FloraMath.Round(z / sp) * sp)), bx = Math.Max(-w / 2, Math.Min(w / 2, FloraMath.Round((x + w / 2) / sp) * sp - w / 2));
            double da = Hyp(x - p.x, d - p.d, bz - p.z), db = Hyp(bx - p.x, d - p.d, z - p.z);
            if (da < db) { q[0] = x; q[1] = d; q[2] = bz; return da; }
            q[0] = bx; q[1] = d; q[2] = z; return db;
        }
        sealed class Level
        {
            public double segs, taper2, flare, leafFrom, leafAngle, leafSize, leafTaper, whorl, leafRoll, curve, gnarl, tipSize;
            public FloraValue stem, leaf, tip;
            // read by the stem this one grows from
            public double count, from, ratio, down, thick, lift, fan, taper, downTop; public bool hasTaper, hasDownTop;
            public double len;
            public Level(FloraValue V)
            {
                segs = V.Num("segs", double.NaN); taper2 = V.Num("taper2", 0.6); flare = V.NumOr("flare", 0); leafFrom = V.Num("leafFrom", 0); leafAngle = V.Num("leafAngle", 50);
                leafSize = V.Num("leafSize", 0.3); leafTaper = V.NumOr("leafTaper", 0); whorl = V.NumOr("whorl", 0); leafRoll = V.Num("leafRoll", 90); curve = V.NumOr("curve", 0);
                gnarl = V.Num("gnarl", V.Num("wobble", 0.1)); tipSize = V.Num("tipSize", 0.25);
                stem = V["stem"]; leaf = V["leaf"]; tip = V["tip"];
                count = V.Num("count", 0); from = V.Num("from", 0.3); ratio = V.Num("ratio", 0.6); down = V.Num("down", 50); thick = V.Num("thick", 0.5); lift = V.Num("lift", 15); fan = V.Num("fan", 45);
                hasTaper = V.Has("taper"); taper = V.Num("taper", 0); hasDownTop = V.Has("downTop"); downTop = V.Num("downTop", 0);
                len = V.NumOr("len", 1);
            }
        }
        struct StemPt { public At at; public double[] dir; public double phi, th, r; }
        sealed class Branch
        {
            public Level[] LV; public double R0, G, crossTo; public bool hasForce; public double[] forceDir; public double forceStrength; public Trellis T; public Rand R; public Builder B;
            readonly double[] bar = new double[3];
            static readonly double[] UP = { 0, 0, 1 };

            public void Stem(int lv, At at, double[] dir, double len, double rank, double full, double rad, double phi0)
            {
                var V = LV[lv]; double nd = Math.Max(1, FloraMath.Round(V.segs * Math.Max(0.35, Math.Min(1.2, len / full))));
                if (double.IsNaN(nd)) throw new ArgumentException("FloraGrow: a branching level has no segs");
                int n = (int)nd; double sl = len / n; var P = new StemPt[n + 1]; var limb = new LimbPt[n + 1]; At a = at; double phi = phi0;
                bool hasNext = lv + 1 < LV.Length;
                for (int i = 0; i < n; i++)
                {
                    double r = rad * (1 - V.taper2 * i / n) * (1 + V.flare * FloraMath.Exp(-i / (double)n * 9)), thin = Math.Min(6, Math.Sqrt(R0 / r));
                    if (Hyp(dir[0], dir[1]) > 0.18) phi = FloraMath.Atan2(dir[1], dir[0]);                          // the plane this piece is drawn in; an upright piece keeps the last one
                    double u = dir[0] * Cos(phi) + dir[1] * Sin(phi), th = FloraMath.Atan2(dir[2], u);
                    P[i] = new StemPt { at = a, dir = dir, phi = phi, th = th, r = r }; limb[i] = new LimbPt(a, r);
                    if (lv <= crossTo) B.Cross(Pick(V.stem, R), a, phi, th, sl * 1.07, rank + i, r); else B.Part(Pick(V.stem, R), a, phi, th, sl * 1.07, 1, rank + i, 0, r);
                    a = new At(a.x + dir[0] * sl, a.d + dir[1] * sl, a.z + dir[2] * sl);
                    if (V.leaf.Truthy && i >= V.leafFrom * n)
                    {
                        double la = V.leafAngle * DEG, ll = len * V.leafSize * (V.leafTaper != 0 ? 1 - V.leafTaper * i / n : 1);
                        if (V.whorl != 0)
                            for (int q = 0; q < V.whorl; q++)      // a ring of them round the joint
                            {
                                string id = Pick(V.leaf, R); double wth = th - la + (R.N() - 0.5) * 0.2, wl = ll * (0.85 + R.N() * 0.3);
                                B.Part(id, a, q / V.whorl * TAU + i * 0.7, wth, wl, 1, rank + i + 0.5);
                            }
                        else { string id = Pick(V.leaf, R); B.Pair(id, a, phi, th, V.leafRoll * DEG + (R.N() - 0.5) * 0.9, la, ll, rank + i + 0.5); }      // a pair, lying level unless leafRoll says otherwise
                    }
                    if (V.curve != 0)      // a bough curls up (+) or droops (-); a trunk leans
                    {
                        double c = (V.curve * DEG / n); dir = Toward(dir, UP, lv != 0 ? c : 0);
                        if (lv == 0) dir = Norm(dir[0] + Sin(-c), dir[1], dir[2]);
                    }
                    double g = V.gnarl * G * thin * 0.5;
                    if (g != 0 && !double.IsNaN(g)) { double gx = dir[0] + (R.N() - 0.5) * g, gy = dir[1] + (R.N() - 0.5) * g, gz = dir[2] + (R.N() - 0.5) * g; dir = Norm(gx, gy, gz); }
                    if (hasForce && forceStrength != 0) dir = Toward(dir, forceDir, Math.Max(-0.5, Math.Min(0.5, forceStrength * thin * thin)));
                    if (T != null)
                    {
                        double dist = NearBar(T, a, bar);
                        if (dist < T.reach && dist > 1e-4) dir = Toward(dir, Norm(bar[0] - a.x, bar[1] - a.d, bar[2] - a.z), Math.Min(0.9, T.strength * FloraMath.Pow(1 - dist / T.reach, T.falloff) * thin));
                    }
                }
                P[n] = new StemPt { at = a, dir = dir, phi = phi, th = P[n - 1].th, r = rad * (1 - V.taper2) };
                limb[n] = new LimbPt(a, P[n].r * (hasNext ? 1 : 0.35)); B.AddLimb(limb, rank, 1);
                if (V.tip.Truthy) B.Part(Pick(V.tip, R), a, phi, P[n].th, len * V.tipSize, 1, rank + n + 1);
                if (!hasNext) return;
                var C = LV[lv + 1];
                double off = R.N() * TAU, from = C.from;
                for (int j = 0; j < C.count; j++)
                {
                    double f = from + (1 - from) * (j + 0.5 + (R.N() - 0.5) * 0.6) / C.count, g = Math.Min(n - 1e-6, f * n); int q = (int)Math.Floor(g); double w = g - q; var p0 = P[q]; var p1 = P[q + 1];
                    var pos = new At(p0.at.x + (p1.at.x - p0.at.x) * w, p0.at.d + (p1.at.d - p0.at.d) * w, p0.at.z + (p1.at.z - p0.at.z) * w);
                    double fden = 1 - from; if (fden == 0) fden = 1; double tf = (f - from) / fden;
                    double cl = len * C.ratio * (C.hasTaper ? 1 - C.taper * tf : 1) * (0.85 + R.N() * 0.3), down = C.down * DEG * (1 + (R.N() - 0.5) * 0.3) + (C.hasDownTop ? (C.downTop - C.down) * DEG * tf : 0);
                    double cr = Math.Min(p0.r * 0.75, rad * C.thick) * (C.hasTaper ? 1 - 0.5 * C.taper * tf : 1); double[] cd; double cp;
                    if (p0.dir[2] > 0.93) { double az = off + j * GOLD; cp = az; cd = Norm(p0.dir[0] * Cos(down) + Cos(az) * Sin(down), p0.dir[1] * Cos(down) + Sin(az) * Sin(down), p0.dir[2] * Cos(down)); }
                    else { double sd = j % 2 != 0 ? 1 : -1, th = p0.th + C.lift * DEG * (R.N() - 0.2); cp = p0.phi + sd * C.fan * DEG * (0.7 + R.N() * 0.6); cd = new[] { Cos(th) * Cos(cp), Cos(th) * Sin(cp), Sin(th) }; }
                    Stem(lv + 1, pos, cd, cl, rank + g + 1, len * C.ratio, cr, cp);
                }
            }
        }
        static bool Branching(FloraValue o, Rand R, Builder B)
        {
            var lv = o["levels"]; var LV = new Level[lv.Count]; for (int i = 0; i < LV.Length; i++) LV[i] = new Level(lv[i]);
            if (LV.Length == 0) throw new ArgumentException("FloraGrow: a branching recipe needs levels");
            double R0 = o.Num("radius", 0.032); var F = o["force"]; var Tv = o["trellis"];
            Trellis T = null;
            if (Tv.IsObject)
            {
                T = new Trellis { d = Tv.NumOr("d", 0), width = Tv.Num("width", 0), height = Tv.Num("height", 0), spacing = Tv.Num("spacing", 1), reach = Tv.Num("reach", 0), strength = Tv.Num("strength", 0), falloff = Tv.Num("falloff", 1) };
                if (!(Tv["show"].Kind == FloraKind.Bool && !Tv["show"].AsBool))
                {
                    var d0 = new At(0, T.d, 0);
                    for (double z = 0; z <= T.height + 1e-6; z += T.spacing) B.Frame(new[] { -T.width / 2, z, T.width / 2, z }, d0, 0);
                    for (double x = -T.width / 2; x <= T.width / 2 + 1e-6; x += T.spacing) B.Frame(new[] { x, 0, x, T.height }, d0, 0);
                }
            }
            var br = new Branch { LV = LV, R0 = R0, G = o.Num("gnarl", 1), crossTo = o.Num("crossTo", 0), T = T, R = R, B = B };
            if (F.IsObject) { br.hasForce = true; br.forceStrength = F["strength"].Truthy ? F["strength"].AsNumber : 0; br.forceDir = Norm(F.NumOr("x", 0), F.NumOr("d", 0), F.Num("z", 1)); }
            // one stem, or a clump of them standing round a middle: o.clump { count, spread, small }
            var C = o["clump"]; bool clump = C.IsObject; double n = clump ? C.Num("count", 0) : 1, len0 = LV[0].len, lean0 = o.NumOr("lean", 0);
            for (int i = 0; i < n; i++)
            {
                double a = R.N() * TAU, spread = clump ? C.Num("spread", 0) : 0, rr = clump ? Math.Sqrt((i + 0.3) / n) * spread : 0, sc = clump ? 1 - C.Num("small", 0.4) * R.N() : 1,
                       ln = (lean0 + (clump ? rr / spread * C.Num("lean", 8) : 0)) * DEG, az = clump ? a : 0;
                br.Stem(0, new At(Cos(a) * rr, Sin(a) * rr, 0), Norm(Sin(ln) * Cos(az), Sin(ln) * Sin(az), Cos(ln)), len0 * sc, i * 3, len0, R0 * (clump ? 0.6 + 0.4 * sc : 1), az);
            }
            return false;
        }

        // ---- 5. Repeat: one drawn shape, many times, each with its own lean, height, turn and roll. Grass is this and nothing else:
        //         a bunchgrass is blades from one crown (small spread, leaning out); a sod is the same blades over a patch (wide spread, any way) ----
        static bool Tuft(FloraValue o, Rand R, Builder B)
        {
            double n = o.NumOr("count", 16), sp = o.Num("spread", 0.08), lo = o["lean"].IsList ? o["lean"][0].AsNumber : 4, hi = o["lean"].IsList ? o["lean"][1].AsNumber : 38, low = o.Num("short", 0.45), roll = o.Num("roll", 70);
            bool patch = sp > 0.3; FloraValue shapes = o["shapes"]; double spOr = sp != 0 ? sp : 1;
            for (int i = 0; i < n; i++)
            {
                double a = R.N() * TAU, rr = Math.Sqrt(R.N()) * sp; var at = new At(Cos(a) * rr, Sin(a) * rr, 0); double outA = patch ? R.N() * TAU : a + (R.N() - 0.5) * 1.4;
                double lean = (lo + (hi - lo) * FloraMath.Pow(R.N(), 1.3) * (patch ? 1 : 0.4 + 0.6 * rr / spOr)) * DEG, len = (low + (1 - low) * R.N()) * (patch ? 0.5 + 0.5 * R.N() : 1);
                string id = Pick(shapes, R);
                B.Part(id, at, outA, PI / 2 - lean, len, -1, (patch ? rr * 8 : i * 0.4) + len, (R.N() - 0.5) * roll * DEG);
            }
            double seeds = o.NumOr("seeds", 0); string seedShape = o["seedShape"].Truthy ? o["seedShape"].AsString : "D:seed";
            for (int i = 0; i < seeds; i++)
            {
                double a = R.N() * TAU, rr = Math.Sqrt(R.N()) * sp * 0.6;
                double th = PI / 2 - (3 + R.N() * 10) * DEG, len = 1.1 + R.N() * 0.25, side = R.N() < 0.5 ? 1 : -1, rl = R.N() * 3;
                B.Part(seedShape, new At(Cos(a) * rr, Sin(a) * rr, 0), a, th, len, side, n + i, rl);
            }
            return false;
        }

        public static readonly string[] Methods = { "lsystem", "colonize", "phyllotaxis", "branching", "tuft" };

        /// <summary>FloraGrow.grow(recipe).</summary>
        public static PlantDef Grow(FloraValue recipe, FloraShapes shapes)
        {
            if (recipe == null || !recipe.IsObject) throw new ArgumentException("FloraGrow: a recipe is an object");
            var R = new Rand(recipe.NumOr("seed", 1) * 2654435761.0); var B = new Builder(shapes); bool flat;
            switch (recipe.Str("method", ""))
            {
                case "lsystem": flat = LSystem(recipe, R, B); break;
                case "colonize": flat = Colonize(recipe, R, B); break;
                case "phyllotaxis": flat = Phyllotaxis(recipe, R, B); break;
                case "branching": flat = Branching(recipe, R, B); break;
                case "tuft": flat = Tuft(recipe, R, B); break;
                default: throw new ArgumentException("FloraGrow: no method '" + recipe.Str("method", "") + "'");
            }
            return Finish(B, recipe, flat);
        }

        /// <summary>FloraGrow.swap: the same recipe with a part put in every leaf place (leaf, head, a level's leaf or tip, a tuft's shapes); its stems stay.</summary>
        public static FloraValue Swap(FloraValue recipe, string id, string[] places = null)
        {
            var r = recipe.Clone();
            Func<string, bool> want = (k) => places == null || Array.IndexOf(places, k) >= 0;
            foreach (string k in new[] { "leaf", "head", "tip" }) if (r[k].Truthy && want(k)) r.Set(k, id);
            if (r["shapes"].Truthy && want("shapes")) { var l = FloraValue.NewList(); for (int i = 0; i < r["shapes"].Count; i++) l.Add(FloraValue.Of(id)); r.Set("shapes", l); }
            var lv = r["levels"];
            for (int i = 0; i < lv.Count; i++) foreach (string k in new[] { "leaf", "tip" }) if (lv[i][k].Truthy && want(k)) lv[i].Set(k, id);
            return r;
        }
    }
}
