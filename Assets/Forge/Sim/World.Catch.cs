// The bite and the end of a struggle, done in the rows, and what happened for the caller to hear after the step.
// Ported from games/the-maw/engine/src/eat.rs `bite` and `catch_end` (ecology-sim.js nbHost.bite, biteDo, breakFree,
// finishCatch) and its events, with the bookkeeping the page's drainEvents did on hearing them (meals, the tally,
// the pressure on a species that is being eaten).

using System;

namespace Forge.Sim
{
    /// <summary>What happened (eat.rs EV_*, by the same numbers; 6 and up are this port's own).</summary>
    public enum EcoEventKind : byte
    {
        None = 0,
        /// <summary>A grazer or spinner swallowed B whole: B is dead. (A: the eater.)</summary>
        Swallow = 1,
        /// <summary>A bit B and took hold of it: B struggles in A's mouth until it twists free (Escape) or is eaten (Eaten).</summary>
        Catch = 2,
        /// <summary>A bit B and was stung: the bite failed, and A leaves B be a while.</summary>
        Sting = 3,
        /// <summary>A twisted free of B.</summary>
        Escape = 4,
        /// <summary>A was eaten at the end of its struggle: A is dead. (B: the eater.)</summary>
        Eaten = 5,
        /// <summary>A died by the caller's hand (World.Kill), or held by nothing the engine holds. (B: -1.)</summary>
        Died = 6,
        /// <summary>A joined the tank (a spawn or a birth).</summary>
        Born = 7,
        /// <summary>A left the tank: its slot is free and may be used again. (Sent after its death, or on Despawn.)</summary>
        Removed = 8,
    }

    /// <summary>One thing that happened. Slots may have been freed and used again by the time it is read: go by the ids.</summary>
    public struct EcoEvent
    {
        public EcoEventKind Kind;
        /// <summary>World.StepCount when it happened.</summary>
        public int Step;
        /// <summary>The creatures' slots at the time (B: -1 none).</summary>
        public int A, B;
        public uint AId, BId;
        public int ASpecies, BSpecies;
        /// <summary>Where A was.</summary>
        public float X, Y, Z;

        /// <summary>The creature that died of it (its id), or 0.</summary>
        public uint Dead => Kind == EcoEventKind.Swallow ? BId : Kind == EcoEventKind.Eaten || Kind == EcoEventKind.Died ? AId : 0u;
        /// <summary>The creature that ate (its id), or 0.</summary>
        public uint Eater => Kind == EcoEventKind.Swallow ? AId : Kind == EcoEventKind.Eaten ? BId : 0u;
    }

    public sealed partial class World
    {
        /// <summary>What happened, oldest first: Events[0 .. EventCount]. It is added to until the caller clears it (ClearEvents).</summary>
        public EcoEvent[] Events = new EcoEvent[256];
        public int EventCount;

        public void ClearEvents() { EventCount = 0; }

        void Emit(EcoEventKind kind, int a, int b)
        {
            if (EventCount == Events.Length) Array.Resize(ref Events, EventCount * 2);   // only when the caller has not cleared them for a long while
            var r = R;
            Events[EventCount++] = new EcoEvent
            {
                Kind = kind, Step = StepCount, A = a, B = b, AId = r.Id[a], BId = b >= 0 ? r.Id[b] : 0u,
                ASpecies = r.Species[a], BSpecies = b >= 0 ? r.Species[b] : -1, X = (float)r.X[a], Y = (float)r.Y[a], Z = (float)r.Z[a],
            };
            // what the page kept on hearing it (ecology-sim.js drainEvents)
            switch (kind)
            {
                case EcoEventKind.Swallow:
                    r.Meals[a]++; Tally[r.Species[a] * 4 + TallyEaten]++; Tally[r.Species[b] * 4 + TallyLost]++;
                    Pressure[r.Species[b]] = EcoMath.Min(6.0, Pressure[r.Species[b]] + 1.0);
                    break;
                case EcoEventKind.Catch: r.Meals[a]++; break;
                case EcoEventKind.Escape: Tally[r.Species[a] * 4 + TallyEscaped]++; break;
                case EcoEventKind.Eaten:
                    Tally[r.Species[b] * 4 + TallyEaten]++; Tally[r.Species[a] * 4 + TallyLost]++;
                    Pressure[r.Species[a]] = EcoMath.Min(6.0, Pressure[r.Species[a]] + 1.0);
                    break;
                case EcoEventKind.Died:
                    Tally[r.Species[a] * 4 + TallyLost]++;
                    Pressure[r.Species[a]] = EcoMath.Min(6.0, Pressure[r.Species[a]] + 1.0);
                    break;
            }
        }

        // what a meal rests it for, against the prey's size (mealRestMul)
        double RestMul(int pred, int prey) { return EcoMath.Max(0.4, EcoMath.Min(2.2, BodyLen(prey) / EcoMath.Max(1.0, BodyLen(pred)) * 1.6 + 0.4)); }

        // what it held lets go: the held one is no longer caught (o.holding.caught = null; o.holding = null)
        void LetGo(int s, int held)
        {
            if (held >= 0)
            {
                R.CaughtBy[held] = -1;
                R.Skip[held] = (byte)(R.Skip[held] & ~SkipBits.Caught);
            }
            R.Holding[s] = -1;
        }

