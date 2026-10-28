using System;
using System.Collections.Generic;
using UnityEngine;

// Gun trailers behind the truck (Docs/Design/TRAILERS.md, EXPERIMENTAL). Up to Max trailers form a
// road-train: the first hangs on the truck's rear hook, the second on the first one's rear coupling.
// A trailer is NOT a rigid body: its pose is solved every frame from the hitch point (a rigid
// drawbar and an axle that only rolls along the trailer's heading, so it cuts corners like a real
// one and swings behind the truck). Its mass and rolling resistance act on the truck as a force at
// the hitch (see FixedUpdate). Trailers have no colliders: ants pass through them, they pass
// through scenery. Each carries one gun socket ("Sock_TrailerGun") that TruckWeapons exposes as an
// extra mount after the truck's own mounts.
public class TruckTrailers : MonoBehaviour
{
    public const int Max = 2;
    public const string ResourcePath = "Trailer/TR_Gun_Trailer";
    public static readonly int[] Prices = { 1200, 3300 };

    public const float BaseMassKg = 450f;      // empty trailer
    public const float GunMassKg = 220f;       // a gun and its ammo box (any weapon, first guess)

    class Trailer
    {
        public GameObject root;
        public Transform hitch, hitchRear, socket;
        public Transform[] wheels = new Transform[0];
        public float length;                    // axle to hitch, horizontal, m
        public float hitchHeight;               // hitch above the axle ground point, m
        public Vector3 axle;                    // world, axle ground point
        public Vector3 heading = Vector3.forward;   // unit, XZ, axle -> hitch
        public float pitch, roll, groundY;      // smoothed
        public Vector3 velocity, acceleration;  // smoothed, world XZ (drives the hitch force)
        public Vector3 lastAxle;
        public bool hasLast;
        public float mass;
    }

    readonly List<Trailer> trailers = new List<Trailer>();
    TruckEntity entity;
    Rigidbody body;
    CarController car;
    Vector3 lastTruckPos;
    bool hasTruckPos, needSnap = true;
    bool wasAlive = true;
    Transform holder;
    static GameObject prefab;
    static bool prefabLooked;
    // Force the trailers put on the truck, refreshed every frame, applied every physics step.
    Vector3 hitchForce, hitchPoint;

    public int Count => trailers.Count;
    public event Action Changed;

    // Sum of trailer masses, kg (including guns).
    public float TotalMass
    {
        get
        {
            float m = 0f;
            foreach (var t in trailers) m += t.mass;
            return m;
        }
    }

