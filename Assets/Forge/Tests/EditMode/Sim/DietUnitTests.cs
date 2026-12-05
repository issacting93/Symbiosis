// The diet's rules one at a time, on a small seeded tank (the diet-arena fixture's, never stepped unless said), and
// how it sits on the World: the host chain, no allocation in a step, what a step costs.
using System;
using System.Diagnostics;
using Forge.Core.Tests;
using Forge.Sim.Diet;
using NUnit.Framework;

namespace Forge.Sim.Tests
{
    public class DietUnitTests
    {
        const double Dt = 1.0 / 60.0;

        static DietLayer Tank(out World w, string name = "diet-arena.json")
        {
            var fx = J.Load(name);
            var d = DietGold.Seeded(fx, out w);
            DietGold.Pods(d, fx["pods"]);
            d.Adapt = false;   // nobody takes offers by itself: the tests do
            return d;
        }
        static int First(World w, string key) { int sp = Array.IndexOf(Gold.Tables().Keys, key); for (int p = 0; p < w.N; p++) if (w.R.Species[w.Ord[p]] == sp) return w.Ord[p]; throw new ArgumentException(key); }
        static int Nth(World w, string key, int n) { int sp = Array.IndexOf(Gold.Tables().Keys, key); for (int p = 0; p < w.N; p++) if (w.R.Species[w.Ord[p]] == sp && n-- == 0) return w.Ord[p]; throw new ArgumentException(key); }
        static void Empty(DietLayer d, int s) { d.GutN[s] = 0; d.TraitN[s] = 0; d.Settle(s); }
        static int Count(DietLayer d, DietEventKind k, int slot = -1) { int n = 0; for (int i = 0; i < d.EventCount; i++) if (d.Events[i].Kind == k && (slot < 0 || d.Events[i].A == slot)) n++; return n; }

        [Test]
        public void TheDataIsTheWebsRules()
        {
            var D = DietGold.Data(); var R = D.Rules;
            Assert.AreEqual(12, R.Gut); Assert.AreEqual(5, R.FrameAt); Assert.AreEqual(3, R.TraitAt); Assert.AreEqual(2, R.Slots);
            Assert.AreEqual(0.0, R.TierMass[0]); Assert.AreEqual(10.0, R.TierMass[1]); Assert.AreEqual(25.0, R.TierMass[2]);
            Assert.AreEqual(2.0, R.TierUpkeep[0]); Assert.AreEqual(5.0, R.TierUpkeep[1]); Assert.AreEqual(12.0, R.TierUpkeep[2]);
            Assert.AreEqual(1, R.TierFor(10)); Assert.AreEqual(1, R.TierFor(24.9)); Assert.AreEqual(2, R.TierFor(25)); Assert.AreEqual(0, R.TierFor(9.9));
            Assert.AreEqual(4, D.FrameCount); Assert.AreEqual(9, D.TraitCount);
            Assert.AreEqual(30.0, R.ParaLife); Assert.AreEqual(3, R.ParaMeals); Assert.AreEqual(1.5, R.ParaUpkeep); Assert.AreEqual(1.2, R.ParaSpeed);
            Assert.IsFalse(D.Fits(D.Harpoon, D.Shoal, 0), "no harpoon on a shoal frame"); Assert.IsTrue(D.Fits(D.Harpoon, D.Wing, 2));
            Assert.IsFalse(D.Fits(D.Leap, D.Wing, 0), "leap only on legs or claws"); Assert.IsTrue(D.Fits(D.Leap, D.Claw, 0)); Assert.IsTrue(D.Fits(D.Leap, D.Leg, 0));
            Assert.IsFalse(D.Fits(D.Hitch, D.Shoal, 1), "hitch only while small"); Assert.IsFalse(D.Fits(D.ShoalTrait, D.Shoal, 2), "the shoal trait not when large");
            var keys = Gold.Tables().Keys;
            Assert.AreEqual(D.Wing, D.SpMove[Array.IndexOf(keys, "swift")]); Assert.AreEqual(D.Claw, D.SpMove[Array.IndexOf(keys, "pincer")]); Assert.AreEqual(D.Leg, D.SpMove[Array.IndexOf(keys, "puffer")]); Assert.AreEqual(D.Shoal, D.SpMove[Array.IndexOf(keys, "koi")]);
            Assert.AreEqual(D.ShoalTrait, D.SpTrait[Array.IndexOf(keys, "koi")]); Assert.AreEqual(D.Sting, D.SpTrait[Array.IndexOf(keys, "jelly")]); Assert.AreEqual(-1, D.SpTrait[Array.IndexOf(keys, "wisp")]);
            Assert.AreEqual(2, D.SpTier[Array.IndexOf(keys, "hunter")]); Assert.AreEqual(1, D.SpTier[Array.IndexOf(keys, "koi")]); Assert.AreEqual(0, D.SpTier[Array.IndexOf(keys, "wisp")]);
            Assert.IsFalse(D.Preyer[Array.IndexOf(keys, "koi")], "a species that only grazes wisps does not hunt by its body"); Assert.IsTrue(D.Preyer[Array.IndexOf(keys, "hunter")]);
            Assert.AreEqual(8, D.EvolveMeals[Array.IndexOf(keys, "swift")]); Assert.AreEqual(0, D.EvolveStart[Array.IndexOf(keys, "hunter") + 1] - D.EvolveStart[Array.IndexOf(keys, "hunter")], "the hunter ends its chain");
        }

