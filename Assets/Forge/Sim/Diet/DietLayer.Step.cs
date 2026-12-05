// The diet's own step, after the tank's (ecology-diet.js step): the one played by hand changing hands, a run's end,
// then for every creature its size easing to its tier, its upkeep, a rival's decision on its offers and the change
// showing on its body; then the harpoon, the pod chain (DietLayer.Pods.cs) and the hitch. And what a hand does: heading,
// dash, depth, a run with an end.

using System;

namespace Forge.Sim.Diet
{
    public sealed partial class DietLayer
    {
        // ---- harpoon lines now, for drawing (diet.tethers) ----
        public int[] TetherA = new int[8], TetherB = new int[8]; public byte[] TetherAim = new byte[8];
        public int TetherCount;
        void Tether(int a, int b, bool aim)
        {
            if (TetherCount == TetherA.Length) { Array.Resize(ref TetherA, TetherCount * 2); Array.Resize(ref TetherB, TetherCount * 2); Array.Resize(ref TetherAim, TetherCount * 2); }
            TetherA[TetherCount] = a; TetherB[TetherCount] = b; TetherAim[TetherCount++] = (byte)(aim ? 1 : 0);
        }

        // ---- a run (startRun, endRun) ----
        public const byte RunNone = 0, RunPlay = 1, RunWon = 2, RunLost = 3;
        public byte RunState; public double RunT; public int RunMeals0;
        /// <summary>Why a lost run ended: 0 eaten, 1 starved.</summary>
        public int RunWhy;
        int runF = -1; uint runId;
        /// <summary>A stage's own goal in place of the rules' (diet.goalFn): given the diet and the slot of the one played by hand.</summary>
        public Func<DietLayer, int, bool> GoalFn;

