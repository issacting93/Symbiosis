// Creatures as rows of named fields, struct-of-arrays: one array per field, one index (a slot) per creature, as
// engine/src/world.rs keeps them (there one flat f64 buffer, f[slot * ROW + field]; here a typed array per field, so
// each can later become a NativeArray<T> with the same indexing and no change to the code that reads it).
// A creature keeps its slot for as long as it lives. No class per creature, no LINQ.
//
// Every named field of world.rs is here (X .. ESC_MUL, by the same names), the eating rules' columns (eat.rs E_*), the
// spine (chain, cz, croll: 32-bit, as the tank keeps them), and the few things the page kept on the creature object
// that the engine never saw (its id, meals, darkRoll). Fields that hold another creature are slots as ints:
// 0 or more a slot, -1 nothing, -2 something the engine does not hold (the host keeps it).
// Fields that may be unset are NaN, as in the engine: Hide, GroundGoal, ZGoalHost, TuckGoal, DashAng, LsT.

namespace Forge.Sim
{
    /// <summary>Bits of <see cref="CreatureRows.Flags"/> (eat.rs EF_*), as ecology-diet.js dataOf.row writes them.</summary>
    public static class EatFlags
    {
        public const uint Diet = 1;
        public const uint Guest = 2;
        /// <summary>The one played by hand (diet.mine).</summary>
        public const uint Mine = 4;
        /// <summary>Its species hunts more than wisps, or it is a hunter (diet.preyer, f.hunter).</summary>
        public const uint Hunts = 8;
        public const uint Cloak = 16;
        public const uint Harpoon = 32;
        /// <summary>A leg frame it was not born with: bound to the floor.</summary>
        public const uint Leg = 64;
        /// <summary>Its behaviour grazes or spins its catch.</summary>
        public const uint Graze = 128;
        /// <summary>Its behaviour schools at 0.9 or more.</summary>
        public const uint School = 256;
        public const uint BodyPlate = 512;
        public const uint BodyClaw = 1024;
        public const uint BodySieve = 2048;
        public const uint BodySchools = 4096;
        /// <summary>It carries the sting trait.</summary>
        public const uint Sting = 8192;
    }

    /// <summary>Bits of <see cref="CreatureRows.Cf"/> (world.rs CF_*): what only the host can say of a creature.</summary>
    public static class CreatureFlags
    {
        /// <summary>A host's hunter: it hunts though its species has no menu, and reaches like a body of the tank's base size.</summary>
        public const uint Hunter = 1;
        public const uint Guest = 2;
        /// <summary>A hand on it: it is sent the way (SteerX, SteerY).</summary>
        public const uint Steer = 4;
        /// <summary>With Steer: it keeps to its own business as well (it still hunts).</summary>
        public const uint Keep = 8;
        /// <summary>It is the Maw's (a catch in its jaw is carried by the Maw, not here).</summary>
        public const uint Maw = 16;
        /// <summary>It can pass for other species (the web's f.mimic): IHost.Mimics is asked whether it passes for the one weighing it. Not one of the engine's bits.</summary>
        public const uint Mimic = 32;
    }

    /// <summary>Bits of <see cref="CreatureRows.Skip"/>.</summary>
    public static class SkipBits
    {
        public const byte Dead = 1;
        public const byte Caught = 2;
    }

    /// <summary>The creatures' rows. Arrays are sized by <see cref="Reserve"/>; Count is how many slots have been handed out (the highest slot in use + 1).</summary>
    public sealed class CreatureRows
    {
        /// <summary>Spine points per creature (mover.rs K, ecology-render.js K).</summary>
        public const int K = 20;

        public int Count;
        public int Capacity { get; private set; }

        // which species (index into SpeciesTable), and whether it is dead or held (SkipBits)
        public int[] Species = new int[0];
        public byte[] Skip = new byte[0];
        // the spine, by slot: K points (x then y) in the tank's plane, its depth, its roll
        public float[] Chain = new float[0];
        public float[] Cz = new float[0];
        public float[] Croll = new float[0];

