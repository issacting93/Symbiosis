// Forge.Combat.Logic: the fight — the combat page's start(), pick() and the pattern half of tick(), with no engine in it.
//
//     var s = new CombatSession(stage, seed);
//     s.Start(new[] { Patterns.IndexOf("charge") });            // or s.Pick(i) with s.Mix on: up to three at once
//     every tick of the tank, AFTER World.Step(dt):
//         s.ReadPlayer(x, y, length, headingX, headingY, dt);   // where the player's creature now is
//         s.Tick(dt, lungeHeld);                                // the patterns run, their guests are written over the tank's
//     then show s.Marks, s.Say / s.Tone, s.Player, and answer s.Hit.
//
// The page's order within a tick is kept: the tank moves everything; the player is read; each pattern in play runs one tick of its
// own clock (dt x Pace / sqrt(Size)), in the unit u = u0 x sqrt(Size); every guest is placed. Deterministic: the only chance in it
// is Random, a Forge.Core.Rng by default.
using System;
using System.Collections.Generic;
using Forge.Core;

namespace Forge.Combat
{
    /// <summary>A hit that counted: which way the blow went (unit, from the attacker to the player), for the impact.</summary>
    public struct HitInfo
    {
        public double Ax, Ay;
        public int Pattern;
        public double Clock;
        public double Seed;
    }

    public sealed class CombatSession
    {
        /// <summary>The page's MAW_PACE: its Maw walks 51 reference pixels a second where the clip's player crossed at 110.</summary>
        public const double MawPace = 0.47, FastPace = 0.7, ClipPace = 1.0;
        public const int MaxStack = 3;
        /// <summary>The arena's radius in reference pixels; guests are held within EdgeOfArena of it; a pattern's creature enters EnterAt of it out, each further one StackTurn radians on; no link of a dragged spine bends more than MaxBend.</summary>
        public const double ArenaPx = 150.0, EdgeOfArena = 1.25, EnterAt = 0.8, StackTurn = 2.1, MaxBend = 0.42;
        public static readonly double[] Sizes = { 1.0, 1.5, 2.5 };

        public readonly ICombatStage Stage;
        public readonly PlayerState P = new PlayerState();
        public readonly CombatPlayer Player = new CombatPlayer();
        public readonly AutoPilot Auto = new AutoPilot();
        public readonly MarkList Marks = new MarkList();
        /// <summary>
        /// The tower (the page's TWR): always there on the page, 400 tank units up the tank from its middle, 55 across, its top at
        /// depth 0.15; FloorAt: the page's FLOOR, the depth marks are drawn at. Bare tank units, as the page writes them.
        /// </summary>
        public const double TowerUpTank = 400.0, TowerRadius = 55.0, TowerTop = 0.15, FloorAt = 0.97;
        /// <summary>How strongly the page draws its plants (EcologyRender.lines(..., floraArt, 0.55)): a little dim, so the creatures read in front of them.</summary>
        public const double FloraAlpha = 0.55;
        public double TowerX { get { return Centre; } }
        public double TowerY { get { return Centre - TowerUpTank; } }
        /// <summary>The tower stands in every fight, as on the page. Off (the default): only while a pattern that hangs from it plays.</summary>
        public bool TowerAlways;
        /// <summary>The tower is in the tank now (a solid there: Stage.SetTower).</summary>
        public bool TowerUp { get; private set; }
        /// <summary>The tower's height above the floor marks are drawn on, tank units (the page's TWR_H).</summary>
        public double TowerHeight { get { return (FloorAt - TowerTop) * Stage.TankDepth; } }

        /// <summary>The plants a pattern has set down (the page's flora.plants), in the order they were stood. PlantsVersion changes whenever the list does.</summary>
        public readonly List<CombatPlant> Plants = new List<CombatPlant>();
        public int PlantsVersion { get; private set; }

        /// <summary>Every creature a pattern drives.</summary>
        public readonly List<Guest> Field = new List<Guest>();
        /// <summary>The patterns in play (the page's act), oldest first.</summary>
        public readonly List<PatternRunner> Act = new List<PatternRunner>();
        /// <summary>Their indices into Patterns.All (the page's UI.sel).</summary>
        public readonly List<int> Sel = new List<int>();

        // ---- the rack ----
        public double Pace = MawPace;
        /// <summary>1, 1.5 or 2.5: a creature k times as long reaches, winds up and turns as sqrt(k). Takes hold at the next Start.</summary>
        public double Size = 1.0;
        public ChaseStyle Move = ChaseStyle.Rush;
        /// <summary>Stack: Pick adds or drops a pattern (up to three) instead of replacing.</summary>
        public bool Mix;
        /// <summary>Draw the dashed ink ring that counts as the player (the page does; TankPlayer draws its own).</summary>
        public bool PlayerRing;
        /// <summary>At no health the fight starts again. Off: the bar just stays empty.</summary>
        public bool RestartOnFall = true;

