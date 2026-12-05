// Forge.Motion: a walker def, the plain data a body is built from. The same shape the web's defs have (a species rig from
// species-rig.js, a built creature from creatures/, or any def with segs, legs and gaps), minus the art a look needs:
//
//   def.segs[i]   one piece of body, head first: h (standing height of its origin), gap (how far behind the piece before it),
//                 zF / zB (where its front and back fall in its own frame; used when the body is one rigid piece),
//                 parts (its centre drawings: only read for the body's width), legs, arms
//   leg           ang (degrees from forward the foot rests at), len, fracs (bone lengths as shares of len), reach (how far out
//                 the foot rests, as a share of len), hip [x, y, z] in the piece's frame (x toward the left side; it is mirrored
//                 for the right), pole [forward, up] (where the knee points instead of straight up)
//   arm           only arms with a flap (wings) move: mount, rest, len, fracs, flap { rate, phase, ground, amps, lags }
//   def.speed, stride, lift (world units), turn (radians a second), cadence, carry, climb, floatDef (the swim numbers)
//
// Optional numbers are nullable: null is "the def did not say", and the body applies the web's default where it reads them.
// WalkerDefJson reads a def from JSON as the web would serialise it (JSON.stringify(def), art and all: the art is skipped).
using System;
using System.Collections.Generic;
using Forge.Core;

namespace Forge.Motion
{
    public sealed class WalkerPart
    {
        public string id;
        /// <summary>Outlines in sheet units: x, y, x, y ... per polyline. Null when the part has none.</summary>
        public double[][] polys;
        /// <summary>The sheet point the part is drawn about, and sheet-to-world scale. cx 0 reads as 200 and s 0 as 1, as on the web.</summary>
        public double cx, cy, k, s;
        public bool mirror;
        /// <summary>Quad-mech body parts only: where the plate sits (up, forward). Not read by the motion.</summary>
        public double y, z;
    }

    public sealed class WalkerLeg
    {
        public string id;
        public double ang, len, reach;
        public double[] fracs;
        public double[] hip = new double[3];
        /// <summary>[forward, up], or null: the knee points straight up.</summary>
        public double[] pole;
        /// <summary>Art only (carried through for a look): how much the knee is drawn bent.</summary>
        public double? knee;
        /// <summary>Art only, from SpeciesRig.Def: the leg's own drawing moved to hang from its joint and scaled (sheet units), and its
        /// joint and tip there. The kit cuts this into one band per bone (LimbArt.sliceSpine on the web).</summary>
        public double[][] artPolys;
        public double[] artJ, artT;
    }

    public sealed class WalkerFlap
    {
        public double rate;
        public double phase;
        public double? ground;
        public double[] amps, lags;
    }

    public sealed class WalkerArm
    {
        public string art;
        public double[][] artPolys;
        public double len;
        public double[] fracs;
        public double[] mount = new double[3], rest = new double[3];
        /// <summary>Null: the arm does not beat, and the body leaves it out.</summary>
        public WalkerFlap flap;
    }

    public sealed class WalkerSeg
    {
        public double h, gap;
        public double? zF, zB;
        public double cy;
        public List<WalkerPart> parts = new List<WalkerPart>();
        public List<WalkerLeg> legs = new List<WalkerLeg>();
        public List<WalkerArm> arms = new List<WalkerArm>();
    }

    public sealed class WalkerSwim { public double? waves, amp, ampPow, bend, speed, fin; }

    public sealed class WalkerFloat
    {
        public string kind;
        public double? at, rise, fold, lag, crawl;
        public WalkerSwim swim;
    }

    public sealed class WalkerDef
    {
        public List<WalkerSeg> segs = new List<WalkerSeg>();
        public double speed, stride, lift;
        /// <summary>0 reads as the web's default (turn 1.4, cadence 1).</summary>
        public double turn, cadence;
        /// <summary>0..1: every piece is held at its own height with at least this much support all the time (a neck and tail carried).</summary>
        public double carry;
        public bool climb;
        public WalkerFloat floatDef;
        // carried through for a look or a brain; the body does not read them
        public double Lm, bob;
        public bool smooth, flatLimbs, frame;
    }

