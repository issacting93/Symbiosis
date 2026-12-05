// The swimmers' world: creatures in, a step, events out, rows readable for drawing.
//
// The simulation itself is the Rust engine's (games/the-maw/engine/src: world.rs, sense.rs, fear.rs, mover.rs, eat.rs),
// ported in World.Steer.cs, World.Catch.cs, Sense.cs, Fear.cs, Mover.cs and Eat.cs. This file is what the page did
// around it in the browser (packages/ecology/ecology-sim.js): spawn, initMood and resetChain, sync, the hunters' notes
// (hunterCache), the step's order (phSense, phSteer, phMove, phUpkeep), deaths and births. The page's own extras are
// not here: walkers, the Maw; carcasses, evolutions, riders and the diet (ecology-diet.js) are Sim/Diet, which hears
// of meals, upkeep and births through Hooks (IStepHooks) and answers the rest as the Host.
//
// The list. Creatures live in slots (CreatureRows); `Ord[0 .. N]` is the list of slots in the tank, in the order the
// page kept its list of fish (oldest first, the newly born at the end). The grid and the passes go by place in that
// list, which is what makes a seed replay the same as the engine's.
//
// Nothing allocates in Step unless something has to grow (the rows when a birth needs a slot beyond their room, the
// events when the caller has not cleared them). Call Spawn, Despawn, Populate and Reserve between steps, never from a
// host's answer mid-step (Kill and Grab are safe there: they change rows, not the list).

using System;
using Forge.Core;

namespace Forge.Sim
{
    public enum PointerMode : byte { Ignore = 0, Attract = 1, Scatter = 2 }

    /// <summary>The tank's settings (ecology-sim.js cfg, and the bounds). The defaults are the combat page's.</summary>
    public struct TankConfig
    {
        /// <summary>The base body size in world units (cfg.size): a creature's length is Size x its scale x its species' swim length.</summary>
        public double Size;
        public double Speed, Sep, Align, Coh;
        /// <summary>How much depth counts against distance in the plane (cfg.dz).</summary>
        public double Dz;
        public double Flex, Bank;
        /// <summary>The tank's extent in the plane, in world units (the page's view size x 4).</summary>
        public double W, H;
        /// <summary>Creatures behave by their species (cfg.beh 'on'). Off: every one is a plain schooler.</summary>
        public bool Personal;
        /// <summary>The whole tank turns about one centre (cfg.flow 'vortex').</summary>
        public bool FlowVortex;
        public double VRadius, Swirl;
        public PointerMode Pointer;
        /// <summary>The host's share of the tank kept near the floor, by each creature's ZPref (hooks.lowland; 0: none).</summary>
        public double Lowland;
        /// <summary>The dead are born again at the edge after a while (phUpkeep). Off: a death is final.</summary>
        public bool Respawn;

        public static TankConfig Combat(double view = 560)
        {
            return new TankConfig { Size = 75, Speed = 1, Sep = 2.4, Align = 1, Coh = 0.8, Dz = 0.143, Flex = 18, Bank = 0.6, W = view * World.WorldScale, H = view * World.WorldScale, Personal = true, VRadius = 0.8, Swirl = 1.2, Pointer = PointerMode.Ignore, Respawn = true };
        }
    }

    /// <summary>The tank as a step of steering reads it (world.rs SteerTank), worked out once at the start of the step.</summary>
    struct SteerTank
    {
        public double Dt, BodyPx, R, MaxSp, MaxF, W, H, Margin, Align, Coh, Sep, Dz, Size, SimT, Vx0, Vy0, VRadius, Swirl, PtrX, PtrY, Lowland, Flex, Bank, Td;
        public bool Personal, FlowVortex, PtrOn, PtrScatter, HostFears;
    }

    public sealed partial class World
    {
        /// <summary>The tank is this many times its view (ecology-sim.js WORLD_SCALE).</summary>
        public const double WorldScale = 4.0;
        public const int K = CreatureRows.K;
        /// <summary>Numbers per vortex in Vortices: x, y, radius, strength, and whether only some species feel it (then VortexSpecies says which).</summary>
        public const int VortexStride = 5;
        public const int TallyEaten = 0, TallyLost = 1, TallyEscaped = 2, TallyGaveUp = 3;

