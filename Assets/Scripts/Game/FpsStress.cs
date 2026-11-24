using UnityEngine;

// FPS stress mode on the test polygon (Docs/Design/FPS_STRESS_POLYGON.md): every 5 s a tick sends 10 light
// soldiers from each of 6 directions (60 degrees apart) at the truck. No cap: ants pile up until the user stops it.
public static class FpsStress
{
    public const float TickSeconds = 5f;
    public const int Directions = 6, PerDirection = 10;
    public const float RingMin = 60f, RingMax = 80f;

    public static bool Active { get; private set; }
    static float timer;
    static int ticks, spawned;
    static bool[] saved;
    static float yawOffset;

    public static void Toggle(DebugOptions options)
    {
        if (Active) Stop(options);
        else Start(options);
    }

    static void Start(DebugOptions o)
    {
        var ants = AntManager.Instance;
        if (ants == null) return;
        TestPolygon.TeleportTruck(o);
        saved = new[] { o.antsIgnorePlayer, o.infiniteFuel, o.infiniteAmmo, o.noLevelUps, o.invulnerable };
        o.antsIgnorePlayer = o.invulnerable = false;
        o.infiniteFuel = o.infiniteAmmo = o.noLevelUps = true;
        Active = true;
        AntManager.NoGiveUp = true;
        timer = 0f;
        ticks = spawned = 0;
    }

    public static void Stop(DebugOptions o)
    {
        if (!Active) return;
        Active = false;
        AntManager.NoGiveUp = false;
        if (saved != null && o != null)
        {
            o.antsIgnorePlayer = saved[0];
            o.infiniteFuel = saved[1];
            o.infiniteAmmo = saved[2];
            o.noLevelUps = saved[3];
            o.invulnerable = saved[4];
        }
        var ants = AntManager.Instance;
        if (ants != null) ants.ClearAll();
        GameManager.Instance?.biomass?.ClearAll();
    }

    public static void Update(DebugOptions o, float dt)
    {
        if (!Active) return;
        var ants = AntManager.Instance;
        var truck = GameManager.Instance != null ? GameManager.Instance.LocalTruck : null;
        if (ants == null || truck == null) return;
        // Left the polygon (death/teleport): end the mode instead of spawning on the terrain.
        if (!TestPolygon.Contains(truck.transform.position)) { Stop(o); return; }
        timer -= dt;
        if (timer > 0f) return;
        timer += TickSeconds;
        ticks++;
        Vector3 c = truck.transform.position;
        yawOffset = Random.Range(0f, 60f);
        for (int d = 0; d < Directions; d++)
        {
            float ang = (yawOffset + d * 60f) * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            for (int i = 0; i < PerDirection; i++)
            {
                Vector3 p = c + dir * Random.Range(RingMin, RingMax) + Vector3.Cross(dir, Vector3.up) * Random.Range(-6f, 6f);
                // Keep inside the slab.
                p.x = Mathf.Clamp(p.x, TestPolygon.Centre.x - TestPolygon.Size * 0.5f + 5f, TestPolygon.Centre.x + TestPolygon.Size * 0.5f - 5f);
                p.z = Mathf.Clamp(p.z, TestPolygon.Centre.z - TestPolygon.Size * 0.5f + 5f, TestPolygon.Centre.z + TestPolygon.Size * 0.5f - 5f);
                var a = ants.DebugSpawn(AntRoleType.Light, p);
                ants.MakeFeral(a);
                spawned++;
            }
        }
    }

    public static string Label(int alive, float fps) =>
        $"НАГРУЗКА (F1-кнопка = стоп)\nМуравьёв: {alive}\nFPS: {fps:0}   тик {ticks}   всего {spawned}";
}