        /// <summary>One step of dt seconds, after World.Step.</summary>
        public void Step(double dt)
        {
            if (!On) return;
            var r = W.R; var c = W.Config;
            Reserve(r.Capacity);
            double maxSp = c.Size * 1.6 * c.Speed;
            T += dt; TetherCount = 0;
            // yours changed hands
            if (mine != was || mineId != wasId)
            {
                int w = was; uint wid = wasId; was = mine; wasId = mineId;
                bool wasThere = w >= 0 && r.Id[w] == wid;
                if (wasThere && Has[w] != 0 && !Dead(w)) Rebuild(w);
                if (wasThere) r.Cf[w] &= ~(CreatureFlags.Steer | CreatureFlags.Keep);
                steerOn = false; steerOwned = false;
                int m = Mine;
                if (m >= 0 && Has[m] != 0) { Rebuild(m); r.Full[m] = 0.0; passedN[m] = 0; Settle(m); }   // what it passed up as a rival is offered again
            }
            if (dashCool > 0.0) dashCool -= dt;
            if (RunState == RunPlay)
            {
                int m = Mine; RunT += dt;
                if (runF >= 0 && !Alive(runF, runId)) EndRun(RunLost, 0);
                else if (m >= 0 && Has[m] != 0 && (GoalFn != null ? GoalFn(this, m) : Tier[m] >= Rules.GoalTier && (Levels != null && (r.Cf[m] & CreatureFlags.Maw) != 0 ? Levels.Parts >= Rules.GoalParts : TraitN[m] >= Rules.GoalTraits))) EndRun(RunWon, 0);
            }
            for (int p = 0; p < W.N; p++)
            {
                int s = W.Ord[p];
                if (Has[s] == 0 || Dead(s)) continue;
                int sp = r.Species[s];
                if (Guest(s))
                {   // a walker's stand-in is outside the rules
                    if (GutN[s] != 0 || TraitN[s] != 0 || r.Bid[s] != sp) { GutN[s] = 0; TraitN[s] = 0; Frame[s] = NativeFrame[s]; OfferFrameN[s] = 0; OfferTraitN[s] = 0; r.Bid[s] = sp; r.EscMul[s] = 1.0; }
                    continue;
                }
                if (Sp[s] != sp)
                {   // it evolved along its chain
                    Sp[s] = sp; Native[s] = (sbyte)Data.SpTier[sp]; NativeFrame[s] = (sbyte)Data.SpMove[sp];
                    Scale0[s] = r.Scale[s] / (1.0 + Rules.ScaleStep * (Tier[s] - Native[s]));
                    Rebuild(s);
                }
                // size shows: the body eases to its tier's scale
                double want = Scale0[s] * (1.0 + Rules.ScaleStep * (Tier[s] - Native[s]));
                if (Math.Abs(r.Scale[s] - want) > 0.002) r.Scale[s] += (want - r.Scale[s]) * EcoMath.Min(1.0, dt * 1.5);
                // upkeep: only what hunts pays; a starved hunter shrinks a step
                bool isMine = IsMine(s);
                if (Hunts(s) && !Caught(s))
                {
                    Energy[s] -= Upkeep(s) / 60.0 * Rules.Drain * (isMine ? DrainMul : 1.0) * dt * (EcoMath.Or(r.Puff[s], 0.0) > 0.5 && HasTrait(s, Data.Puff) ? 3.0 : 1.0);   // puffed up burns three times as fast
                    if (Energy[s] <= 0.0)
                    {
                        if (isMine && RunState == RunPlay && Mass[s] <= 0.0) EndRun(RunLost, 1);
                        Energy[s] = 5.0;
                        if (Mass[s] > 0.0) { Mass[s] = EcoMath.Max(0.0, Mass[s] - Rules.Starve); SetTier(s, true); }
                    }
                }
                // rivals take what they are offered, after a moment; yours waits for you
                if (Wait[s] > 0.0 && !isMine && Adapt)
                {
                    Wait[s] -= dt;
                    if (Wait[s] <= 0.0)
                    {
                        Wait[s] = 0.0;
                        if (Offered(s))
                        {
                            if (OfferTraitN[s] > 0 && (TraitN[s] < SlotsOf(s) || Rnd() < 0.25)) TakeTrait(s, OfferTraits[s * DietData.MaxTraits], TraitN[s] > 0 ? Traits[s * TraitCap] : -1);
                            else if (OfferFrameN[s] > 0 && Rnd() < 0.5) TakeFrame(s, OfferFrames[s * DietData.MaxFrames]);
                            else Pass(s);
                        }
                    }
                }
                // the change shows on the body (graft, cocoon, molt, swarm)
                if (Fx[s] != FxNone)
                {
                    FxT[s] += dt;
                    double u = FxT[s] / FxDur[s], env = EcoMath.Sin(EcoMath.Min(1.0, u) * Math.PI);
                    byte kind = Fx[s];
                    if (kind == FxCocoon)
                    {
                        r.TuckGoal[s] = 1.0; r.Puff[s] = EcoMath.Max(EcoMath.Or(r.Puff[s], 0.0), env);
                        double k = 1.0 - EcoMath.Min(1.0, dt * 3.0) * env;
                        r.Vx[s] *= k; r.Vy[s] *= k;
                    }
                    else if (kind == FxMolt) r.Puff[s] = EcoMath.Max(EcoMath.Or(r.Puff[s], 0.0), env * 0.6);
                    else if (kind == FxGraft) r.Puff[s] = EcoMath.Max(EcoMath.Or(r.Puff[s], 0.0), env * 0.35);
                    if (u >= 1.0) { if (kind == FxCocoon) r.TuckGoal[s] = 0.0; Fx[s] = FxNone; }
                }
            }
            Harpoons(dt, maxSp);
            if (PodsOn) Chain(dt, maxSp);
            Hitches(dt);
        }

        // ---- the nearest creature the tank's grid knows that passes a test (ecology-sim.js gridNearestFish) ----
        // The grid is the one the tank's last step sensed: its cells hold places in the list as it was then, read against
        // the list as it is now, as the page does. The test runs before the distance is weighed, in the cells' order,
        // which matters to the harpoon's test: it draws from the random stream.
        enum Pick { HarpoonTarget, HitchHost, PodCrawler, SporeHost, RideHost }