        // ---- world.rs named fields ----
        public double[] X = new double[0], Y = new double[0], Z = new double[0], Vx = new double[0], Vy = new double[0], Ang = new double[0];
        public double[] Scale = new double[0], Depth = new double[0], Fade = new double[0], Phase = new double[0];
        public double[] Alarm = new double[0], FleeX = new double[0], FleeY = new double[0], DashT = new double[0], SpinT = new double[0];
        // eased body state the drawing reads
        public double[] TurnS = new double[0], Tuck = new double[0], Puff = new double[0], Alert = new double[0], Cloak = new double[0];
        public double[] Glide = new double[0], Flap = new double[0], Ground = new double[0];
        // what steering keeps between steps
        public double[] Cool = new double[0], NextDash = new double[0], Full = new double[0], Gulp = new double[0], Hide = new double[0];
        public double[] Boldness = new double[0], PulseT = new double[0], NextSpin = new double[0], SettleT = new double[0], GroundGoal = new double[0];
        public double[] WanderA = new double[0], WanderMul = new double[0], Ring = new double[0], ZPref = new double[0], ZGoal = new double[0];
        public double[] ZGoalHost = new double[0], Seed = new double[0], TuckGoal = new double[0], DashAng = new double[0];
        // the hunt
        /// <summary>What it hunts: a slot, -1 nothing, -2 something the engine does not hold (IHost.Target says where it is).</summary>
        public int[] Target = new int[0];
        /// <summary>What it has given up on for a while: as Target.</summary>
        public int[] Ignore = new int[0];
        /// <summary>Where it last saw what it lost, and for how much longer it will look (LsT NaN: it is not looking).</summary>
        public double[] LsX = new double[0], LsY = new double[0], LsT = new double[0];
        public double[] BestD = new double[0], ChaseT = new double[0], IgnoreT = new double[0], StalkT = new double[0], SightMul = new double[0];
        // what the host says of each creature, and what steering hands to movement
        /// <summary>Its behaviour's row in BehaviourTable (its species' own unless a host gave it another).</summary>
        public int[] Bid = new int[0];
        /// <summary>CreatureFlags bits.</summary>
        public uint[] Cf = new uint[0];
        /// <summary>A hand on it: the way it is sent (read when Cf has Steer).</summary>
        public double[] SteerX = new double[0], SteerY = new double[0];
        /// <summary>Its number among the hunters, as the hunters were last noted (-1: none).</summary>
        public int[] Hk = new int[0];
        /// <summary>What it wants this step: the force, cruise, threat, whether it dashes, and whether it is to move.</summary>
        public double[] WFx = new double[0], WFy = new double[0], WCruise = new double[0], WThreat = new double[0];
        public byte[] WDash = new byte[0], On = new byte[0];
        // a catch: who holds it, what it holds (slots, -1 or -2 as Target), and how the struggle goes
        public int[] CaughtBy = new int[0], Holding = new int[0];
        public double[] StruggleT = new double[0], StruggleT0 = new double[0], TryT = new double[0], EscMul = new double[0];

        // ---- eat.rs E_* columns: written by whoever owns the creatures' rules (a diet), read only in EatRules.ModeDiet ----
        /// <summary>E_KIND: its species, or -1 for the Maw.</summary>
        public int[] Kind = new int[0];
        /// <summary>E_W: the body's weight (length cubed), 0 without the web.</summary>
        public double[] Weight = new double[0];
        /// <summary>E_JAW: the body's jaw factor (0: none).</summary>
        public double[] Jaw = new double[0];
        /// <summary>E_TIER: the diet's tier.</summary>
        public int[] Tier = new int[0];
        /// <summary>E_FL: <see cref="EatFlags"/> bits.</summary>
        public uint[] Flags = new uint[0];

        // ---- what the page kept on the creature object ----
        /// <summary>A number no other creature has had: a slot is used again after its creature leaves, an id is not. 0: the slot is free.</summary>
        public uint[] Id = new uint[0];
        /// <summary>How many catches and swallows it has made (f.meals).</summary>
        public int[] Meals = new int[0];
        /// <summary>A roll in 0..1 the drawing dims it by (f.darkRoll).</summary>
        public double[] DarkRoll = new double[0];
        /// <summary>It is not born again when it dies (f.noRespawn).</summary>
        public byte[] NoRespawn = new byte[0];

        public CreatureRows(int capacity = 256) { Reserve(capacity); }

