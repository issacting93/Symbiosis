// The diet game's rules as data: the numbers (ecology-diet.js RULES), the frames and traits (FRAMES, TRAITS), how each
// species counts as a meal (MOVE, the tiers), the evolution chains (ecology-species.js EVOLVE) and the Maw's levels
// (ecology-maw.js RULES.level). Read from Data/ecology/foodweb.json, which the web's own tables were exported to.
//
// Frames and traits are numbers here (their place in the file's lists); the few the code treats specially are found
// by key when the data is read (Shoal, Wing, Leg, Claw; Harpoon, Plate, Puff, Sting, Lure, Cloak, Leap, Hitch, ShoalTrait).

using System;
using System.Collections.Generic;
using Forge.Core;

namespace Forge.Sim.Diet
{
    /// <summary>ecology-diet.js RULES.</summary>
    public struct DietRules
    {
        /// <summary>The gut holds this many meals (the last 12).</summary>
        public int Gut;
        /// <summary>Meals of one way of moving that offer its frame (5), and of one trait that offer it (3).</summary>
        public int FrameAt, TraitAt;
        /// <summary>Traits a creature can carry (2).</summary>
        public int Slots;
        /// <summary>Per tier: the mass it starts at, and what a creature of it pays to live (its upkeep base).</summary>
        public double[] TierMass, TierUpkeep;
        public string[] TierName;
        /// <summary>Mass lost when a hunter's energy runs out (6), and the most mass a creature keeps (45).</summary>
        public double Starve, MassCap;
        /// <summary>Energy: the share of upkeep paid per minute (0.25), what a meal gives per unit of the prey's size (3), the most kept (12).</summary>
        public double Drain, MealEnergy, EnergyCap;
        /// <summary>How much a tier above or below its species' own changes its drawn scale (0.2).</summary>
        public double ScaleStep;
        /// <summary>A meal's rest is cut to this share (0.4); hunters see this much further (1.5); a hunter starts with this many meals already in its gut (5 to 10).</summary>
        public double Digest, Sight;
        public int StartGut0, StartGut1;
        public WebRules Web;
        // the pod chain
        public double PodCrack, PodReseal, SporeLife, PodReach, CrackEnergy;
        public int PodSpores;
        public double ParaLife, ParaUpkeep, ParaSpeed, ParaTug;
        public int ParaMeals, ParaSlot, ParaMaxTier, ParaShake;
        // by hand
        public double DashDur, DashCool, DashCost;
        public int GoalTier, GoalTraits, GoalParts;
        // the Maw's levels (ecology-maw.js RULES.level: not in foodweb.json, so these are the web's numbers written out)
        public int LevelBase, LevelGrow, LevelStock, LevelOffer;

        /// <summary>The tier a mass makes (tierFor).</summary>
        public int TierFor(double mass)
        {
            int t = 0;
            for (int k = 0; k < TierMass.Length; k++) if (mass >= TierMass[k]) t = k;
            return t;
        }
    }

    /// <summary>The rules, the frames and traits, and what each species is as a meal.</summary>
    public sealed class DietData
    {
        public const int MaxFrames = 8, MaxTraits = 16;