        [Test]
        public void ThreeMealsOfATraitOfferItAndItIsShedWhenTheyLeaveTheGut()
        {
            World w; var d = Tank(out w); var D = d.Data;
            int dragon = First(w, "dragon"), jelly = First(w, "jelly"), wisp = First(w, "wisp");
            Empty(d, dragon); d.ClearEvents();
            d.Meal(dragon, jelly); d.Meal(dragon, jelly);
            Assert.AreEqual(0, d.OfferTraitN[dragon], "two meals do not offer it");
            d.Meal(dragon, jelly);
            Assert.AreEqual(1, d.OfferTraitN[dragon]); Assert.AreEqual(D.Sting, d.OfferTraits[dragon * DietData.MaxTraits]);
            Assert.IsTrue(d.Wait[dragon] >= 2.0 && d.Wait[dragon] <= 6.0, "a rival decides in 2 to 6 seconds");
            Assert.IsTrue(d.TakeTrait(dragon, D.Sting)); Assert.IsTrue(d.HasTrait(dragon, D.Sting));
            Assert.AreEqual(1, Count(d, DietEventKind.Graft, dragon));
            Assert.IsTrue((w.R.Bid[dragon] != w.R.Species[dragon]), "a trait gives it a behaviour of its own");
            double sm = w.Beh[w.R.Bid[dragon], BehaviourTable.SpeedMul], sm0 = w.Beh[w.R.Species[dragon], BehaviourTable.SpeedMul];
            Assert.IsTrue(Math.Abs(sm - sm0 * 0.75) < 1e-12, "sting slows it to three quarters");
            for (int k = 0; k < 11; k++) d.Meal(dragon, wisp);
            Assert.IsTrue(d.HasTrait(dragon, D.Sting), "one jelly still in the last twelve");
            d.Meal(dragon, wisp);
            Assert.IsFalse(d.HasTrait(dragon, D.Sting), "shed when its prey is gone from the gut");
            Assert.AreEqual(1, Count(d, DietEventKind.Shed, dragon));
            Assert.AreEqual(w.R.Species[dragon], w.R.Bid[dragon], "and its species' behaviour again");
        }

