// Forge.Combat.Logic: the one the patterns are after (the combat page's P, its score and hurt()), a stand-in for the Maw's lunge,
// and the page's "Maw: Auto" walker.
//
// The page's player is the Maw; here it is whatever creature the hand steers (Forge.Tank.TankPlayer). The patterns only ever read
// where it is, how long it is, and how it has been moving, so that is all PlayerState holds.
using System;
using System.Collections.Generic;

namespace Forge.Combat
{
    /// <summary>The page's P: read from the player's creature after every step of the tank.</summary>
    public sealed class PlayerState
    {
        /// <summary>The page's unit against the Maw it was tuned on: u0 = 3.632687893741125 tank units (a Maw 181.63 long). Its few speeds written in bare tank units (moving: over 40 a second) are scaled by U0 / WebU0 here.</summary>
        public const double WebU0 = 3.632687893741125;
        /// <summary>The circle that counts as the player for a hit, against its length.</summary>
        public const double RadiusOfLen = 0.22;

        public double X, Y;
        /// <summary>Its heading (unit).</summary>
        public double Hx = 1, Hy;
        /// <summary>Its length, and the circle that counts as it for a hit: 0.22 of its length.</summary>
        public double Len = 80, R = 20;
        /// <summary>Speed, tank units a second, smoothed quickly (Spd) and over a second or so (Walk).</summary>
        public double Spd, Walk;
        /// <summary>The way it has been walking (unit, eased).</summary>
        public double Vx = 1, Vy;
        double px, py; bool has;

        /// <summary>The page's unit: a fiftieth of the player's length.</summary>
        public double U0 { get { return Len / 50.0; } }
        /// <summary>The page's MOVING(): walking, not standing (over 40 tank units a second against the web's Maw).</summary>
        public bool Moving { get { return Spd > 40.0 * U0 / WebU0; } }

        /// <summary>Put it somewhere at rest (a new fight).</summary>
        public void Reset(double x, double y, double len, double hx = 1, double hy = 0)
        {
            X = px = x; Y = py = y; Len = len; R = len * RadiusOfLen; Hx = hx; Hy = hy; Spd = Walk = 0; Vx = 1; Vy = 0; has = true;
        }

        /// <summary>The page's readMaw and the lines after it in tick(): where it is now, and from that how it moves.</summary>
        public void Read(double x, double y, double len, double hx, double hy, double dt)
        {
            if (!has) { Reset(x, y, len, hx, hy); return; }
            X = x; Y = y; Len = len; R = len * RadiusOfLen;
            double hl = Math.Sqrt(hx * hx + hy * hy);
            if (hl > 1e-9) { Hx = hx / hl; Hy = hy / hl; }
            double k0 = U0 / WebU0;
            double v = dt > 0 ? Math.Sqrt((X - px) * (X - px) + (Y - py) * (Y - py)) / dt : 0.0;
            double vc = Math.Min(v, 600.0 * k0);
            Spd += (vc - Spd) * Math.Min(1.0, dt * 8.0);
            Walk += (vc - Walk) * Math.Min(1.0, dt * 1.5);
            if (v > 20.0 * k0)
            {
                double k = Math.Min(1.0, dt * 6.0), nx = Vx + ((X - px) / (v * dt) - Vx) * k, ny = Vy + ((Y - py) / (v * dt) - Vy) * k, l = Math.Sqrt(nx * nx + ny * ny);
                if (l == 0) l = 1;
                Vx = nx / l; Vy = ny / l;
            }
            px = X; py = Y;
        }
    }

    public enum LungeState : byte { Walk, Coil, Strike, Hold, Chew, Miss }

