// Forge.Spire (logic): a genome stood up in the round. A port of packages/city/creature-spire.js buildSpireGL2 (ringBays, the emit and
// map of every part, the lathed body) and, when asked for solids, of packages/city/spire-solid.js through SpireSolidSink.
//
//   var kit = SpireKit.Parse(json);
//   var g   = SpireGenerator.NewGenome("lighthouse", 7, kit);
//   var def = SpireBuild.Build(g, kit, new SpireBuildOptions { solid = true });
//
// How each section reads in the round (as the web):
//   terraces + drums  wrapped on their cylinder; bays re-counted for the full circumference
//   cornice, friezes  repeated all the way round            level lines   true circles
//   shaft core, segs  wrapped round the shaft               ribs, hooks, buttresses   radial fins (spun planes, mirrored: 2K around)
//   crown blade fans  swept round the axis (K = 6: 12 a fan)  halo, lamp, spire   crossed planes (K = 2)
//   wall, roofs, dome, needle   their edge spun round the axis; lancets and an arcade wrapped on the wall
//   gate              a flat frame with a little depth
//
// Scale: 1 px of the Spire Forge sheet = 1/16 m (options.unit). Output is in metres, the tower's own space: x, y up, z; the axis is x = z = 0
// and the ground y = 0. (The web's space is right-handed; Unity's is left-handed. The runtime draws these numbers as they are, which
// shows the tower mirrored left to right against the web. A tower is symmetric about its axis apart from which way an ornament's
// drawing runs, so nothing is done about it.)
//
// Draw order, constants and every step of arithmetic follow the web, so the line list and the meshes come out in the web's order
// (Spire/Tests compares them with the web's own output).
// No UnityEngine.
using System;
using System.Collections.Generic;
using Forge.Kit.Bake;

namespace Forge.Spire
{
    public sealed class SpireBuildOptions
    {
        /// <summary>Metres to a sheet px.</summary>
        public double unit = 1.0 / 16;
        /// <summary>The smallest feature worth drawing, in sheet px as stood. 0 keeps every point; the web passes 3 with solids and more for a far tower.</summary>
        public double detail = 0;
        /// <summary>Turns every spun plane about the axis (radians).</summary>
        public double phase = 0;
        /// <summary>The body is drawn this much inside its true radius, so ornament lying on the wall is in front of it.</summary>
        public double inset = 0.96;
        public int occluderSegments = 40;
        /// <summary>Split the body's sides into rows no taller than this (sheet px). 0: one row a side.</summary>
        public double occluderRows = 0;
        /// <summary>A line with no stroke colour of its own takes this (the web's mint).</summary>
        public float[] color = { 0.5f, 0.95f, 0.7f };
        /// <summary>Every line takes `color`, whatever its stroke.</summary>
        public bool forceColor = false;
        /// <summary>Stand the kit parts up as solids (PartSolid) instead of flat lines; a part with no closed outline stays lines.</summary>
        public bool solid = false;
        /// <summary>How finely a solid part is meshed: 0.6 light (the web's World Scene), 1 normal, 1.4 full.</summary>
        public double solidDetail = 0.6;
        /// <summary>How far a solid stands off its drawing (1: as the rules say).</summary>
        public double solidDepth = 1;
    }

    public enum SpireStand : byte
    {
        /// <summary>Bent onto a cylinder of radius r, centred at an angle (bays, friezes, the core).</summary>
        Tangent,
        /// <summary>A flat elevation in a plane through the axis (fins, fans, the crown).</summary>
        Spun,
    }

    /// <summary>
    /// One kit part stood in the tower. Placements made by one rule (a frieze row, a ring of bays, one fin spun round) share a `group`:
    /// every one of them is the group's first turned about the axis by (turn - first.turn), where a turn t takes (x, z) to
    /// (x cos t + z sin t, -x sin t + z cos t). So a group can be drawn as one mesh and a list of turns.
    /// (A fin's mirrored twin is its fin a half turn round. For its lines that is exact; a solid fin is the same on both faces, so its
    /// twin is the same shape with front and back exchanged.)
    /// </summary>
    public sealed class SpirePlacement
    {
        public SpirePart part; public string sec;
        /// <summary>Which storey (SpireDef.layout.tiers), and which of `around` places round the axis.</summary>
        public int tier, sector, around;
        public int group; public SpireStand stand;
        public double turn;
        /// <summary>Sheet px: height, radius (Tangent) or distance of the part's origin from the axis (Spun), scale; degrees: rot.</summary>
        public double y, r, s, rot;
        public bool flipY; public int side = 1;
        /// <summary>Its line colour's weight (the web's WEIGHT x opacity).</summary>
        public double weight;
        /// <summary>It was made solid (its geometry is in SpireDef.solid); otherwise it is lines in SpireDef.linePositions.</summary>
        public bool solid;
        /// <summary>Segments in SpireDef.linePositions / lineColors.</summary>
        public int lineStart, lineCount;
        /// <summary>Ranges in SpireDef.solid: vertices, indices (not triangles), and segments of solid.lines.</summary>
        public int vertexStart, vertexCount, indexStart, indexCount, solidLineStart, solidLineCount;
    }