        public TankConfig Config;
        public readonly CreatureRows R = new CreatureRows();
        public readonly SpeciesTable Species;
        public readonly BehaviourTable Beh;
        public readonly Sense Grid = new Sense();
        public readonly Fear Fear = new Fear();
        /// <summary>The one random stream: everything that simulates draws from it, so a seed replays.</summary>
        public Rng Rng;
        public IHost Host = NoHost.Instance;
        /// <summary>Whoever keeps rules of its own on top of the tank (a diet) hears of meals, upkeep and births at the points of the step the page told its hooks (ecology-sim.js flushMeals, phUpkeep, hooks.onSpawn). Null: nobody.</summary>
        public IStepHooks Hooks;

        /// <summary>The slots of the creatures in the tank, in the list's order: Ord[0 .. N].</summary>
        public int[] Ord = new int[256];
        public int N;
        /// <summary>The sim's own seconds, and how many steps it has taken.</summary>
        public double SimT;
        public int StepCount;
        /// <summary>The dt of the step being taken (or last taken): for a host asked mid-step.</summary>
        public double StepDt;

        // ---- who is food, and how a bite is done ----
        /// <summary>How "who is food" and "who is feared" are answered (eat.rs io[IO_EAT ..]): the species' menus by default. TankSize is set from Config.Size each step.</summary>
        public EatRules Rules = new EatRules { Packed = EatRules.ModeMenus, Wisp = -1, Web = WebRules.Default };
        /// <summary>How a bite and the end of a struggle are done (eat.rs io[IO_CATCH]): 0 by the host, 1 here with no veto, 2 here with the diet's sting (a bite on a creature whose Flags have EatFlags.Sting fails).</summary>
        public int CatchMode = 1;
        /// <summary>The host has a say on who fears whom, beyond the species' own hunters (hooks.fears).</summary>
        public bool HostFears;
        /// <summary>The host has individuals with lures just now (hooks.lurers): IHost.Lurers is asked for every creature.</summary>
        public bool HasLurers;

        // ---- the tank's furniture ----
        /// <summary>Solid things, Mover.Solid numbers each: x, y, x0, y0, x1, y1, is-a-wall (1) or a post (0), radius, top (a depth, 0 the surface).</summary>
        public double[] Solids = new double[0];
        public int NSolids;
        /// <summary>Local whirlpools, VortexStride numbers each.</summary>
        public double[] Vortices = new double[0];
        /// <summary>For each vortex with its fifth number set, Species.Count bytes: not 0 where the species feels it.</summary>
        public byte[] VortexSpecies = new byte[0];
        public int NVortices;
        /// <summary>The pointer, in the tank's plane (read when Config.Pointer is not Ignore and PointerActive).</summary>
        public double PointerX = -1e4, PointerY = -1e4;
        public bool PointerActive;
        /// <summary>The centre the tank turns about when Config.FlowVortex (NaN: the tank's middle).</summary>
        public double VortexX = double.NaN, VortexY = double.NaN;

        // ---- what the page tallied ----
        /// <summary>Per species: Tally[species * 4 + TallyEaten ..] (meals made, lost to hunters, escapes, hunts given up).</summary>
        public int[] Tally;
        /// <summary>Per species: how hard it is being eaten just now (0..6); the dead of a species under pressure are born again later.</summary>
        public double[] Pressure;
        /// <summary>Those waiting to be born: species and seconds left.</summary>
        public int[] PendingSpecies = new int[64];
        public double[] PendingT = new double[64];
        public int NPending;

        // ---- within a step ----
        SteerTank tank;
        EatView eat;
        int[] free = new int[64]; int nFree;
        uint nextId = 1;
        int[] hunters = new int[64]; int nHunters;
        int[] spin = new int[64]; int nSpin;
        int gridN;
        bool huntersDirty = true;
        bool stepping;
        int plainBid = -1;   // the plain behaviour's row, added to Beh the first time a step runs with Config.Personal off

        public World(SpeciesTable species, BehaviourTable behaviours, TankConfig config, uint seed)
        {
            Species = species; Beh = behaviours; Config = config; Rng = new Rng(seed);
            Tally = new int[species.Count * 4];
            Pressure = new double[species.Count];
        }

        public World(EcologyData data, TankConfig config, uint seed) : this(data.Species, data.Behaviours, config, seed) { }

        double Rand(double a, double b) { return a + Rng.Next() * (b - a); }

