// The chain: pod, crawler, spore, parasite (ecology-diet.js chain, setPods, sporeOut, infest, clear).
// Sealed pods sit on the floor. A crawler (a claw or leg frame, down near the floor) that stays beside one works it
// open; it lets out spores that drift up; a small or mid creature that is hungry enough (or the one played by hand)
// and touches one carries the parasite: a trait slot gone, upkeep x 1.5, speed x 1.2, and a tug back toward the
// nearest pod, until its time runs out, three meals have gone through it, or three dashes shake it off. Leaving, it
// lets out two spores where it is.

using System;

namespace Forge.Sim.Diet
{
    public sealed partial class DietLayer
    {
        // ---- pods ----
        public int PodCount;
        public double[] PodX = new double[0], PodY = new double[0], PodZ = new double[0], PodWork = new double[0], PodReseal = new double[0];
        public byte[] PodOpen = new byte[0];
        /// <summary>Who last worked at it: a slot (go by PodById), -1 nobody yet.</summary>
        public int[] PodBy = new int[0]; public uint[] PodById = new uint[0];
        // ---- spores ----
        public int SporeCount;
        public double[] SporeX = new double[64], SporeY = new double[64], SporeZ = new double[64], SporeVx = new double[64], SporeVy = new double[64], SporeLife = new double[64];

        /// <summary>Lay the pods (setPods): n spots on the floor, z the floor in the tank's depth fraction (the web's default 0.93). The spores there were are gone.</summary>
        public void SetPods(double[] x, double[] y, int n, double z = 0.93)
        {
            if (PodX.Length < n) { PodX = new double[n]; PodY = new double[n]; PodZ = new double[n]; PodWork = new double[n]; PodReseal = new double[n]; PodOpen = new byte[n]; PodBy = new int[n]; PodById = new uint[n]; }
            PodCount = n;
            for (int k = 0; k < n; k++) { PodX[k] = x[k]; PodY[k] = y[k]; PodZ[k] = EcoMath.Or(z, 0.93); PodOpen[k] = 0; PodWork[k] = 0.0; PodReseal[k] = 0.0; PodBy[k] = -1; PodById[k] = 0; }
            SporeCount = 0;
        }

        bool Crawler(int f)
        {
            return !Dead(f) && !Caught(f) && !Guest(f) && Has[f] != 0 && (Frame[f] == Data.Claw || Frame[f] == Data.Leg) && W.R.Z[f] > 0.75;
        }

        void SporeOut(double x, double y, double z, int n)
        {
            for (int i = 0; i < n; i++)
            {
                double a = Rnd() * 6.283, v = W.Config.Size * (0.15 + Rnd() * 0.25);
                if (SporeCount == SporeX.Length)
                {
                    int c = SporeCount * 2;
                    Array.Resize(ref SporeX, c); Array.Resize(ref SporeY, c); Array.Resize(ref SporeZ, c); Array.Resize(ref SporeVx, c); Array.Resize(ref SporeVy, c); Array.Resize(ref SporeLife, c);
                }
                int k = SporeCount++;
                SporeX[k] = x; SporeY[k] = y; SporeZ[k] = z; SporeVx[k] = EcoMath.Cos(a) * v; SporeVy[k] = EcoMath.Sin(a) * v; SporeLife[k] = Rules.SporeLife;
            }
        }

        /// <summary>The creature in slot f takes a parasite (infest): if its traits no longer fit its slots the last one taken goes. byHand: not from a spore.</summary>
        public void Infest(int f, bool byHand = true)
        {
            if (Has[f] == 0) return;
            Para[f] = 1; ParaT[f] = Rules.ParaLife; ParaMeals[f] = 0; ParaShake[f] = 0;
            Fx[f] = FxGraft; FxT[f] = 0.0; FxDur[f] = 0.9; W.R.Gulp[f] = 1.0;
            if (TraitN[f] > SlotsOf(f)) { int t = Traits[f * TraitCap + TraitN[f] - 1]; TraitN[f]--; Note(DietEventKind.TraitLost, f, t, -1, 1); }
            Rebuild(f); Settle(f);
            Note(DietEventKind.Parasite, f, 0, -1, byHand ? 1 : 0);
        }

