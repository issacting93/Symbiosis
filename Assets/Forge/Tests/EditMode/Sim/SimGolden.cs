// Shared by the simulation's golden tests: the fixtures made by the Rust engine (Fixtures/~gen/gold.rs, a tank with no
// page around the real engine) and how a World is set up from them, loaded with a snapshot, and compared with one.
//
//   sim-tables.json   the species and behaviour tables, from the web's own buildSpeciesRuntime and behRow (~gen/tables.js)
//   sim-<name>.json   a seeded tank stepped at 1/60 s: the random stream's state after every step, the creatures' count,
//                     mean speed and how many are held after every step, every event, and whole snapshots in pairs
//                     (before and after one step) at the start, at the first of each kind of event and the first birth
//       small     37 creatures picked to take every turn steering has, in a small tank: a pair too at the first bolt,
//                 scatter, lunge, periodic dash, target found and lost, hunt given up, last-seen search, spin, puff,
//                 cloak, stalk, and walker leaving the floor
//       mixed60   61 creatures in the combat page's tank, by the species' populations;  mixed220: 217 in a larger one
//       arena     85 hunters and prey in a small tank: catches, escapes, meals, births
//       diet      the same under a made-up diet (eat.rs mode 2: the body web, its fears, its sting)
//
// A snapshot's row is one creature in the list's order: slot, species, skip, id, meals, darkRoll, the 70 named fields
// of world.rs in its order, the spine (40), its depth (20), its roll (20). null is NaN, "inf" infinity, and a number
// that is neither whole nor a 32-bit one is its 64 bits in hex ("#3ff8..."), so no parser's rounding stands between
// the engine and the test.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Forge.Core;
using Forge.Core.Tests;

namespace Forge.Sim.Tests
{
    /// <summary>The made-up diet of the sim-diet fixture: every creature by its body, a few species stinging, plated or clawed (gold.rs sync, mode 2).</summary>
    sealed class FixtureDiet : NoHost
    {
        public int[] Tier;
        public override void Sync(World w)
        {
            var r = w.R; var beh = w.Beh.B;
            for (int p = 0; p < w.N; p++)
            {
                int s = w.Ord[p], sp = r.Species[s], b = sp * BehaviourTable.Stride;
                double len = w.Config.Size * r.Scale[s] * w.Species.Length[sp];
                bool grazes = EcoMath.Truthy(beh[b + BehaviourTable.Graze]) || EcoMath.Truthy(beh[b + BehaviourTable.SpinCatch]);
                bool schools = beh[b + BehaviourTable.School] >= 0.9;
                r.Kind[s] = sp; r.Weight[s] = len * len * len; r.Jaw[s] = 0; r.Tier[s] = Tier[sp];
                r.Flags[s] = EatFlags.Diet | (w.Species.HasPrey[sp] != 0 ? EatFlags.Hunts : 0u) | (grazes ? EatFlags.Graze | EatFlags.BodySieve : 0u) | (schools ? EatFlags.School | EatFlags.BodySchools : 0u)
                    | (sp % 7 == 0 ? EatFlags.Sting : 0u) | (sp % 5 == 3 ? EatFlags.BodyPlate : 0u) | (sp % 6 == 1 ? EatFlags.BodyClaw : 0u);
            }
        }
    }

