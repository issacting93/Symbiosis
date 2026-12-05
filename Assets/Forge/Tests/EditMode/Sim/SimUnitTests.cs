// The simulation's pieces on their own, case for case with the Rust engine's unit tests where it has them
// (math.rs, sense.rs, fear.rs, mover.rs), and the World's own surface: commands in, events out.
using System;
using Forge.Core;
using NUnit.Framework;

namespace Forge.Sim.Tests
{
    public class SimUnitTests
    {
        // ---- math.rs ----

        static bool Neg(double a) => BitConverter.DoubleToInt64Bits(a) < 0;

        [Test]
        public void MinMaxSignFollowJavaScript()
        {
            Assert.IsTrue(double.IsNaN(EcoMath.Min(double.NaN, 1.0)) && double.IsNaN(EcoMath.Max(1.0, double.NaN)));
            Assert.IsTrue(Neg(EcoMath.Min(0.0, -0.0)) && Neg(EcoMath.Min(-0.0, 0.0)));
            Assert.IsTrue(!Neg(EcoMath.Max(0.0, -0.0)) && !Neg(EcoMath.Max(-0.0, 0.0)));
            Assert.AreEqual(2.0, EcoMath.Min(2.0, 3.0));
            Assert.AreEqual(3.0, EcoMath.Max(2.0, 3.0));
            Assert.AreEqual(1.0, EcoMath.Sign(3.0));
            Assert.AreEqual(-1.0, EcoMath.Sign(-0.5));
            Assert.IsTrue(Neg(EcoMath.Sign(-0.0)) && EcoMath.Sign(-0.0) == 0.0);
            Assert.IsTrue(double.IsNaN(EcoMath.Sign(double.NaN)));
            Assert.AreEqual(1.0, EcoMath.Or(0.0, 1.0));
            Assert.AreEqual(1.0, EcoMath.Or(double.NaN, 1.0));
            Assert.AreEqual(2.0, EcoMath.Or(2.0, 1.0));
        }

        [Test]
        public void HypotIsExactWhereItCanBeAndSafeAtTheEdges()
        {
            Assert.AreEqual(5.0, EcoMath.Hypot(3.0, 4.0));
            Assert.AreEqual(5.0, EcoMath.Hypot(-4.0, 3.0));
            Assert.AreEqual(0.0, EcoMath.Hypot(0.0, -0.0));
            Assert.AreEqual(7.5, EcoMath.Hypot(0.0, -7.5));
            Assert.IsTrue(double.IsPositiveInfinity(EcoMath.Hypot(double.NegativeInfinity, double.NaN)));
            Assert.IsTrue(double.IsNaN(EcoMath.Hypot(double.NaN, 1.0)));
            Assert.IsTrue(Math.Abs(EcoMath.Hypot(3e200, 4e200) / 5e200 - 1.0) < 1e-15, "no overflow");
            Assert.IsTrue(Math.Abs(EcoMath.Hypot(3e-200, 4e-200) / 5e-200 - 1.0) < 1e-15, "no underflow");
            // never more than a last digit from the plain square root of the squares
            var r = new Rng(3);
            for (int i = 0; i < 20000; i++)
            {
                double x = r.Range(-2000, 2000), y = r.Range(-2000, 2000) * (i % 3 == 0 ? 1e-3 : 1.0);
                long a = BitConverter.DoubleToInt64Bits(EcoMath.Hypot(x, y)), b = BitConverter.DoubleToInt64Bits(Math.Sqrt(x * x + y * y));
                Assert.IsTrue(Math.Abs(a - b) <= 1, "hypot(" + x + ", " + y + ")");
            }
            // and the engine's own answers (Rust f64::hypot on the fixtures' machine), bit for bit, where the plain square root is a digit out
            long[] v =
            {
                unchecked((long)0xc087790e6359cb7dUL), unchecked((long)0xc0628a0f7fa939d4UL), 0x4087ed13d855c6e9L,
                unchecked((long)0xc08c2d3b8244c3d2UL), 0x402bdd771ee2c40fL, 0x408c2e17f38ad79cL,
                0x4093b0a62830b0f6L, unchecked((long)0xc09540dc530ec629UL), 0x409cf8f282d5693cL,
                unchecked((long)0xc08c7e9f411a0612UL), 0x40266cc9ae033230L, 0x408c7f2c6f3bb86aL,
                0x40939f0d212fa7dcL, 0x40671802ff5cc24eL, 0x4093d51f38cd05c7L,
                0x4069b9132c502e54L, 0x4021072af067cb14L, 0x4069beb563f37eb8L,
                0x40743807e9f3e857L, unchecked((long)0xc0801e163e4bbf1dUL), 0x40830690ff4aaff8L,
                unchecked((long)0xc09af31860313785UL), unchecked((long)0xc021afddbbb6695eUL), 0x409af32f976ac7a6L,
                0x408b1917ebe304a7L, 0x40803a62259b9282L, 0x408f95ec8a8e4977L,
                0x408d468eb0b16d33L, unchecked((long)0xc02682e085bbcff6UL), 0x408d471929f10872L,
            };
            for (int i = 0; i < v.Length; i += 3)
                Assert.AreEqual(v[i + 2], BitConverter.DoubleToInt64Bits(EcoMath.Hypot(BitConverter.Int64BitsToDouble(v[i]), BitConverter.Int64BitsToDouble(v[i + 1]))), "vector " + i / 3);
        }

