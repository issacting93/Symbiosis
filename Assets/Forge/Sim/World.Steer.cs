// Steering. Ported from games/the-maw/engine/src/world.rs: `steer_all` (phSteer's loop in ecology-sim.js), `steer`
// (phSteer's body, from the neighbour pass to the solids, with the hunt), `neighbours` (its neighbour loop), `struggle`
// (stepStruggle), `hold` (stepHold), `spine` and `move_all` (phMoveEngine), operation for operation and in the same
// order. Keep the order of arithmetic when editing: the golden fixtures compare to the last digit.
//
// A bite may kill, free and frighten creatures while another is still steering, so nothing is cached across one:
// every number is read from the rows where it is used, as the engine reads it through its pointer.

using System;

namespace Forge.Sim
{
    public sealed partial class World : Fear.IAsk
    {
        // what `neighbours` finds for one creature (world.rs NB_*)
        double nbSx, nbSy, nbAx, nbAy, nbCx, nbCy, nbZs, nbN, nbAlX, nbAlY, nbAlN, nbAlC, nbCx2, nbCy2, nbN2;
        int nbLead;
        // what steering wants for the creature it has just steered (world.rs io[IO_FX ..])
        double ioFx, ioFy, ioCruise, ioThreat;
        bool ioDashing;
        int asking = -1;   // the slot of the creature now weighing its hunters

        /// <summary>Steer every creature in the list. A dead one is passed over, a held one struggles and one holding a catch holds it, and the rest steer; what each wants goes to its row for movement.</summary>
        void SteerAll()
        {
            var r = R; var beh = Beh.B;
            for (int i = 0; i < N; i++)
            {
                int s = Ord[i];
                r.On[s] = 0;
                byte sk = r.Skip[s];
                if ((sk & SkipBits.Dead) != 0) continue;
                if ((sk & SkipBits.Caught) != 0)
                {
                    if (!Struggle(i, s)) Host.Struggle(this, s);   // the cases the engine leaves to the host: the Maw's jaw, or a holder it does not hold
                    continue;
                }
                if (r.Holding[s] != -1)
                {
                    int h = Hold(s);
                    bool letsGo = h >= 0 ? h == 1 : Host.Hold(this, s);
                    if (!letsGo) continue;
                }
                int bid = tank.Personal ? r.Bid[s] : plainBid;   // the tank's "beh" off: every creature is a plain schooler
                if (bid < 0 || bid >= Beh.Count) continue;
                int b = bid * BehaviourTable.Stride;
                int sp = r.Species[s];
                uint cf = r.Cf[s];
                bool hunter = (cf & CreatureFlags.Hunter) != 0;
                double bl = tank.Size * r.Scale[s] * r.Depth[s] * Species.Length[sp];
                bool canBite = tank.Personal && (Species.HasPrey[sp] != 0 || hunter) && r.Full[s] <= 0.0 && (!EcoMath.Truthy(beh[b + BehaviourTable.SpinCatch]) || r.SpinT[s] > 0.0);
                double reach = hunter ? EcoMath.Max(bl * EcoMath.Or(beh[b + BehaviourTable.Catch], 0.3), tank.Size * 0.45) : bl * EcoMath.Or(beh[b + BehaviourTable.Catch], 0.3);
                double sp0 = EcoMath.Or(EcoMath.Hypot(r.Vx[s], r.Vy[s]), 1.0);
                bool biteAny = EcoMath.Truthy(beh[b + BehaviourTable.Graze]) || EcoMath.Truthy(beh[b + BehaviourTable.SpinCatch]) || beh[b + BehaviourTable.Dash] == 0.0 || r.DashT[s] > 0.0 || hunter;
                Steer(i, s, b, canBite, biteAny, (cf & CreatureFlags.Steer) != 0, (cf & CreatureFlags.Keep) != 0, hunter, (cf & CreatureFlags.Guest) != 0, reach, bl, sp0);
                r.WFx[s] = ioFx; r.WFy[s] = ioFy; r.WCruise[s] = ioCruise; r.WDash[s] = (byte)(ioDashing ? 1 : 0); r.WThreat[s] = ioThreat;
                r.On[s] = 1;
                // a hunter's dash is seen by those that steer after it
                int hk = r.Hk[s];
                if (hk >= 0 && hk < Fear.N && Fear.Hs[hk] == s) Fear.DashT[hk] = r.DashT[s];
            }
        }

        double BodyLen(int s) { return tank.Size * R.Scale[s] * R.Depth[s] * Species.Length[R.Species[s]]; }

        /// <summary>The spine of the creature in slot s follows its head, and trails in depth and roll (followChain, trail3D).</summary>
        void Spine(int s, double sp_)
        {
            var r = R; int sp = r.Species[s];
            double bodyLen = tank.Size * r.Scale[s] * r.Depth[s] * Species.Length[sp];
            double seg = bodyLen / (K - 1.0);
            double maxBend = tank.Flex * EcoMath.Deg * Species.Bend[sp] * 11.0 / (K - 1.0);
            Mover.FollowChain(r.Chain, s * K * 2, r.X[s], r.Y[s], r.Vx[s], r.Vy[s], seg, maxBend);
            Mover.Trail3D(r.Cz, r.Croll, s * K, r.Z[s], tank.Td, sp_, tank.Dt, seg, bodyLen, r.TurnS[s], tank.Bank, Species.Wing[sp]);
        }