        /// <summary>Room for so many slots (grows by doubling, as world.rs reserve; what is there is kept). Not to be called mid-step.</summary>
        public void Reserve(int slots)
        {
            if (slots <= Capacity) return;
            int cap = 256;
            while (cap < slots) cap <<= 1;
            Grow(ref Species, cap); Grow(ref Skip, cap); Grow(ref Chain, cap * K * 2); Grow(ref Cz, cap * K); Grow(ref Croll, cap * K);
            Grow(ref X, cap); Grow(ref Y, cap); Grow(ref Z, cap); Grow(ref Vx, cap); Grow(ref Vy, cap); Grow(ref Ang, cap);
            Grow(ref Scale, cap); Grow(ref Depth, cap); Grow(ref Fade, cap); Grow(ref Phase, cap);
            Grow(ref Alarm, cap); Grow(ref FleeX, cap); Grow(ref FleeY, cap); Grow(ref DashT, cap); Grow(ref SpinT, cap);
            Grow(ref TurnS, cap); Grow(ref Tuck, cap); Grow(ref Puff, cap); Grow(ref Alert, cap); Grow(ref Cloak, cap);
            Grow(ref Glide, cap); Grow(ref Flap, cap); Grow(ref Ground, cap);
            Grow(ref Cool, cap); Grow(ref NextDash, cap); Grow(ref Full, cap); Grow(ref Gulp, cap); Grow(ref Hide, cap);
            Grow(ref Boldness, cap); Grow(ref PulseT, cap); Grow(ref NextSpin, cap); Grow(ref SettleT, cap); Grow(ref GroundGoal, cap);
            Grow(ref WanderA, cap); Grow(ref WanderMul, cap); Grow(ref Ring, cap); Grow(ref ZPref, cap); Grow(ref ZGoal, cap);
            Grow(ref ZGoalHost, cap); Grow(ref Seed, cap); Grow(ref TuckGoal, cap); Grow(ref DashAng, cap);
            Grow(ref Target, cap); Grow(ref Ignore, cap); Grow(ref LsX, cap); Grow(ref LsY, cap); Grow(ref LsT, cap);
            Grow(ref BestD, cap); Grow(ref ChaseT, cap); Grow(ref IgnoreT, cap); Grow(ref StalkT, cap); Grow(ref SightMul, cap);
            Grow(ref Bid, cap); Grow(ref Cf, cap); Grow(ref SteerX, cap); Grow(ref SteerY, cap); Grow(ref Hk, cap);
            Grow(ref WFx, cap); Grow(ref WFy, cap); Grow(ref WCruise, cap); Grow(ref WThreat, cap); Grow(ref WDash, cap); Grow(ref On, cap);
            Grow(ref CaughtBy, cap); Grow(ref Holding, cap); Grow(ref StruggleT, cap); Grow(ref StruggleT0, cap); Grow(ref TryT, cap); Grow(ref EscMul, cap);
            Grow(ref Kind, cap); Grow(ref Weight, cap); Grow(ref Jaw, cap); Grow(ref Tier, cap); Grow(ref Flags, cap);
            Grow(ref Id, cap); Grow(ref Meals, cap); Grow(ref DarkRoll, cap); Grow(ref NoRespawn, cap);
            Capacity = cap;
        }

        /// <summary>A fresh row, as the page's fishNew leaves it: every number unset (NaN), every reference nothing, the roll flat.</summary>
        public void Clear(int s)
        {
            const double U = double.NaN;
            Species[s] = 0; Skip[s] = 0;
            for (int i = s * K, e = i + K; i < e; i++) Croll[i] = 0f;
            X[s] = Y[s] = Z[s] = Vx[s] = Vy[s] = Ang[s] = Scale[s] = Depth[s] = Fade[s] = Phase[s] = U;
            Alarm[s] = FleeX[s] = FleeY[s] = DashT[s] = SpinT[s] = TurnS[s] = Tuck[s] = Puff[s] = Alert[s] = Cloak[s] = Glide[s] = Flap[s] = Ground[s] = U;
            Cool[s] = NextDash[s] = Full[s] = Gulp[s] = Hide[s] = Boldness[s] = PulseT[s] = NextSpin[s] = SettleT[s] = GroundGoal[s] = U;
            WanderA[s] = WanderMul[s] = Ring[s] = ZPref[s] = ZGoal[s] = ZGoalHost[s] = Seed[s] = TuckGoal[s] = DashAng[s] = U;
            Target[s] = -1; Ignore[s] = -1; LsX[s] = LsY[s] = LsT[s] = BestD[s] = ChaseT[s] = IgnoreT[s] = StalkT[s] = SightMul[s] = U;
            Bid[s] = -1; Cf[s] = 0; SteerX[s] = SteerY[s] = 0; Hk[s] = -1;
            WFx[s] = WFy[s] = WCruise[s] = WThreat[s] = U; WDash[s] = 0; On[s] = 0;
            CaughtBy[s] = -1; Holding[s] = -1; StruggleT[s] = StruggleT0[s] = TryT[s] = EscMul[s] = U;
            Kind[s] = 0; Weight[s] = 0; Jaw[s] = 0; Tier[s] = 0; Flags[s] = 0;
            Id[s] = 0; Meals[s] = 0; DarkRoll[s] = 0; NoRespawn[s] = 0;
        }

