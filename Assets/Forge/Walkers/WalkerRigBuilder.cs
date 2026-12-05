// Forge.Walkers: the roster, and building a walker from the kit.
//
//   var kit = new WalkerKit(partsData, overridesJson);
//   var rig = WalkerRigBuilder.Build("pincer", kit);      // def + pieces + cut leg drawings
//   var solids = WalkerSolidBuilder.Build(rig);            // body pieces, solid
//   var bakes = WalkerRigBuilder.BakeLegs(rig);            // one SkinLeg bake per leg drawing (a pair shares it)
//
// Where each walker comes from on the web:
//   species walkers   SpeciesRig.def(SpeciesRig.PLANS[key], parts) (packages/motion/species-rig.js; ported as Forge.Motion.SpeciesRig).
//                     Added here: each leg's artObj = LimbArt.sliceSpine(polys, LimbArt.medialSpine(polys, J, T, 8), fracs), and each
//                     wing's drawing cut as KitLook cuts it (sliceSpine along joint -> tip).
//   the quad mech     SpeciesRig.quad(parts, { segmented }): segmented is the Specimen page's Quad Mech (one part a bone,
//                     LimbArt.segmentArt); plain is the Bestiary's (one blade cut along joint -> tip). The turret plate's dome is here.
//   the Maw           EcologyMaw's buildDef (packages/maw/ecology-maw.js) for its walking form at its first size, with the kit's default
//                     legs (the pincer crawler's blades, a thigh and a shin and a short foot). Only the body: rows, side parts, fins
//                     as beating arms, legs. Its teeth, mouth, eye, growth, swimming form and the game's own control of the body
//                     (the neck held up and aimed, the heavy gait, the torso's curl) are game logic and are not here.
// Pure C#: no UnityEngine.
using System;
using System.Collections.Generic;
using Forge.Kit.Bake;
using Forge.Motion;

namespace Forge.Walkers
{
    public enum WalkerKind : byte { Species = 0, Quad = 1, QuadSegmented = 2, Maw = 3, MawWraith = 4 }

    public sealed class WalkerEntry
    {
        public string key, name, what;
        public WalkerKind kind;
        /// <summary>The key of the look it wears (looks.json), or null: none (the web draws it in its own colour).</summary>
        public string lookKey;
        /// <summary>The seed of a look with no veinSeed of its own: the wearer's place in the web's SPECIES list + 1 (777 for the Maw).</summary>
        public float lookSeed;
        /// <summary>Its colour with no look (the web's cast colour).</summary>
        public float r, g, b;
    }

    public static class WalkerRoster
    {
        static WalkerEntry E(string key, string name, WalkerKind kind, string look, float seed, float r, float g, float b, string what)
        {
            return new WalkerEntry { key = key, name = name, kind = kind, lookKey = look, lookSeed = seed, r = r, g = g, b = b, what = what };
        }

        public static readonly WalkerEntry[] All =
        {
            E("pincer", "Pincer Crawler", WalkerKind.Species, "pincer", 14, 1f, 0.54f, 0.24f, "6 legs, a body cut between its leg pairs. Climbs."),
            E("strider", "Carapace Strider", WalkerKind.Species, "carapace-strider", 18, 0.93f, 0.91f, 0.87f, "6 long legs under a round carapace."),
            E("centiwyrm", "Pearl Centiwyrm", WalkerKind.Species, "pearl-chasing-centiwyrm", 33, 0.36f, 0.89f, 0.6f, "8 legs, a segmented body that follows its head."),
            E("lancer", "Crowned Sickle Lancer", WalkerKind.Species, "crowned-sickle-lancer", 38, 0.66f, 0.55f, 1f, "6 legs and two pairs of wings (the floor crew's Lancer)."),
            E("puffer", "Blade Puffer", WalkerKind.Species, "puffer", 10, 0.357f, 0.89f, 0.604f, "8 blades under a round body."),
            E("leech", "Studded Leech", WalkerKind.Species, "leech", 15, 0.357f, 0.89f, 0.604f, "No legs: it slithers."),
            E("quad", "Quad Mech", WalkerKind.QuadSegmented, null, 0, 0.36f, 0.89f, 0.6f, "The kit quad mech: hull, turret, pods and visor over four legs, one part a bone."),
            E("quad-plain", "Quad Mech (plain legs)", WalkerKind.Quad, null, 0, 0.36f, 0.89f, 0.6f, "The Bestiary's quad: each leg one blade cut into bones."),
            E("maw", "The Maw", WalkerKind.Maw, "maw", 777, 0.925f, 0.91f, 0.87f, "The Maw's body as a walker: serpent head, neck and tail on the crawler's plates."),
            E("maw-wraith", "The Maw (wraith)", WalkerKind.MawWraith, "maw", 777, 0.925f, 0.91f, 0.87f, "The Maw's wraith body: a mask, a mane of blades, broad plates, a long tail."),
        };

