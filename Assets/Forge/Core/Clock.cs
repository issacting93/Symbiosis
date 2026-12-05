// The simulation clock, as in the web's src/core/clock.ts and the Rust engine's clock.rs: frame time is cut
// into quanta and each frame runs one step of a whole number of them, so a step's dt is one of a few exact
// values and a run replays.
namespace Forge.Core
{
    public sealed class Clock
    {
        public readonly double Quanta, MaxQ, Q;
        public double T;          // simulated seconds
        public uint Steps;
        public double Scale = 1;  // slows the world (hit-stop, a choice open)
        double acc;

        public Clock(double quanta = 240, double maxQ = 12) { Quanta = quanta; MaxQ = maxQ; Q = 1.0 / quanta; }

        /// Wall seconds since the last frame, to this frame's step in sim seconds (0: nothing to run yet).
        public double Advance(double wall)
        {
            acc += System.Math.Max(wall, 0);
            double k = System.Math.Floor(acc / Q + 1e-9);
            if (k <= 0) return 0;
            acc -= k * Q;
            if (k > MaxQ) { k = MaxQ; acc = 0; } // fell behind: drop the backlog
            return Tick(k * Q * Scale);
        }

        /// A step of exactly n quanta, for headless runs.
        public double Fixed(double n) => Tick(n * Q * Scale);

        double Tick(double dt) { T += dt; Steps++; return dt; }
    }
}