        static void Grow<T>(ref T[] a, int cap)
        {
            var n = new T[cap];
            System.Array.Copy(a, n, a.Length);
            a = n;
        }
    }

    /// <summary>What a species gives every creature of it (world.rs `species` and `prey`, fear.rs `predators`).</summary>
    public sealed class SpeciesTable
    {
        public int Count;
        /// <summary>S_LEN: the species' swim length.</summary>
        public double[] Length = new double[0];
        /// <summary>The hand-written menus: Menu[f * Count + o] != 0 when species f eats species o.</summary>
        public byte[] Menu = new byte[0];
        // the rest of its swim (S_SEP, S_SPEED, S_WAVES, S_BEND, S_WING)
        public double[] Sep = new double[0], Speed = new double[0], Waves = new double[0], Bend = new double[0], Wing = new double[0];
        /// <summary>S_PRED: the species hunts (it has a menu, or it stings).</summary>
        public byte[] Pred = new byte[0];
        /// <summary>S_PREDS: something hunts the species (it has hunters to fear).</summary>
        public byte[] Preds = new byte[0];
        /// <summary>S_HOSTS: the species rides along with hosts (IHost.Ride).</summary>
        public byte[] Hosts = new byte[0];
        /// <summary>S_PREY: the species has a menu of prey.</summary>
        public byte[] HasPrey = new byte[0];
        /// <summary>fear.rs predators: Predators[prey * Count + hunter] != 0 where the hunter's species is one the prey's species flees.</summary>
        public byte[] Predators = new byte[0];
        /// <summary>The species' keys, in table order (may be null when built by hand).</summary>
        public string[] Keys;

        public SpeciesTable(int n) { Set(n); }

        /// <summary>world.rs set_species: clears the tables for n species.</summary>
        public void Set(int n)
        {
            Count = n;
            Length = new double[n];
            Menu = new byte[n * n];
            Sep = new double[n]; Speed = new double[n]; Waves = new double[n]; Bend = new double[n]; Wing = new double[n];
            Pred = new byte[n]; Preds = new byte[n]; Hosts = new byte[n]; HasPrey = new byte[n];
            Predators = new byte[n * n];
            Keys = null;
        }

        /// <summary>Pred, Preds, HasPrey and Predators from the menus, as buildSpeciesRuntime derives them: a species hunts if it has a menu or stings; a species flees those that eat it and every stinger but its own kind.</summary>
        public void Derive(BehaviourTable beh)
        {
            int n = Count;
            for (int i = 0; i < n; i++)
            {
                bool any = false;
                for (int o = 0; o < n; o++) any |= Menu[i * n + o] != 0;
                HasPrey[i] = (byte)(any ? 1 : 0);
                Pred[i] = (byte)(any || EcoMath.Truthy(beh.B[i * BehaviourTable.Stride + BehaviourTable.Sting]) ? 1 : 0);
            }
            for (int i = 0; i < n; i++)
            {
                bool any = false;
                for (int o = 0; o < n; o++)
                {
                    bool p = Menu[o * n + i] != 0 || (EcoMath.Truthy(beh.B[o * BehaviourTable.Stride + BehaviourTable.Sting]) && o != i);
                    Predators[i * n + o] = (byte)(p ? 1 : 0);
                    any |= p;
                }
                Preds[i] = (byte)(any ? 1 : 0);
            }
        }
    }
}
