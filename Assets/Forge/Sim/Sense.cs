// Sense: who is near whom. Ported from games/the-maw/engine/src/sense.rs. The creatures' positions are copied into
// plain columns (one entry per place in the list), and a grid over them answers "who is in this cell" without looking
// at every creature.
//
// The grid is built by a counting sort, so a cell's creatures come out in rising place order: the order the tank's
// JavaScript grid (a Map of arrays filled by index) gives, which is what lets a seed replay the same on either.
//
//   Order[Starts[c] .. Starts[c + 1]]   the creatures in cell c, where c = (gx - Gx0) + (gy - Gy0) * Cols

using System;

namespace Forge.Sim
{
    public sealed class Sense
    {
        /// <summary>More cells than this and the grid is not built (something is very far away).</summary>
        const long MaxCells = 1L << 22;

        // columns, one entry per creature, written by the caller before Build
        public double[] X = new double[0], Y = new double[0];
        public int[] Sp = new int[0];
        /// <summary>Not 0: dead or held, so it is neither counted nor counts.</summary>
        public byte[] Skip = new byte[0];
        // results
        /// <summary>How many of its own kind are within a cell's width of each creature.</summary>
        public float[] Density = new float[0];
        public int[] Order = new int[0];
        public int[] Starts = new int[1];
        public double Cell;
        public int Gx0, Gy0, Cols, Rows;
        public int N;
        int[] cellOf = new int[0], next = new int[0];

        public int Capacity => X.Length;

        /// <summary>Room for n creatures. Grows by doubling so the columns rarely move.</summary>
        public void Reserve(int n)
        {
            if (n <= Capacity) return;
            int cap = 256;
            while (cap < n) cap <<= 1;
            Array.Resize(ref X, cap); Array.Resize(ref Y, cap); Array.Resize(ref Sp, cap); Array.Resize(ref Skip, cap);
            Array.Resize(ref Density, cap); Array.Resize(ref Order, cap); Array.Resize(ref cellOf, cap);
        }

        /// <summary>Build the grid over the first n creatures. False if it cannot (a position that is not a number, or creatures spread over too many cells).</summary>
        public bool Build(int n, double cell)
        {
            N = 0;
            if (n > Capacity || !(cell > 0.0) || double.IsInfinity(cell)) return false;
            if (n == 0)
            {
                Cell = cell; Cols = 0; Rows = 0; Starts[0] = 0;
                return true;
            }
            double x0 = double.PositiveInfinity, x1 = double.NegativeInfinity, y0 = double.PositiveInfinity, y1 = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                double gx = Math.Floor(X[i] / cell), gy = Math.Floor(Y[i] / cell);
                if (double.IsNaN(gx) || double.IsInfinity(gx) || double.IsNaN(gy) || double.IsInfinity(gy)) return false;
                if (gx < x0) x0 = gx; if (gx > x1) x1 = gx; if (gy < y0) y0 = gy; if (gy > y1) y1 = gy;
            }
            if (x0 < -1e9 || x1 > 1e9 || y0 < -1e9 || y1 > 1e9) return false;
            long cols = (long)(x1 - x0) + 1, rows = (long)(y1 - y0) + 1;
            if (cols * rows > MaxCells) return false;
            int cells = (int)(cols * rows);
            Cell = cell; Gx0 = (int)x0; Gy0 = (int)y0; Cols = (int)cols; Rows = (int)rows;
            if (Starts.Length < cells + 1) { int cap = Starts.Length; while (cap < cells + 1) cap <<= 1; Starts = new int[cap]; next = new int[cap]; }
            else if (next.Length < cells) next = new int[Starts.Length];
            Array.Clear(Starts, 0, cells + 1);
            for (int i = 0; i < n; i++)
            {
                int c = (int)((long)(Math.Floor(X[i] / cell) - x0) + (long)(Math.Floor(Y[i] / cell) - y0) * cols);
                cellOf[i] = c;
                Starts[c + 1]++;
            }
            for (int c = 0; c < cells; c++) Starts[c + 1] += Starts[c];
            // fill by rising index, so each cell lists its creatures in index order
            Array.Copy(Starts, next, cells);
            for (int i = 0; i < n; i++)
            {
                int c = cellOf[i];
                Order[next[c]] = i;
                next[c]++;
            }
            N = n;
            return true;
        }

        /// <summary>The stretch of Order that holds the creatures in the cell at grid position (gx, gy): false (and an empty stretch) outside the grid.</summary>
        public bool At(long gx, long gy, out int q0, out int q1)
        {
            long cx = gx - Gx0, cy = gy - Gy0;
            if (N == 0 || cx < 0 || cy < 0 || cx >= Cols || cy >= Rows) { q0 = q1 = 0; return false; }
            int c = (int)(cx + cy * Cols);
            q0 = Starts[c]; q1 = Starts[c + 1];
            return true;
        }

        /// <summary>For each creature that is not skipped: how many others of its species, not skipped, are within one cell's width.</summary>
        public void CountDensity()
        {
            int n = N; double cell = Cell, r2 = cell * cell;
            for (int i = 0; i < n; i++)
            {
                if (Skip[i] != 0) { Density[i] = 0f; continue; }
                double fx = X[i], fy = Y[i]; int sp = Sp[i];
                long gx = (long)Math.Floor(fx / cell), gy = (long)Math.Floor(fy / cell);
                int cnt = 0;
                for (int ox = -1; ox <= 1; ox++)
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        int q0, q1;
                        if (!At(gx + ox, gy + oy, out q0, out q1)) continue;
                        for (int q = q0; q < q1; q++)
                        {
                            int j = Order[q];
                            if (j == i || Skip[j] != 0 || Sp[j] != sp) continue;
                            double dx = X[j] - fx, dy = Y[j] - fy;
                            if (dx * dx + dy * dy <= r2) cnt++;
                        }
                    }
                Density[i] = cnt;
            }
        }
    }
}