        // ---- the tick's state ----
        /// <summary>Tank units per reference pixel: U0 at rest, U0 x G while the patterns run.</summary>
        public double U { get; private set; }
        public double U0 { get { return P.U0; } }
        public double G { get { return Math.Sqrt(Size); } }
        public double Arena { get { return ArenaPx * U0 * G; } }
        public double Centre { get { return Stage.Width * 0.5; } }
        /// <summary>Seconds of the tank's clock since the session was made.</summary>
        public double Clock { get; private set; }
        public string Say = "", Tone = "";
        /// <summary>A pattern asks the Auto walker to stand this tick (the Gaze).</summary>
        public bool AutoStill;
        public event Action<HitInfo> Hit;
        public HitInfo LastHit;
        public int HitCount;

        Rng rng;
        /// <summary>The fight's chance, 0..1. The Rng by default; a test may put its own here.</summary>
        public Func<double> Random;

        public CombatSession(ICombatStage stage, uint seed = 1)
        {
            Stage = stage; rng = new Rng(seed);
            Random = NextRandom;
            U = 1.0;
        }

        double NextRandom() { return rng.Next(); }

        /// <summary>The page's T: a duration of the pattern's clock in seconds of the tank's.</summary>
        public string Secs(double x) { return (x * Math.Sqrt(Size) / Pace).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }

        public void ReadPlayer(double x, double y, double len, double hx, double hy, double dt) { P.Read(x, y, len, hx, hy, dt); }

        // ---- start, pick ----

        /// <summary>One pattern alone.</summary>
        public void Start(int pattern) { Start(new[] { pattern }); }

        /// <summary>The page's start(sel): everything in play leaves, the score is wiped, and each chosen pattern's creature enters 0.8 arenas out, the first on the far side of the middle from the player, the others 2.1 rad on. A pattern with no behaviour (PatternDef.Make null) is passed over.</summary>
        public void Start(IList<int> sel)
        {
            End();
            Sel.Clear();
            var all = Patterns.All;
            for (int i = 0; i < sel.Count && Sel.Count < MaxStack; i++) if (sel[i] >= 0 && sel[i] < all.Length && !Sel.Contains(sel[i])) Sel.Add(sel[i]);
            Player.ResetScore(); Player.ResetLunge();
            bool tower = TowerAlways;
            for (int i = 0; i < Sel.Count; i++) if (all[Sel[i]].Make != null && all[Sel[i]].NeedsTower) tower = true;
            if (tower != TowerUp) { Stage.SetTower(tower, TowerX, TowerY, TowerRadius, TowerTop); TowerUp = tower; }
            double c = Centre, a0 = Math.Atan2(P.Y - c, P.X - c) + Math.PI;
            U = U0 * G;
            for (int n = 0; n < Sel.Count; n++)
            {
                var def = all[Sel[n]];
                if (def.Make == null) continue;
                double a = a0 + n * StackTurn, x = c + Math.Cos(a) * Arena * EnterAt, y = c + Math.Sin(a) * Arena * EnterAt, face = Math.Atan2(P.Y - y, P.X - x);
                var run = new PatternRunner(this, def);
                if (!run.Behaviour.EntersItself)
                {
                    run.B = Enter(def.SpeciesKey, x, y, face, def.Size * U, false);
                    if (run.B == null) continue;   // the tank has no such species
                    run.B.W = a;                    // the page's B.orb
                    Stage.Read(run.B);
                }
                run.Behaviour.Setup(run, x, y, face);
                if (run.B == null) continue;
                run.T = 0;
                Act.Add(run);
            }
            U = U0;
        }

        /// <summary>The page's pick(i): alone it starts that pattern; with Mix on it adds or drops one (the oldest goes when a fourth is picked; the last cannot be dropped).</summary>
        public void Pick(int pattern)
        {
            if (!Mix) { Start(pattern); return; }
            var sel = new List<int>(Sel);
            int at = sel.IndexOf(pattern);
            if (at >= 0) { if (sel.Count > 1) sel.RemoveAt(at); }
            else { if (sel.Count >= MaxStack) sel.RemoveAt(0); sel.Add(pattern); }
            Start(sel);
        }

        /// <summary>Everything a pattern put in the tank leaves.</summary>
        public void End()
        {
            for (int i = 0; i < Act.Count; i++) Act[i].Behaviour.End(Act[i]);
            for (int i = Field.Count - 1; i >= 0; i--) if (!Field[i].Dead) Stage.Leave(Field[i]);
            Field.Clear(); Act.Clear(); Marks.Clear();
            if (Plants.Count > 0) { Plants.Clear(); PlantsVersion++; }
            Player.Held = null;
            Say = ""; Tone = "";
        }

