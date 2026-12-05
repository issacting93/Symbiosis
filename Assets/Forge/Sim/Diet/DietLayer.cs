// The diet game's rules on top of the tank: "you are what you ate". Ported from packages/ecology/ecology-diet.js,
// function for function and draw for draw (the same calls on the tank's one random stream, in the same order, so a
// seed replays as the web's does), with the tank's own extras the page ran beside it (ecology-sim.js carcasses and
// evolutions, and the riders: DietLayer.Tank.cs).
//
// Every creature keeps a record of its body, here one array per field and one index (its slot) per creature:
//   gut      the last 12 meals (species)
//   mass     every meal adds the prey's size; mass sets the tier, the tier its scale and its upkeep
//   frame    how it moves: shoal, wing, leg, claw. Five of the twelve meals moving one way offer that frame
//   traits   at most two abilities. Three of the twelve meals carrying one trait offer it; it is shed when its prey
//            is gone from the gut
//   energy   a hunter's drains with its tier, frame and traits; a starved one loses mass and may shrink a tier
//
// A frame or trait acts through the tank's own behaviours: the creature gets a behaviour row of its own (the web's
// f.beh: its species' row with the frame's and traits' changes, Rebuild), and who is food for whom is answered by the
// tank from the row columns DietHost.Sync writes (Eat.cs, EatRules.ModeDiet). The harpoon, the hitch and the pod chain
// are run in Step, after the tank's.
//
//   var diet = DietLayer.Attach(world, DietData.FromJson(foodweb, eco));      // world.Host and world.Hooks are its DietHost
//   each frame:  world.Step(dt);  diet.Step(dt);                         // as the pages do
//   diet.Events[0 .. diet.EventCount]   what a panel would show; clear with ClearEvents
//
// Nothing here allocates once its arrays are sized (Reserve) except the first time a creature needs a behaviour row
// of its own (one per slot, kept and rewritten after that).

using System;
using Forge.Core;

namespace Forge.Sim.Diet
{
    /// <summary>What happened under the diet's rules. The first group are the web's own (diet.events kinds, by these names in lower case); the second are this port's, for things the web did without a word.</summary>
    public enum DietEventKind : byte
    {
        None = 0,
        /// <summary>A took a trait (Arg: the trait).</summary>
        Graft = 1,
        /// <summary>A took a frame (Arg: the frame).</summary>
        Cocoon = 2,
        /// <summary>A grew a tier (Arg: its new tier).</summary>
        Molt = 3,
        /// <summary>A shrank a tier (Arg: its new tier; Arg2 1: starved).</summary>
        Swarm = 4,
        /// <summary>A shed a trait its gut or body no longer supports (Arg: the trait).</summary>
        Shed = 5,
        /// <summary>A, which stings, was bitten by B: the bite failed.</summary>
        Sting = 6,
        /// <summary>A harpooned B (Arg2 1: B is the heavier, and A is towed).</summary>
        Harpoon = 7,
        /// <summary>A's shot missed (B: -1), or B's plate snapped A's line.</summary>
        Miss = 8,
        /// <summary>A cracked a pod (Arg: which pod).</summary>
        Crack = 9,
        /// <summary>A took a parasite (Arg2 0: from a spore, 1: by the caller's hand).</summary>
        Parasite = 10,
        /// <summary>A passed its parasite (Arg2 0: its time ran out, 1: enough meals went through, 2: shaken off by dashes).</summary>
        ParasiteOut = 11,
        /// <summary>The run is won (A: the one played by hand).</summary>
        Won = 12,
        /// <summary>The run is over (Arg2 0: eaten, 1: starved).</summary>
        Lost = 13,

        /// <summary>A lost a trait without shedding it (Arg: the trait; Arg2 0: replaced by one it took, 1: squeezed out by a parasite, 2: dropped by the caller).</summary>
        TraitLost = 32,
        /// <summary>A moved along its species' chain (Arg: the species it was, ASpecies: what it is now).</summary>
        Evolved = 33,
        /// <summary>A reached the end of its chain: it dies and leaves a carcass (Arg: how many of the smallest will be born).</summary>
        EvolvedOut = 34,
        /// <summary>A ate a carcass.</summary>
        Scavenged = 35,
        /// <summary>The one played by hand has eaten enough for a level: one part is owed (Arg: its level now).</summary>
        Level = 36,
        /// <summary>A shoal carries on: A, eaten, passed its gut and traits to B, the nearest of its kind.</summary>
        PassedOn = 37,
    }

    /// <summary>One thing that happened. Slots are used again after a creature leaves: go by the ids.</summary>
    public struct DietEvent
    {
        public DietEventKind Kind;
        /// <summary>World.StepCount when it happened, and the diet's own seconds.</summary>
        public int Step; public double T;
        public int A, B; public uint AId, BId; public int ASpecies, BSpecies;
        public int Arg, Arg2;
        public float X, Y, Z;
    }

    public sealed partial class DietLayer
    {
        public const int TraitCap = 4;
        public const byte FxNone = 0, FxGraft = 1, FxCocoon = 2, FxMolt = 3, FxSwarm = 4;
        static readonly double[] StartMass = { 2.0, 14.0, 30.0 };   // ecology-diet.js init: the mass a species of each tier starts with

        public readonly World W;
        public readonly DietData Data;
        /// <summary>The rules' numbers (a copy of Data.Rules: change one here to tune a run).</summary>
        public DietRules Rules;
        public readonly DietHost Host;

