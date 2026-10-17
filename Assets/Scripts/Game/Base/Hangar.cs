using System.Collections.Generic;
using UnityEngine;

// The garage: a big hangar inside the base. The truck drives in through the sliding doors and
// parks on the turntable; E opens the 3D upgrade view (GarageView), whose camera orbits the
// truck inside the hall. Built at runtime like the walls: from the Blender models (objects
// found by name, see Docs/Blender/HANGAR_BASE_BRIEF.md) or from placeholder boxes while they
// are missing. Colliders are boxes from the dimensions below either way. Door leaves slide
// apart while a truck is near the door. Walls and roof between the camera and the local truck
// switch to shadows-only, so the truck stays visible inside from any camera angle.
public class Hangar : MonoBehaviour
{
    [Header("Dimensions (hangar-local, metres; door at +Z)")]
    public Vector3 outerSize = new Vector3(24f, 10f, 30f);
    public float wallThickness = 0.4f;
    public float doorWidth = 12f;
    public float doorHeight = 9f;
    public float turntableRadius = 5.5f;
    [Tooltip("Where the truck parks (turntable centre), facing the door.")]
    public Vector3 spotLocal = new Vector3(0f, 0f, -3f);

    [Header("Door")]
    public float doorOpenSpeed = 9f; // 3x the old doorSpeed 3 m/s; renamed because the scene serialized 3
    [Tooltip("A truck within this distance of the door opening (inside or outside) opens it when no enemies are near.")]
    public float doorApproachDepth = 28f; // renamed from doorTriggerDistance (14): the scene serialized the old value
    [Tooltip("The depth grows by truck speed (m/s) x this many seconds.")]
    public float doorLeadSeconds = 1.5f;
    [Tooltip("The door stays open this long after the last truck left the zone.")]
    public float doorCloseDelay = 2.5f;
    [Tooltip("Ants within this many metres of the door (or inside the base walls) lock it.")]
    public float doorEnemyRadius = 40f;
    [Tooltip("E next to a locked door keeps it open this long (seconds), enemies or not.")]
    public float doorManualSeconds = 8f;
    float doorHoldTimer, doorEnemyTimer, doorManualTimer;
    bool doorLocked;
    BaseController baseCtl;

    [Header("Models (Assets/Models/Base/Hangar); placeholders when empty")]
    public GameObject[] models = new GameObject[0];
    public Material wallMaterial, floorMaterial, doorMaterial, roofMaterial, accentMaterial, lampMaterial;

    [Header("Lights")]
    public Color lightColor = new Color(1f, 0.92f, 0.78f);
    public float lightIntensity = 6f;
    public float lightRange = 16f;

    Transform doorL, doorR;
    Rigidbody doorBodyL, doorBodyR;
    Vector3 doorClosedL, doorClosedR;
    float doorOpen;
    Transform spot;
    readonly List<Renderer> cutaway = new List<Renderer>();
    readonly HashSet<Renderer> hidden = new HashSet<Renderer>();
    float sunBaseIntensity = -1f, sunFade;
    bool sunFaded;

    public Transform Spot => spot;
    public float DoorOpen => doorOpen;
    // Inside the walls, world space (the hangar is never rotated off the world axes in yaw steps other than 0/90).
    public Bounds InteriorBounds
    {
        get
        {
            var size = new Vector3(outerSize.x - wallThickness * 2f, outerSize.y, outerSize.z - wallThickness * 2f);
            var b = new Bounds(transform.TransformPoint(new Vector3(0f, outerSize.y * 0.5f, 0f)), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
                b.Encapsulate(transform.TransformPoint(Vector3.Scale(c, size) + Vector3.up * outerSize.y * 0.5f));
            }
            return b;
        }
    }

    public bool IsInside(Vector3 world)
    {
        Vector3 l = transform.InverseTransformPoint(world);
        return Mathf.Abs(l.x) < outerSize.x * 0.5f - wallThickness && Mathf.Abs(l.z) < outerSize.z * 0.5f - wallThickness;
    }

    void Awake()
    {
        Build();
        TyreTracks.RegisterNoTrackZone(InteriorBounds);
    }

    // ---------- Building ----------