        // ---- sense.rs ----

        [Test]
        public void CellsHoldTheirCreaturesInIndexOrderAndDensityCountsOwnKind()
        {
            int n = 2000; double cell = 37.5;
            var s = new Sense(); var r = new Rng(11);
            s.Reserve(n);
            for (int i = 0; i < n; i++) { s.X[i] = r.Range(-900, 900); s.Y[i] = r.Range(-450, 900); s.Sp[i] = r.Int(0, 4); s.Skip[i] = (byte)(r.Chance(0.1) ? 1 : 0); }
            Assert.IsTrue(s.Build(n, cell));
            int seen = 0;
            for (int cy = 0; cy < s.Rows; cy++)
                for (int cx = 0; cx < s.Cols; cx++)
                {
                    int q0, q1;
                    Assert.IsTrue(s.At(cx + s.Gx0, cy + s.Gy0, out q0, out q1));
                    for (int q = q0; q < q1; q++)
                    {
                        int i = s.Order[q];
                        Assert.IsTrue(q == q0 || s.Order[q - 1] < i, "rising index within a cell");
                        Assert.AreEqual((long)(cx + s.Gx0), (long)Math.Floor(s.X[i] / cell));
                        Assert.AreEqual((long)(cy + s.Gy0), (long)Math.Floor(s.Y[i] / cell));
                        seen++;
                    }
                }
            Assert.AreEqual(n, seen);
            s.CountDensity();
            for (int i = 0; i < n; i += 7)
            {
                int cnt = 0;
                if (s.Skip[i] == 0)
                    for (int j = 0; j < n; j++)
                    {
                        if (j == i || s.Skip[j] != 0 || s.Sp[j] != s.Sp[i]) continue;
                        // within the nine cells around it, as the count looks
                        if (Math.Abs(Math.Floor(s.X[j] / cell) - Math.Floor(s.X[i] / cell)) > 1 || Math.Abs(Math.Floor(s.Y[j] / cell) - Math.Floor(s.Y[i] / cell)) > 1) continue;
                        double dx = s.X[j] - s.X[i], dy = s.Y[j] - s.Y[i];
                        if (dx * dx + dy * dy <= cell * cell) cnt++;
                    }
                Assert.AreEqual((float)cnt, s.Density[i]);
            }
            int a, b;
            Assert.IsFalse(s.At(s.Gx0 - 1, s.Gy0, out a, out b));
            s.X[5] = double.NaN;
            Assert.IsFalse(s.Build(n, cell), "a position that is not a number");
        }