        // ---- switches (the web's diet.on, adapt, web, fearMine, podsOn, drainMul) ----
        /// <summary>The rules as a whole. Use SetOn to change it (creatures go back to their species' behaviour).</summary>
        public bool On { get; private set; } = true;
        /// <summary>Rivals take what they are offered, and a newborn inherits a varied copy of a survivor's record.</summary>
        public bool Adapt = true;
        /// <summary>Who eats whom comes from bodies (the web band); off: the hand-written menus alone.</summary>
        public bool BodyWeb = true;
        /// <summary>Do creatures run from the one played by hand too.</summary>
        public bool FearMine;
        public bool PodsOn = true;
        /// <summary>The one played by hand pays this much of its upkeep.</summary>
        public double DrainMul = 1.0;
        /// <summary>The diet's own seconds.</summary>
        public double T;

        // ---- per creature, by slot ----
        int cap;
        /// <summary>The slot holds a record (the web's f.diet).</summary>
        public byte[] Has = new byte[0];
        /// <summary>The last meals, oldest first: Gut[s * GutCap .. + GutN[s]], species.</summary>
        public int[] Gut = new int[0]; public byte[] GutN = new byte[0];
        public int GutCap { get; private set; }
        public double[] Mass = new double[0], Energy = new double[0];
        public sbyte[] Tier = new sbyte[0], Native = new sbyte[0], Frame = new sbyte[0], NativeFrame = new sbyte[0];
        /// <summary>Its traits in the order it took them: Traits[s * TraitCap .. + TraitN[s]].</summary>
        public byte[] Traits = new byte[0], TraitN = new byte[0];
        /// <summary>Meals under the diet (the web's d.meals; CreatureRows.Meals is the tank's own count, which evolutions go by).</summary>
        public int[] Meals = new int[0];
        /// <summary>Its scale at its species' own tier, and the species its record was last read for.</summary>
        public double[] Scale0 = new double[0]; public int[] Sp = new int[0];
        /// <summary>What its gut offers now (as of its last Settle), best first.</summary>
        public byte[] OfferFrames = new byte[0], OfferFrameN = new byte[0], OfferTraits = new byte[0], OfferTraitN = new byte[0];
        /// <summary>Seconds until a rival decides on its offers (0: not waiting).</summary>
        public double[] Wait = new double[0];
        int[] passedGut = new int[0]; byte[] passedN = new byte[0];
        /// <summary>The change showing on its body (FxGraft ..), how far along, and how long it takes.</summary>
        public byte[] Fx = new byte[0]; public double[] FxT = new double[0], FxDur = new double[0];
        // the harpoon
        public double[] HCool = new double[0], Aim = new double[0], TethT = new double[0];
        double[] seekT = new double[0];
        /// <summary>What it aims at, and what its line holds: a slot, -1 none.</summary>
        public int[] AimAt = new int[0], Teth = new int[0];
        uint[] aimId = new uint[0], tethId = new uint[0];
        // the hitch
        public int[] HostOf = new int[0]; uint[] hostId = new uint[0]; double[] hostT = new double[0];
        // the parasite
        public byte[] Para = new byte[0]; public double[] ParaT = new double[0]; public int[] ParaMeals = new int[0], ParaShake = new int[0];
        /// <summary>Its own behaviour row in World.Beh (-1: it has never needed one).</summary>
        public int[] OwnBid = new int[0];
        /// <summary>For a host whose creature stands on a real body (a walker's rig, the Maw's): the length of that body (the web's f.len; NaN: its drawn length), and its jaw factor (f.jaw; 0: none).</summary>
        public double[] LenOf = new double[0], JawOf = new double[0];

        // ---- who carries what, in the order they came to (the web's diet.harps, diet.hitchers, hooks.lurers) ----
        int[] harps = new int[16], hitchers = new int[16], lurers = new int[16];
        int nHarps, nHitchers, nLurers;
        public int LurerCount => nLurers;
        public int LurerAt(int k) { return lurers[k]; }

        // ---- the one played by hand ----
        int mine = -1; uint mineId; int was = -1; uint wasId;
        double dashCool;
        int hunterSlot = -1; uint hunterId;
        /// <summary>The creature the diet has made a hunter (the one played by hand, once rebuilt as such): its slot, or -1. DietHost.Sync sets its Hunter flag again each step, in case the inner host rewrites the flags.</summary>
        internal int HunterSlot { get { return hunterSlot >= 0 && W.R.Id[hunterSlot] == hunterId ? hunterSlot : -1; } }
        bool steerOn, steerKeep; double steerX, steerY;

        // ---- events ----
        public DietEvent[] Events = new DietEvent[128];
        public int EventCount;
        public void ClearEvents() { EventCount = 0; }

        // ---- the atlas: the fittest record seen for each frame and tier (a MAP-Elites archive) ----
        public int[] AtlasScore, AtlasSpecies; public uint[] AtlasTraits, AtlasId;

        /// <summary>The Maw's levels, when the one played by hand grows parts rather than traits (null: none).</summary>
        public DietLevels Levels;

        // scratch for Read
        readonly int[] cntF = new int[DietData.MaxFrames], cntT = new int[DietData.MaxTraits];
        readonly byte[] ordF = new byte[DietData.MaxFrames], ordT = new byte[DietData.MaxTraits], rOfF = new byte[DietData.MaxFrames], rOfT = new byte[DietData.MaxTraits], rShed = new byte[TraitCap];
        int nOrdF, nOrdT, nOfF, nOfT, nShed;