        public DietRules Rules;
        // ---- frames (ecology-diet.js FRAMES) ----
        public int FrameCount;
        public string[] FrameKey, FrameName;
        public double[] FrameUp;
        public int Shoal = -1, Wing = -1, Leg = -1, Claw = -1;
        // ---- traits (TRAITS) ----
        public int TraitCount;
        public string[] TraitKey, TraitName;
        public double[] TraitUp;
        /// <summary>Bit f set: the trait cannot be carried on frame f (its `not`, and every frame outside its `only`).</summary>
        public uint[] TraitBarsFrame;
        /// <summary>The highest tier that can carry it (-1: any).</summary>
        public int[] TraitMaxTier;
        public int Harpoon = -1, Plate = -1, Puff = -1, Sting = -1, Lure = -1, Cloak = -1, Leap = -1, Hitch = -1, ShoalTrait = -1;
        // ---- each species as a meal (the web's diet.tag) ----
        /// <summary>The frame a meal of it counts toward (MOVE; shoal for anything not listed).</summary>
        public int[] SpMove;
        /// <summary>The trait a meal of it counts toward (-1: none).</summary>
        public int[] SpTrait;
        /// <summary>Its tier (0 small .. 2 large), and what it adds to an eater's mass (tier + 1).</summary>
        public int[] SpTier;
        /// <summary>Its menu is more than wisps (diet.preyer): only such a species gets a menu from its body.</summary>
        public bool[] Preyer;
        /// <summary>The species' menus in the order they were written (init draws a starting gut from it by place): MenuList[MenuStart[sp] .. MenuStart[sp + 1]].</summary>
        public int[] MenuList, MenuStart;
        public int Wisp = -1;
        // ---- the tank's own extras (ecology-sim.js applyEvolutions, eatCarcasses) ----
        /// <summary>Meals (CreatureRows.Meals) at which a species moves along its chain; 0: it has no chain.</summary>
        public int[] EvolveMeals;
        /// <summary>The species has a chain entry at all.</summary>
        public bool[] Evolves;
        /// <summary>What it becomes: EvolveNext[EvolveStart[sp] .. EvolveStart[sp + 1]], one picked at random; none: the end of a chain (it dies, leaves a carcass, and a few of the smallest are born).</summary>
        public int[] EvolveNext, EvolveStart;
        /// <summary>The smallest species and their shares, for what is born at the end of a chain (pickTier1).</summary>
        public int[] Tier1; public double[] Tier1Weight;
        public bool[] CarcassEater;
        /// <summary>Which species a species rides along with (its behaviour's hosts): HostSet[rider * n + host] != 0. SpeciesTable.Hosts says only that it has some.</summary>
        public byte[] HostSet;
        // the leap's dash (LEAP_DASH), as behaviour columns
        public double LeapRange = 2.2, LeapMult = 2.8, LeapDur = 0.45, LeapCool = 3;

        public int FrameOf(string key) { return Array.IndexOf(FrameKey, key); }
        public int TraitOf(string key) { return Array.IndexOf(TraitKey, key); }

        /// <summary>Can a creature of this frame and tier carry the trait (fits).</summary>
        public bool Fits(int trait, int frame, int tier)
        {
            return (TraitBarsFrame[trait] & (1u << frame)) == 0 && !(TraitMaxTier[trait] >= 0 && tier > TraitMaxTier[trait]);
        }

        /// <summary>From Data/ecology/foodweb.json and the species it was built with (EcologyData.FromJson of the same file).</summary>
        public static DietData FromJson(string foodwebJson, EcologyData eco)
        {
            var j = ForgeJson.Parse(foodwebJson);
            var d = new DietData();
            var r = j["rules"]; var R = new DietRules();
            R.Gut = r["gut"].AsInt; R.FrameAt = r["frameAt"].AsInt; R.TraitAt = r["traitAt"].AsInt; R.Slots = Math.Min(4, r["slots"].AsInt);
            var tiers = r["tiers"]; int nt = tiers.Count;
            R.TierMass = new double[nt]; R.TierUpkeep = new double[nt]; R.TierName = new string[nt];
            for (int k = 0; k < nt; k++) { R.TierMass[k] = tiers[k]["mass"].AsDouble; R.TierUpkeep[k] = tiers[k]["scale"].AsDouble; R.TierName[k] = tiers[k]["name"].AsString; }
            R.Starve = r["starve"].AsDouble; R.MassCap = r["massCap"].AsDouble; R.Drain = r["drain"].AsDouble; R.MealEnergy = r["mealEnergy"].AsDouble; R.EnergyCap = r["energyCap"].AsDouble;
            R.ScaleStep = r["scaleStep"].AsDouble; R.Digest = r["digest"].AsDouble; R.Sight = r["sight"].AsDouble; R.StartGut0 = r["startGut"][0].AsInt; R.StartGut1 = r["startGut"][1].AsInt;
            var w = r["web"]; R.Web = new WebRules(w["band"][0].AsDouble, w["band"][1].AsDouble, w["plate"].AsDouble, w["claw"].AsDouble);
            var p = r["pods"]; R.PodCrack = p["crack"].AsDouble; R.PodSpores = p["spores"].AsInt; R.PodReseal = p["reseal"].AsDouble; R.SporeLife = p["sporeLife"].AsDouble; R.PodReach = p["reach"].AsDouble; R.CrackEnergy = p["crackEnergy"].AsDouble;
            var q = r["para"]; R.ParaLife = q["life"].AsDouble; R.ParaMeals = q["meals"].AsInt; R.ParaUpkeep = q["upkeep"].AsDouble; R.ParaSpeed = q["speed"].AsDouble; R.ParaTug = q["tug"].AsDouble; R.ParaSlot = q["slot"].AsInt; R.ParaMaxTier = q["maxTier"].AsInt; R.ParaShake = q["shake"].AsInt;
            var ds = r["dash"]; R.DashDur = ds["dur"].AsDouble; R.DashCool = ds["cool"].AsDouble; R.DashCost = ds["cost"].AsDouble;
            var g = r["goal"]; R.GoalTier = g["tier"].AsInt; R.GoalTraits = g["traits"].AsInt; R.GoalParts = g["parts"].AsInt;
            R.LevelBase = 2; R.LevelGrow = 1; R.LevelStock = 8; R.LevelOffer = 6;
            d.Rules = R;

            var fr = j["frames"]; d.FrameCount = fr.Count;
            if (d.FrameCount > MaxFrames) throw new ArgumentException("foodweb.json: more frames than DietData.MaxFrames");
            d.FrameKey = new string[d.FrameCount]; d.FrameName = new string[d.FrameCount]; d.FrameUp = new double[d.FrameCount];
            for (int k = 0; k < d.FrameCount; k++) { d.FrameKey[k] = fr[k]["key"].AsString; d.FrameName[k] = fr[k]["name"].AsString; d.FrameUp[k] = fr[k]["up"].AsDouble; }
            d.Shoal = d.FrameOf("shoal"); d.Wing = d.FrameOf("wing"); d.Leg = d.FrameOf("leg"); d.Claw = d.FrameOf("claw");
            if (d.Shoal < 0) throw new ArgumentException("foodweb.json: no shoal frame");

            int n = eco.Keys.Length;
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < n; i++) index[eco.Keys[i]] = i;