        [Test]
        public void FiveMealsMovingOneWayOfferThatFrameAndTraitsThatDoNotFitItAreShed()
        {
            World w; var d = Tank(out w); var D = d.Data;
            int dragon = First(w, "dragon"), koi = First(w, "koi"), lance = First(w, "strike-lance");
            Empty(d, dragon);
            Assert.AreEqual(D.Wing, d.Frame[dragon]);
            for (int k = 0; k < 3; k++) d.Meal(dragon, lance);
            Assert.IsTrue(d.TakeTrait(dragon, D.Harpoon));
            d.Meal(dragon, koi);
            Assert.AreEqual(0, d.OfferFrameN[dragon], "the lances move as a shoal too: four shoal movers, and a frame is offered at five");
            d.Meal(dragon, koi);
            Assert.AreEqual(1, d.OfferFrameN[dragon]); Assert.AreEqual(D.Shoal, d.OfferFrames[dragon * DietData.MaxFrames]);
            d.ClearEvents();
            Assert.IsTrue(d.TakeFrame(dragon, D.Shoal));
            Assert.IsFalse(d.HasTrait(dragon, D.Harpoon), "no harpoon on a shoal frame: shed on taking it");
            Assert.AreEqual(1, Count(d, DietEventKind.Cocoon, dragon)); Assert.AreEqual(1, Count(d, DietEventKind.Shed, dragon));
        }

        [Test]
        public void TwoTraitsAtMostAndAThirdMustReplaceOne()
        {
            World w; var d = Tank(out w); var D = d.Data;
            int dragon = First(w, "dragon"), jelly = First(w, "jelly"), moth = First(w, "moth"), puffer = First(w, "puffer");
            Empty(d, dragon);
            for (int k = 0; k < 3; k++) { d.Meal(dragon, jelly); d.Meal(dragon, moth); d.Meal(dragon, puffer); }
            Assert.IsTrue(d.TakeTrait(dragon, D.Sting)); Assert.IsTrue(d.TakeTrait(dragon, D.Lure));
            Assert.IsFalse(d.TakeTrait(dragon, D.Puff), "slots full");
            Assert.IsTrue(d.TakeTrait(dragon, D.Puff, D.Sting), "unless it replaces one");
            Assert.AreEqual(2, d.TraitN[dragon]); Assert.IsFalse(d.HasTrait(dragon, D.Sting)); Assert.IsTrue(d.HasTrait(dragon, D.Lure)); Assert.IsTrue(d.HasTrait(dragon, D.Puff));
            Assert.AreEqual(1, d.LurerCount, "the lure is on the tank's list of lurers");
            Assert.IsTrue(Math.Abs(d.Upkeep(dragon) - d.Rules.TierUpkeep[d.Tier[dragon]] * 1.6) < 1e-12, "upkeep: tier x wing 1.6 x lure 1 x puff 1");
        }

        [Test]
        public void MassSetsTheTierAndAStarvedHunterShrinks()
        {
            World w; var d = Tank(out w);
            int angler = First(w, "angler"), hunter = First(w, "hunter");   // mid: mass 14; a hunter is large and adds 3
            Assert.AreEqual(1, d.Tier[angler]); Assert.AreEqual(14.0, d.Mass[angler]);
            d.ClearEvents();
            for (int k = 0; k < 3; k++) d.Meal(angler, hunter);
            Assert.AreEqual(23.0, d.Mass[angler]); Assert.AreEqual(1, d.Tier[angler]);
            d.Meal(angler, hunter);
            Assert.AreEqual(26.0, d.Mass[angler]); Assert.AreEqual(2, d.Tier[angler]); Assert.AreEqual(1, Count(d, DietEventKind.Molt, angler));
            for (int k = 0; k < 20; k++) d.Meal(angler, hunter);
            Assert.AreEqual(45.0, d.Mass[angler], "mass is capped"); Assert.AreEqual(12.0, d.Energy[angler], "and energy");
            // starve it: energy out -> 6 mass gone, energy back to 5
            d.Energy[angler] = 0.0001; d.Mass[angler] = 28.0;
            w.Step(Dt); d.Step(Dt);
            Assert.AreEqual(22.0, d.Mass[angler]); Assert.AreEqual(1, d.Tier[angler]); Assert.AreEqual(5.0, d.Energy[angler]);
            Assert.AreEqual(1, Count(d, DietEventKind.Swarm, angler));
            // what does not hunt pays nothing
            int worm = First(w, "worm"); double e0 = d.Energy[worm];
            for (int k = 0; k < 30; k++) { w.Step(Dt); d.Step(Dt); }
            Assert.AreEqual(e0, d.Energy[worm]);
        }