        /// <summary>A held creature struggles in its holder's mouth (stepStruggle): every third of a second a chance to twist free, otherwise it is pulled to the mouth and shaken. False if it is a case the host keeps: no holder the engine holds, a holder that is dead, or the Maw's jaw.</summary>
        bool Struggle(int i, int s)
        {
            var r = R; double dt = tank.Dt;
            int hs = r.CaughtBy[s];
            if (hs < 0) return false;
            if ((r.Skip[hs] & SkipBits.Dead) != 0 || (r.Cf[hs] & CreatureFlags.Maw) != 0) return false;
            r.StruggleT[s] -= dt;
            double hbl = BodyLen(hs);
            r.TryT[s] = EcoMath.Or(r.TryT[s], 0.0) + dt;
            if (r.TryT[s] > 0.3)
            {
                r.TryT[s] = 0.0;
                double fresh = r.StruggleT[s] / r.StruggleT0[s];
                double size = EcoMath.Max(0.5, EcoMath.Min(1.5, BodyLen(s) / EcoMath.Max(1.0, hbl) * 1.2));
                if (Rng.Next() < 0.2 * r.Boldness[s] * size * (0.4 + 0.6 * fresh) * EcoMath.Or(r.EscMul[s], 1.0))
                {
                    if (!CatchEnd(s, true)) Host.CatchEnd(this, s, true);
                    return true;
                }
            }
            double mx = r.X[hs] + EcoMath.Cos(r.Ang[hs]) * hbl * 0.42, my = r.Y[hs] + EcoMath.Sin(r.Ang[hs]) * hbl * 0.42;
            double tire = EcoMath.Max(0.0, r.StruggleT[s] / r.StruggleT0[s]);
            double shakeA = hbl * 0.2 * EcoMath.Min(1.0, tire * 2.2);
            double seed = r.Seed[s];
            double sx = EcoMath.Sin((tank.SimT * 1000.0) * 0.001 * 33.0 + seed * 11.0) * shakeA;
            double sy = EcoMath.Cos((tank.SimT * 1000.0) * 0.001 * 29.0 + seed * 13.0) * shakeA;
            r.X[s] += (mx + sx - r.X[s]) * EcoMath.Min(1.0, dt * 10.0);
            r.Y[s] += (my + sy - r.Y[s]) * EcoMath.Min(1.0, dt * 10.0);
            r.Ang[s] = EcoMath.Atan2(my - r.Y[s], mx - r.X[s]) + EcoMath.Sin((tank.SimT * 1000.0) * 0.001 * 47.0 + seed * 7.0) * 2.4 * tire;
            r.Vx[s] = 0.0;
            r.Vy[s] = 0.0;
            r.Phase[s] += dt * 24.0 * (0.4 + 0.6 * tire);
            r.Alarm[s] = 1.0;
            r.Puff[s] = EcoMath.Min(1.0, EcoMath.Or(r.Puff[s], 0.0) + dt * 4.0);
            Spine(s, 0.0);
            if (r.Fade[s] < 1.0) r.Fade[s] = EcoMath.Min(1.0, r.Fade[s] + dt * 0.8);
            huntersDirty = true;
            if (r.StruggleT[s] <= 0.0)
            {
                if (!CatchEnd(s, false)) Host.CatchEnd(this, s, false);
            }
            return true;
        }

        /// <summary>A holder holds its catch (stepHold): it slows and sways. 1 if the catch is gone (it lets go and steers as usual), 0 if it holds on, -1 for a catch the engine does not hold (the host decides).</summary>
        int Hold(int s)
        {
            var r = R; double dt = tank.Dt;
            int o = r.Holding[s];
            if (o == -2) return -1;
            bool gone = o < 0 || (r.Skip[o] & SkipBits.Dead) != 0 || r.CaughtBy[o] != s;
            huntersDirty = true;
            if (gone)
            {
                r.Holding[s] = -1;
                return 1;
            }
            r.Vx[s] *= EcoMath.Max(0.0, 1.0 - dt * 6.0);
            r.Vy[s] *= EcoMath.Max(0.0, 1.0 - dt * 6.0);
            r.X[s] += r.Vx[s] * dt;
            r.Y[s] += r.Vy[s] * dt;
            r.Ang[s] += EcoMath.Sin((tank.SimT * 1000.0) * 0.001 * 17.0 + r.Seed[s] * 5.0) * dt * 0.8;
            r.Tuck[s] = EcoMath.Smooth(r.Tuck[s], 0.6, 6.0, dt);
            r.Alert[s] = EcoMath.Smooth(r.Alert[s], 1.0, 6.0, dt);
            double sp_ = EcoMath.Hypot(r.Vx[s], r.Vy[s]);
            Spine(s, sp_);
            if (r.Fade[s] < 1.0) r.Fade[s] = EcoMath.Min(1.0, r.Fade[s] + dt * 0.8);
            return 0;
        }

        /// <summary>Move every creature that steered this step (On), in place: the mover's flags are built here from what steering left in each row and its behaviour, as phMoveEngine builds them on the page.</summary>
        void MoveAll()
        {
            var r = R; var beh = Beh.B;
            var mt = new MoveTank { MaxSp = tank.MaxSp, MaxF = tank.MaxF, Personal = tank.Personal, Size = tank.Size, Speed = Config.Speed, Bank = tank.Bank, Flex = tank.Flex, Depth = tank.Td };
            for (int i = 0; i < N; i++)
            {
                int s = Ord[i];
                if (r.On[s] == 0 || (r.Skip[s] & SkipBits.Dead) != 0) continue;
                int bid = tank.Personal ? r.Bid[s] : plainBid;
                if (bid < 0 || bid >= Beh.Count) continue;
                int b = bid * BehaviourTable.Stride;
                int tg = r.Target[s];
                uint flags = (r.WDash[s] != 0 ? Mover.FDashing : 0u) | (tg >= 0 || tg == -2 ? Mover.FTarget : 0u) | (EcoMath.Truthy(beh[b + BehaviourTable.Puff]) ? Mover.FPuffs : 0u)
                    | (EcoMath.Truthy(beh[b + BehaviourTable.Chase]) && beh[b + BehaviourTable.Dash] != 0.0 ? Mover.FChaseDash : 0u) | (EcoMath.Truthy(beh[b + BehaviourTable.Cloak]) ? Mover.FCloaks : 0u) | (beh[b + BehaviourTable.Pulse] != 0.0 ? Mover.FPulses : 0u);
                Mover.MoveOne(r, Species, beh, b, s, flags, Solids, NSolids, tank.Dt, mt);
                r.On[s] = 0;
            }
        }