    void Build()
    {
        var visuals = new GameObject("Visuals").transform;
        visuals.SetParent(transform, false);
        bool fromModels = false;
        foreach (var m in models)
        {
            if (m == null) continue;
            var go = Instantiate(m, visuals, false);
            go.name = m.name;
            fromModels = true;
        }
        if (!fromModels) BuildPlaceholder(visuals);

        float hx = outerSize.x * 0.5f, hz = outerSize.z * 0.5f, h = outerSize.y, t = wallThickness;
        var colliders = new GameObject("Colliders").transform;
        colliders.SetParent(transform, false);
        // The model's COL_<name> empties are boxes (scale = half size); without them, the walls only.
        bool authored = false;
        foreach (var c in GetComponentsInChildren<Transform>())
        {
            if (!c.name.StartsWith("COL_")) continue;
            authored = true;
            var go = new GameObject(c.name);
            go.transform.SetParent(colliders, false);
            go.transform.SetPositionAndRotation(c.position, c.rotation);
            go.AddComponent<BoxCollider>().size = c.localScale * 2f;
        }
        if (!authored)
        {
            ColliderBox(colliders, "Back", new Vector3(0f, h * 0.5f, -hz + t * 0.5f), new Vector3(outerSize.x, h, t));
            ColliderBox(colliders, "Left", new Vector3(-hx + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, outerSize.z));
            ColliderBox(colliders, "Right", new Vector3(hx - t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, outerSize.z));
            float side = (outerSize.x - doorWidth) * 0.5f;
            ColliderBox(colliders, "FrontL", new Vector3(-hx + side * 0.5f, h * 0.5f, hz - t * 0.5f), new Vector3(side, h, t));
            ColliderBox(colliders, "FrontR", new Vector3(hx - side * 0.5f, h * 0.5f, hz - t * 0.5f), new Vector3(side, h, t));
        }
        // Wheels ride on the modelled floor slab and the turntable (a ramped disc), not through them.
        foreach (var name in new[] { "Hangar_Floor", "Hangar_Turntable" })
        {
            var part = fromModels ? FindPart(name) : null;
            // The base Pad (top at y = 0.06) runs under the hangar; the slab's top is at the same
            // height, so the two grey surfaces z-fought. Lift slab and turntable clear of it.
            if (part != null) part.position += Vector3.up * 0.02f;
            var mf = part != null ? part.GetComponent<MeshFilter>() : null;
            if (mf != null && mf.sharedMesh != null && part.GetComponent<Collider>() == null)
                part.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        }

        doorL = FindPart("Hangar_Door_L");
        doorR = FindPart("Hangar_Door_R");
        SetupDoor(doorL, out doorBodyL, out doorClosedL);
        SetupDoor(doorR, out doorBodyR, out doorClosedR);

        var marker = FindPart("Hangar_Spot");
        spot = new GameObject("Spot").transform;
        spot.SetParent(transform, false);
        spot.localPosition = marker != null ? transform.InverseTransformPoint(marker.position) : spotLocal;
        spot.localRotation = Quaternion.identity;

        foreach (var name in new[] { "Hangar_Roof", "Hangar_Wall_Back", "Hangar_Wall_L", "Hangar_Wall_R", "Hangar_Wall_Front", "Hangar_DoorRail", "Hangar_Crane", "Hangar_Lamps" })
        {
            var part = FindPart(name);
            if (part != null) cutaway.AddRange(part.GetComponentsInChildren<Renderer>());
        }
        if (doorL != null) cutaway.AddRange(doorL.GetComponentsInChildren<Renderer>());
        if (doorR != null) cutaway.AddRange(doorR.GetComponentsInChildren<Renderer>());

        BuildLights();
    }

    Transform FindPart(string name) => TruckWeapons.FindDeep(transform, name);