        // why: 0 its time, 1 its meals, 2 shaken off
        void Clear(int f, int why)
        {
            Para[f] = 0;
            Rebuild(f); Settle(f);
            SporeOut(W.R.X[f], W.R.Y[f], W.R.Z[f], 2);
            Note(DietEventKind.ParasiteOut, f, 0, -1, why);
        }

        void Chain(double dt, double maxSp)
        {
            var r = W.R; var c = W.Config;
            for (int k = 0; k < PodCount; k++)
            {
                if (PodOpen[k] != 0) { PodReseal[k] -= dt; if (PodReseal[k] <= 0.0) { PodOpen[k] = 0; PodWork[k] = 0.0; } continue; }
                int by = Nearest(PodX[k], PodY[k], c.Size * 3.0, Pick.PodCrawler, -1, PodX[k], PodY[k], 0.0);
                if (by < 0) { PodWork[k] = EcoMath.Max(0.0, PodWork[k] - dt * 0.5); continue; }
                PodWork[k] += dt; PodBy[k] = by; PodById[k] = r.Id[by];
                if (PodWork[k] >= Rules.PodCrack)
                {
                    PodOpen[k] = 1; PodReseal[k] = Rules.PodReseal;
                    SporeOut(PodX[k], PodY[k], PodZ[k], Rules.PodSpores);
                    Energy[by] = EcoMath.Min(Rules.EnergyCap, Energy[by] + Rules.CrackEnergy);
                    Note(DietEventKind.Crack, by, k);
                }
            }
            for (int i = SporeCount - 1; i >= 0; i--)
            {
                SporeLife[i] -= dt; SporeX[i] += SporeVx[i] * dt; SporeY[i] += SporeVy[i] * dt;
                double damp = 1.0 - EcoMath.Min(1.0, dt * 0.6);
                SporeVx[i] *= damp; SporeVy[i] *= damp;
                SporeZ[i] = EcoMath.Max(0.35, SporeZ[i] - dt * 0.035);   // it rises
                int host = Nearest(SporeX[i], SporeY[i], c.Size * 2.5, Pick.SporeHost, -1, SporeX[i], SporeY[i], SporeZ[i]);
                if (host >= 0) Infest(host, false);
                if (host >= 0 || SporeLife[i] <= 0.0)
                {
                    int n = --SporeCount;
                    for (int k = i; k < n; k++) { SporeX[k] = SporeX[k + 1]; SporeY[k] = SporeY[k + 1]; SporeZ[k] = SporeZ[k + 1]; SporeVx[k] = SporeVx[k + 1]; SporeVy[k] = SporeVy[k + 1]; SporeLife[k] = SporeLife[k + 1]; }
                }
            }
            // the parasite: faster, hungrier, and it tugs its host back toward the pods; it goes after a while or when three meals have gone through
            for (int p = 0; p < W.N; p++)
            {
                int f = W.Ord[p];
                if (Has[f] == 0 || Para[f] == 0 || Dead(f)) continue;
                ParaT[f] -= dt;
                if (ParaT[f] <= 0.0) { Clear(f, 0); continue; }
                if (ParaMeals[f] >= Rules.ParaMeals) { Clear(f, 1); continue; }
                if (Caught(f) || PodCount == 0) continue;
                int best = -1; double bd = 1e12;
                for (int k = 0; k < PodCount; k++) { double ex = PodX[k] - r.X[f], ey = PodY[k] - r.Y[f], dd = ex * ex + ey * ey; if (dd < bd) { bd = dd; best = k; } }
                double dist = EcoMath.Or(Math.Sqrt(bd), 1.0);
                if (dist > c.Size) { r.Vx[f] += (PodX[best] - r.X[f]) / dist * maxSp * Rules.ParaTug * dt * 3.0; r.Vy[f] += (PodY[best] - r.Y[f]) / dist * maxSp * Rules.ParaTug * dt * 3.0; }
            }
        }
    }
}