    /// <summary>
    /// The score (hits, seconds clean, the moment of safety after a hit: the page's score and hurt()), a health bar the page does
    /// not have, and a PLACEHOLDER for the Maw's lunge so the counters that need one can be played: hold to coil, let go to strike.
    ///
    /// The lunge keeps the Maw's own numbers (packages/maw/ecology-maw.js RULES, EcologyDiet RULES.dash): the coil fills in 0.85 s
    /// and nothing under 0.16 of it strikes; the strike reaches the neck's length x (1.7 + 1.7 x charge), thrown out in 0.13 s and
    /// held 0.12 s; a catch is held 1.0 s before it is swallowed; 2.5 s between lunges; the body stands still for all of it. The
    /// neck is 0.3485 of the body (the page's Maw: 63.3 of 181.6). What it is NOT: there is no neck or jaw (a straight capsule from
    /// the head), no lock-on cone, no dodging prey, no food web (it takes any food a pattern set down and nothing else).
    /// </summary>
    public sealed class CombatPlayer
    {
        public const double Coil = 0.85, MinCharge = 0.16, Strike0 = 1.7, Strike1 = 1.7, Out = 0.13, HoldOut = 0.12, Back = 0.3, MissT = 0.5, Struggle = 1.0, Chew = 0.8, Cool = 2.5;
        public const double NeckOfLen = 63.29683451215596 / 181.63439468705624;
        /// <summary>Seconds nothing can hurt after a hit (the page's score.safe), and at the start of a fight.</summary>
        public const double SafeAfterHit = 0.8, SafeAtStart = 1.2;

        // ---- the score ----
        public int Hits;
        public double Clean, Safe;
        /// <summary>Not the page's: a bar of MaxHealth hits. At nothing the fight starts again (CombatSession) and Falls counts it.</summary>
        public int Health = 5, MaxHealth = 5, Falls;
        public int Eaten, Stolen, Kept;

        // ---- the lunge ----
        public LungeState State;
        public double Charge, CoolT, St, Ext, Reach, AimX = 1, AimY;
        /// <summary>What the jaw holds (the page's maw.held), until it is swallowed.</summary>
        public Guest Held;
        /// <summary>The body stands: coiled, striking, holding, chewing (the Maw only walks in its walk state).</summary>
        public bool Rooted { get { return State != LungeState.Walk; } }

        public void ResetScore()
        {
            Hits = 0; Clean = 0; Safe = SafeAtStart; Eaten = Stolen = Kept = 0; Health = MaxHealth;
        }

        public void ResetLunge() { State = LungeState.Walk; Charge = St = Ext = 0; CoolT = 0; Held = null; }

        /// <summary>The page's hurt(): a hit, unless one has just landed. True when it counted.</summary>
        public bool Hurt()
        {
            if (Safe > 0) return false;
            Hits++; Clean = 0; Safe = SafeAfterHit;
            if (Health > 0) Health--;
            return true;
        }

        /// <summary>One step of the lunge, in the tank's own time. hold: the lunge key is down. Food taken is marked Caught and carried at the mouth; swallowed, it leaves the stage.</summary>
        public void Step(double dt, bool hold, PlayerState p, List<Guest> field, ICombatStage stage, MarkList marks)
        {
            CoolT = Math.Max(0.0, CoolT - dt);
            double neck = p.Len * NeckOfLen, mouth = p.R * 0.5;
            switch (State)
            {
                case LungeState.Walk:
                    if (hold && CoolT <= 0) { State = LungeState.Coil; Charge = 0; }
                    break;
                case LungeState.Coil:
                    Charge = Math.Min(1.0, Charge + dt / Coil);
                    Aim(p, field);
                    Reach = neck * (Strike0 + Strike1 * Charge);
                    if (!hold)
                    {
                        if (Charge < MinCharge) State = LungeState.Walk;
                        else { CoolT = Cool; State = LungeState.Strike; St = 0; Ext = 1e-4; }
                    }
                    else if (marks != null && Charge > MinCharge)
                    {
                        marks.Lane(MarkTint.Ink, p.X, p.Y, Math.Atan2(AimY, AimX), Reach, mouth);
                    }
                    break;
                case LungeState.Strike:
                {
                    bool first = St <= 0;
                    St += dt;
                    double u = Math.Min(1.0, St / Out);
                    Ext = Math.Max(1e-4, Reach * (1.0 - (1.0 - u) * (1.0 - u)));
                    if (marks != null) marks.Thick(MarkTint.Ink, p.X, p.Y, p.X + AimX * Ext, p.Y + AimY * Ext, mouth * 0.5);
                    if (!first)   // not on the frame it lets go: the head is seen thrown before the jaw shuts
                    {
                        Guest got = null; double best = 1e18;
                        for (int i = 0; i < field.Count; i++)
                        {
                            var g = field[i];
                            if (!g.Add || g.Dead || g.Hidden || g.Caught) continue;
                            double d = SegDist(g.X, g.Y, p.X, p.Y, p.X + AimX * Ext, p.Y + AimY * Ext);
                            if (d < mouth + g.BodyLen * 0.25 && d < best) { best = d; got = g; }
                        }
                        if (got != null) { got.Caught = true; Held = got; State = LungeState.Hold; St = 0; break; }
                    }
                    if (St > Out + HoldOut) { State = LungeState.Miss; St = 0; }
                    break;
                }
                case LungeState.Hold:
                    St += dt;
                    Ext = Math.Max(0.0, Ext - Reach * dt / (Struggle * 1.1));
                    if (Held == null || Held.Dead || !Held.Caught) { Held = null; State = LungeState.Miss; St = 0; }
                    else if (St > Struggle) { var h = Held; Held = null; h.Caught = false; stage.Leave(h); Eaten++; State = LungeState.Chew; St = 0; }
                    break;
                case LungeState.Chew:
                    St += dt; Ext = Math.Max(0.0, Ext - Reach * dt / Back);
                    if (St > Chew) State = LungeState.Walk;
                    break;
                case LungeState.Miss:
                    St += dt; Ext = Math.Max(0.0, Ext - Reach * dt / Back);
                    if (St > Back + MissT) State = LungeState.Walk;
                    break;
            }
            if (Held != null)
            {
                // carried at the mouth, drawn back with the neck
                Held.X = p.X + AimX * Math.Max(mouth, Ext); Held.Y = p.Y + AimY * Math.Max(mouth, Ext); Held.Ang = Math.Atan2(-AimY, -AimX); Held.Sp = 0;
            }
        }

