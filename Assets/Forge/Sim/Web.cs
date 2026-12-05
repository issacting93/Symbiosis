// Who eats whom, from bodies. Ported from games/the-maw/engine/src/web.rs (and src/core/web.ts, which it matches):
// a hunter takes prey between 2 and 100 times lighter than itself (weight is length cubed). Plate makes prey count
// heavier; claws or a jaw let a hunter take prey nearer its own weight. Hand-written menus are the caller's business:
// exceptions sit on top of the web, not in it.
//
// Operation for operation as the Rust, so NaN and infinity fall the same way (a weightless prey: ratio +inf, food
// only for a sieve or a school; 0/0: NaN, which passes both band tests and counts as food, as in the TypeScript).

namespace Forge.Sim
{
    public enum Medium : byte { Water = 0, Ground = 1, Air = 2 }

    /// <summary>Why b is or is not food for a. Numbered as web.rs Verdict.</summary>
    public enum Verdict : byte { Food = 0, OwnKind = 1, TooBig = 2, TooSmall = 3 }

    /// <summary>A creature as far as eating goes. A value type: no object per creature.</summary>
    public struct Body
    {
        /// <summary>Its species (nothing eats its own kind); -1 for the Maw, as in the rows.</summary>
        public int Kind;
        public double Length;
        public double Weight;
        public bool Plate;
        public bool Claw;
        /// <summary>0: none. Otherwise the factor its mouth gives it (under 1: it takes prey nearer its own weight).</summary>
        public double Jaw;
        /// <summary>Grazes or spins its food in: prey far lighter than itself is still food.</summary>
        public bool Sieve;
        /// <summary>Keeps to a school: worth a big hunter's while though each is small.</summary>
        public bool Schools;
        /// <summary>Eats other creatures at all.</summary>
        public bool Hunts;
        public Medium Medium;

        public static Body Of(int kind, double length)
        {
            var b = new Body { Kind = kind, Medium = Medium.Water };
            b.Resize(length);
            return b;
        }

        /// <summary>A body that grew or shrank: its weight follows its length.</summary>
        public void Resize(double length)
        {
            Length = length;
            Weight = length * length * length;
        }
    }

    public struct WebRules
    {
        public double BandLo;   // under this ratio: too near its own weight to bring down
        public double BandHi;   // over it: too small to be worth it
        public double Plate;    // a plated prey counts this much heavier
        public double Claw;     // a clawed hunter takes prey this much nearer its own weight

        public WebRules(double bandLo, double bandHi, double plate, double claw)
        {
            BandLo = bandLo; BandHi = bandHi; Plate = plate; Claw = claw;
        }

        /// <summary>web.rs WEB: band [2, 100], plate 2, claw 0.6.</summary>
        public static WebRules Default => new WebRules(2.0, 100.0, 2.0, 0.6);
    }

    public static class Web
    {
        /// <summary>How many times heavier the hunter is than the prey, as the band reads it.</summary>
        public static double Ratio(in Body a, in Body b, in WebRules r) => RatioRaw(a.Weight, b.Weight, b.Plate, a.Claw, a.Jaw, r);

        /// <summary>The same from plain numbers (what the rows hold).</summary>
        public static double RatioRaw(double aWeight, double bWeight, bool bPlate, bool aClaw, double aJaw, in WebRules r)
        {
            double x = aWeight / bWeight;
            if (bPlate) x /= r.Plate;
            // claws and a jaw do not add up: the better of the two counts (f64::min: NaN-ignoring, but neither side can be NaN here
            // unless a rule or jaw is NaN; Math.Min would return NaN there, so it is written out)
            double c = aClaw ? r.Claw : 1.0, j = aJaw > 0.0 ? aJaw : 1.0;
            double edge = MinF64(c, j);
            return x / edge;
        }

        public static Verdict VerdictRaw(bool sameKind, double ratio, bool aSieve, bool bSchools, in WebRules r)
        {
            if (sameKind) return Sim.Verdict.OwnKind;
            if (ratio < r.BandLo) return Sim.Verdict.TooBig;                              // too near its own weight to bring down
            if (ratio > r.BandHi && !(aSieve || bSchools)) return Sim.Verdict.TooSmall;   // too small, unless it sieves or they school
            return Sim.Verdict.Food;
        }

        /// <summary>Why b is or is not food for a.</summary>
        public static Verdict Verdict(in Body a, in Body b, in WebRules r) => VerdictRaw(a.Kind == b.Kind, Ratio(a, b, r), a.Sieve, b.Schools, r);

        /// <summary>Is b food for a, by their bodies alone.</summary>
        public static bool Eats(in Body a, in Body b, in WebRules r) => Verdict(a, b, r) == Sim.Verdict.Food;

        /// <summary>Should prey run from hunter.</summary>
        public static bool Fears(in Body prey, in Body hunter, in WebRules r) => hunter.Hunts && Eats(hunter, prey, r);

        /// <summary>web.ts refusal: why not, for a person; "" when it is food.</summary>
        public static string Refusal(in Body a, in Body b, in WebRules r) => Words(Verdict(a, b, r));

        public static string Words(Verdict v)
        {
            switch (v)
            {
                case Sim.Verdict.OwnKind: return "own kind";
                case Sim.Verdict.TooBig: return "too big";
                case Sim.Verdict.TooSmall: return "too small";
                default: return "";
            }
        }

        /// <summary>Rust f64::min: if one side is NaN the other is returned.</summary>
        internal static double MinF64(double a, double b)
        {
            if (double.IsNaN(a)) return b;
            if (double.IsNaN(b)) return a;
            return a < b ? a : b;
        }
    }
}
