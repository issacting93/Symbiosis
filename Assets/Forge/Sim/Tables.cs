// The behaviours as steering reads them, and the species and behaviour tables built from the exported data.
//
// BehaviourTable is world.rs `beh` (one row of numbers per behaviour, the B_* columns by the same names and numbers,
// as ecology-sim.js behRow writes them), with three columns more that the page read off the behaviour object itself:
// Sting (hunterCache), Rest (a meal's rest: eat.rs E_REST / E_REST_SP) and Blink (the drawing).
// The first SpeciesTable.Count rows are the species' own behaviours, row = species index; a host that gives a creature
// a behaviour of its own (the web's f.beh) adds a row and writes its number to CreatureRows.Bid.
//
// EcologyData.FromJson is ecology-sim.js buildSpeciesRuntime over Data/ecology/foodweb.json (the species' order) and
// Data/species/<key>.json (swim, wing, tier, and the raw BEH and ECO objects kept as text in beh.json and eco.json).

using System;
using System.Collections.Generic;
using Forge.Core;

namespace Forge.Sim
{
    public sealed class BehaviourTable
    {
        public const int School = 0, Train = 1, SepMul = 2, Contagion = 3;
        /// <summary>1 bolt, 2 scatter, 3 hide, 4 none, 0 anything else.</summary>
        public const int Flee = 4;
        public const int Puff = 5;
        /// <summary>0 no dash, 1 periodic, 2 chase, 3 another kind.</summary>
        public const int Dash = 6;
        public const int DashDur = 7, DashE0 = 8, DashE1 = 9, DashCool = 10;
        /// <summary>0 it does not walk, 1 its home is the water, 2 the ground, 3 elsewhere.</summary>
        public const int Amphi = 11;
        public const int Settle0 = 12, Settle1 = 13, Rise0 = 14, Rise1 = 15, Light = 16, StopGo = 17;
        public const int Pulse = 18, PulsePeriod = 19, PulseGain = 20, Spin = 21, SpinDur = 22, SpinE0 = 23, SpinE1 = 24;
        public const int Vortex = 25, Z0 = 26, Z1 = 27, Dive = 28, WanderRate = 29, Wander = 30, Lured = 31;
        public const int Graze = 32, SpinCatch = 33, Chase = 34, Stalk = 35, Lure = 36, Sight = 37, GiveUp = 38, DashRange = 39, DashWait = 40;
        public const int SpeedMul = 41, DashMult = 42, MinSp = 43, Turn = 44, Glide = 45, Cloak = 46, Catch = 47;
        /// <summary>world.rs BEH: the columns the engine's table has.</summary>
        public const int EngineColumns = 48;
        // read off the behaviour object by the page
        public const int Sting = 48, Rest = 49, Blink = 50;
        public const int Stride = 51;

        public int Count;
        /// <summary>B[bid * Stride + column].</summary>
        public double[] B = new double[0];

        public BehaviourTable(int n = 0) { Reserve(n); Count = n; }

        public void Reserve(int n)
        {
            if (n * Stride <= B.Length) return;
            int cap = 32;
            while (cap < n) cap <<= 1;
            var b = new double[cap * Stride];
            Array.Copy(B, b, B.Length);
            B = b;
        }

        /// <summary>A new row, a copy of row `from` (a creature's own behaviour starts as its species'); returns its number. Not mid-step.</summary>
        public int Add(int from = -1)
        {
            Reserve(Count + 1);
            int id = Count++;
            if (from >= 0) Array.Copy(B, from * Stride, B, id * Stride, Stride);
            else Plain(id);
            return id;
        }

        public double this[int bid, int column]
        {
            get { return B[bid * Stride + column]; }
            set { B[bid * Stride + column] = value; }
        }