        /// <summary>The fight is put away for good (the arena is switched off): End, and the tower leaves the tank.</summary>
        public void Close()
        {
            End();
            if (TowerUp) { Stage.SetTower(false, TowerX, TowerY, TowerRadius, TowerTop); TowerUp = false; }
        }

        // ---- plants ----

        /// <summary>The page's plantAt: a plant of this role at (x, y), its height the role's (reference pixels x u0) times 0.85 to 1.15 by chance. Null: no such role.</summary>
        public CombatPlant PlantAt(string role, int n, double x, double y)
        {
            var R = PlantRole.Of(role);
            if (R == null) return null;
            var p = new CombatPlant { Role = R, N = n, Index = Plants.Count, X = x, Y = y, Tall = R.HeightPx * U0 * (0.85 + 0.3 * Random()), Phase = (x * 0.013 + y * 0.007) % 6.283 };
            Plants.Add(p); PlantsVersion++;
            return p;
        }

        /// <summary>
        /// The page's EcologyFlora.step, the part that bends a plant: the wash of whatever passes within its reach pushes it (the
        /// player and every guest that is not hidden), a pattern's own push is already in Bvx, Bvy, and it springs back.
        /// </summary>
        void StepPlants(double dt)
        {
            if (Plants.Count == 0) return;
            double U = Stage.BodySize;
            for (int i = 0; i < Plants.Count; i++)
            {
                var p = Plants[i];
                double R = Math.Max(1.0, p.Role.EcoHeight) * U, push = 0, pushY = 0;
                for (int k = 0; k < Field.Count; k++)
                {
                    var q = Field[k];
                    if (q.Dead || q.Hidden) continue;
                    double d = PatternRunner.Hypot(q.Chain[0] - p.X, q.Chain[1] - p.Y);
                    if (d > R) continue;
                    double sp = Math.Max(1.0, q.Sp * Pace / G), w = (1.0 - d / R) * Math.Min(2.0, q.BodyLen / U);
                    push += PatternRunner.Clamp(Math.Cos(q.Ang) * sp / U, -3, 3) * w; pushY += PatternRunner.Clamp(Math.Sin(q.Ang) * sp / U, -3, 3) * w;
                }
                {
                    double d = PatternRunner.Hypot(this.P.X - p.X, this.P.Y - p.Y);
                    if (d <= R)
                    {
                        double w = (1.0 - d / R) * Math.Min(2.0, this.P.Len / U);
                        push += PatternRunner.Clamp(this.P.Vx * this.P.Spd / U, -3, 3) * w; pushY += PatternRunner.Clamp(this.P.Vy * this.P.Spd / U, -3, 3) * w;
                    }
                }
                p.Bvx += (push * 420.0 - 34.0 * p.Bx - 3.2 * p.Bvx) * dt; p.Bvy += (pushY * 420.0 - 34.0 * p.By - 3.2 * p.Bvy) * dt;
                p.Bx += p.Bvx * dt; p.By += p.Bvy * dt;
                p.Rattle = Math.Max(0.0, p.Rattle - dt * 3.0 * Math.Max(1.0, p.Rattle));
            }
        }

        // ---- guests ----

        internal Guest Enter(string key, double x, double y, double ang, double size, bool add)
        {
            var g = new Guest { Key = key, Add = add, X = x, Y = y, Ang = ang };
            // the pattern's own creatures take the Size; food stays its size
            double len = size * (add ? 1.0 : Size) / G;
            if (!Stage.Enter(g, key, x, y, ang, len, add)) return null;
            g.Fade = 1.0;
            g.Rigid = true; Place(g); g.Rigid = false;
            Field.Add(g);
            return g;
        }

        internal void Leave(Guest g)
        {
            Field.Remove(g);
            if (!g.Dead) Stage.Leave(g);
            g.Dead = true;
        }

