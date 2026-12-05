// The tank's own extras the page ran in its upkeep, which the swimmers' World leaves to whoever owns the rules
// (ecology-sim.js eatCarcasses, applyEvolutions, stepCarcasses, pickTier1). They are not the diet's (they run with the
// rules off too), but they are what moves a creature along its chain as it eats, and the diet reads the result.
//
//   A creature whose tank meals (CreatureRows.Meals: every swallow and every catch) reach its species' number
//   becomes the next species of its chain: its meals start again, it fades in a little larger (x 1.08), and one of
//   its old species is put down to be born in 4 to 10 seconds. At the end of a chain it dies instead, leaves a
//   carcass that sinks for 20 seconds, and 2 to 4 of the smallest species are born in its place.
//   Scavengers (wisp, pincer, carapace-strider, plated-scavenger) that touch a carcass eat it: one tank meal.

using System;

namespace Forge.Sim.Diet
{
    public sealed partial class DietLayer
    {
        public int CarcassCount;
        public double[] CarcassX = new double[16], CarcassY = new double[16], CarcassZ = new double[16], CarcassLife = new double[16];
        /// <summary>Evolutions and carcasses run (the tank's own; they do not stop with the rules).</summary>
        public bool Evolutions = true;

        // ---- riders (ecology-sim.js steerHostBlock): a species with hosts (the leech) finds the nearest and keeps beside its middle ----
        int[] rideHost = new int[0]; uint[] rideId = new uint[0];
        /// <summary>The creature the rider in slot s keeps beside (-1: none).</summary>
        public int RideHostOf(int s) { return s < rideHost.Length && rideHost[s] >= 0 && W.R.Id[rideHost[s]] == rideId[s] ? rideHost[s] : -1; }

        /// <summary>IHost.Ride as the page answered it: add to the force on f, and set its ZGoalHost.</summary>
        internal void Ride(int f, ref double fx, ref double fy)
        {
            var r = W.R; int n = W.Species.Count, sp = r.Species[f];
            if (rideHost.Length < r.Capacity) { int old = rideHost.Length; Array.Resize(ref rideHost, r.Capacity); Array.Resize(ref rideId, r.Capacity); for (int k = old; k < rideHost.Length; k++) rideHost[k] = -1; }
            int h = rideHost[f];
            if (h >= 0 && (r.Id[h] != rideId[f] || Data.HostSet[sp * n + r.Species[h]] == 0)) h = rideHost[f] = -1;
            double dt = W.StepDt;
            if (h < 0 || Rnd() < dt * 0.05)
            {
                double bl0 = W.BodyLength(f);
                int best = Nearest(r.X[f], r.Y[f], EcoMath.Or(W.Beh.B[r.Bid[f] * BehaviourTable.Stride + BehaviourTable.Sight], 8.0) * bl0 * World.WorldScale * r.SightMul[f], Pick.RideHost, sp, 0.0, 0.0, 0.0);
                if (best >= 0) { h = rideHost[f] = best; rideId[f] = r.Id[best]; }
            }
            if (h < 0) { r.ZGoalHost[f] = double.NaN; return; }
            const int K = CreatureRows.K;
            double bl = W.BodyLength(f), hl = W.BodyLength(h), maxSp = W.MaxSpeed, seed = r.Seed[f];
            int m = (K >> 1) - 2 + (int)Math.Floor((seed % 1.0) * 4.0); double sd = seed % 2.0 < 1.0 ? -1.0 : 1.0;
            int ch = h * K * 2;
            double px = r.Chain[ch + m * 2], py = r.Chain[ch + m * 2 + 1], tx = r.Chain[ch + (m + 1) * 2] - px, ty = r.Chain[ch + (m + 1) * 2 + 1] - py, tl = EcoMath.Or(EcoMath.HypotJs(tx, ty), 1.0);
            double off = 0.16 * (1.0 - 0.55 * EcoMath.Or(r.Hide[f], 0.0));
            double gx2 = px - ty / tl * hl * off * sd, gy2 = py + tx / tl * hl * off * sd;
            double dx = gx2 - r.X[f], dy = gy2 - r.Y[f], d = EcoMath.Or(EcoMath.HypotJs(dx, dy), 1.0);
            fx += (dx / d * maxSp * EcoMath.Min(1.5, d / (bl * 0.5)) + r.Vx[h] - r.Vx[f]) * 1.6; fy += (dy / d * maxSp * EcoMath.Min(1.5, d / (bl * 0.5)) + r.Vy[h] - r.Vy[f]) * 1.6;
            r.ZGoalHost[f] = r.Z[h];
        }

