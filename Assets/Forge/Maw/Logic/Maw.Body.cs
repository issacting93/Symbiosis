// Forge.Maw.Logic: the Maw's hold on its own body, from packages/maw/ecology-maw.js: the neck (restHead, neck, showLift), the heavy walk
// (heavy) and the torso's three pushes (torso).
using System;
using Forge.Motion;

namespace Forge.Maw
{
    public sealed partial class Maw
    {
        // ---- the neck: the head and neck chunks have no feet under them. They are laid out and aimed here, and thrown along the strike ----

        // where the head rests: out from the shoulders along dir (a unit vector), raised
        void RestHead(V3 d, out V3 o)
        {
            var C = body.chunks; V3 shp = C[ia].p, n = C[ia].n; double L = neckLen;
            double up = L * (MawRules.NeckRear + MawRules.NeckCoilRear * (state == MawState.Coil ? charge : 0));
            o = new V3(shp.x + d.x * L * 0.94 + n.x * up, shp.y + d.y * L * 0.94 + n.y * up, shp.z + d.z * L * 0.94 + n.z * up);
        }

        // a neck piece is put somewhere: flat in the shoulders' surface, travelling as the shoulders do; how far it stood off that surface is kept
        // for the drawing (lift)
        void Put(int i, double x, double y, double z)
        {
            var C = body.chunks; V3 shp = C[ia].p, shv = C[ia].prev, n = C[ia].n;
            double dx = x - shp.x, dy = y - shp.y, dz = z - shp.z, up = dx * n.x + dy * n.y + dz * n.z;
            C[i].p.Set(x - n.x * up, y - n.y * up, z - n.z * up);
            C[i].prev.Set(C[i].p.x - (shp.x - shv.x), C[i].p.y - (shp.y - shv.y), C[i].p.z - (shp.z - shv.z));
            lift[i] = up;
        }

