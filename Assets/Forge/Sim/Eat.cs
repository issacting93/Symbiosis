// Who is food for whom, answered from data. Ported from games/the-maw/engine/src/eat.rs (edible, fears and the rules
// they use: web_eats, can_eat, mine_eats, body_eats), which is itself operation for operation ecology-sim.js `edible`
// with the diet's hooks (ecology-diet.js bodyEats, mineEats, canEat, webEats, hooks.fears).
//
// Whoever owns the creatures' rules writes what only it knows of each creature into its row (CreatureRows: Kind,
// Weight, Jaw, Tier, Flags) and the rules' switches into EatRules; what changes while steering runs (Z, Vx, Vy, Puff,
// Scale, Depth) is read from the row where it is used. Slots, not places in a list (the list is World.Ord).
//
// The bite, the end of a struggle and their events (eat.rs bite / catch_end) change rows rather than read them: they
// are in World.Catch.cs. The engine's DataHost (answer from the rows, else ask the page) is World.Edible and the
// World's Fear.IAsk, which fall back to IHost.
//
// Burst-ready shape: EatView is a struct of arrays and plain values, read through static methods with `in`; turning
// its arrays into NativeArray<T>.ReadOnly changes their declared types and nothing else.

namespace Forge.Sim
{
    /// <summary>Three answers, as Rust's Option&lt;bool&gt;: the engine's yes or no, or "ask the host".</summary>
    public enum Answer : sbyte { AskHost = -1, No = 0, Yes = 1 }

    /// <summary>How the rules are answered: world.rs io[IO_EAT] and its neighbours, unpacked.</summary>
    public struct EatRules
    {
        // the mode (low two bits) and the diet's switches above it, as io[IO_EAT] packs them
        public const uint ModeAsk = 0, ModeMenus = 1, ModeDiet = 2;
        public const uint On = 4, Body = 8, FearMine = 16, Fears = 32;

        /// <summary>io[IO_EAT]: mode | switches.</summary>
        public uint Packed;
        /// <summary>io[IO_WISP]: the wisp's species, or -1.</summary>
        public int Wisp;
        /// <summary>io[IO_BAND_LO.. IO_CLAW]: the web's rules.</summary>
        public WebRules Web;
        /// <summary>world.tank.size (ecology-sim cfg.size): body lengths are in its units.</summary>
        public double TankSize;

        public uint Mode => Packed & 3;
        public bool DietOn => (Packed & On) != 0;
        public bool BodyWeb => (Packed & Body) != 0;

        /// <summary>ecology-diet.js dataOf.io: what the diet writes, packed.</summary>
        public static uint PackDiet(bool on, bool bodyWeb, bool fearMine, bool hostFearsAreTheDiets)
            => ModeDiet | (on ? On : 0u) | (bodyWeb ? Body : 0u) | (fearMine ? FearMine : 0u) | (hostFearsAreTheDiets ? Fears : 0u);
    }

    /// <summary>A read-only view of what the eating rules read: the rows, the species tables and the rules.</summary>
    public struct EatView
    {
        // rows (by slot)
        public int[] Sp;
        public int[] Kind;
        public double[] Weight;
        public double[] Jaw;
        public int[] Tier;
        public uint[] Flags;
        public double[] Z, Vx, Vy, Scale, Depth, Puff;
        // species
        public int NSpecies;
        public double[] SpLen;
        public byte[] Menu;
        // rules
        public EatRules Rules;

        public static EatView Of(CreatureRows rows, SpeciesTable species, in EatRules rules)
        {
            return new EatView
            {
                Sp = rows.Species, Kind = rows.Kind, Weight = rows.Weight, Jaw = rows.Jaw, Tier = rows.Tier, Flags = rows.Flags,
                Z = rows.Z, Vx = rows.Vx, Vy = rows.Vy, Scale = rows.Scale, Depth = rows.Depth, Puff = rows.Puff,
                NSpecies = species.Count, SpLen = species.Length, Menu = species.Menu, Rules = rules,
            };
        }
    }

    public static class Eat
    {
        /// <summary>Is the creature in slot o food for the one in slot f, when the rules can say (AskHost: the host decides).</summary>
        public static Answer Edible(in EatView v, int f, int o)
        {
            switch (v.Rules.Mode)
            {
                case EatRules.ModeMenus: return Menu(v, f, o) ? Answer.Yes : Answer.No;
                case EatRules.ModeDiet: return EdibleDiet(v, f, o) ? Answer.Yes : Answer.No;
                default: return Answer.AskHost;
            }
        }

        /// <summary>Does the creature in slot f fear the hunter in slot h by the food web, when the rules can say.</summary>
        public static Answer Fears(in EatView v, int f, int h)
        {
            uint m = v.Rules.Packed;
            if ((m & 3) == EatRules.ModeDiet && (m & EatRules.Fears) != 0) return FearsDiet(v, f, h) ? Answer.Yes : Answer.No;
            return Answer.AskHost;
        }

