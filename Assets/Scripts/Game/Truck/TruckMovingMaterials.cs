using System.Collections.Generic;
using UnityEngine;

// Safety net: anything parented under a truck (trailers, armor, upgrade pieces, wrecks, props...) that still carries a
// world-mapped PS1 material would have its tile swim over it while the truck drives. A few times a second this swaps such
// materials for object-space copies (WeaponStand.Moving, cached per source material). Models built with
// WeaponStand.MakeMoving never need it; this catches the ones nobody remembered.
[DisallowMultipleComponent]
public class TruckMovingMaterials : MonoBehaviour
{
    const float Interval = 0.5f;
    float next;
    readonly List<Renderer> renderers = new List<Renderer>();
    readonly List<Material> mats = new List<Material>();

    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + Interval;
        GetComponentsInChildren(true, renderers);
        foreach (var r in renderers)
        {
            if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            r.GetSharedMaterials(mats);
            bool changed = false;
            for (int i = 0; i < mats.Count; i++)
            {
                var m = mats[i];
                if (m == null || !Ps1Style.IsPs1(m) || m.GetFloat("_WorldMap") < 0.5f || m.GetFloat("_ObjectSpace") > 0.5f) continue;
                mats[i] = WeaponStand.Moving(m);
                changed = true;
            }
            if (changed) r.sharedMaterials = mats.ToArray();
        }
    }
}