        /// <summary>The tank's depth in world units (the spine's Cz is in these): tankDepth().</summary>
        public double TankDepth => EcoMath.Max(60.0, EcoMath.Min(Config.W, Config.H) * 0.9 * Config.Dz);
        /// <summary>The top speed and force a creature of the base size is given (phSense's maxSp, maxF), and the neighbour radius.</summary>
        public double MaxSpeed => Config.Size * 1.6 * Config.Speed;
        public double MaxForce => MaxSpeed * 2.2;
        public double NeighbourRadius => Config.Size * 1.5 * WorldScale;

        /// <summary>The body length of the creature in slot s (bodyLen).</summary>
        public double BodyLength(int s) { return Config.Size * R.Scale[s] * R.Depth[s] * Species.Length[R.Species[s]]; }

        /// <summary>Is slot s in use by a living creature with this id.</summary>
        public bool IsAlive(int s, uint id) { return s >= 0 && s < R.Count && R.Id[s] == id && id != 0 && (R.Skip[s] & SkipBits.Dead) == 0; }

        /// <summary>Room for so many creatures, so nothing grows mid-step.</summary>
        public void Reserve(int creatures)
        {
            R.Reserve(creatures);
            if (Ord.Length < creatures) Array.Resize(ref Ord, R.Capacity);
            if (hunters.Length < creatures) { Array.Resize(ref hunters, R.Capacity); Array.Resize(ref spin, R.Capacity); Array.Resize(ref free, R.Capacity); }
            Grid.Reserve(R.Capacity);
            Fear.Reserve(R.Capacity);
        }

        // ---- saving and restoring (and the golden tests): the rows, Ord, N, SimT, StepCount, Rng, the pending, Pressure and Tally are public; these are the rest ----

        /// <summary>The free slots, oldest first (the last is used next), into `into`; returns how many. NextId is the id the next creature gets.</summary>
        public int FreeSlots(int[] into) { if (into != null) Array.Copy(free, into, Math.Min(nFree, into.Length)); return nFree; }
        public uint NextId => nextId;

        /// <summary>Put back what FreeSlots and NextId gave, with R.Count (the highest slot ever used + 1), after the rows have been written.</summary>
        public void RestoreSlots(int slotCount, int[] freeSlots, int nFreeSlots, uint nextCreatureId)
        {
            Reserve(Math.Max(slotCount, N));
            R.Count = slotCount;
            if (free.Length < nFreeSlots) Array.Resize(ref free, nFreeSlots);
            Array.Copy(freeSlots, free, nFreeSlots);
            nFree = nFreeSlots;
            nextId = nextCreatureId;
            huntersDirty = true;
        }

        // ---- creatures in and out ----

        int SlotNew()
        {
            int s = nFree > 0 ? free[--nFree] : R.Count++;
            if (R.Count > R.Capacity || N + 1 > Ord.Length || N + 1 > hunters.Length) Reserve(Math.Max(R.Count, N + 1));
            return s;
        }

