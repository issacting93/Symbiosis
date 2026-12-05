// What the simulation still asks of whoever owns the rest of the game, mid-step. In the web build these are the calls
// the Rust engine makes back into the page (world.rs `Host`, ffi.rs PageHost): things that need objects the engine does
// not hold. Here they are one small interface, and NoHost answers every one of them the way a tank with nothing else
// in it would.
//
// Every creature is named by its slot. A host may read and write the rows (World.R) while it answers; the simulation
// reads every number afresh afterwards. It must not add or remove creatures mid-step: queue that and do it between steps.

namespace Forge.Sim
{
    public interface IHost
    {
        /// <summary>Once at the start of each step (the page's sync): write what only the host knows of each creature into its row. CreatureRows.Cf (hunter, guest, a hand on it, the Maw's), SteerX / SteerY, Bid (a behaviour of its own), EscMul, ZGoalHost, and, when the rules are a diet's (EatRules.ModeDiet), Kind, Weight, Jaw, Tier and Flags.</summary>
        void Sync(World world);

        /// <summary>Is the creature in slot o food for the one in slot f. Asked only when World.Rules.Mode is EatRules.ModeAsk (rules the simulation does not know).</summary>
        bool Edible(World world, int f, int o);

        /// <summary>Do the bite of f on o; returns whether f now bites anything in reach. Asked when World.CatchMode is 0, when either is the Maw's (CreatureFlags.Maw), or when o holds something the simulation does not (Holding == -2).</summary>
        bool Bite(World world, int f, int o);

        /// <summary>Does the creature in slot f fear the hunter in slot hunter, though its species is not one f's species flees. Asked only when World.HostFears is set and the rules cannot say (they can when Rules has EatRules.Fears in ModeDiet).</summary>
        bool Fears(World world, int f, int hunter);

        /// <summary>Does the hunter in slot hunter pass for one of f's kind (then f does not run from it). Asked only of hunters with CreatureFlags.Mimic.</summary>
        bool Mimics(World world, int f, int hunter);

        /// <summary>Where the target of the creature in slot f is, when it is something the simulation does not hold (Target == -2: the Maw, a walker, a thing of the host's). False: it has none any more.</summary>
        bool Target(World world, int f, out double x, out double y, out double z);

        /// <summary>Riding along with a host creature (ecology-sim.js steerHostBlock): add to the force on f, and set its ZGoalHost. Asked of species with SpeciesTable.Hosts.</summary>
        void Ride(World world, int f, ref double fx, ref double fy);

        /// <summary>Individuals whose light draws the smallest prey (ecology-sim.js steerLurers): add to the force on f. Asked only when World.HasLurers is set.</summary>
        void Lurers(World world, int f, ref double fx, ref double fy);

        /// <summary>The creature in slot f is held by something the simulation does not carry it for: the Maw's jaw (its holder has CreatureFlags.Maw), a holder that has died, or none it holds (CaughtBy &lt; 0). The host moves it and ends its struggle.</summary>
        void Struggle(World world, int f);

        /// <summary>The creature in slot f holds a catch the simulation does not hold (Holding == -2). True: it lets go and steers as usual.</summary>
        bool Hold(World world, int f);

        /// <summary>The struggle of the creature in slot f ends (it twists free, or is eaten) and the simulation is not the one to end it: World.CatchMode is 0, or it holds something the simulation does not.</summary>
        void CatchEnd(World world, int f, bool escaped);
    }

    /// <summary>The points of a step where the page told a host's rules what happened (ecology-sim.js hooks.onMeal through flushMeals, phUpkeep, hooks.onSpawn). World.Hooks; Forge.Sim.Diet.DietHost is one. Each may read and write rows, draw from World.Rng (the draws are part of the seed's replay) and add behaviour rows; none may add or remove creatures.</summary>
    public interface IStepHooks
    {
        /// <summary>Steering is done and nothing has moved yet: this step's bites, meals and stings are in World.Events (those whose Step is World.StepCount).</summary>
        void AfterSteer(World world, double dt);
        /// <summary>Movement is done; the dead are still in the list and are about to leave it, the due are about to be born. A creature marked dead here (CreatureRows.Skip) leaves with the rest; one added to World.PendingSpecies is born when its time comes.</summary>
        void Upkeep(World world, double dt);
        /// <summary>A creature has just been made in slot s (it is the last of the list): a spawn, a birth, or the tank being filled.</summary>
        void Spawned(World world, int s);
    }

    /// <summary>A tank with nothing else in it: no rules of its own, no Maw, no riders, no lures.</summary>
    public class NoHost : IHost
    {
        public static readonly NoHost Instance = new NoHost();

        public virtual void Sync(World world) { }
        public virtual bool Edible(World world, int f, int o) { return false; }
        public virtual bool Bite(World world, int f, int o) { return false; }
        public virtual bool Fears(World world, int f, int hunter) { return false; }
        public virtual bool Mimics(World world, int f, int hunter) { return false; }
        public virtual bool Target(World world, int f, out double x, out double y, out double z) { x = y = z = 0.0; return false; }
        public virtual void Ride(World world, int f, ref double fx, ref double fy) { }
        public virtual void Lurers(World world, int f, ref double fx, ref double fy) { }
        /// <summary>The page's stepStruggle for a creature whose holder is gone: it dies (finishCatch with no hunter). One in the Maw's jaw is left as it is.</summary>
        public virtual void Struggle(World world, int f)
        {
            int h = world.R.CaughtBy[f];
            if (h < 0 || (world.R.Skip[h] & SkipBits.Dead) != 0) world.Kill(f);
        }
        public virtual bool Hold(World world, int f) { return true; }
        public virtual void CatchEnd(World world, int f, bool escaped) { }
    }
}