        /// <summary>Read the neighbours of the creature at place i (slot me) from the grid: the neighbour loop of phSteer. A neighbour within biting reach that is food is bitten (Bite), and what the bite changes is seen at once.</summary>
        void Neighbours(int i, int me, bool canBite, double reach, double biteTol, bool biteAny, double sepMul, bool train, double bl, double sp0)
        {
            var r = R; var g = Grid; var chain = r.Chain;
            // the columns, taken once: a bite changes what is in them, never which arrays they are
            double[] X = r.X, Y = r.Y, Z = r.Z, Vx = r.Vx, Vy = r.Vy, Scale = r.Scale, Depth = r.Depth, Alarm = r.Alarm, FleeX = r.FleeX, FleeY = r.FleeY;
            int[] spOf = r.Species, ord = Ord, order = g.Order; byte[] skip = r.Skip, pred = Species.Pred; double[] sepOf = Species.Sep, lenOf = Species.Length;
            double R_ = tank.R, bodyPx = tank.BodyPx, dz = tank.Dz, size = tank.Size; bool personal = tank.Personal;
            double cell = g.Cell;
            long gx = (long)Math.Floor(X[me] / cell), gy = (long)Math.Floor(Y[me] / cell);
            double sx = 0, sy = 0, ax = 0, ay = 0, cx = 0, cy = 0, zs = 0, n = 0;
            double alX = 0, alY = 0, alN = 0, alC = 0, cx2 = 0, cy2 = 0, n2 = 0;
            int lead = -1; double leadD = 1e9;
            const int mid = (K >> 1) * 2;
            int spMe = spOf[me];
            double sepMe = sepOf[spMe]; bool predMe = pred[spMe] != 0;
            for (int ox = -1; ox <= 1; ox++)
            {
                for (int oy = -1; oy <= 1; oy++)
                {
                    int q0, q1;
                    if (!g.At(gx + ox, gy + oy, out q0, out q1)) continue;
                    for (int q = q0; q < q1; q++)
                    {
                        int j = order[q];
                        if (j == i || j >= gridN) continue;
                        int o = ord[j];
                        if (skip[o] != 0) continue;
                        double fx = X[me], fy = Y[me], fz = Z[me];
                        double dx = X[o] - fx, dy = Y[o] - fy;
                        double d2 = dx * dx + dy * dy;
                        if (d2 > R_ * R_ || d2 < 1e-6) continue;
                        if (canBite && d2 < reach * reach && Math.Abs(Z[o] - fz) * dz < biteTol && (biteAny || d2 < reach * reach * 0.36) && Edible(me, o))
                        {
                            biteAny = Bite(me, o, j);
                            continue;
                        }
                        double d = Math.Sqrt(d2);
                        double zNear = EcoMath.Max(0.0, 1.0 - Math.Abs(Z[o] - fz) * 4.0 * dz);
                        if (zNear <= 0.0) continue;
                        int spO = spOf[o];
                        // how much room the two keep: each one's scale times depth times its species' separation
                        double sep = bodyPx * 0.6 * (Scale[me] * Depth[me] * sepMe + Scale[o] * Depth[o] * sepOf[spO]) * sepMul;
                        double mx = (double)chain[o * K * 2 + mid] - fx, my = (double)chain[o * K * 2 + mid + 1] - fy;
                        double dm = EcoMath.Or(EcoMath.Hypot(mx, my), 1.0);
                        if (d < sep)
                        {
                            double k = (1.0 - d / sep) * zNear;
                            sx -= dx / d * k * k * 2.0 + dx / d * k;
                            sy -= dy / d * k * k * 2.0 + dy / d * k;
                        }
                        if (dm < sep * 0.8)
                        {
                            double k = (1.0 - dm / (sep * 0.8)) * zNear;
                            sx -= mx / dm * k;
                            sy -= my / dm * k;
                        }
                        double fvx = Vx[me], fvy = Vy[me];
                        if ((dx * fvx + dy * fvy) < -0.5 * d * sp0) continue;   // behind it: not seen
                        bool same = spO == spOf[me];
                        if (personal && !same && !predMe && pred[spO] == 0 && size * Scale[o] * Depth[o] * lenOf[spO] > bl * 1.3)
                        {
                            cx2 += X[o]; cy2 += Y[o]; n2 += 1.0;
                        }
                        if (!same) continue;
                        ax += Vx[o]; ay += Vy[o]; cx += X[o]; cy += Y[o]; zs += Z[o];
                        n += 1.0;
                        alC += 1.0;
                        double alarm = Alarm[o];
                        if (alarm > 0.05)
                        {
                            alX += FleeX[o] * alarm;
                            alY += FleeY[o] * alarm;
                            alN += alarm;
                        }
                        if (train && (dx * fvx + dy * fvy) > 0.3 * d * sp0 && d < leadD)
                        {
                            lead = j;
                            leadD = d;
                        }
                    }
                }
            }
            nbSx = sx; nbSy = sy; nbAx = ax; nbAy = ay; nbCx = cx; nbCy = cy; nbZs = zs; nbN = n;
            nbAlX = alX; nbAlY = alY; nbAlN = alN; nbAlC = alC; nbCx2 = cx2; nbCy2 = cy2; nbN2 = n2; nbLead = lead;
        }

        // ---- what the notes cannot say of a hunter (Fear.IAsk): the rules' answer from the rows, else the host's ----
        bool Fear.IAsk.Fears(int k)
        {
            int hs = Fear.Hs[k];
            if (hs >= 0)
            {
                Answer a = Eat.Fears(eat, asking, hs);
                if (a != Answer.AskHost) return a == Answer.Yes;
            }
            return Host.Fears(this, asking, hs);
        }
        bool Fear.IAsk.Mimics(int k) { return Host.Mimics(this, asking, Fear.Hs[k]); }

        /// <summary>Is the creature in slot o food for the one in slot f: the rules' answer from the rows (Eat.Edible), or the host's.</summary>
        public bool Edible(int f, int o)
        {
            Answer a = Eat.Edible(eat, f, o);
            return a != Answer.AskHost ? a == Answer.Yes : Host.Edible(this, f, o);
        }

