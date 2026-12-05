// Forge.Walkers: the kit's parts as the walker engine reads them. On the web a walker's def is built from PartLib.lines(part)
// (packages/parts/part-lib.js): every <path d> of the part's svg, flattened by LimbArt.flattenD with 8 steps a curve, rounded to 0.1,
// in SHEET units (the 400 x 400 sheet; the svg's own translate(-ox -oy) is not applied), a closed path ending on its first point again.
//
// The Unity kit data (Data/kit/parts/*.json -> KitPartData.strokes) holds the same paths in the part's own frame (sheet minus ox, oy),
// rounded to 0.01, closed strokes without the repeated point. For a drawing of straight segments that is the same polyline, and
// Lines() gives PartLib.lines back exactly: stroke + (ox, oy), rounded to 0.1, first point repeated when closed.
// A drawing with curves is not the same: the kit samples a cubic in 10 steps (PartSolid's sampling), PartLib in 8. For those parts
// the web's own polylines are kept in Resources/ForgeWalkerPolys.json (written by Tools~/export-walker-polys.mjs), for every part a
// walker of the roster reads; any other curved part is listed there as "approx" and comes from its strokes, close but not equal.
// Checked in Node against PartLib.lines for all 724 parts (see the folder's golden check).
//
// Pure C#: no UnityEngine.
using System;
using System.Collections.Generic;
using Forge.Core;
using Forge.Kit;
using Forge.Kit.Bake;
using Forge.Motion;
using RigPart = Forge.Motion.RigPart;

namespace Forge.Walkers
{
    public sealed class WalkerKit
    {
        readonly List<KitPartData> all = new List<KitPartData>();
        readonly Dictionary<string, KitPartData> byId = new Dictionary<string, KitPartData>(StringComparer.Ordinal);
        readonly Dictionary<string, double[][]> lines = new Dictionary<string, double[][]>(StringComparer.Ordinal);
        readonly Dictionary<string, double[][]> held = new Dictionary<string, double[][]>(StringComparer.Ordinal);
        readonly HashSet<string> approx = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>How many parts have their web polylines held in the overrides file.</summary>
        public int HeldCount { get { return held.Count; } }
        public int PartCount { get { return all.Count; } }
        /// <summary>Parts asked for whose lines are only close to the web's (curved, and not in the overrides file).</summary>
        public readonly List<string> approxUsed = new List<string>();

        /// <param name="parts">Every kit part (ForgeDatabase.parts' data). Order does not matter: the web's order is ascending id, and they are sorted so.</param>
        /// <param name="overridesJson">The text of Resources/ForgeWalkerPolys.json, or null (then curved parts are approximate).</param>
        public WalkerKit(IEnumerable<KitPartData> parts, string overridesJson)
        {
            foreach (var p in parts) { if (p == null || string.IsNullOrEmpty(p.id) || byId.ContainsKey(p.id)) continue; byId.Add(p.id, p); all.Add(p); }
            all.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            if (!string.IsNullOrEmpty(overridesJson))
            {
                JsonNode root; string err;
                if (!ForgeJson.TryParse(overridesJson, out root, out err)) throw new FormatException("ForgeWalkerPolys.json: " + err);
                foreach (var r in root["parts"].Items)
                {
                    string id = r.GetString("id", null); if (id == null) continue;
                    if (r["polys"].Kind == JsonKind.Array) held[id] = WalkerDefJson.Polys(r["polys"]);
                }
                foreach (var r in root["parts"].Items)
                {
                    string id = r.GetString("id", null), same = r.GetString("same", null);
                    double[][] p; if (id != null && same != null && held.TryGetValue(same, out p)) held[id] = p;
                }
                foreach (var a in root["approx"].Items) approx.Add(a.AsString);
            }
        }

        public KitPartData Part(string id) { KitPartData p; return id != null && byId.TryGetValue(id, out p) ? p : null; }
        public bool IsHeld(string id) { return held.ContainsKey(id); }
        public bool IsApprox(string id) { return approx.Contains(id) && !held.ContainsKey(id); }

        // the web's numbers have one decimal; the assets hold floats
        public static double R1(double v) { return JsMath.Round(v * 10) / 10; }
        public static double R2(double v) { return JsMath.Round(v * 100) / 100; }
        public double Ox(string id) { var p = Part(id); return p != null ? R1(p.ox) : 0; }
        public double Oy(string id) { var p = Part(id); return p != null ? R1(p.oy) : 0; }
        public double W(string id) { var p = Part(id); return p != null ? R1(p.w) : 0; }
        public double H(string id) { var p = Part(id); return p != null ? R1(p.h) : 0; }

        /// <summary>PartLib.lines(part): sheet units, x, y, x, y ... per polyline. Empty when there is no such part. Kept: do not write into it.</summary>
        public double[][] Lines(string id)
        {
            double[][] o;
            if (id == null) return new double[0][];
            if (lines.TryGetValue(id, out o)) return o;
            if (!held.TryGetValue(id, out o))
            {
                var p = Part(id);
                o = p != null ? FromStrokes(p) : new double[0][];
                if (approx.Contains(id)) approxUsed.Add(id);
            }
            lines[id] = o;
            return o;
        }

        /// <summary>The part's strokes as PartLib.lines would give them (exact for a drawing without curves).</summary>
        public static double[][] FromStrokes(KitPartData p)
        {
            double ox = R1(p.ox), oy = R1(p.oy);
            var o = new List<double[]>();
            if (p.strokes != null) foreach (var s in p.strokes)
            {
                if (s == null || s.pts == null) continue;
                int n = s.pts.Length / 2; if (n == 0) continue;
                var a = new double[(n + (s.closed ? 1 : 0)) * 2];
                // back to the sheet point as the svg wrote it (two decimals at most), then PartLib's rounding of that number: a float, or the sum
                // itself, can sit a hair to the wrong side of a x.x5 boundary
                for (int i = 0; i < n; i++) { a[i * 2] = R1(R2(R2(s.pts[i * 2]) + ox)); a[i * 2 + 1] = R1(R2(R2(s.pts[i * 2 + 1]) + oy)); }
                if (s.closed) { a[n * 2] = a[0]; a[n * 2 + 1] = a[1]; }
                if (a.Length >= 4) o.Add(a);   // flattenD keeps a path of two points or more
            }
            return o.ToArray();
        }

        RigPart Rig(KitPartData p) { return new RigPart { id = p.id, species = p.sheet, side = p.side, polys = Lines(p.id) }; }

        /// <summary>The parts of one sheet, as SpeciesRig.Def wants them (the web filters its whole library by sheet; only that sheet's lines are worked out here).</summary>
        public List<RigPart> SheetParts(string sheet)
        {
            var o = new List<RigPart>();
            foreach (var p in all) if (p.sheet == sheet) o.Add(Rig(p));
            return o;
        }

        /// <summary>The named parts (missing ones left out), as SpeciesRig.Quad wants them.</summary>
        public List<RigPart> Parts(params string[] ids)
        {
            var o = new List<RigPart>(); var seen = new HashSet<string>();
            foreach (var id in ids) { var p = Part(id); if (p != null && seen.Add(id)) o.Add(Rig(p)); }
            return o;
        }

        public IEnumerable<string> Ids() { foreach (var p in all) yield return p.id; }
    }
}
