// Forge.Maw.Logic: the Maw's numbers, as packages/maw/ecology-maw.js has them (RULES, HEAVY, TORSO, EYE). Nothing here is tuned for Unity:
// the tests read the same numbers out of the web source and compare.
namespace Forge.Maw
{
    /// <summary>ecology-maw.js RULES: the walk under the hand, the lunge, the neck.</summary>
    public static class MawRules
    {
        // RULES.walk
        public const double WalkAhead = 8, WalkSpeed = 2.2, WalkTop = 0.68, WalkTurn = 14, WalkFace = 0.15, WalkTail = 0.45, WalkBrake = 3.5, WalkHand0 = 1, WalkHand1 = 0.6, WalkGrip = 0.7;
        /// <summary>What its mouth is worth in the food web, and the share of its top speed under which nothing runs from it.</summary>
        public const double Jaw = 0.35, Quiet = 0.7;
        // the lunge: seconds to coil to full; the least charge that strikes; how far the neck throws the head, in neck lengths, at no charge
        // and added at full charge; seconds out, held out, and drawn back
        public const double Coil = 0.85, MinCharge = 0.16, Strike0 = 1.7, Strike1 = 1.7, Out = 0.13, Hold = 0.12, Back = 0.3;
        /// <summary>The cone in front that a strike looks in (radians either side of the aim), and how much easier up is than along.</summary>
        public const double Cone = 1.0, Rise = 1.9;
        /// <summary>Seconds ahead a swimmer is led; the struggle of a catch in the jaw, seconds.</summary>
        public const double Lead = 0.2, Struggle = 1.0;
        /// <summary>The lock's score: the weight of the angle off the aim, the head start of the one already locked; the wider ring of the locked one (a share of the jaw); the hit-stop, seconds.</summary>
        public const double AngW = 0.8, Stick = 0.3, Assist = 0.6, Stop = 0.09;
        /// <summary>Seconds after the head is back before it walks again; the mouth takes prey up to gate times its width.</summary>
        public const double Miss = 0.5, Gate = 1.6;
        /// <summary>The lunge's cooldown: EcologyDiet.RULES.dash.cool (2.5 too when no diet is loaded).</summary>
        public const double Cool = 2.5;
        // RULES.neck
        public const double NeckRear = 0.38, NeckCoilRear = 0.3, NeckFlex = 0, NeckSway = 0.13, NeckSwayHz = 0.45, NeckWhip = 0.14;
        // RULES.level: meals to the first level, and more each level after
        public const int LevelBase = 2, LevelGrow = 1;
        /// <summary>Walker units per design unit at the smallest size (U0), and the mouth's radius in design units (Rmax).</summary>
        public const double U0 = 0.0165, Rmax0 = 50;
        /// <summary>The circle each point of a prey's body counts as for the hit: this share of its length, and never less than the least.</summary>
        public const double PreyRadius = 0.15, PreyRadiusMin = 0.12;
        /// <summary>Its top speed from its legs' length (before HEAVY.legs): SpeedK x Lm ^ SpeedPow; and the cadence of its def.</summary>
        public const double SpeedK = 2.6, SpeedPow = 0.6, DefCadence = 2;
        /// <summary>The time scale while a hit stops time (the page's clock.scale).</summary>
        public const double StopScale = 0.06;
    }

    /// <summary>ecology-maw.js HEAVY: how a big predator walks.</summary>
    public static class MawHeavy
    {
        public const double Legs = 1.3, RunAt = 1.2, Reach = 1.9, RunLift = 0.24, Stride = 2.0, Lift = 1.5, Height = 1.06, Cadence = 0.55, Accel = 16, Brake = 9,
            Surge = 0.55, SurgeDecay = 9, Kick = 0.3, Dip = 1.1, Shift = 0.45, Breathe = 0.12;
    }

    /// <summary>ecology-maw.js TORSO: the three pushes on the body behind the neck.</summary>
    public static class MawTorso
    {
        public const double Go = 14, Line = 420, LineD = 30, Face = 60, FaceD = 9, Loose = 0.1, Wave = 10, Per = 3.2, Bend = 0.04, Curl = 0.3, TurnTo = 1.5;
    }

    /// <summary>ecology-maw.js EYE: the one glowing mark on the head, as a share of the head's half-width.</summary>
    public static class MawEye
    {
        public const double R = 0.15, Fwd = 0.25;
    }
}