        // ---- fear.rs ----

        [Test]
        public void FearFindsEveryHunterAPlainSearchWouldAndInOrder()
        {
            var r = new Rng(21); int n = 400; double r3 = 135.0;
            var f = new Fear();
            f.Reserve(n);
            for (int k = 0; k < n; k++)
            {
                f.X[k] = r.Range(-500, 2500); f.Y[k] = r.Range(-300, 1700);
                f.Kind[k] = r.Chance(0.1) ? Fear.Stings : r.Chance(0.1) ? Fear.Lures : Fear.Chases;
                f.A[k] = r.Range(20, 400); f.B[k] = r.Range(5, 60);
            }
            f.Build(n, r3);
            for (int t = 0; t < 500; t++)
            {
                double x = r.Range(-600, 2600), y = r.Range(-400, 1800), bl = r.Range(10, 120), lured = r.Range(1, 2);
                int got = f.Query(x, y, bl, lured), w = 0;
                for (int k = 0; k < n; k++)
                {
                    double far = f.Kind[k] == Fear.Stings ? bl * 0.6 + f.A[k] : f.Kind[k] == Fear.Lures ? EcoMath.Max(r3, f.A[k] * lured + f.B[k]) : r3;
                    far = far * 1.001 + 1.0;
                    if (!((x - f.X[k]) * (x - f.X[k]) + (y - f.Y[k]) * (y - f.Y[k]) > far * far)) { Assert.IsTrue(w < got && f.Out[w] == k, "hunter " + k); w++; }
                }
                Assert.AreEqual(w, got);
            }
            // a hunter that is nowhere means all of them
            f.X[1] = double.NaN;
            f.Build(3, r3);
            Assert.AreEqual(3, f.Query(0, 0, 10, 1));
        }

        // ---- mover.rs ----

        static readonly MoveTank Tank = new MoveTank { MaxSp = 64.0, MaxF = 140.8, Personal = true, Size = 40.0, Speed = 1.0, Bank = 1.0, Flex = 1.0, Depth = 600.0 };

        static void One(out CreatureRows r, out SpeciesTable sp, out double[] beh)
        {
            r = new CreatureRows(1) { Count = 1 }; sp = new SpeciesTable(1); beh = new double[BehaviourTable.Stride];
            r.Clear(0);
            sp.Length[0] = 1; sp.Speed[0] = 1; sp.Waves[0] = 1; sp.Bend[0] = 1; sp.Sep[0] = 1;
            beh[BehaviourTable.SpeedMul] = 1.0; beh[BehaviourTable.DashMult] = 1.8; beh[BehaviourTable.MinSp] = 0.35; beh[BehaviourTable.Turn] = 180.0; beh[BehaviourTable.Glide] = 0.0;
            r.X[0] = r.Y[0] = r.Z[0] = r.Vy[0] = r.Ang[0] = r.Alarm[0] = r.SpinT[0] = r.Ground[0] = r.TurnS[0] = r.Tuck[0] = r.Puff[0] = r.Alert[0] = r.Cloak[0] = r.Glide[0] = r.Flap[0] = r.Phase[0] = 0.0;
            r.WFx[0] = r.WFy[0] = r.WThreat[0] = 0.0; r.WCruise[0] = 1.0; r.TuckGoal[0] = 0.0;
            r.Depth[0] = 1.0; r.Scale[0] = 1.0; r.Fade[0] = 1.0; r.Vx[0] = 30.0;
        }

