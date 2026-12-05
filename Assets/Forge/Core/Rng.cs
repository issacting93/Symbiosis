// One seeded random stream (mulberry32), bit for bit the same as the web's src/core/rng.ts and the
// Rust engine's rng.rs: a seed that replays there replays here, draw for draw.
namespace Forge.Core
{
    public struct Rng
    {
        uint s;

        public Rng(uint seed) { s = seed == 0 ? 0x9e3779b9u : seed; }

        public uint State => s;

        /// The next number in [0, 1).
        public double Next()
        {
            unchecked
            {
                s += 0x6d2b79f5u;
                uint t = s;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }

        public double Range(double a, double b) => a + (b - a) * Next();

        /// a..=b
        public int Int(int a, int b) => (int)System.Math.Floor(Range(a, b + 1.0));

        public bool Chance(double p) => Next() < p;

        /// A separate stream for a sub-task, so a draw added in one place does not reshuffle another.
        public Rng Fork(uint salt)
        {
            unchecked { return new Rng(((s ^ salt) * 2654435761u) ^ (salt * 40503u)); }
        }

        /// A seed from words (FNV-1a over UTF-16 code units, as seedOf does on the web).
        public static uint SeedOf(string words)
        {
            unchecked
            {
                uint h = 2166136261u;
                foreach (char u in words) { h ^= u; h *= 16777619u; }
                return h;
            }
        }
    }
}