        [Test]
        public void AParasiteTakesASlotCostsHalfAgainAndLeavesAfterThreeMealsOrThirtySeconds()
        {
            World w; var d = Tank(out w); var D = d.Data;
            int dragon = First(w, "dragon"), jelly = First(w, "jelly"), moth = First(w, "moth");
            Empty(d, dragon);
            for (int k = 0; k < 3; k++) { d.Meal(dragon, jelly); d.Meal(dragon, moth); }
            d.TakeTrait(dragon, D.Sting); d.TakeTrait(dragon, D.Lure);
            double up = d.Upkeep(dragon), sm = w.Beh[w.R.Bid[dragon], BehaviourTable.SpeedMul];
            d.ClearEvents();
            d.Infest(dragon);
            Assert.AreEqual(1, d.SlotsOf(dragon)); Assert.AreEqual(1, d.TraitN[dragon]); Assert.IsTrue(d.HasTrait(dragon, D.Sting), "the last taken goes");
            Assert.AreEqual(1, Count(d, DietEventKind.TraitLost, dragon)); Assert.AreEqual(1, Count(d, DietEventKind.Parasite, dragon));
            Assert.IsTrue(Math.Abs(d.Upkeep(dragon) - up * 1.5) < 1e-12, "upkeep x 1.5 (lure costs 1, so losing it changes nothing)");
            Assert.IsTrue(Math.Abs(w.Beh[w.R.Bid[dragon], BehaviourTable.SpeedMul] - sm * 1.2) < 1e-12, "speed x 1.2");
            d.Meal(dragon, jelly); d.Meal(dragon, jelly); d.Meal(dragon, jelly);
            int spores = d.SporeCount;
            w.SenseNow(); d.Step(Dt);
            Assert.AreEqual(0, d.Para[dragon], "three meals pass it"); Assert.AreEqual(2, d.SlotsOf(dragon)); Assert.AreEqual(spores + 2, d.SporeCount, "leaving, it lets out two spores");
            Assert.AreEqual(1, Count(d, DietEventKind.ParasiteOut, dragon));
            d.Infest(dragon);
            for (int k = 0; k < 1799; k++) d.Step(Dt);
            Assert.AreEqual(1, d.Para[dragon]);
            d.Step(Dt); d.Step(Dt);
            Assert.AreEqual(0, d.Para[dragon], "or thirty seconds");
        }

        [Test]
        public void TheOnePlayedByHandIsAHunterAndThreeDashesShakeAParasiteOff()
        {
            World w; var d = Tank(out w);
            int koi = First(w, "koi");
            d.SetMine(koi); d.Step(Dt);
            Assert.AreEqual(koi, d.Mine); Assert.IsTrue((w.R.Cf[koi] & CreatureFlags.Hunter) != 0);
            int row = w.R.Bid[koi];
            Assert.AreEqual(0.6, w.Beh[row, BehaviourTable.Chase]); Assert.AreEqual(0.0, w.Beh[row, BehaviourTable.Graze], "it no longer grazes"); Assert.AreEqual(2.0, w.Beh[row, BehaviourTable.Dash]);
            w.Step(Dt);
            Assert.IsTrue((w.R.Flags[koi] & EatFlags.Mine) != 0 && (w.R.Flags[koi] & EatFlags.Hunts) != 0, "the tank's rows say so");
            d.Infest(koi); double e = d.Energy[koi];
            Assert.IsTrue(d.Dash()); Assert.IsFalse(d.Dash(), "cooling");
            Assert.AreEqual(e - 0.5, d.Energy[koi]);
            for (int k = 0; k < 151; k++) d.Step(Dt);
            Assert.IsTrue(d.Dash());
            for (int k = 0; k < 151; k++) d.Step(Dt);
            d.ClearEvents();
            Assert.IsTrue(d.Dash());
            Assert.AreEqual(0, d.Para[koi]); Assert.AreEqual(1, Count(d, DietEventKind.ParasiteOut, koi));
            d.Energy[koi] = 12.0;   // well fed: the two spores it has just let out do not take on it again (a hungry rival, under 9, they would)
            d.SetMine(-1); d.Step(Dt);
            Assert.IsTrue((w.R.Cf[koi] & CreatureFlags.Hunter) == 0); Assert.AreEqual(w.R.Species[koi], w.R.Bid[koi], "traits " + d.TraitN[koi] + " frame " + d.Frame[koi] + " para " + d.Para[koi]);
        }