        /// <summary>The bite of the creature in slot f on the one in slot o (at place j in the list): whether f now bites anything in reach. It is the host's to do (IHost.Bite) when the rules are not the engine's, for the Maw, and for a catch that holds something the engine does not.</summary>
        bool Bite(int f, int o, int j)
        {
            var r = R;
            int mode = CatchMode;
            if (mode == 0) return Host.Bite(this, f, o);
            uint cf = r.Cf[f];
            if ((cf & CreatureFlags.Maw) != 0 || (r.Cf[o] & CreatureFlags.Maw) != 0) return Host.Bite(this, f, o);
            int held = r.Holding[o];
            if (held == -2) return Host.Bite(this, f, o);
            int bid = r.Bid[f];
            if (bid < 0 || bid >= Beh.Count) return Host.Bite(this, f, o);
            var beh = Beh.B; int b = bid * BehaviourTable.Stride;
            bool grazes = EcoMath.Truthy(beh[b + BehaviourTable.Graze]) || EcoMath.Truthy(beh[b + BehaviourTable.SpinCatch]);
            // confusion: a dense school is hard to pick from
            double dens = j < Grid.Density.Length ? (double)Grid.Density[j] : 0.0;
            double confusion = EcoMath.Min(0.7, dens * 0.05);
            if (confusion > 0.0 && Rng.Next() < confusion) return BitesAny(f, b, cf, grazes);
            // biteDo
            huntersDirty = true;
            if (grazes)
            {
                r.Skip[o] |= SkipBits.Dead;
                r.Full[f] = beh[b + BehaviourTable.Rest] * RestMul(f, o);
                r.DashT[f] = 0.0;
                r.Gulp[f] = 1.0;
                r.Target[f] = -1;
                if (held >= 0) LetGo(o, held);
                Emit(EcoEventKind.Swallow, f, o);
            }
            else if (mode == 2 && Rules.DietOn && (r.Flags[o] & (EatFlags.Diet | EatFlags.Sting)) == (EatFlags.Diet | EatFlags.Sting))
            {
                // the diet's onCatch: a stinging prey makes the bite fail, and the hunter leaves it be a while
                r.Full[f] = EcoMath.Max(r.Full[f], 2.0);
                r.Ignore[f] = o;
                r.IgnoreT[f] = 4.0;
                r.Alarm[o] = 1.0;
                Emit(EcoEventKind.Sting, f, o);
                r.Target[f] = -1;
                r.DashT[f] = 0.0;
            }
            else
            {
                r.CaughtBy[o] = f;
                r.Skip[o] |= SkipBits.Caught;
                // struggleDur(o, f)
                double rn = Rng.Next();
                double d = (1.1 + rn * (1.8 - 1.1)) * EcoMath.Max(0.35, EcoMath.Min(1.4, BodyLen(o) / EcoMath.Max(1.0, BodyLen(f)) + 0.3));
                r.StruggleT[o] = d;
                r.StruggleT0[o] = d;
                r.Holding[f] = o;
                r.DashT[f] = 0.0;
                r.Target[f] = -1;
                Emit(EcoEventKind.Catch, f, o);
            }
            return BitesAny(f, b, cf, grazes);
        }

        bool BitesAny(int f, int b, uint cf, bool grazes)
        {
            return grazes || Beh.B[b + BehaviourTable.Dash] == 0.0 || R.DashT[f] > 0.0 || (cf & CreatureFlags.Hunter) != 0;
        }

        /// <summary>The end of the struggle of the creature in slot prey (its holder is one the engine holds, alive, not the Maw: Struggle has seen to that): it twists free or is eaten. False when it is the host's to do.</summary>
        bool CatchEnd(int prey, bool escaped)
        {
            var r = R;
            if (CatchMode == 0) return false;
            int pred = r.CaughtBy[prey];
            if (pred < 0) return false;
            int held = r.Holding[prey];
            if (held == -2) return false;
            huntersDirty = true;
            r.CaughtBy[prey] = -1;
            r.Skip[prey] = (byte)(r.Skip[prey] & ~SkipBits.Caught);
            if (escaped)
            {
                // breakFree
                r.Alarm[prey] = 1.0;
                r.Cool[prey] = 1.5;
                double a = EcoMath.Atan2(r.Y[prey] - r.Y[pred], r.X[prey] - r.X[pred]);
                r.DashT[prey] = 0.7;
                r.DashAng[prey] = a;
                r.FleeX[prey] = EcoMath.Cos(a);
                r.FleeY[prey] = EcoMath.Sin(a);
                r.Holding[pred] = -1;
                r.Cool[pred] = 2.5;
                r.Target[pred] = -1;
                r.Ignore[pred] = prey;
                r.IgnoreT[pred] = 4.0;
                Emit(EcoEventKind.Escape, prey, pred);
            }
            else
            {
                // finishCatch
                r.Skip[prey] |= SkipBits.Dead;
                r.Holding[pred] = -1;
                r.Full[pred] = Beh.B[r.Species[pred] * BehaviourTable.Stride + BehaviourTable.Rest] * RestMul(pred, prey);
                r.Gulp[pred] = 1.0;
                r.Target[pred] = -1;
                if (held >= 0) LetGo(prey, held);
                Emit(EcoEventKind.Eaten, prey, pred);
            }
            return true;
        }
    }
}
