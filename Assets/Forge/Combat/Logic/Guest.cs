// Forge.Combat.Logic: a pattern's creature (the combat page's `q` in `field`), and the stage it stands on.
//
// A BODY IN DEPTH. A guest is laid flat at one depth (Z) unless the pattern sets Pts: then every spine point has its own depth
// (a wyrm stood on its tail, a vampire hung from a tower, a centiwyrm leaping out of the floor). See Pts.
//
// HOW A GUEST IS DRIVEN (the page's enter / place / leave). A guest is an ordinary creature of the tank: the simulation senses,
// steers and moves it like any other every step. Nothing switches that off. The pattern simply has the last word: after the step
// it writes the guest's row again (where it is, its heading, its speed as the tank should see it, its whole spine) and takes away
// everything the tank's own behaviour would start on its own (its target, its dash and spin clocks). So the tank still beats its
// fins and eases its body, and the pattern decides everything else. Food a pattern sets down (an "add") also loses its kind's
// dodge, so it cannot swerve out of a lunge. That is WorldStage.Write; DryStage is the same guest with no tank under it, for
// tests and for anything that wants the fight without the creatures.
using System;

namespace Forge.Combat
{
    public sealed class Guest
    {
        public const int K = 20;   // spine points (Forge.Sim CreatureRows.K)

        // ---- what the stage keeps ----
        public int Slot = -1;
        public uint Id;
        public string Key;
        /// <summary>Food the pattern set down: the player's lunge can take it; it keeps its own size at any Size.</summary>
        public bool Add;
        /// <summary>Tip to tail, tank units.</summary>
        public double BodyLen;
        /// <summary>It has died (eaten, stolen, or its time ran out).</summary>
        public bool Dead;
        /// <summary>The player's jaw holds it (the page's f.caught): the pattern leaves it alone.</summary>
        public bool Caught;

        // ---- where the pattern puts it (tank units, radians; Sp in tank units a second of the pattern's clock) ----
        public double X, Y, Ang, Sp;
        /// <summary>Depth, 0 the surface .. 1 the floor (the page's ZB: 0.9).</summary>
        public double Z = 0.9;
        /// <summary>Laid out straight this tick. Stiff: every tick. Centre: (X, Y) is its middle, not its head (it turns about its middle).</summary>
        public bool Rigid, Stiff, Centre;
        /// <summary>Its spine as the pattern last laid it (x, y pairs, head first).</summary>
        public readonly float[] Chain = new float[K * 2];
        /// <summary>
        /// The page's q.pts: the spine laid out by the pattern point by point WITH a depth each (x, y in tank units, depth 0 the
        /// surface .. 1 the floor; three numbers a point, head first; single precision, as the page's Float32Array). While it is set, Place lays nothing itself: these go to the
        /// stage as they are (X, Y, Ang, Rigid are not used for the body). Null: the body is laid flat at depth Z, as before.
        /// </summary>
        public float[] Pts;
        /// <summary>The page's q.p3: a hanging chain's own points between ticks (x, y, depth in TANK UNITS; PatternRunner.Hang3 moves it and fills Pts).</summary>
        public float[] P3;
        /// <summary>Start laying the body point by point: Pts is made (K x 3, zeros) if it is not there.</summary>
        public float[] PointByPoint() { if (Pts == null) Pts = new float[K * 3]; return Pts; }

        // ---- how it looks. NaN: leave it to the tank (which eases each back to rest); a number: the pattern's word this tick ----
        public double Alert = double.NaN, Tuck = double.NaN, Puff = double.NaN, Cloak = double.NaN, Fade = double.NaN, Alarm = double.NaN, Gulp = double.NaN;
        /// <summary>Not drawn, not aimed at, not what a blow is seen to come from.</summary>
        public bool Hidden;
        /// <summary>Hold its swim phase here (a body that does not breathe): NaN, it swims.</summary>
        public double HoldPhase = double.NaN;
        /// <summary>What the tank left of Puff, Fade and Phase after its step (what the page reads back as f.puff, f.fade, f.phase).</summary>
        public double PuffWas, FadeWas = 1.0, PhaseWas;

