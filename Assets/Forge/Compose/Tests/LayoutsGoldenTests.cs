// Forge.Compose tests: Bestiary Forge's Shuffle and fan expansion (the page's own functions) and the kit-creatures tool's
// expansion (the Python tool's own placements()), against Layouts.
using System.Collections.Generic;
using Forge.Core;
using NUnit.Framework;
using F = Forge.Compose.Tests.ComposeFixtures;

namespace Forge.Compose.Tests
{
    public class LayoutsGoldenTests
    {
        static LayoutItem Item(JsonNode p)
        {
            var it = new LayoutItem();
            if (p.Has("array")) { it.kind = "array"; it.part = p["array"].AsString; }
            else if (p.Has("ring")) { it.kind = "ring"; it.part = p["ring"].AsString; it.ringFromTo = p.Has("from") || p.Has("to"); if (it.ringFromTo) { it.from = p.GetDouble("from", 0); it.to = p.GetDouble("to", 360); } }
            else it.part = p["part"].AsString;
            it.x = p.GetDouble("x", it.x); it.y = p.GetDouble("y", 0); it.scale = p.GetDouble("scale", 1); it.rotate = p.GetDouble("rotate", 0);
            it.flipY = p.GetBool("flipY", false); it.free = p.GetBool("free", false);
            it.cx = p.GetDouble("cx", 200); it.cy = p.GetDouble("cy", 200); it.radius = p.GetDouble("radius", 60);
            if (it.kind != "ring") { it.from = p.GetDouble("from", -150); it.to = p.GetDouble("to", -30); }
            it.spin = p.GetDouble("spin", 0); it.taper = p.GetDouble("taper", 0); it.count = p["count"].Kind == JsonKind.Number ? p["count"].AsInt : 3;
            return it;
        }

        static void SameItems(JsonNode w, List<LayoutItem> got, string what, bool raw)
        {
            F.Same(w.Count, got.Count, what + " placements");
            for (int i = 0; i < got.Count; i++)
            {
                var x = w[i]; var g = got[i]; string at = what + " #" + i;
                F.Same(x["part"].AsString, g.part, at + " part");
                if (x.Has("x") || !raw) F.Near(x.GetDouble("x", 200), g.x, at + " x");
                F.Near(x.GetDouble("y", 0), g.y, at + " y"); F.Near(x.GetDouble("scale", 1), g.scale, at + " scale"); F.Near(x.GetDouble("rotate", 0), g.rotate, at + " rotate");
                F.Same(x.GetBool("flipY", false), g.flipY, at + " flipY");
            }
        }

        [Test]
        public void Shuffle_matches_the_web()
        {
            var kit = F.Kit();
            foreach (var c in F.Load("shuffle.json")["shuffle"].Items)
            {
                var pool = Layouts.PoolFor(kit, F.Strings(c["sheets"]));
                var ids = new List<string>(); foreach (var p in pool) ids.Add(p.id);
                F.SameList(c["pool"], ids, "shuffle pool seed " + c["seed"].AsDouble);
                SameItems(c["got"], Layouts.Shuffle(pool, (uint)c["seed"].AsDouble), "shuffle seed " + c["seed"].AsDouble, false);
            }
        }

        [Test]
        public void Fan_expansion_matches_Bestiary_Forge()
        {
            var kit = F.Kit();
            foreach (var c in F.Load("shuffle.json")["expand"].Items)
            {
                var items = new List<LayoutItem>(); foreach (var p in c["parts"].Items) items.Add(Item(p));
                SameItems(c["got"], Layouts.Expand(items, true, id => kit.Part(id) != null), "expand " + c["key"].AsString, true);
            }
        }

        [Test]
        public void Fan_and_ring_expansion_matches_the_kit_creatures_tool()
        {
            foreach (var c in F.Load("kit-creatures.json").Items)
            {
                var items = new List<LayoutItem>(); foreach (var p in c["parts"].Items) items.Add(Item(p));
                var got = Layouts.Expand(items, false);
                SameItems(c["got"], got, "kit creature " + c["key"].AsString, true);
                for (int i = 0; i < got.Count; i++) F.Same(c["got"][i].GetBool("free", false), got[i].free, "kit creature " + c["key"].AsString + " #" + i + " free");
            }
        }
    }
}