        /// <summary>ecology-sim.js PLAIN through behRow: the behaviour of a species with none of its own.</summary>
        public void Plain(int id)
        {
            int o = id * Stride;
            for (int k = 0; k < Stride; k++) B[o + k] = double.NaN;
            B[o + School] = 1; B[o + SepMul] = 1; B[o + Flee] = 0; B[o + Puff] = 0; B[o + Dash] = 0; B[o + DashDur] = 0; B[o + DashCool] = 0;
            B[o + Amphi] = 0; B[o + Settle0] = 5; B[o + Settle1] = 10; B[o + Rise0] = 8; B[o + Rise1] = 16;
            B[o + Pulse] = 0; B[o + PulsePeriod] = 0; B[o + PulseGain] = 0; B[o + Spin] = 0; B[o + SpinDur] = 0; B[o + SpinE0] = 0; B[o + SpinE1] = 0;
            B[o + Vortex] = 1; B[o + Z0] = 0; B[o + Z1] = 1; B[o + Wander] = 0.35; B[o + Lured] = 1; B[o + DashRange] = 0; B[o + DashWait] = 0;
            B[o + SpeedMul] = 1; B[o + DashMult] = 1.8; B[o + MinSp] = 0.35; B[o + Turn] = 1e5; B[o + Sting] = 0; B[o + Blink] = 0;
        }
    }

    /// <summary>The species and their behaviours, as the tank's runtime derives them from the species data.</summary>
    public sealed class EcologyData
    {
        public SpeciesTable Species;
        public BehaviourTable Behaviours;
        public string[] Keys;
        /// <summary>ECO pop: the species' share of a mixed tank.</summary>
        public double[] Pop;
        /// <summary>0 small, 1 mid, 2 large (the species file's tier - 1).</summary>
        public int[] Tier;
        /// <summary>Swim amp and ampPow: the drawing's body wave, not the simulation's.</summary>
        public double[] Amp, AmpPow;

        public int IndexOf(string key) { return Array.IndexOf(Keys, key); }

        /// <summary>ecology-sim.js desired(): each species' number in a mixed tank of `count` creatures.</summary>
        public int[] Desired(double count)
        {
            double total = 0;
            for (int i = 0; i < Pop.Length; i++) total += Pop[i];
            var want = new int[Pop.Length];
            for (int i = 0; i < Pop.Length; i++) want[i] = (int)Math.Floor(Pop[i] * count / total + 0.5);   // Math.round
            return want;
        }