    public static class WalkerDefJson
    {
        public static WalkerDef Read(JsonNode n)
        {
            var d = new WalkerDef
            {
                speed = n["speed"].AsDouble, stride = n["stride"].AsDouble, lift = n["lift"].AsDouble, turn = n["turn"].AsDouble, cadence = n["cadence"].AsDouble,
                carry = n["carry"].AsDouble, climb = n["climb"].AsBool, Lm = n["Lm"].AsDouble, bob = n["bob"].AsDouble,
                smooth = n["smooth"].AsBool, flatLimbs = n["flatLimbs"].AsBool, frame = n["frame"].AsBool,
            };
            var f = n["float"];
            if (f.Kind == JsonKind.Object)
            {
                d.floatDef = new WalkerFloat { kind = f.GetString("kind", null), at = Opt(f["at"]), rise = Opt(f["rise"]), fold = Opt(f["fold"]), lag = Opt(f["lag"]), crawl = Opt(f["crawl"]) };
                var w = f["swim"];
                if (w.Kind == JsonKind.Object) d.floatDef.swim = new WalkerSwim { waves = Opt(w["waves"]), amp = Opt(w["amp"]), ampPow = Opt(w["ampPow"]), bend = Opt(w["bend"]), speed = Opt(w["speed"]), fin = Opt(w["fin"]) };
            }
            foreach (var sn in n["segs"].Items)
            {
                var sg = new WalkerSeg { h = sn["h"].AsDouble, gap = sn["gap"].AsDouble, zF = Opt(sn["zF"]), zB = Opt(sn["zB"]), cy = sn["cy"].AsDouble };
                foreach (var pn in sn["parts"].Items)
                    sg.parts.Add(new WalkerPart { id = pn.GetString("id", null), polys = Polys(pn["polys"]), cx = pn["cx"].AsDouble, cy = pn["cy"].AsDouble, k = pn["k"].AsDouble, s = pn["s"].AsDouble, mirror = pn["mirror"].AsBool, y = pn["y"].AsDouble, z = pn["z"].AsDouble });
                foreach (var ln in sn["legs"].Items)
                    sg.legs.Add(new WalkerLeg { id = ln.GetString("id", null), ang = ln["ang"].AsDouble, len = ln["len"].AsDouble, reach = ln["reach"].AsDouble, fracs = Nums(ln["fracs"]), hip = Nums(ln["hip"]), pole = ln["pole"].Kind == JsonKind.Array ? Nums(ln["pole"]) : null, knee = Opt(ln["knee"]) });
                foreach (var an in sn["arms"].Items)
                {
                    var arm = new WalkerArm { art = an.GetString("art", null), len = an["len"].AsDouble, fracs = Nums(an["fracs"]), mount = Nums(an["mount"]), rest = Nums(an["rest"]) };
                    var fl = an["flap"];
                    if (fl.Kind == JsonKind.Object) arm.flap = new WalkerFlap { rate = fl["rate"].AsDouble, phase = fl["phase"].AsDouble, ground = Opt(fl["ground"]), amps = fl["amps"].Kind == JsonKind.Array ? Nums(fl["amps"]) : null, lags = fl["lags"].Kind == JsonKind.Array ? Nums(fl["lags"]) : null };
                    sg.arms.Add(arm);
                }
                d.segs.Add(sg);
            }
            return d;
        }

        static double? Opt(JsonNode n) { return n.Kind == JsonKind.Number ? (double?)n.AsDouble : null; }

        public static double[] Nums(JsonNode n)
        {
            var o = new double[n.Count];
            for (int i = 0; i < o.Length; i++) o[i] = n[i].AsDouble;
            return o;
        }

        public static double[][] Polys(JsonNode n)
        {
            if (n.Kind != JsonKind.Array) return null;
            var o = new double[n.Count][];
            for (int i = 0; i < o.Length; i++) o[i] = Nums(n[i]);
            return o;
        }
    }
}
