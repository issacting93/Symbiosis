// Forge.Specimen tests: the pure logic behind the Specimen window — editing a look or a shape in memory (Forge.Kit.ForgeEdit), the
// Shape tab's stages (SpecimenEdit), and the meshes made for them (SpeciesMeshBuilder). No asset database and no rendering, so the
// same file runs in Unity's Test Runner (Edit Mode) and in a console harness under mono.
//
// Data: Assets/Forge/Data under the working directory (the Unity project root), or the folder named by FORGE_DATA.
// The two tests that compare against the web's own source (packages/render/shape-panel.js, Specimen.html) need the web repository:
// set FORGE_WEB_REPO to its root; without it they are skipped (Assert.Ignore).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Forge.Core;
using Forge.Kit;
using NUnit.Framework;

namespace Forge.Specimen.Tests
{
    static class Fixtures
    {
        public static string DataDir()
        {
            string d = Environment.GetEnvironmentVariable("FORGE_DATA");
            return string.IsNullOrEmpty(d) ? Path.Combine("Assets", "Forge", "Data") : d;
        }

        public static JsonNode Json(string relative)
        {
            string p = Path.Combine(DataDir(), relative);
            if (!File.Exists(p)) throw new FileNotFoundException("Forge data not found: " + Path.GetFullPath(p) + " (run from the Unity project root, or set FORGE_DATA)");
            return ForgeJson.Parse(File.ReadAllText(p));
        }

        public static string Web(string relative)
        {
            string root = Environment.GetEnvironmentVariable("FORGE_WEB_REPO");
            if (string.IsNullOrEmpty(root) || !File.Exists(Path.Combine(root, relative))) return null;
            return File.ReadAllText(Path.Combine(root, relative));
        }

        /// <summary>A JSON value into one of the data classes, by field name (what JsonUtility does in the editor).</summary>
        public static object To(Type t, JsonNode n)
        {
            if (t == typeof(string)) return n.Kind == JsonKind.String ? n.AsString : "";
            if (t == typeof(float)) return n.AsFloat;
            if (t == typeof(double)) return n.AsDouble;
            if (t == typeof(int)) return n.AsInt;
            if (t == typeof(long)) return (long)n.AsDouble;
            if (t == typeof(bool)) return n.AsBool;
            if (t.IsArray)
            {
                var et = t.GetElementType(); var a = Array.CreateInstance(et, n.Count);
                for (int i = 0; i < n.Count; i++) a.SetValue(To(et, n[i]), i);
                return a;
            }
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
            {
                var et = t.GetGenericArguments()[0]; var l = (IList)Activator.CreateInstance(t);
                for (int i = 0; i < n.Count; i++) l.Add(To(et, n[i]));
                return l;
            }
            var o = Activator.CreateInstance(t);
            if (n.Kind != JsonKind.Object) return o;
            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (n.Has(f.Name)) f.SetValue(o, To(f.FieldType, n[f.Name]));
            return o;
        }

        public static T To<T>(JsonNode n) { return (T)To(typeof(T), n); }

        public static List<LookData> Looks()
        {
            var r = new List<LookData>();
            foreach (var l in Json("looks.json")["looks"].Items) r.Add(To<LookData>(l));
            return r;
        }

        public static SpeciesData Species(string key) { return To<SpeciesData>(Json(Path.Combine("species", key + ".json"))); }
        public static ShapeData ShapeDefaults() { return To<ShapeData>(Json("shapes.json")["defaults"]); }

        /// <summary>Two JSON values hold the same thing (object keys in any order; numbers within a float's reach).</summary>
        public static bool Same(JsonNode a, JsonNode b)
        {
            if (a.Kind != b.Kind) return false;
            switch (a.Kind)
            {
                case JsonKind.Number: return Math.Abs(a.AsDouble - b.AsDouble) <= 1e-6 * Math.Max(1, Math.Abs(a.AsDouble));
                case JsonKind.String: return a.AsString == b.AsString;
                case JsonKind.Bool: return a.AsBool == b.AsBool;
                case JsonKind.Array:
                    if (a.Count != b.Count) return false;
                    for (int i = 0; i < a.Count; i++) if (!Same(a[i], b[i])) return false;
                    return true;
                case JsonKind.Object:
                    if (a.Count != b.Count) return false;
                    foreach (var k in a.Keys) if (!b.Has(k) || !Same(a[k], b[k])) return false;
                    return true;
            }
            return true;
        }