    void SetupDoor(Transform door, out Rigidbody body, out Vector3 closed)
    {
        body = null;
        closed = Vector3.zero;
        if (door == null) return;
        closed = transform.InverseTransformPoint(door.position);
        var box = door.GetComponent<BoxCollider>();
        if (box == null)
        {
            // Leaf box in its own space from the mesh bounds.
            box = door.gameObject.AddComponent<BoxCollider>();
            var mf = door.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                box.center = mf.sharedMesh.bounds.center;
                box.size = mf.sharedMesh.bounds.size;
            }
        }
        body = door.gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
    }

    void ColliderBox(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var box = go.AddComponent<BoxCollider>();
        box.center = center;
        box.size = size;
    }

    void BuildLights()
    {
        var markers = new List<Vector3>();
        for (int i = 1; i <= 16; i++)
        {
            var m = FindPart("Hangar_Light_" + i);
            if (m != null) markers.Add(transform.InverseTransformPoint(m.position));
        }
        if (markers.Count == 0)
        {
            // Two rows of three over the hall.
            float y = outerSize.y - 2.2f;
            foreach (float x in new[] { -5.5f, 5.5f })
                foreach (float z in new[] { -9f, -1f, 7f })
                    markers.Add(new Vector3(x, y, z));
        }
        var root = new GameObject("Lights").transform;
        root.SetParent(transform, false);
        foreach (var p in markers)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(root, false);
            go.transform.localPosition = p + Vector3.down * 0.3f;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = lightColor;
            light.intensity = lightIntensity;
            light.range = lightRange;
            light.shadows = LightShadows.None;
        }
    }

    // Boxes in the hangar layout while the Blender models are missing; same object names.
    void BuildPlaceholder(Transform root)
    {
        float hx = outerSize.x * 0.5f, hz = outerSize.z * 0.5f, h = outerSize.y, t = wallThickness;
        var wall = wallMaterial;
        Box(root, "Hangar_Floor", new Vector3(0f, 0.06f, 0f), new Vector3(outerSize.x, 0.04f, outerSize.z), floorMaterial);
        Box(root, "Hangar_Wall_Back", new Vector3(0f, h * 0.5f, -hz + t * 0.5f), new Vector3(outerSize.x, h, t), wall);
        Box(root, "Hangar_Wall_L", new Vector3(-hx + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, outerSize.z), wall);
        Box(root, "Hangar_Wall_R", new Vector3(hx - t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, outerSize.z), wall);
        var front = new GameObject("Hangar_Wall_Front").transform;
        front.SetParent(root, false);
        float side = (outerSize.x - doorWidth) * 0.5f;
        Box(front, "Left", new Vector3(-hx + side * 0.5f, h * 0.5f, hz - t * 0.5f), new Vector3(side, h, t), wall);
        Box(front, "Right", new Vector3(hx - side * 0.5f, h * 0.5f, hz - t * 0.5f), new Vector3(side, h, t), wall);
        Box(front, "Lintel", new Vector3(0f, (h + doorHeight) * 0.5f, hz - t * 0.5f), new Vector3(doorWidth, h - doorHeight, t), wall);

        // Low gable roof: two slabs.
        var roof = new GameObject("Hangar_Roof").transform;
        roof.SetParent(root, false);
        float rise = 2.2f, halfSpan = hx + 0.4f;
        float slope = Mathf.Atan2(rise, halfSpan) * Mathf.Rad2Deg;
        float slab = Mathf.Sqrt(rise * rise + halfSpan * halfSpan);
        foreach (float s in new[] { -1f, 1f })
        {
            var r = Box(roof, s < 0f ? "West" : "East", new Vector3(s * halfSpan * 0.5f, h + rise * 0.5f, 0f), new Vector3(slab, 0.25f, outerSize.z + 0.8f), roofMaterial);
            r.transform.localRotation = Quaternion.Euler(0f, 0f, -s * slope);
        }
        // Gable triangles approximated by a stepped fill front and back.
        for (int i = 0; i < 4; i++)
        {
            float k = (i + 0.5f) / 4f;
            float w = outerSize.x * (1f - k);
            float y = h + rise * k;
            Box(roof, "GableF" + i, new Vector3(0f, y - rise / 8f, hz - t * 0.5f), new Vector3(w, rise / 4f, t), wall);
            Box(roof, "GableB" + i, new Vector3(0f, y - rise / 8f, -hz + t * 0.5f), new Vector3(w, rise / 4f, t), wall);
        }

        // Door leaves: closed, meeting in the middle just outside the front wall.
        float leaf = doorWidth * 0.5f + 0.05f;
        foreach (float s in new[] { -1f, 1f })
        {
            Box(root, s < 0f ? "Hangar_Door_L" : "Hangar_Door_R", new Vector3(s * leaf * 0.5f, (doorHeight + 0.1f) * 0.5f, hz + 0.2f),
                new Vector3(leaf, doorHeight + 0.1f, 0.25f), doorMaterial);
        }
        Box(root, "Hangar_DoorRail", new Vector3(0f, doorHeight + 0.25f, hz + 0.25f), new Vector3(outerSize.x, 0.25f, 0.3f), accentMaterial);

        var table = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        table.name = "Hangar_Turntable";
        Destroy(table.GetComponent<Collider>());
        table.transform.SetParent(root, false);
        table.transform.localPosition = spotLocal + Vector3.up * 0.05f;
        table.transform.localScale = new Vector3(turntableRadius * 2f, 0.03f, turntableRadius * 2f);
        if (accentMaterial != null) table.GetComponent<Renderer>().sharedMaterial = accentMaterial;

        // Crane beam across the hall and a few wall-side blocks (benches, drums).
        var crane = new GameObject("Hangar_Crane").transform;
        crane.SetParent(root, false);
        Box(crane, "Beam", new Vector3(0f, 8.6f, -6f), new Vector3(outerSize.x - 1f, 0.6f, 0.7f), accentMaterial);
        Box(crane, "Hoist", new Vector3(2f, 8.1f, -6f), new Vector3(0.9f, 0.6f, 0.9f), doorMaterial);
        var props = new GameObject("Hangar_Props").transform;
        props.SetParent(root, false);
        for (int i = 0; i < 4; i++)
        {
            Box(props, "BenchL" + i, new Vector3(-hx + 1.2f, 0.5f, -11f + i * 5f), new Vector3(1.6f, 1f, 3f), doorMaterial);
            Box(props, "BenchR" + i, new Vector3(hx - 1.2f, 0.5f, -11f + i * 5f), new Vector3(1.6f, 1f, 3f), doorMaterial);
        }
        var lamps = new GameObject("Hangar_Lamps").transform;
        lamps.SetParent(root, false);
        foreach (float x in new[] { -5.5f, 5.5f })
            foreach (float z in new[] { -9f, -1f, 7f })
                Box(lamps, "Lamp", new Vector3(x, h - 2.2f, z), new Vector3(0.8f, 0.25f, 0.8f), lampMaterial);
    }

    static GameObject Box(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    // ---------- Frame ----------

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt > 0f) UpdateDoor(dt);
        UpdateCutaway();
        UpdateSun(dt);
    }

    // The roof shadows the whole hall from the sun, but the shadow map shimmers there (stripy light
    // patches popping in while the camera moves). Inside, the sun fades out and the hall lamps light it.
    void UpdateSun(float dt)
    {
        var sun = RenderSettings.sun;
        var cam = Camera.main;
        if (sun == null || cam == null) return;
        if (sunBaseIntensity < 0f) sunBaseIntensity = sun.intensity;
        // The garage camera often sits behind the walls, so the truck counts too.
        var game = GameManager.Instance;
        var local = game != null ? game.LocalTruck : null;
        bool inside = IsInside(cam.transform.position) || (local != null && IsInside(local.transform.position));
        sunFade = Mathf.MoveTowards(sunFade, inside ? 1f : 0f, dt / 0.4f);
        // With the day-night cycle running, it owns the sun's intensity and applies this fade itself.
        if (DayNightCycle.Instance != null) { DayNightCycle.Instance.IndoorFade = sunFade; return; }
        if (sunFade > 0f || sunFaded)
        {
            sun.intensity = Mathf.Lerp(sunBaseIntensity, sunBaseIntensity * 0.45f, sunFade); // not 0: the procedural sky is tinted by the sun light
            sunFaded = sunFade > 0f;
        }
        else sunBaseIntensity = sun.intensity;
    }

    void OnDisable()
    {
        if (sunFaded && RenderSettings.sun != null) RenderSettings.sun.intensity = sunBaseIntensity;
    }

    void UpdateDoor(float dt)
    {
        bool want = false;
        Vector3 doorCenter = new Vector3(0f, 0f, outerSize.z * 0.5f);
        doorEnemyTimer -= dt;
        if (doorEnemyTimer <= 0f) RefreshDoorLock(doorCenter);
        if (doorManualTimer > 0f) { doorManualTimer -= dt; want = true; }
        foreach (var truck in TruckEntity.All)
        {
            if (!truck.IsAlive) continue;
            Vector3 l = transform.InverseTransformPoint(truck.transform.position) - doorCenter;
            float speed = truck.Car != null ? truck.Car.SpeedKmh / 3.6f : 0f;
            float margin = doorOpen > 0f ? 2f : 0f; // no flicker on the zone edge while moving
            bool near = Mathf.Abs(l.x) < doorWidth * 0.5f + 4f + speed * 0.25f + margin
                && Mathf.Abs(l.z) < doorApproachDepth + speed * doorLeadSeconds + margin;
            // A truck standing in the doorway keeps it open even when locked (never crush it).
            bool inDoorway = Mathf.Abs(l.x) < doorWidth * 0.5f + 1f && Mathf.Abs(l.z) < 4f;
            if (inDoorway || (near && !doorLocked)) want = true;
        }
        if (want) doorHoldTimer = doorCloseDelay;
        else { doorHoldTimer -= dt; want = doorHoldTimer > 0f; }
        float leaf = doorWidth * 0.5f + 0.05f;
        doorOpen = Mathf.MoveTowards(doorOpen, want ? 1f : 0f, doorOpenSpeed / leaf * dt);
        MoveLeaf(doorL, doorBodyL, doorClosedL, leaf);
        MoveLeaf(doorR, doorBodyR, doorClosedR, leaf);
    }

    // The door is locked by enemies and the truck (outside the garage) stands in its approach zone: HUD shows "E - open".
    public bool CanManualOpen(TruckEntity truck)
    {
        if (truck == null || !truck.IsAlive || !doorLocked || doorOpen > 0.05f || truck.InGarage) return false;
        Vector3 l = transform.InverseTransformPoint(truck.transform.position) - new Vector3(0f, 0f, outerSize.z * 0.5f);
        return Mathf.Abs(l.x) < doorWidth * 0.5f + 4f && Mathf.Abs(l.z) < doorApproachDepth;
    }

    public bool TryManualOpen(TruckEntity truck)
    {
        if (!CanManualOpen(truck)) return false;
        doorManualTimer = doorManualSeconds;
        return true;
    }

    // Enemies near the door (or inside the walls) keep it shut. Same idea as the base gate, with its own radius and hysteresis.
    void RefreshDoorLock(Vector3 doorLocal)
    {
        doorEnemyTimer = 0.2f;
        bool was = doorLocked;
        doorLocked = false;
        if (baseCtl == null) baseCtl = GetComponentInParent<BaseController>() ?? FindFirstObjectByType<BaseController>();
        var bc = baseCtl;
        if (bc != null && bc.Invaded) { doorLocked = true; return; }
        var ants = AntManager.Instance;
        if (ants == null) return;
        Vector3 c = transform.TransformPoint(doorLocal);
        float r = doorEnemyRadius + (was ? 10f : 0f);
        var list = ants.Alive;
        for (int i = 0; i < list.Count; i++)
        {
            Vector3 d = list[i].position - c;
            if (d.x * d.x + d.z * d.z < r * r) { doorLocked = true; return; }
        }
    }

    // Each leaf slides away from the middle of the opening (whichever side its name says).
    void MoveLeaf(Transform leaf, Rigidbody body, Vector3 closed, float width)
    {
        if (leaf == null) return;
        float dir = closed.x >= 0f ? 1f : -1f;
        Vector3 target = transform.TransformPoint(closed + Vector3.right * dir * width * Mathf.SmoothStep(0f, 1f, doorOpen));
        if (body != null) body.MovePosition(target);
        else leaf.position = target;
    }

    // Parts between the camera and the local truck cast shadows only (the hall stays lit like before).
    void UpdateCutaway()
    {
        var game = GameManager.Instance;
        var cam = Camera.main;
        var truck = game != null ? game.LocalTruck : null;
        bool active = cam != null && truck != null && truck.isActiveAndEnabled;
        Vector3 from = active ? cam.transform.position : Vector3.zero;
        Vector3 to = active ? truck.transform.position + Vector3.up * 1.5f : Vector3.zero;
        Vector3 dir = to - from;
        float length = dir.magnitude;
        bool near = active && (IsInside(to) || IsInside(from) || (transform.position - to).sqrMagnitude < 60f * 60f);
        var ray = new Ray(from, length > 0.001f ? dir / length : Vector3.forward);
        foreach (var r in cutaway)
        {
            if (r == null) continue;
            bool hide = near && r.bounds.IntersectRay(ray, out float d) && d < length && !r.bounds.Contains(from);
            if (hide == hidden.Contains(r)) continue;
            if (hide) hidden.Add(r);
            else hidden.Remove(r);
            r.shadowCastingMode = hide ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        }
    }
}
