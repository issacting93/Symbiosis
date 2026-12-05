// Forge.Compose: which parts may go in which slot of a mech (packages/kit/mech-slots.js): a curated list where there is one,
// else a shape rule on the part's box. The Kit Mech's bloom of blooms draws from these pools.
using System;
using System.Collections.Generic;

namespace Forge.Compose
{
    public static class MechSlots
    {
        static double Asp(ComposePart p) { return Math.Max(p.w, p.h) / Math.Max(1, Math.Min(p.w, p.h)); }
        static double M(ComposePart p) { return Math.Max(p.w, p.h); }
        static bool Centre(ComposePart p) { return p.side == "center"; }
        static bool Long(ComposePart p) { return (Asp(p) >= 2 && Asp(p) <= 4 && Math.Min(p.w, p.h) >= 16 && M(p) >= 50 && M(p) <= 110) || (Asp(p) >= 2.4 && M(p) >= 50 && M(p) <= 120); }

        public static readonly string[] Slots = { "thigh", "shin", "foot", "hull", "visor", "turret", "base", "sidePod", "pod", "body", "front", "back" };

        public static bool Rule(string slot, ComposePart p)
        {
            switch (slot)
            {
                case "thigh": return Asp(p) >= 2 && Asp(p) <= 4 && Math.Min(p.w, p.h) >= 16 && M(p) >= 50 && M(p) <= 110;   // long, with some bulk
                case "shin": return Asp(p) >= 2.4 && M(p) >= 50 && M(p) <= 120;                                             // long and lean
                case "foot": return Asp(p) <= 1.6 && M(p) >= 22 && M(p) <= 45;                                              // small and compact
                case "hull": case "body": return Centre(p) && Asp(p) <= 2.2 && p.w >= 80 && p.w >= p.h;                     // the big wide plate
                case "visor": return Centre(p) && p.w / p.h >= 1.6 && p.w >= 40 && p.w <= 100;                              // a wide slit
                case "turret": case "base": return Centre(p) && Asp(p) <= 1.3 && p.w >= 30 && p.w <= 70;
                case "sidePod": return Centre(p) && p.w / p.h >= 1.6 && p.w >= 60 && p.w <= 130;                            // a wide plate beside the hull
                case "pod": return (Asp(p) <= 1.6 && M(p) >= 22 && M(p) <= 45) || (Centre(p) && Asp(p) <= 1.3 && p.w >= 30 && p.w <= 70);
                case "front": case "back": return Long(p);
                default: return false;
            }
        }

        /// <summary>MechSlots.pool: the curated list when it has entries, else the rule applied to the kit (glyph sheets left out).</summary>
        public static List<string> Pool(string slot, IList<ComposePart> parts, IList<string> curated = null)
        {
            var o = new List<string>();
            if (curated != null && curated.Count > 0) { o.AddRange(curated); return o; }
            foreach (var p in parts) if (!(p.sheet ?? "").Contains("xenoglyph") && Rule(slot, p)) o.Add(p.id);
            return o;
        }

        /// <summary>The Kit Mech's pools as the Walker Bestiary builds them (shape rules only; its pod is the wide side plate).</summary>
        public static Dictionary<string, List<string>> KitMechPools(IList<ComposePart> parts)
        {
            var kit = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var s in new[] { "thigh", "shin", "foot", "hull", "visor", "turret", "base" }) kit[s] = Pool(s, parts);
            kit["pod"] = Pool("sidePod", parts);
            return kit;
        }
    }
}
