using System;
using UnityEngine;

// Truck body damage (TRUCK_DAMAGE.md): physical impacts (walls, props, rocks) hurt the truck, and every
// hit is tracked per body zone (0..1) for the visual layers (smoke, dents, lost parts) to read.
public class TruckDamage : MonoBehaviour
{
    public enum Zone { Front, Rear, Left, Right, Roof }
    public const int ZoneCount = 5;

    [Header("Impact damage")]
    [Tooltip("Speed change (m/s) of the hit below which nothing happens.")]
    public float impactThreshold = 6f;
    [Tooltip("Share of max health lost per m/s above the threshold.")]
    public float healthSharePerMps = 0.012f;
    [Tooltip("Cap on one impact, share of max health.")]
    public float maxHitShare = 0.25f;
    [Tooltip("Seconds between two counted impacts (stops scraping along a wall from stacking).")]
    public float impactCooldown = 0.25f;
    [Tooltip("Contacts whose normal points this far up are ground; landings are ignored.")]
    public float groundNormalY = 0.7f;

    [Header("Zones")]
    [Tooltip("Hit points (damage dealt) that fill one zone to 1.")]
    public float zoneFullHp = 25f;

    readonly float[] zones = new float[ZoneCount];
    float lastImpactTime = -10f;
    TruckEntity entity;

    public float Get(Zone z) => zones[(int)z];
    // Average over all zones, 0..1.
    public float Overall { get { float s = 0f; for (int i = 0; i < ZoneCount; i++) s += zones[i]; return s / ZoneCount; } }

    [Header("Handling penalty (mild, never crippling)")]
    [Tooltip("Engine power lost at full front damage.")]
    public float frontPowerLoss = 0.15f;
    [Tooltip("Engine power lost at full damage everywhere.")]
    public float overallPowerLoss = 0.05f;
    [Tooltip("Grip lost at full side damage.")]
    public float sideGripLoss = 0.10f;

    // 1 = undamaged. Applied in CarController.
    public float PowerFactor => 1f - frontPowerLoss * Get(Zone.Front) - overallPowerLoss * Overall;
    public float GripFactor => 1f - sideGripLoss * (Get(Zone.Left) + Get(Zone.Right)) * 0.5f;

    // (zone, world point, damage dealt) - visual layers subscribe.
    public event Action<Zone, Vector3, float> Hit;
    public event Action Repaired;

    // Velocity before this physics step: the collision callbacks run after the solver has already slowed the truck.
    Vector3 preVelocity;

    void Awake() { entity = GetComponent<TruckEntity>(); }

    float nextSweep;

    void FixedUpdate()
    {
        if (entity == null || entity.Body == null || entity.Body.isKinematic) return;
        preVelocity = entity.Body.linearVelocity;
        // Bushes and open gates have no collider: sweep them with the truck's body a few times a second.
        if (Time.time >= nextSweep)
        {
            nextSweep = Time.time + 0.15f;
            Vector3 v = preVelocity; v.y = 0f;
            Vector3 mid = transform.TransformPoint(entity.hullCenter);
            float reach = entity.hullSize.x * 0.5f + 0.5f;
            Vector3 fwd = transform.forward * (entity.hullSize.z * 0.3f);
            MapDestructibles.SweepSoft(mid, reach, v, entity.Body.mass);
            MapDestructibles.SweepSoft(mid + fwd, reach, v, entity.Body.mass);
            MapDestructibles.SweepSoft(mid - fwd, reach, v, entity.Body.mass);
            // Dozer blade: props ahead of it break before the hull reaches them.
            var dz = entity.Dozer;
            if (dz != null && dz.Tier > 0 && dz.Blade(out Vector3 tip, out float bw))
            {
                float ahead = Mathf.Clamp(Vector3.Dot(v, transform.forward) * 0.1f, 0f, 1.5f);
                if (MapDestructibles.DozerSweep(tip + transform.forward * ahead, transform.forward, bw * 0.85f + 0.15f, v, entity.Body.mass, dz.Tier, out float bk))
                    entity.Body.linearVelocity = entity.Body.linearVelocity * bk;
            }
        }
    }

    // Breakable scenery (DESTRUCTIBLE_PROPS.md): a fast enough hit smashes it and the truck keeps most of its speed.
    // Returns the share of the impact damage that still applies (1 = nothing broke).
    float RamScenery(Collision c)
    {
        float scale = 1f;
        int n = Mathf.Min(c.contactCount, 4);
        for (int i = 0; i < n; i++)
        {
            ContactPoint cp = c.GetContact(i);
            if (cp.normal.y > groundNormalY) continue;
            // Dozer (DOZER.md): a prop smashed with the front breaks easier and takes the tier's share of the impact.
            var dozer = entity.Dozer;
            int bladeTier = dozer != null && dozer.Tier > 0 && Vector3.Dot(cp.point - transform.position, transform.forward) > 0f
                && Vector3.Dot(-cp.normal, transform.forward) > 0.5f ? dozer.Tier : 0;
            if (!MapDestructibles.Ram(cp.point, cp.normal, preVelocity, entity.Body.mass, out float keep, out float dmgScale, bladeTier)) continue;
            if (bladeTier > 0) dmgScale *= TruckDozer.SelfMul[bladeTier];
            scale = Mathf.Min(scale, dmgScale);
            // Give back part of the speed the solver took.
            Vector3 v = entity.Body.linearVelocity;
            entity.Body.linearVelocity = v + (preVelocity - v) * keep;
        }
        return scale;
    }

