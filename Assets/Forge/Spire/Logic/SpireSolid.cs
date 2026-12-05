// Forge.Spire (logic): a tower's kit parts stood up as solids. A port of packages/city/spire-solid.js (SpireSolid.sink).
//
// SpireBuild decides where every kit part goes on a tower and hands this sink the part and the map that places a point of it. The sink
// answers with the part made solid by PartSolid (Forge.Kit.Bake) and put through the same map, so the solid stands exactly where the
// drawing would have. It answers false for a part that cannot be made solid (no closed outline), and SpireBuild draws that one as lines.
//
// How a part rises depends on the section it is in (Look below):
//   wall relief   bays, pilasters, friezes, the core: bent onto the drum and risen from it only outward (the back is left out)
//   fins, fans    ribs, hooks, buttresses, crown blades: two-sided, spun round the axis in K planes
//   crown         the lamp and the halo beads belly out; the halo is a thin plate; the spire a blade
// Closed shapes drawn inside a halo or a bay are cut through. Behind a bay's holes lies a pane (section "pane"), for a look to light as a
// window. A relief's foot is flared: it leaves the wall at a slant, not straight up.
// Mesh detail follows the size a part is stood at, so a small bay has a handful of triangles and a buttress has many.
//
// NOT ported: `rough` (the slow noise that moves every vertex, off by default on the web) and `far` (wall reliefs baked into a height
// map round the axis for a tower seen across the city; it needs spire-look.js's relief-mapping shader, which is not ported either).
// No UnityEngine.
using System;
using System.Collections.Generic;
using Forge.Kit.Bake;

namespace Forge.Spire
{
    /// <summary>How one section's parts rise (spire-solid.js LOOK).</summary>
    public sealed class SpireSolidLook
    {
        public RiseMode mode = RiseMode.Belly; public double thick = 0.6;
        /// <summary>The most a part may stand off its surface, in sheet px as stood: a fixed cap and / or a share of the part's longer side. NaN: none.</summary>
        public double capPx = double.NaN, capF = double.NaN;
        public bool relief, far, holes, pane, pierced, radial;
    }

    public sealed class SpireSolidSink
    {
        static readonly Dictionary<string, SpireSolidLook> Look = new Dictionary<string, SpireSolidLook>(StringComparer.Ordinal)
        {
            // a pierced skin over the shaft: the wall and its windows show through. A core with nothing to pierce stays a line drawing on the wall
            { "core",     new SpireSolidLook { mode = RiseMode.Plate, thick = 0.5,  relief = true, far = true, capPx = 8, holes = true, pierced = true } },
            { "neck",     new SpireSolidLook { mode = RiseMode.Belly, thick = 0.6,  relief = true, far = true, capPx = 12 } },
            { "bay",      new SpireSolidLook { mode = RiseMode.Belly, thick = 0.6,  relief = true, far = true, capPx = 14, capF = 0.3, holes = true, pane = true } },
            { "pilaster", new SpireSolidLook { mode = RiseMode.Belly, thick = 0.5,  relief = true, far = true, capPx = 9, capF = 0.22 } },
            { "cornice",  new SpireSolidLook { mode = RiseMode.Plate, thick = 0.5,  relief = true, far = true, capPx = 7, capF = 0.3 } },
            { "frieze",   new SpireSolidLook { mode = RiseMode.Plate, thick = 0.5,  relief = true, far = true, capPx = 7, capF = 0.3 } },
            { "parapet",  new SpireSolidLook { mode = RiseMode.Plate, thick = 0.5,  relief = true, capPx = 7, capF = 0.3 } },
            { "drop",     new SpireSolidLook { mode = RiseMode.Belly, thick = 0.7,  relief = true, capPx = 9, capF = 0.4 } },
            { "corner",   new SpireSolidLook { mode = RiseMode.Blade, thick = 0.7,  capF = 0.12, radial = true } },
            { "fin",      new SpireSolidLook { mode = RiseMode.Blade, thick = 0.7,  capF = 0.12, radial = true } },
            { "butt",     new SpireSolidLook { mode = RiseMode.Blade, thick = 0.55, capF = 0.1, radial = true } },
            { "fan",      new SpireSolidLook { mode = RiseMode.Blade, thick = 0.7,  capF = 0.1 } },
            { "halo",     new SpireSolidLook { mode = RiseMode.Plate, thick = 0.12, capF = 0.03, holes = true } },
            { "haloBead", new SpireSolidLook { mode = RiseMode.Belly, thick = 0.8,  capF = 0.4 } },
            { "lamp",     new SpireSolidLook { mode = RiseMode.Belly, thick = 0.8,  capF = 0.3 } },
            { "spire",    new SpireSolidLook { mode = RiseMode.Blade, thick = 0.7,  capF = 0.1 } },
        };
        static readonly SpireSolidLook Default = new SpireSolidLook { mode = RiseMode.Belly, thick = 0.6 };