    /// <summary>The lathed body (web: occluder): frusta with caps, and a gate's boxes. uv: metres up its wall, the wall's height in metres (0, 0 where it is not a steep wall).</summary>
    public sealed class SpireBody { public float[] positions, normals, uv; public int[] indices; }

    public sealed class SpireSolidStats { public int parts, bakes, tris, verts, baked, holes, panes; public double ms; public readonly Dictionary<string, int[]> bySec = new Dictionary<string, int[]>(StringComparer.Ordinal); }

    /// <summary>The kit parts as one triangle mesh (spire-solid.js finish()). Per vertex: ao 1 open .. 0.35 in a crease; thin: how thick the part stands there (metres);
    /// blend + join: the normal of what the part stands on and how much of it to use; sec: an index into SpireSolidSink.Secs.</summary>
    public sealed class SpireSolidMesh
    {
        public float[] positions, normals, ao, thin, blend, join; public byte[] sec; public int[] indices;
        /// <summary>Segment pairs: each part's own drawing, lying on its surface.</summary>
        public float[] lines;
        public SpireSolidStats stats;
    }

    public sealed class SpireDef
    {
        public SpireGenome genome; public SpireLayoutData layout; public SpireBuildOptions options;
        /// <summary>Line segments, two points each (x, y, z, x, y, z), metres; and their colours (r, g, b, r, g, b), display values.</summary>
        public float[] linePositions, lineColors;
        public SpireBody body;
        /// <summary>null unless options.solid.</summary>
        public SpireSolidMesh solid;
        public readonly List<SpirePlacement> placements = new List<SpirePlacement>();
        public int groups;
        /// <summary>The tower's outside as radius, y pairs up it, base first, metres: what Forge.Motion.Surface.Tower takes (a walker climbs it).</summary>
        public double[] climbProfile;
        /// <summary>Metres: its height, its widest radius, the middle of its crown.</summary>
        public double top, reach, crownY;
        public int Segments { get { return linePositions.Length / 6; } }
        public double buildMs;
    }

    /// <summary>map(lx, lyDown, lz): where a point of a part (already scaled, turned and flipped; y down as the sheet; lz off the part's plane) stands in the tower, sheet px.</summary>
    public abstract class SpireMap { public abstract void At(double lx, double ly, double lz, out double x, out double y, out double z); }

    sealed class SpunMap : SpireMap
    {
        public double ox, y, cp, sp;
        public override void At(double lx, double ly, double lz, out double x, out double yy, out double z) { double X = ox + lx; x = X * cp - lz * sp; yy = y - ly; z = X * sp + lz * cp; }
    }
    sealed class TanMap : SpireMap
    {
        public double a0, r, y;
        public override void At(double lx, double ly, double lz, out double x, out double yy, out double z) { double a = a0 + lx / r, R = r + lz; x = R * Math.Sin(a); yy = y - ly; z = R * Math.Cos(a); }
    }

    public static class SpireBuild
    {
        const double TAU = Math.PI * 2;

        /// <summary>creature-spire.js WEIGHT: how bright each section's lines are.</summary>
        public static double Weight(string sec)
        {
            switch (sec)
            {
                case "rail": return 0.7; case "bay": return 0.95; case "pilaster": return 0.7; case "cornice": return 0.8; case "frieze": return 0.8; case "parapet": return 0.85;
                case "drop": return 0.6; case "core": return 1.0; case "neck": return 1.0; case "fin": return 0.9; case "corner": return 0.9; case "butt": return 0.85;
                case "fan": return 1.1; case "halo": return 0.75; case "haloBead": return 0.8; case "lamp": return 1.25; case "spire": return 1.1;
            }
            return 1;
        }
        /// <summary>creature-spire.js SPUN: how many planes a section's part is spun into.</summary>
        public static int Spun(string sec)
        {
            switch (sec) { case "fin": return 4; case "corner": return 2; case "butt": return 3; case "fan": return 6; case "halo": return 2; case "haloBead": return 2; case "lamp": return 2; case "spire": return 2; }
            return 2;
        }