        void DropCarcass(double x, double y, double z)
        {
            if (CarcassCount == CarcassX.Length) { int c = CarcassCount * 2; Array.Resize(ref CarcassX, c); Array.Resize(ref CarcassY, c); Array.Resize(ref CarcassZ, c); Array.Resize(ref CarcassLife, c); }
            int k = CarcassCount++;
            CarcassX[k] = x; CarcassY[k] = y; CarcassZ[k] = z; CarcassLife[k] = 20.0;
        }
        void CutCarcass(int i)
        {
            int n = --CarcassCount;
            for (int k = i; k < n; k++) { CarcassX[k] = CarcassX[k + 1]; CarcassY[k] = CarcassY[k + 1]; CarcassZ[k] = CarcassZ[k + 1]; CarcassLife[k] = CarcassLife[k + 1]; }
        }

        int PickTier1()
        {
            var w = Data.Tier1Weight; int n = w.Length;
            double total = 0.0;
            for (int i = 0; i < n; i++) total += w[i];
            double x = Rnd() * total;
            for (int i = 0; i < n; i++) { x -= w[i]; if (x <= 0.0) return Data.Tier1[i]; }
            return Data.Tier1[n - 1];
        }

        /// <summary>The page's phUpkeep before the dead leave: carcasses eaten, evolutions, carcasses sinking. DietHost calls it from World.Step.</summary>
        internal void TankUpkeep(double dt)
        {
            if (!Evolutions) return;
            var r = W.R; var D = Data; var cfg = W.Config;
            Reserve(r.Capacity);
            // eatCarcasses
            if (CarcassCount > 0)
                for (int p = 0; p < W.N; p++)
                {
                    int s = W.Ord[p];
                    if (Dead(s) || !D.CarcassEater[r.Species[s]] || CarcassCount == 0) continue;
                    double reach = W.BodyLength(s) * 0.45;
                    for (int i = CarcassCount - 1; i >= 0; i--)
                    {
                        double dx = CarcassX[i] - r.X[s], dy = CarcassY[i] - r.Y[s], dz = (CarcassZ[i] - r.Z[s]) * cfg.Dz;
                        if (dx * dx + dy * dy < reach * reach && Math.Abs(dz) < 0.3)
                        {
                            CutCarcass(i); r.Meals[s]++; r.Gulp[s] = 1.0; r.Full[s] = EcoMath.Max(r.Full[s], 1.0);
                            Note(DietEventKind.Scavenged, s);
                            break;
                        }
                    }
                }
            // applyEvolutions
            for (int p = 0; p < W.N; p++)
            {
                int s = W.Ord[p];
                if (Dead(s)) continue;
                int sp = r.Species[s];
                if (!D.Evolves[sp] || r.Meals[s] < D.EvolveMeals[sp]) continue;
                int e0 = D.EvolveStart[sp], en = D.EvolveStart[sp + 1] - e0;
                if (en == 0)
                {
                    r.Skip[s] |= SkipBits.Dead; r.NoRespawn[s] = 1; DropCarcass(r.X[s], r.Y[s], r.Z[s]);
                    int n = 2 + (int)Math.Floor(Rnd() * 3.0);
                    for (int i = 0; i < n; i++) { int born = PickTier1(); W.AddPending(born, 1.0 + Rnd() * (4.0 - 1.0)); }
                    Note(DietEventKind.EvolvedOut, s, n);
                    continue;
                }
                int next = D.EvolveNext[e0 + (int)Math.Floor(Rnd() * en)];
                r.Species[s] = next; r.Meals[s] = 0; r.Fade[s] = 0.0; r.Scale[s] *= 1.08;
                if (r.Bid[s] == sp) r.Bid[s] = next;
                W.AddPending(sp, 4.0 + Rnd() * (10.0 - 4.0));
                Note(DietEventKind.Evolved, s, sp);
            }
            // stepCarcasses
            for (int i = 0; i < CarcassCount; i++) { CarcassZ[i] = EcoMath.Min(1.0, CarcassZ[i] + dt * 0.05); CarcassLife[i] -= dt; }
            for (int i = CarcassCount - 1; i >= 0; i--) if (!(CarcassLife[i] > 0.0)) CutCarcass(i);
        }
    }
}