        DietLayer(World world, DietData data)
        {
            W = world; Data = data; Rules = data.Rules; GutCap = Math.Max(1, data.Rules.Gut);
            int cells = data.FrameCount * data.Rules.TierMass.Length;
            AtlasScore = new int[cells]; AtlasSpecies = new int[cells]; AtlasTraits = new uint[cells]; AtlasId = new uint[cells];
            for (int k = 0; k < cells; k++) AtlasSpecies[k] = -1;
            Host = new DietHost(this);
        }

        /// <summary>Put the diet's rules on a tank (EcologyDiet.create): every creature in it gets its record now, and every one born later as it is born. The world's Host and Hooks become the diet's DietHost; `inner` (the Maw's, a player's) is asked whatever the diet does not answer, and hears the same hooks if it is an IStepHooks.</summary>
        public static DietLayer Attach(World world, DietData data, IHost inner = null)
        {
            var d = new DietLayer(world, data);
            d.Host.Inner = inner ?? (world.Host is DietHost ? NoHost.Instance : world.Host);
            world.Host = d.Host; world.Hooks = d.Host;
            d.Reserve(world.R.Capacity);
            d.Host.WriteRules(world);
            for (int p = 0; p < world.N; p++) { int s = world.Ord[p]; d.Init(s); d.Settle(s); }
            return d;
        }

        /// <summary>Room for so many slots (it follows the world's rows by itself; call it up front so nothing grows mid-run).</summary>
        public void Reserve(int slots)
        {
            if (slots <= cap) return;
            int c = Math.Max(256, cap);
            while (c < slots) c <<= 1;
            int old = cap;
            G(ref Has, c); G(ref Gut, c * GutCap); G(ref GutN, c); G(ref Mass, c); G(ref Energy, c); G(ref Tier, c); G(ref Native, c); G(ref Frame, c); G(ref NativeFrame, c);
            G(ref Traits, c * TraitCap); G(ref TraitN, c); G(ref Meals, c); G(ref Scale0, c); G(ref Sp, c);
            G(ref OfferFrames, c * DietData.MaxFrames); G(ref OfferFrameN, c); G(ref OfferTraits, c * DietData.MaxTraits); G(ref OfferTraitN, c); G(ref Wait, c);
            G(ref passedGut, c * GutCap); G(ref passedN, c); G(ref Fx, c); G(ref FxT, c); G(ref FxDur, c);
            G(ref HCool, c); G(ref Aim, c); G(ref TethT, c); G(ref seekT, c); G(ref AimAt, c); G(ref Teth, c); G(ref aimId, c); G(ref tethId, c);
            G(ref HostOf, c); G(ref hostId, c); G(ref hostT, c); G(ref Para, c); G(ref ParaT, c); G(ref ParaMeals, c); G(ref ParaShake, c);
            G(ref OwnBid, c); G(ref LenOf, c); G(ref JawOf, c);
            for (int s = old; s < c; s++) { OwnBid[s] = -1; LenOf[s] = double.NaN; AimAt[s] = -1; Teth[s] = -1; HostOf[s] = -1; }
            if (harps.Length < c) { Array.Resize(ref harps, c); Array.Resize(ref hitchers, c); Array.Resize(ref lurers, c); }
            cap = c;
        }
        static void G<T>(ref T[] a, int n) { var b = new T[n]; Array.Copy(a, b, a.Length); a = b; }

        double Rnd() { return W.Rng.Next(); }

        // ---- reading a record ----

        public bool IsMine(int s) { return s >= 0 && s == mine && W.R.Id[s] == mineId; }
        /// <summary>The creature played by hand: its slot, or -1 (none, or it has left the tank).</summary>
        public int Mine { get { return mine >= 0 && W.R.Id[mine] == mineId ? mine : -1; } }
        /// <summary>Hand a creature to the player (or -1: nobody). Its offers then wait for Take; it hunts whatever its species, by its body alone. It takes hold at the next Step.</summary>
        public void SetMine(int s) { mine = s; mineId = s >= 0 ? W.R.Id[s] : 0u; }

        public bool HasTrait(int s, int trait)
        {
            if (trait < 0) return false;
            for (int k = s * TraitCap, e = k + TraitN[s]; k < e; k++) if (Traits[k] == trait) return true;
            return false;
        }
        /// <summary>Its traits as bits (bit t: trait t).</summary>
        public uint TraitBits(int s)
        {
            uint m = 0;
            for (int k = s * TraitCap, e = k + TraitN[s]; k < e; k++) m |= 1u << Traits[k];
            return m;
        }
        /// <summary>How many traits it may carry now: a parasite takes a slot until it goes (slotsOf).</summary>
        public int SlotsOf(int s) { return Rules.Slots - (Para[s] != 0 ? Rules.ParaSlot : 0); }
        /// <summary>What it pays to live, per minute before the drain share: its tier's base x its frame x each trait, x 1.5 with a parasite (upkeep).</summary>
        public double Upkeep(int s)
        {
            double m = 1.0;
            for (int k = s * TraitCap, e = k + TraitN[s]; k < e; k++) m *= Data.TraitUp[Traits[k]];
            return Rules.TierUpkeep[Tier[s]] * Data.FrameUp[Frame[s]] * m * (Para[s] != 0 ? Rules.ParaUpkeep : 1.0);
        }
        /// <summary>Its offers, unless it has passed on them with this very gut (offered).</summary>
        public bool Offered(int s)
        {
            if (OfferFrameN[s] == 0 && OfferTraitN[s] == 0) return false;
            int n = GutN[s];
            if (passedN[s] != n) return true;
            for (int k = 0, o = s * GutCap; k < n; k++) if (passedGut[o + k] != Gut[o + k]) return true;
            return false;
        }
        /// <summary>Does it pay upkeep: its species hunts, or it is a host's hunter.</summary>
        public bool Hunts(int s) { return W.Species.Pred[W.R.Species[s]] != 0 || (W.R.Cf[s] & CreatureFlags.Hunter) != 0; }