        /// <summary>From the exported data: foodweb.json's text, and the text of species/&lt;key&gt;.json for a key.</summary>
        public static EcologyData FromJson(string foodwebJson, Func<string, string> speciesJson)
        {
            var menus = ForgeJson.Parse(foodwebJson)["menus"];
            int n = menus.Count;
            var d = new EcologyData { Species = new SpeciesTable(n), Behaviours = new BehaviourTable(n), Keys = new string[n], Pop = new double[n], Tier = new int[n], Amp = new double[n], AmpPow = new double[n] };
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < n; i++) { d.Keys[i] = menus[i]["key"].AsString; index[d.Keys[i]] = i; }
            d.Species.Keys = d.Keys;
            var sp = d.Species; var T = d.Behaviours.B;
            for (int i = 0; i < n; i++)
            {
                var j = ForgeJson.Parse(speciesJson(d.Keys[i]));
                var sw = j["swim"];
                sp.Sep[i] = sw["sep"].AsDouble; sp.Length[i] = sw["len"].AsDouble; sp.Speed[i] = sw["speed"].AsDouble; sp.Waves[i] = sw["waves"].AsDouble; sp.Bend[i] = sw["bend"].AsDouble;
                d.Amp[i] = sw.GetDouble("amp", 1); d.AmpPow[i] = sw.GetDouble("ampPow", 1);
                double wing = j.GetDouble("wing", 0);
                sp.Wing[i] = wing != 0 ? wing : 0.25;   // WING[key] ?? 0.25: the export writes 0 for a species with no entry, and no species has an entry of 0
                d.Tier[i] = Math.Max(0, j["tier"].AsInt - 1);
                string behText = j["beh"].GetString("json", ""), ecoText = j["eco"].GetString("json", "");
                var b = behText.Length > 0 ? ForgeJson.Parse(behText) : JsonNode.Missing;
                var e = ecoText.Length > 0 ? ForgeJson.Parse(ecoText) : JsonNode.Missing;
                if (b.Kind != JsonKind.Object) { d.Behaviours.Plain(i); d.Pop[i] = e.Kind == JsonKind.Object ? e.GetDouble("pop", 4) : 4; continue; }
                bool eco = e.Kind == JsonKind.Object;
                d.Pop[i] = eco ? e.GetDouble("pop", 4) : 4;
                // the menu: ECO's eats where the species has one, else the behaviour's own prey
                var eats = eco ? e["eats"] : b["prey"];
                for (int k = 0; k < eats.Count; k++) { int o; if (index.TryGetValue(eats[k].AsString, out o)) sp.Menu[i * n + o] = 1; }
                var hosts = b["hosts"];
                for (int k = 0; k < hosts.Count; k++) if (index.ContainsKey(hosts[k].AsString)) sp.Hosts[i] = 1;
                // what buildSpeciesRuntime lays over the behaviour from ECO
                double contagion = Num(b, "contagion"), catchR = Num(b, "catch"), rest = Num(b, "rest"), chase = Num(b, "chase"), sight = Num(b, "sight");
                bool graze = Truthy(b, "graze"), spinCatch = Truthy(b, "spinCatch"), dive = Truthy(b, "dive");
                double grazeN = Num(b, "graze"), spinCatchN = Num(b, "spinCatch"), diveN = Num(b, "dive");
                string flee = b.GetString("flee", null);
                var dash = b["dash"];
                bool hasDash = dash.Kind == JsonKind.Object;
                double dMode = !hasDash ? 0 : dash.GetString("mode", "") == "periodic" ? 1 : dash.GetString("mode", "") == "chase" ? 2 : 3;
                double dDur = hasDash ? Num(dash, "dur") : 0, dCool = hasDash ? EcoMath.Or(Num(dash, "cool"), 0) : 0, dRange = hasDash ? Num(dash, "range") : 0, dWait = hasDash ? Num(dash, "wait") : 0, dMult = hasDash ? Num(dash, "mult") : 1.8;
                double dE0 = hasDash && dash["every"].Kind == JsonKind.Array ? dash["every"][0].AsDouble : double.NaN, dE1 = hasDash && dash["every"].Kind == JsonKind.Array ? dash["every"][1].AsDouble : double.NaN;
                if (eco)
                {
                    flee = e.GetString("flee", null);
                    catchR = EcoMath.Or(Num(e, "catch"), 0.3); rest = EcoMath.Or(Num(e, "rest"), 3); contagion = EcoMath.Or(Num(e, "contagion"), 0);
                    graze = Truthy(e, "graze"); spinCatch = Truthy(e, "spinCatch"); dive = Truthy(e, "dive");
                    grazeN = graze ? 1 : 0; spinCatchN = spinCatch ? 1 : 0; diveN = dive ? 1 : 0;
                    if (eats.Count > 0 && !EcoMath.Truthy(chase) && !Truthy(b, "stalk") && !Truthy(b, "lure") && !hasDash && !graze && !spinCatch) chase = 0.5;
                    if (d.Keys[i] == "eel") { chase = 0.4; sight = 4; }
                    if (d.Keys[i] == "dragon") { chase = 0.6; sight = 4; hasDash = true; dMode = 2; dRange = 2.5; dMult = 1.8; dDur = 0.5; dCool = 3; dWait = double.NaN; dE0 = dE1 = double.NaN; }
                }
                // behRow
                int o0 = i * BehaviourTable.Stride;
                var am = b["amphi"]; bool hasAm = am.Kind == JsonKind.Object;
                var pu = b["pulse"]; bool hasPu = pu.Kind == JsonKind.Object;
                var sn = b["spin"]; bool hasSn = sn.Kind == JsonKind.Object;
                T[o0 + 0] = Num(b, "school"); T[o0 + 1] = Num(b, "train"); T[o0 + 2] = EcoMath.Or(Num(b, "sepMul"), 1); T[o0 + 3] = contagion;
                T[o0 + 4] = flee == "bolt" ? 1 : flee == "scatter" ? 2 : flee == "hide" ? 3 : flee == "none" ? 4 : 0;
                T[o0 + 5] = Truthy(b, "puff") ? 1 : 0;
                T[o0 + 6] = dMode; T[o0 + 7] = dDur; T[o0 + 8] = dE0; T[o0 + 9] = dE1; T[o0 + 10] = dCool;
                string home = hasAm ? am.GetString("home", "") : "";
                T[o0 + 11] = !hasAm ? 0 : home == "water" ? 1 : home == "ground" ? 2 : 3;
                var se = hasAm ? am["settle"] : JsonNode.Missing; var ri = hasAm ? am["rise"] : JsonNode.Missing;
                T[o0 + 12] = se.Kind == JsonKind.Array ? se[0].AsDouble : 5; T[o0 + 13] = se.Kind == JsonKind.Array ? se[1].AsDouble : 10;
                T[o0 + 14] = ri.Kind == JsonKind.Array ? ri[0].AsDouble : 8; T[o0 + 15] = ri.Kind == JsonKind.Array ? ri[1].AsDouble : 16;
                T[o0 + 16] = Num(b, "light"); T[o0 + 17] = Num(b, "stopgo");
                T[o0 + 18] = hasPu ? 1 : 0; T[o0 + 19] = hasPu ? Num(pu, "period") : 0; T[o0 + 20] = hasPu ? Num(pu, "gain") : 0;
                T[o0 + 21] = hasSn ? 1 : 0; T[o0 + 22] = hasSn ? Num(sn, "dur") : 0; T[o0 + 23] = hasSn ? sn["every"][0].AsDouble : 0; T[o0 + 24] = hasSn ? sn["every"][1].AsDouble : 0;
                T[o0 + 25] = Num(b, "vortex"); T[o0 + 26] = b["z"][0].AsDouble; T[o0 + 27] = b["z"][1].AsDouble; T[o0 + 28] = diveN; T[o0 + 29] = Num(b, "wanderRate"); T[o0 + 30] = Num(b, "wander"); T[o0 + 31] = EcoMath.Or(Num(b, "lured"), 1);
                T[o0 + 32] = grazeN; T[o0 + 33] = spinCatchN; T[o0 + 34] = chase; T[o0 + 35] = Num(b, "stalk"); T[o0 + 36] = Num(b, "lure"); T[o0 + 37] = sight; T[o0 + 38] = Num(b, "giveUp"); T[o0 + 39] = dRange; T[o0 + 40] = dWait;
                T[o0 + 41] = EcoMath.Or(Num(b, "speedMul"), 1); T[o0 + 42] = dMult; T[o0 + 43] = Num(b, "minSp"); T[o0 + 44] = Num(b, "turn"); T[o0 + 45] = Num(b, "glide"); T[o0 + 46] = Num(b, "cloak"); T[o0 + 47] = catchR;
                T[o0 + BehaviourTable.Sting] = EcoMath.Or(Num(b, "sting"), 0); T[o0 + BehaviourTable.Rest] = rest; T[o0 + BehaviourTable.Blink] = EcoMath.Or(Num(b, "blink"), 0);
            }
            sp.Derive(d.Behaviours);
            return d;
        }

        // a property as a JavaScript number in a Float64Array: absent (or text) is NaN, true is 1
        static double Num(JsonNode o, string key)
        {
            var v = o[key];
            return v.Kind == JsonKind.Number ? v.AsDouble : v.Kind == JsonKind.Bool ? (v.AsBool ? 1 : 0) : double.NaN;
        }

        // JavaScript's truth of a property
        static bool Truthy(JsonNode o, string key)
        {
            var v = o[key];
            switch (v.Kind)
            {
                case JsonKind.Number: return EcoMath.Truthy(v.AsDouble);
                case JsonKind.Bool: return v.AsBool;
                case JsonKind.String: return v.AsString.Length > 0;
                case JsonKind.Array: case JsonKind.Object: return true;
                default: return false;
            }
        }
    }
}
