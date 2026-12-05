// Forge.Flora.Logic: one recipe's geometry at one level of detail, worked out once. A port of packages/flora/flora-gpu.js LEVELS and
// build(): the same lists the web uploads, as plain arrays (the Unity side turns them into meshes: FloraMeshes).
//
// What a plant is made of here: its lines (wood or leaf), its leaves again as filled shapes, its thick limbs as tubes, and its thin
// limbs as plain lines. Three levels: the far ones have fewer leaves, each drawn bigger so the plant keeps its mass, only the
// thicker limbs as tubes, with fewer sides, and no fine twigs.
//
//   lines   9 numbers a vertex, two vertices a segment:  x, d, z | flutter x, d, z | phase, born, leaf
//   fills   the same 9, three vertices a triangle (a fan from a closed leaf's first point)
//   tube    7 numbers a vertex: centre x, d, z | offset x, d, z | born;  idx: triangles
// Units: thousandths of the plant's height; x across, d back, z up.
using System;
using System.Collections.Generic;

namespace Forge.Flora
{
    public struct FloraLevel
    {
        public int leafStep; public double leafScale, thick; public int sides; public double twig; public int woodStep; public double tall;
        public FloraLevel(int leafStep, double leafScale, double thick, int sides, double twig, int woodStep, double tall)
        { this.leafStep = leafStep; this.leafScale = leafScale; this.thick = thick; this.sides = sides; this.twig = twig; this.woodStep = woodStep; this.tall = tall; }
    }

    public sealed class FloraGeometry
    {
        // the levels: which leaves are kept (every step-th) and how much bigger, how thick a limb must be to be a tube (thousandths of the
        // plant's height) and with how many sides, how thick to be drawn at all, which wood pieces are kept, and how tall on screen
        // (its height over its distance: 0.6 fills the view top to bottom) a plant must stand to be drawn at this level
        public static readonly FloraLevel[] LEVELS =
        {
            new FloraLevel(1, 1, 3.2, 6, 0, 1, 0.075),
            new FloraLevel(2, 1.5, 5, 5, 1.3, 1, 0.026),
            new FloraLevel(5, 2.3, 9, 4, 3.2, 2, 0.004),
        };

        public float[] lines, fills, tube;
        public int[] idx;
        public int LineVerts { get { return lines.Length / 9; } }
        public int FillVerts { get { return fills.Length / 9; } }
        public int TubeVerts { get { return tube.Length / 7; } }

        /// <summary>FloraGPU.geometry(def): the three levels, made once and kept on the def. The web draws nothing for a flat plant (a floor
        /// rosette stays with the tank's own plants); layFlat stands one anyway, its lines lying on the ground (not a web behaviour).</summary>
        public static FloraGeometry[] Of(PlantDef def, bool layFlat = true)
        {
            if (def.gpu != null) return def.gpu;
            if (def.frame == null && !layFlat) return null;
            var g = new FloraGeometry[LEVELS.Length];
            for (int i = 0; i < g.Length; i++) g[i] = Build(def, LEVELS[i]);
            return def.gpu = g;
        }

        static void V(List<float> arr, double[] p, double ph, double b, double leaf)
        {
            arr.Add((float)p[0]); arr.Add((float)p[1]); arr.Add((float)p[2]); arr.Add((float)p[3]); arr.Add((float)p[4]); arr.Add((float)p[5]); arr.Add((float)ph); arr.Add((float)b); arr.Add((float)leaf);
        }
        static readonly float[] FlatFrame = { 0, 0, 0, 1, 0, 0, 0, 1, 0 };