    static class Gold
    {
        public const int Head = 6, Fields = 70, RowLen = Head + Fields + 80;
        public static readonly string[] FieldNames =
        {
            "X", "Y", "Z", "VX", "VY", "ANG", "SCALE", "DEPTH", "FADE", "PHASE", "ALARM", "FLEE_X", "FLEE_Y", "DASH_T", "SPIN_T", "TURN_S", "TUCK", "PUFF", "ALERT", "CLOAK", "GLIDE", "FLAP", "GROUND",
            "COOL", "NEXT_DASH", "FULL", "GULP", "HIDE", "BOLDNESS", "PULSE_T", "NEXT_SPIN", "SETTLE_T", "GROUND_GOAL", "WANDER_A", "WANDER_MUL", "RING", "Z_PREF", "Z_GOAL", "Z_GOAL_HOST", "SEED", "TUCK_GOAL", "DASH_ANG",
            "TARGET", "IGNORE", "LS_X", "LS_Y", "LS_T", "BEST_D", "CHASE_T", "IGNORE_T", "STALK_T", "SIGHT_MUL", "BID", "CF", "STEER_X", "STEER_Y", "HOLDS", "HK", "W_FX", "W_FY", "W_CRUISE", "W_THREAT", "W_DASH", "ON",
            "CAUGHT_BY", "HOLDING", "STRUGGLE_T", "STRUGGLE_T0", "TRY_T", "ESC_MUL",
        };

        public static double Num(J j)
        {
            if (j.Type == J.T.Null) return double.NaN;
            if (j.Type == J.T.Str)
            {
                string t = j.Str;
                if (t.Length == 17 && t[0] == '#') return BitConverter.Int64BitsToDouble(long.Parse(t.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture));   // the number's bits: exact whatever the parser
                return t == "inf" ? double.PositiveInfinity : t == "-inf" ? double.NegativeInfinity : double.Parse(t, CultureInfo.InvariantCulture);
            }
            return j.D;
        }

        static EcologyData tables;
        /// <summary>The tables as the web's own code makes them (sim-tables.json).</summary>
        public static EcologyData Tables()
        {
            if (tables != null) return tables;
            var t = J.Load("sim-tables.json");
            int n = t["keys"].Count;
            var d = new EcologyData { Species = new SpeciesTable(n), Behaviours = new BehaviourTable(n), Keys = new string[n], Pop = new double[n], Tier = new int[n] };
            for (int i = 0; i < n; i++)
            {
                d.Keys[i] = t["keys"][i].Str;
                var sr = t["species"][i]; var sp = d.Species;
                sp.Sep[i] = Num(sr[0]); sp.Length[i] = Num(sr[1]); sp.Speed[i] = Num(sr[2]); sp.Waves[i] = Num(sr[3]); sp.Bend[i] = Num(sr[4]); sp.Wing[i] = Num(sr[5]);
                sp.Pred[i] = (byte)Num(sr[6]); sp.Preds[i] = (byte)Num(sr[7]); sp.Hosts[i] = (byte)Num(sr[8]); sp.HasPrey[i] = (byte)Num(sr[9]);
                string prey = t["prey"][i].Str, preds = t["predators"][i].Str;
                for (int o = 0; o < n; o++) { sp.Menu[i * n + o] = (byte)(prey[o] - '0'); sp.Predators[i * n + o] = (byte)(preds[o] - '0'); }
                var br = t["beh"][i];
                for (int k = 0; k < BehaviourTable.EngineColumns; k++) d.Behaviours.B[i * BehaviourTable.Stride + k] = Num(br[k]);
                d.Behaviours.B[i * BehaviourTable.Stride + BehaviourTable.Sting] = Num(t["sting"][i]);
                d.Behaviours.B[i * BehaviourTable.Stride + BehaviourTable.Rest] = Num(t["rest"][i]);
                d.Behaviours.B[i * BehaviourTable.Stride + BehaviourTable.Blink] = Num(t["blink"][i]);
                d.Pop[i] = Num(t["pop"][i]); d.Tier[i] = t["tier"][i].I;
            }
            d.Species.Keys = d.Keys;
            return tables = d;
        }

        /// <summary>An empty tank set up as the fixture's was.</summary>
        public static World NewWorld(J fx)
        {
            var d = Tables(); var c = fx["cfg"];
            var cfg = new TankConfig { Size = c["size"].D, Speed = c["speed"].D, Sep = c["sep"].D, Align = c["align"].D, Coh = c["coh"].D, Dz = c["dz"].D, Flex = c["flex"].D, Bank = c["bank"].D, W = c["w"].D, H = c["h"].D, Personal = true, VRadius = 0.8, Swirl = 1.2, Respawn = fx["respawn"].Bool };
            var w = new World(d, cfg, fx["seed"].U);
            if (fx["mode"].I == 2)
            {
                w.Rules = new EatRules { Packed = EatRules.ModeDiet | EatRules.On | EatRules.Body | EatRules.Fears, Wisp = -1, Web = WebRules.Default };
                w.CatchMode = 2; w.HostFears = true;
                w.Host = new FixtureDiet { Tier = d.Tier };
            }
            return w;
        }

