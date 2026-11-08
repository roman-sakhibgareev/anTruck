using System.Collections.Generic;
using UnityEngine;

// Wild larvae in the POIs the ants have not taken (ROADMAP_2026_11 item 26): a few small larvae lie at random spots between
// the buildings. Popping one (shot, blast, or driving into it) hatches one to three ordinary ants, soldiers and workers
// mixed (AnthillSystem.SpawnWildBrood), never an elite squad like the secret sites' eggs.
public partial class TownSystem
{
    readonly List<SecretEgg> larvae = new List<SecretEgg>();
    readonly HashSet<int> larvaeSeeded = new HashSet<int>();
    const float LarvaTouch = 2.2f;

    // Called every tick: seeds each never-infested site once per session (the save keeps which ones were popped).
    void TickLarvae()
    {
        foreach (var st in sites)
        {
            if (larvaeSeeded.Contains(st.index)) continue;
            larvaeSeeded.Add(st.index);
            if (st.Owner != TownOwner.Neutral || st.hills > 0) continue;
            var rng = new System.Random(st.index * 104729 + 7);
            int count = (st.poi.kind == PoiKind.Village ? 1 : 2) + rng.Next(0, 3);   // 1-3 in villages, 2-4 elsewhere
            for (int k = 0; k < count && k < 30; k++)
            {
                Vector3 spot = CrateSpot(st, rng);
                if ((st.s.larvae & (1 << k)) != 0) continue;
                var egg = SecretEgg.Create(transform, SecretEgg.Kind.Small, spot, 900 + st.index * 10 + k, null, (float)rng.NextDouble() * 360f);
                egg.wild = true;
                int bit = k;
                var site = st;
                egg.onPopped = e => { site.s.larvae |= 1 << bit; larvae.Remove(e); };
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
                Vector3 d = truck.transform.position - e.transform.position; d.y = 0f;
                if (d.sqrMagnitude < (LarvaTouch + 1.2f) * (LarvaTouch + 1.2f) && truck.Speed > 1.5f) { e.Pop(); break; }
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