        [Test]
        public void ItMovesTheWayItIsGoingAndKeepsItsSpeeds()
        {
            CreatureRows r; SpeciesTable sp; double[] beh; var none = new double[0];
            One(out r, out sp, out beh);
            Mover.MoveOne(r, sp, beh, 0, 0, 0, none, 0, 1.0 / 60.0, Tank);
            Assert.IsTrue(Math.Abs(r.X[0] - 0.5) < 1e-9 && Math.Abs(r.Y[0]) < 1e-9);
            Assert.AreEqual((float)r.X[0], r.Chain[0]);
            One(out r, out sp, out beh);
            r.Vx[0] = 1.0;
            Mover.MoveOne(r, sp, beh, 0, 0, 0, none, 0, 1.0 / 60.0, Tank);
            Assert.IsTrue(Math.Abs(EcoMath.Hypot(r.Vx[0], r.Vy[0]) - 64.0 * 0.35) < 1e-9, "a least speed");
            One(out r, out sp, out beh);
            r.Vx[0] = 500.0;
            Mover.MoveOne(r, sp, beh, 0, 0, Mover.FDashing, none, 0, 1.0 / 60.0, Tank);
            Assert.IsTrue(Math.Abs(EcoMath.Hypot(r.Vx[0], r.Vy[0]) - 64.0 * 1.15 * 1.8) < 1e-9, "a top speed");
        }

        [Test]
        public void ItTurnsNoFasterThanItCan()
        {
            CreatureRows r; SpeciesTable sp; double[] beh;
            One(out r, out sp, out beh);
            r.Vx[0] = 0.0; r.Vy[0] = 30.0;   // heading 90 degrees, facing 0
            Mover.MoveOne(r, sp, beh, 0, 0, 0, new double[0], 0, 1.0 / 60.0, Tank);
            Assert.IsTrue(Math.Abs(r.Ang[0] - 180.0 * EcoMath.Deg / 60.0) < 1e-9);
            Assert.IsTrue(r.TurnS[0] > 0.0);
        }

        [Test]
        public void APostPutsItBackOutAndATopIsLandedOn()
        {
            CreatureRows r; SpeciesTable sp; double[] beh;
            var solids = new double[] { 10.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 5.0, 0.3 };
            One(out r, out sp, out beh);
            r.X[0] = 5.5; r.Z[0] = 0.9;
            Mover.MoveOne(r, sp, beh, 0, 0, 0, solids, 1, 1.0 / 60.0, Tank);
            Assert.IsTrue(Math.Abs(EcoMath.Hypot(r.X[0] - 10.0, r.Y[0]) - 5.0) < 1e-9, "on its edge");
            Assert.IsTrue(Math.Abs(r.Vx[0]) < 1e-9, "no longer heading in");
            One(out r, out sp, out beh);
            r.X[0] = 8.0; r.Z[0] = 0.32;
            Mover.MoveOne(r, sp, beh, 0, 0, 0, solids, 1, 1.0 / 60.0, Tank);
            Assert.AreEqual(0.3, r.Z[0], "landed on its top");
        }

        // ---- the World's surface ----

        static World Small(out int hunter, out int prey, bool respawn = false)
        {
            // two species: 0 hunts 1 (a plain chaser with a short dash), 1 flees it
            var sp = new SpeciesTable(2); var beh = new BehaviourTable(2);
            for (int i = 0; i < 2; i++) { sp.Sep[i] = 1; sp.Speed[i] = 1; sp.Waves[i] = 1; sp.Bend[i] = 1; sp.Wing[i] = 0.25; beh.Plain(i); beh[i, BehaviourTable.School] = 0; beh[i, BehaviourTable.Turn] = 200; beh[i, BehaviourTable.Rest] = 3; beh[i, BehaviourTable.Catch] = 0.3; }
            sp.Length[0] = 2.0; sp.Length[1] = 1.0;
            sp.Menu[0 * 2 + 1] = 1;
            beh[0, BehaviourTable.Chase] = 0.6; beh[0, BehaviourTable.Sight] = 5;
            sp.Derive(beh);
            var cfg = TankConfig.Combat(300); cfg.Respawn = respawn;
            var w = new World(sp, beh, cfg, 5);
            hunter = w.Spawn(0, 500, 500, 0.5);
            prey = w.Spawn(1, 560, 500, 0.5);
            w.ClearEvents();
            return w;
        }