        sealed class Builder
        {
            public SpireGenome g; public SpireKit kit; public SpireBuildOptions o; public SpireLayoutData L; public SpireDef def;
            public double u; public SpireSolidSink sink;
            public readonly List<float> pos = new List<float>(), col = new List<float>();
            int groups;
            readonly float[] rgb = new float[3];

            public int NewGroup() { return groups++; }
            public int Groups { get { return groups; } }

            void Seg(double ax, double ay, double az, double bx, double by, double bz, float[] c)
            {
                pos.Add((float)(ax * u)); pos.Add((float)(ay * u)); pos.Add((float)(az * u)); pos.Add((float)(bx * u)); pos.Add((float)(by * u)); pos.Add((float)(bz * u));
                col.Add(c[0]); col.Add(c[1]); col.Add(c[2]); col.Add(c[0]); col.Add(c[1]); col.Add(c[2]);
            }
            float[] Tint(float[] own, double w)
            {
                var c = (!o.forceColor && own != null) ? own : o.color;
                rgb[0] = (float)Math.Min(1, c[0] * w); rgb[1] = (float)Math.Min(1, c[1] * w); rgb[2] = (float)Math.Min(1, c[2] * w);
                return rgb;
            }

            // a part's polylines through map; or, with a sink that takes it, the part made solid through the same map
            void Emit(SpirePart p, double s, double rot, bool flipY, int sx, SpireMap map, double w, SpirePlacement pl)
            {
                pl.part = p; pl.s = s; pl.rot = rot; pl.flipY = flipY; pl.side = sx; pl.weight = w;
                pl.lineStart = pos.Count / 6;
                def.placements.Add(pl);
                if (sink != null)
                {
                    pl.vertexStart = sink.VertexCount; pl.indexStart = sink.IndexCount; pl.solidLineStart = sink.LineCount;
                    if (sink.Part(p, s, rot, flipY, sx, map, pl.sec))
                    {
                        pl.solid = true; pl.vertexCount = sink.VertexCount - pl.vertexStart; pl.indexCount = sink.IndexCount - pl.indexStart; pl.solidLineCount = sink.LineCount - pl.solidLineStart;
                        return;
                    }
                }
                double r = rot * Math.PI / 180, cr = Math.Cos(r), sr = Math.Sin(r), fy = flipY ? -1 : 1;
                var polys = o.detail > 0 ? SpireKit.Simplified(p, o.detail / Math.Max(s, 1e-3)) : p.polys;
                foreach (var poly in polys)
                {
                    var c = Tint(poly.rgb, w); var q = poly.pts; int n = q.Length / 2;
                    double px0 = 0, py0 = 0, pz0 = 0;
                    for (int i = 0; i < n; i++)
                    {
                        double px = q[i * 2], py = q[i * 2 + 1] * fy, vx, vy, vz;
                        map.At(sx * (px * cr - py * sr) * s, (px * sr + py * cr) * s, 0, out vx, out vy, out vz);
                        if (i > 0) Seg(px0, py0, pz0, vx, vy, vz, c);
                        px0 = vx; py0 = vy; pz0 = vz;
                    }
                }
                pl.lineCount = pos.Count / 6 - pl.lineStart;
            }

            // radial fin: the flat elevation spun into K planes through the axis (mirrored twin = opposite side)
            void SpunItem(SpireItem it, int k)
            {
                int[] sides = it.mirror ? new[] { 1, -1 } : new[] { 1 }; double w = Weight(it.sec) * it.op;
                int group = NewGroup(), around = k * sides.Length, sector = 0;
                for (int q = 0; q < k; q++)
                {
                    double phi = ((double)q / k) * Math.PI + o.phase, cp = Math.Cos(phi), sp = Math.Sin(phi);
                    foreach (int sd in sides)
                    {
                        var pl = new SpirePlacement { sec = it.sec, tier = it.tier, sector = sector++, around = around, group = group, stand = SpireStand.Spun, turn = -phi + (sd < 0 ? Math.PI : 0), y = it.y, r = it.x };
                        Emit(it.p, it.s, it.rot, it.flipY, sd, new SpunMap { ox = sd * it.x, y = it.y, cp = cp, sp = sp }, w, pl);
                    }
                }
            }

