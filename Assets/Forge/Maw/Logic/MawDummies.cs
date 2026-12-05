// Forge.Maw.Logic: a field of dummies. Each is a chain of K points trailing its head (as a swimmer of the tank is to the Maw), still or
// drifting, optionally to and fro. It does the tank's side of a catch the way the web's tank does: a held one struggles for
// MawRules.Struggle seconds, then it is eaten and the Maw is told (Maw.Ate). The golden tests play the web's own runs against this, and
// the range scene stands targets up with it.
using System;
using Forge.Motion;

namespace Forge.Maw
{
    public sealed class MawDummies : IMawField
    {
        /// <summary>Points in a dummy's body.</summary>
        public const int K = 8;

        int n; readonly int cap;
        readonly double[] pts, home;                // K points x 3, as they are and as they were set down
        readonly double[] vx, vz, vx0, vz0, len, struggleT, deadT, roam;
        readonly bool[] alive, held, noGrab, food, walker;
        /// <summary>Seconds after it is eaten before a dummy stands again where it was set down; 0: never (the tests).</summary>
        public double respawn;
        public int eaten;

        public MawDummies(int capacity = 16)
        {
            cap = capacity; pts = new double[cap * K * 3]; home = new double[cap * K * 3];
            vx = new double[cap]; vz = new double[cap]; vx0 = new double[cap]; vz0 = new double[cap]; len = new double[cap]; struggleT = new double[cap]; deadT = new double[cap]; roam = new double[cap];
            alive = new bool[cap]; held = new bool[cap]; noGrab = new bool[cap]; food = new bool[cap]; walker = new bool[cap];
        }

        /// <summary>A dummy with its head at (x, y, z), its body trailing away from (dirX, dirZ), length long, drifting at (velX, velZ) a second.
        /// noGrab: it is swallowed at once instead of held. roamR: it turns back when its head is this far from where it was set down (0: it keeps going).</summary>
        public int Add(double x, double y, double z, double dirX, double dirZ, double length, double velX = 0, double velZ = 0, bool noGrab = false, double roamR = 0)
        {
            if (n >= cap) throw new InvalidOperationException("MawDummies is full");
            int i = n++; double dl = M.Hypot(dirX, dirZ); if (dl == 0) dl = 1; double ux = dirX / dl, uz = dirZ / dl;
            for (int k = 0; k < K; k++) { double s = length * k / (K - 1); int o = (i * K + k) * 3; pts[o] = x - ux * s; pts[o + 1] = y; pts[o + 2] = z - uz * s; }
            Array.Copy(pts, i * K * 3, home, i * K * 3, K * 3);
            vx[i] = vx0[i] = velX; vz[i] = vz0[i] = velZ; len[i] = length; alive[i] = true; held[i] = false; this.noGrab[i] = noGrab; food[i] = true; walker[i] = false; roam[i] = roamR;
            return i;
        }

        public void SetFood(int i, bool yes) { food[i] = yes; }
        public void SetWalker(int i, bool yes) { walker[i] = yes; }
        public double StruggleLeft(int i) { return held[i] ? struggleT[i] : 0; }

        /// <summary>The tank's side of a frame, before Maw.Step: dummies drift; a catch struggles, then is eaten.</summary>
        public void Step(double dt, Maw maw)
        {
            for (int i = 0; i < n; i++)
            {
                if (!alive[i])
                {
                    if (respawn > 0 && (deadT[i] += dt) >= respawn) { Array.Copy(home, i * K * 3, pts, i * K * 3, K * 3); vx[i] = vx0[i]; vz[i] = vz0[i]; alive[i] = true; held[i] = false; }
                    continue;
                }
                if (held[i])
                {
                    struggleT[i] -= dt;
                    if (struggleT[i] <= 0) { alive[i] = false; held[i] = false; deadT[i] = 0; eaten++; if (maw != null) maw.Ate(i); }
                    continue;
                }
                double dx = vx[i] * dt, dz = vz[i] * dt; if (dx == 0 && dz == 0) continue;
                for (int k = 0; k < K; k++) { int o = (i * K + k) * 3; pts[o] += dx; pts[o + 2] += dz; }
                if (roam[i] > 0)
                {
                    int o = i * K * 3; double ox = pts[o] - home[o], oz = pts[o + 2] - home[o + 2];
                    if (ox * ox + oz * oz > roam[i] * roam[i] && ox * vx[i] + oz * vz[i] > 0) { vx[i] = -vx[i]; vz[i] = -vz[i]; }
                }
            }
        }

        public int Count { get { return n; } }
        public bool Alive(int i) { return alive[i]; }
        public bool Held(int i) { return held[i]; }
        public bool HeldByMaw(int i) { return held[i]; }
        public bool Food(int i) { return food[i]; }
        public bool Walker(int i) { return walker[i]; }
        public double Length(int i) { return len[i]; }
        public int Points(int i) { return K; }
        public V3 Point(int i, int k) { int o = (i * K + k) * 3; return new V3(pts[o], pts[o + 1], pts[o + 2]); }
        public void Velocity(int i, out double x, out double z) { x = vx[i]; z = vz[i]; }
        public bool Evades(int i, double charge) { return false; }
        public MawGrab Grab(int i)
        {
            if (noGrab[i]) { alive[i] = false; deadT[i] = 0; eaten++; return MawGrab.Swallowed; }
            held[i] = true; struggleT[i] = MawRules.Struggle; return MawGrab.Held;
        }
        public void Kill(int i) { alive[i] = false; held[i] = false; deadT[i] = 0; }
        public void Move(int i, double dx, double dy, double dz) { for (int k = 0; k < K; k++) { int o = (i * K + k) * 3; pts[o] += dx; pts[o + 1] += dy; pts[o + 2] += dz; } }
    }
}