        bool Guest(int s) { return (W.R.Cf[s] & CreatureFlags.Guest) != 0; }
        bool Dead(int s) { return (W.R.Skip[s] & SkipBits.Dead) != 0; }
        bool Caught(int s) { return (W.R.Skip[s] & SkipBits.Caught) != 0 || W.R.CaughtBy[s] != -1; }
        // a creature someone still points at: is it the one it was, and alive (in the web a dead object says so itself)
        bool Alive(int s, uint id) { return s >= 0 && W.R.Id[s] == id && id != 0 && (W.R.Skip[s] & SkipBits.Dead) == 0; }

        void Note(DietEventKind kind, int a, int arg = 0, int b = -1, int arg2 = 0)
        {
            if (EventCount == Events.Length) Array.Resize(ref Events, EventCount * 2);   // only when the caller has not cleared them for a long while
            var r = W.R;
            Events[EventCount++] = new DietEvent
            {
                Kind = kind, Step = W.StepCount, T = T, A = a, B = b, AId = a >= 0 ? r.Id[a] : 0u, BId = b >= 0 ? r.Id[b] : 0u,
                ASpecies = a >= 0 ? r.Species[a] : -1, BSpecies = b >= 0 ? r.Species[b] : -1, Arg = arg, Arg2 = arg2,
                X = a >= 0 ? (float)r.X[a] : 0f, Y = a >= 0 ? (float)r.Y[a] : 0f, Z = a >= 0 ? (float)r.Z[a] : 0f,
            };
        }

        // ---- a record begins (init) ----

        /// <summary>A fresh record for the creature in slot s, as its species gives it; a hunter starts with a gut it has already been filling from its own menu, and sees a little further.</summary>
        public void Init(int s)
        {
            Reserve(W.R.Capacity);
            var r = W.R; int sp = r.Species[s];
            Unlist(harps, ref nHarps, s); Unlist(hitchers, ref nHitchers, s); Unlist(lurers, ref nLurers, s);   // whoever had the slot before is gone
            int tier = Data.SpTier[sp];
            Has[s] = 1; GutN[s] = 0; Mass[s] = StartMass[Math.Min(tier, StartMass.Length - 1)]; Tier[s] = Native[s] = (sbyte)tier; Frame[s] = NativeFrame[s] = (sbyte)Data.SpMove[sp];
            TraitN[s] = 0; Energy[s] = 6.0 + Rnd() * 4.0; Meals[s] = 0; Scale0[s] = r.Scale[s]; Sp[s] = sp;
            OfferFrameN[s] = 0; OfferTraitN[s] = 0; Wait[s] = 0; passedN[s] = 0; Fx[s] = FxNone; FxT[s] = 0; FxDur[s] = 0;
            HCool[s] = 0; Aim[s] = 0; AimAt[s] = -1; Teth[s] = -1; TethT[s] = 0; seekT[s] = 0; HostOf[s] = -1; hostT[s] = 0;
            Para[s] = 0; ParaT[s] = 0; ParaMeals[s] = 0; ParaShake[s] = 0;
            r.Bid[s] = sp; r.EscMul[s] = 1.0;
            if (s < rideHost.Length) rideHost[s] = -1;
            int m0 = Data.MenuStart[sp], mn = Data.MenuStart[sp + 1] - m0;
            if (mn > 0 && !Guest(s))
            {
                int n = Rules.StartGut0 + (int)Math.Floor(Rnd() * (Rules.StartGut1 - Rules.StartGut0 + 1));
                int fav = Data.MenuList[m0 + (int)Math.Floor(Rnd() * mn)];
                int o = s * GutCap;
                for (int i = 0; i < n && i < GutCap; i++) Gut[o + GutN[s]++] = Rnd() < 0.45 ? fav : Data.MenuList[m0 + (int)Math.Floor(Rnd() * mn)];
                r.SightMul[s] = EcoMath.Or(r.SightMul[s], 1.0) * Rules.Sight;
            }
        }

        // ---- what the gut offers and what it no longer supports (read) ----