            // tangent: the part bent onto a cylinder of radius r, centred at angle a
            public void Tan(string sec, SpirePart p, double a, double r, double y, double s, int tier, int group, int sector, int around)
            {
                var pl = new SpirePlacement { sec = sec, tier = tier, sector = sector, around = around, group = group, stand = SpireStand.Tangent, turn = a, y = y, r = r };
                Emit(p, s, 0, false, 1, new TanMap { a0 = a, r = r, y = y }, Weight(sec), pl);
            }

            public void Circle(double y, double r, double w)
            {
                int n = (int)Math.Max(24, Math.Min(160, JsMath.Round(TAU * r / 10)));
                var c = Tint(null, w);
                for (int i = 0; i < n; i++)
                {
                    double a0 = ((double)i / n) * TAU, a1 = ((i + 1.0) / n) * TAU;
                    Seg(r * Math.Sin(a0), y, r * Math.Cos(a0), r * Math.Sin(a1), y, r * Math.Cos(a1), c);
                }
            }

            public void WrapRow(string sec, SpirePart p, double y, double r, double s, int tier)
            {
                double step = p.w * s * 1.08; int n = (int)Math.Max(3, Math.Floor(TAU * r / step));
                int group = NewGroup();
                for (int i = 0; i < n; i++) Tan(sec, p, ((i + 0.5) / n) * TAU, r, y, s, tier, group, i, n);
            }

            public void Rail(double y, double r, double w) { Circle(y, r, Weight("rail") * w); }

            public void Line(double a, double r, double y0, double y1, string sec)
            {
                var c = Tint(null, Weight(sec));   // the web: W[sec] || 0.7; every section it is called for has a weight
                Seg(r * Math.Sin(a), y0, r * Math.Cos(a), r * Math.Sin(a), y1, r * Math.Cos(a), c);
            }

            // bays, laid out for a closed ring (port of dressBand): cornice strip, then bays, the count from the full circumference.
            // The bay facing you (and the one facing away) is the centre bay; the bays at the silhouette edges are the end bays.
            public void RingBays(SpireBand b)
            {
                var B = g.bays; double hgt = b.yTop - b.yBot, margin = 5, r = (double.IsNaN(b.rOut) || b.rOut == 0) ? b.half : b.rOut;
                double zoneTop = b.yTop;   // y up: top is the larger number
                if (hgt >= 28)
                {
                    double ch = hgt * 0.24;
                    if (b.cornice != null) WrapRow("cornice", b.cornice, b.yTop - (ch / 2 + 1), r, SpireLayout.Clamp(ch * 0.8 / b.cornice.h, 0.45, 1.15), b.tier);
                    Rail(b.yTop - (ch + 1), r, 0.7);
                    zoneTop = b.yTop - (ch + 1);
                }
                double zoneH = zoneTop - b.yBot, circ = TAU * Math.Max(4, b.half - margin);
                int n = (int)Math.Max(3, JsMath.Round(circ / SpireLayout.Clamp(B.width, 12, 120))); double bw = circ / n;
                int q1 = (int)JsMath.Round(n / 4.0), q3 = (int)JsMath.Round(3 * n / 4.0), back = n % 2 != 0 ? -1 : n / 2;
                Func<string, SpireRule> rule = (pos) => B.Get(b.fam + "." + b.lvl + "." + pos) ?? B.Get(b.fam + "." + pos) ?? B.Get("base." + pos);
                var cache = new Dictionary<string, SpirePart>(StringComparer.Ordinal); var groupOf = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < n; i++)
                {
                    string pos = i == 0 || i == back ? "center" : i == q1 || i == q3 ? "end" : "side";
                    var rl = rule(pos);
                    if (rl == null || string.IsNullOrEmpty(rl.part)) continue;
                    SpirePart p; if (!cache.TryGetValue(rl.part, out p)) cache[rl.part] = p = kit.Part(rl.part, "bead");
                    if (p == null) continue;
                    double box = Math.Min(bw * 0.86, zoneH * 0.86) * SpireLayout.Clamp(B.size, 0.3, 1.2) * ((double.IsNaN(rl.scale) || rl.scale == 0) ? 1 : rl.scale);
                    double s = SpireLayout.Clamp(box / Math.Max(p.w, p.h), 0.12, 1.8);
                    string gk = p.id + "|" + s.ToString("R", System.Globalization.CultureInfo.InvariantCulture); int group;
                    if (!groupOf.TryGetValue(gk, out group)) groupOf[gk] = group = NewGroup();
                    Tan("bay", p, ((double)i / n) * TAU, r, b.yBot + zoneH * 0.5, s, b.tier, group, i, n);
                }
                var pr = B.Get(b.fam + ".pilaster"); var pp = pr != null && !string.IsNullOrEmpty(pr.part) ? kit.Part(pr.part, "segment") : null;
                int pg = pp != null ? NewGroup() : -1;
                for (int i = 0; i < n; i++)
                {
                    double a = ((i + 0.5) / n) * TAU;
                    if (pp != null) Tan("pilaster", pp, a, r, b.yBot + zoneH * 0.5, SpireLayout.Clamp(zoneH * 0.92 / pp.h, 0.12, 1.4), b.tier, pg, i, n);
                    else Line(a, r, b.yBot, zoneTop, "pilaster");
                }
            }

