// Forge.Compose tests: a design's JSON is the web's species record (compose-hex.html save()), there and back.
using System.Collections.Generic;
using Forge.Core;
using NUnit.Framework;
using F = Forge.Compose.Tests.ComposeFixtures;

namespace Forge.Compose.Tests
{
    public class DesignJsonTests
    {
        // a record as the web's Compose saves it into the world file (world.put), trimmed to what matters
        const string WebRecord = "{\"id\":\"species_butterfly-worm-remix\",\"type\":\"species\",\"version\":3,\"name\":\"Butterfly worm remix\",\"recipe\":{\"kind\":\"composed\",\"sheet\":\"sheet-butterfly-worm\"," +
            "\"edits\":{\"swap\":{\"s1\":\"P234\",\"l1\":\"P405\"},\"off\":{\"s0\":true},\"segs\":2,\"details\":true,\"look\":\"bone\"},\"layout\":[],\"placements\":[]},\"refs\":[\"part:P050\"],\"svg\":\"<svg/>\",\"source\":{\"tool\":\"Forge Compose\"}}";

        [Test]
        public void Reads_a_web_record()
        {
            var d = ComposeDesign.FromJson(WebRecord);
            Assert.IsTrue(d != null, "no design read");
            F.Same("sheet-butterfly-worm", d.sheet, "sheet"); F.Same("Butterfly worm remix", d.name, "name"); F.Same("species_butterfly-worm-remix", d.id, "id");
            F.Same("P234", d.SwapOf("s1"), "swap s1"); F.Same("P405", d.SwapOf("l1"), "swap l1"); F.Same(2, d.segs, "segs"); F.Same(true, d.details, "details");
            F.Same(true, d.off.Contains("s0"), "off s0"); F.Same("bone", d.look, "look"); F.Same(true, d.symmetry, "symmetry");
        }

        [Test]
        public void Reads_a_world_file_and_a_bare_recipe()
        {
            string world = "{\"format\":\"forge-world\",\"version\":1,\"world\":{\"id\":\"w\",\"name\":\"W\"},\"objects\":[{\"id\":\"city_a\",\"type\":\"city\",\"recipe\":{\"kind\":\"city\"}}," + WebRecord + "]}";
            var d = ComposeDesign.FromJson(world);
            Assert.IsTrue(d != null && d.sheet == "sheet-butterfly-worm", "the composed species was not found in the world file");
            F.Same(1, ComposeDesign.AllFromJson(world).Count, "designs in the world file");
            var bare = ComposeDesign.FromJson("{\"kind\":\"composed\",\"sheet\":\"sheet-koi\",\"edits\":{\"swap\":{},\"off\":{},\"segs\":-1,\"details\":false}}");
            F.Same("sheet-koi", bare.sheet, "bare sheet"); F.Same(-1, bare.segs, "bare segs"); F.Same(false, bare.details, "bare details");
            Assert.IsTrue(ComposeDesign.FromJson("{\"type\":\"species\",\"recipe\":{\"kind\":\"kit-mech\"}}") == null, "a kit mech is not a Compose sheet design");
        }

        [Test]
        public void Round_trips_with_the_web_shape()
        {
            var kit = F.Kit();
            var d = ComposeDesign.FromJson(WebRecord);
            d.TweakOf("s2", true).rot = 30; d.TweakOf("l0", true).hide = true; d.symmetry = false; d.SetLocked("s0", true); d.seed = 7; d.generation = 2;
            var placed = kit.Place(d);
            string json = d.ToRecordJson(placed);
            JsonNode n = ForgeJson.Parse(json);
            F.Same("species", n["type"].AsString, "type"); F.Same("composed", n["recipe"]["kind"].AsString, "kind"); F.Same("sheet-butterfly-worm", n["recipe"]["sheet"].AsString, "sheet");
            F.Same(placed.Count, n["recipe"]["layout"].Count, "layout entries"); F.Same(placed.Count, n["recipe"]["placements"].Count, "placement entries");
            F.Same("part:" + placed[0].part, n["refs"][0].AsString, "first ref");
            // the web reopens from sheet + edits; its keys must be there as it writes them
            var e = n["recipe"]["edits"];
            Assert.IsTrue(e["swap"].Kind == JsonKind.Object && e["off"].Kind == JsonKind.Object && e["segs"].Kind == JsonKind.Number && e["details"].Kind == JsonKind.Bool, "edits are not in the web's shape: " + e);
            var back = ComposeDesign.FromJson(json);
            F.Same(d.Key(), back.Key(), "design key"); F.Same(d.sheet, back.sheet, "sheet"); F.Same(30, (long)back.TweakOf("s2").rot, "tweak rot"); F.Same(true, back.TweakOf("l0").hide, "tweak hide");
            F.Same(false, back.symmetry, "symmetry"); F.Same(true, back.IsLocked("s0"), "lock"); F.Same(7, back.seed, "seed"); F.Same(2, back.generation, "generation");
            F.Same(true, back.off.Contains("s0"), "off"); F.Same("bone", back.look, "look");
            // a cleared cell takes its details with it; an unmirrored side cell is free
            foreach (var p in placed) { Assert.IsTrue(p.cell != "l0", "a cleared cell was placed"); if (p.side == "l") Assert.IsTrue(p.free, "symmetry off but a side part is mirrored"); }
            var world = ForgeJson.Parse(ComposeDesign.WorldFileJson("T", new List<JObj> { d.RecordJson(placed) }));
            F.Same("forge-world", world["format"].AsString, "world format"); F.Same(1, world["objects"].Count, "world objects");
        }
    }
}