        public static FloraGeometry Build(PlantDef def, FloraLevel Lv)
        {
            float[] F = def.frame; int n = def.lines.Length; var L = new List<float>(); var T = new List<float>();
            var cen = new List<double>(); var off = new List<double>(); var born = new List<double>(); var idx = new List<int>(); int SIDES = Lv.sides; int leafN = 0, woodN = 0;
            var P = new List<double[]>();
            for (int i = 0; i < n; i++)
            {
                int still = def.still != null ? def.still[i] : 0;
                if (still == 1) continue;
                var a = def.lines[i]; int q = F != null ? i * 9 : 0; var Fr = F ?? FlatFrame; int leaf = def.leafLine != null ? def.leafLine[i] : 0; double ph = (i * 2.399963) % 6.2832, b = i / (double)n; P.Clear();
                if ((leaf != 0 ? leafN++ % Lv.leafStep : (still == 2 ? 0 : woodN++ % Lv.woodStep)) != 0) continue;                     // a far level keeps every step-th leaf
                double sc = leaf != 0 ? Lv.leafScale : 1;                                                                           // and draws it bigger, about its own foot
                for (int j = 0; j + 1 < a.Length; j += 2)
                {
                    double u = a[j] * sc, w = a[j + 1] * sc, k = leaf != 0 ? u * 0.11 : 0;
                    P.Add(new[] { Fr[q] + u * Fr[q + 3] + w * Fr[q + 6], Fr[q + 1] + u * Fr[q + 4] + w * Fr[q + 7], Fr[q + 2] + u * Fr[q + 5] + w * Fr[q + 8], Fr[q + 6] * k, Fr[q + 7] * k, Fr[q + 8] * k });
                }
                for (int j = 0; j + 1 < P.Count; j++) { V(L, P[j], ph, b, leaf); V(L, P[j + 1], ph, b, leaf); }
                // a leaf whose outline closes is also filled: a fan from its first point
                if (leaf != 0 && P.Count >= 4)
                {
                    var p0 = P[0]; var pl = P[P.Count - 1];
                    if (FloraMath.Hypot(p0[0] - pl[0], p0[1] - pl[1], p0[2] - pl[2]) < 3 * sc)
                        for (int j = 1; j + 2 < P.Count; j++) { V(T, P[0], ph, b, 1); V(T, P[j], ph, b, 1); V(T, P[j + 1], ph, b, 1); }
                }
            }
            if (def.limbs != null)
                foreach (var M in def.limbs)
                {
                    int m = M.Length / 5; int cut = 0; while (cut < m && M[cut * 5 + 3] >= Lv.thick) cut++;                                     // thick as far as cut, thin after
                    for (int i = Math.Max(0, cut - 1); i + 1 < m; i++)
                    {
                        if (M[i * 5 + 3] < Lv.twig) break;
                        L.Add(M[i * 5]); L.Add(M[i * 5 + 1]); L.Add(M[i * 5 + 2]); L.Add(0); L.Add(0); L.Add(0); L.Add(0); L.Add(M[i * 5 + 4]); L.Add(0);
                        L.Add(M[i * 5 + 5]); L.Add(M[i * 5 + 6]); L.Add(M[i * 5 + 7]); L.Add(0); L.Add(0); L.Add(0); L.Add(0); L.Add(M[i * 5 + 9]); L.Add(0);
                    }
                    if (cut < 2) continue; double ux = 0, uy = 0, uz = 0; int v0 = cen.Count / 3;
                    for (int i = 0; i < cut; i++)
                    {
                        int a = Math.Max(0, i - 1) * 5, b2 = Math.Min(cut - 1, i + 1) * 5; double tx = M[b2] - M[a], ty = M[b2 + 1] - M[a + 1], tz = M[b2 + 2] - M[a + 2]; double tl = FloraMath.Hypot(tx, ty, tz); if (tl == 0) tl = 1; tx /= tl; ty /= tl; tz /= tl;
                        if (i == 0) { if (Math.Abs(tz) < 0.9) { ux = 0; uy = 0; uz = 1; } else { ux = 1; uy = 0; uz = 0; } }
                        double dt = ux * tx + uy * ty + uz * tz; ux -= tx * dt; uy -= ty * dt; uz -= tz * dt; double ul = FloraMath.Hypot(ux, uy, uz); if (ul == 0) ul = 1; ux /= ul; uy /= ul; uz /= ul;
                        double wx = ty * uz - tz * uy, wy = tz * ux - tx * uz, wz = tx * uy - ty * ux, r = M[i * 5 + 3];
                        for (int k = 0; k < SIDES; k++)
                        {
                            double an = k / (double)SIDES * 6.2832, c = Math.Cos(an), s = Math.Sin(an);
                            cen.Add(M[i * 5]); cen.Add(M[i * 5 + 1]); cen.Add(M[i * 5 + 2]); off.Add((ux * c + wx * s) * r); off.Add((uy * c + wy * s) * r); off.Add((uz * c + wz * s) * r); born.Add(M[i * 5 + 4]);
                            if (i != 0) { int k2 = (k + 1) % SIDES, A = v0 + (i - 1) * SIDES + k, B = v0 + (i - 1) * SIDES + k2, C = v0 + i * SIDES + k, D = v0 + i * SIDES + k2; idx.Add(A); idx.Add(C); idx.Add(B); idx.Add(B); idx.Add(C); idx.Add(D); }
                        }
                    }
                }
            var tube = new float[born.Count * 7];
            for (int i = 0; i < born.Count; i++)
            {
                tube[i * 7] = (float)cen[i * 3]; tube[i * 7 + 1] = (float)cen[i * 3 + 1]; tube[i * 7 + 2] = (float)cen[i * 3 + 2];
                tube[i * 7 + 3] = (float)off[i * 3]; tube[i * 7 + 4] = (float)off[i * 3 + 1]; tube[i * 7 + 5] = (float)off[i * 3 + 2]; tube[i * 7 + 6] = (float)born[i];
            }
            return new FloraGeometry { lines = L.ToArray(), fills = T.ToArray(), tube = tube, idx = idx.ToArray() };
        }
    }

