// How the diet plugs into the tank: the World's host (IHost) and the hooks of its step (IStepHooks), as
// ecology-diet.js plugs into ecology-sim.js through sim.hooks and hooks.dataOf.
//
//   Sync       once a step: the switches into World.Rules (EatRules.ModeDiet: the tank answers who is food and who
//              is feared from the rows itself), and each creature's Kind, Weight, Jaw, Tier and Flags (dataOf.row)
//   AfterSteer the step's stings and meals, told once steering is done (drainEvents, flushMeals)
//   Upkeep     carcasses and evolutions (the page's phUpkeep)
//   Spawned    a record for the newborn (hooks.onSpawn)
//   Lurers     an individual's lure draws the smallest things (steerLurers over hooks.lurers)
//
// A chain: whatever the diet does not answer goes to Inner (the Maw's host, a player's; NoHost by default), and Inner
// is synced first, so the diet's columns are written over what Inner knows of each creature (its Cf flags: guest,
// the Maw's, a hunter). If Inner is an IStepHooks it hears the same three hooks after the diet.

namespace Forge.Sim.Diet
{
    public sealed class DietHost : IHost, IStepHooks
    {
        public readonly DietLayer Diet;
        /// <summary>The host behind the diet: asked everything the diet does not answer.</summary>
        public IHost Inner = NoHost.Instance;
        /// <summary>Inner has lures of its own to be asked about (World.HasLurers is the diet's lurers or this).</summary>
        public bool InnerHasLurers;
        int evAt;

        internal DietHost(DietLayer diet) { Diet = diet; }

        /// <summary>The diet's switches as the tank reads them (dataOf.io, and what sync does beside it).</summary>
        public void WriteRules(World w)
        {
            var d = Diet;
            w.Rules.Packed = EatRules.PackDiet(d.On, d.BodyWeb, d.FearMine, true);
            w.Rules.Wisp = d.Data.Wisp;
            w.Rules.Web = d.Rules.Web;
            w.CatchMode = 2;
            w.HostFears = true;
        }

        public void Sync(World w)
        {
            Inner.Sync(w);
            var d = Diet; var r = w.R;
            d.Reserve(r.Capacity);
            WriteRules(w);
            int hs = d.HunterSlot;
            if (hs >= 0) r.Cf[hs] |= CreatureFlags.Hunter;
            d.WriteSteer();
            for (int p = 0; p < w.N; p++) d.WriteRow(w.Ord[p]);
            w.HasLurers = InnerHasLurers || d.LurerCount > 0;
            evAt = w.EventCount;
        }

        public void AfterSteer(World w, double dt)
        {
            var d = Diet;
            int n = w.EventCount, a = evAt <= n ? evAt : 0;
            // stings are told as they are heard, meals once all is heard: every sting of the step, then every meal, each in order
            for (int k = a; k < n; k++) { var e = w.Events[k]; if (e.Step == w.StepCount && e.Kind == EcoEventKind.Sting) d.Stung(e.A, e.B); }
            for (int k = a; k < n; k++)
            {
                var e = w.Events[k];
                if (e.Step != w.StepCount) continue;
                if (e.Kind == EcoEventKind.Swallow) d.Meal(e.A, e.B);
                else if (e.Kind == EcoEventKind.Eaten) d.Meal(e.B, e.A);
            }
            var h = Inner as IStepHooks; if (h != null) h.AfterSteer(w, dt);
        }

        public void Upkeep(World w, double dt)
        {
            Diet.TankUpkeep(dt);
            var h = Inner as IStepHooks; if (h != null) h.Upkeep(w, dt);
        }

        public void Spawned(World w, int s)
        {
            Diet.Spawned(s);
            var h = Inner as IStepHooks; if (h != null) h.Spawned(w, s);
        }

        public void Lurers(World w, int f, ref double fx, ref double fy)
        {
            var d = Diet; var r = w.R;
            int n = d.LurerCount;
            if (n > 0)
            {
                double bl = w.BodyLength(f), maxF = w.MaxForce;
                for (int li = 0; li < n; li++)
                {
                    int h = d.LurerAt(li);
                    if (h == f || (r.Skip[h] & SkipBits.Dead) != 0 || r.Species[h] == r.Species[f]) continue;
                    double hl = w.BodyLength(h);
                    if (bl > hl * 0.6) continue;
                    double lx = r.X[h] + EcoMath.Cos(r.Ang[h]) * hl * 0.35, ly = r.Y[h] + EcoMath.Sin(r.Ang[h]) * hl * 0.35;
                    double ld = EcoMath.Or(EcoMath.HypotJs(lx - r.X[f], ly - r.Y[f]), 1.0), lr = 3.5 * hl;
                    if (ld < lr) { double k = 1.0 - ld / lr; fx += (lx - r.X[f]) / ld * maxF * 0.7 * k; fy += (ly - r.Y[f]) / ld * maxF * 0.7 * k; }
                }
            }
            if (InnerHasLurers) Inner.Lurers(w, f, ref fx, ref fy);
        }