        int Nearest(double x, double y, double maxRadius, Pick pick, int self, double ax, double ay, double az)
        {
            var g = W.Grid; var r = W.R;
            double cell = g.Cell;
            if (g.N == 0 || !(cell > 0.0)) return -1;
            int rings = (int)Math.Max(1.0, Math.Ceiling(maxRadius / cell));
            long gx0 = (long)Math.Floor(x / cell), gy0 = (long)Math.Floor(y / cell);
            int best = -1; double bd = maxRadius;
            for (int oy = -rings; oy <= rings; oy++)
                for (int ox = -rings; ox <= rings; ox++)
                {
                    int q0, q1;
                    if (!g.At(gx0 + ox, gy0 + oy, out q0, out q1)) continue;
                    for (int q = q0; q < q1; q++)
                    {
                        int j = g.Order[q];
                        if (j >= W.N) continue;
                        int o = W.Ord[j];
                        if (!Passes(pick, self, o, ax, ay, az)) continue;
                        double d = EcoMath.HypotJs(r.X[o] - x, r.Y[o] - y);
                        if (d < bd) { bd = d; best = o; }
                    }
                }
            return best;
        }

        bool Passes(Pick pick, int f, int o, double ax, double ay, double az)
        {
            var r = W.R;
            switch (pick)
            {
                case Pick.HarpoonTarget:
                {
                    if (o == f || Dead(o) || Caught(o) || Guest(o) || !(Math.Abs(r.Z[o] - r.Z[f]) * W.Config.Dz < 0.3)) return false;
                    if (W.Species.Menu[r.Species[f] * W.Species.Count + r.Species[o]] != 0 && CanEat(f, o)) return true;
                    return W.BodyLength(o) > ax * 1.6 && Rnd() < 0.03;   // now and then something much heavier, to be towed (ax: the harpooner's length)
                }
                case Pick.HitchHost:
                    return o != f && !Dead(o) && W.BodyLength(o) > ax * 2.0;
                case Pick.RideHost:   // f: the rider's species
                    return Data.HostSet[f * W.Species.Count + r.Species[o]] != 0;
                case Pick.PodCrawler:
                    return Crawler(o) && EcoMath.HypotJs(r.X[o] - ax, r.Y[o] - ay) < W.BodyLength(o) * Rules.PodReach + W.Config.Size * 0.3;
                default:   // SporeHost: ax, ay, az the spore
                    return Has[o] != 0 && !Dead(o) && !Caught(o) && !Guest(o) && Para[o] == 0 && Tier[o] <= Rules.ParaMaxTier
                        && EcoMath.HypotJs(r.X[o] - ax, r.Y[o] - ay) < W.BodyLength(o) * 0.6 + W.Config.Size * 0.2 && Math.Abs(r.Z[o] - az) * W.Config.Dz < 0.3 && (Energy[o] < 9.0 || IsMine(o));
            }
        }