        [Test]
        public void SpeciesDeriveWhoHuntsAndWhoIsHunted()
        {
            int h, p; var w = Small(out h, out p);
            Assert.AreEqual((byte)1, w.Species.Pred[0]); Assert.AreEqual((byte)0, w.Species.Pred[1]);
            Assert.AreEqual((byte)1, w.Species.Preds[1]); Assert.AreEqual((byte)0, w.Species.Preds[0]);
            Assert.AreEqual((byte)1, w.Species.Predators[1 * 2 + 0]);
            Assert.AreEqual((byte)1, w.Species.HasPrey[0]);
        }

        [Test]
        public void AGrabEndsInAnEscapeOrAMealAndTheEventsSayWhich()
        {
            int ate = 0, fled = 0;
            for (uint seed = 1; seed <= 12; seed++)
            {
                int h, p; var w = Small(out h, out p);
                w.Rng = new Rng(seed);
                uint hid = w.R.Id[h], pid = w.R.Id[p];
                Assert.IsTrue(w.Grab(h, p));
                Assert.IsFalse(w.Grab(h, p), "it already holds one");
                Assert.AreEqual(SkipBits.Caught, w.R.Skip[p]);
                bool ended = false;
                for (int k = 0; k < 400 && !ended; k++)
                {
                    w.Step(1.0 / 60.0);
                    for (int e = 0; e < w.EventCount; e++)
                    {
                        var x = w.Events[e];
                        if (x.Kind == EcoEventKind.Eaten) { Assert.AreEqual(pid, x.AId); Assert.AreEqual(hid, x.BId); Assert.AreEqual(pid, x.Dead); Assert.AreEqual(hid, x.Eater); ate++; ended = true; }
                        if (x.Kind == EcoEventKind.Escape) { Assert.AreEqual(pid, x.AId); Assert.AreEqual(hid, x.BId); Assert.AreEqual(0u, x.Dead); fled++; ended = true; }
                    }
                    if (!ended)
                    {
                        // held: it is carried at the hunter's mouth, frightened, and the hunter holds still
                        Assert.AreEqual(1.0, w.R.Alarm[p]);
                        Assert.IsTrue(EcoMath.Hypot(w.R.X[p] - w.R.X[h], w.R.Y[p] - w.R.Y[h]) < w.BodyLength(h), "at its mouth");
                    }
                    w.ClearEvents();
                }
                Assert.IsTrue(ended, "a struggle ends");
                Assert.AreEqual(-1, w.R.Holding[h]);
                if (w.IsAlive(p, pid)) { Assert.AreEqual((byte)0, w.R.Skip[p]); Assert.AreEqual(p, w.R.Ignore[h], "it leaves the one that got away be"); Assert.AreEqual(1, w.Tally[1 * 4 + World.TallyEscaped]); }
                else { Assert.AreEqual(1, w.N, "the eaten one has left the list"); Assert.IsTrue(w.R.Full[h] > 0.0, "it rests after a meal"); Assert.AreEqual(1, w.Tally[0 * 4 + World.TallyEaten]); Assert.AreEqual(0u, w.R.Id[p]); }
            }
            Assert.IsTrue(ate > 0 && fled > 0, "both ends are met across a dozen seeds: " + ate + " eaten, " + fled + " escaped");
        }

        [Test]
        public void AHunterFindsChasesAndBitesItsPrey()
        {
            int h, p; var w = Small(out h, out p);
            uint pid = w.R.Id[p];
            w.Step(1.0 / 60.0);
            Assert.AreEqual(p, w.R.Target[h], "it sees the prey");
            Assert.IsTrue(w.R.Alarm[p] > 0.0, "and the prey sees it");
            Assert.IsTrue(w.R.FleeX[p] > 0.0, "and knows which way to run: away");
            // a plain chaser never runs down prey that flees it, and two bodies keep further apart than a mouth reaches (the web's hunters
            // dash): let this prey be oblivious and slow, and this hunter's reach long
            w.Species.Preds[1] = 0; w.Species.Predators[1 * 2 + 0] = 0; w.Species.Speed[1] = 0.3; w.Beh[0, BehaviourTable.Catch] = 1.5;
            bool caught = false;
            for (int k = 0; k < 1800 && !caught; k++)
            {
                w.ClearEvents();
                w.Step(1.0 / 60.0);
                for (int e = 0; e < w.EventCount; e++) if (w.Events[e].Kind == EcoEventKind.Catch) { Assert.AreEqual(pid, w.Events[e].BId); caught = true; }
            }
            Assert.IsTrue(caught, "it catches it within half a minute in a small tank");
            Assert.AreEqual(1, w.R.Meals[h]);
            Assert.AreEqual(p, w.R.Holding[h]);
            Assert.AreEqual(h, w.R.CaughtBy[p]);
        }

