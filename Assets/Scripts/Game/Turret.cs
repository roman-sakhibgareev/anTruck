using System.Collections.Generic;
using UnityEngine;

// Auto turret: picks the nearest bug in range, turns toward it (360° yaw + limited pitch)
// and fires pooled projectiles once roughly aimed. Stats come from TruckStats.
public class Turret : MonoBehaviour
{
    public TruckStats stats;
    public Transform yawPivot;
    public Transform barrelPivot;
    public Transform barrel;
    public Transform muzzle;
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
    float retargetTimer;
    float cooldown;
    float recoil;
    Vector3 barrelRestPos;
    Transform projectileRoot;

    void Awake()
    {
        barrelRestPos = barrel.localPosition;
        projectileRoot = new GameObject("Projectiles").transform;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        var bugs = BugManager.Instance;
        float range = stats.Range;

        if (target != null && (!target.alive || FlatDistance(target.position, yawPivot.position) > range))
            target = null;

        retargetTimer -= dt;
        if (target == null && retargetTimer <= 0f)
        {
            target = bugs.FindNearest(yawPivot.position, range);
            retargetTimer = retargetInterval;
        }

        cooldown = Mathf.Max(0f, cooldown - dt);
        if (target != null)
        {
            Vector3 aimPoint = target.position;
            Aim(aimPoint, dt);
            // Only the horizontal aim gates firing: the projectile flies straight at the target
            // anyway, and bugs hugging the truck can be below the barrel's pitch limit.
            Vector3 toTarget = aimPoint - muzzle.position;
            Vector3 flatForward = Vector3.ProjectOnPlane(muzzle.forward, Vector3.up);
            Vector3 flatToTarget = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            if (cooldown <= 0f && Vector3.Angle(flatForward, flatToTarget) < aimTolerance)
            {
                Fire(toTarget.normalized, range);
                cooldown += 1f / stats.FireRate;
            }
        }

        recoil = Mathf.MoveTowards(recoil, 0f, dt * 6f);
        barrel.localPosition = barrelRestPos - Vector3.forward * (recoil * recoilDistance);

        UpdateShots(dt, bugs);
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
        t.position = muzzle.position;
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

    void UpdateShots(float dt, BugManager bugs)
    {
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            Shot s = shots[i];
            Vector3 from = s.transform.position;
            Vector3 to = from + s.velocity * dt;
            s.life -= dt;

            BugManager.Bug hit = bugs.SweepTest(from, to, projectileRadius);
            if (hit != null) bugs.Damage(hit, s.damage);

            if (hit != null || s.life <= 0f || to.y < bugs.GroundHeight(to))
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