        /// <summary>The tank filled from its seed, as the fixture's was.</summary>
        public static World Seeded(J fx)
        {
            var w = NewWorld(fx);
            var want = new int[fx["want"].Count];
            for (int i = 0; i < want.Length; i++) want[i] = fx["want"][i].I;
            w.Populate(want);
            w.ClearEvents();
            return w;
        }

        // ---- a named field of world.rs, in a World's rows ----

        static double Ref(int v) { return v; }
        public static double Get(CreatureRows r, int s, int f)
        {
            switch (f)
            {
                case 0: return r.X[s]; case 1: return r.Y[s]; case 2: return r.Z[s]; case 3: return r.Vx[s]; case 4: return r.Vy[s]; case 5: return r.Ang[s];
                case 6: return r.Scale[s]; case 7: return r.Depth[s]; case 8: return r.Fade[s]; case 9: return r.Phase[s]; case 10: return r.Alarm[s];
                case 11: return r.FleeX[s]; case 12: return r.FleeY[s]; case 13: return r.DashT[s]; case 14: return r.SpinT[s]; case 15: return r.TurnS[s];
                case 16: return r.Tuck[s]; case 17: return r.Puff[s]; case 18: return r.Alert[s]; case 19: return r.Cloak[s]; case 20: return r.Glide[s];
                case 21: return r.Flap[s]; case 22: return r.Ground[s]; case 23: return r.Cool[s]; case 24: return r.NextDash[s]; case 25: return r.Full[s];
                case 26: return r.Gulp[s]; case 27: return r.Hide[s]; case 28: return r.Boldness[s]; case 29: return r.PulseT[s]; case 30: return r.NextSpin[s];
                case 31: return r.SettleT[s]; case 32: return r.GroundGoal[s]; case 33: return r.WanderA[s]; case 34: return r.WanderMul[s]; case 35: return r.Ring[s];
                case 36: return r.ZPref[s]; case 37: return r.ZGoal[s]; case 38: return r.ZGoalHost[s]; case 39: return r.Seed[s]; case 40: return r.TuckGoal[s];
                case 41: return r.DashAng[s]; case 42: return Ref(r.Target[s]); case 43: return Ref(r.Ignore[s]); case 44: return r.LsX[s]; case 45: return r.LsY[s];
                case 46: return r.LsT[s]; case 47: return r.BestD[s]; case 48: return r.ChaseT[s]; case 49: return r.IgnoreT[s]; case 50: return r.StalkT[s];
                case 51: return r.SightMul[s]; case 52: return r.Bid[s]; case 53: return r.Cf[s]; case 54: return r.SteerX[s]; case 55: return r.SteerY[s];
                case 56: return r.Holding[s] != -1 ? 1 : 0; case 57: return r.Hk[s]; case 58: return r.WFx[s]; case 59: return r.WFy[s]; case 60: return r.WCruise[s];
                case 61: return r.WThreat[s]; case 62: return r.WDash[s]; case 63: return r.On[s]; case 64: return Ref(r.CaughtBy[s]); case 65: return Ref(r.Holding[s]);
                case 66: return r.StruggleT[s]; case 67: return r.StruggleT0[s]; case 68: return r.TryT[s]; case 69: return r.EscMul[s];
            }
            throw new ArgumentException("field " + f);
        }