        void Neck(double h)
        {
            var b = body; var C = b.chunks; int NC = C.Length; V3 n = C[ia].n; double L = neckLen;
            // which way the neck points: the body's own line, or the aim while coiled and striking (kept in the surface it stands on)
            double dx = b.hdir.x, dy = b.hdir.y, dz = b.hdir.z;
            if (state == MawState.Coil || ext > 0)
            {
                V3 a = aimW; double dn = a.x * n.x + a.z * n.z; double ax = a.x - n.x * dn, ay = -n.y * dn, az = a.z - n.z * dn;
                if (M.Hypot(ax, ay, az) > 0.2) { dx = ax; dy = ay; dz = az; }
            }
            {   // the neck turns no further than 50 degrees off the torso's own line: past that the body must turn
                V3 shp = C[ia].p, bkp = C[Math.Min(NC - 1, ia + 1)].p;
                double tx = shp.x - bkp.x, ty = shp.y - bkp.y, tz = shp.z - bkp.z, tl = M.Hypot(tx, ty, tz), l = M.Hypot(dx, dy, dz); if (tl == 0) tl = 1; if (l == 0) l = 1;
                double ux = tx / tl, uy = ty / tl, uz = tz / tl, c = (dx * ux + dy * uy + dz * uz) / l; const double C0 = 0.64;
                if (!(c >= C0))
                {
                    double px = dx / l - ux * c, py = dy / l - uy * c, pz = dz / l - uz * c, pl = M.Hypot(px, py, pz);
                    if (pl < 1e-6) { px = n.y * uz - n.z * uy; py = n.z * ux - n.x * uz; pz = n.x * uy - n.y * ux; } else { px /= pl; py /= pl; pz /= pl; }
                    double sn = Math.Sqrt(1 - C0 * C0); dx = ux * C0 + px * sn; dy = uy * C0 + py * sn; dz = uz * C0 + pz * sn;
                }
            }
            { double dl = M.Hypot(dx, dy, dz); if (dl == 0) dl = 1; dir.Set(dx / dl, dy / dl, dz / dl); }
            RestHead(dir, out rh);
            if (ext > 0 && hasStrikeTo)
            {   // struck out: the head is carried along the line to where it strikes, the neck spans from it to the shoulders
                double k = ext / reachMax; V3 shp = C[ia].p;
                double hpx = Lerp(rh.x, strikeTo.x, k), hpy = Lerp(rh.y, strikeTo.y, k), hpz = Lerp(rh.z, strikeTo.z, k);
                double sx = dir.z * n.y - dir.y * n.z, sz = dir.x * n.y - dir.y * n.x, bow = MawRules.NeckWhip * L * (1 - k * 0.6) * (bendSide != 0 ? bendSide : 1);   // a strike bows to one side, most at the start of the throw
                for (int i = 0; i < ia; i++) { double tt = (double)i / ia, w = M.Sin(Math.PI * tt) * bow; Put(i, Lerp(hpx, shp.x, tt) + sx * w, Lerp(hpy, shp.y, tt), Lerp(hpz, shp.z, tt) - sz * w); }
                for (int i = 0; i < ia; i++) b.rest[i] = M.Hypot(C[i].p.x - C[i + 1].p.x, C[i].p.y - C[i + 1].p.y, C[i].p.z - C[i + 1].p.z);
                hasNd = false; for (int i = 0; i < ia; i++) segDHas[i] = false;
                return;
            }
            // at rest it is set out along a direction that eases toward where it should point (its own rest lengths, a little arch)
            {
                V3 shp = C[ia].p;
                double tx = rh.x - shp.x, ty = rh.y - shp.y, tz = rh.z - shp.z, tl = M.Hypot(tx, ty, tz); if (tl == 0) tl = 1; tx /= tl; ty /= tl; tz /= tl;
                if (!hasNd) { nd.Set(tx, ty, tz); hasNd = true; }
                double k = Math.Min(1, h * (state == MawState.Coil ? 7 : 4.5));
                nd.x += (tx - nd.x) * k; nd.y += (ty - nd.y) * k; nd.z += (tz - nd.z) * k; double nl = M.Hypot(nd.x, nd.y, nd.z); if (nl == 0) nl = 1; nd.x /= nl; nd.y /= nl; nd.z /= nl;
                { double up = nd.x * n.x + nd.y * n.y + nd.z * n.z, hor = Math.Sqrt(Math.Max(0.04, 1 - up * up)); for (int i = 0; i < ia; i++) b.rest[i] = rest0[i] * hor; }   // flat in the shoulders' surface the pieces lie closer
                double dist = 0; for (int i = ia - 1; i >= 0; i--) { dist += rest0[i]; neckD[i] = dist; }
                // each piece of the neck has its own heading: the head's piece turns first and quickest, the ones toward the shoulders follow
                // (flex, 0 now: a rod), and a slow S-wave runs down it while it waits (sway)
                V3 bkp = C[Math.Min(NC - 1, ia + 1)].p; double bx = shp.x - bkp.x, by = shp.y - bkp.y, bz = shp.z - bkp.z; { double l = M.Hypot(bx, by, bz); if (l == 0) l = 1; bx /= l; by /= l; bz /= l; }
                neckT += h; double calm = state == MawState.Coil ? 0.35 : state == MawState.Hold ? 0.6 : 1;
                double px = shp.x, py = shp.y, pz = shp.z;
                for (int i = ia - 1; i >= 0; i--)
                {
                    double f = ia > 1 ? 1 - (double)i / (ia - 1) : 1;   // 0 at the piece by the shoulders, 1 at the head
                    double w = 1 - MawRules.NeckFlex * (1 - f);
                    double qx = bx + (nd.x - bx) * w, qy = by + (nd.y - by) * w, qz = bz + (nd.z - bz) * w; { double l = M.Hypot(qx, qy, qz); if (l == 0) l = 1; qx /= l; qy /= l; qz /= l; }
                    double a = MawRules.NeckSway * calm * (0.35 + 0.65 * f) * M.Sin(neckT * MawRules.NeckSwayHz * TAU - f * 2.6), ca = M.Cos(a), sa = M.Sin(a);   // the wave, about the shoulders' up
                    double kx = n.y * qz - n.z * qy, ky = n.z * qx - n.x * qz, kz = n.x * qy - n.y * qx; qx = qx * ca + kx * sa; qy = qy * ca + ky * sa; qz = qz * ca + kz * sa;
                    if (!segDHas[i]) { segD[i].Set(qx, qy, qz); segDHas[i] = true; }
                    double ke = Math.Min(1, h * (state == MawState.Coil ? 7 : 4.5) * (0.35 + 0.65 * f));   // the head's piece eases quickest
                    segD[i].x += (qx - segD[i].x) * ke; segD[i].y += (qy - segD[i].y) * ke; segD[i].z += (qz - segD[i].z) * ke;
                    { double l = M.Hypot(segD[i].x, segD[i].y, segD[i].z); if (l == 0) l = 1; segD[i].x /= l; segD[i].y /= l; segD[i].z /= l; }
                    px += segD[i].x * rest0[i]; py += segD[i].y * rest0[i]; pz += segD[i].z * rest0[i];
                    double arch = M.Sin(Math.PI * neckD[i] / L) * 0.08 * L; Put(i, px + n.x * arch, py + n.y * arch, pz + n.z * arch);
                }
                for (int i = 0; i < ia; i++) b.rest[i] = M.Hypot(C[i].p.x - C[i + 1].p.x, C[i].p.y - C[i + 1].p.y, C[i].p.z - C[i + 1].p.z);   // the body's rest lengths are the curve's own, so it pulls nothing
            }
        }

