// The Maw's levels, as bookkeeping only (packages/maw/ecology-maw.js RULES.level, need, eaten, refreshOffer, choose):
// the one played by hand grows parts rather than traits. Every meal is stocked (the last 8) and counts one toward
// the next level; a level needs 2 meals, then 3, then 4 ... (base + grow x levels so far). Reaching one owes ONE
// part: the player picks a donor from what is in stock (up to 6 on offer, newest first, one per species), that meal
// is spent, and one part is grown from it. What a part looks like and where it goes is the Maw's own business.

using System;

namespace Forge.Sim.Diet
{
    public sealed class DietLevels
    {
        public int Base = 2, Grow = 1, StockCap = 8, OfferCap = 6;
        /// <summary>Meals toward the next level, levels reached, and levels not yet spent on a part.</summary>
        public int Xp, Level, Owed;
        /// <summary>Parts grown so far, and the species each was grown from (PartDonor[0 .. Parts]).</summary>
        public int Parts; public int[] PartDonor = new int[16];
        int[] stockSp, stockMove; int nStock;

        public DietLevels() { stockSp = new int[StockCap]; stockMove = new int[StockCap]; }
        public DietLevels(DietRules rules) { Base = rules.LevelBase; Grow = rules.LevelGrow; StockCap = Math.Max(1, rules.LevelStock); OfferCap = rules.LevelOffer; stockSp = new int[StockCap]; stockMove = new int[StockCap]; }

        /// <summary>Meals the next level takes.</summary>
        public int Need => Base + Grow * Level;
        public int StockCount => nStock;
        /// <summary>The stocked meal at place k (0 the oldest): its species, and the frame it moves by.</summary>
        public int StockSpecies(int k) { return stockSp[k]; }
        public int StockMove(int k) { return stockMove[k]; }

        /// <summary>A meal: stocked, and counted. True when it reaches a level (one more part is owed).</summary>
        public bool Eaten(int species, int move)
        {
            if (nStock == StockCap) { for (int k = 0; k + 1 < nStock; k++) { stockSp[k] = stockSp[k + 1]; stockMove[k] = stockMove[k + 1]; } nStock--; }
            stockSp[nStock] = species; stockMove[nStock++] = move;
            Xp++;
            if (Xp >= Need) { Xp -= Need; Level++; Owed++; return true; }
            return false;
        }

        /// <summary>What may be picked now: the species in stock, newest first, one of each, at most OfferCap; none unless a part is owed. Returns how many were written.</summary>
        public int Offer(int[] into)
        {
            if (Owed == 0) return 0;
            int n = 0;
            for (int k = nStock - 1; k >= 0 && n < OfferCap && n < into.Length; k--)
            {
                bool seen = false;
                for (int i = 0; i < n; i++) seen |= into[i] == stockSp[k];
                if (!seen) into[n++] = stockSp[k];
            }
            return n;
        }

        /// <summary>The player's pick: one part grows from the newest stocked meal of that species, which is spent, and the level with it. False: nothing owed, or none of that species in stock.</summary>
        public bool Choose(int species)
        {
            if (Owed == 0) return false;
            int at = -1;
            for (int k = nStock - 1; k >= 0; k--) if (stockSp[k] == species) { at = k; break; }
            if (at < 0) return false;
            for (int k = at; k + 1 < nStock; k++) { stockSp[k] = stockSp[k + 1]; stockMove[k] = stockMove[k + 1]; }
            nStock--; Owed--;
            if (Parts == PartDonor.Length) Array.Resize(ref PartDonor, Parts * 2);
            PartDonor[Parts++] = species;
            return true;
        }
    }
}
