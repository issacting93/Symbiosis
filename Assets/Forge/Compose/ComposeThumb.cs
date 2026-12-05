// Forge.Compose: line art drawn into a pixel buffer on the CPU (no camera, no GPU): the thumbnails in the Compose window and the
// bloom contact sheet. Anti-aliased one-pixel lines, a filled hexagon, and a 3 x 5 pixel label font.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Forge.Compose
{
    public sealed class ComposeCanvas
    {
        public readonly int W, H;
        public readonly Color32[] px;   // row 0 is the TOP row here; ToTexture flips it for Unity

        public ComposeCanvas(int w, int h, Color32 clear)
        {
            W = Math.Max(1, w); H = Math.Max(1, h); px = new Color32[W * H];
            for (int i = 0; i < px.Length; i++) px[i] = clear;
        }

        void Blend(int x, int y, Color32 c, float a)
        {
            if (x < 0 || y < 0 || x >= W || y >= H || a <= 0f) return;
            int i = y * W + x; var d = px[i]; a = Mathf.Clamp01(a * (c.a / 255f));
            px[i] = new Color32((byte)(d.r + (c.r - d.r) * a), (byte)(d.g + (c.g - d.g) * a), (byte)(d.b + (c.b - d.b) * a), (byte)Mathf.Max(d.a, (int)(255 * a)));
        }

        public void Fill(int x0, int y0, int w, int h, Color32 c)
        {
            for (int y = Math.Max(0, y0); y < Math.Min(H, y0 + h); y++) for (int x = Math.Max(0, x0); x < Math.Min(W, x0 + w); x++) px[y * W + x] = c;
        }

        /// <summary>An anti-aliased line (Xiaolin Wu).</summary>
        public void Line(double x0, double y0, double x1, double y1, Color32 c)
        {
            if (double.IsNaN(x0 + y0 + x1 + y1)) return;
            bool steep = Math.Abs(y1 - y0) > Math.Abs(x1 - x0);
            if (steep) { double t = x0; x0 = y0; y0 = t; t = x1; x1 = y1; y1 = t; }
            if (x0 > x1) { double t = x0; x0 = x1; x1 = t; t = y0; y0 = y1; y1 = t; }
            double dx = x1 - x0, dy = y1 - y0, g = dx < 1e-9 ? 0 : dy / dx;
            int xa = (int)Math.Floor(x0 + 0.5), xb = (int)Math.Floor(x1 + 0.5);
            int lim = steep ? H : W;
            if (xb < 0 || xa >= lim) return;
            double y = y0 + g * (xa - x0);
            for (int x = xa; x <= xb; x++, y += g)
            {
                if (x < 0 || x >= lim) continue;
                int yi = (int)Math.Floor(y); float f = (float)(y - yi);
                if (steep) { Blend(yi, x, c, 1f - f); Blend(yi + 1, x, c, f); }
                else { Blend(x, yi, c, 1f - f); Blend(x, yi + 1, c, f); }
            }
        }

        /// <summary>A polyline of flat points, moved by (ox, oy) and scaled by k.</summary>
        public void Poly(double[] pts, bool closed, double k, double ox, double oy, Color32 c)
        {
            int n = pts.Length / 2; if (n < 2) return;
            for (int i = 0; i + 1 < n; i++) Line(pts[i * 2] * k + ox, pts[i * 2 + 1] * k + oy, pts[i * 2 + 2] * k + ox, pts[i * 2 + 3] * k + oy, c);
            if (closed) Line(pts[(n - 1) * 2] * k + ox, pts[(n - 1) * 2 + 1] * k + oy, pts[0] * k + ox, pts[1] * k + oy, c);
        }

        /// <summary>A flat-top hexagon filling the box (x, y, w, h), as the web clips its cells: 25% 0, 75% 0, 100% 50%, 75% 100%, 25% 100%, 0 50%.</summary>
        public void Hex(double x, double y, double w, double h, Color32 c)
        {
            for (int py = (int)Math.Floor(y); py <= (int)Math.Ceiling(y + h); py++)
            {
                double v = (py + 0.5 - y) / h; if (v < 0 || v > 1) continue;
                double inset = 0.25 * w * Math.Abs(v - 0.5) * 2;
                int xa = (int)Math.Round(x + inset), xb = (int)Math.Round(x + w - inset);
                for (int qx = xa; qx < xb; qx++) if (qx >= 0 && qx < W && py >= 0 && py < H) px[py * W + qx] = c;
            }
        }

        // 3 x 5 glyphs, rows top to bottom, 3 bits a row
        static readonly Dictionary<char, int> Font = new Dictionary<char, int>
        {
            {'0',0x7B6F},{'1',0x2C97},{'2',0x73E7},{'3',0x73CF},{'4',0x5BC9},{'5',0x79CF},{'6',0x79EF},{'7',0x7249},{'8',0x7BEF},{'9',0x7BCF},{'A',0x7BED},{'B',0x6BAE},{'C',0x7927},
            {'D',0x6B6E},{'E',0x79E7},{'F',0x79E4},{'G',0x796F},{'H',0x5BED},{'I',0x7497},{'J',0x126F},{'K',0x5BAD},{'L',0x4927},{'M',0x5FED},{'N',0x6B6D},{'O',0x7B6F},{'P',0x7BE4},
            {'Q',0x7B79},{'R',0x7BAD},{'S',0x79CF},{'T',0x7492},{'U',0x5B6F},{'V',0x5B6A},{'W',0x5BFD},{'X',0x5AAD},{'Y',0x5A92},{'Z',0x72A7},{'-',0x01C0},{'+',0x05D0},{'=',0x0E38},
            {'.',0x0002},{':',0x0410},{'/',0x12A4},
        };

        /// <summary>A label in the 3 x 5 font, each pixel `size` wide. Lower case is drawn as upper case; unknown characters as gaps.</summary>
        public void Text(string s, int x, int y, int size, Color32 c)
        {
            if (string.IsNullOrEmpty(s)) return;
            foreach (char ch0 in s)
            {
                char ch = char.ToUpperInvariant(ch0); int bits;
                if (Font.TryGetValue(ch, out bits))
                    for (int r = 0; r < 5; r++) for (int q = 0; q < 3; q++)
                        if ((bits >> (14 - (r * 3 + q)) & 1) != 0) Fill(x + q * size, y + r * size, size, size, c);
                x += 4 * size;
            }
        }

        public static int TextWidth(string s, int size) { return string.IsNullOrEmpty(s) ? 0 : s.Length * 4 * size - size; }

        /// <summary>Line art fitted into the box (x, y, w, h) with a margin, its proportions kept. colourOf: a stroke's colour by its index (null: all `c`).</summary>
        public void Fit(IList<ArtStroke> lines, double[] bounds, int x, int y, int w, int h, int margin, Color32 c, Func<int, Color32> colourOf = null)
        {
            if (lines == null || lines.Count == 0 || bounds == null) return;
            double bw = Math.Max(1e-6, bounds[2] - bounds[0]), bh = Math.Max(1e-6, bounds[3] - bounds[1]);
            double k = Math.Min((w - 2.0 * margin) / bw, (h - 2.0 * margin) / bh);
            double ox = x + (w - bw * k) / 2 - bounds[0] * k, oy = y + (h - bh * k) / 2 - bounds[1] * k;
            for (int i = 0; i < lines.Count; i++) if (lines[i].pts != null) Poly(lines[i].pts, lines[i].closed, k, ox, oy, colourOf != null ? colourOf(i) : c);
        }

        public Texture2D ToTexture(Texture2D into = null)
        {
            var t = into != null && into.width == W && into.height == H ? into : new Texture2D(W, H, TextureFormat.RGBA32, false);
            var flipped = new Color32[px.Length];
            for (int y = 0; y < H; y++) Array.Copy(px, y * W, flipped, (H - 1 - y) * W, W);
            t.SetPixels32(flipped); t.Apply(false);
            t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear;
            return t;
        }
    }

    public static class ComposeThumb
    {
        public static readonly Color32 Tile = new Color32(15, 20, 19, 255);      // the web's --tile
        public static readonly Color32 Mint = new Color32(95, 211, 141, 255);    // the kit's line colour
        public static readonly Color32 Amber = new Color32(232, 176, 74, 255);   // what a bloom changed
        public static readonly Color32 Clear = new Color32(0, 0, 0, 0);

        /// <summary>One part's drawing, fitted into a square.</summary>
        public static ComposeCanvas Part(Forge.Kit.ForgeDatabase db, string id, int size, Color32 line, Color32 back)
        {
            var c = new ComposeCanvas(size, size, back);
            var art = ComposeUnity.Art(db, id);
            double x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9;
            foreach (var s in art) for (int i = 0; i + 1 < s.pts.Length; i += 2) { x0 = Math.Min(x0, s.pts[i]); x1 = Math.Max(x1, s.pts[i]); y0 = Math.Min(y0, s.pts[i + 1]); y1 = Math.Max(y1, s.pts[i + 1]); }
            if (x1 >= x0) c.Fit(art, new[] { x0, y0, x1, y1 }, 0, 0, size, size, Math.Max(2, size / 12), line);
            return c;
        }

        /// <summary>A whole design drawn into the box; cells in `changed` are drawn in amber.</summary>
        public static void Design(ComposeCanvas c, Forge.Kit.ForgeDatabase db, ComposeDesign d, int x, int y, int w, int h, int margin, ICollection<string> changed = null)
        {
            var kit = ComposeUnity.Kit(db); var placed = kit.Place(d); var b = kit.Bounds(placed);
            foreach (var p in placed)
            {
                var one = new List<Placed> { p };
                var lines = ComposeRig.PlanLines(one, kit.Part, id => ComposeUnity.Art(db, id));
                c.Fit(lines, b, x, y, w, h, margin, changed != null && p.role == "cell" && changed.Contains(p.cell) ? Amber : Mint);
            }
        }
    }
}
