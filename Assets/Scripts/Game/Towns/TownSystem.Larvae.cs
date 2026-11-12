using System.Collections.Generic;
using UnityEngine;

// Wild larvae in the POIs the ants have not taken (ROADMAP_2026_11 item 26): many small larvae (half to all as many as the POI has buildings) lie at random spots between
// the buildings. Popping one (shot, blast, or driving into it) hatches one to three ordinary ants, soldiers and workers
// mixed (AnthillSystem.SpawnWildBrood), never an elite squad like the secret sites' eggs.
public partial class TownSystem
{
    readonly List<SecretEgg> larvae = new List<SecretEgg>();
    readonly HashSet<int> larvaeSeeded = new HashSet<int>();
    const float LarvaTouch = 2.2f;
    long[] villageLarvaeMask = new long[0];

    const int MaxSiteLarvae = 200;

    static bool LarvaPopped(TownSiteSave s, int k)
    {
        if (k < 63) return (s.larvae & (1L << k)) != 0;
        int w = (k - 63) / 63;
        return s.larvaeMore != null && w < s.larvaeMore.Length && (s.larvaeMore[w] & (1L << ((k - 63) % 63))) != 0;
    }

    static void SetLarvaPopped(TownSiteSave s, int k)
    {
        if (k < 63) { s.larvae |= 1L << k; return; }
        int w = (k - 63) / 63;
        if (s.larvaeMore == null || s.larvaeMore.Length <= w) System.Array.Resize(ref s.larvaeMore, w + 1);
        s.larvaeMore[w] |= 1L << ((k - 63) % 63);
    }

    // Called every tick: seeds each never-infested site once per session (the save keeps which ones were popped).
    void TickLarvae()
    {
        SeedVillageLarvae();
        foreach (var st in sites)
        {
            if (larvaeSeeded.Contains(st.index)) continue;
            larvaeSeeded.Add(st.index);
            if (st.Owner != TownOwner.Neutral || st.hills > 0) continue;
            var rng = new System.Random(st.index * 104729 + 7);
            int nb = 0;
            foreach (var b in st.buildings) if (b != null) nb++;
            int baseCount = Mathf.Max(1, rng.Next(nb / 2, nb + 1));   // half of the buildings up to as many as there are
            int count = Mathf.Min(MaxSiteLarvae, Mathf.RoundToInt(baseCount * Mathf.Lerp(2f, 4f, (float)rng.NextDouble())));   // x2 .. x4 of that
            for (int k = 0; k < count; k++)
            {
                Vector3 spot = CrateSpot(st, rng);
                if (LarvaPopped(st.s, k)) continue;
                var egg = SecretEgg.Create(transform, SecretEgg.Kind.Small, spot, 900 + st.index * 10 + k, null, (float)rng.NextDouble() * 360f);
                egg.wild = true;
                egg.RefreshWild();   // size follows the brood inside (pad, larva and collider scale together)
                int bit = k;
                var site = st;
                egg.onPopped = e => { SetLarvaPopped(site.s, bit); larvae.Remove(e); };
                SecretEgg.Wild.Add(egg);
                larvae.Add(egg);
            }
        }
    }

    // The plain villages of the map (not POIs) hold a few larvae too, unless the ants already sit in them.
    const int VillageKeyBase = 100000;
    const float VillageHillMargin = 40f;

    void SeedVillageLarvae()
    {
        var vs = game.anthillSettings != null ? game.anthillSettings.villages : null;
        if (vs == null) return;
        if (villageLarvaeMask.Length < vs.Length) System.Array.Resize(ref villageLarvaeMask, vs.Length);
        for (int vi = 0; vi < vs.Length; vi++)
        {
            var v = vs[vi];
            if (v.kind != PoiKind.Village || larvaeSeeded.Contains(VillageKeyBase + vi)) continue;
            larvaeSeeded.Add(VillageKeyBase + vi);
            bool held = false;
            if (game.anthills != null)
                foreach (var h in game.anthills.Anthills)
                {
                    if (h == null || !h.IsAlive) continue;
                    Vector3 d = h.position - new Vector3(v.center.x, h.position.y, v.center.y);
                    if (d.magnitude <= v.radius + VillageHillMargin) { held = true; break; }
                }
            if (held) continue;
            var rng = new System.Random(vi * 15485863 + 11);
            int count = Mathf.Clamp(rng.Next(Mathf.Max(1, v.houses / 6), v.houses / 3 + 2), 1, 8);
            for (int k = 0; k < count; k++)
            {
                Vector3 spot = default;
                bool found = false;
                for (int t = 0; t < 40 && !found; t++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f, dd = v.radius * 0.85f * Mathf.Sqrt((float)rng.NextDouble());
                    Vector2 q = v.center + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * dd;
                    spot = new Vector3(q.x, PoiSystem.Height(q), q.y);
                    found = !Physics.CheckSphere(spot + Vector3.up * 2f, 3.5f, 1 << MapLayers.Scenery, QueryTriggerInteraction.Ignore);
                }
                if (!found || (villageLarvaeMask[vi] & (1L << k)) != 0) continue;
                var egg = SecretEgg.Create(transform, SecretEgg.Kind.Small, spot, 90000 + vi * 10 + k, null, (float)rng.NextDouble() * 360f);
                egg.wild = true;
                egg.RefreshWild();
                int idx = vi, bit = k;
                egg.onPopped = e => { villageLarvaeMask[idx] |= 1L << bit; larvae.Remove(e); };
                SecretEgg.Wild.Add(egg);
                larvae.Add(egg);
            }
        }
    }

    // A truck that drives onto a larva pops it.
    void UpdateLarvae()
    {
        if (larvae.Count == 0) return;
        var trucks = TruckEntity.All;
        for (int i = larvae.Count - 1; i >= 0; i--)
        {
            var e = larvae[i];
            if (e == null || e.Popped) { larvae.RemoveAt(i); continue; }
            for (int t = 0; t < trucks.Count; t++)
            {
                var truck = trucks[t];
                if (truck == null || !truck.IsAlive || truck.PlayerId == 0) continue;
                // Distance from the larva to the nearest point of the hull box (not the truck pivot), so front/side hits count.
                Vector3 d = truck.ClosestHullPoint(e.transform.position) - e.transform.position; d.y = 0f;
                float touch = e.Radius * e.transform.localScale.x + 0.8f;   // any contact with the truck body, at any speed
                if (d.sqrMagnitude < touch * touch) { e.Pop(); break; }
            }
        }
    }

    void ClearLarvae()
    {
        foreach (var e in larvae) if (e != null) Destroy(e.gameObject);
        larvae.Clear();
        SecretEgg.Wild.Clear();
        larvaeSeeded.Clear();
    }
}
