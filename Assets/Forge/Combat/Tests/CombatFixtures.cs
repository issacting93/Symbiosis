// Forge.Combat tests: the fixtures (the web page's own pattern code, run headless and recorded: Tools~/golden.py), the scripted
// walkers that stand in for the player, and a harness that plays a pattern on a DryStage. No UnityEngine: the same files compile
// in a console harness under mono.
//
// Where the fixtures are: the environment variable FORGE_COMBAT_FIXTURES if set, else Assets/Forge/Combat/Tests/Fixtures under the
// working directory (the Unity project root, where the editor's test runner runs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Forge.Core;

namespace Forge.Combat.Tests
{
    /// <summary>A player on rails. The first three are the walkers the web goldens were recorded with (golden.py stepPlayer), to the letter.</summary>
    public sealed class Walker
    {
        public double X, Y, Hx = 1, Hy;
        public readonly double C, U0, Speed;
        readonly string kind;
        double autoT, dir = 1;
        /// <summary>A walker of one's own: where to be at time t (seconds), given where it is.</summary>
        public Func<Walker, double, double, bool> Own;
        public double Time;

        public Walker(string kind, double c, double u0)
        {
            this.kind = kind; C = c; U0 = u0; Speed = 51.0 * u0;
            X = c; Y = c;
            if (kind == "still") X = c + 30.0 * u0;
            if (kind == "line") X = c - 100.0 * u0;
        }

        public void Step(double dt)
        {
            Time += dt;
            double v = Speed;
            if (Own != null) { Own(this, Time, dt); return; }
            if (kind == "eight")
            {
                double A = 105.0 * U0, tx = C + A * Math.Sin(autoT), ty = C + A * 0.55 * Math.Sin(autoT * 2.0), d = Math.Sqrt((tx - X) * (tx - X) + (ty - Y) * (ty - Y));
                if (d < 34.0 * U0) autoT += dt * 1.6;
                if (d > 1.0) { Hx = (tx - X) / d; Hy = (ty - Y) / d; X += Hx * v * dt; Y += Hy * v * dt; }
            }
            else if (kind == "line")
            {
                if (X > C + 100.0 * U0) dir = -1; if (X < C - 100.0 * U0) dir = 1;
                Hx = dir; Hy = 0; X += dir * v * dt;
            }
        }

        /// <summary>Walk toward a point at the walking speed (or k times it); true when there.</summary>
        public bool Toward(double tx, double ty, double dt, double k = 1.0)
        {
            double dx = tx - X, dy = ty - Y, d = Math.Sqrt(dx * dx + dy * dy), step = Speed * k * dt;
            if (d < 1e-9) return true;
            Hx = dx / d; Hy = dy / d;
            if (d <= step) { X = tx; Y = ty; return true; }
            X += Hx * step; Y += Hy * step;
            return false;
        }
    }

    /// <summary>One pattern (or a stack) on a DryStage with a walker for the player: the web's tick order, 60 ticks a second.</summary>
    public sealed class Bout
    {
        public const double Dt = 1.0 / 60.0;
        /// <summary>The web page's Maw: 181.63 tank units long (u0 3.6327), in a tank 2240 across.</summary>
        public const double WebLen = 181.63439468705624, WebC = 1120.0;

        public readonly DryStage Stage = new DryStage(WebC * 2.0);
        public readonly CombatSession S;
        public readonly Walker W;
        public int Tick;
        public bool Lunge;
        public readonly List<int> HitTicks = new List<int>();
        public readonly List<KeyValuePair<int, string>> Phases = new List<KeyValuePair<int, string>>();
        public double Len = WebLen;

        public Bout(string walker, double pace = CombatSession.MawPace, double size = 1.0, ChaseStyle move = ChaseStyle.Rush, uint seed = 1, bool fixedRandom = true)
        {
            S = new CombatSession(Stage, seed) { Pace = pace, Size = size, Move = move, RestartOnFall = false };
            if (fixedRandom) S.Random = () => 0.5;
            W = new Walker(walker, WebC, WebLen / 50.0);
            S.P.Reset(W.X, W.Y, Len, 1, 0);
            S.Hit += h => HitTicks.Add(Tick);
        }

        public Bout Start(params string[] ids)
        {
            var sel = new List<int>();
            foreach (string id in ids) sel.Add(Patterns.IndexOf(id));
            S.Start(sel);
            return this;
        }

        public PatternRunner R { get { return S.Act[0]; } }

        public void Step()
        {
            W.Step(Dt);
            Stage.Advance(Dt);
            S.ReadPlayer(W.X, W.Y, Len, W.Hx, W.Hy, Dt);
            S.Tick(Dt, Lunge);
            if (S.Act.Count > 0)
            {
                string ph = S.Act[0].Phase.Id;
                if (Phases.Count == 0 || Phases[Phases.Count - 1].Value != ph) Phases.Add(new KeyValuePair<int, string>(Tick, ph));
            }
            Tick++;
        }

        public Bout Run(int ticks) { for (int i = 0; i < ticks; i++) Step(); return this; }
        public Bout Seconds(double s) { return Run((int)Math.Round(s / Dt)); }

        /// <summary>Run until the first pattern is in this phase (at most so many seconds). False: it never got there.</summary>
        public bool Until(string phase, double atMost = 60.0)
        {
            int n = (int)(atMost / Dt);
            for (int i = 0; i < n; i++) { if (S.Act[0].In(phase)) return true; Step(); }
            return S.Act[0].In(phase);
        }

        /// <summary>The tick at which the first pattern first entered this phase at or after tick `from`; -1: never.</summary>
        public int Entered(string phase, int from = 0)
        {
            foreach (var p in Phases) if (p.Value == phase && p.Key >= from) return p.Key;
            return -1;
        }
    }

    public static class CombatFixtures
    {
        public static string Dir()
        {
            string dir = Environment.GetEnvironmentVariable("FORGE_COMBAT_FIXTURES");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine("Assets", "Forge", "Combat", "Tests", "Fixtures");
            return dir;
        }

        static readonly Dictionary<string, JsonNode> cache = new Dictionary<string, JsonNode>();
        public static JsonNode Load(string name)
        {
            lock (cache)
            {
                JsonNode j;
                if (!cache.TryGetValue(name, out j))
                {
                    string path = Path.Combine(Dir(), name);
                    if (!File.Exists(path)) throw new FileNotFoundException("Combat fixture not found: " + Path.GetFullPath(path) + " (set FORGE_COMBAT_FIXTURES, or run from the Unity project root)");
                    cache[name] = j = ForgeJson.Parse(File.ReadAllText(path, Encoding.UTF8));
                }
                return j;
            }
        }

        public static ChaseStyle Style(string web)
        {
            switch (web)
            {
                case "predict": return ChaseStyle.Predict;
                case "zigzag": return ChaseStyle.Zigzag;
                case "burst": return ChaseStyle.Burst;
                case "orbit": return ChaseStyle.KeepDistance;
                case "cutoff": return ChaseStyle.CutOff;
                default: return ChaseStyle.Rush;
            }
        }
    }
}