        public static WalkerEntry Find(string key) { foreach (var e in All) if (e.key == key) return e; return null; }
        public static int IndexOf(string key) { for (int i = 0; i < All.Length; i++) if (All[i].key == key) return i; return -1; }
    }

    public static class WalkerRigBuilder
    {
        public static WalkerRig Build(string key, WalkerKit kit)
        {
            var e = WalkerRoster.Find(key);
            if (e == null) throw new ArgumentException("no walker '" + key + "' in the roster");
            int before = kit.approxUsed.Count;
            WalkerRig rig;
            switch (e.kind)
            {
                case WalkerKind.Quad: rig = Quad(kit, false); break;
                case WalkerKind.QuadSegmented: rig = Quad(kit, true); break;
                case WalkerKind.Maw: rig = Maw(kit, false); break;
                case WalkerKind.MawWraith: rig = Maw(kit, true); break;
                default:
                    {
                        RigPlan plan;
                        if (!SpeciesRig.Plans().TryGetValue(key, out plan)) throw new ArgumentException("no plan '" + key + "' in SpeciesRig.Plans()");
                        rig = Species(plan, kit); break;
                    }
            }
            rig.key = e.key; rig.name = e.name;
            if (rig.def.segs.Count == 0) throw new InvalidOperationException("walker '" + key + "': no body piece could be built (are its kit parts imported?)");
            int parts = 0; foreach (var sg in rig.def.segs) parts += sg.parts.Count;
            if (parts == 0) throw new InvalidOperationException("walker '" + key + "': none of its kit parts were found in the database");
            for (int i = before; i < kit.approxUsed.Count; i++) rig.notes.Add("part " + kit.approxUsed[i] + " is drawn with curves and is not in ForgeWalkerPolys.json: its lines are close to the web's, not equal");
            return rig;
        }

        // ---- a species sheet stood up ----
        static WalkerRig Species(RigPlan plan, WalkerKit kit)
        {
            var parts = kit.SheetParts(plan.sheet);
            if (parts.Count == 0) throw new InvalidOperationException("no kit parts of sheet '" + plan.sheet + "' in the database");
            var rd = SpeciesRig.Def(plan, parts);
            var def = rd.def; int ns = def.segs.Count;
            var rig = new WalkerRig { def = def, rigDef = rd, pieces = new PieceArt[ns][], legs = new LimbDrawing[ns][], wings = new LimbDrawing[ns][] };
            for (int si = 0; si < ns; si++)
            {
                var sg = def.segs[si];
                rig.pieces[si] = new PieceArt[sg.parts.Count];
                for (int j = 0; j < sg.parts.Count; j++) rig.pieces[si][j] = new PieceArt { part = sg.parts[j], rise = PieceRise.Rig, rig = rd };
                rig.legs[si] = new LimbDrawing[sg.legs.Count];
                for (int j = 0; j < sg.legs.Count; j++)
                {
                    var ld = sg.legs[j];
                    var spine = LimbArt.MedialSpine(ld.artPolys, ld.artJ[0], ld.artJ[1], ld.artT[0], ld.artT[1], 8);
                    rig.legs[si][j] = new LimbDrawing { cut = LimbArt.SliceSpine(ld.artPolys, spine, ld.fracs), len = ld.len, fracs = ld.fracs };
                }
                rig.wings[si] = new LimbDrawing[sg.arms.Count];
                for (int j = 0; j < sg.arms.Count; j++) rig.wings[si][j] = Wing(sg.arms[j], false);
            }
            return rig;
        }