            var tr = j["traits"]; d.TraitCount = tr.Count;
            if (d.TraitCount > MaxTraits) throw new ArgumentException("foodweb.json: more traits than DietData.MaxTraits");
            d.TraitKey = new string[d.TraitCount]; d.TraitName = new string[d.TraitCount]; d.TraitUp = new double[d.TraitCount]; d.TraitBarsFrame = new uint[d.TraitCount]; d.TraitMaxTier = new int[d.TraitCount];
            d.SpTrait = new int[n];
            for (int i = 0; i < n; i++) d.SpTrait[i] = -1;
            for (int k = 0; k < d.TraitCount; k++)
            {
                var t = tr[k];
                d.TraitKey[k] = t["key"].AsString; d.TraitName[k] = t["name"].AsString; d.TraitUp[k] = t["up"].AsDouble; d.TraitMaxTier[k] = t["maxTier"].Kind == JsonKind.Number ? t["maxTier"].AsInt : -1;
                uint bars = 0;
                var not = t["not"]; for (int m = 0; m < not.Count; m++) { int f = d.FrameOf(not[m].AsString); if (f >= 0) bars |= 1u << f; }
                var only = t["only"];
                if (only.Count > 0)
                {
                    uint ok = 0; for (int m = 0; m < only.Count; m++) { int f = d.FrameOf(only[m].AsString); if (f >= 0) ok |= 1u << f; }
                    bars |= ~ok & ((1u << d.FrameCount) - 1u);
                }
                d.TraitBarsFrame[k] = bars;
                var from = t["from"];   // a species named by two traits counts toward the later one, as the web's loop leaves it
                for (int m = 0; m < from.Count; m++) { int i; if (index.TryGetValue(from[m].AsString, out i)) d.SpTrait[i] = k; }
            }
            d.Harpoon = d.TraitOf("harpoon"); d.Plate = d.TraitOf("plate"); d.Puff = d.TraitOf("puff"); d.Sting = d.TraitOf("sting"); d.Lure = d.TraitOf("lure");
            d.Cloak = d.TraitOf("cloak"); d.Leap = d.TraitOf("leap"); d.Hitch = d.TraitOf("hitch"); d.ShoalTrait = d.TraitOf("shoal");

