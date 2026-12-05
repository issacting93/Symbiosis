// Forge.Combat.Logic: guests in a Forge.Sim World — the combat page's enter, place and leave, by direct row writes between steps.
// See Guest.cs for the rule. Nothing here runs mid-step, so nothing needs the IHost seam: the tank's host stays whoever it was
// (the player's hand).
using System;
using System.Collections.Generic;
using Forge.Sim;

namespace Forge.Combat
{
    public sealed class WorldStage : ICombatStage
    {
        public readonly World World;
        readonly Dictionary<string, int> species = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<int, int> calmBid = new Dictionary<int, int>();   // species -> its behaviour with the dodge taken out

        /// <summary>keys: the species' keys in the tank's own order (EcologyData.Keys).</summary>
        public WorldStage(World world, string[] keys)
        {
            World = world;
            if (keys != null) for (int i = 0; i < keys.Length; i++) species[keys[i]] = i;
        }

        public double Width { get { return World.Config.W; } }
        public double Time { get { return World.SimT; } }
        public double TankDepth { get { return World.TankDepth; } }
        public double BodySize { get { return World.Config.Size; } }

        /// <summary>
        /// The page's EcologySim.setSolids(sim, [TWR]): one post in World.Solids (Mover.Solid numbers: x, y, x0, y0, x1, y1, wall,
        /// radius, top), so the tank's own creatures steer round it and cannot stand inside it. It is the only solid the fight
        /// keeps: whatever was there before the first call is put back when the tower goes.
        /// </summary>
        public void SetTower(bool on, double x, double y, double r, double zTop)
        {
            var w = World;
            if (on)
            {
                if (!towerOn) { solidsWas = w.Solids; nSolidsWas = w.NSolids; }
                int n = nSolidsWas, at = n * Mover.Solid;
                var s = new double[(n + 1) * Mover.Solid];
                if (solidsWas != null && n > 0) Array.Copy(solidsWas, s, at);
                s[at] = x; s[at + 1] = y; s[at + 2] = x; s[at + 3] = y; s[at + 4] = x; s[at + 5] = y; s[at + 6] = 0.0; s[at + 7] = r; s[at + 8] = zTop;
                w.Solids = s; w.NSolids = n + 1; towerOn = true;
            }
            else if (towerOn) { w.Solids = solidsWas ?? new double[0]; w.NSolids = nSolidsWas; towerOn = false; solidsWas = null; }
        }
        bool towerOn; double[] solidsWas; int nSolidsWas;

        /// <summary>Where a hidden guest's row is set aside: this share of the tank's width and height from its corner.</summary>
        public const double ParkAt = 0.03;

        /// <summary>
        /// Nothing in the tank bites on its own: every bite is handed to the host (World.CatchMode 0), and a host that is NoHost
        /// (the player's hand) says no. The fight's hits are the patterns', and the only eating is the player's lunge. The page's
        /// tank keeps its bites on; with only a pattern's creatures in it almost none ever land, and one that did (a hunter on a
        /// wisp of the alarm chain) would be a hit nobody drew.
        /// </summary>
        public void NoBitesOfItsOwn() { World.CatchMode = 0; }

        /// <summary>
        /// The player's creature, made fit to stand in for the Maw: so long, never a shadow fish, not born again, and with a
        /// behaviour of its own, its species' with everything taken out that would move it against the hand. It stands when let go
        /// (minSp 0: a fish otherwise keeps swimming at its kind's least speed, and the Gaze and the Alarm Chain are about standing
        /// still), it does not school with a pattern's creature of its own kind, wander, dash or bolt. Call once when the hand takes
        /// a creature; KeepOnFloor after every step.
        /// </summary>
        public void TakeInHand(int slot, double bodyLen)
        {
            var w = World; var r = w.R;
            if (slot < 0 || slot >= r.Count) return;
            r.NoRespawn[slot] = 1; r.DarkRoll[slot] = 1.0; r.Fade[slot] = 1.0; r.Depth[slot] = 1.0;
            r.Scale[slot] = 1.0;
            double own = w.BodyLength(slot);
            if (bodyLen > 0.0 && own > 0.0) r.Scale[slot] = bodyLen / own;
            int sp = r.Species[slot], bid = w.Beh.Add(sp);
            var b = w.Beh;
            b[bid, BehaviourTable.MinSp] = 0.0; b[bid, BehaviourTable.Flee] = 0.0; b[bid, BehaviourTable.School] = 0.0; b[bid, BehaviourTable.Train] = 0.0;
            b[bid, BehaviourTable.Contagion] = 0.0; b[bid, BehaviourTable.Wander] = 0.0; b[bid, BehaviourTable.Dash] = 0.0; b[bid, BehaviourTable.Spin] = 0.0;
            b[bid, BehaviourTable.Pulse] = 0.0; b[bid, BehaviourTable.Vortex] = 0.0;
            r.Bid[slot] = bid;
        }

        /// <summary>The player's creature walks the floor the patterns' creatures are on (depth 0.9), whatever depth its kind likes.</summary>
        public void KeepOnFloor(int slot, double z = 0.9)
        {
            var w = World; var r = w.R;
            if (slot < 0 || slot >= r.Count) return;
            r.Z[slot] = z; r.ZGoal[slot] = z; r.Ground[slot] = 0.0;
            float cz = (float)(z * w.TankDepth);
            for (int i = slot * Guest.K, e = i + Guest.K; i < e; i++) r.Cz[i] = cz;
        }