            public void Run()
            {
                foreach (var pf in L.profiles)
                {
                    var c = Tint(null, pf.w); var p = pf.pts;
                    for (int q = 0; q < pf.k; q++)
                    {
                        double phi = ((double)q / pf.k) * Math.PI + o.phase, cp = Math.Cos(phi), sp = Math.Sin(phi);
                        foreach (int sd in new[] { 1, -1 })
                            for (int i = 2; i < p.Length; i += 2)
                                Seg(sd * p[i - 2] * cp, p[i - 1], sd * p[i - 2] * sp, sd * p[i] * cp, p[i + 1], sd * p[i] * sp, c);
                    }
                }
                foreach (var ar in L.arches)
                {
                    var c = Tint(null, ar.w); var p = ar.pts;
                    for (int i = 0; i < ar.n; i++)
                    {
                        double a0 = ((i + 0.5) / ar.n) * TAU, px = 0, py = 0, pz = 0;
                        for (int k = 0; k < p.Length; k += 2)
                        {
                            double a = a0 + p[k] / ar.r, vx = ar.r * Math.Sin(a), vy = p[k + 1], vz = ar.r * Math.Cos(a);
                            if (k > 0) Seg(px, py, pz, vx, vy, vz, c);
                            px = vx; py = vy; pz = vz;
                        }
                    }
                }
                foreach (var pl in L.planes)
                {
                    var c = Tint(null, pl.w); var p = pl.pts;
                    if (pl.tie) { Seg(p[0], p[1], -pl.z, p[0], p[1], pl.z, c); continue; }
                    for (int i = 2; i < p.Length; i += 2) Seg(p[i - 2], p[i - 1], pl.z, p[i], p[i + 1], pl.z, c);
                }
                foreach (var rl in L.rails) Rail(rl.y, rl.r, rl.w);
                foreach (var b in L.bands) RingBays(b);
                foreach (var wr in L.wraps) WrapRow(wr.sec, wr.p, wr.y, wr.r, wr.s, wr.tier);
                foreach (var d in L.drops)
                {
                    int group = NewGroup();
                    for (int i = 0; i < d.n; i++)
                    {
                        double a = ((i + 0.5) / d.n) * TAU;
                        Line(a, d.r, d.y, d.y - d.len, "drop");
                        Tan("drop", d.bead, a, d.r, d.y - 13, d.s, d.tier, group, i, d.n);
                    }
                }
                foreach (var it in L.items)
                {
                    if (it.sec == "core" || it.sec == "neck")
                    {
                        // wrap the axis part round its own drum: enough copies to close the circle
                        // radius follows the part's own width, but never wider than the shaft the occluder gives it
                        double pw = it.p.w * it.s, r = Math.Max(6, Math.Min(pw / 2, it.sec == "core" ? L.coreHalf : pw / 2));
                        int n = (int)Math.Max(2, JsMath.Round(TAU * r / pw)), group = NewGroup();
                        for (int i = 0; i < n; i++) Tan(it.sec, it.p, ((double)i / n) * TAU, r, it.y, it.s, it.tier, group, i, n);
                    }
                    else SpunItem(it, Spun(it.sec));
                }
            }
        }

