// Console check of the path the Unity scene takes: the Maw's def built from the kit data by Forge.Walkers (WalkerRigBuilder "maw"), its
// head's half-width read off the rig as MawController reads it, and the web's runs (Fixtures/maw.json) played on THAT body. If the rig
// builder's def and the web's def are the same, every run matches as the golden tests do.
//   mono rigcheck.exe <Assets/Forge/Data> <Assets/Forge/Walkers/Resources/ForgeWalkerPolys.json>   (FORGE_MAW_FIXTURES: the fixtures folder)
using System; using System.Collections.Generic; using System.IO;
using Forge.Core; using Forge.Kit; using Forge.Motion; using Forge.Walkers; using Forge.Maw; using Forge.Maw.Tests;
static class RigCheck
{
    static List<KitPartData> LoadKit(string dataDir)
    {
        var all = new List<KitPartData>();
        foreach (var f in Directory.GetFiles(Path.Combine(dataDir, "kit/parts"), "*.json"))
        {
            var root = ForgeJson.Parse(File.ReadAllText(f));
            foreach (var p in root["parts"].Items)
            {
                var d = new KitPartData { id = p["id"].AsString, sheet = p["sheet"].AsString, side = p["side"].AsString, w = p["w"].AsFloat, h = p["h"].AsFloat, ox = p["ox"].AsFloat, oy = p["oy"].AsFloat };
                foreach (var s in p["strokes"].Items) d.strokes.Add(new KitStroke { closed = s["closed"].AsBool, pts = s["pts"].ToFloatArray() });
                all.Add(d);
            }
        }
        return all;
    }

    static int Main(string[] argv)
    {
        var kit = new WalkerKit(LoadKit(argv[0]), File.ReadAllText(argv[1]));
        var rig = WalkerRigBuilder.Build("maw", kit); var def = rig.def; var meta = MawFixtures.Load()["meta"];
        double headHalf = rig.pieces[0][0].rise == PieceRise.Arch ? rig.pieces[0][0].archH * 2 : 0.2;
        Console.WriteLine("rig 'maw': " + def.segs.Count + " pieces; head half-width " + headHalf.ToString("R") + " (web " + meta["headHalf"].AsDouble.ToString("R") + "); speed " + def.speed.ToString("R") + " (web " + meta["speed"].AsDouble.ToString("R") + "); stride " + def.stride.ToString("R") + " (web " + meta["stride"].AsDouble.ToString("R") + "); cadence " + def.cadence + ", carry " + def.carry);
        int bad = 0; if (Math.Abs(headHalf - meta["headHalf"].AsDouble) > 1e-12) bad++;
        double worst = 0; string where = ""; int frames = 0;
        foreach (var name in new[] { "walk", "stop", "hit", "miss", "far", "stick", "moving", "gulp", "big", "side", "walk-in" })
        {
            var run = MawFixtures.Run(name); var maw = new Maw(def, headHalf, new BodyOptions { H = new FlatGround(0) }); var F = MawFixtures.Dummies(run); maw.field = F;
            var script = MawFixtures.Script(run); double dt = run["dt"].AsDouble; var fr = run["frames"]; double w = 0;
            for (int f = 0; f < script.Count; f++)
            {
                MawFixtures.Frame(maw, F, script[f], dt); var s = fr[f]["s"]; var nn = fr[f]["n"]; var C = maw.body.chunks; V3 sh = C[maw.ia].p, tl = C[C.Length - 1].p, mo = maw.MouthAt();
                if (s[0].AsInt != (int)maw.state || s[1].AsInt != maw.lockQ || s[3].AsInt != maw.target || s[9].AsInt != maw.meals) { Console.WriteLine("  " + name + " frame " + f + ": state / lock / target / meals differ"); bad++; break; }
                double[] a = { maw.charge, maw.ext, mo.x, mo.y, mo.z, sh.x, sh.y, sh.z, tl.x, tl.y, tl.z }; int[] k = { 0, 1, 10, 11, 12, 25, 26, 27, 28, 29, 30 };
                for (int i = 0; i < a.Length; i++) { double d = Math.Abs(a[i] - nn[k[i]].AsDouble); if (d > w) w = d; }
                frames++;
            }
            if (w > worst) { worst = w; where = name; }
        }
        Console.WriteLine("the web's 11 runs on the rig builder's body: " + frames + " frames, worst difference " + worst.ToString("E2") + " (" + where + ")" + (worst > 1e-9 ? "  ** over 1e-9 **" : ""));
        // the teeth the scene draws
        var teeth = new MawTeeth(id => kit.Part(id) != null ? kit.Lines(id) : null); int segs = 0; for (int i = 0; i < 3; i++) segs += teeth.ArtOf(i).Length / 4;
        var m2 = new Maw(def, headHalf, new BodyOptions { H = new FlatGround(0) }); var L = new MawLines(); L.Mouth(m2, teeth); L.Eye(m2);
        Console.WriteLine("teeth from the kit (" + string.Join(", ", MawTeeth.KitTeeth) + "): " + segs + " segments in the three drawings; mouth + teeth + eye ring: " + L.verts / 2 + " line segments");
        foreach (var note in rig.notes) Console.WriteLine("  note: " + note);
        return bad > 0 || worst > 1e-9 ? 1 : 0;
    }
}