        static int Int(double v) { return double.IsNaN(v) ? -1 : (int)v; }
        public static void Set(CreatureRows r, int s, int f, double v)
        {
            switch (f)
            {
                case 0: r.X[s] = v; break; case 1: r.Y[s] = v; break; case 2: r.Z[s] = v; break; case 3: r.Vx[s] = v; break; case 4: r.Vy[s] = v; break; case 5: r.Ang[s] = v; break;
                case 6: r.Scale[s] = v; break; case 7: r.Depth[s] = v; break; case 8: r.Fade[s] = v; break; case 9: r.Phase[s] = v; break; case 10: r.Alarm[s] = v; break;
                case 11: r.FleeX[s] = v; break; case 12: r.FleeY[s] = v; break; case 13: r.DashT[s] = v; break; case 14: r.SpinT[s] = v; break; case 15: r.TurnS[s] = v; break;
                case 16: r.Tuck[s] = v; break; case 17: r.Puff[s] = v; break; case 18: r.Alert[s] = v; break; case 19: r.Cloak[s] = v; break; case 20: r.Glide[s] = v; break;
                case 21: r.Flap[s] = v; break; case 22: r.Ground[s] = v; break; case 23: r.Cool[s] = v; break; case 24: r.NextDash[s] = v; break; case 25: r.Full[s] = v; break;
                case 26: r.Gulp[s] = v; break; case 27: r.Hide[s] = v; break; case 28: r.Boldness[s] = v; break; case 29: r.PulseT[s] = v; break; case 30: r.NextSpin[s] = v; break;
                case 31: r.SettleT[s] = v; break; case 32: r.GroundGoal[s] = v; break; case 33: r.WanderA[s] = v; break; case 34: r.WanderMul[s] = v; break; case 35: r.Ring[s] = v; break;
                case 36: r.ZPref[s] = v; break; case 37: r.ZGoal[s] = v; break; case 38: r.ZGoalHost[s] = v; break; case 39: r.Seed[s] = v; break; case 40: r.TuckGoal[s] = v; break;
                case 41: r.DashAng[s] = v; break; case 42: r.Target[s] = Int(v); break; case 43: r.Ignore[s] = Int(v); break; case 44: r.LsX[s] = v; break; case 45: r.LsY[s] = v; break;
                case 46: r.LsT[s] = v; break; case 47: r.BestD[s] = v; break; case 48: r.ChaseT[s] = v; break; case 49: r.IgnoreT[s] = v; break; case 50: r.StalkT[s] = v; break;
                case 51: r.SightMul[s] = v; break; case 52: r.Bid[s] = Int(v); break; case 53: r.Cf[s] = double.IsNaN(v) ? 0u : (uint)v; break; case 54: r.SteerX[s] = double.IsNaN(v) ? 0 : v; break; case 55: r.SteerY[s] = double.IsNaN(v) ? 0 : v; break;
                case 56: break; case 57: r.Hk[s] = Int(v); break; case 58: r.WFx[s] = v; break; case 59: r.WFy[s] = v; break; case 60: r.WCruise[s] = v; break;
                case 61: r.WThreat[s] = v; break; case 62: r.WDash[s] = (byte)(EcoMath.Truthy(v) ? 1 : 0); break; case 63: r.On[s] = (byte)(EcoMath.Truthy(v) ? 1 : 0); break;
                case 64: r.CaughtBy[s] = Int(v); break; case 65: r.Holding[s] = Int(v); break;
                case 66: r.StruggleT[s] = v; break; case 67: r.StruggleT0[s] = v; break; case 68: r.TryT[s] = v; break; case 69: r.EscMul[s] = v; break;
                default: throw new ArgumentException("field " + f);
            }
        }

