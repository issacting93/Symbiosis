// Forge.Flora.Logic: a grown plant, the record FloraGrow.grow returns on the web (packages/flora/flora-grow.js finish()).
//
// Units: thousandths of the plant's height, from its foot. Axes: x across, d back (depth), z up.
//
// lines      each line's points [x, y, x, y, ...] as whole numbers, IN ITS OWN PLANE: frame gives the plane
// frame      nine numbers a line: where the plane's origin is (x, d, z), the direction its x runs, the direction its y runs.
//            A point of the line in space is  origin + x * xdir + y * ydir.   null for a flat plant (a floor rosette), whose lines
//            are already x across and y along the ground, in thousandths of its width
// still      a line's kind: 0 a kit part or drawn shape, 1 a plain limb line (a colonised tree's wood), 2 a frame (a trellis bar).
//            null when every line is 0
// leafLine   1 for a leaf's line, 0 for wood
// limbs      each limb's centre line, five numbers a point: x, d, z, thickness, born (0..1: how far through the growing it appears)
// Lines are in the order they grew (stem first): showing the first part of the list is the plant part grown.
using System;

namespace Forge.Flora
{
    public sealed class PlantDef
    {
        public string key, name, kind, role, grown;
        public FloraValue eco, recipe;
        public string[] kit;
        public bool flat;
        public int wide, tall, segs;
        public int[][] lines;
        public float[] frame;
        public byte[] still;
        public byte[] leafLine;
        public float[][] limbs;

        /// <summary>eco.height: how many bodies tall the plant stands (a flat one: eco.size, how wide it lies).</summary>
        public double Height { get { return eco != null ? eco.Num("height", 1) : 1; } }
        public double Size { get { return eco != null ? eco.Num("size", Height) : Height; } }

        public int LeafLines { get { int n = 0; if (leafLine != null) foreach (byte b in leafLine) n += b; return n; } }
        public int LimbPoints { get { int n = 0; if (limbs != null) foreach (var m in limbs) n += m.Length / 5; return n; } }

        /// <summary>Point j of line i in space (x, d, z). A flat plant's lines lie on the ground.</summary>
        public void Point(int i, int j, out double x, out double d, out double z)
        {
            double u = lines[i][j * 2], w = lines[i][j * 2 + 1];
            if (frame == null) { x = u; d = w; z = 0; return; }
            int q = i * 9;
            x = frame[q] + u * frame[q + 3] + w * frame[q + 6];
            d = frame[q + 1] + u * frame[q + 4] + w * frame[q + 7];
            z = frame[q + 2] + u * frame[q + 5] + w * frame[q + 8];
        }

        /// <summary>Is line i a leaf whose outline closes, so that it is filled as well as drawn (FloraGPU build(): first and last point within 3).</summary>
        public bool IsFill(int i)
        {
            if (leafLine == null || leafLine[i] == 0) return false;
            int n = lines[i].Length / 2; if (n < 4) return false;
            double x0, d0, z0, x1, d1, z1; Point(i, 0, out x0, out d0, out z0); Point(i, n - 1, out x1, out d1, out z1);
            return FloraMath.Hypot(x0 - x1, d0 - d1, z0 - z1) < 3;
        }
        public int Fills { get { int n = 0; for (int i = 0; i < lines.Length; i++) if (IsFill(i)) n++; return n; } }

        double[] _bounds;
        /// <summary>The box round every line point and limb: [x0, d0, z0, x1, d1, z1].</summary>
        public double[] Bounds
        {
            get
            {
                if (_bounds != null) return _bounds;
                var b = new[] { 1e9, 1e9, 1e9, -1e9, -1e9, -1e9 };
                for (int i = 0; i < lines.Length; i++)
                    for (int j = 0; j < lines[i].Length / 2; j++) { double x, d, z; Point(i, j, out x, out d, out z); Grow(b, x, d, z); }
                if (limbs != null) foreach (var m in limbs) for (int j = 0; j + 4 < m.Length; j += 5) Grow(b, m[j], m[j + 1], m[j + 2]);
                if (b[0] > b[3]) b = new double[6];
                return _bounds = b;
            }
        }
        static void Grow(double[] b, double x, double d, double z)
        {
            if (x < b[0]) b[0] = x; if (d < b[1]) b[1] = d; if (z < b[2]) b[2] = z;
            if (x > b[3]) b[3] = x; if (d > b[4]) b[4] = d; if (z > b[5]) b[5] = z;
        }

        /// <summary>The three levels of detail's raw geometry (FloraGeometry.Build), made once. null for a plant with no lines.</summary>
        public FloraGeometry[] gpu;
    }
}