        // showLift(): after the body's step the neck's pieces are raised by their lift, the skeleton's frames and chunks are written from that,
        // and the pieces are put back. The web calls body.frames() and body.write() for this; here the same arithmetic is done on the
        // skeleton directly (CreatureBody.Frames, to the letter), since a look only reads the skeleton. The legs are as the step left them.
        void ShowLift()
        {
            var b = body; var C = b.chunks; var sk = b.skel; int ns = def.segs.Count, nc = C.Length; V3 n = C[ia].n;
            for (int i = 0; i < ia; i++) { double u = lift[i]; C[i].p.x += n.x * u; C[i].p.y += n.y * u; C[i].p.z += n.z * u; }
            V3 f, a, bb, c;
            for (int i = 0; i < ns; i++)
            {
                int ci = b.segChunk[i], i0, i1;
                if (b.rigid) { i0 = 0; i1 = nc - 1; } else { i0 = Math.Max(0, i - 1); i1 = Math.Min(nc - 1, i + 1); }
                f = V3.Sub(C[i0].p, C[i1].p); if (f.LengthSq() < 1e-10) f = b.hdir; f.Normalize();
                V3 nm = C[ci].n;
                c = V3.Cross(nm, f); if (c.LengthSq() < 1e-8) c = V3.Cross(UP, f); if (c.LengthSq() < 1e-8) c.Set(1, 0, 0); c.Normalize();
                a = nm; a.AddScaled(c, -b.slope[i]); a.Normalize();
                bb = V3.Cross(a, f); bb.Normalize();
                a = V3.Cross(f, bb); a.Normalize();
                sk.segs[i].x = bb; sk.segs[i].y = a; sk.segs[i].z = f;
                sk.segs[i].o = b.rigid ? C[1].p : C[ci].p;
            }
            for (int i = 0; i < nc; i++)
            {
                if (nc < 2) { C[i].f = b.hdir; continue; }
                f = V3.Sub(i != 0 ? C[i - 1].p : C[0].p, i != 0 ? C[i].p : C[1].p); f.AddScaled(C[i].n, -f.Dot(C[i].n));
                if (f.LengthSq() > 1e-10) { f.Normalize(); C[i].f = f; }
            }
            for (int i = 0; i < nc; i++) sk.chunks[i].p = C[i].p;
            for (int i = 0; i < ia; i++) { double u = lift[i]; C[i].p.x -= n.x * u; C[i].p.y -= n.y * u; C[i].p.z -= n.z * u; }
        }