    // Burnt-out truck (TRUCK_WRECKS.md): a fast hit smashes it and the truck keeps most of its speed; a slower one chips it.
    float RamWreck(Collision c)
    {
        var wreck = TruckWreck.Of(c.collider);
        if (wreck == null || c.contactCount == 0) return 1f;
        ContactPoint cp = c.GetContact(0);
        if (!wreck.Ram(cp.normal, preVelocity, entity.Body.mass, out float keep, out float dmgScale)) return 1f;
        Vector3 v = entity.Body.linearVelocity;
        entity.Body.linearVelocity = v + (preVelocity - v) * (keep < 1f ? keep : 0f);
        return dmgScale;
    }

    // Secret-site fence / gate (SecretWall): a fast truck smashes it.
    float RamSecretWall(Collision c)
    {
        var w = SecretWall.Of(c.collider);
        if (w == null || c.contactCount == 0) return 1f;
        ContactPoint cp = c.GetContact(0);
        if (cp.normal.y > groundNormalY) return 1f;
        if (!w.Ram(cp.normal, preVelocity, entity.Body.mass, out float keep, out float dmgScale)) return 1f;
        if (keep < 1f)
        {
            Vector3 v = entity.Body.linearVelocity;
            entity.Body.linearVelocity = v + (preVelocity - v) * keep;
        }
        return dmgScale;
    }

    // POI building (MAP_POI.md): the hit hurts it; small ones (fountain, watchtower, booth) are smashed by a fast truck.
    float RamPoi(Collision c)
    {
        var poi = PoiBuilding.Of(c.collider);
        if (poi == null || c.contactCount == 0) return 1f;
        ContactPoint cp = c.GetContact(0);
        if (cp.normal.y > groundNormalY) return 1f;
        if (!poi.Ram(cp.point, cp.normal, preVelocity, entity.Body.mass, out float keep, out float dmgScale)) return 1f;
        if (keep < 1f)
        {
            Vector3 v = entity.Body.linearVelocity;
            entity.Body.linearVelocity = v + (preVelocity - v) * keep;
        }
        return dmgScale;
    }

    void OnCollisionStay(Collision c)
    {
        if (entity == null || !entity.IsAlive || entity.Body == null || entity.Body.isKinematic) return;
        RamScenery(c);
    }

    void OnCollisionEnter(Collision c)
    {
        if (entity == null || !entity.IsAlive || entity.Body == null || entity.Body.isKinematic) return;
        if (entity.Loadout != null && entity.Loadout.Previewing) return;
        float ramScale = RamScenery(c) * RamWreck(c) * RamPoi(c) * RamSecretWall(c);
        if (Time.time - lastImpactTime < impactCooldown || c.contactCount == 0) return;

        ContactPoint cp = c.GetContact(0);
        if (cp.normal.y > groundNormalY) return;

        // Speed change of the truck from this hit (impulse / mass).
        float dv = c.impulse.magnitude / Mathf.Max(1f, entity.Body.mass);
        if (dv <= impactThreshold) return;
        lastImpactTime = Time.time;

        float max = entity.Health.Max;
        float dmg = Mathf.Min((dv - impactThreshold) * healthSharePerMps, maxHitShare) * max * ramScale;
        RegisterHit(cp.point, dmg);
        ImpactFx.Hit(cp.point, cp.normal, -cp.normal, ImpactFx.Surface.Metal, Mathf.Clamp01(dv / 25f));
        WorldActions.ApplyDamage(entity.Id, dmg, entity.Id, "impact");
    }

    // Records damage in the zone nearest to a world point. Called for physical impacts here and for
    // ant bites/rams from AntManager (the HP itself is applied by the caller).
    public void RegisterHit(Vector3 worldPoint, float damage)
    {
        if (damage <= 0f) return;
        Zone z = ZoneAt(worldPoint);
        zones[(int)z] = Mathf.Clamp01(zones[(int)z] + damage / Mathf.Max(1f, zoneFullHp));
        Hit?.Invoke(z, worldPoint, damage);
    }

    Zone ZoneAt(Vector3 worldPoint)
    {
        Vector3 l = transform.InverseTransformPoint(worldPoint) - entity.hullCenter;
        Vector3 h = entity.hullSize * 0.5f;
        // Normalised so a long truck does not always read as front/rear.
        float x = l.x / Mathf.Max(0.01f, h.x), y = l.y / Mathf.Max(0.01f, h.y), zf = l.z / Mathf.Max(0.01f, h.z);
        float ax = Mathf.Abs(x), ay = Mathf.Abs(y), az = Mathf.Abs(zf);
        if (ay > ax && ay > az && y > 0f) return Zone.Roof;
        if (az >= ax) return zf >= 0f ? Zone.Front : Zone.Rear;
        return x >= 0f ? Zone.Right : Zone.Left;
    }

    // Hangar service: the zones mend over time (rate = zone fill per second); the dents ease out with them.
    public event Action<float> Mending;
    public void RepairStep(float amount)
    {
        float peak = 0f;
        for (int i = 0; i < ZoneCount; i++) peak = Mathf.Max(peak, zones[i]);
        if (peak <= 0f) return;
        float next = Mathf.Max(0f, peak - amount);
        for (int i = 0; i < ZoneCount; i++) zones[i] = Mathf.Min(zones[i], next);
        if (next <= 0f) { Repair(); return; }
        Mending?.Invoke(next / peak);
    }

    // Fully repaired (new truck, hangar repair).
    public void Repair()
    {
        Array.Clear(zones, 0, ZoneCount);
        Repaired?.Invoke();
    }
}
