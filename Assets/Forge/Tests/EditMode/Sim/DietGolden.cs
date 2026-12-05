// Shared by the diet's golden tests: the fixtures made by the web's own code (Fixtures/~gen/diet-gold.js: ecology-sim.js
// and ecology-diet.js run in Node from a seed, with the Rust engine on) and how a World with the diet on it is set up
// from them and compared with what they hold.
//
//   diet-rules.json     the rules alone: a tank of 100 filled from a seed, sensed once and never stepped; then 904
//                       operations (meals, traits and frames taken and dropped, offers passed, parasites, masses,
//                       energies, the one played by hand and its dashes, and runs of the diet's own step), with the
//                       creatures they touched after each, the whole tank after each run of steps, and the random
//                       stream's state after every one. No tank steps, so nothing chaotic: it must match everywhere.
//   diet-arena.json     95 hunters and prey in a small tank with pods, stepped 1500 times as a page does
//                       (EcologySim.step then EcologyDiet.step), one played by hand for a while, parasites given
//   diet-mixed220.json  the mixed tank of 220 in the larger view, 900 steps
//                       both: the random stream's state and the population's sums after every step, every event,
//                       and the whole tank's records at intervals
//
// Creatures are named by uid, the order they were made in: the id the World gives them.
using System;
using System.Collections.Generic;
using System.Text;
using Forge.Core.Tests;
using Forge.Sim.Diet;