        // the page's mawInput: the lunge is aimed at the nearest thing a pattern has put in the tank, food first; else the way it faces
        void Aim(PlayerState p, List<Guest> field)
        {
            double best = 1e18, ax = p.Hx, ay = p.Hy;
            for (int i = 0; i < field.Count; i++)
            {
                var g = field[i];
                if (g.Dead || g.Hidden) continue;
                double dx = g.X - p.X, dy = g.Y - p.Y, d = Math.Sqrt(dx * dx + dy * dy) * (g.Add ? 0.25 : 1.0);
                if (d < best) { best = d; ax = dx; ay = dy; }
            }
            double l = Math.Sqrt(ax * ax + ay * ay);
            if (l > 1e-9) { AimX = ax / l; AimY = ay / l; }
        }

        static double SegDist(double x, double y, double x0, double y0, double x1, double y1)
        {
            double ex = x1 - x0, ey = y1 - y0, l2 = ex * ex + ey * ey, t = l2 > 0 ? Math.Max(0.0, Math.Min(1.0, ((x - x0) * ex + (y - y0) * ey) / l2)) : 0.0;
            double dx = x - x0 - ex * t, dy = y - y0 - ey * t;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

    /// <summary>The page's "Maw: Auto": the reference clip's player, round a figure of eight at its own walking pace; and the arena's edge, which turns any walker back.</summary>
    public sealed class AutoPilot
    {
        /// <summary>The figure of eight is this many reference pixels wide each way (0.55 as tall), and its target moves on when the walker is within Near of it.</summary>
        public const double FigureOfEight = 105.0, Near = 34.0;
        public double T;

        /// <summary>Which way to walk (not a unit: (0, 0) is stand). centre: the arena's middle; still: a pattern asks it to stand (the Gaze).</summary>
        public void Move(PlayerState p, double centre, double u0, double dt, bool still, out double mx, out double my)
        {
            double A = FigureOfEight * u0, tx = centre + A * Math.Sin(T), ty = centre + A * 0.55 * Math.Sin(T * 2.0);
            double dx = tx - p.X, dy = ty - p.Y, d = Math.Sqrt(dx * dx + dy * dy);
            if (d < Near * u0) T += dt * 1.6;
            if (still || d <= 1.0) { mx = my = 0; return; }
            mx = dx / d; my = dy / d;
        }

        /// <summary>Past the arena's edge and still heading out: turned back toward the middle.</summary>
        public static void TurnBack(PlayerState p, double centre, double arena, ref double mx, ref double my)
        {
            if (mx == 0 && my == 0) return;
            double ox = p.X - centre, oy = p.Y - centre, d = Math.Sqrt(ox * ox + oy * oy);
            if (d > arena && ox * mx + oy * my > 0) { double l = Math.Sqrt(mx * mx + my * my); mx = -ox / d * l; my = -oy / d * l; }
        }
    }
}