        // a wing as KitLook cuts it: the blade's own drawing along joint -> tip, at the arm's fractions
        static LimbDrawing Wing(WalkerArm ad, bool faceUp)
        {
            if (ad.artPolys == null || ad.artPolys.Length == 0) return null;
            double jx, jy, tx, ty, L; LimbArt.JointAndTip(ad.artPolys, out jx, out jy, out tx, out ty, out L);
            return new LimbDrawing { cut = LimbArt.SliceSpine(ad.artPolys, new[] { jx, jy, tx, ty }, ad.fracs), len = ad.len, fracs = ad.fracs, faceUp = faceUp };
        }

        // ---- the kit quad mech ----
        static readonly string[] QuadBody = { "P024", "P523", "P353", "P619", "P355" };
        static readonly string[][] QuadLegsPlain = { new[] { "P396" }, new[] { "P183" } };
        static readonly string[][] QuadLegsSeg = { new[] { "P128", "P183", "P444" }, new[] { "P245", "P187", "P444" } };

        static WalkerRig Quad(WalkerKit kit, bool segmented)
        {
            var legIds = segmented ? QuadLegsSeg : QuadLegsPlain;
            var ids = new List<string>(QuadBody); foreach (var l in legIds) ids.AddRange(l);
            var def = SpeciesRig.Quad(kit.Parts(ids.ToArray()), segmented);
            var sg = def.segs[0];
            var rig = new WalkerRig { def = def, pieces = new PieceArt[1][], legs = new LimbDrawing[1][], wings = new LimbDrawing[1][] };
            rig.pieces[0] = new PieceArt[sg.parts.Count];
            for (int j = 0; j < sg.parts.Count; j++)
            {
                var e = sg.parts[j]; var a = new PieceArt { part = e };
                // the turret plate is domed: dome { R: 62, hf: 0.42, c: the drawing's own middle }
                if (e.id == "P619") { a.rise = PieceRise.Dome; a.domeR = 62; a.domeHf = 0.42; a.domeCx = e.cx == 1e-6 ? 0 : e.cx; a.domeCy = e.cy; }
                rig.pieces[0][j] = a;
            }
            rig.legs[0] = new LimbDrawing[sg.legs.Count];
            for (int j = 0; j < sg.legs.Count; j++)
            {
                var ld = sg.legs[j]; string[] bones = null;
                foreach (var l in legIds) if (l[0] == ld.id) bones = l;
                if (bones == null) continue;
                LimbCut cut;
                if (segmented)
                {
                    var P = new double[bones.Length][][];
                    for (int b = 0; b < bones.Length; b++) P[b] = kit.Lines(bones[b]);
                    cut = LimbArt.SegmentArt(P, ld.fracs);
                }
                else
                {
                    var polys = kit.Lines(bones[0]);
                    double jx, jy, tx, ty, L; LimbArt.JointAndTip(polys, out jx, out jy, out tx, out ty, out L);
                    cut = LimbArt.SliceSpine(polys, new[] { jx, jy, tx, ty }, ld.fracs);
                }
                rig.legs[0][j] = new LimbDrawing { cut = cut, len = ld.len, fracs = ld.fracs };
            }
            rig.wings[0] = new LimbDrawing[0];
            if (sg.parts.Count < QuadBody.Length || sg.legs.Count < 2) rig.notes.Add("some of the quad's kit parts are missing from the database: it is drawn without them");
            return rig;
        }