namespace Forge.Sim.Tests
{
    static class DietGold
    {
        static DietData data;
        public static DietData Data()
        {
            if (data != null) return data;
            string dir = Environment.GetEnvironmentVariable("FORGE_DATA");
            if (string.IsNullOrEmpty(dir)) dir = System.IO.Path.Combine("Assets", "Forge", "Data");
            data = DietData.FromJson(System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "ecology", "foodweb.json")), Gold.Tables());
            return data;
        }

        public static double N(J j)
        {
            if (j.Type == J.T.Null) return double.NaN;
            if (j.Type == J.T.Bool) return j.B ? 1 : 0;
            if (j.Type == J.T.Str) return j.S == "nan" ? double.NaN : Gold.Num(j);   // "#..." is a number's 64 bits, so no parser's rounding stands between the web and the test
            return j.D;
        }

        /// <summary>The fixture's tank, filled as it was, with the diet on it and its pods laid.</summary>
        public static DietLayer Seeded(J fx, out World w)
        {
            var t = Gold.Tables(); var c = fx["cfg"]; double view = fx["view"].D;
            // the diet adds behaviour rows of its own: each tank gets its own copy of the table
            var d = new EcologyData { Species = t.Species, Behaviours = new BehaviourTable(t.Species.Count), Keys = t.Keys, Pop = t.Pop, Tier = t.Tier };
            Array.Copy(t.Behaviours.B, d.Behaviours.B, t.Species.Count * BehaviourTable.Stride);
            var cfg = new TankConfig { Size = c["size"].D, Speed = c["speed"].D, Sep = c["sep"].D, Align = c["align"].D, Coh = c["coh"].D, Dz = c["dz"].D, Flex = c["flex"].D, Bank = c["bank"].D, W = view * 4, H = view * 4, Personal = true, VRadius = c["vradius"].D, Swirl = c["swirl"].D, Respawn = true };
            w = new World(d, cfg, fx["seed"].U);
            if (fx.Has("want") && fx["want"].Type == J.T.Arr)
            {
                var want = new int[fx["want"].Count];
                for (int i = 0; i < want.Length; i++) want[i] = fx["want"][i].I;
                w.Populate(want);
            }
            else
            {
                var sp = fx["spawn"];
                for (int k = 0; k < sp.Count; k++)
                    for (int i = 0, n = sp[k][1].I; i < n; i++)
                    {
                        double x = w.Rng.Next() * cfg.W, y = w.Rng.Next() * cfg.H * 0.75, z = w.Rng.Next();
                        w.Spawn(sp[k][0].I, x, y, z);
                    }
            }
            var diet = DietLayer.Attach(w, Data());
            return diet;
        }

        public static void Pods(DietLayer diet, J pods)
        {
            int n = pods.Count; var x = new double[n]; var y = new double[n];
            for (int k = 0; k < n; k++) { x[k] = N(pods[k][0]); y[k] = N(pods[k][1]); }
            diet.SetPods(x, y, n, n > 0 ? N(pods[0][2]) : 0.93);
        }

        public static int Slot(World w, uint uid)
        {
            for (int p = 0; p < w.N; p++) if (w.R.Id[w.Ord[p]] == uid) return w.Ord[p];
            return -1;
        }

        /// <summary>One of the script's operations (diet-gold.js act). Returns what the web's call returned, as 1 or 0, or -1 for nothing.</summary>
        public static int Act(DietLayer diet, World w, J a)
        {
            string op = a["op"].Str; var D = diet.Data;
            int f = a.Has("uid") && a["uid"].Type != J.T.Null && a["uid"].U != 0 ? Slot(w, a["uid"].U) : -1;
            switch (op)
            {
                case "mine": diet.SetMine(f); return -1;
                case "infest": if (f >= 0) diet.Infest(f, true); return -1;
                case "dash": return diet.Dash() ? 1 : 0;
                case "steer": diet.Steer(N(a["x"]), N(a["y"]), a.Has("keep") && a["keep"].Type == J.T.Bool && a["keep"].B); return -1;
                case "depth": diet.Depth(N(a["dir"])); return -1;
                case "take":
                    if (f < 0) return 0;
                    if (a["kind"].Str == "frame") return diet.TakeFrame(f, D.FrameOf(a["key"].Str)) ? 1 : 0;
                    return diet.TakeTrait(f, D.TraitOf(a["key"].Str), a.Has("replace") && a["replace"].Type == J.T.Str ? D.TraitOf(a["replace"].Str) : -1) ? 1 : 0;
                case "drop": if (f >= 0) diet.Drop(f, D.TraitOf(a["key"].Str)); return -1;
                case "pass": if (f >= 0) diet.Pass(f); return -1;
                case "mass": if (f >= 0) diet.SetMass(f, N(a["mass"])); return -1;
                case "energy": if (f >= 0) diet.Energy[f] = N(a["energy"]); return -1;
                case "meals": if (f >= 0) w.R.Meals[f] = a["meals"].I; return -1;
                case "meal": { int p = Slot(w, a["prey"].U); if (f >= 0 && p >= 0) diet.Meal(f, p); return -1; }
                case "on": diet.SetOn(a["on"].I != 0); return -1;
                case "adapt": diet.Adapt = a["on"].I != 0; return -1;
                case "run": if (f >= 0) diet.StartRun(f); return -1;
                case "tick": for (int i = 0, n = a.Has("n") ? a["n"].I : 1; i < n; i++) diet.Step(1.0 / 60.0); return -1;
            }
            throw new ArgumentException("unknown op " + op);
        }

        public sealed class Diff
        {
            public int Bad, Compared; public double Worst; public string WorstWhat = "";
            public StringBuilder Text = new StringBuilder();
            public void No(string m) { Bad++; if (Text.Length < 1400) Text.Append(m).Append('\n'); }
            public void Num(string what, double want, double got, double tol)
            {
                Compared++;
                if (double.IsNaN(want) && double.IsNaN(got)) return;
                double d = Math.Abs(want - got), rel = d / Math.Max(1.0, Math.Abs(want));
                if (want == got) return;
                if (!(rel <= tol)) { No(what + ": " + got.ToString("R") + ", want " + want.ToString("R")); return; }
                if (rel > Worst) { Worst = rel; WorstWhat = what; }
            }
            public void Int(string what, long want, long got) { Compared++; if (want != got) No(what + ": " + got + ", want " + want); }
        }

        static readonly int[] BehCols = { BehaviourTable.School, BehaviourTable.SpeedMul, BehaviourTable.Glide, BehaviourTable.StopGo, BehaviourTable.Wander, BehaviourTable.MinSp, BehaviourTable.Puff, BehaviourTable.Cloak, BehaviourTable.Chase, BehaviourTable.Sight, BehaviourTable.Stalk, BehaviourTable.Graze, BehaviourTable.SpinCatch, BehaviourTable.Catch, BehaviourTable.Z0, BehaviourTable.Z1, BehaviourTable.Amphi, BehaviourTable.Dash, BehaviourTable.DashRange, BehaviourTable.DashMult, BehaviourTable.DashDur, BehaviourTable.DashCool };

        static string Keys(string[] names, byte[] a, int o, int n) { var sb = new StringBuilder(); for (int k = 0; k < n; k++) sb.Append(k > 0 ? "," : "").Append(names[a[o + k]]); return sb.ToString(); }
        static string Keys(J a) { var sb = new StringBuilder(); for (int k = 0; k < a.Count; k++) sb.Append(k > 0 ? "," : "").Append(a[k].Str); return sb.ToString(); }

        /// <summary>One creature's record against the fixture's. tol: for the numbers that pass through sin, cos or a long run of arithmetic; what is counted or chosen must be the same.</summary>
        public static void Creature(DietLayer d, World w, J c, double tol, Diff df, string at)
        {
            uint uid = c["uid"].U; int s = Slot(w, uid);
            string who = at + " #" + uid;
            if (s < 0) { df.No(who + ": not in the tank"); return; }
            var r = w.R; var D = d.Data; int sp = r.Species[s];
            df.Int(who + " species", c["sp"].I, sp);
            var gut = c["gut"]; df.Int(who + " gut length", gut.Count, d.GutN[s]);
            for (int k = 0; k < gut.Count && k < d.GutN[s]; k++) df.Int(who + " gut[" + k + "]", gut[k].I, d.Gut[s * d.GutCap + k]);
            df.Num(who + " mass", N(c["mass"]), d.Mass[s], 1e-12); df.Int(who + " tier", c["tier"].I, d.Tier[s]); df.Int(who + " native", c["native"].I, d.Native[s]);
            if (c["frame"].Str != D.FrameKey[d.Frame[s]]) df.No(who + " frame: " + D.FrameKey[d.Frame[s]] + ", want " + c["frame"].Str);
            if (c["nativeFrame"].Str != D.FrameKey[d.NativeFrame[s]]) df.No(who + " native frame: " + D.FrameKey[d.NativeFrame[s]] + ", want " + c["nativeFrame"].Str);
            string tr = Keys(D.TraitKey, d.Traits, s * DietLayer.TraitCap, d.TraitN[s]); df.Compared++;
            if (Keys(c["traits"]) != tr) df.No(who + " traits: [" + tr + "], want [" + Keys(c["traits"]) + "]");
            df.Num(who + " energy", N(c["energy"]), d.Energy[s], tol); df.Int(who + " meals", c["meals"].I, d.Meals[s]);
            df.Num(who + " scale0", N(c["scale0"]), d.Scale0[s], tol); df.Num(who + " wait", N(c["wait"]), d.Wait[s], tol);
            var of = c["offers"]; bool any = d.OfferFrameN[s] > 0 || d.OfferTraitN[s] > 0; df.Compared++;
            if ((of.Type != J.T.Null) != any) df.No(who + " offers: " + (any ? "some" : "none") + ", want " + (any ? "none" : "some"));
            else if (any)
            {
                string a = Keys(D.FrameKey, d.OfferFrames, s * DietData.MaxFrames, d.OfferFrameN[s]), b = Keys(D.TraitKey, d.OfferTraits, s * DietData.MaxTraits, d.OfferTraitN[s]);
                if (a != Keys(of[0]) || b != Keys(of[1])) df.No(who + " offers: [" + a + "] [" + b + "], want [" + Keys(of[0]) + "] [" + Keys(of[1]) + "]");
                df.Int(who + " passed", c["passed"].I, d.Offered(s) ? 0 : 1);
            }
            var pa = c["para"]; df.Int(who + " parasite", pa.Type != J.T.Null ? 1 : 0, d.Para[s]);
            if (pa.Type != J.T.Null && d.Para[s] != 0) { df.Num(who + " parasite time", N(pa[0]), d.ParaT[s], tol); df.Int(who + " parasite meals", pa[1].I, d.ParaMeals[s]); df.Int(who + " parasite shakes", pa[2].I, d.ParaShake[s]); }
            var fx = c["fx"]; string[] fxn = { "", "graft", "cocoon", "molt", "swarm" };
            string gotFx = fxn[d.Fx[s]], wantFx = fx.Type != J.T.Null ? fx[0].Str : ""; df.Compared++;
            if (gotFx != wantFx) df.No(who + " fx: " + gotFx + ", want " + wantFx); else if (wantFx != "") df.Num(who + " fx time", N(fx[1]), d.FxT[s], tol);
            df.Num(who + " harpoon cooling", N(c["hCool"]), d.HCool[s], tol); df.Num(who + " aim", N(c["aim"]), d.Aim[s], tol);
            var te = c["teth"]; df.Int(who + " line", te.Type != J.T.Null ? te[0].U : 0, d.Teth[s] >= 0 ? r.Id[d.Teth[s]] : 0);
            if (te.Type != J.T.Null && d.Teth[s] >= 0) df.Num(who + " line time", N(te[1]), d.TethT[s], tol);
            df.Int(who + " host", c["host"].U, d.HostOf[s] >= 0 && (r.Skip[d.HostOf[s]] & SkipBits.Dead) == 0 ? r.Id[d.HostOf[s]] : 0);
            df.Num(who + " upkeep", N(c["upkeep"]), d.Upkeep(s), 1e-12);
            df.Int(who + " own behaviour", c["own"].I, r.Bid[s] != sp ? 1 : 0); df.Int(who + " hunter", c["hunter"].I, (r.Cf[s] & CreatureFlags.Hunter) != 0 ? 1 : 0);
            df.Num(who + " escMul", N(c["escMul"]), r.EscMul[s], 0); df.Num(who + " sightMul", N(c["sightMul"]), r.SightMul[s], 1e-12); df.Num(who + " scale", N(c["scale"]), r.Scale[s], tol);
            df.Num(who + " full", N(c["full"]), r.Full[s], tol); df.Int(who + " tank meals", c["simMeals"].I, r.Meals[s]);
            // its behaviour, as the columns the tank steers by
            var be = c["beh"]; var B = w.Beh.B; int o = r.Bid[s] * BehaviourTable.Stride;
            bool dash = N(be[17]) != 0;
            for (int k = 0; k < BehCols.Length; k++)
            {
                double want = N(be[k]), got = B[o + BehCols[k]]; int col = BehCols[k];
                if (col == BehaviourTable.SpeedMul) want = EcoMath.Or(want, 1.0);
                if (col == BehaviourTable.Puff || col == BehaviourTable.Graze || col == BehaviourTable.SpinCatch) { want = EcoMath.Truthy(want) ? 1 : 0; got = EcoMath.Truthy(got) ? 1 : 0; }
                if (k >= 18 && !dash) continue;
                if (col == BehaviourTable.DashCool) want = EcoMath.Or(want, 0.0);
                df.Num(who + " behaviour column " + col, want, got, 1e-12);
            }
            // the columns the tank's eating rules read
            var row = c["row"]; d.WriteRow(s);
            df.Int(who + " row kind", row[0].I, r.Kind[s]); df.Num(who + " row weight", N(row[1]), r.Weight[s], tol); df.Num(who + " row jaw", N(row[2]), r.Jaw[s], 0); df.Int(who + " row tier", row[3].I, r.Tier[s]); df.Int(who + " row flags", row[4].L, r.Flags[s]);
            if (c.Has("x"))
            {
                df.Num(who + " x", N(c["x"]), r.X[s], tol); df.Num(who + " y", N(c["y"]), r.Y[s], tol); df.Num(who + " z", N(c["z"]), r.Z[s], tol); df.Num(who + " vx", N(c["vx"]), r.Vx[s], tol); df.Num(who + " vy", N(c["vy"]), r.Vy[s], tol);
                df.Num(who + " puff", N(c["puff"]), r.Puff[s], tol); df.Num(who + " fade", N(c["fade"]), r.Fade[s], tol); df.Num(who + " alarm", N(c["alarm"]), r.Alarm[s], tol); df.Num(who + " gulp", N(c["gulp"]), r.Gulp[s], tol);
                df.Num(who + " tuck goal", N(c["tuckGoal"]), r.TuckGoal[s], tol);
            }
        }

        /// <summary>The whole tank's records against a snapshot of the fixture's.</summary>
        public static void Whole(DietLayer d, World w, J snap, double tol, Diff df, string at)
        {
            var r = w.R; var fish = snap["fish"];
            df.Int(at + " creatures", snap["n"].I, w.N);
            if (snap["n"].I != w.N) return;
            if (fish.Type != J.T.Null)
            {
                for (int p = 0; p < w.N; p++) if (r.Id[w.Ord[p]] != fish[p]["uid"].U) { df.No(at + " place " + p + ": #" + r.Id[w.Ord[p]] + ", want #" + fish[p]["uid"].U); return; }
                for (int p = 0; p < w.N; p++) Creature(d, w, fish[p], tol, df, at);
            }
            var pend = snap["pending"]; df.Int(at + " pending", pend.Count, w.NPending);
            for (int k = 0; k < pend.Count && k < w.NPending; k++) { df.Int(at + " pending species " + k, pend[k][0].I, w.PendingSpecies[k]); df.Num(at + " pending time " + k, N(pend[k][1]), w.PendingT[k], tol); }
            var ca = snap["carcasses"]; df.Int(at + " carcasses", ca.Count, d.CarcassCount);
            for (int k = 0; k < ca.Count && k < d.CarcassCount; k++) { df.Num(at + " carcass x", N(ca[k][0]), d.CarcassX[k], tol); df.Num(at + " carcass z", N(ca[k][2]), d.CarcassZ[k], tol); df.Num(at + " carcass life", N(ca[k][3]), d.CarcassLife[k], tol); }
            var pods = snap["pods"]; df.Int(at + " pods", pods.Count, d.PodCount);
            for (int k = 0; k < pods.Count && k < d.PodCount; k++) { df.Int(at + " pod " + k + " open", pods[k][0].I, d.PodOpen[k]); df.Num(at + " pod " + k + " work", N(pods[k][1]), d.PodWork[k], tol); if (d.PodOpen[k] != 0) df.Num(at + " pod " + k + " reseal", N(pods[k][2]), d.PodReseal[k], tol); }
            var spo = snap["spores"]; df.Int(at + " spores", spo.Count, d.SporeCount);
            for (int k = 0; k < spo.Count && k < d.SporeCount; k++)
            {
                df.Num(at + " spore x", N(spo[k][0]), d.SporeX[k], tol); df.Num(at + " spore y", N(spo[k][1]), d.SporeY[k], tol); df.Num(at + " spore z", N(spo[k][2]), d.SporeZ[k], tol);
                df.Num(at + " spore vx", N(spo[k][3]), d.SporeVx[k], tol); df.Num(at + " spore vy", N(spo[k][4]), d.SporeVy[k], tol); df.Num(at + " spore life", N(spo[k][5]), d.SporeLife[k], tol);
            }
            var lu = snap["lurers"]; int live = 0;
            for (int k = 0; k < d.LurerCount; k++) if ((r.Skip[d.LurerAt(k)] & SkipBits.Dead) == 0) live++;
            int wantLive = 0; for (int k = 0; k < lu.Count; k++) if (Slot(w, lu[k].U) >= 0) wantLive++;
            df.Int(at + " living lurers", wantLive, live);
            df.Int(at + " tethers", snap["tethers"].Count, d.TetherCount);
            df.Int(at + " mine", Slot(w, snap["mine"].U) >= 0 ? snap["mine"].U : 0, d.Mine >= 0 ? r.Id[d.Mine] : 0);
            var st = d.ReadStats(); var ws = snap["stats"];
            df.Int(at + " small", ws["tiers"][0].I, st.Tier0); df.Int(at + " mid", ws["tiers"][1].I, st.Tier1); df.Int(at + " large", ws["tiers"][2].I, st.Tier2);
            df.Int(at + " parasites", ws["para"].I, st.Parasites); df.Int(at + " changed", ws["changed"].I, st.Changed); df.Int(at + " open pods", ws["open"].I, st.Open);
            var atl = snap["atlas"];
            for (int k = 0; k < atl.Count; k++)
            {
                string key = atl[k][0].Str; int bar = key.IndexOf('|'); int cell = D(d).FrameOf(key.Substring(0, bar)) * d.Rules.TierMass.Length + int.Parse(key.Substring(bar + 1));
                df.Int(at + " atlas " + key + " score", atl[k][1].I, d.AtlasScore[cell]); df.Int(at + " atlas " + key + " holder", atl[k][2].U, d.AtlasId[cell]);
            }
        }
        static DietData D(DietLayer d) { return d.Data; }

        static readonly string[] KindNames = { "", "graft", "cocoon", "molt", "swarm", "shed", "sting", "harpoon", "miss", "crack", "parasite", "parasite-out", "won", "lost" };
        /// <summary>The web's own kinds of event, in order, as "kind#uid" (the port's extra kinds left out).</summary>
        public static List<string> WebEvents(DietLayer d)
        {
            var l = new List<string>();
            for (int k = 0; k < d.EventCount; k++) { var e = d.Events[k]; if ((int)e.Kind < KindNames.Length) l.Add(KindNames[(int)e.Kind] + "#" + e.AId); }
            return l;
        }
        public static List<string> WebEvents(J events)
        {
            var l = new List<string>();
            for (int k = 0; k < events.Count; k++) l.Add(events[k][1].Str + "#" + events[k][2].U);
            return l;
        }
    }
}
