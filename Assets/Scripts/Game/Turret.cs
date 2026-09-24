using System.Collections.Generic;
using UnityEngine;

// Auto turret: picks the nearest bug in range (or, with no bugs around, the nearest hive /
// construction site), turns toward it (360° yaw + limited pitch) and fires pooled
// projectiles once roughly aimed. Stats come from TruckStats.
public class Turret : MonoBehaviour
{
    public TruckStats stats;
    public Transform yawPivot;
    public Transform barrelPivot;
    [Tooltip("Weapon model root, pushed back on recoil.")]
    public Transform barrel;
    [Tooltip("Shots alternate between these (two for the machine gun).")]
    public Transform[] muzzles;
    public Material projectileMaterial;

    public float turnSpeed = 300f;
    public float pitchSpeed = 120f;
    public float minPitch = -35f;
    public float maxPitch = 70f;
    public float aimTolerance = 6f;
    public float retargetInterval = 0.1f;
    public float projectileSpeed = 90f;
    public float projectileRadius = 0.25f;
    public float recoilDistance = 0.25f;

    class Shot
    {
        public Transform transform;
        public Vector3 velocity;
        public float life;
        public float damage;
    }

    readonly List<Shot> shots = new List<Shot>();
    readonly Stack<Transform> projectilePool = new Stack<Transform>();

    BugManager.Bug target;
    BugGroup structureTarget;
    float retargetTimer;
    float cooldown;
    float recoil;
    Vector3 barrelRestPos;
    Transform projectileRoot;
    int nextMuzzle;

    Transform Muzzle => muzzles[nextMuzzle % muzzles.Length];

    void Awake()
    {
        barrelRestPos = barrel.localPosition;
        projectileRoot = new GameObject("Projectiles").transform;
    }

    public void SetWeapon(Transform weaponRoot, Transform[] weaponMuzzles)
    {
        if (barrel != null) barrel.localPosition = barrelRestPos;
        barrel = weaponRoot;
        barrelRestPos = barrel.localPosition;
        muzzles = weaponMuzzles;
        nextMuzzle = 0;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        var bugs = BugManager.Instance;
        var hives = HiveSystem.Instance != null && HiveSystem.Instance.Active ? HiveSystem.Instance : null;
        float range = stats.Range;
        Vector3 from = yawPivot.position;

        if (target != null && (DebugOptions.TurretIgnoresBugs || !target.alive || FlatDistance(target.position, from) > range))
            target = null;
        if (structureTarget != null && (hives == null || DebugOptions.TurretIgnoresHives || !hives.InRange(structureTarget, from, range)))
            structureTarget = null;

        // Bugs always take priority: while shooting a structure keep looking for bugs.
        retargetTimer -= dt;
        if (target == null && retargetTimer <= 0f)
        {
            retargetTimer = retargetInterval;
            target = DebugOptions.TurretIgnoresBugs ? null : bugs.FindNearest(from, range);
            if (target != null) structureTarget = null;
            else if (structureTarget == null && hives != null && !DebugOptions.TurretIgnoresHives)
                structureTarget = hives.FindNearestStructure(from, range);
        }

        cooldown = Mathf.Max(0f, cooldown - dt);
        if (target != null || structureTarget != null)
        {
            Vector3 aimPoint = target != null ? target.position : structureTarget.AimPoint;
            Aim(aimPoint, dt);
            // Only the horizontal aim gates firing: the projectile flies straight at the target
            // anyway, and bugs hugging the truck can be below the barrel's pitch limit.
            Vector3 toTarget = aimPoint - Muzzle.position;
            Vector3 flatForward = Vector3.ProjectOnPlane(Muzzle.forward, Vector3.up);
            Vector3 flatToTarget = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            if (cooldown <= 0f && Vector3.Angle(flatForward, flatToTarget) < aimTolerance)
            {
                Fire(toTarget.normalized, range);
                cooldown += 1f / stats.FireRate;
            }
        }

        recoil = Mathf.MoveTowards(recoil, 0f, dt * 6f);
        barrel.localPosition = barrelRestPos - Vector3.forward * (recoil * recoilDistance);

        UpdateShots(dt, bugs, hives);
    }

    void Aim(Vector3 point, float dt)
    {
        // Yaw in the turret mount's frame so it works while the truck is tilted on slopes.
        Vector3 local = yawPivot.parent.InverseTransformPoint(point) - yawPivot.localPosition;
        float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        yawPivot.localRotation = Quaternion.RotateTowards(yawPivot.localRotation, Quaternion.Euler(0f, yaw, 0f), turnSpeed * dt);

        Vector3 inYaw = yawPivot.InverseTransformPoint(point) - barrelPivot.localPosition;
        float pitch = -Mathf.Atan2(inYaw.y, new Vector2(inYaw.x, inYaw.z).magnitude) * Mathf.Rad2Deg;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        barrelPivot.localRotation = Quaternion.RotateTowards(barrelPivot.localRotation, Quaternion.Euler(pitch, 0f, 0f), pitchSpeed * dt);
    }

    void Fire(Vector3 direction, float range)
    {
        Transform t = projectilePool.Count > 0 ? projectilePool.Pop() : CreateProjectile();
        t.position = Muzzle.position;
        nextMuzzle++;
        t.rotation = Quaternion.LookRotation(direction);
        t.gameObject.SetActive(true);
        shots.Add(new Shot
        {
            transform = t,
            velocity = direction * projectileSpeed,
            life = range * 1.2f / projectileSpeed + 0.1f,
            damage = stats.Damage,
        });
        recoil = 1f;
    }

    void UpdateShots(float dt, BugManager bugs, HiveSystem hives)
    {
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            Shot s = shots[i];
            Vector3 from = s.transform.position;
            Vector3 to = from + s.velocity * dt;
            s.life -= dt;

            BugManager.Bug hit = bugs.SweepTest(from, to, projectileRadius);
            BugGroup hitStructure = hit == null && hives != null ? hives.SweepStructures(from, to, projectileRadius) : null;
            if (hit != null) bugs.Damage(hit, s.damage);
            else if (hitStructure != null) hives.DamageStructure(hitStructure, s.damage);

            if (hit != null || hitStructure != null || s.life <= 0f || to.y < bugs.GroundHeight(to))
            {
                s.transform.gameObject.SetActive(false);
                projectilePool.Push(s.transform);
                shots[i] = shots[shots.Count - 1];
                shots.RemoveAt(shots.Count - 1);
                continue;
            }
            s.transform.position = to;
        }
    }

    Transform CreateProjectile()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Projectile";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(projectileRoot, false);
        go.transform.localScale = new Vector3(0.2f, 0.2f, 0.9f);
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = projectileMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