        // ---- the harpoon: aim standing still, then a line that pulls the lighter of the two toward the heavier ----
        void Harpoons(double dt, double maxSp)
        {
            var r = W.R;
            for (int i = 0; i < nHarps;)
            {
                int f = harps[i];
                if (Dead(f) || Has[f] == 0) { Unlist(harps, ref nHarps, f); continue; }
                i++;
                if (HCool[f] > 0.0) HCool[f] -= dt;
                double bl = W.BodyLength(f);
                if (Teth[f] >= 0)
                {
                    int o = Teth[f]; TethT[f] -= dt;
                    if (!Alive(o, tethId[f]) || Caught(o) || Caught(f) || TethT[f] <= 0.0) { Teth[f] = -1; HCool[f] = 4.0; continue; }
                    if (Has[o] != 0 && HasTrait(o, Data.Plate)) { Teth[f] = -1; HCool[f] = 4.0; Note(DietEventKind.Miss, f, 0, o, 1); continue; }
                    double dx = r.X[o] - r.X[f], dy = r.Y[o] - r.Y[f], dist = EcoMath.Or(EcoMath.HypotJs(dx, dy), 1.0), v = maxSp * 2.2 * dt;
                    bool heavier = W.BodyLength(o) > bl;
                    if (dist < bl * 0.3 && !heavier) { Teth[f] = -1; HCool[f] = 4.0; continue; }
                    if (!heavier)
                    {   // lighter: it comes to you
                        r.X[o] -= dx / dist * v; r.Y[o] -= dy / dist * v; r.Vx[o] *= 0.5; r.Vy[o] *= 0.5;
                        r.Z[o] += (r.Z[f] - r.Z[o]) * EcoMath.Min(1.0, dt * 2.0); r.Alarm[o] = 1.0;
                    }
                    else
                    {   // heavier: it pulls you, a body length back
                        if (dist > bl * 1.2) { r.X[f] += dx / dist * v; r.Y[f] += dy / dist * v; }
                        r.Vx[f] = r.Vx[o]; r.Vy[f] = r.Vy[o];
                        r.Z[f] += (r.Z[o] - r.Z[f]) * EcoMath.Min(1.0, dt * 2.0);
                    }
                    Tether(f, o, false);
                    continue;
                }
                // what to shoot at: what it is already after, or the nearest thing it could eat; now and then something much heavier, to be towed
                if (r.Holding[f] != -1 || Caught(f)) { Aim[f] = 0.0; AimAt[f] = -1; continue; }
                int t = -1; bool had = false;
                if (Aim[f] > 0.0 && AimAt[f] >= 0) { had = true; t = AimAt[f]; if (!Alive(t, aimId[f])) { Aim[f] = 0.0; AimAt[f] = -1; continue; } }
                if (!had && HCool[f] <= 0.0)
                {
                    int tg = r.Target[f];
                    t = tg >= 0 && !Dead(tg) ? tg : -1;
                    if (t < 0)
                    {
                        seekT[f] = EcoMath.Or(seekT[f], 0.0) - dt;
                        if (seekT[f] <= 0.0) { seekT[f] = 0.4; t = Nearest(r.X[f], r.Y[f], bl * 4.5, Pick.HarpoonTarget, f, bl, 0.0, 0.0); }
                    }
                }
                if (t < 0 || Dead(t) || Caught(t)) { Aim[f] = 0.0; AimAt[f] = -1; continue; }
                double d2 = EcoMath.HypotJs(r.X[t] - r.X[f], r.Y[t] - r.Y[f]);
                if (Aim[f] > 0.0)
                {
                    Aim[f] -= dt; r.Vx[f] *= 0.8; r.Vy[f] *= 0.8;
                    if (Aim[f] <= 0.0)
                    {
                        Aim[f] = 0.0; AimAt[f] = -1;
                        if (d2 < bl * 5.5 && Rnd() < 0.75)
                        {
                            bool towed = W.BodyLength(t) > bl;
                            Teth[f] = t; tethId[f] = r.Id[t]; TethT[f] = towed ? 4.0 : 1.5;
                            if (W.Species.Menu[r.Species[f] * W.Species.Count + r.Species[t]] != 0 && W.BodyLength(t) <= bl) r.Target[f] = t;
                            Note(DietEventKind.Harpoon, f, 0, t, towed ? 1 : 0);
                        }
                        else { HCool[f] = 2.0; Note(DietEventKind.Miss, f); }
                    }
                    else Tether(f, t, true);
                }
                else if (HCool[f] <= 0.0 && d2 > bl * 0.6 && d2 < bl * 4.5) { Aim[f] = 0.6; AimAt[f] = t; aimId[f] = r.Id[t]; }
            }
        }

        // ---- the hitch: ride alongside something much larger ----
        void Hitches(double dt)
        {
            var r = W.R;
            for (int i = 0; i < nHitchers;)
            {
                int f = hitchers[i];
                if (Dead(f) || Has[f] == 0) { Unlist(hitchers, ref nHitchers, f); continue; }
                i++;
                hostT[f] -= dt;
                double bl = W.BodyLength(f);
                if (hostT[f] <= 0.0 || !Alive(HostOf[f], hostId[f]))
                {
                    hostT[f] = 0.6;
                    int nh = Nearest(r.X[f], r.Y[f], bl * 8.0, Pick.HitchHost, f, bl, 0.0, 0.0);
                    HostOf[f] = nh; hostId[f] = nh >= 0 ? r.Id[nh] : 0u;
                }
                int h = HostOf[f];
                if (h < 0 || Caught(f)) continue;
                double hl = W.BodyLength(h), tx = r.X[h] - EcoMath.Sin(r.Ang[h]) * hl * 0.2, ty = r.Y[h] + EcoMath.Cos(r.Ang[h]) * hl * 0.2, k = EcoMath.Min(1.0, dt * 3.0);
                r.X[f] += (tx - r.X[f]) * k * 0.8; r.Y[f] += (ty - r.Y[f]) * k * 0.8; r.Vx[f] += (r.Vx[h] - r.Vx[f]) * k; r.Vy[f] += (r.Vy[h] - r.Vy[f]) * k; r.Z[f] += (r.Z[h] - r.Z[f]) * k * 0.5;
            }
        }