        /// <summary>A new creature of a species, as the page's spawn makes one (with initMood and resetChain): near one of its kind (a slot, or -1 for anywhere in the upper three quarters of the tank), or swimming in from the edge. The same draws from the random stream in the same order. Returns its slot.</summary>
        public int SpawnRandom(int species, int near = -1, bool edge = false)
        {
            var r = R;
            double tw = Config.W, th = Config.H;
            double ang = near >= 0 ? r.Ang[near] + Rand(-0.4, 0.4) : Rand(0.0, Math.PI * 2.0);
            double x = near >= 0 ? r.X[near] + Rand(-80.0, 80.0) : Rand(0.0, tw);
            double y = near >= 0 ? r.Y[near] + Rand(-80.0, 80.0) : Rand(0.0, th * 0.75);
            if (edge)
            {
                double side = Math.Floor(Rng.Next() * 4.0);
                x = side == 0.0 ? -40.0 : side == 1.0 ? tw + 40.0 : Rand(0.0, tw);
                y = side == 2.0 ? -40.0 : side == 3.0 ? th * 0.75 + 40.0 : Rand(0.0, th * 0.7);
                ang = EcoMath.Atan2(th * 0.35 - y, tw / 2.0 - x) + Rand(-0.6, 0.6);
            }
            int s = SlotNew();
            r.Clear(s);
            r.Id[s] = nextId++;
            r.X[s] = x; r.Y[s] = y; r.Fade[s] = edge ? 0.0 : 1.0;
            r.Vx[s] = EcoMath.Cos(ang) * 60.0; r.Vy[s] = EcoMath.Sin(ang) * 60.0; r.Ang[s] = ang;
            r.Phase[s] = Rand(0.0, 10.0); r.Scale[s] = Rand(0.65, 1.3); r.Seed[s] = Rand(0.0, 100.0); r.WanderA[s] = Rand(0.0, 6.28);
            r.SightMul[s] = Rand(0.8, 1.25); r.Boldness[s] = Rand(0.75, 1.3); r.WanderMul[s] = Rand(0.7, 1.4);
            r.Ring[s] = Math.Sqrt(Rng.Next());
            r.Species[s] = species;
            r.Z[s] = Rng.Next(); r.ZPref[s] = Rng.Next(); r.DarkRoll[s] = Rng.Next();
            r.Depth[s] = 1.0;
            r.Bid[s] = species;
            float czv = (float)(r.Z[s] * TankDepth);
            for (int k = s * K, e = k + K; k < e; k++) r.Cz[k] = czv;
            // initMood
            r.DashT[s] = 0.0; r.Cool[s] = Rand(0.0, 3.0); r.NextDash[s] = Rand(2.0, 9.0);
            r.StalkT[s] = r.Tuck[s] = r.TurnS[s] = r.Puff[s] = r.Alert[s] = r.Cloak[s] = r.Glide[s] = r.Full[s] = r.Gulp[s] = r.Alarm[s] = r.FleeX[s] = r.FleeY[s] = 0.0;
            r.Flap[s] = 1.0;
            r.PulseT[s] = Rand(0.0, 2.0); r.SpinT[s] = 0.0; r.NextSpin[s] = Rand(6.0, 16.0);
            r.StruggleT[s] = r.StruggleT0[s] = 0.0;
            r.Ground[s] = Beh.B[species * BehaviourTable.Stride + BehaviourTable.Amphi] == 2.0 ? 1.0 : 0.0;
            r.SettleT[s] = Rand(2.0, 8.0);
            r.ChaseT[s] = r.IgnoreT[s] = r.TryT[s] = 0.0;
            ResetChain(s);
            Ord[N++] = s;
            huntersDirty = true;
            Emit(EcoEventKind.Born, s, -1);
            if (Hooks != null) Hooks.Spawned(this, s);
            return s;
        }

        /// <summary>One more of a species at a place (z: 0 the surface .. 1 the floor): it fades in. The page's spawnAt.</summary>
        public int Spawn(int species, double x, double y, double z)
        {
            int s = SpawnRandom(species, -1, false);
            var r = R;
            r.X[s] = x; r.Y[s] = y; r.Z[s] = z;
            r.ZPref[s] = BandFrac(species, z);
            float czv = (float)(z * TankDepth);
            for (int k = s * K, e = k + K; k < e; k++) r.Cz[k] = czv;
            r.Fade[s] = 0.0;
            ResetChain(s);
            Events[EventCount - 1].X = (float)x; Events[EventCount - 1].Y = (float)y; Events[EventCount - 1].Z = (float)z;   // its Born event: where it is, not where the draw put it
            return s;
        }

        /// <summary>A depth as a share of the species' own band (bandFrac): ZPref is where in its band it likes to swim.</summary>
        public double BandFrac(int species, double z)
        {
            double z0 = Beh.B[species * BehaviourTable.Stride + BehaviourTable.Z0], z1 = Beh.B[species * BehaviourTable.Stride + BehaviourTable.Z1];
            return EcoMath.Max(0.0, EcoMath.Min(1.0, (z - z0) / EcoMath.Max(1e-3, z1 - z0)));
        }

        /// <summary>Lay the spine straight out behind the head (resetChain).</summary>
        public void ResetChain(int s)
        {
            var r = R;
            double l = BodyLength(s) / (K - 1.0), dx = -EcoMath.Cos(r.Ang[s]), dy = -EcoMath.Sin(r.Ang[s]);
            int o = s * K * 2;
            for (int i = 0; i < K; i++)
            {
                r.Chain[o + i * 2] = (float)(r.X[s] + dx * l * i);
                r.Chain[o + i * 2 + 1] = (float)(r.Y[s] + dy * l * i);
            }
        }