        // ---- the Maw's body (EcologyMaw.buildDef, walking form, first size, default legs) ----
        sealed class Side { public string id; public double len; public double? rise; }
        sealed class Row { public string id; public double lng, wide, room; public string legs; public Side[] sides = new Side[0]; }
        static Row R(string id, double lng, double wide, string legs = null, double room = 0, Side[] sides = null) { return new Row { id = id, lng = lng, wide = wide, legs = legs, room = room, sides = sides ?? new Side[0] }; }

        // BODIES.serpent: the first Maw: the serpent's head, neck and tail on the pincer crawler's plates
        static Row[] Serpent()
        {
            return new[] { R("P277", 36, 0), R("P280", 27, 0), R("P280", 27, 0), R("P246", 0, 64, "front"), R("P253", 0, 46), R("P251", 0, 52, "hind"), R("P276", 46, 0) };
        }
        // BODIES.wraith: a mask for the head, the strider's carapace for shoulders with a mane of wing blades, broad plates, a tail of four rows
        static Row[] Wraith()
        {
            return new[]
            {
                R("P294", 0, 76), R("P280", 30, 0, null, 1.5), R("P280", 30, 0),
                R("P075", 0, 128, "front", 2.1, new[] { new Side { id = "P290", len = 150, rise = 0.5 }, new Side { id = "P578", len = 104, rise = 0.38 } }),
                R("P562", 0, 86, null, 1.9), R("P456", 0, 106, "hind", 1.5),
                R("P257", 0, 42, null, 1.5), R("P255", 0, 32), R("P274", 22, 0), R("P080", 84, 0, null, 1.7),
            };
        }

        const double MawU = 0.0165, MawHeavyLegs = 1.3;                      // U0: walker units per design unit at the smallest size; HEAVY.legs
        static readonly string[] MawFins = { "P581", "P579", "P580", "P578", "P605", "P607", "P608", "P606" };   // FIN_DEFAULT
        static bool IsFin(string id) { foreach (var f in MawFins) if (f == id) return true; return false; }

