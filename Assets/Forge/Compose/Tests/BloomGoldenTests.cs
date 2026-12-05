// Forge.Compose tests: the bloom (packages/ui/bloom.js) against the web's own answers.
using System.Collections.Generic;
using Forge.Core;
using NUnit.Framework;
using F = Forge.Compose.Tests.ComposeFixtures;

namespace Forge.Compose.Tests
{
    public class BloomGoldenTests
    {
        static double? Opt(JsonNode o, string k) { return o[k].Kind == JsonKind.Number ? (double?)o[k].AsDouble : null; }

        [Test]
        public void Layout_matches_the_web()
        {
            foreach (var c in F.Load("bloom.json")["layout"].Items)
            {
                var o = c["opts"]; var lo = new LayoutOptions { mode = o.GetString("mode", "full"), radius = Opt(o, "radius"), dir = Opt(o, "dir"), span = Opt(o, "span"), node = Opt(o, "node") };
                if (o["cell"].Kind == JsonKind.Array) lo.cell = new[] { o["cell"][0].AsDouble, o["cell"][1].AsDouble };
                if (o["bounds"].Kind == JsonKind.Object) lo.bounds = new BloomBounds { w = o["bounds"]["w"].AsDouble, h = o["bounds"]["h"].AsDouble, pad = Opt(o["bounds"], "pad"), node = Opt(o["bounds"], "node") };
                var L = Bloom.Layout(c["n"].AsInt, c["cx"].AsDouble, c["cy"].AsDouble, lo); var g = c["got"];
                string what = "layout " + lo.mode + " n=" + c["n"].AsInt;
                F.Near(g["cx"].AsDouble, L.cx, what + " cx"); F.Near(g["cy"].AsDouble, L.cy, what + " cy"); F.Near(g["radius"].AsDouble, L.radius, what + " radius");
                F.Same(g["points"].Count, L.points.Length, what + " points");
                for (int i = 0; i < L.points.Length; i++)
                {
                    F.Near(g["points"][i]["x"].AsDouble, L.points[i].x, what + " x" + i); F.Near(g["points"][i]["y"].AsDouble, L.points[i].y, what + " y" + i);
                    F.Near(g["points"][i]["angle"].AsDouble, L.points[i].angle, what + " angle" + i);
                }
                if (g.Has("from")) { F.Near(g["from"].AsDouble, L.from, what + " from"); F.Near(g["to"].AsDouble, L.to, what + " to"); }
            }
        }

        [Test]
        public void Rank_and_dispersion_match_the_web()
        {
            int n = 0;
            foreach (var c in F.Load("bloom.json")["rank"].Items)
            {
                var boxes = new Dictionary<string, BloomBox>(); var ids = new List<string>();
                foreach (var it in c["items"].Items)
                {
                    string id = it["id"].AsString; ids.Add(id);
                    boxes[id] = new BloomBox(it["w"].AsDouble, it["h"].AsDouble, it.GetDouble("ink", 0), it["family"].Kind == JsonKind.String ? it["family"].AsString : null);
                }
                var o = c["opts"]; var ro = new RankOptions { limit = o["limit"].Kind == JsonKind.Number ? o["limit"].AsInt : 0, spread = Opt(o, "spread") };
                if (o["keep"].Kind == JsonKind.Array) ro.keep = F.Strings(o["keep"]);
                if (o.Has("aspect")) ro.weights = new BloomWeights { aspect = o["aspect"].AsDouble, size = o["size"].AsDouble, ink = o["ink"].AsDouble, family = o["family"].AsDouble };
                string cur = c["cur"].AsString;
                for (int i = 0; i < ids.Count; i++) F.Near(c["d"][i].AsDouble, Bloom.ShapeDistance(boxes[cur], boxes[ids[i]], ro.weights), "rank " + n + " distance " + i, 1e-12);
                F.SameList(c["got"], Bloom.Rank(ids, cur, boxes[cur], id => boxes[id], ro), "rank " + n);
                n++;
            }
        }

        [Test]
        public void Honeycomb_matches_the_web()
        {
            var j = F.Load("kit.json")["honey"];
            var a = Bloom.Honey(19, 208, 225); var b = Bloom.Honey(7);
            for (int i = 0; i < 19; i++) { F.Near(j[0][i][0].AsDouble, a[i][0], "honey x" + i); F.Near(j[0][i][1].AsDouble, a[i][1], "honey y" + i); }
            for (int i = 0; i < 7; i++) { F.Near(j[1][i][0].AsDouble, b[i][0], "honey7 x" + i); F.Near(j[1][i][1].AsDouble, b[i][1], "honey7 y" + i); }
        }

        [Test]
        public void ToFixed_rounds_as_JavaScript_does()
        {
            foreach (var c in F.Load("bloom.json")["toFixed"].Items)
            {
                double x = c[0].AsDouble, want = c[2].AsDouble, got = ComposeDesign.ToFixed(x, c[1].AsInt);
                F.Checked++;
                if (want != got) Assert.Fail("toFixed(" + x.ToString("R") + ", " + c[1].AsInt + "): web " + want.ToString("R") + ", here " + got.ToString("R"));
            }
        }
    }
}