        /// <summary>Steer the creature at place i (slot s, behaviour row b): phSteer's body. What it wants (the force, cruise, whether it dashes, the threat) goes to ioFx, ioFy, ioCruise, ioDashing, ioThreat.</summary>
        void Steer(int i, int s, int b, bool canBite, bool biteAny0, bool steered, bool steerKeep, bool hunterMe, bool guest, double reach, double bl, double sp0)
        {
            var r = R; var beh = Beh.B; var t = tank;
            int sp = r.Species[s];
            double maxSp = t.MaxSp, maxF = t.MaxF, dt = t.Dt;

            // the neighbours (a bite among them changes the rows at once)
            Neighbours(i, s, canBite, reach, beh[b + BehaviourTable.Amphi] != 0.0 ? 0.45 : 0.25, biteAny0, beh[b + BehaviourTable.SepMul], EcoMath.Truthy(beh[b + BehaviourTable.Train]), bl, sp0);
            double sx = nbSx, sy = nbSy, ax = nbAx, ay = nbAy, cx = nbCx, cy = nbCy, zs = nbZs, n = nbN;
            double alX = nbAlX, alY = nbAlY, alN = nbAlN, alC = nbAlC, cx2 = nbCx2, cy2 = nbCy2, n2 = nbN2; int lead = nbLead;

            double fx = 0.0, fy = 0.0;
            double school = beh[b + BehaviourTable.School];
            if (EcoMath.Truthy(n) && school > 0.0)
            {
                double sp_ = EcoMath.Or(EcoMath.Hypot(ax, ay), 1.0);
                fx += (ax / sp_ * maxSp - r.Vx[s]) * t.Align * 1.2 * school;
                fy += (ay / sp_ * maxSp - r.Vy[s]) * t.Align * 1.2 * school;
                double tx = cx / n - r.X[s], ty = cy / n - r.Y[s];
                double td = EcoMath.Or(EcoMath.Hypot(tx, ty), 1.0);
                double huddle = 1.0 + 2.0 * r.Alarm[s];
                fx += (tx / td * maxSp - r.Vx[s]) * t.Coh * 0.6 * school * huddle;
                fy += (ty / td * maxSp - r.Vy[s]) * t.Coh * 0.6 * school * huddle;
            }
            if (EcoMath.Truthy(n2))
            {
                double tx2 = cx2 / n2 - r.X[s], ty2 = cy2 / n2 - r.Y[s];
                double td2 = EcoMath.Or(EcoMath.Hypot(tx2, ty2), 1.0);
                fx += (tx2 / td2 * maxSp - r.Vx[s]) * 0.18;
                fy += (ty2 / td2 * maxSp - r.Vy[s]) * 0.18;
            }
            fx += sx * maxSp * t.Sep * 4.0;
            fy += sy * maxSp * t.Sep * 4.0;
            if (steered)
            {
                double k = steerKeep ? 1.2 : 3.5;
                fx += (r.SteerX[s] * maxSp * 1.4 - r.Vx[s]) * k;
                fy += (r.SteerY[s] * maxSp * 1.4 - r.Vy[s]) * k;
            }
            if (lead >= 0)
            {
                int lc = Ord[lead] * K * 2;
                double tx = (double)r.Chain[lc + (K - 1) * 2] - r.X[s], ty = (double)r.Chain[lc + (K - 1) * 2 + 1] - r.Y[s];
                double td = EcoMath.Or(EcoMath.Hypot(tx, ty), 1.0);
                fx += (tx / td * maxSp - r.Vx[s]) * beh[b + BehaviourTable.Train];
                fy += (ty / td * maxSp - r.Vy[s]) * beh[b + BehaviourTable.Train];
            }

            double cruise = 1.0;
            bool dashing = r.DashT[s] > 0.0;
            double threat = 0.0;
            double flX = 0.0, flY = 0.0;
            bool hasTarget; double tgX = 0, tgY = 0, tgZ = 0;
            double amphi = beh[b + BehaviourTable.Amphi];
            if (t.Personal)
            {
                if (Species.Preds[sp] != 0 || t.HostFears)
                {
                    if (huntersDirty) NoteHunters();
                    var prey = new Fear.Prey { X = r.X[s], Y = r.Y[s], Sp = sp, Bl = bl, Lured = beh[b + BehaviourTable.Lured], HeadDown = amphi == 1.0 && r.Ground[s] > 0.5, R = t.R, MaxF = maxF, HostFears = t.HostFears };
                    asking = s;
                    Fear.Weigh(prey, fx, fy, Species.Predators, Species.Count, this);
                    fx = Fear.Fx; fy = Fear.Fy; threat = Fear.Threat; flX = Fear.FlX; flY = Fear.FlY;
                }
                double fl = EcoMath.Hypot(flX, flY);
                if (fl > 0.0)
                {
                    r.FleeX[s] = flX / fl;
                    r.FleeY[s] = flY / fl;
                }
                r.Alarm[s] = EcoMath.Max(threat, r.Alarm[s] * EcoMath.Max(0.0, 1.0 - dt * 1.5));
                double contagion = beh[b + BehaviourTable.Contagion];
                if (EcoMath.Truthy(contagion) && alN > 0.0)
                {
                    double avg = alN / EcoMath.Max(1.0, alC);
                    double k = EcoMath.Min(1.0, avg * 1.5) * contagion;
                    double ll = EcoMath.Or(EcoMath.Hypot(alX, alY), 1.0);
                    fx += alX / ll * maxF * 1.6 * k;
                    fy += alY / ll * maxF * 1.6 * k;
                    r.Alarm[s] = EcoMath.Max(r.Alarm[s], avg * 0.6);
                    if (fl == 0.0)
                    {
                        r.FleeX[s] = alX / ll;
                        r.FleeY[s] = alY / ll;
                    }
                }
                double flee = beh[b + BehaviourTable.Flee];
                if (flee == 1.0 && threat > 0.45 * r.Boldness[s] && r.Cool[s] <= 0.0 && r.DashT[s] <= 0.0)
                {
                    r.DashT[s] = 0.6;
                    r.DashAng[s] = EcoMath.Atan2(r.FleeY[s], r.FleeX[s]);
                    r.Cool[s] = 2.5;
                }
                if (flee == 2.0 && threat > 0.25 * r.Boldness[s] && r.DashT[s] <= 0.0 && r.Cool[s] <= 0.0)
                {
                    r.DashT[s] = 0.3;
                    double a = EcoMath.Atan2(r.FleeY[s], r.FleeX[s]);
                    r.DashAng[s] = a + Rand(-1.1, 1.1);
                    r.Cool[s] = 0.6;
                }
                if (flee == 3.0 && threat > 0.2 * r.Boldness[s]) r.Hide[s] = 1.0;
                else r.Hide[s] = EcoMath.Max(0.0, EcoMath.Or(r.Hide[s], 0.0) - dt);
                if (r.Full[s] > 0.0)
                {
                    r.Full[s] = r.Full[s] - dt;
                    cruise *= 0.7;
                }
                r.Gulp[s] = EcoMath.Max(0.0, r.Gulp[s] - dt * 1.5);
                // being drawn into a spinner's whirl
                for (int q = 0; q < nSpin; q++)
                {
                    int j = spin[q];
                    if (j == s || r.Species[j] == sp) continue;
                    double dx = r.X[j] - r.X[s], dy = r.Y[j] - r.Y[s];
                    double d = EcoMath.Or(EcoMath.Hypot(dx, dy), 1.0);
                    double jl = Species.Length[r.Species[j]];
                    double rr = t.Size * r.Scale[j] * r.Depth[j] * jl * 2.2;
                    if (d < rr)
                    {
                        double k = 1.0 - d / rr;
                        fx += (dx / d * 0.6 - dy / d) * maxF * 1.4 * k;
                        fy += (dy / d * 0.6 + dx / d) * maxF * 1.4 * k;
                    }
                }
                if (HasLurers) Host.Lurers(this, s, ref fx, ref fy);
                if (EcoMath.Truthy(beh[b + BehaviourTable.Puff]) && t.PtrOn && EcoMath.Hypot(t.PtrX - r.X[s], t.PtrY - r.Y[s]) < t.BodyPx * 3.5) threat = EcoMath.Max(threat, 0.8);
                // the hunt (steerHunt in ecology-sim.js); only whether a creature is food is asked
                bool graze = EcoMath.Truthy(beh[b + BehaviourTable.Graze]);
                if ((Species.HasPrey[sp] != 0 || hunterMe) && r.Full[s] <= 0.0 && !graze && !EcoMath.Truthy(beh[b + BehaviourTable.SpinCatch]) || (graze && r.Full[s] <= 0.0 && EcoMath.Truthy(beh[b + BehaviourTable.Chase])))
                {
                    double sight = EcoMath.Or(beh[b + BehaviourTable.Sight], 5.0) * bl * WorldScale * r.SightMul[s];
                    bool amH = amphi != 0.0;
                    double zTol = amH ? 0.7 : 0.35;
                    if (r.IgnoreT[s] > 0.0)
                    {
                        r.IgnoreT[s] = r.IgnoreT[s] - dt;
                        if (r.IgnoreT[s] <= 0.0) r.Ignore[s] = -1;
                    }
                    int tg = r.Target[s];
                    if (tg >= 0 || tg == -2)
                    {
                        bool gone = tg == -2 || r.Skip[tg] != 0;
                        if (gone)
                        {
                            r.Target[s] = -1;
                            r.LsT[s] = double.NaN;
                        }
                    }
                    if (steered && !steerKeep)
                    {
                        r.Target[s] = -1;   // steered by hand: it goes where it is sent, and bites what it meets
                        r.LsT[s] = double.NaN;
                    }
                    bool tracks = amH || EcoMath.Truthy(beh[b + BehaviourTable.GiveUp]);
                    if (r.Target[s] >= 0 && EcoMath.Hypot(r.X[r.Target[s]] - r.X[s], r.Y[r.Target[s]] - r.Y[s]) > sight * 1.3)
                    {
                        if (tracks)
                        {
                            r.LsX[s] = r.X[r.Target[s]];
                            r.LsY[s] = r.Y[r.Target[s]];
                            r.LsT[s] = 4.0;
                        }
                        r.Target[s] = -1;
                    }
                    if (r.Target[s] >= 0 && tracks)
                    {
                        double dT = EcoMath.Hypot(r.X[r.Target[s]] - r.X[s], r.Y[r.Target[s]] - r.Y[s]);
                        if (!(r.BestD[s] < dT * 1.1))
                        {
                            r.BestD[s] = dT;
                            r.ChaseT[s] = 0.0;
                        }
                        else r.ChaseT[s] = r.ChaseT[s] + dt;
                        if (r.ChaseT[s] > EcoMath.Or(beh[b + BehaviourTable.GiveUp], 8.0))
                        {
                            r.Ignore[s] = r.Target[s];
                            r.IgnoreT[s] = 8.0;
                            r.Target[s] = -1;
                            r.LsT[s] = double.NaN;
                            r.Cool[s] = EcoMath.Max(r.Cool[s], 3.0);
                            Tally[sp * 4 + TallyGaveUp]++;
                        }
                    }
                    else r.BestD[s] = double.PositiveInfinity;
                    if (!(r.Target[s] >= 0) && !steered)
                    {
                        // the nearest it could eat, within sight: the grid's rings outward, as gridNearestFish does
                        double x = r.X[s], y = r.Y[s];
                        var g = Grid;
                        double cell = g.Cell;
                        long rings = (long)EcoMath.Max(1.0, Math.Ceiling(sight / cell));
                        long gx0 = (long)Math.Floor(x / cell), gy0 = (long)Math.Floor(y / cell);
                        // no ring reaches past the grid: the cells beyond it are empty (the engine walks them and finds nothing)
                        long oyLo = Math.Max(-rings, g.Gy0 - gy0), oyHi = Math.Min(rings, g.Gy0 + g.Rows - 1 - gy0);
                        long oxLo = Math.Max(-rings, g.Gx0 - gx0), oxHi = Math.Min(rings, g.Gx0 + g.Cols - 1 - gx0);
                        int best = -1; double bd = sight;
                        int ignore = r.Ignore[s];
                        for (long oy = oyLo; oy <= oyHi; oy++)
                        {
                            for (long ox = oxLo; ox <= oxHi; ox++)
                            {
                                int q0, q1;
                                if (!g.At(gx0 + ox, gy0 + oy, out q0, out q1)) continue;
                                for (int q = q0; q < q1; q++)
                                {
                                    int j = g.Order[q];
                                    int os = Ord[j];
                                    // nearer than the best so far first: whether it is food is asked last, and only of those that would win
                                    double d = EcoMath.Hypot(r.X[os] - x, r.Y[os] - y);
                                    if (!(d < bd) || (r.Skip[os] & SkipBits.Caught) != 0 || os == ignore || !(Math.Abs(r.Z[os] - r.Z[s]) * t.Dz <= zTol)) continue;
                                    bool reachable = !amH || amphi != 2.0 || r.Ground[os] > 0.5 || EcoMath.Hypot(r.Vx[os], r.Vy[os]) < maxSp * 2.0 || EcoMath.Hypot(r.X[os] - r.X[s], r.Y[os] - r.Y[s]) < 4.0 * bl;
                                    if (!reachable || !Edible(s, os)) continue;
                                    bd = d;
                                    best = os;
                                }
                            }
                        }
                        r.Target[s] = best;
                        r.StalkT[s] = 0.0;
                        if (best >= 0)
                        {
                            r.ChaseT[s] = 0.0;
                            r.LsT[s] = double.NaN;
                        }
                    }
                    if (!(r.Target[s] >= 0) && !double.IsNaN(r.LsT[s]))
                    {
                        double dx = r.LsX[s] - r.X[s], dy = r.LsY[s] - r.Y[s];
                        double d = EcoMath.Or(EcoMath.Hypot(dx, dy), 1.0);
                        r.LsT[s] = r.LsT[s] - dt;
                        fx += (dx / d * maxSp * 0.8 - r.Vx[s]) * 0.6;
                        fy += (dy / d * maxSp * 0.8 - r.Vy[s]) * 0.6;
                        if (d < bl * 0.6 || r.LsT[s] <= 0.0) r.LsT[s] = double.NaN;
                    }
                    if (r.Target[s] >= 0)
                    {
                        int T = r.Target[s];
                        double px = r.X[T] + r.Vx[T] * 0.3, py = r.Y[T] + r.Vy[T] * 0.3;
                        double dx = px - r.X[s], dy = py - r.Y[s];
                        double d = EcoMath.Or(EcoMath.Hypot(dx, dy), 1.0);
                        double chase = beh[b + BehaviourTable.Chase];
                        if (EcoMath.Truthy(chase))
                        {
                            fx += (dx / d * maxSp - r.Vx[s]) * chase;
                            fy += (dy / d * maxSp - r.Vy[s]) * chase;
                        }
                        double stalk = beh[b + BehaviourTable.Stalk];
                        if (EcoMath.Truthy(stalk))
                        {
                            double want = stalk * bl;
                            double k = EcoMath.Max(-1.0, EcoMath.Min(1.0, (d - want) / want));
                            fx += (dx / d * maxSp * 0.6 * k + r.Vx[T] - r.Vx[s]) * 1.2;
                            fy += (dy / d * maxSp * 0.6 * k + r.Vy[T] - r.Vy[s]) * 1.2;
                            if (Math.Abs(d - want) < want * 0.5) r.StalkT[s] = r.StalkT[s] + dt;
                            cruise = 0.6;
                        }
                        if (EcoMath.Truthy(beh[b + BehaviourTable.Lure]) && !dashing) cruise = 0.15;
                        double wait = beh[b + BehaviourTable.DashWait];
                        bool ready = beh[b + BehaviourTable.Dash] == 2.0 && r.DashT[s] <= 0.0 && r.Cool[s] <= 0.0 && d < beh[b + BehaviourTable.DashRange] * bl * (amphi != 0.0 && r.Ground[s] < 0.5 ? 1.6 : 1.0) && (!EcoMath.Truthy(wait) || r.StalkT[s] > wait);
                        if (ready)
                        {
                            r.DashT[s] = beh[b + BehaviourTable.DashDur];
                            r.DashAng[s] = EcoMath.Atan2(dy, dx);
                            r.StalkT[s] = 0.0;
                        }
                    }
                }
                hasTarget = ReadTarget(s, out tgX, out tgY, out tgZ);
                if (beh[b + BehaviourTable.Dash] == 1.0)
                {
                    r.NextDash[s] = r.NextDash[s] - dt;
                    if (r.NextDash[s] <= 0.0)
                    {
                        r.DashT[s] = beh[b + BehaviourTable.DashDur];
                        r.DashAng[s] = r.Ang[s];
                        double e0 = beh[b + BehaviourTable.DashE0], e1 = beh[b + BehaviourTable.DashE1];
                        r.NextDash[s] = Rand(e0, e1);
                    }
                }
                if (EcoMath.Truthy(beh[b + BehaviourTable.Puff])) cruise *= 1.0 - 0.8 * r.Puff[s];
                // walk or swim
                if (amphi != 0.0)
                {
                    bool scared = threat > 0.3 || r.Alarm[s] > 0.5;
                    double want;
                    if (amphi == 2.0)
                    {
                        bool offFloor = hasTarget && (1.0 - tgZ) * t.Dz > 0.12;
                        double fleeB = beh[b + BehaviourTable.Flee];
                        double wv = !(scared && fleeB != 4.0) && !(dashing && (offFloor || !hasTarget)) && !(scared && fleeB == 4.0 && threat > 0.6) ? 1.0 : 0.0;
                        if (hasTarget)
                        {
                            if (EcoMath.Hypot(tgX - r.X[s], tgY - r.Y[s]) < (offFloor ? 5.0 : 4.0) * bl) wv = 0.0;
                        }
                        want = wv;
                    }
                    else
                    {
                        r.SettleT[s] = r.SettleT[s] - dt;
                        if (r.SettleT[s] <= 0.0)
                        {
                            r.GroundGoal[s] = EcoMath.Truthy(r.GroundGoal[s]) ? 0.0 : 1.0;
                            double a, c;
                            if (EcoMath.Truthy(r.GroundGoal[s])) { a = beh[b + BehaviourTable.Settle0]; c = beh[b + BehaviourTable.Settle1]; }
                            else { a = beh[b + BehaviourTable.Rise0]; c = beh[b + BehaviourTable.Rise1]; }
                            r.SettleT[s] = Rand(a, c);
                        }
                        want = scared || hasTarget ? 0.0 : EcoMath.Truthy(r.GroundGoal[s]) ? 1.0 : 0.0;
                    }
                    double gr = r.Ground[s];
                    r.Ground[s] = EcoMath.Smooth(gr, want, want > gr ? 0.9 : 3.5, dt);
                    if (r.Ground[s] > 0.5 && !dashing) cruise *= 0.55;
                    else if (hasTarget && amphi == 2.0) cruise *= 2.0;
                }
                double light = beh[b + BehaviourTable.Light];
                if (EcoMath.Truthy(light) && t.PtrOn)
                {
                    double dx = t.PtrX - r.X[s], dy = t.PtrY - r.Y[s];
                    double d = EcoMath.Or(EcoMath.Hypot(dx, dy), 1.0);
                    fx += (dx / d * maxSp - r.Vx[s]) * light * EcoMath.Min(1.0, d / (bl * 0.6));
                    fy += (dy / d * maxSp - r.Vy[s]) * light * EcoMath.Min(1.0, d / (bl * 0.6));
                }
                double stopgo = beh[b + BehaviourTable.StopGo];
                if (EcoMath.Truthy(stopgo) && !dashing && !(amphi != 0.0 && r.Ground[s] < 0.5))
                    cruise *= EcoMath.Sin((t.SimT * 1000.0) * 0.001 * stopgo * 2.0 + r.Seed[s]) > 0.15 ? 1.0 : 0.06;
                if (Species.Hosts[sp] != 0) Host.Ride(this, s, ref fx, ref fy);
                if (beh[b + BehaviourTable.Pulse] != 0.0)
                {
                    r.PulseT[s] = r.PulseT[s] + dt;
                    double pz = EcoMath.Pow(EcoMath.Max(0.0, EcoMath.Sin(r.PulseT[s] * 2.0 * Math.PI / beh[b + BehaviourTable.PulsePeriod])), 4.0);
                    fx += EcoMath.Cos(r.Ang[s]) * maxF * beh[b + BehaviourTable.PulseGain] * pz;
                    fy += EcoMath.Sin(r.Ang[s]) * maxF * beh[b + BehaviourTable.PulseGain] * pz;
                    r.Vx[s] = r.Vx[s] * (1.0 - EcoMath.Min(0.5, dt * 1.4));
                    r.Vy[s] = r.Vy[s] * (1.0 - EcoMath.Min(0.5, dt * 1.4));
                    r.TuckGoal[s] = pz;
                }
                if (beh[b + BehaviourTable.Spin] != 0.0)
                {
                    r.NextSpin[s] = r.NextSpin[s] - dt;
                    if (r.NextSpin[s] <= 0.0 && r.SpinT[s] <= 0.0)
                    {
                        r.SpinT[s] = beh[b + BehaviourTable.SpinDur];
                        double e0 = beh[b + BehaviourTable.SpinE0], e1 = beh[b + BehaviourTable.SpinE1];
                        r.NextSpin[s] = Rand(e0, e1);
                    }
                    if (r.SpinT[s] > 0.0)
                    {
                        r.SpinT[s] = r.SpinT[s] - dt;
                        fx += -r.Vy[s] * 14.0;
                        fy += r.Vx[s] * 14.0;
                    }
                }
                if (r.DashT[s] > 0.0)
                {
                    r.DashT[s] = r.DashT[s] - dt;
                    dashing = true;
                    double a = double.IsNaN(r.DashAng[s]) ? r.Ang[s] : r.DashAng[s];
                    fx += EcoMath.Cos(a) * maxF * 2.5;
                    fy += EcoMath.Sin(a) * maxF * 2.5;
                    if (r.DashT[s] <= 0.0 && beh[b + BehaviourTable.Dash] == 2.0) r.Cool[s] = beh[b + BehaviourTable.DashCool];
                }
                else r.Cool[s] = r.Cool[s] - dt;
            }
            else hasTarget = ReadTarget(s, out tgX, out tgY, out tgZ);

            // the flow of the tank, and the depth it wants
            if (t.FlowVortex)
            {
                double rmax = EcoMath.Min(t.W, t.H) * 0.46 * t.VRadius;
                double dx = r.X[s] - t.Vx0, dy = r.Y[s] - t.Vy0;
                double rad = EcoMath.Or(EcoMath.Hypot(dx, dy), 1.0);
                double ring = r.Ring[s];
                double rp = rmax * (0.12 + 0.88 * ring);
                double tx = -dy / rad, ty = dx / rad;
                double tang = maxSp * (1.25 - 0.45 * ring) * EcoMath.Max(0.3, cruise);
                double radial = EcoMath.Max(-1.0, EcoMath.Min(1.0, (rp - rad) / (rp * 0.5))) * maxSp * 0.9;
                double dvx = tx * tang + dx / rad * radial, dvy = ty * tang + dy / rad * radial;
                double wv = t.Swirl * 1.6 * beh[b + BehaviourTable.Vortex] * (dashing ? 0.2 : 1.0);
                fx += (dvx - r.Vx[s]) * wv;
                fy += (dvy - r.Vy[s]) * wv;
                r.ZGoal[s] = 0.75 * (1.0 - EcoMath.Min(1.0, rad / rmax)) + 0.35 * r.ZPref[s];
                if (t.Personal) r.ZGoal[s] = r.ZGoal[s] * 0.4 + (beh[b + BehaviourTable.Z0] + (beh[b + BehaviourTable.Z1] - beh[b + BehaviourTable.Z0]) * r.ZPref[s]) * 0.6;
            }
            else r.ZGoal[s] = beh[b + BehaviourTable.Z0] + (beh[b + BehaviourTable.Z1] - beh[b + BehaviourTable.Z0]) * r.ZPref[s] + 0.12 * EcoMath.Sin((t.SimT * 1000.0) * 0.0001 + r.Seed[s]);
            if (EcoMath.Truthy(n) && school > 0.0) r.ZGoal[s] = r.ZGoal[s] * 0.7 + (zs / n) * 0.3;
            if (hasTarget) r.ZGoal[s] = r.ZGoal[s] * 0.5 + tgZ * 0.5;
            if (t.Personal && !double.IsNaN(r.ZGoalHost[s])) r.ZGoal[s] = r.ZGoalHost[s];
            if (t.Personal && EcoMath.Truthy(beh[b + BehaviourTable.Dive])) r.ZGoal[s] = r.ZGoal[s] + 0.4 * r.Alarm[s];
            if (r.Ground[s] > 0.0) r.ZGoal[s] = r.ZGoal[s] * (1.0 - r.Ground[s]) + 0.97 * r.Ground[s];
            if (EcoMath.Truthy(t.Lowland) && !guest && r.ZPref[s] < t.Lowland) r.ZGoal[s] = 0.945 + 0.02 * EcoMath.Sin((t.SimT * 1000.0) * 0.0002 + r.Seed[s]);
            bool swimHunt = t.Personal && amphi != 0.0 && hasTarget && r.Ground[s] < 0.5;
            bool hunting = hunterMe && hasTarget;
            if (swimHunt || hunting)
            {
                if (hasTarget) r.ZGoal[s] = tgZ;
            }
            double rate = r.Ground[s] > 0.5 || swimHunt || hunting ? 1.4 : 0.4;
            r.Z[s] = r.Z[s] + (EcoMath.Min(1.0, EcoMath.Max(0.0, r.ZGoal[s])) - r.Z[s]) * EcoMath.Min(1.0, dt * rate);
            if (r.Depth[s] != 1.0) huntersDirty = true;
            r.Depth[s] = 1.0;
            double wr = EcoMath.Or(beh[b + BehaviourTable.WanderRate], 2.0);
            double dw = Rand(-1.0, 1.0) * dt * wr * r.WanderMul[s];
            r.WanderA[s] = r.WanderA[s] + dw;
            fx += EcoMath.Cos(r.WanderA[s]) * maxSp * beh[b + BehaviourTable.Wander];
            fy += EcoMath.Sin(r.WanderA[s]) * maxSp * beh[b + BehaviourTable.Wander];
            // the tank's edges
            {
                double x = r.X[s], y = r.Y[s], m = t.Margin;
                if (x < m) fx += (m - x) / m * maxF;
                else if (x > t.W - m) fx -= (x - (t.W - m)) / m * maxF;
                if (y < m) fy += (m - y) / m * maxF;
                else if (y > t.H - m) fy -= (y - (t.H - m)) / m * maxF;
            }
            // local whirlpools
            for (int v = 0; v < NVortices; v++)
            {
                int vv = v * VortexStride;
                double vdx = r.X[s] - Vortices[vv], vdy = r.Y[s] - Vortices[vv + 1];
                double vr = EcoMath.Or(EcoMath.Hypot(vdx, vdy), 1.0);
                double radius = Vortices[vv + 2];
                if (vr > radius || (Vortices[vv + 4] != 0.0 && VortexSpecies[v * Species.Count + sp] == 0)) continue;
                double fall = 1.0 - vr / radius;
                double vtx = -vdy / vr, vty = vdx / vr;
                double orbitR = radius * 0.45;
                double radial = EcoMath.Max(-1.0, EcoMath.Min(1.0, (orbitR - vr) / (orbitR * 0.6))) * maxSp * 0.5 * fall;
                double tang = maxSp * Vortices[vv + 3] * fall;
                fx += vtx * tang + vdx / vr * radial;
                fy += vty * tang + vdy / vr * radial;
            }
            // the pointer
            if (t.PtrOn)
            {
                double dx = t.PtrX - r.X[s], dy = t.PtrY - r.Y[s];
                double d = EcoMath.Or(EcoMath.Hypot(dx, dy), 1.0);
                double rp = t.BodyPx * 3.0;
                if (d < rp)
                {
                    double k = (1.0 - d / rp) * (1.0 - 0.8 * r.Z[s] * t.Dz);
                    if (t.PtrScatter && !(t.Personal && EcoMath.Truthy(beh[b + BehaviourTable.Light])))
                    {
                        fx -= dx / d * maxF * 3.0 * k;
                        fy -= dy / d * maxF * 3.0 * k;
                    }
                    else
                    {
                        fx += dx / d * maxF * 0.8 * k;
                        fy += dy / d * maxF * 0.8 * k;
                    }
                }
            }
            // solid things: below a solid's top, turn away from it and slide along it
            for (int q = 0; q < NSolids; q++)
            {
                int so = q * Mover.Solid;
                if (r.Z[s] < Solids[so + 8] - 0.04) continue;
                double d, nx, ny;
                Mover.SolidNear(Solids, so, r.X[s], r.Y[s], out d, out nx, out ny);
                double look = t.BodyPx * 2.6;
                double gap = d - Solids[so + 7];
                if (gap > look) continue;
                double k = 1.0 - EcoMath.Max(0.0, gap) / look;
                double tx = -ny, ty = nx;
                double side = (r.Vx[s] * tx + r.Vy[s] * ty) >= 0.0 ? 1.0 : -1.0;
                fx += (nx * 2.4 + tx * side * 1.2) * maxF * k * k;
                fy += (ny * 2.4 + ty * side * 1.2) * maxF * k * k;
            }
            ioFx = fx; ioFy = fy; ioCruise = cruise; ioDashing = dashing; ioThreat = threat;
        }

        // where its target is: from the rows, or (for something the engine does not hold) asked of the host
        bool ReadTarget(int s, out double x, out double y, out double z)
        {
            int tg = R.Target[s];
            if (tg >= 0) { x = R.X[tg]; y = R.Y[tg]; z = R.Z[tg]; return true; }
            if (tg == -2) return Host.Target(this, s, out x, out y, out z);
            x = y = z = 0.0;
            return false;
        }
    }
}