        /// <summary>The sections, in the order a vertex's `sec` indexes them (spire-solid.js SECS); the last is "pane".</summary>
        public static readonly string[] Secs = { "core", "neck", "bay", "pilaster", "cornice", "frieze", "parapet", "drop", "corner", "fin", "butt", "fan", "halo", "haloBead", "lamp", "spire", "pane" };
        public const int PaneSec = 16;
        /// <summary>How much of a relief's rise is eased in at its foot.</summary>
        const double Flare = 0.75;
        const double E = 8;

        public static SpireSolidLook LookOf(string sec) { SpireSolidLook l; return Look.TryGetValue(sec, out l) ? l : Default; }
        public static int SecIndex(string sec) { return Math.Max(0, Array.IndexOf(Secs, sec)); }

        readonly double detail, depth;
        double u = 1.0 / 16;
        readonly SpireSolidStats stats = new SpireSolidStats();
        readonly List<double> P = new List<double>(), A = new List<double>(), T = new List<double>(), BN = new List<double>(), JW = new List<double>(), LN = new List<double>();
        readonly List<byte> S = new List<byte>(); readonly List<int> I = new List<int>();
        System.Diagnostics.Stopwatch clock;

        public SpireSolidSink(double detail = 1, double depth = 1) { this.detail = detail; this.depth = depth; }

        public int VertexCount { get { return P.Count / 3; } }
        public int IndexCount { get { return I.Count; } }
        public int LineCount { get { return LN.Count / 6; } }

        public void Begin(double unit, double topPx) { u = unit; clock = System.Diagnostics.Stopwatch.StartNew(); }

        static string ModeName(RiseMode m) { return m == RiseMode.Plate ? "plate" : m == RiseMode.Blade ? "blade" : "belly"; }

        // a part's drawing as PartSolid reads it (flat polylines), once per part
        static PartDrawing ReadPart(SpirePart p)
        {
            if (p.solidReadDone) return p.solidRead;
            PartDrawing r = null;
            try
            {
                var flat = new List<double[]>(p.polys.Length);
                foreach (var pl in p.polys) flat.Add(pl.pts);
                var rd = KitPartReader.ReadPolylines(flat);
                if (rd.outer.Count > 0) r = rd;
            }
            catch (Exception) { r = null; }
            p.solidReadDone = true;
            return p.solidRead = r;
        }

        // detail: how finely a part is meshed; 1 is the default, 0.7 light, 1.4 full
        SolidResult Bake(SpirePart p, double s, SpireSolidLook L)
        {
            var rd = ReadPart(p);
            if (rd == null) return null;
            double stood = Math.Max(p.w, p.h) * s;
            double res = Math.Min(64, Math.Max(8, JsMath.Round(Math.Sqrt(stood) * 3.2 * detail / 4) * 4)), grid = Math.Min(160, Math.Max(48, res * 3));
            string key = ModeName(L.mode) + "|" + L.thick.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + (int)res + (L.holes ? "|h" : "");
            if (p.solidCache == null) p.solidCache = new Dictionary<string, SolidResult>(StringComparer.Ordinal);
            SolidResult so;
            if (p.solidCache.TryGetValue(key, out so)) return so;
            try { so = PartSolid.Build(rd, new SolidOptions { mode = L.mode, thick = L.thick, res = res, grid = grid, edge = 0.05, holes = L.holes ? SolidOptions.HolesDefault : 0 }); }
            catch (Exception) { so = null; }
            if (so != null && (so.tris == 0 || so.empty)) so = null;
            stats.bakes++;
            return p.solidCache[key] = so;
        }

