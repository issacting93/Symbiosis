// Forge.Maw.Logic: what the Maw asks of the place it hunts in. On the web this is the tank (maw.sim.fish, EcologySim.grab / kill, the diet's
// and the web's rules); here it is one small interface over creatures named by a number, so it binds to Forge.Sim's rows (a slot) as easily
// as to a list of dummies. Every point is in walker space: the body's own units, y up.
using Forge.Motion;

namespace Forge.Maw
{
    /// <summary>What became of a bite (ecology-maw.js swallow).</summary>
    public enum MawGrab : byte
    {
        /// <summary>It would not go down (the web's onCatch === false: stung). The lunge ends as a miss.</summary>
        Refused = 0,
        /// <summary>It is held in the jaw and struggles (EcologySim.grab). The field counts MawRules.Struggle seconds with no chance to twist
        /// free, then kills it and calls Maw.Ate; until then HeldByMaw is true and the Maw carries it (Move).</summary>
        Held = 1,
        /// <summary>Eaten at once: the field has killed it. The Maw chews.</summary>
        Swallowed = 2,
    }

    public interface IMawField
    {
        /// <summary>How many creatures there may be: every index below this is asked about.</summary>
        int Count { get; }
        bool Alive(int i);
        /// <summary>Held in a jaw, the Maw's or another's (the web's o.caught).</summary>
        bool Held(int i);
        bool HeldByMaw(int i);
        /// <summary>The field's own rules: is it something the Maw eats (the web, the diet). Whether it fits the mouth is the Maw's to say.</summary>
        bool Food(int i);
        /// <summary>One of the floor crew: a walker. It is not led (its velocity is not read), and it is held by its middle.</summary>
        bool Walker(int i);
        /// <summary>Its length (EcologySim.bodyLen), in walker units.</summary>
        double Length(int i);
        /// <summary>Its body as points, head first (a swimmer's chain, a walker's chunks).</summary>
        int Points(int i);
        V3 Point(int i, int k);
        /// <summary>Its velocity along the ground, walker units a second.</summary>
        void Velocity(int i, out double vx, out double vz);
        /// <summary>A lunge is thrown at it with this charge: does it get out of it (RULES.prey: a dodge, a school, plates). True: the head goes where it was.</summary>
        bool Evades(int i, double charge);
        /// <summary>The jaw closes on it.</summary>
        MawGrab Grab(int i);
        /// <summary>It dies with no meal (the web's safety when a struggle overruns).</summary>
        void Kill(int i);
        /// <summary>Carried by the jaw: every point of it moves by this much.</summary>
        void Move(int i, double dx, double dy, double dz);
    }
}