        [Test]
        public void ARunIsWonAtTheGoalTierWithTwoTraits()
        {
            World w; var d = Tank(out w); var D = d.Data;
            int dragon = First(w, "dragon"), jelly = First(w, "jelly"), moth = First(w, "moth");
            d.SetMine(dragon); d.Step(Dt);
            d.StartRun(dragon);
            Assert.AreEqual(DietLayer.RunPlay, d.RunState); Assert.AreEqual(d.Rules.EnergyCap * 0.8, d.Energy[dragon]);
            Empty(d, dragon);
            for (int k = 0; k < 3; k++) { d.Meal(dragon, jelly); d.Meal(dragon, moth); }
            d.TakeTrait(dragon, D.Sting); d.Step(Dt);
            Assert.AreEqual(DietLayer.RunPlay, d.RunState);
            d.TakeTrait(dragon, D.Lure); d.ClearEvents(); d.Step(Dt);
            Assert.AreEqual(DietLayer.RunWon, d.RunState); Assert.AreEqual(1, Count(d, DietEventKind.Won));
        }

        [Test]
        public void ACreatureEvolvesAtItsSpeciesMealsAndTheEndOfAChainLeavesACarcass()
        {
            World w; var d = Tank(out w); var keys = Gold.Tables().Keys;
            int wisp = First(w, "wisp"), hunter = First(w, "hunter"); uint hid = w.R.Id[hunter];
            w.R.Meals[wisp] = 1; w.R.Meals[hunter] = 8;
            int n0 = w.N, pend0 = w.NPending; d.ClearEvents();
            w.Step(Dt); d.Step(Dt);
            Assert.AreEqual("swift", keys[w.R.Species[wisp]], "a wisp that has eaten once is a swift");
            Assert.AreEqual(0, w.R.Meals[wisp]); Assert.AreEqual(d.Data.Wing, d.NativeFrame[wisp]); Assert.AreEqual(1, Count(d, DietEventKind.Evolved, wisp));
            Assert.AreEqual(1, d.CarcassCount); Assert.AreEqual(1, Count(d, DietEventKind.EvolvedOut));
            Assert.AreEqual(-1, DietGold.Slot(w, hid), "the hunter is gone"); Assert.AreEqual(n0 - 1, w.N);
            int born = d.Events[0].Kind == DietEventKind.EvolvedOut ? d.Events[0].Arg : d.Events[1].Arg;
            Assert.IsTrue(born >= 2 && born <= 4); Assert.AreEqual(pend0 + 1 + born, w.NPending, "a wisp to replace the one that became a swift, and 2 to 4 of the smallest for the hunter");
            for (int k = 0; k < 1200; k++) { w.Step(Dt); d.Step(Dt); }
            Assert.AreEqual(0, d.CarcassCount, "a carcass lasts twenty seconds");
        }

