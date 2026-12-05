// Forge.Combat.Logic: what a pattern IS, as data — who carries it, its phases (tell, wind-up, strike, recover) with their
// durations, its reach, the numbers it moves by, what it draws, and the counter. The seventeen of "The Maw: combat patterns"
// (games/the-maw/combat/index.html PATTERNS, RUN, SETUP) are in Patterns/*.cs; every number there is the page's unless it says so.
//
// UNITS. Distances and speeds are in the page's "reference pixels": one is u = u0 x sqrt(Size) tank units, u0 a fiftieth of the
// player's length. Durations are seconds of the PATTERN's clock, which runs at Pace / sqrt(Size) of the tank's: a creature k
// times as long reaches, winds up and turns as the square root of k.
using System;
using System.Collections.Generic;

namespace Forge.Combat
{
    public enum PhaseKind : byte
    {
        /// <summary>Nothing to read yet: closing in, waiting, lying still.</summary>
        Idle,
        /// <summary>It shows what is coming (amber).</summary>
        Tell,
        /// <summary>Committed, not yet landed: the charge of an area attack, a lock that has stopped turning.</summary>
        WindUp,
        /// <summary>It hurts (red).</summary>
        Strike,
        /// <summary>Spent: the opening.</summary>
        Recover,
    }

    public sealed class PhaseDef
    {
        public readonly string Id;
        public readonly PhaseKind Kind;
        /// <summary>Seconds of the pattern's clock; 0: it lasts until something happens.</summary>
        public readonly double Duration;
        public PhaseDef(string id, PhaseKind kind, double duration = 0.0) { Id = id; Kind = kind; Duration = duration; }
    }

    public sealed class PatternDef
    {
        public string Id, Name, SpeciesKey, Who, Counter;
        /// <summary>Its place in the page's row of chips, from 1.</summary>
        public int Number;
        /// <summary>The creature's length in reference pixels at Size 1, and how many of it.</summary>
        public double Size;
        public int Count = 1;
        /// <summary>The rule as the page words it; T writes a duration of the pattern's clock as seconds of the tank's (at the Pace and Size in play).</summary>
        public Func<Func<double, string>, string> Rule;
        public PhaseDef[] Phases = new PhaseDef[0];
        /// <summary>How far the attack reaches, reference pixels (a lane's length, a ring's radius).</summary>
        public double Reach;
        /// <summary>An area attack: stepping into its zone does not hurt, it starts the wind-up; the attack follows.</summary>
        public bool AreaTrigger;
        /// <summary>The numbers it moves by, by name (speeds px/s, turns rad/s, ranges px).</summary>
        public readonly Dictionary<string, double> Num = new Dictionary<string, double>(StringComparer.Ordinal);
        /// <summary>What it draws on the floor, in words.</summary>
        public string[] Marks = new string[0];
        /// <summary>Makes its behaviour. Null: not ported (Needs says what is missing).</summary>
        public Func<PatternBehaviour> Make;
        public string Needs;
        /// <summary>It hangs from the tower (the page's TWR): the session stands the tower in the tank while it plays.</summary>
        public bool NeedsTower;
        /// <summary>It sets plants down (the page's plantAt): whoever shows the fight grows and stands them (CombatFlora).</summary>
        public bool NeedsPlants;
        public bool Ported { get { return Make != null && Needs == null; } }

        public PhaseDef Phase(string id)
        {
            for (int i = 0; i < Phases.Length; i++) if (Phases[i].Id == id) return Phases[i];
            throw new ArgumentException("pattern '" + Id + "' has no phase '" + id + "'");
        }

        public int PhaseIndex(string id)
        {
            for (int i = 0; i < Phases.Length; i++) if (Phases[i].Id == id) return i;
            throw new ArgumentException("pattern '" + Id + "' has no phase '" + id + "'");
        }

        /// <summary>A phase's duration.</summary>
        public double D(string phase) { return Phase(phase).Duration; }

        /// <summary>One of its numbers.</summary>
        public double N(string name)
        {
            double v;
            if (!Num.TryGetValue(name, out v)) throw new ArgumentException("pattern '" + Id + "' has no number '" + name + "'");
            return v;
        }

        public PatternDef With(string name, double v) { Num[name] = v; return this; }
    }

    /// <summary>A pattern's state machine: Setup once when it enters, Tick every tick of the pattern's clock after the tank has moved.</summary>
    public abstract class PatternBehaviour
    {
        /// <summary>The phase it starts in (PatternDef.Phases' ids).</summary>
        public abstract string First { get; }
        /// <summary>It puts its own creatures in (Setup sets PatternRunner.B): the session does not enter one for it. The Pack: five swifts, none of them first.</summary>
        public virtual bool EntersItself { get { return false; } }
        /// <summary>What it has in flight that is not a creature: a slam's rings, an eel's globs.</summary>
        public virtual int InFlight { get { return 0; } }
        /// <summary>The page's SETUP[id]: what it sets down beside (or in place of) its one creature. x, y, ang: where that creature entered.</summary>
        public virtual void Setup(PatternRunner r, double x, double y, double ang) { }
        public abstract void Tick(PatternRunner r, double dt);
        /// <summary>The fight is over or starting again: put back anything it changed outside its creatures.</summary>
        public virtual void End(PatternRunner r) { }
    }

    /// <summary>The seventeen, in the page's order.</summary>
    public static partial class Patterns
    {
        static PatternDef[] all;

        public static PatternDef[] All
        {
            get
            {
                if (all == null)
                {
                    var l = new List<PatternDef>();
                    l.Add(Charge()); l.Add(SpinSweep()); l.Add(SummonAdds()); l.Add(TeleportStrike()); l.Add(Rage()); l.Add(ShockwaveSlam());
                    l.Add(PackCutOff()); l.Add(UnderTheFloor()); l.Add(OrbitAndSpit()); l.Add(FalsePlant()); l.Add(HangingDrop()); l.Add(PlayingDead());
                    l.Add(Gaze()); l.Add(FalsePrey()); l.Add(AlarmChain()); l.Add(Thief()); l.Add(CloakStalk());
                    for (int i = 0; i < l.Count; i++) l[i].Number = i + 1;
                    all = l.ToArray();
                }
                return all;
            }
        }

        public static int IndexOf(string id)
        {
            var a = All;
            for (int i = 0; i < a.Length; i++) if (a[i].Id == id) return i;
            return -1;
        }

        public static PatternDef Get(string id)
        {
            int i = IndexOf(id);
            if (i < 0) throw new ArgumentException("no pattern '" + id + "'");
            return All[i];
        }

        static PatternDef Def(string id, string name, string key, string who, double size, Func<Func<double, string>, string> rule, string counter)
        {
            return new PatternDef { Id = id, Name = name, SpeciesKey = key, Who = who, Size = size, Rule = rule, Counter = counter };
        }

        static PhaseDef Ph(string id, PhaseKind kind, double duration = 0.0) { return new PhaseDef(id, kind, duration); }
    }
}