        public static string Sorted(string[] a) { var l = new List<string>(a ?? new string[0]); l.Sort(StringComparer.Ordinal); return string.Join(",", l.ToArray()); }
    }

    public class LookEditTests
    {
        // looks.json -> LookData (the importer's JsonUtility read) -> the asset's data -> the web's JSON again: nothing gained, nothing lost
        [Test]
        public void EveryImportedLookGoesRoundToTheWebsJson()
        {
            var looks = Fixtures.Looks();
            Assert.IsTrue(looks.Count >= 40, "looks.json has the tank's looks");
            foreach (var l in looks)
            {
                var web = ForgeJson.Parse(l.json);
                // what an asset would hold after Save with nothing changed
                var stored = ForgeEdit.Stamped(ForgeEdit.Clone(l), l.by);
                Assert.AreEqual(Fixtures.Sorted(l.present), Fixtures.Sorted(stored.present), l.key + ": present[] kept");
                Assert.IsTrue(Fixtures.Same(web, ForgeJson.Parse(stored.json)), l.key + ": the web object is the same after a round trip\n was " + l.json + "\n now " + stored.json);
                // and read back from that JSON, as the exporter reads the web's file
                var back = ForgeEdit.LookFromWebNode(l.key, ForgeJson.Parse(stored.json));
                Assert.AreEqual(Fixtures.Sorted(l.present), Fixtures.Sorted(back.present), l.key + ": present[] from the web object");
                Assert.AreEqual(l.material, back.material); Assert.AreEqual(l.pattern, back.pattern);
                Assert.AreEqual(string.Join(",", l.colors), string.Join(",", back.colors));
                foreach (var f in new[] { "vein", "veinSize", "veinSeed", "fresnel", "opacity", "emissive" })
                    if (ForgeEdit.Has(l.present, f)) Assert.AreEqual(ForgeEdit.LookValue(l, f), ForgeEdit.LookValue(back, f), 1e-6f, l.key + "." + f);
                Assert.IsTrue(ForgeEdit.SameLook(l, back), l.key + ": SameLook");
            }
        }

        [Test]
        public void AFieldThatWasAbsentStaysAbsentUntilItIsSet()
        {
            LookData worm = null;
            foreach (var l in Fixtures.Looks()) if (l.key == "worm") worm = l;
            Assert.IsNotNull(worm, "worm has a look with only its material, pattern and colours");
            Assert.IsFalse(ForgeEdit.Has(worm.present, "veinSeed"));
            Assert.IsFalse(ForgeEdit.Has(worm.present, "vein"));
            // the controls show the web's defaults for what is absent
            Assert.AreEqual(0.6f, ForgeEdit.LookValue(worm, "vein"), 1e-6f);
            Assert.AreEqual(1f, ForgeEdit.LookValue(worm, "veinSize"), 1e-6f);
            Assert.AreEqual(0.5f, ForgeEdit.LookValue(worm, "fresnel"), 1e-6f);
            Assert.AreEqual(1f, ForgeEdit.LookValue(worm, "opacity"), 1e-6f);
            Assert.AreEqual(0f, ForgeEdit.LookValue(worm, "emissive"), 1e-6f);

            var e = ForgeEdit.Clone(worm);
            ForgeEdit.SetLookValue(e, "fresnel", 0.25f);
            Assert.IsTrue(ForgeEdit.Has(e.present, "fresnel"));
            Assert.IsFalse(ForgeEdit.Has(e.present, "veinSeed"), "the seed is still the creature's own");
            Assert.IsFalse(ForgeEdit.Has(worm.present, "fresnel"), "the original is not touched");
            var saved = ForgeEdit.Stamped(e, "zac");
            var web = ForgeJson.Parse(saved.json);
            Assert.AreEqual(0.25, web["fresnel"].AsDouble, 1e-9);
            Assert.AreEqual("zac", web["by"].AsString);
            Assert.IsFalse(web.Has("veinSeed")); Assert.IsFalse(web.Has("vein"));
            Assert.IsTrue(ForgeEdit.Has(saved.present, "by"));
            Assert.IsFalse(ForgeEdit.SameLook(worm, saved));
            // 0.25 is written as 0.25, not as a float's long tail
            Assert.IsTrue(saved.json.Contains("\"fresnel\":0.25,") || saved.json.Contains("\"fresnel\":0.25}"), saved.json);
        }