        [Test]
        public void TheMawsLevelsNeedTwoMealsThenThreeAndOweOnePartEach()
        {
            var L = new DietLevels(DietGold.Data().Rules); var offer = new int[8];
            Assert.AreEqual(2, L.Need);
            Assert.IsFalse(L.Eaten(5, 0)); Assert.AreEqual(0, L.Offer(offer), "nothing to pick until a level is reached");
            Assert.IsTrue(L.Eaten(7, 0)); Assert.AreEqual(1, L.Level); Assert.AreEqual(1, L.Owed); Assert.AreEqual(3, L.Need);
            Assert.AreEqual(2, L.Offer(offer)); Assert.AreEqual(7, offer[0], "newest first"); Assert.AreEqual(5, offer[1]);
            Assert.IsFalse(L.Choose(9), "not in stock");
            Assert.IsTrue(L.Choose(5)); Assert.AreEqual(1, L.Parts); Assert.AreEqual(5, L.PartDonor[0]); Assert.AreEqual(0, L.Owed); Assert.AreEqual(1, L.StockCount, "the donor is spent");
            Assert.IsFalse(L.Choose(7), "one part per level");
            Assert.IsFalse(L.Eaten(7, 0)); Assert.IsFalse(L.Eaten(7, 0)); Assert.IsTrue(L.Eaten(7, 0)); Assert.AreEqual(2, L.Level); Assert.AreEqual(4, L.Need);
            Assert.AreEqual(1, L.Offer(offer), "one of each species");
            for (int k = 0; k < 20; k++) L.Eaten(k, 0);
            Assert.AreEqual(8, L.StockCount, "the last eight meals");
            // on a diet: the meals of the one played by hand count
            World w; var d = Tank(out w);
            d.Levels = new DietLevels(d.Rules);
            int dragon = First(w, "dragon"), koi = First(w, "koi");
            d.SetMine(dragon); d.Step(Dt); d.ClearEvents();
            d.Meal(dragon, koi); d.Meal(dragon, koi);
            Assert.AreEqual(1, d.Levels.Level); Assert.AreEqual(1, Count(d, DietEventKind.Level, dragon));
            d.Meal(First(w, "hunter"), koi);
            Assert.AreEqual(2, d.Levels.Xp + d.Levels.Level * 2 - 0, "a rival's meal does not count");
        }

        sealed class Counting : NoHost, IStepHooks
        {
            public int Syncs, Rides, AfterSteers, Upkeeps, Spawns, Struggles;
            public override void Sync(World w) { Syncs++; }
            public override void Ride(World w, int f, ref double fx, ref double fy) { Rides++; }
            public override void Struggle(World w, int f) { Struggles++; base.Struggle(w, f); }
            public void AfterSteer(World w, double dt) { AfterSteers++; }
            public void Upkeep(World w, double dt) { Upkeeps++; }
            public void Spawned(World w, int s) { Spawns++; }
        }

        [Test]
        public void TheDietSitsInFrontOfAnotherHostWhichStillHearsEverything()
        {
            var fx = J.Load("diet-arena.json");
            World w; DietGold.Seeded(fx, out w);   // a diet already on it
            var inner = new Counting();
            var d = DietLayer.Attach(w, DietGold.Data(), inner);
            Assert.IsTrue(ReferenceEquals(w.Host, d.Host)); Assert.IsTrue(ReferenceEquals(w.Hooks, d.Host)); Assert.IsTrue(ReferenceEquals(d.Host.Inner, inner));
            for (int k = 0; k < 20; k++) { w.Step(Dt); d.Step(Dt); }
            Assert.AreEqual(20, inner.Syncs); Assert.AreEqual(20, inner.AfterSteers); Assert.AreEqual(20, inner.Upkeeps);
            Assert.AreEqual(0, inner.Rides, "the diet's host rides its leeches itself");
            d.Host.Rides = false;
            w.Step(Dt);
            Assert.IsTrue(inner.Rides > 0, "unless told to leave it to the inner host");
            int sp = w.R.Species[w.Ord[0]]; int s0 = inner.Spawns;
            int born = w.Spawn(sp, 100, 100, 0.5);
            Assert.AreEqual(s0 + 1, inner.Spawns); Assert.AreEqual(1, d.Has[born], "and the newborn has its record");
            Assert.AreEqual(EatRules.ModeDiet, w.Rules.Mode); Assert.AreEqual(2, w.CatchMode); Assert.IsTrue(w.HostFears);
            d.SetOn(false);
            Assert.IsFalse(w.Rules.DietOn, "off: the tank answers by the species' menus");
        }

