// Forge.Motion: the surface, what a creature stands, walks and climbs on. A port of packages/core/surface.js
// (and so of games/the-maw/engine/src/surface.rs, which is matched to it).
//
// A surface answers three questions about a point:
//   Sample(x, y, z, out s)    s.d (distance from the surface, + in the air, - inside), s.nx/ny/nz (its normal)
//   Project(x, y, z, out p)   the nearest point on the surface
//   GroundOnly()              the same world with only the ground in it (what a creature that cannot climb sees)
// and the body does the rest. There is no mesh and no BVH: a tower is a solid of revolution, so a point's distance to it is
// a 2D distance to its profile; a wall is a box.
//
//   Surface.Heightfield(H)                 the ground, exactly as the body has always read it
//   Surface.Tower(spec)                    a tower: profile = radius, y pairs up its outside, base first
//   Surface.Wall(spec)                     a wall: a slab between two points, flat on top
//   Surface.World(H, towers, walls)        ground, towers and walls together
//
// The ground reports its normal as straight up and its distance as height above H(x, z), on purpose: the body reads a slope
// from where its feet stand, so the ground's own normal would count it twice. A tower reports its true normal.
//
// Layout: parts are structs over flat double arrays (tower outlines, wall frames). The one thing that is not flat data is the
// ground itself, an IHeightField: for Burst it has to become a sampled grid or a function pointer.
// A Surface holds a little scratch for blending normals, so one Surface must not be sampled from two threads at once.
using System;
using System.Collections.Generic;

namespace Forge.Motion
{
    /// <summary>The ground: its height at (x, z).</summary>
    public interface IHeightField { double Height(double x, double z); }

    public sealed class FlatGround : IHeightField
    {
        public double y;
        public FlatGround(double y = 0) { this.y = y; }
        public double Height(double x, double z) { return y; }
    }

    public struct SurfaceSample { public double d, nx, ny, nz; }

    public sealed class TowerSpec
    {
        public double x, z;
        /// <summary>radius, y, radius, y ... up the tower's outside, base first (at least two points).</summary>
        public double[] profile;
    }

    public sealed class WallSpec
    {
        public double x0, z0, x1, z1;
        /// <summary>t: half thickness. y0: base (buried). y1: top.</summary>
        public double t, y0, y1;
    }

    public enum SurfaceKind : byte { Ground = 0, Tower = 1, Wall = 2 }

    public sealed class Surface
    {
        struct Part
        {
            public SurfaceKind kind;
            public IHeightField H;               // ground
            // tower: axis, bounds, and where its outline is in `ring` (points) and `edges` (ax, ay, bx, by)
            public double cx, cz, R, y0, y1;
            public int ring0, ringN, edge0, edgeN;
            // wall: its frame
            public double wx0, wz0, ux, uz, hu, hy, ym, t;
        }

        struct Hit { public double d, nx, ny, nz; public bool on; }

        readonly Part[] parts;
        readonly double[] ring, edges;
        readonly Hit[] hit;
        Surface groundOnly;

        /// <summary>How far apart two surfaces' normals still blend (a concave corner turns smoothly).</summary>
        public readonly double soft;
        /// <summary>A part farther than this from a point is not asked.</summary>
        public readonly double cull;

        public int PartCount { get { return parts.Length; } }
        public SurfaceKind KindOf(int part) { return parts[part].kind; }

        Surface(Part[] parts, double[] ring, double[] edges, double soft, double cull)
        {
            this.parts = parts; this.ring = ring; this.edges = edges; this.soft = soft; this.cull = cull; hit = new Hit[parts.Length];
        }

        // ---- building ----

        public static Surface Heightfield(IHeightField H) { return World(H, null, null); }
        public static Surface Tower(TowerSpec spec) { return Build(null, new[] { spec }, null, 0.18, 3); }
        public static Surface Wall(WallSpec spec) { return Build(null, null, new[] { spec }, 0.18, 3); }
        public static Surface World(IHeightField H, IList<TowerSpec> towers, IList<WallSpec> walls, double soft = 0.18, double cull = 3)
        {
            return Build(H ?? new FlatGround(0), towers, walls, soft, cull);
        }

