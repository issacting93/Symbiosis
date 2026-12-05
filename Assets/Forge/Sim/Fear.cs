// Fear: which hunters could matter to a creature, and what they do to its steering. Ported from
// games/the-maw/engine/src/fear.rs (the notes, the grid, `query`, and `weigh`, which is the fear loop of ecology-sim.js
// phSteer operation for operation). Steering used to weigh every hunter in the tank for every creature; this hands it
// only the ones near enough.
//
// A hunter that chases matters within three neighbour radii. One that stings matters within its sting's reach of the
// furthest point of its body, and one that lures within its lure's reach, both of which depend on the creature asking;
// those few are kept in a short list and tested one by one. The answer is a list of hunter numbers in rising order
// (the order steering weighs them in), and may hold a few too many but never too few: steering's own tests decide.
//
// The notes themselves (one entry per hunter) are written by World.NoteHunters, which is the page's hunterCache.

using System;

namespace Forge.Sim
{
    public sealed class Fear
    {
        public const byte Chases = 0, Stings = 1, Lures = 2;
        /// <summary>Numbers per hunter in Body: seven points down its body, x then y, for a sting.</summary>
        public const int BodyStride = 14;

        // one entry per hunter, written before Build
        public double[] X = new double[0], Y = new double[0];
        public byte[] Kind = new byte[0];
        /// <summary>Stings: its sting's reach plus its body's. Lures: its lure's reach, before the asker's own weakness for lures.</summary>
        public double[] A = new double[0];
        /// <summary>Lures: how far ahead of it the lure hangs.</summary>
        public double[] B = new double[0];
        // what Weigh reads of each hunter, as it stood when the hunters were noted
        public int[] Sp = new int[0];
        public double[] Hl = new double[0], Sting = new double[0], Lure = new double[0], Ang = new double[0], DashT = new double[0], Alert = new double[0], Cloak = new double[0];
        /// <summary>Not 0: it can pass for other species, so the host is asked whether it passes for this one.</summary>
        public byte[] Mimic = new byte[0];
        public double[] Body = new double[0];
        /// <summary>The slot of each hunter, as they were last noted.</summary>
        public int[] Hs = new int[0];
        /// <summary>How many hunters are noted.</summary>
        public int N;
        // what Weigh found: the force, the threat, and the way to flee
        public double Fx, Fy, Threat, FlX, FlY;
        /// <summary>The answer to the last Query: Out[0 .. OutN].</summary>
        public int[] Out = new int[0];
        public int OutN;

        readonly Sense grid = new Sense();
        int[] wide = new int[0];
        int nWide;
        double r3;
        bool gridded;

        /// <summary>The distance within which a hunter matters, with a little slack for rounding.</summary>
        static double Slack(double far) => far * 1.001 + 1.0;

        public int Capacity => X.Length;

        public void Reserve(int n)
        {
            if (n <= Capacity) return;
            int cap = 64;
            while (cap < n) cap <<= 1;
            Array.Resize(ref X, cap); Array.Resize(ref Y, cap); Array.Resize(ref Kind, cap); Array.Resize(ref A, cap); Array.Resize(ref B, cap);
            Array.Resize(ref Out, cap); Array.Resize(ref wide, cap);
            Array.Resize(ref Hl, cap); Array.Resize(ref Sting, cap); Array.Resize(ref Lure, cap); Array.Resize(ref Ang, cap);
            Array.Resize(ref DashT, cap); Array.Resize(ref Alert, cap); Array.Resize(ref Cloak, cap);
            Array.Resize(ref Sp, cap); Array.Resize(ref Mimic, cap); Array.Resize(ref Body, cap * BodyStride);
            int was = Hs.Length;
            Array.Resize(ref Hs, cap);
            for (int k = was; k < cap; k++) Hs[k] = -1;
            grid.Reserve(cap);
        }

        /// <summary>Note the first n hunters. r3 is three neighbour radii.</summary>
        public void Build(int n, double r3)
        {
            if (n > Capacity) n = Capacity;
            N = n;
            this.r3 = r3;
            nWide = 0;
            for (int k = 0; k < n; k++)
            {
                grid.X[k] = X[k]; grid.Y[k] = Y[k];
                if (Kind[k] != Chases) wide[nWide++] = k;
            }
            // a cell as wide as a chaser's reach, so the nine cells around a creature hold every chaser that could matter
            gridded = grid.Build(n, Slack(r3));
        }

        bool Within(int k, double x, double y, double far)
        {
            double ux = x - X[k], uy = y - Y[k];
            return !(ux * ux + uy * uy > far * far);
        }

        /// <summary>The hunters that could matter to a creature at (x, y) of body length bl, in rising order, into Out. `lured` is how much more than most it is drawn to a lure (1 for most).</summary>
        public int Query(double x, double y, double bl, double lured)
        {
            OutN = 0;
            double far0 = Slack(r3);
            if (gridded)
            {
                double cell = grid.Cell;
                double gx = Math.Floor(x / cell), gy = Math.Floor(y / cell);
                if (!double.IsNaN(gx) && !double.IsNaN(gy) && Math.Abs(gx) < 1e12 && Math.Abs(gy) < 1e12)
                {
                    for (int oy = -1; oy <= 1; oy++)
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int q0, q1;
                            if (!grid.At((long)gx + ox, (long)gy + oy, out q0, out q1)) continue;
                            for (int q = q0; q < q1; q++)
                            {
                                int k = grid.Order[q];
                                if (Kind[k] == Chases && Within(k, x, y, far0)) Out[OutN++] = k;
                            }
                        }
                }
                for (int w = 0; w < nWide; w++)
                {
                    int k = wide[w];
                    double far = Kind[k] == Stings ? bl * 0.6 + A[k] : EcoMath.Max(r3, A[k] * lured + B[k]);
                    if (Within(k, x, y, Slack(far))) Out[OutN++] = k;
                }
                // rising order (a handful at most: an insertion sort, in place)
                for (int a = 1; a < OutN; a++)
                {
                    int v = Out[a], b = a - 1;
                    while (b >= 0 && Out[b] > v) { Out[b + 1] = Out[b]; b--; }
                    Out[b + 1] = v;
                }
            }
            else
            {
                // no grid (a hunter somewhere that is not a number): every hunter, as it used to be
                for (int k = 0; k < N; k++) Out[OutN++] = k;
            }
            return OutN;
        }

