// Forge.Compose: the bloom of blooms — breeding by walking the bloom (world/forges/walker-bestiary/index.html).
//
// On the web this is dealt on a Kit Mech: its recipe (one kit part per slot, leg lengths in cells) is its genome. The centre hex is
// the mech that is walking; each hex round it is that mech with one change (two or three when Wild): a slot's part swapped for one
// of its closest fits (Bloom.Rank), or the legs a cell longer or shorter. Pick one and it becomes the centre. A locked slot never
// changes. KitMechBreed is that, function for function (kitRecipe, breedMutant), and is checked against the page's own functions.
//
// ComposeBreed deals the same bloom on a Compose sheet design, which the web does not do (there "Breed from this" hands the design
// to Bestiary Forge's bench). It is breedMutant with a cell where the Kit Mech has a slot and the body's length where it has leg
// cells: the same seed formula, the same odds (one change, two a quarter of the time; two or three when Wild; 0.18 for a length
// change), the same closest-fits window (5, or 12 when Wild), the same locks.
//
// Randomness: the web's page rng (mulberry32, started from the seed as it is) is Forge.Core.Rng draw for draw; Web.Rng starts it.
// Nothing here uses Math.random. Where the web does (the seed "Shuffle" picks, Math.floor(Math.random() * 1e9), and the hand-built
// mech's "Shuffle all"), the seed is a number the caller gives.
using System;
using System.Collections.Generic;
using Forge.Core;

namespace Forge.Compose
{
    public static class Web
    {
        /// <summary>JavaScript's (x >>> 0) for a whole number held in a double.</summary>
        public static uint ToUint32(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return 0;
            double t = Math.Truncate(x), m = t % 4294967296.0;
            if (m < 0) m += 4294967296.0;
            return (uint)m;
        }

        /// <summary>The pages' rng(seed): mulberry32 started from the seed as it is (Forge.Core.Rng swaps a zero seed for a constant; the pages do not).</summary>
        public static Rng Rng(uint seed) { return seed == 0 ? default(Rng) : new Rng(seed); }

        /// <summary>a[Math.floor(R() * a.length)]: always draws, null when the list is empty.</summary>
        public static T Pick<T>(ref Rng R, IList<T> a) where T : class
        {
            double r = R.Next();
            int i = (int)Math.Floor(r * a.Count);
            return i >= 0 && i < a.Count ? a[i] : null;
        }
    }

    /// <summary>Where the bloom of blooms stands (the page's BREED): "New six" is roll + 1, picking a variation is trail + 1.</summary>
    public sealed class BreedState
    {
        public int roll = 1, trail;
        public bool wild;
        public readonly HashSet<string> locks = new HashSet<string>(StringComparer.Ordinal);
        public BreedState Next() { var s = new BreedState { roll = roll, trail = trail + 1, wild = wild }; foreach (var k in locks) s.locks.Add(k); return s; }
        public uint Seed(int n, long baseSeed) { return Web.ToUint32((double)roll * 7919 + (double)n * 104729 + (double)trail * 31 + baseSeed); }
    }

    public struct BreedChange { public string slot, id; }

    // ---- the Kit Mech ---------------------------------------------------------------------------------------------------------

    public sealed class KitRecipe
    {
        public long seed;
        public readonly List<string> slotOrder = new List<string>();
        public readonly Dictionary<string, string> picks = new Dictionary<string, string>(StringComparer.Ordinal);
        public int thigh, shin, farThigh, farShin;
        public void Set(string slot, string id) { if (!picks.ContainsKey(slot)) slotOrder.Add(slot); picks[slot] = id; }
        public string Get(string slot) { string v; return picks.TryGetValue(slot, out v) ? v : null; }
        public KitRecipe Clone()
        {
            var r = new KitRecipe { seed = seed, thigh = thigh, shin = shin, farThigh = farThigh, farShin = farShin };
            foreach (var k in slotOrder) r.Set(k, picks[k]);
            return r;
        }
    }

    public sealed class KitMutant { public KitRecipe recipe; public List<BreedChange> changes = new List<BreedChange>(); }