        static Surface Build(IHeightField H, IList<TowerSpec> towers, IList<WallSpec> walls, double soft, double cull)
        {
            var P = new List<Part>(); var ring = new List<double>(); var edges = new List<double>();
            if (H != null) P.Add(new Part { kind = SurfaceKind.Ground, H = H });
            if (towers != null) foreach (var spec in towers)
            {
                var pr = spec.profile;
                if (pr == null || pr.Length < 4) throw new ArgumentException("Surface.Tower: a profile needs at least two points");
                int n = pr.Length / 2;
                var p = new Part { kind = SurfaceKind.Tower, cx = spec.x, cz = spec.z, ring0 = ring.Count / 2, ringN = n + 2, edge0 = edges.Count / 4, edgeN = n + 1 };
                double topR = pr[(n - 1) * 2], topY = pr[(n - 1) * 2 + 1], botR = pr[0], botY = pr[1];
                // the closed polygon, for inside / outside: up the profile, across the top to the axis, down the axis
                for (int i = 0; i < n; i++) { ring.Add(pr[i * 2]); ring.Add(pr[i * 2 + 1]); }
                ring.Add(0); ring.Add(topY); ring.Add(0); ring.Add(botY);
                // the real boundary (the axis edge is not one)
                for (int i = 0; i + 1 < n; i++) { edges.Add(pr[i * 2]); edges.Add(pr[i * 2 + 1]); edges.Add(pr[i * 2 + 2]); edges.Add(pr[i * 2 + 3]); }
                edges.Add(topR); edges.Add(topY); edges.Add(0); edges.Add(topY);
                edges.Add(0); edges.Add(botY); edges.Add(botR); edges.Add(botY);
                double R = 0, y0 = 1e9, y1 = -1e9;
                for (int i = 0; i < n; i++) { R = Math.Max(R, pr[i * 2]); y0 = Math.Min(y0, pr[i * 2 + 1]); y1 = Math.Max(y1, pr[i * 2 + 1]); }
                p.R = R; p.y0 = y0; p.y1 = y1;
                P.Add(p);
            }
            if (walls != null) foreach (var s in walls)
            {
                double dx = s.x1 - s.x0, dz = s.z1 - s.z0, L = M.Hypot(dx, dz); if (L == 0) L = 1e-6;
                double hu = L / 2;
                P.Add(new Part
                {
                    kind = SurfaceKind.Wall, wx0 = s.x0, wz0 = s.z0, ux = dx / L, uz = dz / L, hu = hu, hy = (s.y1 - s.y0) / 2, ym = (s.y0 + s.y1) / 2, t = s.t,
                    R = hu + s.t, cx = (s.x0 + s.x1) / 2, cz = (s.z0 + s.z1) / 2, y0 = s.y0, y1 = s.y1,
                });
            }
            return new Surface(P.ToArray(), ring.ToArray(), edges.ToArray(), soft, cull);
        }

        /// <summary>The same world with only its ground: what a creature that does not climb stands on.</summary>
        public Surface GroundOnly()
        {
            if (groundOnly == null)
            {
                int n = 0; for (int i = 0; i < parts.Length; i++) if (parts[i].kind == SurfaceKind.Ground) n++;
                var g = new Part[n]; n = 0;
                for (int i = 0; i < parts.Length; i++) if (parts[i].kind == SurfaceKind.Ground) g[n++] = parts[i];
                groundOnly = new Surface(g, ring, edges, soft, cull);
            }
            return groundOnly;
        }

        // ---- asking ----