        int[] BySec(string sec) { int[] b; if (!stats.bySec.TryGetValue(sec, out b)) stats.bySec[sec] = b = new int[2]; return b; }

        /// <summary>The part made solid through `map`, or false when it cannot be (SpireBuild then draws its lines).</summary>
        public bool Part(SpirePart p, double s, double rot, bool flipY, int sx, SpireMap map, string sec)
        {
            var L = LookOf(sec);
            var B = Bake(p, s, L);
            if (B == null) return false;
            if (L.pierced && B.holes == 0) return false;   // it would only be a blank skin over the wall
            double r = rot * Math.PI / 180, cr = Math.Cos(r), sr = Math.Sin(r), fy = flipY ? -1 : 1; bool relief = L.relief;
            // how far the solid may stand off its drawing: its own height scaled with the part, held to the section's cap
            double top = Math.Max(B.height, 1e-9), cap = Math.Min(double.IsNaN(L.capPx) ? 1e9 : L.capPx, double.IsNaN(L.capF) ? 1e9 : L.capF * Math.Max(p.w, p.h) * s), k = Math.Min(s, cap / top) * depth;
            float[] pos = B.positions; int[] idx = B.indices; int nv = pos.Length / 3, half = B.verts / 2, id = SecIndex(sec);
            var bs = BySec(sec);
            stats.parts++; bs[0]++; if (B.holes != 0) stats.holes += B.holes;

            // a point of the drawing (solid space: x, y up) -> the part's plane, then the same turn, scale and map as its lines; lz is the rise off that plane
            // (at and F are written out where they are used: at(x, y, lz), F(x, y, z) = at(x, y, zf(z) * k))

            // a mirrored placement turns the surface inside out: find out from where the three axes land
            double o0, o1, o2, a0, a1, a2, b0, b1, b2, c0, c1, c2;
            F(B, map, 0, 0, 0, relief, top, k, cr, sr, fy, s, sx, out o0, out o1, out o2); F(B, map, E, 0, 0, relief, top, k, cr, sr, fy, s, sx, out a0, out a1, out a2);
            F(B, map, 0, E, 0, relief, top, k, cr, sr, fy, s, sx, out b0, out b1, out b2); F(B, map, 0, 0, E, relief, top, k, cr, sr, fy, s, sx, out c0, out c1, out c2);
            double ax = a0 - o0, ay = a1 - o1, az = a2 - o2, bx = b0 - o0, by = b1 - o1, bz = b2 - o2, cx = c0 - o0, cy = c1 - o1, cz = c2 - o2;
            bool flip = (ax * (by * cz - bz * cy) - ay * (bx * cz - bz * cx) + az * (bx * cy - by * cx)) < 0;
            var remap = new int[nv]; for (int q = 0; q < nv; q++) remap[q] = -1;
            int bas = P.Count / 3, i0len = I.Count;
            // the back of a relief lies against the wall
            // number the kept vertices in the order they are written below (by index), not the order triangles first reach them
            for (int i = 0; i < idx.Length; i += 3) if (!(relief && idx[i] >= half && idx[i + 1] >= half && idx[i + 2] >= half)) { remap[idx[i]] = remap[idx[i + 1]] = remap[idx[i + 2]] = 0; }
            int used = 0;
            for (int q = 0; q < nv; q++) if (remap[q] == 0) remap[q] = used++;
            for (int i = 0; i < idx.Length; i += 3)
            {
                if (relief && idx[i] >= half && idx[i + 1] >= half && idx[i + 2] >= half) continue;
                int n0 = bas + remap[idx[i]], n1 = bas + remap[idx[i + 1]], n2 = bas + remap[idx[i + 2]];
                if (flip) { I.Add(n0); I.Add(n2); I.Add(n1); } else { I.Add(n0); I.Add(n1); I.Add(n2); }
            }
            double rmin = 1e9, rmax = 0;
            for (int q = 0; q < nv; q++)
            {
                if (remap[q] < 0) continue;
                double x = pos[q * 3], y = pos[q * 3 + 1], z = pos[q * 3 + 2], zr = Zf(z, relief, top) * k, vx, vy, vz;
                At(B, map, x, y, zr, cr, sr, fy, s, sx, out vx, out vy, out vz);
                P.Add(vx * u); P.Add(vy * u); P.Add(vz * u); A.Add(B.ao[q]); S.Add((byte)id);
                T.Add(2 * Math.Abs(zr) * u);   // how thick the part stands here, metres
                if (relief)
                {   // the wall's own normal under this point, most of it at the foot and none at the crown
                    double wx, wy, wz; At(B, map, x, y, zr + 1, cr, sr, fy, s, sx, out wx, out wy, out wz);
                    double dx = wx - vx, dy = wy - vy, dz = wz - vz, dl = JsMath.Hypot(dx, dy, dz); if (dl == 0) dl = 1;
                    BN.Add(dx / dl); BN.Add(dy / dl); BN.Add(dz / dl); JW.Add(1 - JsMath.Smooth01(Math.Max(z, 0) / (0.7 * top)));
                }
                else if (L.radial)
                {
                    double rr = JsMath.Hypot(vx, vz); if (rr < rmin) rmin = rr; if (rr > rmax) rmax = rr;
                    if (rr > 1e-6) { BN.Add(vx / rr); BN.Add(0); BN.Add(vz / rr); } else { BN.Add(0); BN.Add(1); BN.Add(0); }
                    JW.Add(rr);   // the distance from the axis for now; turned into a weight below
                }
                else { BN.Add(0); BN.Add(1); BN.Add(0); JW.Add(0); }
            }
            if (!relief && L.radial) { double span = Math.Max(rmax - rmin, 1e-6); for (int q = bas; q < bas + used; q++) JW[q] = 0.7 * (1 - JsMath.Smooth01((JW[q] - rmin) / (0.3 * span))); }
            // the drawing on the surface
            float[] ln = B.lines;
            for (int i = 0; i < ln.Length; i += 6)
            {
                if (relief && ln[i + 2] < 0) continue;
                double v0x, v0y, v0z, v1x, v1y, v1z;
                F(B, map, ln[i], ln[i + 1], ln[i + 2], relief, top, k, cr, sr, fy, s, sx, out v0x, out v0y, out v0z); F(B, map, ln[i + 3], ln[i + 4], ln[i + 5], relief, top, k, cr, sr, fy, s, sx, out v1x, out v1y, out v1z);
                LN.Add(v0x * u); LN.Add(v0y * u); LN.Add(v0z * u); LN.Add(v1x * u); LN.Add(v1y * u); LN.Add(v1z * u);
            }
            bs[1] += (I.Count - i0len) / 3;

            // a lit pane behind a bay's holes: the triangles the holes took out, lying just off the wall
            int[] ci = B.cutIndices;
            if (L.pane && ci != null && ci.Length > 0)
            {
                int pbase = P.Count / 3; var re = new int[half]; for (int q = 0; q < half; q++) re[q] = -1;
                double lz = Math.Max(0.06 * top * k, 0.6); int n = 0;
                for (int i = 0; i < ci.Length; i++) if (re[ci[i]] < 0) re[ci[i]] = 0;
                for (int q = 0; q < half; q++) if (re[q] == 0)
                {
                    re[q] = n++;
                    double vx, vy, vz, wx, wy, wz; At(B, map, pos[q * 3], pos[q * 3 + 1], lz, cr, sr, fy, s, sx, out vx, out vy, out vz); At(B, map, pos[q * 3], pos[q * 3 + 1], lz + 1, cr, sr, fy, s, sx, out wx, out wy, out wz);
                    double qx = wx - vx, qy = wy - vy, qz = wz - vz, bl = JsMath.Hypot(qx, qy, qz); if (bl == 0) bl = 1;
                    P.Add(vx * u); P.Add(vy * u); P.Add(vz * u); A.Add(0.55); S.Add((byte)PaneSec); T.Add(9); BN.Add(qx / bl); BN.Add(qy / bl); BN.Add(qz / bl); JW.Add(1);
                }
                At(B, map, 0, 0, 0, cr, sr, fy, s, sx, out o0, out o1, out o2); At(B, map, E, 0, 0, cr, sr, fy, s, sx, out a0, out a1, out a2);
                At(B, map, 0, E, 0, cr, sr, fy, s, sx, out b0, out b1, out b2); At(B, map, 0, 0, E, cr, sr, fy, s, sx, out c0, out c1, out c2);
                bool fl = ((a0 - o0) * ((b1 - o1) * (c2 - o2) - (b2 - o2) * (c1 - o1)) - (a1 - o1) * ((b0 - o0) * (c2 - o2) - (b2 - o2) * (c0 - o0)) + (a2 - o2) * ((b0 - o0) * (c1 - o1) - (b1 - o1) * (c0 - o0))) < 0;
                for (int i = 0; i < ci.Length; i += 3)
                {
                    int n0 = pbase + re[ci[i]], n1 = pbase + re[ci[i + 1]], n2 = pbase + re[ci[i + 2]];
                    if (fl) { I.Add(n0); I.Add(n2); I.Add(n1); } else { I.Add(n0); I.Add(n1); I.Add(n2); }
                }
                stats.panes++; bs[1] += ci.Length / 3;
            }
            return true;
        }