        /// <summary>The page's place(q): lay its spine (straight when rigid, else dragged behind the head, no link bent more than 0.42 rad from the last) and write it to the stage.</summary>
        public void Place(Guest q)
        {
            if (q.Dead) return;
            const int K = Guest.K;
            var c = q.Chain;
            if (q.Pts != null)
            {
                // laid out by the pattern, depth and all: the stage takes each point's depth from Pts
                for (int i = 0; i < K; i++) { c[i * 2] = q.Pts[i * 3]; c[i * 2 + 1] = q.Pts[i * 3 + 1]; }
                Stage.Write(q, q.Sp * Pace / G);
                return;
            }
            double L = q.BodyLen / (K - 1);
            if (q.Rigid)
            {
                double h = q.Centre ? L * (K - 1) / 2.0 : 0.0, hx = q.X + Math.Cos(q.Ang) * h, hy = q.Y + Math.Sin(q.Ang) * h;
                for (int i = 0; i < K; i++) { c[i * 2] = (float)(hx - Math.Cos(q.Ang) * L * i); c[i * 2 + 1] = (float)(hy - Math.Sin(q.Ang) * L * i); }
            }
            else
            {
                c[0] = (float)q.X; c[1] = (float)q.Y;
                double prev = q.Ang + Math.PI; const double maxBend = MaxBend;
                for (int i = 1; i < K; i++)
                {
                    double px = c[(i - 1) * 2], py = c[(i - 1) * 2 + 1];
                    double a = Math.Atan2(c[i * 2 + 1] - py, c[i * 2] - px), d = PatternRunner.Wrap(a - prev);
                    if (d > maxBend) a = prev + maxBend; else if (d < -maxBend) a = prev - maxBend;
                    c[i * 2] = (float)(px + Math.Cos(a) * L); c[i * 2 + 1] = (float)(py + Math.Sin(a) * L);
                    prev = a;
                }
            }
            // its speed as the tank sees it: the pattern's speed at the pattern's clock
            Stage.Write(q, q.Sp * Pace / G);
        }

        // ---- the tick ----

        internal bool Hurt(PatternRunner by)
        {
            if (!Player.Hurt()) return false;
            // the page's impactStart: the blow is seen to come from the nearest thing a pattern has in the tank
            double best = 1e18, sx = P.X - P.Hx, sy = P.Y - P.Hy;
            for (int i = 0; i < Field.Count; i++)
            {
                var q = Field[i];
                if (q.Dead || q.Hidden) continue;
                double d = PatternRunner.Hypot(q.X - P.X, q.Y - P.Y);
                if (d < best) { best = d; sx = q.X; sy = q.Y; }
            }
            double dd = PatternRunner.Hypot(P.X - sx, P.Y - sy);
            if (dd == 0) dd = 1;
            HitCount++;
            LastHit = new HitInfo { Ax = (P.X - sx) / dd, Ay = (P.Y - sy) / dd, Pattern = by != null ? Patterns.IndexOf(by.Def.Id) : -1, Clock = Clock, Seed = (HitCount * 37.31) % 100.0 };
            if (Hit != null) Hit(LastHit);
            return true;
        }

        /// <summary>A hit from outside the patterns (a test, a menu).</summary>
        public bool HurtNow() { Player.Safe = 0; return Hurt(null); }

        /// <summary>One tick, after the tank's step of dt seconds and ReadPlayer. lunge: the lunge key is held.</summary>
        public void Tick(double dt, bool lunge = false)
        {
            Clock += dt;
            AutoStill = false;
            Marks.Clear();
            double bdt = dt * Pace / G;
            Player.Safe = Math.Max(0.0, Player.Safe - dt); Player.Clean += dt;
            for (int i = 0; i < Field.Count; i++) { var q = Field[i]; q.ForgetLook(); Stage.Read(q); }
            if (Act.Count > 0)
            {
                U = U0 * G;
                for (int i = 0; i < Act.Count; i++)
                {
                    var a = Act[i];
                    a.Say = ""; a.Tone = "";
                    a.Behaviour.Tick(a, bdt);
                }
                U = U0;
                Say = ""; Tone = "";
                for (int i = 0; i < Act.Count; i++)
                {
                    var a = Act[i];
                    if (a.Say.Length > 0) Say = Say.Length > 0 ? Say + " + " + a.Say : a.Say;
                    if (a.Tone == "hurt") Tone = "hurt"; else if (a.Tone == "tell" && Tone != "hurt") Tone = "tell";
                }
            }
            StepPlants(dt);
            // the lunge (the page steps the Maw after the patterns)
            Player.Step(dt, lunge, P, Field, Stage, Marks);
            for (int i = Field.Count - 1; i >= 0; i--)
            {
                var q = Field[i];
                if (q.Dead) { Field.RemoveAt(i); continue; }
                if (q.Caught) { q.Rigid = true; Place(q); q.Rigid = q.Stiff; continue; }
                if (q.Stiff) q.Rigid = true;
                Place(q);
            }
            if (PlayerRing) Marks.Ring(MarkTint.Ink, P.X, P.Y, P.R, true);
            if (Player.Health <= 0 && RestartOnFall && Player.MaxHealth > 0)
            {
                Player.Falls++;
                Start(new List<int>(Sel));
            }
        }

        /// <summary>Which way the Auto walker (or a hand) should go this tick: the figure of eight when auto, turned back at the arena's edge, nowhere while the lunge roots it.</summary>
        public void Steer(bool auto, double dt, ref double mx, ref double my)
        {
            if (auto && mx == 0 && my == 0) Auto.Move(P, Centre, U0, dt, AutoStill, out mx, out my);
            AutoPilot.TurnBack(P, Centre, Arena, ref mx, ref my);
            if (Player.Rooted) { mx = 0; my = 0; }
        }
    }
}