        static WalkerRig Maw(WalkerKit kit, bool wraith)
        {
            var rows = wraith ? Wraith() : Serpent();
            double STEP = Math.Sqrt(3) * 13, U = MawU, gap0 = STEP * U;
            // the leg donor: LEG_FROM = "pincer", a walker's own plan (its blades, not a three-part leg design)
            RigPlan donor = SpeciesRig.Plans()["pincer"];
            var wings = new HashSet<string>(); foreach (var q in SpeciesRig.Plans().Values) if (!string.IsNullOrEmpty(q.wing)) wings.Add(q.wing);
            var def = new WalkerDef();
            var pieces = new List<PieceArt[]>(); var legs = new List<LimbDrawing[]>(); var arms = new List<LimbDrawing[]>();
            var legLens = new List<double>(); var missing = new List<string>();
            for (int i = 0; i < rows.Length; i++)
            {
                var r = rows[i];
                double gap = gap0 * (r.room != 0 ? r.room : 1);
                var polys = kit.Lines(r.id);
                if (kit.Part(r.id) == null) { missing.Add(r.id); continue; }
                double pw = kit.W(r.id), ph = kit.H(r.id);
                double k = (r.lng != 0 ? r.lng / ph : r.wide / pw) * U, half = pw * k / 2;
                var sg = new WalkerSeg { h = 0, gap = def.segs.Count != 0 ? gap : 0, zF = gap / 2, zB = -gap / 2 };
                var arts = new List<PieceArt>(); var legArt = new List<LimbDrawing>(); var armArt = new List<LimbDrawing>();
                // the centre part lies on the spine as drawn, arched a little across its width so it has a back to it
                var centre = new WalkerPart { id = r.id, polys = polys, cx = kit.Ox(r.id), cy = kit.Oy(r.id), k = k };
                sg.parts.Add(centre); arts.Add(new PieceArt { part = centre, rise = PieceRise.Arch, archHw = pw / 2, archH = half * 0.5 });
                // side parts hang from where they met the donor's body, mirrored, raised toward their tips; one that is a fin or some walker's wing beats
                foreach (var sd in r.sides)
                {
                    var q = kit.Lines(sd.id); if (q.Length == 0) { missing.Add(sd.id); continue; }
                    double jx, jy, tx, ty, jl; LimbArt.JointAndTip(q, out jx, out jy, out tx, out ty, out jl);
                    double ks = sd.len * U / (jl != 0 && !double.IsNaN(jl) ? jl : 1), rise = sd.rise.HasValue ? sd.rise.Value : 0.32;
                    bool wing = wings.Contains(sd.id);
                    if (wing || IsFin(sd.id))
                    {
                        var A = MawArm(sd.id, q, half, sd.len * U, wing ? 20 : 35, half * 0.3, wing ? new double[] { 24, 18, 14 } : new double[] { 16, 12, 9 }, wing ? 4.2 : 3, wing ? 0.25 : 0.4);
                        sg.arms.Add(A); armArt.Add(Wing(A, false));   // KitLook cuts an arm that has only artPolys without its faceUp: it is laid in the arm's own plane, as a species wing is
                        continue;
                    }
                    var side = new WalkerPart { id = sd.id, polys = q, cx = jx + half * 0.55 / ks, cy = jy + gap * 0.15 / ks, k = ks, mirror = true };
                    sg.parts.Add(side); arts.Add(new PieceArt { part = side, rise = PieceRise.Tip, tipRise = rise, tipJx = jx, tipJy = jy });
                }
                if (r.legs != null)
                {
                    double legLen0 = r.legs == "front" ? 96 : r.legs == "hind" ? 92 : 88;
                    double len = legLen0 * U * 1 * MawHeavyLegs;   // LEG[place].len * U * (plan.long || 1) * HEAVY.legs
                    legLens.Add(len);
                    LimbDrawing art; var L = MawLeg(kit, donor, r.legs, len, out art);
                    if (L != null)
                    {
                        // the hip sits on the rim of the row, toward the leg's side and its end of the body, as the Quad Mech's does
                        L.hip = new[] { Math.Max(half * 0.8, 0.06), 0.02, (L.ang < 90 ? 1 : L.ang > 90 ? -1 : 0) * 0.15 * len };
                        sg.legs.Add(L); legArt.Add(art);
                    }
                    else missing.Add("leg blades of " + donor.sheet);
                }
                def.segs.Add(sg); pieces.Add(arts.ToArray()); legs.Add(legArt.ToArray()); arms.Add(armArt.ToArray());
            }
            double Lm = 1;
            if (legLens.Count > 0) { var s = new List<double>(legLens); s.Sort(); Lm = s[s.Count >> 1]; }
            foreach (var sg in def.segs) sg.h = 0.5 * Lm;
            double Lsp = Lm / MawHeavyLegs;   // its speed from the kit's legs, not the longer ones
            def.smooth = false; def.flatLimbs = true; def.Lm = Lm;
            def.speed = 2.6 * M.Pow(Lsp, 0.6); def.cadence = 2;
            def.stride = (donor.stride.HasValue ? donor.stride.Value : 0.44) * Lm; def.lift = (donor.step.HasValue ? donor.step.Value : 0.3) * Lm;
            def.turn = 3.4; def.bob = donor.bob.HasValue ? donor.bob.Value : 0.012; def.climb = true;
            var rig = new WalkerRig { def = def, pieces = pieces.ToArray(), legs = legs.ToArray(), wings = arms.ToArray() };
            if (missing.Count > 0) rig.notes.Add("missing from the database, left out: " + string.Join(", ", missing.ToArray()));
            rig.notes.Add("the Maw's body only: its teeth, mouth and eye, and the game's own hold on its neck and gait, are not here");
            return rig;
        }