        /// <summary>Lays a genome out and stands it up.</summary>
        public static SpireDef Build(SpireGenome g, SpireKit kit, SpireBuildOptions options = null)
        {
            var o = options ?? new SpireBuildOptions();
            var t0 = System.Diagnostics.Stopwatch.StartNew();
            var L = SpireLayout.Layout(g, kit);
            var def = new SpireDef { genome = g, layout = L, options = o };
            var b = new Builder { g = g, kit = kit, o = o, L = L, def = def, u = o.unit };
            if (o.solid) { b.sink = new SpireSolidSink(o.solidDetail, o.solidDepth); b.sink.Begin(o.unit, L.top); }
            b.Run();
            def.linePositions = b.pos.ToArray(); def.lineColors = b.col.ToArray(); def.groups = b.Groups;
            def.body = Lathe(L.solids, o.inset, o.unit, o.occluderSegments > 0 ? o.occluderSegments : 40, L.boxes, o.occluderRows);
            def.top = L.top * o.unit; def.reach = L.reach * o.unit; def.crownY = L.crownY * o.unit;
            if (b.sink != null) def.solid = b.sink.Finish();
            def.climbProfile = ClimbProfile(L.solids, o.unit);
            def.buildMs = t0.Elapsed.TotalMilliseconds;
            return def;
        }

        /// <summary>creature-spire.js lathe: the body's frusta with caps (and a gate's boxes), inset. n segments round.</summary>
        public static SpireBody Lathe(List<SpireFrustum> solids, double inset, double u, int n, List<SpireBox> boxes, double rowPx)
        {
            var P = new List<float>(); var N = new List<float>(); var I = new List<int>(); var UV = new List<float>();
            Action<double, double, double, double, double, double> vert = (x, y, z, nx, ny, nz) =>
            {
                P.Add((float)(x * u)); P.Add((float)(y * u)); P.Add((float)(z * u)); N.Add((float)nx); N.Add((float)ny); N.Add((float)nz); UV.Add(0); UV.Add(0);
            };
            if (boxes != null) foreach (var b in boxes)
            {   // a gate's posts and beams: plain boxes
                double X0 = b.x0, X1 = b.x1, Y0 = Math.Min(b.y0, b.y1), Y1 = Math.Max(b.y0, b.y1), Z0 = b.z0, Z1 = b.z1;
                Action<double[], double, double, double> face = (q, nx, ny, nz) =>
                {
                    int bs = P.Count / 3;
                    for (int k = 0; k < 12; k += 3) vert(q[k], q[k + 1], q[k + 2], nx, ny, nz);
                    I.Add(bs); I.Add(bs + 1); I.Add(bs + 2); I.Add(bs); I.Add(bs + 2); I.Add(bs + 3);
                };
                face(new[] { X0, Y0, Z1, X1, Y0, Z1, X1, Y1, Z1, X0, Y1, Z1 }, 0, 0, 1);
                face(new[] { X1, Y0, Z0, X0, Y0, Z0, X0, Y1, Z0, X1, Y1, Z0 }, 0, 0, -1);
                face(new[] { X1, Y0, Z1, X1, Y0, Z0, X1, Y1, Z0, X1, Y1, Z1 }, 1, 0, 0);
                face(new[] { X0, Y0, Z0, X0, Y0, Z1, X0, Y1, Z1, X0, Y1, Z0 }, -1, 0, 0);
                face(new[] { X0, Y1, Z1, X1, Y1, Z1, X1, Y1, Z0, X0, Y1, Z0 }, 0, 1, 0);
            }
            // a side ring's normal leans with the slope of the frustum (nr out, nv up); a cap's is straight up or down
            Func<double, double, double, double, double, double, double, int> ringV = (y, r, ny, nr, nv, wu, wh) =>
            {
                int bs = P.Count / 3;
                for (int i = 0; i <= n; i++)
                {
                    double a = ((double)i / n) * TAU, s = Math.Sin(a), c = Math.Cos(a);
                    vert(r * s, y, r * c, ny != 0 ? 0 : s * nr, ny != 0 ? ny : nv, ny != 0 ? 0 : c * nr);
                    if (wh != 0) { UV[(bs + i) * 2] = (float)wu; UV[(bs + i) * 2 + 1] = (float)wh; }
                }
                return bs;
            };
            foreach (var sd in solids)
            {
                double r0 = sd.r0 * inset, r1 = sd.r1 * inset, ya = Math.Min(sd.y0, sd.y1), yb = Math.Max(sd.y0, sd.y1);
                double ra = sd.y0 <= sd.y1 ? r0 : r1, rb = sd.y0 <= sd.y1 ? r1 : r0;
                double sl = JsMath.Hypot(rb - ra, yb - ya); if (sl == 0) sl = 1;
                double nr = (yb - ya) / sl, nv = -(rb - ra) / sl;
                int rows = rowPx > 0 ? (int)Math.Max(1, Math.Min(160, Math.Ceiling(sl / rowPx))) : 1;
                double wh = nr > 0.9 ? (yb - ya) * u : 0;   // a wall, if it is steep
                int a = ringV(ya, ra, 0, nr, nv, 0, wh);
                for (int k = 1; k <= rows; k++)
                {
                    double t = (double)k / rows; int b = ringV(ya + (yb - ya) * t, ra + (rb - ra) * t, 0, nr, nv, t * wh, wh);
                    for (int i = 0; i < n; i++) { I.Add(a + i); I.Add(b + i); I.Add(a + i + 1); I.Add(a + i + 1); I.Add(b + i); I.Add(b + i + 1); }
                    a = b;
                }
                for (int cap = 0; cap < 2; cap++)
                {   // caps
                    double y = cap == 0 ? yb : ya, r = cap == 0 ? rb : ra, ny = cap == 0 ? 1 : -1;
                    int ctr = P.Count / 3; vert(0, y, 0, 0, ny, 0);
                    int rim = ringV(y, r, ny, 0, 0, 0, 0);
                    for (int i = 0; i < n; i++) { I.Add(ctr); I.Add(rim + i); I.Add(rim + i + 1); }
                }
            }
            return new SpireBody { positions = P.ToArray(), normals = N.ToArray(), uv = UV.ToArray(), indices = I.ToArray() };
        }

