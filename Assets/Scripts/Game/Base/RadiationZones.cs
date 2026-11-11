using System.Collections.Generic;
using UnityEngine;

// Radioactive ground left by a tactical nuke (Docs/Design/COMMAND_CENTER_NUKE.md). For Duration seconds ants inside burn,
// and ants never found an anthill there (AnthillSystem.IsFreeSite / IsValidAnthillSpot ask Contains). Not saved: a reload
// clears the ground. Stepped by NukeFx.Update (game time, so the garage slow-down stretches it too).
public static class RadiationZones
{
    public const float Duration = 300f;          // 5 minutes
    const float HpShareHalfSecond = 0.012f;      // share of max HP per 0.5 s tick

    class Zone { public Vector3 center; public float radius, left, tick, emit; public int sourceId; }

    static readonly List<Zone> zones = new List<Zone>();
    static readonly List<AntManager.Ant> hits = new List<AntManager.Ant>();

    public static int Count => zones.Count;

    public static void Add(Vector3 center, float radius, int sourceId, float seconds = Duration)
    {
        zones.Add(new Zone { center = center, radius = radius, left = seconds, sourceId = sourceId });
    }

    public static void Clear() => zones.Clear();

    // True if a circle of 'radius' around pos touches a radioactive zone.
    public static bool Contains(Vector3 pos, float radius = 0f)
    {
        for (int i = 0; i < zones.Count; i++)
        {
            float dx = pos.x - zones[i].center.x, dz = pos.z - zones[i].center.z;
            float r = zones[i].radius + radius;
            if (dx * dx + dz * dz <= r * r) return true;
        }
        return false;
    }

    public static void Step(float dt)
    {
        if (zones.Count == 0) return;
        var ants = AntManager.Instance;
        for (int i = zones.Count - 1; i >= 0; i--)
        {
            var z = zones[i];
            z.left -= dt;
            if (z.left <= 0f) { zones.RemoveAt(i); continue; }
            float fade = Mathf.Clamp01(z.left / 30f);       // thins out over the last 30 s

            // Sickly green haze over the ground (cheap: a handful of puffs per second).
            z.emit += dt * Mathf.Clamp(Mathf.PI * z.radius * z.radius * 0.00004f, 0.5f, 6f) * fade;
            while (z.emit >= 1f)
            {
                z.emit -= 1f;
                Vector2 c = Random.insideUnitCircle * z.radius;
                Vector3 p = z.center + new Vector3(c.x, 0f, c.y);
                if (ants != null) p.y = ants.GroundHeight(p) + 1f;
                ImpactFx.Puff(p, Random.Range(1.5f, 3f), new Color(0.45f, 0.95f, 0.25f, 0.35f), 1, 1.2f, 2f, 4f);
            }

            z.tick -= dt;
            if (z.tick > 0f) continue;
            z.tick = 0.5f;
            if (ants != null)
            {
                hits.Clear();
                ants.QueryRadius(z.center, z.radius, hits);
                DamageNumbersFx.Context = DamageNumbersFx.Kind.Fire;
                for (int k = 0; k < hits.Count; k++)
                {
                    var a = hits[k];
                    if (!a.alive) continue;
                    ants.ApplyBurn(a, 2f, 0.03f, z.sourceId);
                    WorldActions.ApplyDamage(a.id, a.maxHealth * HpShareHalfSecond * fade, z.sourceId);
                }
                DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
            }
            var hills = AnthillSystem.Instance;
            if (hills != null) hills.BurnHillsPercent(z.center, z.radius, 0.004f * fade, 1.5f, z.sourceId);
        }
    }
}