        // ---- a pattern's own notes on one of its creatures (the page hangs these on q) ----
        public double T, Life, Turn, W, Hx, Hy, Cd, Al, Ox, Oy, Relay;
        /// <summary>The chase styles' own clock for it, and the side Keep distance picked (0: not yet).</summary>
        public double Mt;
        public int Side;
        public bool HitMe;

        internal void ForgetLook() { Alert = Tuck = Puff = Cloak = Fade = Alarm = Gulp = double.NaN; }
    }

    /// <summary>Where guests live: a tank (WorldStage) or nothing at all (DryStage).</summary>
    public interface ICombatStage
    {
        /// <summary>The tank's width in tank units; its middle is the arena's.</summary>
        double Width { get; }
        /// <summary>The tank's depth in tank units (the page's TD()): a guest's depth 0..1 is a share of it.</summary>
        double TankDepth { get; }
        /// <summary>A body, in tank units (the tank's cfg.size: 75), what a plant's reach is counted in.</summary>
        double BodySize { get; }
        /// <summary>The tower (the page's TWR, a solid of the tank): a post r across at (x, y) whose top is at depth zTop (0 the surface). on false: no tower.</summary>
        void SetTower(bool on, double x, double y, double r, double zTop);
        /// <summary>Seconds the tank has run.</summary>
        double Time { get; }
        /// <summary>Put a creature of species `key` in, bodyLen long. False: there is no such species (the guest stays unbound and is dropped).</summary>
        bool Enter(Guest g, string key, double x, double y, double ang, double bodyLen, bool add);
        /// <summary>Read what the tank's step left: whether it still lives, PuffWas, FadeWas, PhaseWas.</summary>
        void Read(Guest g);
        /// <summary>The pattern's word: write the guest over whatever the tank made of it. tankSpeed: its speed as the tank should see it (tank units a second of the tank's clock).</summary>
        void Write(Guest g, double tankSpeed);
        /// <summary>It dies now and is not born again.</summary>
        void Leave(Guest g);
    }

    /// <summary>No tank: guests are only what the patterns say of them. Deterministic to the bit, and what the logic tests run on.</summary>
    public sealed class DryStage : ICombatStage
    {
        readonly double width, depth;
        double time;
        /// <summary>Whether the tower stands, and where (what SetTower was last told), for tests.</summary>
        public bool Tower; public double TowerX, TowerY, TowerR, TowerTop;
        uint nextId = 1;
        /// <summary>Species it claims not to have (Enter says no), for tests of a missing species.</summary>
        public string Missing;

        /// <summary>depth: the tank's, in tank units; 0: the combat page's own rule, 0.9 x 0.143 of the width (at least 60).</summary>
        public DryStage(double width = 2240.0, double depth = 0.0) { this.width = width; this.depth = depth > 0.0 ? depth : Math.Max(60.0, width * 0.9 * 0.143); }

        public double Width { get { return width; } }
        public double Time { get { return time; } }
        public double TankDepth { get { return depth; } }
        public double BodySize { get { return 75.0; } }
        public void SetTower(bool on, double x, double y, double r, double zTop) { Tower = on; TowerX = x; TowerY = y; TowerR = r; TowerTop = zTop; }
        public void Advance(double dt) { time += dt; }

        public bool Enter(Guest g, string key, double x, double y, double ang, double bodyLen, bool add)
        {
            if (key == Missing) return false;
            g.Slot = (int)nextId; g.Id = nextId++; g.BodyLen = bodyLen;
            return true;
        }

        public void Read(Guest g) { }

        public void Write(Guest g, double tankSpeed)
        {
            if (!double.IsNaN(g.Puff)) g.PuffWas = g.Puff;
            if (!double.IsNaN(g.Fade)) g.FadeWas = g.Fade;
            if (!double.IsNaN(g.HoldPhase)) g.PhaseWas = g.HoldPhase;
        }

        public void Leave(Guest g) { g.Dead = true; }
    }
}