        // ---- the rules (eat.rs struct C) ----

        static bool Menu(in EatView v, int f, int o) => v.Menu[v.Sp[f] * v.NSpecies + v.Sp[o]] != 0;

        /// <summary>ecology-sim.js bodyLen: size x scale x depth x the species' length.</summary>
        public static double BodyLen(in EatView v, int s) => v.Rules.TankSize * v.Scale[s] * v.Depth[s] * v.SpLen[v.Sp[s]];

        /// <summary>EcoCore.Web.eats over the two rows' bodies (web.ts eats).</summary>
        public static bool WebEats(in EatView v, int f, int o)
        {
            if (!v.Rules.BodyWeb) return false;
            if (v.Kind[f] == v.Kind[o]) return false;
            uint ff = v.Flags[f], of = v.Flags[o];
            double r = Web.RatioRaw(v.Weight[f], v.Weight[o], (of & EatFlags.BodyPlate) != 0, (ff & EatFlags.BodyClaw) != 0, v.Jaw[f], v.Rules.Web);
            if (r < v.Rules.Web.BandLo) return false;
            if (r > v.Rules.Web.BandHi) return (ff & EatFlags.BodySieve) != 0 || (of & EatFlags.BodySchools) != 0;
            return true;
        }

        /// <summary>ecology-diet.js canEat (byBody: the web has already weighed them, so the tier rules are not asked again).</summary>
        public static bool CanEat(in EatView v, int f, int o, bool byBody)
        {
            uint ff = v.Flags[f], of = v.Flags[o];
            if ((ff & EatFlags.Diet) == 0 || (of & EatFlags.Diet) == 0) return true;
            int ta = v.Tier[f], tb = v.Tier[o];
            if (!byBody && tb > ta) return false;                                                    // at or below its tier
            if ((ff & EatFlags.Leg) != 0 && v.Z[o] < 0.6 && (ff & EatFlags.Harpoon) == 0) return false;   // a floor-bound frame
            if (!byBody && ta - tb >= 2 && (ff & EatFlags.Graze) == 0 && (of & EatFlags.School) == 0) return false;   // not worth the chase
            if ((of & EatFlags.Cloak) != 0 && Hypot(v.Vx[o], v.Vy[o]) < v.Rules.TankSize * 0.45) return false;     // unseen while still
            if (v.Puff[o] > 0.5 && BodyLen(v, f) < 2.0 * BodyLen(v, o)) return false;                // too big to swallow
            return true;
        }

        /// <summary>ecology-diet.js mineEats: the one played by hand eats by its body alone.</summary>
        public static bool MineEats(in EatView v, int f, int o)
        {
            uint of = v.Flags[o];
            if ((of & EatFlags.Guest) != 0 || (of & EatFlags.Diet) == 0) return false;
            bool body = v.Rules.BodyWeb;
            if (!body && v.Sp[o] == v.Sp[f]) return false;
            if (!body) return CanEat(v, f, o, false) && BodyLen(v, o) <= BodyLen(v, f) * 2.6;
            return WebEats(v, f, o) && CanEat(v, f, o, true);
        }

        /// <summary>ecology-diet.js bodyEats: AskHost leaves it to the species' menu.</summary>
        public static Answer BodyEats(in EatView v, int f, int o)
        {
            uint ff = v.Flags[f], of = v.Flags[o];
            if (!v.Rules.BodyWeb || (ff & EatFlags.Diet) == 0 || (of & EatFlags.Diet) == 0 || (of & EatFlags.Guest) != 0) return Answer.AskHost;
            if (Menu(v, f, o) || (ff & EatFlags.Hunts) == 0 || v.Sp[o] == v.Rules.Wisp) return Answer.AskHost;
            return WebEats(v, f, o) && CanEat(v, f, o, false) ? Answer.Yes : Answer.No;
        }

        // ecology-sim.js edible, with the diet's hooks
        static bool EdibleDiet(in EatView v, int f, int o)
        {
            bool on = v.Rules.DietOn;
            Answer e = !on ? Answer.AskHost : (v.Flags[f] & EatFlags.Mine) != 0 ? (MineEats(v, f, o) ? Answer.Yes : Answer.No) : BodyEats(v, f, o);
            if (e != Answer.AskHost) return e == Answer.Yes;
            return Menu(v, f, o) && (!on || CanEat(v, f, o, false));
        }

        // ecology-diet.js hooks.fears: does prey f run from hunter h
        static bool FearsDiet(in EatView v, int f, int h)
        {
            if (!v.Rules.DietOn || !v.Rules.BodyWeb || (v.Flags[f] & EatFlags.Guest) != 0) return false;
            if ((v.Flags[h] & EatFlags.Mine) != 0) return (v.Rules.Packed & EatRules.FearMine) != 0 && WebEats(v, h, f);
            return BodyEats(v, h, f) == Answer.Yes;
        }

        static double Hypot(double x, double y) => EcoMath.Hypot(x, y);
    }
}