    public static class KitMechBreed
    {
        public static readonly string[] Slots = { "hull", "visor", "turret", "base", "pod", "thigh", "shin", "foot" };

        /// <summary>kitRecipe(seed): one part per slot from the pools, the far legs mostly matching the near ones.</summary>
        public static KitRecipe Recipe(long seed, IDictionary<string, List<string>> kit)
        {
            var R = Web.Rng(Web.ToUint32((double)seed * 2654435761.0));
            var r = new KitRecipe { seed = seed };
            foreach (var slot in Slots) r.Set(slot, PickNot(ref R, kit, slot, null));
            bool odd = R.Next() < 0.3;
            r.Set("farThigh", odd ? PickNot(ref R, kit, "thigh", r.Get("thigh")) : r.Get("thigh"));
            r.Set("farShin", odd ? PickNot(ref R, kit, "shin", r.Get("shin")) : r.Get("shin"));
            r.thigh = 2 + (int)Math.Floor(R.Next() * 2); r.shin = 3 + (int)Math.Floor(R.Next() * 2);
            r.farThigh = r.thigh; r.farShin = r.shin;
            return r;
        }

        static string PickNot(ref Rng R, IDictionary<string, List<string>> kit, string slot, string not)
        {
            var pool = new List<string>();
            List<string> all;
            if (kit.TryGetValue(slot, out all)) foreach (var id in all) if (id != not) pool.Add(id);
            return Web.Pick(ref R, pool);
        }

        /// <summary>
        /// breedMutant(base, n): the n-th variation of a mech. kit: slot -> part ids; box: a part's box for Bloom.Rank (the page's partBox:
        /// its drawing's width and height, ink = stroke length over (w + h), family = its sheet). Null when nothing changed.
        /// </summary>
        public static KitMutant Mutant(KitRecipe bas, int n, BreedState st, IDictionary<string, List<string>> kit, Func<string, BloomBox> box, Func<string, bool> known = null)
        {
            var R = Web.Rng(st.Seed(n, bas.seed));
            var m = new KitMutant { recipe = bas.Clone() }; var r = m.recipe;
            var free = new List<string>();
            foreach (var k in Slots) { List<string> l; if (!st.locks.Contains(k) && kit.TryGetValue(k, out l) && l.Count > 1) free.Add(k); }
            bool legsFree = !st.locks.Contains("thigh") && !st.locks.Contains("shin");
            int count = st.wild ? 2 + (int)Math.Floor(R.Next() * 2) : R.Next() < 0.25 ? 2 : 1;
            for (int c = 0; c < count; c++)
            {
                if (legsFree && R.Next() < 0.18)
                {
                    bool thigh = R.Next() < 0.5; int lo = 2, hi = thigh ? 4 : 5, d = R.Next() < 0.5 ? -1 : 1;
                    int was = thigh ? r.thigh : r.shin, v = Math.Min(hi, Math.Max(lo, (was != 0 ? was : 3) + d));
                    if (v != was)
                    {
                        if (thigh) { r.thigh = v; r.farThigh = v; } else { r.shin = v; r.farShin = v; }
                        m.changes.Add(new BreedChange { slot = "legs" });
                    }
                    continue;
                }
                string slot = Web.Pick(ref R, free);
                if (slot == null || m.changes.Exists(x => x.slot == slot)) continue;
                string cur = r.Get(slot);
                var cand = new List<string>();
                foreach (var id in kit[slot]) if (known == null || known(id)) cand.Add(id);
                var near = Bloom.Rank(cand, cur, box(cur), box, new RankOptions { limit = st.wild ? 12 : 5 });
                string pickId = Web.Pick(ref R, near);
                if (pickId == null) continue;
                string far = slot == "thigh" ? "farThigh" : slot == "shin" ? "farShin" : null;
                if (far != null && bas.Get(far) == bas.Get(slot)) r.Set(far, pickId);      // the far pair follows while it matches
                r.Set(slot, pickId); m.changes.Add(new BreedChange { slot = slot, id = pickId });
            }
            return m.changes.Count > 0 ? m : null;
        }