        /// <summary>Put a snapshot's whole state into a world made by NewWorld: what a step reads.</summary>
        public static void Load(World w, J snap)
        {
            var rows = snap["rows"]; int n = rows.Count, top = snap["slotTop"].I;
            var free = new int[snap["free"].Count];
            for (int i = 0; i < free.Length; i++) free[i] = snap["free"][i].I;
            w.N = 0;
            w.RestoreSlots(top, free, free.Length, snap["nextId"].U);
            w.Reserve(Math.Max(top, n) + 8);
            var r = w.R;
            for (int s = 0; s < top; s++) r.Clear(s);
            for (int i = 0; i < n; i++)
            {
                var row = rows[i];
                int s = row[0].I;
                w.Ord[i] = s;
                r.Species[s] = row[1].I; r.Skip[s] = (byte)row[2].I; r.Id[s] = row[3].U; r.Meals[s] = row[4].I; r.DarkRoll[s] = Num(row[5]);
                for (int f = 0; f < Fields; f++) Set(r, s, f, Num(row[Head + f]));
                if (r.Bid[s] < 0) r.Bid[s] = r.Species[s];   // before its first step the engine's row has no behaviour yet: the page's sync writes it
                for (int k = 0; k < 40; k++) r.Chain[s * 40 + k] = (float)Num(row[Head + Fields + k]);
                for (int k = 0; k < 20; k++) { r.Cz[s * 20 + k] = (float)Num(row[Head + Fields + 40 + k]); r.Croll[s * 20 + k] = (float)Num(row[Head + Fields + 60 + k]); }
            }
            w.N = n;
            w.SimT = Num(snap["simT"]); w.StepCount = snap["step"].I;
            w.Rng = new Rng(snap["rng"].U);
            var pend = snap["pending"];
            if (w.PendingT.Length < pend.Count) { w.PendingT = new double[pend.Count * 2]; w.PendingSpecies = new int[pend.Count * 2]; }
            w.NPending = pend.Count;
            for (int i = 0; i < pend.Count; i++) { w.PendingSpecies[i] = pend[i][0].I; w.PendingT[i] = Num(pend[i][1]); }
            for (int i = 0; i < w.Pressure.Length; i++) w.Pressure[i] = Num(snap["pressure"][i]);
            for (int i = 0; i < w.Species.Count; i++) for (int k = 0; k < 4; k++) w.Tally[i * 4 + k] = snap["tally"][i][k].I;
            w.ClearEvents();
        }

        /// <summary>How a world differs from a snapshot.</summary>
        public sealed class Diff
        {
            public int Bad, Compared;
            /// <summary>The largest difference among the plain numbers, and among the spine's 32-bit numbers (both relative to the larger of 1 and the value; one last digit of a 32-bit number is 1.2e-7 of it).</summary>
            public double MaxRel, MaxSpine;
            public string WorstField = "";
            public readonly StringBuilder Text = new StringBuilder();
            public void Note(string s) { Bad++; if (Text.Length < 900) Text.Append(s).Append('\n'); }
        }

        static double AngDiff(double a, double b)
        {
            double d = Math.Abs(a - b) % (2 * Math.PI);
            return d > Math.PI ? 2 * Math.PI - d : d;
        }