        /// <summary>The creature that is weighing its hunters.</summary>
        public struct Prey
        {
            public double X, Y;
            public int Sp;
            public double Bl;
            /// <summary>How much more than most it is drawn to a lure (1 for most).</summary>
            public double Lured;
            /// <summary>A swimmer walking the floor with its head down: it notices a hunter late.</summary>
            public bool HeadDown;
            /// <summary>The neighbour radius.</summary>
            public double R;
            public double MaxF;
            /// <summary>The host has its own say on who fears whom (asked of hunters its species does not already flee).</summary>
            public bool HostFears;
        }

        /// <summary>Who answers what the notes cannot: does the creature now steering fear hunter k, and does hunter k pass for its kind.</summary>
        public interface IAsk
        {
            bool Fears(int k);
            bool Mimics(int k);
        }

        /// <summary>What the hunters near a creature do to its steering, over the hunters Query finds. (fx, fy) is the force so far; the answer goes to Fx, Fy, Threat, FlX, FlY. `predators` is SpeciesTable.Predators.</summary>
        public void Weigh(in Prey p, double fx, double fy, byte[] predators, int species, IAsk ask)
        {
            int near = Query(p.X, p.Y, p.Bl, p.Lured);
            double threat = 0.0, flX = 0.0, flY = 0.0;
            for (int q = 0; q < near; q++)
            {
                int k = Out[q];
                double hx = X[k], hy = Y[k];
                bool flees = p.Sp < species && Sp[k] >= 0 && Sp[k] < species && predators[p.Sp * species + Sp[k]] != 0;
                if (!flees)
                {
                    if (!p.HostFears) continue;
                    double ex = p.X - hx, ey = p.Y - hy;
                    if (ex * ex + ey * ey > 9.0 * p.R * p.R || !ask.Fears(k)) continue;
                }
                if (Mimic[k] != 0 && ask.Mimics(k)) continue;   // it looks like one of them: no reason to run
                double dx = p.X - hx, dy = p.Y - hy;
                double d = EcoMath.Or(EcoMath.Hypot(dx, dy), 1.0);
                double hl = Hl[k];
                double sting = Sting[k], lure = Lure[k];
                if (sting != 0.0 && !double.IsNaN(sting))
                {
                    // the nearest point of its body
                    double dm = 1e9, qx = 0.0, qy = 0.0;
                    for (int b = 0; b < BodyStride / 2; b++)
                    {
                        double ex = p.X - Body[k * BodyStride + b * 2], ey = p.Y - Body[k * BodyStride + b * 2 + 1];
                        double e = EcoMath.Hypot(ex, ey);
                        if (e < dm) { dm = e; qx = ex; qy = ey; }
                    }
                    double rs = p.Bl * 0.6 + hl * 0.12 * sting;
                    if (dm < rs)
                    {
                        double w = 1.0 - dm / rs;
                        fx += qx / EcoMath.Or(dm, 1.0) * p.MaxF * 2.0 * w;
                        fy += qy / EcoMath.Or(dm, 1.0) * p.MaxF * 2.0 * w;
                        threat = EcoMath.Max(threat, w * 0.6);
                        flX += qx / EcoMath.Or(dm, 1.0) * w;
                        flY += qy / EcoMath.Or(dm, 1.0) * w;
                    }
                    continue;
                }
                if (lure != 0.0 && !double.IsNaN(lure) && DashT[k] <= 0.0)
                {
                    // a lure hangs ahead of it and draws the creature in
                    double lx = hx + EcoMath.Cos(Ang[k]) * hl * 0.35, ly = hy + EcoMath.Sin(Ang[k]) * hl * 0.35;
                    double ld = EcoMath.Or(EcoMath.Hypot(lx - p.X, ly - p.Y), 1.0);
                    double lr = lure * hl * p.Lured;
                    if (ld < lr)
                    {
                        double w = (1.0 - ld / lr) * p.Lured;
                        fx += (lx - p.X) / ld * p.MaxF * 0.7 * w;
                        fy += (ly - p.Y) / ld * p.MaxF * 0.7 * w;
                    }
                    continue;
                }
                double rf = p.R * (DashT[k] > 0.0 || Alert[k] > 0.5 ? 3.0 : 1.8) * (Cloak[k] > 0.6 ? 0.4 : 1.0) * (p.HeadDown ? 0.45 : 1.0);
                if (d < rf)
                {
                    double w = 1.0 - d / rf;
                    fx += dx / d * p.MaxF * 2.2 * w;
                    fy += dy / d * p.MaxF * 2.2 * w;
                    threat = EcoMath.Max(threat, w);
                    flX += dx / d * w;
                    flY += dy / d * w;
                }
            }
            Fx = fx; Fy = fy; Threat = threat; FlX = flX; FlY = flY;
        }
    }
}