        [Test]
        public void AStepWithTheDietAllocatesNothingOnceItsRoomIsMade()
        {
            var fx = J.Load("diet-mixed220.json");
            World w; var d = DietGold.Seeded(fx, out w);
            DietGold.Pods(d, fx["pods"]);
            w.Reserve(512); d.Reserve(512);
            for (int k = 0; k < 600; k++) { w.ClearEvents(); d.ClearEvents(); w.Step(Dt); d.Step(Dt); }   // warm: every array at its size, every creature that will need a row of its own has one
            long before = GC.CollectionCount(0), bytes = GC.GetTotalMemory(false);
            for (int k = 0; k < 400; k++) { w.ClearEvents(); d.ClearEvents(); w.Step(Dt); d.Step(Dt); }
            long grew = GC.GetTotalMemory(false) - bytes;
            Assert.AreEqual(before, (long)GC.CollectionCount(0), "no collection in 400 steps");
            Assert.IsTrue(grew < 64 * 1024, "the heap grew by " + grew + " bytes over 400 steps");
        }

        [Test]
        public void WhatAStepCostsWithTheDietOn()
        {
            // the mixed tank of 220 (217 creatures), on this machine's Mono: the tank alone by its species' menus, then with the diet's host and step
            var fx = J.Load("diet-mixed220.json");
            double plain = 0, withDiet = 0, dietStep = 0; int n = 0, meals = 0;
            for (int pass = 0; pass < 3; pass++)
            {
                World w0; DietGold.Seeded(fx, out w0);
                w0.Host = NoHost.Instance; w0.Hooks = null; w0.Rules = new EatRules { Packed = EatRules.ModeMenus, Wisp = -1, Web = WebRules.Default }; w0.CatchMode = 1; w0.HostFears = false; w0.HasLurers = false;
                for (int p = 0; p < w0.N; p++) w0.R.Bid[w0.Ord[p]] = w0.R.Species[w0.Ord[p]];
                w0.Reserve(512);
                for (int k = 0; k < 120; k++) { w0.ClearEvents(); w0.Step(Dt); }
                var sw = Stopwatch.StartNew();
                for (int k = 0; k < 600; k++) { w0.ClearEvents(); w0.Step(Dt); }
                double a = sw.Elapsed.TotalMilliseconds / 600;
                World w; var d = DietGold.Seeded(fx, out w);
                DietGold.Pods(d, fx["pods"]); w.Reserve(512); d.Reserve(512);
                for (int k = 0; k < 120; k++) { w.ClearEvents(); d.ClearEvents(); w.Step(Dt); d.Step(Dt); }
                sw.Restart(); long dt = 0;
                for (int k = 0; k < 600; k++) { w.ClearEvents(); d.ClearEvents(); w.Step(Dt); long t0 = sw.ElapsedTicks; d.Step(Dt); dt += sw.ElapsedTicks - t0; }
                double b = sw.Elapsed.TotalMilliseconds / 600, c = dt * 1000.0 / Stopwatch.Frequency / 600;
                if (pass == 0 || a < plain) plain = a;
                if (pass == 0 || b < withDiet) { withDiet = b; dietStep = c; }
                n = w.N; meals = 0; for (int p = 0; p < w.N; p++) meals += d.Meals[w.Ord[p]];
            }
            Console.WriteLine($"[diet] cost at {n} creatures (best of 3 x 600 steps): the tank alone {plain:F3} ms/step; with the diet {withDiet:F3} ms/step, of which the diet's own step {dietStep:F3} ms (the rest is the tank steering under the diet's rules: hunters see 1.5x further, everything flees by the web)");
            Assert.IsTrue(withDiet < 50.0, "a step with the diet took " + withDiet + " ms");
        }
    }
}