        // the rest is Inner's
        public bool Edible(World w, int f, int o) { return Inner.Edible(w, f, o); }
        public bool Bite(World w, int f, int o) { return Inner.Bite(w, f, o); }
        public bool Fears(World w, int f, int hunter) { return Inner.Fears(w, f, hunter); }
        public bool Mimics(World w, int f, int hunter) { return Inner.Mimics(w, f, hunter); }
        public bool Target(World w, int f, out double x, out double y, out double z) { return Inner.Target(w, f, out x, out y, out z); }
        /// <summary>The diet's host answers IHost.Ride itself, as the page did (ecology-sim.js steerHostBlock: a leech keeps beside its host). Off: Inner is asked.</summary>
        public bool Rides = true;
        public void Ride(World w, int f, ref double fx, ref double fy) { if (Rides) Diet.Ride(f, ref fx, ref fy); else Inner.Ride(w, f, ref fx, ref fy); }
        public void Struggle(World w, int f) { Inner.Struggle(w, f); }
        public bool Hold(World w, int f) { return Inner.Hold(w, f); }
        public void CatchEnd(World w, int f, bool escaped) { Inner.CatchEnd(w, f, escaped); }
    }

    public sealed partial class DietLayer
    {
        /// <summary>The creature's body as the web weighs it (bodyOf), from its record as it is now: its length is LenOf where a real body stands for it, else its drawn length (scale x its species' length, so it follows its tier).</summary>
        public Body BodyOf(int s)
        {
            var r = W.R; int sp = r.Species[s]; var B = W.Beh.B; int o = r.Bid[s] * BehaviourTable.Stride;
            bool has = Has[s] != 0;
            double len = !double.IsNaN(LenOf[s]) ? LenOf[s] : r.Scale[s] * W.Species.Length[sp];
            var b = Body.Of((r.Cf[s] & CreatureFlags.Maw) != 0 ? -1 : sp, len);
            b.Plate = has && HasTrait(s, Data.Plate); b.Claw = has && Frame[s] == Data.Claw; b.Jaw = JawOf[s];
            b.Sieve = EcoMath.Truthy(B[o + BehaviourTable.Graze]) || EcoMath.Truthy(B[o + BehaviourTable.SpinCatch]) || EcoMath.Truthy(JawOf[s]);
            b.Schools = B[o + BehaviourTable.School] >= 0.9;
            b.Hunts = Data.Preyer[sp] || (r.Cf[s] & CreatureFlags.Hunter) != 0 || IsMine(s);
            b.Medium = (r.Cf[s] & CreatureFlags.Maw) != 0 ? Medium.Ground : Medium.Water;
            return b;
        }

        /// <summary>Is o food for f by their bodies alone (webEats).</summary>
        public bool WebEats(int f, int o)
        {
            if (!BodyWeb) return false;
            var a = BodyOf(f); var b = BodyOf(o);
            return Web.Eats(a, b, Rules.Web);
        }

        /// <summary>What the one played by hand may eat: its body decides, and the diet's own conditions; with the web off, the old measure (mineEats).</summary>
        public bool MineEats(int f, int o)
        {
            if (Guest(o) || Has[o] == 0) return false;
            if (!BodyWeb && W.R.Species[o] == W.R.Species[f]) return false;
            if (!BodyWeb) return CanEat(f, o) && W.BodyLength(o) <= W.BodyLength(f) * 2.6;
            return WebEats(f, o) && CanEat(f, o, true);
        }

        /// <summary>The columns the tank's eating rules read of the creature in slot s (ecology-diet.js dataOf.row): CreatureRows.Kind, Weight, Jaw, Tier, Flags.</summary>
        public void WriteRow(int s)
        {
            var r = W.R; int sp = r.Species[s]; var B = W.Beh.B; int o = r.Bid[s] * BehaviourTable.Stride;
            bool has = Has[s] != 0; uint cf = r.Cf[s];
            bool graze = EcoMath.Truthy(B[o + BehaviourTable.Graze]) || EcoMath.Truthy(B[o + BehaviourTable.SpinCatch]), school = B[o + BehaviourTable.School] >= 0.9;
            bool plate = has && HasTrait(s, Data.Plate), claw = has && Frame[s] == Data.Claw;
            double jaw = JawOf[s];
            r.Kind[s] = (cf & CreatureFlags.Maw) != 0 ? -1 : sp;
            if (BodyWeb)
            {
                double len = !double.IsNaN(LenOf[s]) ? LenOf[s] : r.Scale[s] * W.Species.Length[sp];
                r.Weight[s] = len * len * len; r.Jaw[s] = jaw;
            }
            else { r.Weight[s] = 0.0; r.Jaw[s] = 0.0; }
            r.Tier[s] = has ? Tier[s] : 0;
            uint fl = (has ? EatFlags.Diet : 0u) | ((cf & CreatureFlags.Guest) != 0 ? EatFlags.Guest : 0u) | (IsMine(s) ? EatFlags.Mine : 0u)
                | (Data.Preyer[sp] || (cf & CreatureFlags.Hunter) != 0 ? EatFlags.Hunts : 0u)
                | (has && HasTrait(s, Data.Cloak) ? EatFlags.Cloak : 0u) | (has && HasTrait(s, Data.Harpoon) ? EatFlags.Harpoon : 0u)
                | (has && Frame[s] == Data.Leg && NativeFrame[s] != Data.Leg ? EatFlags.Leg : 0u)
                | (graze ? EatFlags.Graze : 0u) | (school ? EatFlags.School : 0u) | (has && HasTrait(s, Data.Sting) ? EatFlags.Sting : 0u);
            if (BodyWeb) fl |= (plate ? EatFlags.BodyPlate : 0u) | (claw ? EatFlags.BodyClaw : 0u) | (graze || EcoMath.Truthy(jaw) ? EatFlags.BodySieve : 0u) | (school ? EatFlags.BodySchools : 0u);
            r.Flags[s] = fl;
        }

        // the tank says o, which stings, was bitten by f (dataOf.stung)
        internal void Stung(int f, int o) { Note(DietEventKind.Sting, o, 0, f); }
    }
}
