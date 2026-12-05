// Forge.Combat.Logic: one pattern in play — its creature(s), the phase it is in and for how long, and the page's helpers a
// pattern is written with (seek, hunt, keepIn, distP, distSeg, lead, leadT, spot, snapTo, enter, leave). CombatSession ticks it
// after the tank's step; what it leaves in its guests is then written over the tank's own idea of them.
using System;
using System.Collections.Generic;

namespace Forge.Combat
{
    public sealed class PatternRunner
    {
        public readonly CombatSession Session;
        public readonly PatternDef Def;
        public readonly PatternBehaviour Behaviour;
        /// <summary>The pattern's creature (the page's B). The Pack's is its first swift.</summary>
        public Guest B;
        /// <summary>Whatever else it keeps that is a creature (adds, wisps, the pack).</summary>
        public readonly List<Guest> Extra = new List<Guest>();

        /// <summary>The phase it is in (an index into Def.Phases) and seconds of the pattern's clock in it (the page's q.st, q.t).</summary>
        public int PhaseIndex;
        public double T;
        /// <summary>What the readout says of it this tick, and its tone: "", "tell" or "hurt".</summary>
        public string Say = "", Tone = "";
        /// <summary>How hot it runs, 0..1, for a look that changes with a creature's state (the Rage: steel, amber, its own red). NaN: nothing to show.</summary>
        public double Heat = double.NaN;
        /// <summary>What the phase amounts to this tick: its own kind, or a strike / a tell while the readout's tone says so (a slam's ring flies while its puffer walks).</summary>
        public PhaseKind Kind { get { return Tone == "hurt" ? PhaseKind.Strike : Tone == "tell" && Phase.Kind == PhaseKind.Idle ? PhaseKind.Tell : Phase.Kind; } }
        /// <summary>Hits this pattern has landed.</summary>
        public int Hits;
        /// <summary>Phase changes since it entered: (seconds of the tank's clock, phase id), for tests and the readout.</summary>
        public readonly List<KeyValuePair<double, string>> Timeline = new List<KeyValuePair<double, string>>();

        internal PatternRunner(CombatSession s, PatternDef def)
        {
            Session = s; Def = def; Behaviour = def.Make();
            PhaseIndex = def.PhaseIndex(Behaviour.First);
            Timeline.Add(new KeyValuePair<double, string>(s.Clock, Phase.Id));
        }

        public PhaseDef Phase { get { return Def.Phases[PhaseIndex]; } }
        public bool In(string phase) { return Def.Phases[PhaseIndex].Id == phase; }

        /// <summary>Into another phase, its clock at t0 (the page's q.st = ...; q.t = 0).</summary>
        public void Go(string phase, double t0 = 0.0)
        {
            PhaseIndex = Def.PhaseIndex(phase); T = t0;
            Timeline.Add(new KeyValuePair<double, string>(Session.Clock, phase));
        }

        // ---- the session's, to hand ----
        public PlayerState P { get { return Session.P; } }
        public MarkList Marks { get { return Session.Marks; } }
        /// <summary>Tank units per reference pixel while the patterns run: u0 x sqrt(Size).</summary>
        public double U { get { return Session.U; } }
        public double U0 { get { return Session.U0; } }
        /// <summary>The arena's middle (x and y).</summary>
        public double C { get { return Session.Centre; } }
        public double Arena { get { return Session.Arena; } }
        public double Rand() { return Session.Random(); }

        public void State(string say, string tone = "") { Say = say; Tone = tone; }

        /// <summary>A hit on the player, if nothing has just landed. True when it counted.</summary>
        public bool Hurt()
        {
            if (!Session.Hurt(this)) return false;
            Hits++;
            return true;
        }

        /// <summary>A duration of the pattern's clock as seconds of the tank's, one decimal (the page's T).</summary>
        public string Secs(double x) { return Session.Secs(x); }

        // ---- the page's helpers ----
        public static double Wrap(double a) { return Math.Atan2(Math.Sin(a), Math.Cos(a)); }
        public static double Clamp(double v, double a, double b) { return Math.Max(a, Math.Min(b, v)); }
        public static double Hypot(double x, double y) { return Math.Sqrt(x * x + y * y); }
        public const double Tau = Math.PI * 2.0;

        /// <summary>Turn toward a point at no more than `turn` radians a second, and go forward at `speed`.</summary>
        public static void Seek(Guest q, double tx, double ty, double speed, double turn, double dt)
        {
            double want = Math.Atan2(ty - q.Y, tx - q.X), d = Wrap(want - q.Ang), m = turn * dt;
            q.Ang = Wrap(q.Ang + Clamp(d, -m, m)); q.Sp = speed;
            q.X += Math.Cos(q.Ang) * speed * dt; q.Y += Math.Sin(q.Ang) * speed * dt;
        }

        /// <summary>Close on the player by the chase style in play.</summary>
        public void Hunt(Guest q, double speed, double turn, double dt)
        {
            double x, y, k;
            Chase.Goal(this, q, dt, out x, out y, out k);
            Seek(q, x, y, speed * k, turn, dt);
        }

        /// <summary>Straight on along its heading at q.Sp.</summary>
        public static void Forward(Guest q, double dt) { q.X += Math.Cos(q.Ang) * q.Sp * dt; q.Y += Math.Sin(q.Ang) * q.Sp * dt; }