        [Test]
        public void TheDeadLeaveSlotsAreUsedAgainAndIdsAreNot()
        {
            int h, p; var w = Small(out h, out p, respawn: true);
            uint pid = w.R.Id[p];
            w.R.Target[h] = p;
            w.Kill(p);
            Assert.AreEqual(EcoEventKind.Died, w.Events[0].Kind);
            w.Step(1.0 / 60.0);
            Assert.AreEqual(1, w.N);
            Assert.AreEqual(-1, w.R.Target[h], "nothing points at a slot that is free");
            Assert.AreEqual(1, w.NPending, "it is to be born again");
            Assert.IsFalse(w.IsAlive(p, pid));
            int again = w.Spawn(1, 100, 100, 0.2);
            Assert.AreEqual(p, again, "the free slot is used again");
            Assert.IsTrue(w.R.Id[again] != pid && w.R.Id[again] != 0, "under a new id");
            // a birth: wait the pending one out
            int born = 0;
            for (int k = 0; k < 60 * 40 && born == 0; k++) { w.ClearEvents(); w.Step(1.0 / 60.0); for (int e = 0; e < w.EventCount; e++) if (w.Events[e].Kind == EcoEventKind.Born) born++; }
            Assert.AreEqual(1, born);
            Assert.AreEqual(0, w.NPending);
            // despawn: gone at once, and not to return
            int n0 = w.N;
            w.Despawn(again);
            Assert.AreEqual(n0 - 1, w.N);
            Assert.AreEqual(0, w.NPending);
        }

        sealed class Hand : NoHost
        {
            public int Slot; public double X, Y;
            public override void Sync(World w) { w.R.Cf[Slot] |= CreatureFlags.Steer; w.R.SteerX[Slot] = X; w.R.SteerY[Slot] = Y; }
        }

        [Test]
        public void AHandOnACreatureSendsItThatWay()
        {
            int h, p; var w = Small(out h, out p);
            w.Host = new Hand { Slot = p, X = 0, Y = 1 };
            double y0 = w.R.Y[p];
            for (int k = 0; k < 120; k++) w.Step(1.0 / 60.0);
            Assert.IsTrue(w.R.Y[p] > y0 + 100, "two seconds down the tank: " + (w.R.Y[p] - y0));
            Assert.IsTrue(w.R.Vy[p] > Math.Abs(w.R.Vx[p]), "heading that way");
        }

        [Test]
        public void AStepAllocatesNothingOnceItsRoomIsMade()
        {
            var fx = Forge.Core.Tests.J.Load("sim-arena.json");
            var w = Gold.Seeded(fx);
            w.Reserve(512);
            for (int k = 0; k < 200; k++) { w.ClearEvents(); w.Step(1.0 / 60.0); }   // warm: every array at its size, every method compiled
            long before = GC.CollectionCount(0);
            long bytes = GC.GetTotalMemory(false);
            for (int k = 0; k < 400; k++) { w.ClearEvents(); w.Step(1.0 / 60.0); }
            long grew = GC.GetTotalMemory(false) - bytes;
            Assert.AreEqual(before, (long)GC.CollectionCount(0), "no collection in 400 steps");
            Assert.IsTrue(grew < 64 * 1024, "the heap grew by " + grew + " bytes over 400 steps");
        }
    }
}