        // a relief rises outward only, and leaves the wall at a slant (the flare)
        static double Zf(double z, bool relief, double top)
        {
            if (!relief) return z;
            double t = Math.Max(z, 0) / top;
            return top * (t + Flare * (t * t * (3 - 2 * t) - t));
        }

        static void At(SolidResult B, SpireMap map, double x, double y, double lz, double cr, double sr, double fy, double s, int sx, out double ox, out double oy, out double oz)
        {
            double px = B.cx + x, py = (B.cy - y) * fy;
            map.At(sx * (px * cr - py * sr) * s, (px * sr + py * cr) * s, lz, out ox, out oy, out oz);
        }

        static void F(SolidResult B, SpireMap map, double x, double y, double z, bool relief, double top, double k, double cr, double sr, double fy, double s, int sx, out double ox, out double oy, out double oz)
        {
            At(B, map, x, y, Zf(z, relief, top) * k, cr, sr, fy, s, sx, out ox, out oy, out oz);
        }

        public SpireSolidMesh Finish()
        {
            int n = P.Count / 3;
            var positions = new float[P.Count]; for (int i = 0; i < positions.Length; i++) positions[i] = (float)P[i];
            var indices = I.ToArray(); var normals = new float[n * 3];
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i] * 3, b = indices[i + 1] * 3, c = indices[i + 2] * 3;
                double ux = (double)positions[b] - positions[a], uy = (double)positions[b + 1] - positions[a + 1], uz = (double)positions[b + 2] - positions[a + 2];
                double vx = (double)positions[c] - positions[a], vy = (double)positions[c + 1] - positions[a + 1], vz = (double)positions[c + 2] - positions[a + 2];
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;   // area weighted
                normals[a] = (float)(normals[a] + nx); normals[a + 1] = (float)(normals[a + 1] + ny); normals[a + 2] = (float)(normals[a + 2] + nz);
                normals[b] = (float)(normals[b] + nx); normals[b + 1] = (float)(normals[b + 1] + ny); normals[b + 2] = (float)(normals[b + 2] + nz);
                normals[c] = (float)(normals[c] + nx); normals[c + 1] = (float)(normals[c + 1] + ny); normals[c + 2] = (float)(normals[c + 2] + nz);
            }
            for (int i = 0; i < n; i++)
            {
                double x = normals[i * 3], y = normals[i * 3 + 1], z = normals[i * 3 + 2], l = JsMath.Hypot(x, y, z);
                if (l < 1e-12) { normals[i * 3 + 1] = 1; continue; }
                normals[i * 3] = (float)(x / l); normals[i * 3 + 1] = (float)(y / l); normals[i * 3 + 2] = (float)(z / l);
            }
            stats.tris = indices.Length / 3; stats.verts = n;
            stats.ms = clock != null ? clock.Elapsed.TotalMilliseconds : 0;
            return new SpireSolidMesh
            {
                positions = positions, normals = normals, ao = F32(A), thin = F32(T), blend = F32(BN), join = F32(JW), sec = S.ToArray(), indices = indices, lines = F32(LN), stats = stats,
            };
        }
        static float[] F32(List<double> a) { var o = new float[a.Count]; for (int i = 0; i < o.Length; i++) o[i] = (float)a[i]; return o; }
    }
}