        // ---- heavy: how a big predator walks. Longer, higher, slower steps; its speed eases (the way it goes does not); each footfall drops the
        // body onto that foot, and a hind footfall shoves it on ----
        void Heavy(double dt, ref bool hasWant, ref double wantX, ref double wantZ, bool move, bool flat)
        {
            var b = body; if (!flat) return;
            b.S.stride = MawHeavy.Stride; b.S.lift = MawHeavy.Lift; b.S.height = MawHeavy.Height;
            if (b.Run != runSet) b.SetRun(runSet);
            // footfalls: a foot that was swinging and is now down
            int fell = 0; var Ls = b.legs; var C = b.chunks; V3 imp = new V3();
            for (int l = 0; l < Ls.Length; l++)
            {
                if (legSw[l] && !Ls[l].stepping)
                {
                    if (Ls[l].i == backRow) fell++;   // the push comes from the hind feet
                    int ci = b.segChunk[Ls[l].seg]; double dx = Ls[l].foot.x - C[ci].p.x, dz = Ls[l].foot.z - C[ci].p.z, dl = M.Hypot(dx, dz), k = Ls[l].len; if (dl == 0) dl = 1;
                    imp.Set(dx / dl * MawHeavy.Shift * k, -MawHeavy.Dip * k, dz / dl * MawHeavy.Shift * k); b.Poke(ci, imp);
                }
                legSw[l] = Ls[l].stepping;
            }
            surge = surge * M.Exp(-MawHeavy.SurgeDecay * dt); if (fell != 0) surge = 1;
            if (fell != 0 && hasHdirW && hsp > 0.1 * def.speed)
            {   // and shoves the body on, at once
                double kv = MawHeavy.Kick * hsp; imp.Set(hdirWx * kv, 0, hdirWz * kv);
                for (int i = ia; i < C.Length; i++) b.Poke(i, imp);
            }
            // speed eases; the way it goes does not
            double ws = hasWant ? M.Hypot(wantX, wantZ) : 0, sp = hsp, ke = 1 - M.Exp(-(ws > sp ? MawHeavy.Accel : MawHeavy.Brake) * dt);
            sp += (ws - sp) * ke; hsp = sp;
            if (ws > 1e-6) { hasHdirW = true; hdirWx = wantX / ws; hdirWz = wantZ / ws; }
            if (!move && !hasWant && state == MawState.Walk && sp > 0.02 * def.speed && hasHdirW) { hasWant = true; wantX = 0; wantZ = 0; }   // let go: it slows over a stride or so, not on the spot
            if (hasWant && hasHdirW) { double mm = sp * (1 - MawHeavy.Surge * 0.5 + MawHeavy.Surge * surge); wantX = hdirWx * mm; wantZ = hdirWz * mm; }
            if (!move && sp < 0.05 * def.speed && state == MawState.Walk)
            {   // standing still, the shoulders rise and fall
                br += dt; double v = MawHeavy.Breathe * (Ls.Length > 0 ? Ls[0].len : 1) * M.Cos(br * 1.7) * dt * 1.7;
                imp.Set(0, v * 60, 0); b.Poke(ia, imp);
            }
        }