    public string Report()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"trailers {trailers.Count}, mass {TotalMass:0} kg, force {hitchForce.magnitude:0} N");
        for (int i = 0; i < trailers.Count; i++)
        {
            var t = trailers[i];
            float angle = Vector3.SignedAngle(i == 0 ? Flat(transform.forward) : trailers[i - 1].heading, t.heading, Vector3.up);
            sb.Append($" | T{i + 1} angle {angle:0.#} pitch {t.pitch:0.#} roll {t.roll:0.#} at {t.root.transform.position}");
        }
        return sb.ToString();
    }

    void Awake()
    {
        entity = GetComponent<TruckEntity>();
        body = GetComponent<Rigidbody>();
        car = GetComponent<CarController>();
    }

    void OnDestroy()
    {
        if (holder != null) Destroy(holder.gameObject);
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
    }

    public Transform RootOf(int index) => trailers[index].root.transform;
    public float LengthOf(int index) => trailers[index].length;

    // Truck-local z of a trailer's axle with the train straight behind the truck.
    public float NominalAxleZ(int index, float pintleZ)
    {
        float z = pintleZ;
        for (int i = 0; i <= index; i++)
        {
            z -= trailers[i].length;
            if (i < index)
            {
                var t = trailers[i];
                z -= t.hitchRear != null ? -t.root.transform.InverseTransformPoint(t.hitchRear.position).z : 1.5f;
            }
        }
        return z;
    }

    // Local hook of the truck (TruckSpec.pintle) in world space.
    Vector3 TruckHook()
    {
        var spec = TruckSpecs.Get(entity != null && entity.Chassis != null ? entity.Chassis.Current : null);
        return transform.TransformPoint(spec.pintle);
    }

    // ---------- Building ----------

    // Sets how many trailers hang behind the truck (0..Max); existing ones are kept.
    public void SetCount(int n)
    {
        n = Mathf.Clamp(n, 0, Max);
        if (n == trailers.Count) return;
        if (holder == null)
        {
            holder = new GameObject("Trailers_" + name).transform;
        }
        while (trailers.Count > n)
        {
            var last = trailers[trailers.Count - 1];
            if (last.root != null) Destroy(last.root);
            trailers.RemoveAt(trailers.Count - 1);
        }
        while (trailers.Count < n) trailers.Add(Build(trailers.Count));
        needSnap = true;
        PushMounts();
        RefreshMass();
        Changed?.Invoke();
    }

    // The gun sockets go to TruckWeapons as extra mounts (after the truck's own).
    void PushMounts()
    {
        var weapons = GetComponent<TruckWeapons>();
        if (weapons == null) return;
        var sockets = new Transform[trailers.Count];
        for (int i = 0; i < sockets.Length; i++) sockets[i] = trailers[i].socket;
        weapons.SetTrailerMounts(sockets);
    }

    Trailer Build(int index)
    {
        if (!prefabLooked) { prefab = Resources.Load<GameObject>(ResourcePath); prefabLooked = true; }
        var t = new Trailer();
        GameObject go;
        if (prefab != null)
        {
            go = Instantiate(prefab, holder);
            go.name = "Trailer" + (index + 1);
            // The FBX may carry an extra wrapper: find the named nodes anywhere below.
            t.hitch = TruckWeapons.FindDeep(go.transform, "Hitch");
            t.hitchRear = TruckWeapons.FindDeep(go.transform, "Hitch_Rear");
            t.socket = TruckWeapons.FindDeep(go.transform, "Sock_TrailerGun");
            var wl = TruckWeapons.FindDeep(go.transform, "Wheel_L");
            var wr = TruckWeapons.FindDeep(go.transform, "Wheel_R");
            var list = new List<Transform>();
            if (wl != null) list.Add(wl);
            if (wr != null) list.Add(wr);
            t.wheels = list.ToArray();
        }
        else
        {
            go = BuildPlaceholder(index, t);
        }
        t.root = go;
        foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        // Lengths from the model, relative to the trailer root (axle ground point).
        Vector3 h = go.transform.InverseTransformPoint(t.hitch.position);
        t.length = Mathf.Max(1f, h.z);
        t.hitchHeight = h.y;
        return t;
    }

    // Boxes when the FBX is missing: same sockets and sizes as the Blender model.
    GameObject BuildPlaceholder(int index, Trailer t)
    {
        var go = new GameObject("Trailer" + (index + 1));
        go.transform.SetParent(holder, false);
        Transform Box(string n, Vector3 pos, Vector3 size)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(b.GetComponent<Collider>());
            b.name = n;
            b.transform.SetParent(go.transform, false);
            b.transform.localPosition = pos;
            b.transform.localScale = size;
            return b.transform;
        }
        Box("Deck", new Vector3(0f, 0.62f, 0.05f), new Vector3(1.66f, 0.12f, 2.5f));
        Box("Bar", new Vector3(0f, 0.52f, 1.9f), new Vector3(0.3f, 0.09f, 1.6f));
        var wl = Box("Wheel_L", new Vector3(-0.97f, 0.42f, 0f), new Vector3(0.26f, 0.84f, 0.84f));
        var wr = Box("Wheel_R", new Vector3(0.97f, 0.42f, 0f), new Vector3(0.26f, 0.84f, 0.84f));
        t.wheels = new[] { wl, wr };
        Transform Point(string n, Vector3 pos)
        {
            var p = new GameObject(n).transform;
            p.SetParent(go.transform, false);
            p.localPosition = pos;
            return p;
        }
        t.hitch = Point("Hitch", new Vector3(0f, 0.55f, 2.62f));
        t.hitchRear = Point("Hitch_Rear", new Vector3(0f, 0.52f, -1.5f));
        t.socket = Point("Sock_TrailerGun", new Vector3(0f, 0.69f, -0.1f));
        return go;
    }

    // Trailer masses: the frame plus the gun on it (WorldActions / the loadout say whether there is one).
    public void RefreshMass()
    {
        var loadout = GetComponent<TruckLoadout>();
        int truckMounts = GetComponent<TruckWeapons>().TruckMountCount;
        var tuning = DriveTuning.Instance;
        for (int i = 0; i < trailers.Count; i++)
        {
            bool gun = loadout != null && loadout.GetWeapon(truckMounts + i) != null;
            trailers[i].mass = (BaseMassKg + (gun ? GunMassKg : 0f)) * tuning.trailerMassScale;
        }
    }

    // ---------- Pose ----------

    void LateUpdate()
    {
        if (trailers.Count == 0 || entity == null) return;
        bool alive = entity.IsAlive;
        if (holder != null && holder.gameObject.activeSelf != alive) holder.gameObject.SetActive(alive);
        if (!alive) { wasAlive = false; return; }
        if (!wasAlive) { wasAlive = true; needSnap = true; }
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (Time.frameCount % 30 == 0) RefreshMass();   // the F3 mass slider acts live

        // A jump (respawn, garage pad) puts the trailers straight behind the truck.
        if (hasTruckPos && (transform.position - lastTruckPos).sqrMagnitude > 36f) needSnap = true;
        lastTruckPos = transform.position;
        hasTruckPos = true;

        Vector3 prevHeading = Flat(transform.forward);
        Vector3 hook = TruckHook();
        float maxAngle = DriveTuning.Instance.trailerMaxAngle;
        for (int i = 0; i < trailers.Count; i++)
        {
            var t = trailers[i];
            Solve(t, hook, prevHeading, maxAngle, needSnap, dt);
            prevHeading = t.heading;
            hook = t.hitchRear != null ? t.hitchRear.position : t.root.transform.position;
        }
        needSnap = false;
        UpdateHitchForce(dt);
    }

    void Solve(Trailer t, Vector3 hook, Vector3 parentHeading, float maxAngleDeg, bool snap, float dt)
    {
        Vector3 hookFlat = new Vector3(hook.x, 0f, hook.z);
        Vector3 axleFlat = new Vector3(t.axle.x, 0f, t.axle.z);
        float roll = 0f;
        if (snap || t.length <= 0f)
        {
            t.heading = parentHeading;
            axleFlat = hookFlat - parentHeading * t.length;
            t.groundY = hook.y - t.hitchHeight;
            t.pitch = t.roll = 0f;
            t.hasLast = false;
            t.velocity = t.acceleration = Vector3.zero;
        }
        else
        {
            // Rigid drawbar: the axle only rolls along the heading; solve the roll distance s so that
            // the hook stays exactly 'length' away.
            Vector3 d = hookFlat - axleFlat;
            Vector3 f = t.heading;
            float along = Vector3.Dot(d, f);
            Vector3 perp = d - f * along;
            float pm = perp.magnitude;
            float roomSq = t.length * t.length - pm * pm;
            float s;
            if (roomSq <= 0f)
            {
                // The hook outran the bar (a teleport or a very fast flick): pull the axle after it.
                s = along;
                axleFlat = hookFlat - (hookFlat - axleFlat).normalized * t.length;
            }
            else
            {
                s = along - Mathf.Sqrt(roomSq);
                axleFlat += f * s;
            }
            Vector3 toHook = hookFlat - axleFlat;
            t.heading = toHook.sqrMagnitude > 1e-6f ? toHook.normalized : parentHeading;
            // Jack-knife limit: the trailer may not fold more than maxAngle against what pulls it.
            float angle = Vector3.SignedAngle(parentHeading, t.heading, Vector3.up);
            if (Mathf.Abs(angle) > maxAngleDeg)
            {
                t.heading = Quaternion.AngleAxis(Mathf.Sign(angle) * maxAngleDeg, Vector3.up) * parentHeading;
                axleFlat = hookFlat - t.heading * t.length;
            }
            // Wheels roll by the distance the axle went.
            float travelled = Vector3.Dot(axleFlat - new Vector3(t.axle.x, 0f, t.axle.z), t.heading);
            SpinWheels(t, travelled);
        }

        // Ground under the axle and at both wheels (for height, pitch and roll).
        Vector3 right = Vector3.Cross(Vector3.up, t.heading);
        float gCenter = Ground(axleFlat, hook.y, t.groundY);
        float gLeft = Ground(axleFlat - right * 0.9f, hook.y, gCenter);
        float gRight = Ground(axleFlat + right * 0.9f, hook.y, gCenter);
        float targetY = (gLeft + gRight) * 0.5f;
        float targetPitch = Mathf.Atan2((hook.y - t.hitchHeight) - targetY, t.length) * Mathf.Rad2Deg;
        float targetRoll = Mathf.Atan2(gRight - gLeft, 1.8f) * Mathf.Rad2Deg;
        float k = snap ? 1f : 1f - Mathf.Exp(-dt * 10f);
        t.groundY = Mathf.Lerp(t.groundY, targetY, k);
        t.pitch = Mathf.Lerp(t.pitch, targetPitch, k);
        roll = Mathf.Lerp(t.roll, targetRoll, k);
        t.roll = roll;

        Vector3 newAxle = new Vector3(axleFlat.x, t.groundY, axleFlat.z);
        // Velocity / acceleration of the axle for the hitch force (smoothed).
        if (t.hasLast && dt > 0f)
        {
            Vector3 v = (newAxle - t.lastAxle) / dt;
            v.y = 0f;
            Vector3 vNew = Vector3.Lerp(t.velocity, v, 1f - Mathf.Exp(-dt * 8f));
            Vector3 a = (vNew - t.velocity) / dt;
            if (a.sqrMagnitude > 64f) a = a.normalized * 8f;   // a jack-knife clamp or a teleport is not real acceleration
            t.acceleration = Vector3.Lerp(t.acceleration, a, 1f - Mathf.Exp(-dt * 6f));
            t.velocity = vNew;
        }
        t.lastAxle = newAxle;
        t.hasLast = true;
        t.axle = newAxle;

        Quaternion rot = Quaternion.LookRotation(t.heading, Vector3.up) * Quaternion.Euler(-t.pitch, 0f, t.roll);
        t.root.transform.SetPositionAndRotation(newAxle, rot);
    }

    void SpinWheels(Trailer t, float distance)
    {
        if (Mathf.Abs(distance) < 1e-4f) return;
        float deg = distance / 0.42f * Mathf.Rad2Deg;
        foreach (var w in t.wheels)
            if (w != null) w.Rotate(t.root.transform.right, deg, Space.World);
    }

    // Terrain / floor height at a point; 'fallback' when there is none or it is a wall top.
    float Ground(Vector3 p, float hookY, float fallback)
    {
        Vector3 origin = new Vector3(p.x, Mathf.Max(hookY, fallback) + 1.2f, p.z);
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
            return Mathf.Clamp(hit.point.y, hookY - 2.5f, hookY + 0.7f);
        var terrain = Terrain.activeTerrain;
        if (terrain != null) return terrain.SampleHeight(p) + terrain.transform.position.y;
        return fallback;
    }

    // ---------- Force on the truck ----------

    // The trailer's inertia and rolling resistance pull at the hook: backwards when the truck
    // accelerates, forwards when it brakes, sideways while it turns. Computed here, applied in FixedUpdate.
    void UpdateHitchForce(float dt)
    {
        if (trailers.Count == 0 || car == null) { hitchForce = Vector3.zero; return; }
        var tuning = DriveTuning.Instance;
        var first = trailers[0];
        Vector3 f = first.heading;
        Vector3 rightDir = Vector3.Cross(Vector3.up, f);
        Surface surf = car.SurfaceUnder(2);
        float roll = tuning.RollOf(surf, car.Tire) * tuning.trailerDragScale;
        float mass = 0f;
        Vector3 inertia = Vector3.zero;
        float rolling = 0f;
        foreach (var t in trailers)
        {
            mass += t.mass;
            inertia += t.acceleration * t.mass;
            float speed = t.velocity.magnitude;
            rolling += t.mass * 9.81f * roll * Mathf.Clamp01(speed);
        }
        // Along the drawbar: what it takes to speed the trailers up plus rolling resistance (opposite to travel).
        float vAlong = Vector3.Dot(first.velocity, f);
        float along = Vector3.Dot(inertia, f) + rolling * Mathf.Sign(vAlong);
        float lateral = Vector3.Dot(inertia, rightDir) * 0.3f;
        float cap = mass * 9.81f * 0.3f;
        along = Mathf.Clamp(along, -cap, cap);
        lateral = Mathf.Clamp(lateral, -cap * 0.5f, cap * 0.5f);
        Vector3 target = -f * along - rightDir * lateral;
        hitchForce = Vector3.Lerp(hitchForce, target, 1f - Mathf.Exp(-dt * 10f));
        hitchPoint = TruckHook();
    }

    void FixedUpdate()
    {
        if (trailers.Count == 0 || body == null || body.isKinematic || !entity.IsAlive) return;
        if (hitchForce.sqrMagnitude < 1e-4f) return;
        body.AddForceAtPosition(hitchForce, hitchPoint);
    }

    // Is any trailer inside the box (the gate stays open while one is in it)?
    public bool Overlaps(Bounds bounds)
    {
        foreach (var t in trailers)
        {
            if (t.root == null) continue;
            if (bounds.Contains(t.root.transform.position) || bounds.Contains(t.hitch.position) || bounds.Contains(t.hitchRear.position))
                return true;
        }
        return false;
    }

    // Test aid: put the trailers straight behind the truck.
    public void Straighten() => needSnap = true;
}