        /// <summary>Held inside 1.25 arenas of the middle.</summary>
        public void KeepIn(Guest q)
        {
            double ox = q.X - C, oy = q.Y - C, d = Hypot(ox, oy), r0 = Arena * CombatSession.EdgeOfArena;
            if (d > r0) { q.X = C + ox / d * r0; q.Y = C + oy / d * r0; }
        }

        public double DistP(double x, double y) { return Hypot(P.X - x, P.Y - y); }

        /// <summary>The player's distance from a line.</summary>
        public double DistSeg(double x0, double y0, double x1, double y1)
        {
            double ex = x1 - x0, ey = y1 - y0, l2 = ex * ex + ey * ey, t = l2 != 0 ? Clamp(((P.X - x0) * ex + (P.Y - y0) * ey) / l2, 0, 1) : 0;
            return Hypot(P.X - x0 - ex * t, P.Y - y0 - ey * t);
        }

        /// <summary>Where the player will be if it keeps walking: px reference pixels ahead (nowhere ahead if it stands).</summary>
        public void Lead(double px, out double x, out double y)
        {
            double k = P.Moving ? px * U : 0.0;
            x = P.X + P.Vx * k; y = P.Y + P.Vy * k;
        }

        /// <summary>... and where it will be in t seconds of the pattern's clock, at the speed it walks now.</summary>
        public void LeadT(double t, out double x, out double y)
        {
            double k = P.Moving ? P.Walk * t * Session.G / Session.Pace : 0.0;
            x = P.X + P.Vx * k; y = P.Y + P.Vy * k;
        }

        /// <summary>Somewhere between r0 and r1 reference pixels of the middle.</summary>
        public void Spot(double r0, double r1, out double x, out double y)
        {
            double a = Rand() * Tau, r = (r0 + (r1 - r0) * Rand()) * U;
            x = C + Math.Cos(a) * r; y = C + Math.Sin(a) * r;
        }

        /// <summary>Set down straight where it now is (after a jump in place).</summary>
        public void SnapTo(Guest q) { q.Rigid = true; Session.Place(q); q.Rigid = q.Stiff; }

        /// <summary>A creature of the pattern's: size in tank units (as the page passes p.size x u); add: food. Null: the stage has no such species.</summary>
        public Guest Enter(string key, double x, double y, double ang, double size, bool add = false) { return Session.Enter(key, x, y, ang, size, add); }

        /// <summary>It dies and leaves the field.</summary>
        public void Leave(Guest q) { Session.Leave(q); }

        // ---- a body in depth, the tower, the plants ----

        /// <summary>The page's ease: 3k^2 - 2k^3.</summary>
        public static double Ease(double k) { return k * k * (3.0 - 2.0 * k); }
        /// <summary>The depth the patterns' creatures walk at, a share of the tank's (the page's ZB()).</summary>
        public const double ZB = 0.9;
        /// <summary>The tank's depth in tank units (the page's TD()), and the seconds it has run (sim.time).</summary>
        public double TD { get { return Session.Stage.TankDepth; } }
        public double Time { get { return Session.Stage.Time; } }

        /// <summary>
        /// The page's hang3: a body hung from its head. Each point falls (grav, tank units a second of depth), is blown (wx, wy,
        /// more the further down the body), stops at the floor the creatures walk on, then is pulled back to its link's length
        /// from the one before. Head at (hx, hy) at depth hz, in tank units. Moves q.P3 and fills q.Pts; q.X, q.Y become the head's.
        /// </summary>
        public void Hang3(Guest q, double hx, double hy, double hz, double grav, double dt, double wx = 0.0, double wy = 0.0)
        {
            const int K = Guest.K;
            double t = TD, Ls = q.BodyLen / (K - 1), floor = ZB * t;
            var p = q.P3; var pts = q.PointByPoint();
            p[0] = (float)hx; p[1] = (float)hy; p[2] = (float)hz;
            for (int i = 1; i < K; i++)
            {
                int o = i * 3;
                p[o + 2] = (float)(p[o + 2] + grav * dt);
                if (wx != 0.0 || wy != 0.0) { p[o] = (float)(p[o] + wx * dt * i / K); p[o + 1] = (float)(p[o + 1] + wy * dt * i / K); }
                if (p[o + 2] > floor) p[o + 2] = (float)floor;
                double dx = (double)p[o] - p[o - 3], dy = (double)p[o + 1] - p[o - 2], dz = (double)p[o + 2] - p[o - 1], d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (d == 0.0) d = 1e-6;
                p[o] = (float)(p[o - 3] + dx / d * Ls); p[o + 1] = (float)(p[o - 2] + dy / d * Ls); p[o + 2] = (float)Math.Min(floor, p[o - 1] + dz / d * Ls);
            }
            for (int i = 0; i < K; i++) { pts[i * 3] = p[i * 3]; pts[i * 3 + 1] = p[i * 3 + 1]; pts[i * 3 + 2] = (float)(p[i * 3 + 2] / t); }
            q.X = hx; q.Y = hy;
        }

        /// <summary>The page's plantAt(role, n, x, y): one plant of a role stood at (x, y); n picks which of the role's seeds. One draw of the fight's chance (its height).</summary>
        public CombatPlant PlantAt(string role, int n, double x, double y) { return Session.PlantAt(role, n, x, y); }

        /// <summary>The tail of a guest's spine.</summary>
        public static void Tail(Guest q, out double x, out double y) { x = q.Chain[(Guest.K - 1) * 2]; y = q.Chain[(Guest.K - 1) * 2 + 1]; }
    }
}