        /// <summary>
        /// The body's outside as one outline: radius, y pairs up the tower, base first, in metres. The widest of the frusta at every height
        /// (a balcony's disc stands out from the shaft behind it), with a step where the widest changes. A gate's posts and beams are not
        /// round and are not in it. This is what Forge.Motion.Surface.Tower takes.
        /// </summary>
        public static double[] ClimbProfile(List<SpireFrustum> solids, double u)
        {
            var ys = new List<double>();
            foreach (var s in solids) { ys.Add(s.y0); ys.Add(s.y1); }
            ys.Sort();
            var cuts = new List<double>();
            foreach (double y in ys) if (cuts.Count == 0 || y - cuts[cuts.Count - 1] > 1e-6) cuts.Add(y);
            var o = new List<double>();
            if (cuts.Count < 2) return new[] { 0.5 * u, 0, 0.5 * u, 1 * u };
            // the widest frustum over (ya, yb), read at height y
            Func<double, double, double, double> widest = (ya, yb, y) =>
            {
                double best = 0.5;
                foreach (var s in solids)
                {
                    double lo = Math.Min(s.y0, s.y1), hi = Math.Max(s.y0, s.y1);
                    if (lo > ya + 1e-6 || hi < yb - 1e-6 || hi - lo < 1e-9) continue;
                    double t = (y - s.y0) / (s.y1 - s.y0), r = s.r0 + (s.r1 - s.r0) * t;
                    if (r > best) best = r;
                }
                return best;
            };
            Action<double, double> add = (r, y) =>
            {
                int n = o.Count;
                if (n >= 2 && Math.Abs(o[n - 2] - r * u) < 1e-9 && Math.Abs(o[n - 1] - y * u) < 1e-9) return;
                o.Add(r * u); o.Add(y * u);
            };
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                double ya = cuts[i], yb = cuts[i + 1], ym = (ya + yb) / 2;
                double r0 = widest(ya, yb, ya), rm = widest(ya, yb, ym), r1 = widest(ya, yb, yb);
                add(r0, ya);
                if (Math.Abs(rm - (r0 + r1) / 2) > 0.01) add(rm, ym);   // two frusta cross inside the storey
                add(r1, yb);
            }
            return o.ToArray();
        }
    }
}