        public bool Enter(Guest g, string key, double x, double y, double ang, double bodyLen, bool add)
        {
            int sp;
            if (!species.TryGetValue(key, out sp)) return false;
            var w = World; var r = w.R;
            int s = w.Spawn(sp, x, y, g.Z);
            g.Slot = s; g.Id = r.Id[s];
            r.NoRespawn[s] = 1; r.Fade[s] = 1.0; r.DarkRoll[s] = 1.0; r.Depth[s] = 1.0;
            r.Scale[s] = 1.0;
            double own = w.BodyLength(s);
            if (bodyLen > 0.0 && own > 0.0) r.Scale[s] = bodyLen / own;
            g.BodyLen = w.BodyLength(s);
            r.Cf[s] |= CreatureFlags.Guest;
            r.Ang[s] = ang;
            if (add)
            {
                // food a pattern sets down cannot swerve out of a lunge: its own behaviour, with flee: none
                int bid;
                if (!calmBid.TryGetValue(sp, out bid))
                {
                    bid = w.Beh.Add(sp);
                    w.Beh[bid, BehaviourTable.Flee] = 0.0;
                    calmBid[sp] = bid;
                }
                r.Bid[s] = bid;
            }
            return true;
        }

        public void Read(Guest g)
        {
            if (g.Slot < 0) return;
            var w = World;
            if (!w.IsAlive(g.Slot, g.Id)) { g.Dead = true; return; }
            var r = w.R; int s = g.Slot;
            g.PuffWas = Num(r.Puff[s], 0.0); g.FadeWas = Num(r.Fade[s], 1.0); g.PhaseWas = Num(r.Phase[s], 0.0);
        }

        static double Num(double v, double or) { return double.IsNaN(v) ? or : v; }

        public void Write(Guest g, double tankSpeed)
        {
            var w = World;
            if (g.Slot < 0 || !w.IsAlive(g.Slot, g.Id)) return;
            var r = w.R; int s = g.Slot;
            if ((r.Skip[s] & SkipBits.Caught) != 0) return;
            const int K = Guest.K;
            double sp = Math.Max(1.0, tankSpeed);
            r.X[s] = g.Chain[0]; r.Y[s] = g.Chain[1]; r.Ang[s] = g.Ang;
            r.Vx[s] = Math.Cos(g.Ang) * sp; r.Vy[s] = Math.Sin(g.Ang) * sp;
            r.Z[s] = g.Z; r.ZGoal[s] = g.Z;
            r.Target[s] = -1; r.DashT[s] = 0.0; r.Cool[s] = 9.0; r.NextDash[s] = 9.0; r.SpinT[s] = 0.0; r.NextSpin[s] = 99.0; r.Ground[s] = 0.0;
            Array.Copy(g.Chain, 0, r.Chain, s * K * 2, K * 2);
            if (g.Pts != null)
            {
                // laid out by the pattern, depth and all (the page's q.pts): each point's own depth, the row's depth its head's
                double td = w.TankDepth; var p = g.Pts;
                for (int i = 0, o = s * K; i < K; i++) { r.Cz[o + i] = (float)(p[i * 3 + 2] * td); r.Croll[o + i] = 0f; }
                r.Z[s] = p[2]; r.ZGoal[s] = p[2];
            }
            else
            {
                float cz = (float)(g.Z * w.TankDepth);
                for (int i = s * K, e = i + K; i < e; i++) { r.Cz[i] = cz; r.Croll[i] = 0f; }
                if (!double.IsNaN(g.HoldPhase)) r.Phase[s] = g.HoldPhase;
            }
            // how it looks: the pattern's word where it gave one
            if (!double.IsNaN(g.Alert)) r.Alert[s] = g.Alert;
            if (!double.IsNaN(g.Tuck)) r.Tuck[s] = g.Tuck;
            if (!double.IsNaN(g.Puff)) r.Puff[s] = g.Puff;
            if (!double.IsNaN(g.Cloak)) r.Cloak[s] = g.Cloak;
            if (!double.IsNaN(g.Fade)) r.Fade[s] = g.Fade;
            if (!double.IsNaN(g.Alarm)) r.Alarm[s] = g.Alarm;
            if (!double.IsNaN(g.Gulp)) r.Gulp[s] = g.Gulp;
            if (g.Hidden)
            {
                // the page's f.hidden: the drawing passes it over. Its ROW is also set aside, in a corner of the tank well outside the
                // arena: the page's Maw is no fish of the tank and nothing pushes it, but the player here is one, and a creature
                // travelling unseen under its feet would shove it along by the tank's own rule of keeping apart (a wyrm under the
                // floor herded the player out of the arena). The guest itself (g.X, g.Y, g.Chain: what the patterns, the camera and a
                // hit read) stays where the pattern has it; the row comes back the tick it shows again.
                r.Fade[s] = 0.0;
                double ox = w.Config.W * ParkAt - g.Chain[0], oy = w.Config.H * ParkAt - g.Chain[1];
                r.X[s] += ox; r.Y[s] += oy;
                for (int i = s * K * 2, e = i + K * 2; i < e; i += 2) { r.Chain[i] = (float)(r.Chain[i] + ox); r.Chain[i + 1] = (float)(r.Chain[i + 1] + oy); }
            }
        }

        public void Leave(Guest g)
        {
            g.Dead = true;
            var w = World;
            if (g.Slot < 0 || !w.IsAlive(g.Slot, g.Id)) return;
            w.R.NoRespawn[g.Slot] = 1;
            w.Kill(g.Slot);
        }
    }
}