        [Test]
        public void FieldsTheSchemaDoesNotNameSurviveAnEdit()
        {
            var l = ForgeEdit.LookFromWebNode("x", ForgeJson.Parse("{\"name\":\"X\",\"material\":\"glass\",\"pattern\":\"veins\",\"colors\":[\"#111111\",\"#222222\",\"#333333\",\"#444444\",\"#555555\"],\"tint\":0.4,\"grow\":\"moss\",\"growAmount\":0.7,\"by\":\"claude\"}"));
            Assert.AreEqual("glass", l.material);
            ForgeEdit.SetLookValue(l, "opacity", 0.5f);
            ForgeEdit.SetColour(l, 2, "#ABCDEF");
            var web = ForgeJson.Parse(ForgeEdit.Stamped(l, "zac").json);
            Assert.AreEqual(0.4, web["tint"].AsDouble, 1e-9);
            Assert.AreEqual("moss", web["grow"].AsString);
            Assert.AreEqual(0.7, web["growAmount"].AsDouble, 1e-9);
            Assert.AreEqual("#abcdef", web["colors"][2].AsString);
            Assert.AreEqual(0.5, web["opacity"].AsDouble, 1e-9);
            Assert.AreEqual("zac", web["by"].AsString);
        }

        [Test]
        public void TheWebsRulesForOwnAndNone()
        {
            var l = ForgeEdit.StarterLook("k", "K", "O", "F");
            Assert.AreEqual("plain", l.material); Assert.AreEqual("veins", l.pattern); Assert.AreEqual(5, l.colors.Length);
            ForgeEdit.SetMaterial(l, "own"); ForgeEdit.SetPattern(l, "none");
            Assert.AreEqual(0f, ForgeEdit.LookValue(l, "vein"), 0f, "no pattern: the Veins slider reads 0");
            ForgeEdit.SetLookValue(l, "vein", 0.4f);
            Assert.AreEqual("veins", l.pattern, "moving Veins off zero puts veins on");
            Assert.AreEqual("own", l.material, "Veins alone does not need a material");
            ForgeEdit.SetLookValue(l, "opacity", 0.8f);
            Assert.AreEqual("plain", l.material, "Opacity on Own starts from Plain");
            ForgeEdit.SetMaterial(l, "own"); ForgeEdit.SetPattern(l, "none");
            ForgeEdit.ShuffleVeins(l, 0.5);
            Assert.AreEqual("plain", l.material); Assert.AreEqual("veins", l.pattern);
            Assert.IsTrue(ForgeEdit.Has(l.present, "veinSeed"));
            Assert.AreEqual(5001f, l.veinSeed, 0f, "Math.round(0.5 * 9999) + 1");
            ForgeEdit.ShuffleVeins(l, 0.0); Assert.AreEqual(1f, l.veinSeed, 0f);
            ForgeEdit.ShuffleVeins(l, 1.0); Assert.AreEqual(10000f, l.veinSeed, 0f);
            Assert.AreEqual("plain", ForgeEdit.NextOf(ForgeEdit.PortedMaterials, "own"));
            Assert.AreEqual("own", ForgeEdit.NextOf(ForgeEdit.PortedMaterials, "shell"));
            Assert.AreEqual("own", ForgeEdit.NextOf(ForgeEdit.PortedMaterials, "golem"), "a material that is not in the list starts the list again");
        }