    /// <summary>One standing plant: what FloraGPU.set takes. x, y: the floor, in tank units; size: tank units per thousandth of the plant's
    /// height; yaw: which way it faces; phase: where in the sway it starts; delay: seconds before it starts growing; sway: how much it moves
    /// (0: still, fallen leaves); dz: how far its foot stands above (negative) or below the flat floor; tint: its leaf colour.</summary>
    public struct FloraStand
    {
        public PlantDef def;
        public double x, y, size, yaw, phase, delay, sway, dz;
        public float r, g, b;
    }

    /// <summary>Which plants are drawn, and at which level: the arithmetic of flora-gpu.js choose(), with nothing allocated.</summary>
    public static class FloraCull
    {
        /// <summary>The six sides of what the camera sees, from its matrix (row-major m[row * 4 + col], clip = m * point): each a direction and a
        /// distance, written into P (24 numbers); a point is inside when all six are positive.</summary>
        public static void Sides(double[] m, double[] P)
        {
            for (int k = 0; k < 6; k++)
            {
                int r = k >> 1; double s = (k & 1) == 0 ? 1 : -1;
                double a = m[12] + s * m[r * 4], b = m[13] + s * m[r * 4 + 1], c = m[14] + s * m[r * 4 + 2], d = m[15] + s * m[r * 4 + 3], l = Math.Sqrt(a * a + b * b + c * c); if (l == 0) l = 1;
                P[k * 4] = a / l; P[k * 4 + 1] = b / l; P[k * 4 + 2] = c / l; P[k * 4 + 3] = d / l;
            }
        }

        /// <summary>The level a plant is drawn at (0 near, 1 middle, 2 far), or -1 when it is left out: lost in the fog, wholly outside the view,
        /// or too small to see. x, y, zMid: its middle (zMid = floor + dz - h / 2, the web's z, which grows downward); h: its height and rad: its
        /// reach, in the same units; far: the fog's end; bias: more than 1 keeps detail further out.</summary>
        public static int Level(double[] P, double x, double y, double zMid, double h, double rad, double ex, double ey, double ez, double far, double bias)
        {
            double dx = x - ex, dy = y - ey, dz = zMid - ez, d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (d - rad > far) return -1;
            for (int p = 0; p < 24; p += 4) if (P[p] * x + P[p + 1] * y + P[p + 2] * zMid + P[p + 3] < -rad) return -1;
            double s = Math.Max(h, rad) / Math.Max(1, d - rad * 0.5) * bias;      // how big it stands on screen: its height (or its spread, for something lying low) over its distance
            var L = FloraGeometry.LEVELS;
            return s > L[0].tall ? 0 : s > L[1].tall ? 1 : s > L[2].tall ? 2 : -1;
        }
    }
}