        // legOf: two of the donor's leg blades, a thigh and a shin, each one bone of the leg's IK chain, and a short foot with nothing drawn on it
        static WalkerLeg MawLeg(WalkerKit kit, RigPlan donor, string place, double len, out LimbDrawing art)
        {
            art = null;
            var L = donor.legs; if (L == null || L.Length == 0) return null;
            var l = place == "front" ? L[0] : place == "hind" ? L[L.Length - 1] : L[L.Length >> 1];
            var q = kit.Lines(l.id); if (q.Length == 0) return null;
            double spAng = place == "front" ? 52 : place == "hind" ? 128 : 90;
            // the donor's own splay, turned to face the Maw's way (front legs forward, hind back)
            double own = l.ang.HasValue ? l.ang.Value : spAng;
            double ang = place == "front" ? Math.Min(own, 90 - Math.Abs(90 - own)) : place == "hind" ? Math.Max(own, 90 + Math.Abs(90 - own)) : own;
            RigLegPlan other = l;
            foreach (var x in L) if (x.id != l.id && kit.Lines(x.id).Length != 0) { other = x; break; }
            var q2 = kit.Lines(other.id);
            var F2 = new[] { 0.5, 0.42, 0.08 };
            art = new LimbDrawing { cut = LimbArt.SegmentArt(new[] { q, q2, new double[0][] }, F2), len = len, fracs = F2, faceUp = true };
            // the foot rests well inside the leg's reach so the knee always bends; the knee juts forward on the front legs, back on the hind
            return new WalkerLeg { id = l.id, ang = ang, len = len, fracs = F2, reach = 0.55, pole = new[] { place == "front" ? 1.2 : place == "hind" ? -1.2 : 0.5, 0.6 }, knee = l.knee };
        }

        // armOf: a fin or a wing as SpeciesRig hangs a wing: the blade's own drawing along three bones, mounted on the rim, resting swept back, beating
        static WalkerArm MawArm(string id, double[][] q, double half, double len, double sweep, double my0, double[] amps, double rate, double ground)
        {
            double mx = Math.Max(half * 0.7, 0.05), my = my0 != 0 ? my0 : 0.03, mz = 0, a = sweep * Math.PI / 180, dx = Math.Cos(a), dz = -Math.Sin(a);
            return new WalkerArm
            {
                art = "MAW-" + id, artPolys = q, mount = new[] { mx, my, mz }, len = len, fracs = new[] { 0.4, 0.34, 0.26 },
                rest = new[] { mx + dx * len * 0.86, my + 0.12 * len, mz + dz * len * 0.86 },
                flap = new WalkerFlap { amps = amps, lags = new[] { 0, 0.1, 0.22 }, rate = rate, ground = ground },
            };
        }

        // ---- legs, solid ----

        /// <summary>The web's EcologyWalkers.LEGS: thick 0.55, detail 0.75, knee 0.1, res 36.</summary>
        public static SkinLegOptions LegOptions() { return new SkinLegOptions { thick = 0.55, detail = 0.75, knee = 0.1, res = 36 }; }

        /// <summary>One bake per leg drawing: [seg][src], null where it could not be made (then the leg stays lines). Both legs of a pair share it.</summary>
        public static SkinLegBake[][] BakeLegs(WalkerRig rig, SkinLegOptions opts = null)
        {
            var o = new SkinLegBake[rig.legs.Length][];
            for (int si = 0; si < o.Length; si++)
            {
                o[si] = new SkinLegBake[rig.legs[si].Length];
                for (int j = 0; j < o[si].Length; j++)
                {
                    var A = rig.legs[si][j]; if (A == null || A.cut == null) continue;
                    try { o[si][j] = SkinLeg.Bake(A.cut.ToLegSource(), opts ?? LegOptions()); } catch (Exception) { o[si][j] = null; }
                }
            }
            return o;
        }
    }
}