        void Read(int s)
        {
            int nf = Data.FrameCount, ntr = Data.TraitCount;
            for (int k = 0; k < nf; k++) cntF[k] = 0;
            for (int k = 0; k < ntr; k++) cntT[k] = 0;
            nOrdF = nOrdT = 0;
            for (int k = s * GutCap, e = k + GutN[s]; k < e; k++)
            {
                int sp = Gut[k], mv = Data.SpMove[sp], t = Data.SpTrait[sp];
                if (cntF[mv]++ == 0) ordF[nOrdF++] = (byte)mv;
                if (t >= 0 && cntT[t]++ == 0) ordT[nOrdT++] = (byte)t;
            }
            // offers in the order first met in the gut, then the commoner first (a stable sort, as the web's)
            nOfF = 0;
            for (int i = 0; i < nOrdF; i++)
            {
                int k = ordF[i];
                if (cntF[k] < Rules.FrameAt || k == Frame[s]) continue;
                int at = nOfF;
                while (at > 0 && cntF[rOfF[at - 1]] < cntF[k]) { rOfF[at] = rOfF[at - 1]; at--; }
                rOfF[at] = (byte)k; nOfF++;
            }
            nOfT = 0;
            for (int i = 0; i < nOrdT; i++)
            {
                int k = ordT[i];
                if (cntT[k] < Rules.TraitAt || HasTrait(s, k) || !Data.Fits(k, Frame[s], Tier[s])) continue;
                int at = nOfT;
                while (at > 0 && cntT[rOfT[at - 1]] < cntT[k]) { rOfT[at] = rOfT[at - 1]; at--; }
                rOfT[at] = (byte)k; nOfT++;
            }
            nShed = 0;
            for (int k = s * TraitCap, e = k + TraitN[s]; k < e; k++) { int t = Traits[k]; if (cntT[t] == 0 || !Data.Fits(t, Frame[s], Tier[s])) rShed[nShed++] = (byte)t; }
        }

        /// <summary>How many of its last meals moved by a frame, and how many carried a trait (the panel's counts).</summary>
        public int GutFrameCount(int s, int frame) { int n = 0; for (int k = s * GutCap, e = k + GutN[s]; k < e; k++) if (Data.SpMove[Gut[k]] == frame) n++; return n; }
        public int GutTraitCount(int s, int trait) { int n = 0; for (int k = s * GutCap, e = k + GutN[s]; k < e; k++) if (Data.SpTrait[Gut[k]] == trait) n++; return n; }

        void RemoveTrait(int s, int trait)
        {
            int o = s * TraitCap, n = TraitN[s], w = 0;
            for (int k = 0; k < n; k++) if (Traits[o + k] != trait) Traits[o + w++] = Traits[o + k];
            TraitN[s] = (byte)w;
        }

        /// <summary>Shed what the gut or the body no longer supports, and refresh the offers (settle).</summary>
        public void Settle(int s)
        {
            Read(s);
            if (nShed > 0)
            {
                for (int k = 0; k < nShed; k++) Note(DietEventKind.Shed, s, rShed[k]);
                for (int k = 0; k < nShed; k++) RemoveTrait(s, rShed[k]);
                Rebuild(s);
                Read(s);
            }
            OfferFrameN[s] = (byte)nOfF; OfferTraitN[s] = (byte)nOfT;
            for (int k = 0, o = s * DietData.MaxFrames; k < nOfF; k++) OfferFrames[o + k] = rOfF[k];
            for (int k = 0, o = s * DietData.MaxTraits; k < nOfT; k++) OfferTraits[o + k] = rOfT[k];
            if ((nOfF > 0 || nOfT > 0) && !EcoMath.Truthy(Wait[s])) Wait[s] = 2.0 + Rnd() * 4.0;
        }

        // ---- the creature's own behaviour: its species' with its frame and traits laid over (rebuild) ----

        void SetDash(double[] B, int o, double range, double mult, double dur, double cool)
        {
            B[o + BehaviourTable.Dash] = 2.0; B[o + BehaviourTable.DashDur] = dur; B[o + BehaviourTable.DashE0] = double.NaN; B[o + BehaviourTable.DashE1] = double.NaN;
            B[o + BehaviourTable.DashCool] = cool; B[o + BehaviourTable.DashRange] = range; B[o + BehaviourTable.DashWait] = double.NaN; B[o + BehaviourTable.DashMult] = mult;
        }

        int OwnRow(int s, int sp)
        {
            var beh = W.Beh;
            if (OwnBid[s] < 0) OwnBid[s] = beh.Add(sp);
            else Array.Copy(beh.B, sp * BehaviourTable.Stride, beh.B, OwnBid[s] * BehaviourTable.Stride, BehaviourTable.Stride);
            return OwnBid[s];
        }