        [Test]
        public void TheLookControlsAreTheWebs()
        {
            string html = Fixtures.Web("world/forges/fish-tool/Specimen.html");
            if (html == null) { Assert.Ignore("FORGE_WEB_REPO is not set: the web's Specimen.html was not compared"); return; }
            // the Material buttons, in order
            var m = Regex.Match(html, "id=\"mat\">(.*?)</span>");
            var names = new List<string>();
            foreach (Match b in Regex.Matches(m.Groups[1].Value, "data-v=\"([a-z]+)\"")) names.Add(b.Groups[1].Value);
            Assert.AreEqual(string.Join(",", ForgeEdit.Materials), string.Join(",", names.ToArray()));
            // the defaults the sliders show for an absent field (lookSync)
            foreach (var kv in new Dictionary<string, float> { { "vein", 0.6f }, { "fresnel", 0.5f }, { "opacity", 1f }, { "emissive", 0f }, { "veinSize", 1f } })
            {
                var d = Regex.Match(html, "'" + kv.Key + "', ([0-9.]+)\\]");
                Assert.IsTrue(d.Success, kv.Key);
                Assert.AreEqual(kv.Value, float.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture), 1e-6f, kv.Key);
            }
            var starter = Regex.Match(html, "\\['(#3a9c94)', '(#[0-9a-f]{6})', '(#[0-9a-f]{6})', '(#[0-9a-f]{6})', '(#[0-9a-f]{6})'\\]");
            Assert.IsTrue(starter.Success);
            for (int i = 0; i < 5; i++) Assert.AreEqual(ForgeEdit.StarterColours[i], starter.Groups[i + 1].Value);
        }
    }

    public class ShapeEditTests
    {
        [Test]
        public void TheDefaultsAreTheExportedOnes()
        {
            var d = ForgeEdit.ShapeDefaults(); var x = Fixtures.ShapeDefaults();
            Assert.AreEqual(x.mode, d.mode);
            Assert.AreEqual(x.thick, d.thick, 0f); Assert.AreEqual(x.inner, d.inner, 0f); Assert.AreEqual(x.crease, d.crease, 0f); Assert.AreEqual(x.edge, d.edge, 0f);
            Assert.AreEqual(x.wingThick, d.wingThick, 0f); Assert.AreEqual(x.cap, d.cap, 0f); Assert.AreEqual(x.res, d.res, 0f);
            Assert.AreEqual(x.wings, d.wings);
        }

        [Test]
        public void TheDefaultsAndTheSlidersAreTheWebs()
        {
            string js = Fixtures.Web("packages/render/shape-panel.js");
            if (js == null) { Assert.Ignore("FORGE_WEB_REPO is not set: the web's shape-panel.js was not compared"); return; }
            var def = Regex.Match(js, "const DEF = \\{([^}]*)\\}").Groups[1].Value;
            var d = ForgeEdit.ShapeDefaults();
            Assert.AreEqual("belly", Regex.Match(def, "mode: \"([a-z]+)\"").Groups[1].Value); Assert.AreEqual("belly", d.mode);
            foreach (var kv in new Dictionary<string, float> { { "thick", d.thick }, { "inner", d.inner }, { "crease", d.crease }, { "edge", d.edge }, { "wingThick", d.wingThick }, { "cap", d.cap }, { "res", d.res } })
            {
                var m = Regex.Match(def, "\\b" + kv.Key + ": ([0-9.]+)");
                Assert.IsTrue(m.Success, kv.Key);
                Assert.AreEqual(float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), kv.Value, 1e-7f, kv.Key);
            }
            // AMOUNTS: [field, label, min, max, step, ..., creature only]
            int seen = 0;
            foreach (Match m in Regex.Matches(js, "\\[\"([a-zA-Z]+)\", \"([A-Za-z ]+)\", (-?[0-9.]+), ([0-9.]+), ([0-9.]+), \\(v\\) => Math\\.round\\(v \\* 100\\), (true|false)\\]"))
            {
                var a = ForgeEdit.Amount(m.Groups[1].Value);
                Assert.IsNotNull(a, m.Groups[1].Value);
                Assert.AreEqual(m.Groups[2].Value, a.label);
                Assert.AreEqual(float.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture), a.min, 1e-7f, a.field + " min");
                Assert.AreEqual(float.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture), a.max, 1e-7f, a.field + " max");
                Assert.AreEqual(float.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture), a.step, 1e-7f, a.field + " step");
                Assert.AreEqual(m.Groups[6].Value == "true", a.creatureOnly, a.field);
                seen++;
            }
            Assert.AreEqual(ForgeEdit.Amounts.Length, seen, "every slider of the web's AMOUNTS");
            var res = Regex.Match(js, "slider\\(\\[\"res\", \"Detail\", ([0-9.]+), ([0-9.]+), ([0-9.]+)\\]\\)");
            Assert.IsTrue(res.Success);
            Assert.AreEqual(float.Parse(res.Groups[1].Value, CultureInfo.InvariantCulture), ForgeEdit.Detail.min, 1e-7f);
            Assert.AreEqual(float.Parse(res.Groups[2].Value, CultureInfo.InvariantCulture), ForgeEdit.Detail.max, 1e-7f);
            // the methods and the stages, in order
            var methods = new List<string>(); foreach (Match m in Regex.Matches(Regex.Match(js, "const METHODS = (.*?);").Groups[1].Value, "\\[\"([a-z]+)\"")) methods.Add(m.Groups[1].Value);
            Assert.AreEqual(string.Join(",", ForgeEdit.Methods), string.Join(",", methods.ToArray()));
            var stages = new List<string>(); foreach (Match m in Regex.Matches(Regex.Match(js, "const STAGES = (.*?\\]\\]);", RegexOptions.Singleline).Groups[1].Value, "\\[\"([A-Z][a-z]+)\", \"")) stages.Add(m.Groups[1].Value);
            Assert.AreEqual(string.Join(",", ForgeEdit.StageNames), string.Join(",", stages.ToArray()));
        }

        [Test]
        public void APartFallsBackToTheCreatureAndTheCreatureToTheDefaults()
        {
            var s = ForgeEdit.NewShape(Fixtures.ShapeDefaults(), "koi", "Sigil Koi");
            Assert.IsTrue(ForgeEdit.IsEmpty(s));
            Assert.AreEqual(0.7f, ForgeEdit.ShapeValue(s, null, "thick"), 0f);
            Assert.AreEqual(0.7f, ForgeEdit.ShapeValue(s, "koi-00-head-C", "thick"), 0f);
            Assert.AreEqual(0.7f, ForgeEdit.ShapeValue(null, null, "thick"), 0f, "no shape at all: the defaults");
            Assert.AreEqual("belly", ForgeEdit.ShapeMethod(s, null));
            Assert.AreEqual("", ForgeEdit.ShapeMethod(s, "koi-00-head-C"), "a part with no method of its own");

            ForgeEdit.SetShapeValue(s, null, "thick", 1.2f);
            Assert.AreEqual(1.2f, ForgeEdit.ShapeValue(s, "koi-00-head-C", "thick"), 0f, "the part follows the creature");
            ForgeEdit.SetShapeValue(s, "koi-00-head-C", "thick", 0.4f);
            Assert.AreEqual(0.4f, ForgeEdit.ShapeValue(s, "koi-00-head-C", "thick"), 0f);
            Assert.AreEqual(1.2f, ForgeEdit.ShapeValue(s, null, "thick"), 0f);
            Assert.AreEqual(1.2f, ForgeEdit.ShapeValue(s, "koi-01-other", "thick"), 0f);
            Assert.IsTrue(ForgeEdit.PartHasOwn(s, "koi-00-head-C"));
            // creature-only amounts never land on a part
            ForgeEdit.SetShapeValue(s, "koi-00-head-C", "cap", 0.1f);
            Assert.AreEqual(0.1f, s.cap, 0f); Assert.IsTrue(ForgeEdit.Has(s.present, "cap"));

            // a part's method pressed again gives the part back to the creature's; with nothing left of its own the part is dropped
            ForgeEdit.SetShapeMethod(s, "koi-02-fin-L", "blade");
            Assert.AreEqual("blade", ForgeEdit.ShapeMethod(s, "koi-02-fin-L"));
            ForgeEdit.SetShapeMethod(s, "koi-02-fin-L", "blade");
            Assert.IsFalse(ForgeEdit.PartHasOwn(s, "koi-02-fin-L"));
            ForgeEdit.SetMakeAs(s, "koi-03-barbel-L", "tube"); Assert.AreEqual("tube", ForgeEdit.Part(s, "koi-03-barbel-L").@as);
            ForgeEdit.SetMakeAs(s, "koi-03-barbel-L", ""); Assert.IsFalse(ForgeEdit.PartHasOwn(s, "koi-03-barbel-L"));
            ForgeEdit.ResetPart(s, "koi-00-head-C");
            Assert.AreEqual(1.2f, ForgeEdit.ShapeValue(s, "koi-00-head-C", "thick"), 0f);
            Assert.AreEqual(0, s.parts.Count);

            ForgeEdit.SetWings(s, false); Assert.IsFalse(ForgeEdit.WingsSolid(s)); Assert.IsTrue(ForgeEdit.Has(s.present, "wings"));
            ForgeEdit.SetWings(s, true); Assert.IsTrue(ForgeEdit.WingsSolid(s)); Assert.IsFalse(ForgeEdit.Has(s.present, "wings"), "solid is the default: the field is dropped");
        }

        [Test]
        public void AShapeGoesRoundTheWebsJson()
        {
            var s = ForgeEdit.NewShape(Fixtures.ShapeDefaults(), "koi", "Sigil Koi");
            ForgeEdit.SetShapeMethod(s, null, "plate");
            ForgeEdit.SetShapeValue(s, null, "thick", 1.05f);
            ForgeEdit.SetShapeValue(s, null, "wingThick", 0.5f);
            ForgeEdit.SetWings(s, false);
            ForgeEdit.SetShapeValue(s, "koi-00-head-C", "inner", -0.35f);
            ForgeEdit.SetMakeAs(s, "koi-03-barbel-L", "lines");
            s.by = "zac";
            string json = ForgeEdit.ShapeToWebJson(s);
            Assert.AreEqual("{\"name\":\"Sigil Koi\",\"mode\":\"plate\",\"thick\":1.05,\"wingThick\":0.5,\"wings\":false,\"parts\":{\"koi-00-head-C\":{\"inner\":-0.35},\"koi-03-barbel-L\":{\"as\":\"lines\"}},\"by\":\"zac\"}", json);
            var back = ForgeEdit.ShapeFromWebNode("koi", ForgeJson.Parse(json), Fixtures.ShapeDefaults());
            Assert.IsTrue(ForgeEdit.SameShape(s, back));
            Assert.AreEqual(Fixtures.Sorted(s.present), Fixtures.Sorted(back.present));
            Assert.AreEqual("zac", back.by);
            Assert.AreEqual(0.2f, back.inner, 0f, "what the web object does not say keeps the default");
            Assert.AreEqual(-0.35f, ForgeEdit.ShapeValue(back, "koi-00-head-C", "inner"), 0f);
            var c = ForgeEdit.Clone(s); ForgeEdit.SetShapeValue(c, "koi-00-head-C", "inner", 0.1f);
            Assert.AreEqual(-0.35f, ForgeEdit.ShapeValue(s, "koi-00-head-C", "inner"), 0f, "a clone shares nothing");
            Assert.IsFalse(ForgeEdit.SameShape(s, c));
        }

        [Test]
        public void StagesBeforeCreasesHaveNoInnerDetail()
        {
            var s = ForgeEdit.NewShape(Fixtures.ShapeDefaults(), "koi", "");
            ForgeEdit.SetShapeValue(s, "p", "inner", 0.8f); ForgeEdit.SetShapeValue(s, "p", "crease", 0.9f); ForgeEdit.SetShapeValue(s, "p", "thick", 1.5f);
            for (int stage = 1; stage <= 3; stage++)
            {
                var t = ForgeEdit.ForStage(s, stage);
                Assert.AreEqual(0f, t.inner, 0f); Assert.AreEqual(0f, t.crease, 0f);
                Assert.AreEqual(0f, ForgeEdit.ShapeValue(t, "p", "inner"), 0f, "the part's own inner is dropped");
                Assert.AreEqual(0f, ForgeEdit.ShapeValue(t, "p", "crease"), 0f);
                Assert.AreEqual(1.5f, ForgeEdit.ShapeValue(t, "p", "thick"), 0f, "its thickness is kept");
            }
            Assert.AreEqual(0.8f, ForgeEdit.ShapeValue(s, "p", "inner"), 0f, "the shape itself is not touched");
            Assert.IsTrue(ReferenceEquals(s, ForgeEdit.ForStage(s, 4))); Assert.IsTrue(ReferenceEquals(s, ForgeEdit.ForStage(s, 5)));
            Assert.AreEqual(0f, ForgeEdit.ForStage(null, 2).inner, 0f, "no shape: the defaults without inner detail");
        }

        [Test]
        public void SlidersSnapToTheirSteps()
        {
            var thick = ForgeEdit.Amount("thick");
            Assert.AreEqual(0.8f, ForgeEdit.Snap(thick, 0.7f + 0.1f), 0f);
            Assert.AreEqual(2f, ForgeEdit.Snap(thick, 9f), 0f); Assert.AreEqual(0.1f, ForgeEdit.Snap(thick, -1f), 0f);
            Assert.AreEqual(0.07f, ForgeEdit.Snap(ForgeEdit.Amount("cap"), 0.0712f), 0f);
            Assert.AreEqual(0.35f, ForgeEdit.Snap(0.3333f, 0f, 1f, 0.05f), 0f);
        }
    }

    public class StageViewTests
    {
        // shape-panel.js edit(): what each stage shows
        [Test]
        public void EachStageShowsWhatTheWebShows()
        {
            var e = SpecimenEdit.For("stages", 1, 1f, true, -1);
            Assert.IsFalse(e.cores, "1 Outline: no solids"); Assert.AreEqual(1f, e.lines, 0f); Assert.AreEqual(0f, e.wire, 0f);
            e = SpecimenEdit.For("stages", 2, 1f, true, 3);
            Assert.IsTrue(e.cores); Assert.AreEqual(0f, e.rise, 0f, "2 Fill: flat whatever Rise says"); Assert.AreEqual(0.6f, e.wire, 0f); Assert.IsTrue(e.plain); Assert.AreEqual(0.4f, e.lines, 0f); Assert.AreEqual(3, e.pick);
            e = SpecimenEdit.For("stages", 3, 0.5f, true, -1);
            Assert.AreEqual(0.5f, e.rise, 0f, "3 Inflate: by Rise"); Assert.AreEqual(0.45f, e.wire, 0f); Assert.IsTrue(e.plain); Assert.AreEqual(0.25f, e.lines, 0f);
            e = SpecimenEdit.For("stages", 4, 1f, true, -1);
            Assert.AreEqual(1f, e.rise, 0f); Assert.AreEqual(0.22f, e.wire, 0f); Assert.IsTrue(e.plain); Assert.AreEqual(0.25f, e.lines, 0f);
            e = SpecimenEdit.For("stages", 5, 1f, true, -1);
            Assert.AreEqual(1f, e.rise, 0f); Assert.AreEqual(0f, e.wire, 0f); Assert.IsFalse(e.plain); Assert.AreEqual(1f, e.lines, 0f); Assert.IsTrue(e.cores);
            e = SpecimenEdit.For("mesh", 5, 1f, true, -1);
            Assert.AreEqual(0.5f, e.wire, 0f); Assert.IsTrue(e.plain); Assert.AreEqual(0.5f, e.lines, 0f);
            e = SpecimenEdit.For("mesh", 5, 1f, false, -1);
            Assert.AreEqual(0f, e.wire, 0f); Assert.IsFalse(e.plain);
            e = SpecimenEdit.For("extrude", 2, 0f, true, 7, true);
            Assert.AreEqual(1f, e.rise, 0f, "Extrude ignores the stage"); Assert.AreEqual(7, e.pick); Assert.AreEqual(1f, e.through, 0f);
        }

        [Test]
        public void InflateRisesOverOnePointFourSeconds()
        {
            Assert.AreEqual(0f, SpecimenEdit.RiseAt(0), 0f);
            Assert.AreEqual(0.5f, SpecimenEdit.RiseAt(0.7), 1e-6f);
            Assert.AreEqual(1f, SpecimenEdit.RiseAt(1.4), 0f);
            Assert.AreEqual(1f, SpecimenEdit.RiseAt(9), 0f);
            Assert.IsTrue(SpecimenEdit.RiseAt(0.35) < 0.25f, "eased: slow at first");
        }
    }

    public class StageMeshTests
    {
        static SpeciesGeometry Koi(ShapeData shape, bool light = true)
        {
            return SpeciesMeshBuilder.Build(Fixtures.Species("koi"), shape, new SpeciesCoreOptions { light = light }, true);
        }

        // a ShapeDef made by Save with nothing changed must not change the creature
        [Test]
        public void AShapeWithNothingSetBuildsWhatTheDefaultsBuild()
        {
            var defaults = Fixtures.ShapeDefaults();
            var a = Koi(defaults); var b = Koi(ForgeEdit.NewShape(defaults, "koi", "Sigil Koi")); var c = Koi(null);
            Assert.IsTrue(a.core.pos.Count > 1000, "the koi has a core");
            Assert.AreEqual(a.core.pos.Count, b.core.pos.Count); Assert.AreEqual(a.core.idx.Count, b.core.idx.Count); Assert.AreEqual(a.core.H, b.core.H, 0f);
            Assert.AreEqual(a.core.pos.Count, c.core.pos.Count, "and no shape at all is the defaults too"); Assert.AreEqual(a.core.H, c.core.H, 0f);
            for (int i = 0; i < a.core.pos.Count; i += 97) { Assert.AreEqual(a.core.pos[i].x, b.core.pos[i].x, 0f); Assert.AreEqual(a.core.pos[i].z, b.core.pos[i].z, 0f); }
        }

        [Test]
        public void ThicknessAndMethodChangeTheSolid()
        {
            var defaults = Fixtures.ShapeDefaults();
            var a = Koi(defaults);
            var thick = ForgeEdit.NewShape(defaults, "koi", ""); ForgeEdit.SetShapeValue(thick, null, "thick", 0.3f);
            var b = Koi(thick);
            Assert.IsTrue(b.core.H < a.core.H * 0.75f, "thinner: " + b.core.H + " against " + a.core.H);
            // stage 3's shape (no inner shapes, no creases) is a different, simpler solid than the full one, of the same outline
            var plain = Koi(ForgeEdit.ForStage(defaults, 3));
            Assert.AreEqual(a.core.tally.cored, plain.core.tally.cored);
            Assert.AreEqual(a.lines.segments, plain.lines.segments, "the drawing is the same at every stage");
        }

        [Test]
        public void RiseScalesTheHeightsOnly()
        {
            var g = Koi(Fixtures.ShapeDefaults());
            Assert.IsTrue(ReferenceEquals(g.core.pos, SpeciesMeshBuilder.Risen(g.core.pos, 1f)), "rise 1: the solid as built");
            var half = SpeciesMeshBuilder.Risen(g.core.pos, 0.5f); var flat = SpeciesMeshBuilder.Risen(g.core.pos, 0f);
            Assert.AreEqual(g.core.pos.Count, half.Count);
            float deepest = 0f;
            for (int i = 0; i < g.core.pos.Count; i++)
            {
                Assert.AreEqual(g.core.pos[i].x, half[i].x, 0f); Assert.AreEqual(g.core.pos[i].y, half[i].y, 0f);
                Assert.AreEqual(g.core.pos[i].z * 0.5f, half[i].z, 0f);
                Assert.AreEqual(0f, flat[i].z, 0f, "rise 0: the fill lies flat");
                deepest = Math.Max(deepest, Math.Abs(g.core.pos[i].z));
            }
            Assert.AreEqual(g.core.H, deepest, g.core.H * 1e-5f, "the heights are the z of every vertex, in every mode");
        }

        [Test]
        public void TheWireIsEveryEdgeOnce()
        {
            // two triangles sharing an edge: five edges
            var e = SpeciesMeshBuilder.WireEdges(new List<int> { 0, 1, 2, 2, 1, 3 });
            Assert.AreEqual(10, e.Count);
            var g = Koi(Fixtures.ShapeDefaults());
            var w = SpeciesMeshBuilder.WireEdges(g.core.idx);
            Assert.AreEqual(0, w.Count % 2);
            var seen = new HashSet<long>();
            for (int i = 0; i < w.Count; i += 2)
            {
                int a = Math.Min(w[i], w[i + 1]), b = Math.Max(w[i], w[i + 1]);
                Assert.IsTrue(a != b && b < g.core.pos.Count);
                Assert.IsTrue(seen.Add(((long)a << 32) | (uint)b), "no edge twice");
            }
            Assert.IsTrue(w.Count / 2 >= g.core.idx.Count / 3, "at least an edge a triangle");
            Assert.IsTrue(w.Count / 2 <= g.core.idx.Count, "at most three");
        }

        [Test]
        public void APartsLinesAreItsOwnAndAllOfThem()
        {
            var sp = Fixtures.Species("koi");
            var g = SpeciesMeshBuilder.Build(sp, null, new SpeciesCoreOptions { light = true }, true);
            int total = 0, withLines = 0;
            for (int p = 0; p < sp.parts.Count; p++)
            {
                var L = SpeciesMeshBuilder.PartLines(g, p);
                if (L == null) continue;
                withLines++;
                total += L.idx.Count;
                for (int i = 0; i < L.uv0.Count; i++) Assert.AreEqual((float)p, L.uv0[i].y, 0f, "only this part's vertices");
                for (int i = 0; i < L.idx.Count; i++) Assert.IsTrue(L.idx[i] >= 0 && L.idx[i] < L.pos.Count);
            }
            Assert.IsTrue(withLines > 3, "the koi's parts have line art");
            Assert.AreEqual(g.lines.idx.Count, total, "the parts' ribbons together are the whole drawing");
            Assert.IsNull(SpeciesMeshBuilder.PartLines(g, sp.parts.Count + 5));
            // triangles per part add up to the core
            int tris = 0; foreach (int n in g.core.tally.partTris) tris += n;
            Assert.AreEqual(sp.parts.Count, g.core.tally.partTris.Length);
            Assert.AreEqual(g.core.idx.Count / 3, tris);
        }
    }
}