        // ---- by hand: heading, dash, depth; and a run with an end ----

        /// <summary>Send the one played by hand a way (x, y; nothing: let it go). keep: it keeps to its own business as well.</summary>
        public void Steer(double x, double y, bool keep = false)
        {
            int f = Mine; if (f < 0) return;
            double l = EcoMath.HypotJs(x, y);
            steerOn = l > 1e-4;
            if (steerOn) { steerX = x / l; steerY = y / l; steerKeep = keep; }
            WriteSteer();
        }

        internal void WriteSteer()
        {
            int f = Mine; if (f < 0) return;
            var r = W.R;
            if (steerOn) { r.Cf[f] = (r.Cf[f] & ~CreatureFlags.Keep) | CreatureFlags.Steer | (steerKeep ? CreatureFlags.Keep : 0u); r.SteerX[f] = steerX; r.SteerY[f] = steerY; }
            else if (steerOwned) { r.Cf[f] &= ~(CreatureFlags.Steer | CreatureFlags.Keep); r.SteerX[f] = 0.0; r.SteerY[f] = 0.0; }
            steerOwned = steerOn;
        }
        bool steerOwned;

        /// <summary>A burst on a cooldown that costs a little energy; three dashes shake a parasite off. False: still cooling, or held.</summary>
        public bool Dash()
        {
            int f = Mine;
            if (f < 0 || Has[f] == 0 || dashCool > 0.0 || Caught(f)) return false;
            var r = W.R;
            dashCool = Rules.DashCool; r.DashT[f] = Rules.DashDur; Energy[f] -= Rules.DashCost;
            if (steerOn) { double v = W.Config.Size * 1.6 * W.Config.Speed * 2.0; r.Vx[f] = steerX * v; r.Vy[f] = steerY * v; }
            if (Para[f] != 0) { ParaShake[f]++; if (ParaShake[f] >= Rules.ParaShake) Clear(f, 2); }
            return true;
        }
        /// <summary>Seconds until the next dash.</summary>
        public double DashCooling => dashCool > 0.0 ? dashCool : 0.0;

        /// <summary>Up (-1) or down (1) a quarter of its depth band.</summary>
        public void Depth(double dir)
        {
            int f = Mine; if (f < 0) return;
            W.R.ZPref[f] = EcoMath.Max(0.0, EcoMath.Min(1.0, EcoMath.Or(W.R.ZPref[f], 0.5) + dir * 0.25));
        }

        /// <summary>Send the one played by hand after one creature: true if it may eat it (then it drops what it was doing and goes).</summary>
        public bool Hunt(int o)
        {
            int f = Mine; var r = W.R;
            if (f < 0 || o < 0 || o == f || Dead(o)) return false;
            if (!MineEats(f, o)) return false;
            r.Target[f] = o; r.Full[f] = 0.0; r.Ignore[f] = -1; r.Cool[f] = 0.0; r.ChaseT[f] = 0.0;
            return true;
        }

        public void StartRun(int f)
        {
            RunState = RunPlay; RunT = 0.0; runF = f; runId = W.R.Id[f]; RunWhy = 0; RunMeals0 = Has[f] != 0 ? Meals[f] : 0;
            dashCool = 0.0;
            if (Has[f] != 0) { Energy[f] = Rules.EnergyCap * 0.8; Para[f] = 0; }
        }

        public void EndRun(byte state, int why)
        {
            if (RunState != RunPlay) return;
            RunState = state; RunWhy = why;
            bool there = Alive(runF, runId);
            if (runF >= 0 && W.R.Id[runF] == runId) { W.R.Cf[runF] &= ~(CreatureFlags.Steer | CreatureFlags.Keep); if (runF == mine) { steerOn = false; steerOwned = false; } }
            Note(state == RunWon ? DietEventKind.Won : DietEventKind.Lost, there ? runF : -1, 0, -1, why);
        }
    }
}