        /// <summary>Fill an empty tank: so many of each species (want[species]), each near one of its kind more often than not. The page's setCount on a new tank.</summary>
        public void Populate(int[] want)
        {
            for (int i = 0; i < Species.Count && i < want.Length; i++)
            {
                for (int have = 0; have < want[i]; have++)
                {
                    int kin = 0;
                    for (int p = 0; p < N; p++) if (R.Species[Ord[p]] == i) kin++;
                    int near = -1;
                    if (kin > 0 && Rng.Next() < 0.7)
                    {
                        int pick = (int)Math.Floor(Rng.Next() * kin);
                        for (int p = 0; p < N; p++) if (R.Species[Ord[p]] == i && pick-- == 0) { near = Ord[p]; break; }
                    }
                    SpawnRandom(i, near, false);
                }
            }
        }

        /// <summary>The creature in slot s dies now, by nobody's mouth (the page's kill): what holds it lets go, and what it holds is free. It leaves the list at the end of the next step.</summary>
        public void Kill(int s)
        {
            var r = R;
            if ((r.Skip[s] & SkipBits.Dead) != 0) return;
            int by = r.CaughtBy[s];
            if (by >= 0) r.Holding[by] = -1;
            r.Skip[s] = (byte)((r.Skip[s] | SkipBits.Dead) & ~SkipBits.Caught);
            r.CaughtBy[s] = -1;
            if (r.Holding[s] != -1) LetGo(s, r.Holding[s]);
            huntersDirty = true;
            Emit(EcoEventKind.Died, s, -1);
        }

        /// <summary>Take the creature in slot s out of the tank now, not to be born again. Not mid-step.</summary>
        public void Despawn(int s)
        {
            if (stepping) throw new InvalidOperationException("Despawn mid-step: queue it and call it between steps");
            var r = R;
            if (r.Id[s] == 0) return;
            if ((r.Skip[s] & SkipBits.Dead) == 0)
            {
                int by = r.CaughtBy[s];
                if (by >= 0) r.Holding[by] = -1;
                if (r.Holding[s] != -1) LetGo(s, r.Holding[s]);
                r.Skip[s] |= SkipBits.Dead;
            }
            r.NoRespawn[s] = 1;
            RemoveDead();
        }

        /// <summary>pred takes hold of prey, as after a bite (the page's grab). False if either is dead, the prey is already held, or the hunter already holds one.</summary>
        public bool Grab(int pred, int prey)
        {
            var r = R;
            if ((r.Skip[pred] & SkipBits.Dead) != 0 || (r.Skip[prey] & SkipBits.Dead) != 0 || (r.Skip[prey] & SkipBits.Caught) != 0 || r.Holding[pred] != -1) return false;
            if (r.Holding[prey] != -1) LetGo(prey, r.Holding[prey]);
            r.CaughtBy[prey] = pred;
            r.Skip[prey] |= SkipBits.Caught;
            r.StruggleT[prey] = r.StruggleT0[prey] = Rand(1.1, 1.8) * EcoMath.Max(0.35, EcoMath.Min(1.4, BodyLength(prey) / EcoMath.Max(1.0, BodyLength(pred)) + 0.3));
            r.Holding[pred] = prey;
            r.Target[pred] = -1;
            huntersDirty = true;
            return true;
        }

        // ---- the step ----