        /// <summary>The nearest surface at a point: its distance, and a normal blended across any other surface about as near.</summary>
        public void Sample(double x, double y, double z, out SurfaceSample o)
        {
            var P = parts;
            if (P.Length == 1) { SamplePart(ref P[0], x, y, z, out o); return; }
            double dmin = 1e18, nx = 0, ny = 0, nz = 0;
            for (int i = 0; i < P.Length; i++)
            {
                hit[i].on = Near(ref P[i], x, y, z, cull);
                if (hit[i].on)
                {
                    SurfaceSample s; SamplePart(ref P[i], x, y, z, out s);
                    hit[i].d = s.d; hit[i].nx = s.nx; hit[i].ny = s.ny; hit[i].nz = s.nz;
                    if (s.d < dmin) dmin = s.d;
                }
            }
            for (int i = 0; i < P.Length; i++)
            {
                if (!hit[i].on) continue;
                double w = M.Exp(-(Math.Abs(hit[i].d) - Math.Abs(dmin)) / soft);
                if (w < 0.02) continue;
                nx += hit[i].nx * w; ny += hit[i].ny * w; nz += hit[i].nz * w;
            }
            double l = M.Hypot(nx, ny, nz); if (l == 0) l = 1;
            o.d = dmin; o.nx = nx / l; o.ny = ny / l; o.nz = nz / l;
        }

        /// <summary>The nearest point on the nearest part.</summary>
        public void Project(double x, double y, double z, out V3 o)
        {
            var P = parts;
            if (P.Length == 1) { ProjectPart(ref P[0], x, y, z, out o); return; }
            int best = -1; double bd = 1e18;
            for (int i = 0; i < P.Length; i++)
            {
                if (!Near(ref P[i], x, y, z, cull)) continue;
                SurfaceSample s; SamplePart(ref P[i], x, y, z, out s); double d = Math.Abs(s.d);
                if (d < bd) { bd = d; best = i; }
            }
            if (best < 0) best = 0;
            ProjectPart(ref P[best], x, y, z, out o);
        }

        // a cheap lower bound on |d|: false when the point is farther than r from the whole part
        static bool Near(ref Part p, double x, double y, double z, double r)
        {
            if (p.kind == SurfaceKind.Ground) return true;
            double rho = M.Hypot(x - p.cx, z - p.cz);
            return Math.Max(Math.Max(rho - p.R, p.y0 - y), Math.Max(y - p.y1, 0)) <= r;
        }

        void SamplePart(ref Part p, double x, double y, double z, out SurfaceSample o)
        {
            switch (p.kind)
            {
                case SurfaceKind.Ground:
                    o.d = y - p.H.Height(x, z); o.nx = 0; o.ny = 1; o.nz = 0; return;
                case SurfaceKind.Tower:
                {
                    double dx = x - p.cx, dz = z - p.cz, rho = M.Hypot(dx, dz), ux = rho > 1e-9 ? dx / rho : 1, uz = rho > 1e-9 ? dz / rho : 0;
                    double qx, qy, ex, ey;
                    double dist = Nearest(ref p, rho, y, out qx, out qy, out ex, out ey); bool isIn = Inside(ref p, rho, y);
                    double nr, ny;
                    if (dist > 1e-7) { double s = isIn ? -1 : 1; nr = ((rho - qx) / dist) * s; ny = ((y - qy) / dist) * s; }
                    else { double l = M.Hypot(ex, ey); if (l == 0) l = 1; nr = ey / l; ny = -ex / l; }   // on the edge: its own normal (outward is to the right of up)
                    o.d = isIn ? -dist : dist; o.nx = nr * ux; o.ny = ny; o.nz = nr * uz; return;
                }
                default:
                {
                    double a, b, c; WallFrame(ref p, x, y, z, out a, out b, out c);
                    double qa = Math.Abs(a) - p.hu, qb = Math.Abs(b) - p.t, qc = Math.Abs(c) - p.hy;
                    double oa = Math.Max(qa, 0), ob = Math.Max(qb, 0), oc = Math.Max(qc, 0), outd = M.Hypot(oa, ob, oc);
                    double na, nb, nc, d;
                    if (outd > 0) { d = outd; na = (oa / outd) * (a < 0 ? -1 : 1); nb = (ob / outd) * (b < 0 ? -1 : 1); nc = (oc / outd) * (c < 0 ? -1 : 1); }
                    else { d = Math.Max(Math.Max(qa, qb), qc); na = nb = nc = 0; if (d == qa) na = a < 0 ? -1 : 1; else if (d == qb) nb = b < 0 ? -1 : 1; else nc = c < 0 ? -1 : 1; }
                    o.d = d; o.nx = na * p.ux - nb * p.uz; o.nz = na * p.uz + nb * p.ux; o.ny = nc; return;
                }
            }
        }

