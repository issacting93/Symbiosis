// Forge.Combat.Logic: the plants a pattern sets down — the combat page's ROLES, GROWN and plantAt (games/the-maw/combat/index.html),
// and what of packages/flora/ecology-flora.js a fight needs: where a plant stands, how tall, and the push that bends it (bx, by:
// "the wash of whatever swims past bends it; it springs back", and the Cloak Rogue's brush). Nothing is grown or drawn here: the
// logic only knows a plant as a place that can be hidden beside and shaken. Forge.Combat.CombatFlora grows each role's recipes with
// FloraGrow and stands them through FloraField, bent by Bx, By.
using System;

namespace Forge.Combat
{
    /// <summary>The page's ROLES: [preset, how many seeds, height in reference pixels]; EcoHeight: the preset's eco.height in bodies (flora.json), which sets how far a passer-by's wash reaches it.</summary>
    public sealed class PlantRole
    {
        public readonly string Id, Preset;
        public readonly int Seeds;
        public readonly double HeightPx, EcoHeight;
        PlantRole(string id, string preset, int seeds, double px, double eco) { Id = id; Preset = preset; Seeds = seeds; HeightPx = px; EcoHeight = eco; }

        public static readonly PlantRole[] All =
        {
            new PlantRole("grass", "grown-grass", 3, 30, 0.9), new PlantRole("turf", "grown-turf", 2, 18, 0.6), new PlantRole("fern", "grown-swordfern", 3, 40, 1.1),
            new PlantRole("horsetail", "grown-horsetail", 3, 56, 1.4), new PlantRole("shrub", "wood-shrub", 2, 46, 1.3), new PlantRole("sapling", "wood-sapling", 2, 62, 3.4),
        };

        public static PlantRole Of(string id)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Id == id) return All[i];
            return null;
        }

        /// <summary>The seed the page grows this role's i-th recipe with: (preset.seed || 1) + i x 101 (no preset of these carries a seed of its own).</summary>
        public static int SeedOf(int i) { return 1 + i * 101; }
    }

    public sealed class CombatPlant
    {
        public PlantRole Role;
        /// <summary>Which of the role's seeds: N modulo the role's count (the page's l[n % l.length]).</summary>
        public int N;
        /// <summary>Its place in CombatSession.Plants.</summary>
        public int Index;
        public double X, Y;
        /// <summary>How tall it stands, tank units.</summary>
        public double Tall;
        /// <summary>Where in the sway it starts (ecology-flora.js: (x 0.013 + y 0.007) mod 6.283).</summary>
        public double Phase;
        /// <summary>How far it is pushed over and how fast that changes, in thousandths of its height at its top (the page's p.bx, p.by, p.bvx, p.bvy).</summary>
        public double Bx, By, Bvx, Bvy;
        /// <summary>A quick shiver of its top, thousandths of its height (ecology-flora.js "shake": a trap trembling); dies away in a third of a second.</summary>
        public double Rattle;

        /// <summary>The page's p.bvx += ...; p.bvy += ...: something brushes it.</summary>
        public void Push(double dvx, double dvy) { Bvx += dvx; Bvy += dvy; }
        public int Seed { get { return N % Role.Seeds; } }
    }
}