        /// <summary>Write the creature's behaviour from its record: its species' row, or a row of its own with its frame's, traits', parasite's and (if it is the one played by hand) a hunter's changes; its escape multiplier, its hunter flag, and whether it is among the harpooners, hitchers and lurers.</summary>
        public void Rebuild(int s)
        {
            var r = W.R; int sp = r.Species[s]; var D = Data;
            r.EscMul[s] = 1.0;
            bool isMine = IsMine(s);
            int frame = Frame[s];
            if (frame == NativeFrame[s] && TraitN[s] == 0 && Para[s] == 0 && !isMine) r.Bid[s] = sp;
            else
            {
                int row = OwnRow(s, sp);
                var B = W.Beh.B; int o = row * BehaviourTable.Stride, bo = sp * BehaviourTable.Stride;
                if (frame != NativeFrame[s])
                {
                    if (frame == D.Shoal) B[o + BehaviourTable.School] = EcoMath.Max(EcoMath.Or(B[bo + BehaviourTable.School], 0.0), 1.0);
                    else if (frame == D.Wing)
                    {
                        B[o + BehaviourTable.Z0] = 0.03; B[o + BehaviourTable.Z1] = 0.4;
                        B[o + BehaviourTable.SpeedMul] = EcoMath.Or(B[o + BehaviourTable.SpeedMul], 1.0) * 1.15;
                        B[o + BehaviourTable.Glide] = EcoMath.Max(EcoMath.Or(B[bo + BehaviourTable.Glide], 0.0), 0.5);
                    }
                    else if (frame == D.Leg)
                    {
                        B[o + BehaviourTable.Amphi] = 2.0; B[o + BehaviourTable.Settle0] = 5.0; B[o + BehaviourTable.Settle1] = 10.0; B[o + BehaviourTable.Rise0] = 8.0; B[o + BehaviourTable.Rise1] = 16.0;
                        B[o + BehaviourTable.Z0] = 0.7; B[o + BehaviourTable.Z1] = 1.0; B[o + BehaviourTable.StopGo] = 1.3;
                    }
                    else if (frame == D.Claw)
                    {
                        B[o + BehaviourTable.Z0] = 0.6; B[o + BehaviourTable.Z1] = 0.97; B[o + BehaviourTable.Wander] = 0.08; B[o + BehaviourTable.MinSp] = 0.03;
                        if (B[bo + BehaviourTable.Dash] == 0.0) SetDash(B, o, D.LeapRange, D.LeapMult, D.LeapDur, D.LeapCool);
                    }
                }
                for (int k = s * TraitCap, e = k + TraitN[s]; k < e; k++)
                {
                    int t = Traits[k];
                    if (t == D.Harpoon) B[o + BehaviourTable.SpeedMul] = EcoMath.Or(B[o + BehaviourTable.SpeedMul], 1.0) * 0.85;
                    else if (t == D.Plate) { B[o + BehaviourTable.SpeedMul] = EcoMath.Or(B[o + BehaviourTable.SpeedMul], 1.0) * 0.8; r.EscMul[s] = 2.0; }
                    else if (t == D.Puff) B[o + BehaviourTable.Puff] = 1.0;
                    else if (t == D.Sting) B[o + BehaviourTable.SpeedMul] = EcoMath.Or(B[o + BehaviourTable.SpeedMul], 1.0) * 0.75;
                    else if (t == D.Cloak) B[o + BehaviourTable.Cloak] = 1.0;
                    else if (t == D.Leap) SetDash(B, o, D.LeapRange, D.LeapMult, D.LeapDur, D.LeapCool);
                    else if (t == D.ShoalTrait) B[o + BehaviourTable.School] = EcoMath.Max(EcoMath.Or(B[bo + BehaviourTable.School], 0.0), 1.0);
                }
                if (Para[s] != 0) B[o + BehaviourTable.SpeedMul] = EcoMath.Or(B[o + BehaviourTable.SpeedMul], 1.0) * Rules.ParaSpeed;
                // yours is a hunter whatever it was born: it chases, sees and rushes at least as well as a plain hunter
                if (isMine)
                {
                    if (!(B[o + BehaviourTable.Chase] > 0.5)) B[o + BehaviourTable.Chase] = 0.6;
                    if (!(B[o + BehaviourTable.Sight] > 5.0)) B[o + BehaviourTable.Sight] = 5.0;
                    if (B[o + BehaviourTable.Dash] != 2.0 || EcoMath.Truthy(B[o + BehaviourTable.DashWait])) SetDash(B, o, 3.0, 2.6, 0.5, 1.5);
                    if (EcoMath.Truthy(B[o + BehaviourTable.Stalk])) B[o + BehaviourTable.Stalk] = 0.0;
                    if (EcoMath.Truthy(B[o + BehaviourTable.Graze])) B[o + BehaviourTable.Graze] = 0.0;
                    if (EcoMath.Truthy(B[o + BehaviourTable.SpinCatch])) B[o + BehaviourTable.SpinCatch] = 0.0;
                    B[o + BehaviourTable.SpeedMul] = EcoMath.Or(B[o + BehaviourTable.SpeedMul], 1.0) * 1.35;
                    B[o + BehaviourTable.Catch] = EcoMath.Max(EcoMath.Or(B[o + BehaviourTable.Catch], 0.3), 0.5);
                }
                r.Bid[s] = row;
            }
            // f.hunter = f === diet.mine: it becomes a hunter when it is rebuilt as yours (the step after it is handed over), not before
            if (isMine) { r.Cf[s] |= CreatureFlags.Hunter; hunterSlot = s; hunterId = r.Id[s]; }
            else { r.Cf[s] &= ~CreatureFlags.Hunter; if (hunterSlot == s) hunterSlot = -1; }
            List(harps, ref nHarps, s, HasTrait(s, D.Harpoon));
            List(hitchers, ref nHitchers, s, HasTrait(s, D.Hitch));
            List(lurers, ref nLurers, s, HasTrait(s, D.Lure));
        }

        // a list in the order its members came to it (a JavaScript Set, an array with push and splice)
        static void List(int[] a, ref int n, int s, bool member)
        {
            int at = -1;
            for (int k = 0; k < n; k++) if (a[k] == s) { at = k; break; }
            if (member && at < 0) a[n++] = s;
            else if (!member && at >= 0) { for (int k = at; k + 1 < n; k++) a[k] = a[k + 1]; n--; }
        }
        static void Unlist(int[] a, ref int n, int s) { List(a, ref n, s, false); }

        // ---- size ----

        void SetTier(int s, bool starved)
        {
            int t = Rules.TierFor(Mass[s]);
            if (t == Tier[s]) return;
            bool up = t > Tier[s];
            Tier[s] = (sbyte)t; Fx[s] = up ? FxMolt : FxSwarm; FxT[s] = 0; FxDur[s] = 1.2;
            if (!up) W.R.Fade[s] = 0.15; else W.R.Gulp[s] = 1.0;
            Note(up ? DietEventKind.Molt : DietEventKind.Swarm, s, t, -1, starved ? 1 : 0);
            Settle(s);
        }