        /// <summary>Compare a world with a snapshot: structure exactly (the list, slots, species, who is dead or held, ids, references), numbers within tol and the spine's 32-bit numbers within spineTol (both relative to max(1, |value|); angles around the circle).</summary>
        public static Diff Compare(World w, J snap, double tol, double spineTol)
        {
            var d = new Diff(); var r = w.R; var rows = snap["rows"];
            if (w.N != rows.Count) { d.Note("creatures: " + w.N + ", want " + rows.Count); return d; }
            if (w.Rng.State != snap["rng"].U) d.Note("the random stream: state " + w.Rng.State + ", want " + snap["rng"].U);
            if (Math.Abs(w.SimT - Num(snap["simT"])) > 1e-9) d.Note("simT " + w.SimT);
            if (w.NPending != snap["pending"].Count) d.Note("pending: " + w.NPending + ", want " + snap["pending"].Count);
            else for (int i = 0; i < w.NPending; i++) if (w.PendingSpecies[i] != snap["pending"][i][0].I || Math.Abs(w.PendingT[i] - Num(snap["pending"][i][1])) > tol * 10) d.Note("pending " + i);
            for (int i = 0; i < w.Pressure.Length; i++) if (Math.Abs(w.Pressure[i] - Num(snap["pressure"][i])) > tol) d.Note("pressure " + i);
            for (int i = 0; i < w.Species.Count; i++) for (int k = 0; k < 4; k++) if (w.Tally[i * 4 + k] != snap["tally"][i][k].I) d.Note("tally " + i + "." + k + " = " + w.Tally[i * 4 + k] + ", want " + snap["tally"][i][k].I);
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i]; int s = w.Ord[i];
                if (s != row[0].I) { d.Note("place " + i + ": slot " + s + ", want " + row[0].I); continue; }
                if (r.Species[s] != row[1].I || r.Skip[s] != row[2].I || r.Id[s] != row[3].U || r.Meals[s] != row[4].I)
                    d.Note("place " + i + ": species/skip/id/meals " + r.Species[s] + "/" + r.Skip[s] + "/" + r.Id[s] + "/" + r.Meals[s] + ", want " + row[1].I + "/" + row[2].I + "/" + row[3].U + "/" + row[4].I);
                if (r.DarkRoll[s] != Num(row[5])) d.Note("place " + i + ": darkRoll");
                for (int f = 0; f < Fields; f++)
                {
                    if (f == 56) continue;   // HOLDS: the page's copy of "it holds something"; here it is Holding itself
                    double want = Num(row[Head + f]), got = Get(r, s, f);
                    if (f == 52 && double.IsNaN(want)) continue;   // BID before the first step: not yet written by the page's sync
                    d.Compared++;
                    bool refField = f == 42 || f == 43 || f == 52 || f == 53 || f == 57 || f == 62 || f == 63 || f == 64 || f == 65;
                    if (refField)
                    {
                        // whole numbers: a slot, a behaviour, flags. Unset (NaN) in the engine is -1 or 0 here.
                        double wantN = double.IsNaN(want) ? (f == 53 || f == 62 || f == 63 ? 0 : -1) : want;
                        if (f == 54 || f == 55) wantN = double.IsNaN(want) ? 0 : want;
                        if (got != wantN) d.Note("place " + i + " " + FieldNames[f] + " = " + got + ", want " + want);
                        continue;
                    }
                    if ((f == 54 || f == 55) && double.IsNaN(want)) want = 0;
                    if (double.IsNaN(want) || double.IsNaN(got)) { if (double.IsNaN(want) != double.IsNaN(got)) d.Note("place " + i + " " + FieldNames[f] + " = " + got + ", want " + want); continue; }
                    if (double.IsInfinity(want) || double.IsInfinity(got)) { if (want != got) d.Note("place " + i + " " + FieldNames[f] + " = " + got + ", want " + want); continue; }
                    double e = (f == 5 || f == 41 ? AngDiff(got, want) : Math.Abs(got - want)) / Math.Max(1.0, Math.Abs(want));
                    if (e > d.MaxRel) { d.MaxRel = e; d.WorstField = FieldNames[f]; }
                    if (e > tol) d.Note("place " + i + " " + FieldNames[f] + " = " + got.ToString("R", CultureInfo.InvariantCulture) + ", want " + want.ToString("R", CultureInfo.InvariantCulture));
                }
                for (int k = 0; k < 80; k++)
                {
                    double want = (float)Num(row[Head + Fields + k]);   // a 32-bit number, printed as the shortest decimal that reads back as it
                    double got = k < 40 ? r.Chain[s * 40 + k] : k < 60 ? r.Cz[s * 20 + k - 40] : r.Croll[s * 20 + k - 60];
                    double e = Math.Abs(got - want) / Math.Max(1.0, Math.Abs(want));
                    d.Compared++;
                    if (e > d.MaxSpine) d.MaxSpine = e;
                    if (!(e <= spineTol)) d.Note("place " + i + " spine[" + k + "] = " + got.ToString("R", CultureInfo.InvariantCulture) + ", want " + want.ToString("R", CultureInfo.InvariantCulture));
                }
            }
            return d;
        }
    }
}