        void ProjectPart(ref Part p, double x, double y, double z, out V3 o)
        {
            switch (p.kind)
            {
                case SurfaceKind.Ground:
                    o.x = x; o.y = p.H.Height(x, z); o.z = z; return;
                case SurfaceKind.Tower:
                {
                    double dx = x - p.cx, dz = z - p.cz, rho = M.Hypot(dx, dz), ux = rho > 1e-9 ? dx / rho : 1, uz = rho > 1e-9 ? dz / rho : 0;
                    double qx, qy, ex, ey; Nearest(ref p, rho, y, out qx, out qy, out ex, out ey);
                    o.x = p.cx + qx * ux; o.y = qy; o.z = p.cz + qx * uz; return;
                }
                default:
                {
                    double a, b, c; WallFrame(ref p, x, y, z, out a, out b, out c);
                    double qa = Math.Abs(a) - p.hu, qb = Math.Abs(b) - p.t, qc = Math.Abs(c) - p.hy;
                    if (qa > 0 || qb > 0 || qc > 0) { a = Math.Max(-p.hu, Math.Min(p.hu, a)); b = Math.Max(-p.t, Math.Min(p.t, b)); c = Math.Max(-p.hy, Math.Min(p.hy, c)); }
                    else { double m = Math.Max(Math.Max(qa, qb), qc); if (m == qa) a = p.hu * (a < 0 ? -1 : 1); else if (m == qb) b = p.t * (b < 0 ? -1 : 1); else c = p.hy * (c < 0 ? -1 : 1); }
                    o.x = p.wx0 + (a + p.hu) * p.ux - b * p.uz; o.z = p.wz0 + (a + p.hu) * p.uz + b * p.ux; o.y = c + p.ym; return;
                }
            }
        }

        // along, across, up in the wall's own frame
        static void WallFrame(ref Part p, double x, double y, double z, out double a, out double b, out double c)
        {
            double px = x - p.wx0, pz = z - p.wz0;
            a = px * p.ux + pz * p.uz - p.hu; b = -px * p.uz + pz * p.ux; c = y - p.ym;
        }

        bool Inside(ref Part p, double px, double py)
        {
            bool c = false; int n = p.ringN;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double ax = ring[(p.ring0 + i) * 2], ay = ring[(p.ring0 + i) * 2 + 1], bx = ring[(p.ring0 + j) * 2], by = ring[(p.ring0 + j) * 2 + 1];
                if ((ay > py) != (by > py) && px < ((bx - ax) * (py - ay)) / (by - ay) + ax) c = !c;
            }
            return c;
        }

        // nearest boundary point to (px, py) in the (radius, y) half plane, the edge's direction there, and its distance
        double Nearest(ref Part p, double px, double py, out double qx0, out double qy0, out double ex, out double ey)
        {
            double best = 1e18; qx0 = 0; qy0 = 0; ex = 0; ey = 0;
            for (int e = 0; e < p.edgeN; e++)
            {
                int o = (p.edge0 + e) * 4;
                double ax = edges[o], ay = edges[o + 1], bx = edges[o + 2], by = edges[o + 3], dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
                double t = l2 > 0 ? ((px - ax) * dx + (py - ay) * dy) / l2 : 0; t = t < 0 ? 0 : t > 1 ? 1 : t;
                double qx = ax + dx * t, qy = ay + dy * t, d2 = (px - qx) * (px - qx) + (py - qy) * (py - qy);
                if (d2 < best) { best = d2; qx0 = qx; qy0 = qy; ex = dx; ey = dy; }
            }
            return Math.Sqrt(best);
        }
    }
}