        /// <summary>Give it a mass outright (a stage that starts it bigger): its tier follows.</summary>
        public void SetMass(int s, double mass) { if (Has[s] == 0) return; Mass[s] = mass; SetTier(s, false); }

        // ---- a meal (the web's hooks.onMeal) ----

        /// <summary>pred has eaten prey: the meal goes into its gut, it grows and is fed, its tier, traits and offers follow; a shoaling prey's record passes to the nearest of its kind. DietHost calls this for every meal the tank reports.</summary>
        public void Meal(int pred, int prey)
        {
            if (!On || Has[pred] == 0) return;
            var r = W.R; int psp = r.Species[prey], size = Data.SpTier[psp] + 1;
            int o = pred * GutCap, n = GutN[pred];
            if (n == GutCap) { for (int k = 0; k + 1 < n; k++) Gut[o + k] = Gut[o + k + 1]; n--; }
            Gut[o + n] = psp; GutN[pred] = (byte)(n + 1);
            r.Full[pred] *= Rules.Digest;
            if (Para[pred] != 0) ParaMeals[pred]++;
            Mass[pred] = EcoMath.Min(Rules.MassCap, Mass[pred] + size); Energy[pred] = EcoMath.Min(Rules.EnergyCap, Energy[pred] + Rules.MealEnergy * size); Meals[pred]++;
            SetTier(pred, false); Settle(pred);
            int cell = Frame[pred] * Rules.TierMass.Length + Tier[pred];
            if (AtlasSpecies[cell] < 0 || Meals[pred] > AtlasScore[cell] || AtlasId[cell] == r.Id[pred])
            { AtlasScore[cell] = Meals[pred]; AtlasSpecies[cell] = r.Species[pred]; AtlasTraits[cell] = TraitBits(pred); AtlasId[cell] = r.Id[pred]; }
            if (Levels != null && IsMine(pred) && Levels.Eaten(psp, Data.SpMove[psp])) Note(DietEventKind.Level, pred, Levels.Level);
            // a shoal carries on as the next: what one knew passes to the nearest of its kind
            if (Has[prey] != 0 && HasTrait(prey, Data.ShoalTrait) && (TraitN[prey] > 1 || GutN[prey] > 0))
            {
                int best = -1; double bd = 1e9;
                for (int p = 0; p < W.N; p++)
                {
                    int c = W.Ord[p];
                    if (c == prey || Dead(c) || r.Species[c] != psp || Has[c] == 0) continue;
                    double dd = EcoMath.HypotJs(r.X[c] - r.X[prey], r.Y[c] - r.Y[prey]);
                    if (dd < bd) { bd = dd; best = c; }
                }
                if (best >= 0)
                {
                    Array.Copy(Gut, prey * GutCap, Gut, best * GutCap, GutCap); GutN[best] = GutN[prey];
                    Array.Copy(Traits, prey * TraitCap, Traits, best * TraitCap, TraitCap); TraitN[best] = TraitN[prey];
                    if (IsMine(prey)) SetMine(best);
                    Note(DietEventKind.PassedOn, prey, 0, best);
                    Rebuild(best); Settle(best);
                }
            }
        }

        /// <summary>May f eat o by the diet's own conditions, read from their records as they are now (canEat). byBody: the web has already weighed them, so the tier rules are not asked again.</summary>
        public bool CanEat(int f, int o, bool byBody = false)
        {
            if (Has[f] == 0 || Has[o] == 0) return true;
            var r = W.R; var B = W.Beh.B;
            if (!byBody && Tier[o] > Tier[f]) return false;                                                              // at or below its tier
            if (Frame[f] == Data.Leg && NativeFrame[f] != Data.Leg && r.Z[o] < 0.6 && !HasTrait(f, Data.Harpoon)) return false;   // a leg frame is bound to the floor
            int fb = r.Bid[f] * BehaviourTable.Stride, ob = r.Bid[o] * BehaviourTable.Stride;
            if (!byBody && Tier[f] - Tier[o] >= 2 && !EcoMath.Truthy(B[fb + BehaviourTable.Graze]) && !EcoMath.Truthy(B[fb + BehaviourTable.SpinCatch]) && !(B[ob + BehaviourTable.School] >= 0.9)) return false;   // not worth the chase, unless it schools
            if (HasTrait(o, Data.Cloak) && EcoMath.HypotJs(r.Vx[o], r.Vy[o]) < W.Config.Size * 0.45) return false;        // unseen while still
            if (EcoMath.Or(r.Puff[o], 0.0) > 0.5 && W.BodyLength(f) < 2.0 * W.BodyLength(o)) return false;              // too big to swallow
            return true;
        }

        // ---- a newborn takes after one that is still alive, a little changed (inherit) ----