        // ---- the torso (shoulders back to the tail). Three pushes a tick, each paired so the body gains no momentum from itself:
        //   go      its gripping pieces are pushed toward the velocity the person asked for, whichever way it faces
        //   line    a spine: each piece is pulled toward the middle of its neighbours, bent along a curve that curls toward the tail
        //   face    the torso is twisted about its middle toward the heading
        // Walking free on the level the spine is let go (loose) and a wave runs down it from the shoulders to the tail ----
        void Torso(double h, bool hasWant, double wantX, double wantZ, bool free, double gain)
        {
            var b = body; var C = b.chunks; int N = C.Length;
            double LN = free ? MawTorso.Line * MawTorso.Loose : MawTorso.Line, FC = free ? 0 : MawTorso.Face; V3 imp = new V3();
            if (hasWant) for (int i = ia; i < N; i++)
            {
                V3 nm = C[i].n; double gr = C[i].grip;
                if (double.IsNaN(gr) || double.IsInfinity(gr) || !nm.IsFinite()) continue;
                double wgt = gain * (free ? 1 - (1 - MawRules.WalkTail) * (i - ia) / Math.Max(1, N - 1 - ia) : 1), g = gr * BodyK.drive * (1 + BodyK.climb * b.cling) * h * wgt,
                    wn = wantX * nm.x + wantZ * nm.z; V3 v = Vel(ref C[i]); double vn = v.x * nm.x + v.y * nm.y + v.z * nm.z;
                double wx = wantX - nm.x * wn, wy = -nm.y * wn, wz = wantZ - nm.z * wn;
                if (nm.y < 0.95) { double ux = -nm.x * nm.y, uy = 1 - nm.y * nm.y, uz = -nm.z * nm.y, ul = M.Hypot(ux, uy, uz); if (ul == 0) ul = 1; wx -= ux / ul * wn; wy -= uy / ul * wn; wz -= uz / ul * wn; }   // sent into a wall, it goes up it; sent away from it, down it
                double q = MawTorso.Go * (0.3 + 0.7 * gr) * h * wgt;   // and a sharper pull of its own, so a new heading is taken up in a quarter second
                imp.Set(wx * g + (wx - (v.x - nm.x * vn)) * q, wy * g + (wy - (v.y - nm.y * vn)) * q, wz * g + (wz - (v.z - nm.z * vn)) * q); b.Poke(i, imp);
            }
            bool bendOn = !posed && state != MawState.Lunge; if (bendSide == 0) bendSide = 1; double side = bendSide; int M2 = Math.Max(1, N - 1 - ia);
            for (int i = ia + 1; i + 1 < N; i++)
            {
                V3 va = Vel(ref C[i - 1]), vc = Vel(ref C[i]), vd = Vel(ref C[i + 1]), ap = C[i - 1].p, cp = C[i].p, dp = C[i + 1].p;
                double ex = (ap.x + dp.x) / 2 - cp.x, ey = (ap.y + dp.y) / 2 - cp.y, ez = (ap.z + dp.z) / 2 - cp.z;
                if (bendOn)
                {
                    V3 nm = C[i].n; double dx = dp.x - ap.x, dy = dp.y - ap.y, dz = dp.z - ap.z, dl = M.Hypot(dx, dy, dz), u = (double)(i - ia) / M2; if (dl == 0) dl = 1;
                    double qx = nm.y * dz - nm.z * dy, qy = nm.z * dx - nm.x * dz, qz = nm.x * dy - nm.y * dx, ql = M.Hypot(qx, qy, qz); if (ql == 0) ql = 1;   // the piece's side, in its surface
                    double off = side * (MawTorso.Bend + MawTorso.Curl * u * u) * dl * 0.5 / ql; ex += qx * off; ey += qy * off; ez += qz * off;
                }
                imp.Set((LN * ex + MawTorso.LineD * ((va.x + vd.x) / 2 - vc.x)) * h, (LN * ey + MawTorso.LineD * ((va.y + vd.y) / 2 - vc.y)) * h, (LN * ez + MawTorso.LineD * ((va.z + vd.z) / 2 - vc.z)) * h);
                b.Poke(i, imp); imp.x *= -0.5; imp.y *= -0.5; imp.z *= -0.5; b.Poke(i - 1, imp); b.Poke(i + 1, imp);
            }
            {
                V3 fp = C[ia].p, rp = C[N - 1].p, nm = C[ia].n, hd = b.hdir;
                double tx = fp.x - rp.x, ty = fp.y - rp.y, tz = fp.z - rp.z, tl = M.Hypot(tx, ty, tz); if (tl == 0) tl = 1; tx /= tl; ty /= tl; tz /= tl;
                double sx = nm.y * tz - nm.z * ty, sy = nm.z * tx - nm.x * tz, sz = nm.x * ty - nm.y * tx;      // the torso's side, in its surface
                double cs = tx * hd.x + ty * hd.y + tz * hd.z, sn = hd.x * sx + hd.y * sy + hd.z * sz, ang = M.Atan2(sn, cs);     // how far the heading is round from where the torso points
                if (Math.Abs(ang) > 0.25) bendSide = Clamp((bendSide != 0 ? bendSide : 1) + M.Sign(ang) * MawTorso.TurnTo * h, -1, 1);   // it bends the way it turns, and the tail curls after
                V3 vf = Vel(ref C[ia]), vr = Vel(ref C[N - 1]);
                double w = ((vf.x - vr.x) * sx + (vf.y - vr.y) * sy + (vf.z - vr.z) * sz) / tl, k = (FC * ang - MawTorso.FaceD * (free ? 0.3 : 1) * w) * tl * 0.5 * h;
                imp.Set(sx * k, sy * k, sz * k); b.Poke(ia, imp); imp.Set(-imp.x, -imp.y, -imp.z); b.Poke(N - 1, imp);
                // the walking wave: a sideways push on each piece behind the shoulders, its phase running back down the body as it walks
                if (free)
                {
                    double pace = 0; for (int i = ia; i < N; i++) { V3 v = Vel(ref C[i]); pace += M.Hypot(v.x, v.z); } pace /= (N - ia);
                    double amp = MawTorso.Wave * Math.Min(1, pace / Math.Max(1e-3, def.speed * 0.6)) * h; int Mm = Math.Max(1, N - 1 - ia);
                    for (int i = ia + 1; i < N; i++)
                    {
                        double u = (double)(i - ia) / Mm, f2 = amp * (0.25 + 0.75 * u) * M.Sin(wph - (i - ia) * TAU / MawTorso.Per) * tl * 0.3;
                        imp.Set(sx * f2, sy * f2, sz * f2); b.Poke(i, imp);
                    }
                }
            }
        }
    }
}