            d.SpMove = new int[n];
            for (int i = 0; i < n; i++) d.SpMove[i] = d.Shoal;
            var mv = j["move"];
            foreach (string fk in new[] { "claw", "leg", "wing" })   // wing wins over leg, leg over claw, as the web's test reads
            {
                int f = d.FrameOf(fk); var list = mv[fk];
                if (f < 0) continue;
                for (int m = 0; m < list.Count; m++) { int i; if (index.TryGetValue(list[m].AsString, out i)) d.SpMove[i] = f; }
            }
            d.SpTier = new int[n];
            var tk = j["tiers"];
            for (int m = 0; m < tk["tier2"].Count; m++) { int i; if (index.TryGetValue(tk["tier2"][m].AsString, out i)) d.SpTier[i] = 1; }
            for (int m = 0; m < tk["tier3"].Count; m++) { int i; if (index.TryGetValue(tk["tier3"][m].AsString, out i)) d.SpTier[i] = 2; }

            d.Wisp = index.ContainsKey("wisp") ? index["wisp"] : -1;
            var menus = j["menus"]; var sp = eco.Species;
            var ml = new List<int>(); d.MenuStart = new int[n + 1]; d.Preyer = new bool[n];
            for (int i = 0; i < n; i++)
            {
                d.MenuStart[i] = ml.Count;
                var eats = menus[i]["eats"];
                for (int m = 0; m < eats.Count; m++)
                {
                    int o; if (!index.TryGetValue(eats[m].AsString, out o) || sp.Menu[i * n + o] == 0) continue;
                    bool seen = false; for (int z = d.MenuStart[i]; z < ml.Count; z++) seen |= ml[z] == o;
                    if (!seen) ml.Add(o);
                }
                for (int o = 0; o < n; o++)   // anything on the menu the file's list did not name, in the species' order
                {
                    if (sp.Menu[i * n + o] == 0) continue;
                    bool seen = false; for (int z = d.MenuStart[i]; z < ml.Count; z++) seen |= ml[z] == o;
                    if (!seen) ml.Add(o);
                }
                for (int z = d.MenuStart[i]; z < ml.Count; z++) d.Preyer[i] |= ml[z] != d.Wisp;
            }
            d.MenuStart[n] = ml.Count; d.MenuList = ml.ToArray();
            d.HostSet = new byte[n * n];
            for (int i = 0; i < n; i++) { var hs = menus[i]["hosts"]; for (int m = 0; m < hs.Count; m++) { int o; if (index.TryGetValue(hs[m].AsString, out o)) d.HostSet[i * n + o] = 1; } }

            d.EvolveMeals = new int[n]; d.Evolves = new bool[n]; d.EvolveStart = new int[n + 1];
            var ev = j["evolve"]; var en = new List<int>();
            var evOf = new int[n]; for (int i = 0; i < n; i++) evOf[i] = -1;
            for (int m = 0; m < ev.Count; m++) { int i; if (index.TryGetValue(ev[m]["key"].AsString, out i)) evOf[i] = m; }
            for (int i = 0; i < n; i++)
            {
                d.EvolveStart[i] = en.Count;
                if (evOf[i] < 0) continue;
                var e = ev[evOf[i]];
                d.EvolveMeals[i] = e["meals"].AsInt; d.Evolves[i] = true;
                for (int m = 0; m < e["next"].Count; m++) { int o; if (index.TryGetValue(e["next"][m].AsString, out o)) en.Add(o); }
            }
            d.EvolveStart[n] = en.Count; d.EvolveNext = en.ToArray();
            var t1 = new List<int>();
            for (int m = 0; m < tk["tier1"].Count; m++) { int i; if (index.TryGetValue(tk["tier1"][m].AsString, out i)) t1.Add(i); }
            d.Tier1 = t1.ToArray(); d.Tier1Weight = new double[t1.Count];
            for (int m = 0; m < t1.Count; m++) d.Tier1Weight[m] = Math.Max(0.1, eco.Pop[t1[m]]);
            d.CarcassEater = new bool[n];
            foreach (string k in new[] { "wisp", "pincer", "carapace-strider", "plated-scavenger" }) { int i; if (index.TryGetValue(k, out i)) d.CarcassEater[i] = true; }
            var lp = j["leapDash"];
            if (lp.Kind == JsonKind.Object) { d.LeapRange = lp["range"].AsDouble; d.LeapMult = lp["mult"].AsDouble; d.LeapDur = lp["dur"].AsDouble; d.LeapCool = lp["cool"].AsDouble; }
            return d;
        }
    }
}