        void Inherit(int s)
        {
            var r = W.R;
            int len = W.N - 1;   // the list as the web's was when its hook ran: the newborn not yet in it
            if (len >= 0 && W.Ord[len] != s) len = W.N;
            if (len <= 0) return;
            for (int k = 0; k < 24; k++)
            {
                int c = W.Ord[(int)Math.Floor(Rnd() * len)];
                if (Dead(c) || r.Species[c] != r.Species[s] || Has[c] == 0 || Guest(c)) continue;
                Array.Copy(Gut, c * GutCap, Gut, s * GutCap, GutCap); GutN[s] = GutN[c];
                Frame[s] = Frame[c];
                int w = 0;
                for (int i = 0, n = TraitN[c]; i < n; i++) if (Rnd() < 0.85) Traits[s * TraitCap + w++] = Traits[c * TraitCap + i];
                TraitN[s] = (byte)w;
                if (Rnd() < 0.15 && GutN[s] > 0)
                {
                    int at = (int)Math.Floor(Rnd() * GutN[s]), o = s * GutCap;
                    for (int i = at; i + 1 < GutN[s]; i++) Gut[o + i] = Gut[o + i + 1];
                    GutN[s]--;
                }
                Rebuild(s); Settle(s);
                return;
            }
        }

        /// <summary>The web's hooks.onSpawn: a record for a creature just made; with the rules on and adapting it takes after a survivor of its kind.</summary>
        public void Spawned(int s)
        {
            Init(s);
            if (On && Adapt) Inherit(s); else Settle(s);
        }

        // ---- taking, dropping, passing (take, drop, pass) ----

        /// <summary>Take a frame: it need not be on offer (the caller decides what is allowed; rivals only take offers). False if it is the frame it has.</summary>
        public bool TakeFrame(int s, int frame)
        {
            if (Has[s] == 0 || frame < 0 || frame >= Data.FrameCount || frame == Frame[s]) return false;
            Frame[s] = (sbyte)frame; Fx[s] = FxCocoon; FxT[s] = 0; FxDur[s] = 1.6;
            Note(DietEventKind.Cocoon, s, frame);
            Wait[s] = 0; Rebuild(s); Settle(s);
            return true;
        }

        /// <summary>Take a trait. False if it has it, its frame or tier cannot carry it, or its slots are full and `replace` is not one of its traits (then that one goes).</summary>
        public bool TakeTrait(int s, int trait, int replace = -1)
        {
            if (Has[s] == 0 || trait < 0 || trait >= Data.TraitCount || HasTrait(s, trait) || !Data.Fits(trait, Frame[s], Tier[s])) return false;
            if (TraitN[s] >= SlotsOf(s))
            {
                if (replace < 0 || !HasTrait(s, replace)) return false;
                RemoveTrait(s, replace);
                Note(DietEventKind.TraitLost, s, replace, -1, 0);
            }
            if (TraitN[s] >= TraitCap) return false;
            Traits[s * TraitCap + TraitN[s]++] = (byte)trait; Fx[s] = FxGraft; FxT[s] = 0; FxDur[s] = 0.9; W.R.Gulp[s] = 1.0;
            Note(DietEventKind.Graft, s, trait);
            Wait[s] = 0; Rebuild(s); Settle(s);
            return true;
        }

        public void Drop(int s, int trait)
        {
            if (Has[s] == 0 || !HasTrait(s, trait)) return;
            RemoveTrait(s, trait);
            Note(DietEventKind.TraitLost, s, trait, -1, 2);
            Rebuild(s); Settle(s);
        }

        /// <summary>Pass on what is offered: it is not offered again until the gut changes.</summary>
        public void Pass(int s)
        {
            if (Has[s] == 0 || (OfferFrameN[s] == 0 && OfferTraitN[s] == 0)) return;
            Array.Copy(Gut, s * GutCap, passedGut, s * GutCap, GutCap); passedN[s] = GutN[s];
            Wait[s] = 0;
        }

        // ---- the rules on or off as a whole (setOn) ----

        /// <summary>Off: every creature behaves as its species does, eats by its species' menu, and nothing here runs; on again, their records act as before.</summary>
        public void SetOn(bool on)
        {
            On = on;
            var r = W.R;
            for (int p = 0; p < W.N; p++)
            {
                int s = W.Ord[p];
                if (Has[s] == 0) continue;
                if (on) Rebuild(s); else { r.Bid[s] = r.Species[s]; r.EscMul[s] = 1.0; }
            }
            if (!on) nLurers = 0;
            Host.WriteRules(W);
        }

        // ---- the population, read for a panel (stats) ----

        public struct Stats
        {
            public int N, Changed, Parasites, Pods, Open, Spores;
            public int Tier0, Tier1, Tier2;
        }

        public Stats ReadStats()
        {
            var st = new Stats { Pods = PodCount, Spores = SporeCount };
            for (int k = 0; k < PodCount; k++) if (PodOpen[k] != 0) st.Open++;
            for (int p = 0; p < W.N; p++)
            {
                int s = W.Ord[p];
                if (Has[s] == 0 || Dead(s) || Guest(s)) continue;
                st.N++;
                if (Para[s] != 0) st.Parasites++;
                if (Tier[s] == 0) st.Tier0++; else if (Tier[s] == 1) st.Tier1++; else st.Tier2++;
                if (Frame[s] != NativeFrame[s] || TraitN[s] != 0 || Tier[s] != Native[s]) st.Changed++;
            }
            return st;
        }
        /// <summary>How many living creatures have the frame, and how many carry the trait.</summary>
        public int CountFrame(int frame) { int n = 0; for (int p = 0; p < W.N; p++) { int s = W.Ord[p]; if (Has[s] != 0 && !Dead(s) && !Guest(s) && Frame[s] == frame) n++; } return n; }
        public int CountTrait(int trait) { int n = 0; for (int p = 0; p < W.N; p++) { int s = W.Ord[p]; if (Has[s] != 0 && !Dead(s) && !Guest(s) && HasTrait(s, trait)) n++; } return n; }
    }
}