        /// <summary>One step of dt seconds: sense, steer (with bites, struggles and the hunt), move, and upkeep (the dead leave, the pending are born). Events are added to Events.</summary>
        public void Step(double dt)
        {
            stepping = true;
            StepCount++;
            StepDt = dt;
            var c = Config; var r = R;
            Host.Sync(this);
            // phSense
            SimT += dt;
            double bodyPx = c.Size;
            double radius = bodyPx * 1.5 * WorldScale, cell = radius;
            double maxSp = bodyPx * 1.6 * c.Speed, maxF = maxSp * 2.2;
            double margin = EcoMath.Min(140.0, bodyPx * 1.5);
            bool personal = c.Personal;
            if (!personal && plainBid < 0) plainBid = Beh.Add();
            Rules.TankSize = c.Size;
            eat = EatView.Of(r, Species, Rules);
            if (!SenseAll(cell, personal)) { stepping = false; throw new InvalidOperationException("Forge.Sim.World: a creature's position is not a number, or the creatures are spread too far for the grid"); }
            for (int i = 0; i < Pressure.Length; i++) if (Pressure[i] > 0.0) Pressure[i] = EcoMath.Max(0.0, Pressure[i] - dt * 0.12);
            nHunters = 0;
            if (personal) for (int p = 0; p < N; p++) { int s = Ord[p]; if (Species.Pred[r.Species[s]] != 0) hunters[nHunters++] = s; }
            // phSteer
            bool ptrOn = PointerActive && c.Pointer != PointerMode.Ignore;
            tank = new SteerTank
            {
                Dt = dt, BodyPx = bodyPx, R = radius, MaxSp = maxSp, MaxF = maxF, W = c.W, H = c.H, Margin = margin, Personal = personal, Align = c.Align, Coh = c.Coh, Sep = c.Sep, Dz = c.Dz, Size = c.Size, SimT = SimT,
                FlowVortex = c.FlowVortex, Vx0 = double.IsNaN(VortexX) ? c.W / 2.0 : VortexX, Vy0 = double.IsNaN(VortexY) ? c.H / 2.0 : VortexY, VRadius = c.VRadius, Swirl = c.Swirl,
                PtrOn = ptrOn, PtrX = PointerX, PtrY = PointerY, PtrScatter = c.Pointer == PointerMode.Scatter, Lowland = c.Lowland, HostFears = HostFears, Flex = c.Flex, Bank = c.Bank, Td = TankDepth,
            };
            huntersDirty = true;
            SteerAll();
            if (Hooks != null) Hooks.AfterSteer(this, dt);   // the page's flushMeals: meals are told once steering is done
            // phMove
            MoveAll();
            // phUpkeep
            if (Hooks != null) Hooks.Upkeep(this, dt);       // the page's eatCarcasses, applyEvolutions, stepCarcasses
            RemoveDead();
            for (int p = 0; p < NPending; p++) PendingT[p] -= dt;
            int born = 0;
            for (int p = 0; p < NPending; p++) if (PendingT[p] <= 0.0) born++;
            if (born > 0)
            {
                // the due are born in the order they were waiting; the rest keep their order
                int keep = 0, n0 = NPending;
                for (int p = 0; p < n0; p++)
                {
                    if (PendingT[p] <= 0.0) { BornRoom(); bornScratch[nBornScratch++] = PendingSpecies[p]; }
                    else { PendingSpecies[keep] = PendingSpecies[p]; PendingT[keep] = PendingT[p]; keep++; }
                }
                NPending = keep;
                for (int k = 0; k < nBornScratch; k++) SpawnRandom(bornScratch[k], -1, true);
                nBornScratch = 0;
            }
            stepping = false;
        }

        /// <summary>One more waiting to be born: a species, and the seconds until it swims in from the edge (the page's pending.push).</summary>
        public void AddPending(int species, double seconds)
        {
            if (NPending == PendingT.Length) { Array.Resize(ref PendingT, NPending * 2); Array.Resize(ref PendingSpecies, NPending * 2); }
            PendingSpecies[NPending] = species;
            PendingT[NPending++] = seconds;
        }

        int[] bornScratch = new int[16]; int nBornScratch;
        void BornRoom() { if (nBornScratch == bornScratch.Length) Array.Resize(ref bornScratch, nBornScratch * 2); }

        /// <summary>The neighbour grid over the creatures as they stand now (the page's phSense without the clock): for a host that searches by the grid before the first step, or after moving creatures between steps. Not mid-step.</summary>
        public bool SenseNow()
        {
            if (stepping) throw new InvalidOperationException("SenseNow mid-step");
            Reserve(N);
            return SenseAll(Config.Size * 1.5 * WorldScale, Config.Personal);
        }

        /// <summary>world.rs sense: the neighbour grid over the list, the density count, and those spinning now.</summary>
        bool SenseAll(double cell, bool density)
        {
            var r = R; var g = Grid;
            gridN = 0;
            g.Reserve(N);
            for (int i = 0; i < N; i++)
            {
                int s = Ord[i];
                g.X[i] = r.X[s]; g.Y[i] = r.Y[s]; g.Sp[i] = r.Species[s]; g.Skip[i] = r.Skip[s];
            }
            if (!g.Build(N, cell)) return false;
            if (density) g.CountDensity();
            nSpin = 0;
            if (density) for (int i = 0; i < N; i++) { int s = Ord[i]; if (r.SpinT[s] > 0.0) spin[nSpin++] = s; }
            gridN = N;
            return true;
        }