        public static string Key(KitRecipe r)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var k in r.slotOrder) sb.Append(k).Append('=').Append(r.picks[k]).Append(';');
            sb.Append(r.thigh).Append(',').Append(r.shin).Append(',').Append(r.farThigh).Append(',').Append(r.farShin);
            return sb.ToString();
        }
    }

    // ---- a Compose design ---------------------------------------------------------------------------------------------------------

    public sealed class Variation
    {
        public ComposeDesign design;
        public int from;                 // which parent it came from (index into the bases)
        public int n;                    // which of that parent's variations
        public List<BreedChange> changes = new List<BreedChange>();
    }

    public static class ComposeBreed
    {
        public const string SegsLock = "segs";

        /// <summary>The n-th variation of a design (see the top of this file). The state's locks and the design's own locks both hold. Null when nothing changed.</summary>
        public static Variation Mutant(ComposeKit kit, ComposeDesign bas, int n, BreedState st)
        {
            var R = Web.Rng(st.Seed(n, bas.seed));
            var pl = kit.Plan(bas.sheet);
            var v = new Variation { design = bas.Clone(), n = n }; var d = v.design;
            Func<string, bool> locked = (k) => st.locks.Contains(k) || bas.locks.Contains(k);
            var free = new List<string>();
            foreach (var k in pl.CellKeys()) if (!locked(k) && kit.Pool(CellPlan.SideOf(k)).Count > 1) free.Add(k);
            bool segsFree = !locked(SegsLock);
            int lo, hi; CreatureCells.SegRange(pl, out lo, out hi);
            int count = st.wild ? 2 + (int)Math.Floor(R.Next() * 2) : R.Next() < 0.25 ? 2 : 1;
            for (int c = 0; c < count; c++)
            {
                if (segsFree && R.Next() < 0.18)
                {
                    int dir = R.Next() < 0.5 ? -1 : 1, nv = Math.Min(hi, Math.Max(lo, d.segs + dir));
                    if (nv != d.segs) { d.segs = nv; v.changes.Add(new BreedChange { slot = SegsLock }); }
                    continue;
                }
                string slot = Web.Pick(ref R, free);
                if (slot == null || v.changes.Exists(x => x.slot == slot)) continue;
                string orig = pl.OrigOf(slot);
                var cur = kit.Part(d.SwapOf(slot) ?? orig);
                if (cur == null) continue;
                var cand = new List<string>();
                foreach (var id in kit.Pool(CellPlan.SideOf(slot))) if (id != cur.id) cand.Add(id);
                var near = Bloom.Rank(cand, cur.id, cur.Box, id => kit.Part(id).Box, new RankOptions { limit = st.wild ? 12 : 5 });
                string q = Web.Pick(ref R, near);
                if (q == null) continue;
                if (q == orig) d.ClearSwap(slot); else d.SetSwap(slot, q);
                v.changes.Add(new BreedChange { slot = slot, id = q });
            }
            if (v.changes.Count == 0) return null;
            d.generation = bas.generation + 1;
            d.parent = !string.IsNullOrEmpty(bas.id) ? bas.id : bas.name;
            d.id = "";
            return v;
        }

        /// <summary>
        /// A sheet of up to count different variations. One base: its variations n = 0, 1, 2, ... (the page's own loop, which deals four
        /// from n = 0..59). Several bases ("bloom again from kept"): they take turns. Nothing equal to a base or to an earlier one is dealt.
        /// </summary>
        public static List<Variation> Sheet(ComposeKit kit, IList<ComposeDesign> bases, int count, BreedState st)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var b in bases) seen.Add(b.sheet + "#" + b.Key());
            var next = new int[bases.Count];
            var o = new List<Variation>();
            if (bases.Count == 0) return o;
            for (int t = 0; o.Count < count && t < count * 15; t++)
            {
                int bi = t % bases.Count, n = next[bi]++;
                var m = Mutant(kit, bases[bi], n, st);
                if (m == null) continue;
                if (!seen.Add(m.design.sheet + "#" + m.design.Key())) continue;
                m.from = bi;
                o.Add(m);
            }
            return o;
        }
    }
}