        /// <summary>The page's hunterCache: each hunter's place, kind and reach, and what weighing reads of it, as it stands now.</summary>
        void NoteHunters()
        {
            huntersDirty = false;
            var r = R; var e = Fear; var beh = Beh.B;
            int n = nHunters;
            e.Reserve(n);
            for (int k = 0; k < n; k++)
            {
                int h = hunters[k];
                int b = r.Bid[h] * BehaviourTable.Stride;
                double hl = BodyLen(h);
                double sting = beh[b + BehaviourTable.Sting], lure = beh[b + BehaviourTable.Lure];
                int ch = h * K * 2;
                byte kind; double a, bb;
                if (EcoMath.Truthy(sting))
                {
                    // it stings along its body: the furthest its body reaches from its head, plus the sting
                    double ext = 0.0;
                    for (int q = 0; q < K; q += 3) ext = EcoMath.Max(ext, EcoMath.Hypot(r.X[h] - (double)r.Chain[ch + q * 2], r.Y[h] - (double)r.Chain[ch + q * 2 + 1]));
                    kind = Fear.Stings; a = hl * 0.12 * sting + ext; bb = 0.0;
                }
                else if (EcoMath.Truthy(lure)) { kind = Fear.Lures; a = lure * hl; bb = hl * 0.35; }
                else { kind = Fear.Chases; a = 0.0; bb = 0.0; }
                e.X[k] = r.X[h]; e.Y[k] = r.Y[h]; e.Kind[k] = kind; e.A[k] = a; e.B[k] = bb;
                e.Sp[k] = r.Species[h]; e.Hl[k] = hl; e.Sting[k] = EcoMath.Truthy(sting) ? sting : 0.0; e.Lure[k] = EcoMath.Truthy(lure) ? lure : 0.0;
                e.Ang[k] = r.Ang[h]; e.DashT[k] = r.DashT[h]; e.Alert[k] = r.Alert[h]; e.Cloak[k] = r.Cloak[h];
                e.Mimic[k] = (byte)((r.Cf[h] & CreatureFlags.Mimic) != 0 ? 1 : 0);
                for (int q = 0, o = k * Fear.BodyStride; q < K; q += 3, o += 2) { e.Body[o] = r.Chain[ch + q * 2]; e.Body[o + 1] = r.Chain[ch + q * 2 + 1]; }
                r.Hk[h] = k;
                e.Hs[k] = h;
            }
            e.Build(n, 3.0 * tank.R);
        }

        /// <summary>The dead leave the list (phUpkeep): each is put down to be born again unless it is not to be, its slot is free at once, and nothing points at it any more.</summary>
        void RemoveDead()
        {
            var r = R;
            bool any = false;
            for (int p = 0; p < N; p++) if ((r.Skip[Ord[p]] & SkipBits.Dead) != 0) { any = true; break; }
            if (!any) return;
            int k = 0, n0 = N;
            for (int p = 0; p < n0; p++)
            {
                int s = Ord[p];
                if ((r.Skip[s] & SkipBits.Dead) == 0) { Ord[k++] = s; continue; }
                int sp = r.Species[s];
                if (Config.Respawn && r.NoRespawn[s] == 0)
                {
                    if (NPending == PendingT.Length) { Array.Resize(ref PendingT, NPending * 2); Array.Resize(ref PendingSpecies, NPending * 2); }
                    PendingSpecies[NPending] = sp;
                    PendingT[NPending++] = Rand(4.0, 10.0) * (1.0 + EcoMath.Min(2.5, Pressure[sp] * 0.5));
                }
                Emit(EcoEventKind.Removed, s, -1);
                if (nFree == free.Length) Array.Resize(ref free, nFree * 2);
                free[nFree++] = s;
            }
            N = k;
            // whoever was hunting, ignoring, holding or held by one that left has nothing there now (in the browser it held a dead object, and dropped it on its next turn)
            for (int p = 0; p < N; p++)
            {
                int s = Ord[p], v;
                v = r.Target[s]; if (v >= 0 && (r.Skip[v] & SkipBits.Dead) != 0) { r.Target[s] = -1; r.LsT[s] = double.NaN; }
                v = r.Ignore[s]; if (v >= 0 && (r.Skip[v] & SkipBits.Dead) != 0) r.Ignore[s] = -1;
                v = r.CaughtBy[s]; if (v >= 0 && (r.Skip[v] & SkipBits.Dead) != 0) r.CaughtBy[s] = -1;
                v = r.Holding[s]; if (v >= 0 && (r.Skip[v] & SkipBits.Dead) != 0) r.Holding[s] = -1;
            }
            for (int q = nFree - (n0 - N); q < nFree; q++) r.Id[free[q]] = 0;
            huntersDirty = true;
        }
    }
}
