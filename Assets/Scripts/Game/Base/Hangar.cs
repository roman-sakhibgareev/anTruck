using System.Collections.Generic;
using UnityEngine;

// The garage: a big drive-through hangar in the middle of the base, a sliding door at each short
// end (+Z / -Z, in line with the two gates). The truck drives in through either door and
// parks on the turntable; E opens the 3D upgrade view (GarageView), whose camera orbits the
// truck inside the hall. Built at runtime like the walls: from the Blender models (objects
// found by name, see Docs/Blender/HANGAR_BASE_BRIEF.md) or from placeholder boxes while they
// are missing. Colliders are boxes from the dimensions below either way. Door leaves slide
// apart while a truck is near the door. Walls and roof between the camera and the local truck
// switch to shadows-only, so the truck stays visible inside from any camera angle.
public class Hangar : MonoBehaviour
{
    [Header("Dimensions (hangar-local, metres; doors at +Z and -Z)")]
    public Vector3 outerSize = new Vector3(28f, 10f, 38f);
    public float wallThickness = 0.4f;
    public float doorWidth = 14f;
    public float doorHeight = 9f;
    public float turntableRadius = 5.5f;
    [Tooltip("Where the truck parks (turntable centre), facing +Z.")]
    public Vector3 spotLocal = new Vector3(0f, 0.12f, 0f);
    [Tooltip("Size of the Blender hangar model (outside, X x Z). The model is stretched to outerSize and its front wall + doors are mirrored into a second exit (BASE_LAYOUT.md).")]
    public Vector2 modelSize = new Vector2(24f, 30f);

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
    BaseController baseCtl;

    // One sliding door (two leaves) in the +Z or -Z wall.
    class Door
    {
        public float zSign;
        public Transform l, r;
        public Rigidbody bl, br;
        public Vector3 cl, cr;
        public float open, hold, enemyTimer, manual;
        public bool locked;
    }
    readonly List<Door> doors = new List<Door>();

    [Header("Models (Assets/Models/Base/Hangar); placeholders when empty")]
    public GameObject[] models = new GameObject[0];
    public Material wallMaterial, floorMaterial, doorMaterial, roofMaterial, accentMaterial, lampMaterial;

    [Header("Lights")]
    public Color lightColor = new Color(1f, 0.92f, 0.78f);
    public float lightIntensity = 6f;
    public float lightRange = 16f;

    Vector3 stretch = Vector3.one;     // model -> outerSize
    Transform spot;
    readonly List<Renderer> cutaway = new List<Renderer>();
    readonly HashSet<Renderer> hidden = new HashSet<Renderer>();
    float sunFade;

    public Transform Spot => spot;
    public float DoorOpen { get { float m = 0f; foreach (var d in doors) m = Mathf.Max(m, d.open); return m; } }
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

    // Live hangars, for cheap "is this near a hangar" tests (ProjectileSystem skips its hangar raycast otherwise).
    public static readonly List<Hangar> All = new List<Hangar>();
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    // Whole building with a margin (walls, roof, open doors), recomputed at most once per frame.
    int outerFrame = -1;
    Bounds outer;
    public Bounds OuterBounds
    {
        get
        {
            if (outerFrame != Time.frameCount)
            {
                outerFrame = Time.frameCount;
                outer = InteriorBounds;
                outer.Expand(wallThickness * 2f + 6f);
            }
            return outer;
        }
    }

    // Over or beside the hall (height ignored: the top-down camera hangs high above it).
    bool NearHall(Vector3 world)
    {
        var b = OuterBounds;
        return world.x > b.min.x && world.x < b.max.x && world.z > b.min.z && world.z < b.max.z;
    }

    public bool IsInside(Vector3 world)
    {
        Vector3 l = transform.InverseTransformPoint(world);
        // Height too: the test polygon (y=600) lies right above the base, and a truck up there counted as in the hangar
        // (InGarage; its guns refused every ant outside the hangar footprint).
        return Mathf.Abs(l.x) < outerSize.x * 0.5f - wallThickness && Mathf.Abs(l.z) < outerSize.z * 0.5f - wallThickness
            && l.y > -5f && l.y < outerSize.y + 5f;
    }

    void Awake()
    {
        Build();
        TyreTracks.RegisterNoTrackZone(InteriorBounds);
    }

    // Garage tier 2 (BASE_UPGRADES.md): the wall parts get the reinforced panel texture; tier 1 clears it again.
    public void SetTier(int tier)
    {
        var block = new MaterialPropertyBlock();
        if (tier >= 2)
        {
            BasePaint.FillGaragePanels(block);
            block.SetColor(Shader.PropertyToID("_BaseColor"), new Color(0.78f, 0.84f, 0.92f, 1f));
        }
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            bool wall = false;
            for (var t = r.transform; t != null && t != transform; t = t.parent)
                if (t.name.StartsWith("Hangar_Wall")) { wall = true; break; }
            if (!wall) continue;
            if (tier >= 2) r.SetPropertyBlock(block); else r.SetPropertyBlock(null);
        }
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
        if (fromModels) AdaptModel(visuals);
        else BuildPlaceholder(visuals);

        float hx = outerSize.x * 0.5f, hz = outerSize.z * 0.5f, h = outerSize.y, t = wallThickness;
        var colliders = new GameObject("Colliders").transform;
        colliders.SetParent(transform, false);
        // The model's COL_Prop_* empties are boxes (scale = half size), moved with the stretch. The
        // walls are always boxes from the dimensions: the model's COL_Wall_* only fit one door.
        foreach (var c in GetComponentsInChildren<Transform>())
        {
            if (!c.name.StartsWith("COL_Prop")) continue;
            var go = new GameObject(c.name);
            go.transform.SetParent(colliders, false);
            Vector3 lp = transform.InverseTransformPoint(c.position);
            // Never let a model prop collider stand in a door lane (the stretch/mirror moved some into the doorway).
            Vector3 sp = Vector3.Scale(lp, stretch);
            float reach = Mathf.Max(c.localScale.x, c.localScale.z);
            if (Mathf.Abs(sp.x) - reach < doorWidth * 0.5f + 0.5f && Mathf.Abs(sp.z) + reach > hz - 9f) { Destroy(go); continue; }
            go.transform.SetPositionAndRotation(transform.TransformPoint(Vector3.Scale(lp, stretch)), c.rotation);
            go.AddComponent<BoxCollider>().size = c.localScale * 2f;
        }
        ColliderBox(colliders, "Left", new Vector3(-hx + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, outerSize.z));
        ColliderBox(colliders, "Right", new Vector3(hx - t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, outerSize.z));
        float side = (outerSize.x - doorWidth) * 0.5f;
        foreach (float zs in new[] { 1f, -1f })
        {
            ColliderBox(colliders, zs > 0f ? "FrontL" : "RearL", new Vector3(-hx + side * 0.5f, h * 0.5f, zs * (hz - t * 0.5f)), new Vector3(side, h, t));
            ColliderBox(colliders, zs > 0f ? "FrontR" : "RearR", new Vector3(hx - side * 0.5f, h * 0.5f, zs * (hz - t * 0.5f)), new Vector3(side, h, t));
            // Lintel above the opening.
            ColliderBox(colliders, zs > 0f ? "FrontTop" : "RearTop", new Vector3(0f, (h + doorHeight) * 0.5f, zs * (hz - t * 0.5f)), new Vector3(doorWidth, Mathf.Max(0.1f, h - doorHeight), t));
        }
        // The floor slab ends in a vertical lip at each doorway (its top is ~0.1 m above the ground): the truck snagged on it.
        // A short wedge ramp in front of each door lets the wheels roll up.
        const float sillTop = 0.11f, rampLen = 1.4f, rampThick = 0.1f;
        float slope = Mathf.Atan2(sillTop, rampLen) * Mathf.Rad2Deg;
        float slopeLen = Mathf.Sqrt(rampLen * rampLen + sillTop * sillTop);
        foreach (float zs in new[] { 1f, -1f })
        {
            var ramp = new GameObject(zs > 0f ? "SillRampFront" : "SillRampRear").transform;
            ramp.SetParent(colliders, false);
            var rot = Quaternion.Euler(zs * slope, 0f, 0f);
            Vector3 mid = new Vector3(0f, sillTop * 0.5f, zs * (hz + rampLen * 0.5f));
            ramp.localRotation = rot;
            ramp.localPosition = mid - rot * Vector3.up * (rampThick * 0.5f);
            var box = ramp.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(doorWidth + 2f, rampThick, slopeLen);
        }
        // Wheels ride on the modelled floor slab and the turntable (a ramped disc), not through them.
        foreach (var name in new[] { "Hangar_Floor", "Hangar_Turntable" })
        {
            var part = fromModels ? FindPart(name) : null;
            // The base Pad (top at y = 0.06) runs under the hangar; the slab's top is at the same
            // height, so the two grey surfaces z-fought. Lift slab and turntable clear of it.
            if (part != null) part.position += Vector3.up * 0.02f;
            // The base Pad material carries a depth offset (Ps1Style overlay rule) that pulls it in front of anything
            // a few cm above it at a distance, so the pad bled through the slab. Give the slab a stronger offset.
            // The materials are only converted to Ps1/Lit later (Ps1WorldApplier, which also resets the offset),
            // so the offset is applied from Update once they are converted.
            if (part != null) floorRenderers.AddRange(part.GetComponentsInChildren<Renderer>());
            var mf = part != null ? part.GetComponent<MeshFilter>() : null;
            if (mf != null && mf.sharedMesh != null && part.GetComponent<Collider>() == null)
                part.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        }

        doors.Clear();
        AddDoor(1f, "Hangar_Door_L", "Hangar_Door_R");
        AddDoor(-1f, "Hangar_Door_RL", "Hangar_Door_RR");

        spot = new GameObject("Spot").transform;
        spot.SetParent(transform, false);
        spot.localPosition = spotLocal;
        spot.localRotation = Quaternion.identity;

        foreach (var name in new[] { "Hangar_Roof", "Hangar_Wall_Back", "Hangar_Wall_L", "Hangar_Wall_R", "Hangar_Wall_Front", "Hangar_Wall_Rear", "Hangar_DoorRail", "Hangar_DoorRail_Rear", "Hangar_Crane", "Hangar_Lamps" })
        {
            var part = FindPart(name);
            if (part != null) cutaway.AddRange(part.GetComponentsInChildren<Renderer>());
        }
        foreach (var d in doors)
        {
            if (d.l != null) cutaway.AddRange(d.l.GetComponentsInChildren<Renderer>());
            if (d.r != null) cutaway.AddRange(d.r.GetComponentsInChildren<Renderer>());
        }

        BuildLights(fromModels);
    }

    void AddDoor(float zSign, string nameL, string nameR)
    {
        var d = new Door { zSign = zSign, l = FindPart(nameL), r = FindPart(nameR) };
        SetupDoor(d.l, out d.bl, out d.cl);
        SetupDoor(d.r, out d.br, out d.cr);
        doors.Add(d);
    }

    // The Blender hangar has one door (+Z) and a back wall. Stretch it to outerSize (parts of the
    // hall scaled, the front wall group only widened and moved out) and mirror the front wall,
    // door leaves and rail to the -Z end as the second exit. The turntable moves to the middle.
    void AdaptModel(Transform visuals)
    {
        float sx = outerSize.x / modelSize.x, sz = outerSize.z / modelSize.y;
        stretch = new Vector3(sx, 1f, sz);
        Transform Wrap(string name, Vector3 scale, Vector3 pos, params string[] parts)
        {
            var w = new GameObject(name + "_Stretch").transform;
            w.SetParent(visuals, false);
            foreach (var p in parts)
            {
                var part = FindPart(p);
                if (part != null) part.SetParent(w, true);
            }
            w.localScale = scale;
            w.localPosition = pos;
            return w;
        }
        Wrap("Hall", new Vector3(sx, 1f, sz), Vector3.zero, "Hangar_Floor", "Hangar_Wall_L", "Hangar_Wall_R", "Hangar_Roof", "Hangar_Props", "Hangar_Lamps");
        Wrap("Crane", new Vector3(sx, 1f, 1f), Vector3.zero, "Hangar_Crane");
        var crane = FindPart("Hangar_Crane");
        if (crane != null) crane.position = new Vector3(crane.position.x, crane.position.y, crane.position.z * sz);
        var back = FindPart("Hangar_Wall_Back");
        if (back != null) back.gameObject.SetActive(false);
        var table = FindPart("Hangar_Turntable");
        if (table != null) table.position += new Vector3(0f, 0f, -modelSpotZ);
        float dz = outerSize.z * 0.5f - modelSize.y * 0.5f;
        var front = Wrap("Front", new Vector3(sx, 1f, 1f), new Vector3(0f, 0f, dz), "Hangar_Wall_Front", "Hangar_Door_L", "Hangar_Door_R", "Hangar_DoorRail");
        var rear = Instantiate(front.gameObject, visuals, false).transform;
        rear.name = "Rear_Stretch";
        rear.localRotation = Quaternion.Euler(0f, 180f, 0f);
        rear.localPosition = new Vector3(0f, 0f, -dz);
        foreach (Transform c in rear)
        {
            if (c.name.StartsWith("Hangar_Wall_Front")) c.name = "Hangar_Wall_Rear";
            else if (c.name.StartsWith("Hangar_Door_L")) c.name = "Hangar_Door_RL";
            else if (c.name.StartsWith("Hangar_Door_R")) c.name = "Hangar_Door_RR";
            else if (c.name.StartsWith("Hangar_DoorRail")) c.name = "Hangar_DoorRail_Rear";
        }
    }
    const float modelSpotZ = -3f;     // turntable centre in the Blender model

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

    void BuildLights(bool fromModels)
    {
        var markers = new List<Vector3>();
        for (int i = 1; i <= 16; i++)
        {
            var m = FindPart("Hangar_Light_" + i);
            if (m != null) markers.Add(Vector3.Scale(transform.InverseTransformPoint(m.position), stretch));
        }
        if (markers.Count == 0)
        {
            // Two rows of four over the hall.
            float y = outerSize.y - 2.2f;
            foreach (float x in new[] { -5.5f, 5.5f })
                foreach (float z in new[] { -12f, -4f, 4f, 12f })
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
        // Visual only (wheels ride the terrain): top 3.5 cm, just above the 1.5 cm base pad.
        Box(root, "Hangar_Floor", new Vector3(0f, 0.025f, 0f), new Vector3(outerSize.x, 0.02f, outerSize.z), floorMaterial);
        Box(root, "Hangar_Wall_L", new Vector3(-hx + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, outerSize.z), wall);
        Box(root, "Hangar_Wall_R", new Vector3(hx - t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, outerSize.z), wall);
        float side = (outerSize.x - doorWidth) * 0.5f;
        float leaf = doorWidth * 0.5f + 0.05f;
        // Both ends: wall with the door opening, door leaves just outside, rail.
        foreach (float zs in new[] { 1f, -1f })
        {
            var front = new GameObject(zs > 0f ? "Hangar_Wall_Front" : "Hangar_Wall_Rear").transform;
            front.SetParent(root, false);
            Box(front, "Left", new Vector3(-hx + side * 0.5f, h * 0.5f, zs * (hz - t * 0.5f)), new Vector3(side, h, t), wall);
            Box(front, "Right", new Vector3(hx - side * 0.5f, h * 0.5f, zs * (hz - t * 0.5f)), new Vector3(side, h, t), wall);
            Box(front, "Lintel", new Vector3(0f, (h + doorHeight) * 0.5f, zs * (hz - t * 0.5f)), new Vector3(doorWidth, h - doorHeight, t), wall);
            foreach (float s in new[] { -1f, 1f })
            {
                string n = zs > 0f ? (s < 0f ? "Hangar_Door_L" : "Hangar_Door_R") : (s < 0f ? "Hangar_Door_RL" : "Hangar_Door_RR");
                Box(root, n, new Vector3(s * leaf * 0.5f, (doorHeight + 0.1f) * 0.5f, zs * (hz + 0.2f)), new Vector3(leaf, doorHeight + 0.1f, 0.25f), doorMaterial);
            }
            Box(root, zs > 0f ? "Hangar_DoorRail" : "Hangar_DoorRail_Rear", new Vector3(0f, doorHeight + 0.25f, zs * (hz + 0.25f)), new Vector3(outerSize.x, 0.25f, 0.3f), accentMaterial);
        }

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
        // Gable triangles approximated by a stepped fill at both ends.
        for (int i = 0; i < 4; i++)
        {
            float k = (i + 0.5f) / 4f;
            float w = outerSize.x * (1f - k);
            float y = h + rise * k;
            Box(roof, "GableF" + i, new Vector3(0f, y - rise / 8f, hz - t * 0.5f), new Vector3(w, rise / 4f, t), wall);
            Box(roof, "GableB" + i, new Vector3(0f, y - rise / 8f, -hz + t * 0.5f), new Vector3(w, rise / 4f, t), wall);
        }

        var table = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        table.name = "Hangar_Turntable";
        Destroy(table.GetComponent<Collider>());
        table.transform.SetParent(root, false);
        table.transform.localPosition = new Vector3(spotLocal.x, 0.04f, spotLocal.z);
        table.transform.localScale = new Vector3(turntableRadius * 2f, 0.01f, turntableRadius * 2f);
        if (accentMaterial != null) table.GetComponent<Renderer>().sharedMaterial = accentMaterial;

        // Crane beam across the hall and a few wall-side blocks (benches, drums).
        var crane = new GameObject("Hangar_Crane").transform;
        crane.SetParent(root, false);
        Box(crane, "Beam", new Vector3(0f, 8.6f, -8f), new Vector3(outerSize.x - 1f, 0.6f, 0.7f), accentMaterial);
        Box(crane, "Hoist", new Vector3(2f, 8.1f, -8f), new Vector3(0.9f, 0.6f, 0.9f), doorMaterial);
        var props = new GameObject("Hangar_Props").transform;
        props.SetParent(root, false);
        for (int i = 0; i < 4; i++)
        {
            Box(props, "BenchL" + i, new Vector3(-hx + 1.2f, 0.5f, -12f + i * 8f), new Vector3(1.6f, 1f, 3f), doorMaterial);
            Box(props, "BenchR" + i, new Vector3(hx - 1.2f, 0.5f, -12f + i * 8f), new Vector3(1.6f, 1f, 3f), doorMaterial);
        }
        var lamps = new GameObject("Hangar_Lamps").transform;
        lamps.SetParent(root, false);
        foreach (float x in new[] { -5.5f, 5.5f })
            foreach (float z in new[] { -12f, -4f, 4f, 12f })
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

    readonly List<Renderer> floorRenderers = new List<Renderer>();

    // Pull the floor slab and turntable in front of the base Pad (its material has a -1/-2 depth offset) once their
    // materials are Ps1/Lit. Own material instances, so nothing else picks the offset up.
    void ApplyFloorOffset()
    {
        foreach (var r in floorRenderers)
            if (r != null)
                foreach (var m in r.sharedMaterials)
                    if (!Ps1Style.IsPs1(m)) return;   // not converted yet, try next frame
        foreach (var r in floorRenderers)
        {
            if (r == null) continue;
            foreach (var m in r.materials)
                if (m != null && m.HasProperty("_OffsetFactor")) { m.SetFloat("_OffsetFactor", -3f); m.SetFloat("_OffsetUnits", -6f); }
        }
        floorRenderers.Clear();
    }

    void Update()
    {
        if (floorRenderers.Count > 0) ApplyFloorOffset();
        float dt = Time.deltaTime;
        if (dt > 0f) UpdateDoor(dt);
        UpdateCutaway();
        UpdateSun(Time.unscaledDeltaTime);   // the garage pauses the world; the inside light must still settle
    }

    // The roof shadows the whole hall from the sun, but the shadow map shimmers there (stripy light
    // patches popping in while the camera moves). Inside, the sun fades out and the hall lamps light it.
    void UpdateSun(float dt)
    {
        var cam = Camera.main;
        if (cam == null) return;
        // The garage camera often sits behind the walls, so the truck counts too.
        var game = GameManager.Instance;
        var local = game != null ? game.LocalTruck : null;
        // A camera outside and away from the hall keeps its shadows even when the truck is in the hall.
        bool inside = IsInside(cam.transform.position)
            || (local != null && IsInside(local.transform.position) && NearHall(cam.transform.position));
        sunFade = Mathf.MoveTowards(sunFade, inside ? 1f : 0f, dt / 0.4f);
        // With the day-night cycle running, it owns the sun's intensity and applies this fade itself.
        if (DayNightCycle.Instance != null) DayNightCycle.Instance.IndoorFade = sunFade;
        // The sun's colour and intensity stay as they are (no colour change in the hall); the cycle only drops the shadows.
    }

    Vector3 DoorCenter(Door d) => new Vector3(0f, 0f, d.zSign * outerSize.z * 0.5f);

    void UpdateDoor(float dt)
    {
        float leaf = doorWidth * 0.5f + 0.05f;
        foreach (var d in doors)
        {
            bool want = false;
            Vector3 doorCenter = DoorCenter(d);
            d.enemyTimer -= dt;
            if (d.enemyTimer <= 0f) RefreshDoorLock(d);
            if (d.manual > 0f) { d.manual -= dt; want = true; }
            foreach (var truck in TruckEntity.All)
            {
                if (!truck.IsAlive) continue;
                Vector3 l = transform.InverseTransformPoint(truck.transform.position) - doorCenter;
                float speed = truck.Car != null ? truck.Car.SpeedKmh / 3.6f : 0f;
                float margin = d.open > 0f ? 2f : 0f; // no flicker on the zone edge while moving
                bool near = Mathf.Abs(l.x) < doorWidth * 0.5f + 4f + speed * 0.25f + margin
                    && Mathf.Abs(l.z) < doorApproachDepth + speed * doorLeadSeconds + margin;
                // A truck standing in the doorway keeps it open even when locked (never crush it).
                bool inDoorway = Mathf.Abs(l.x) < doorWidth * 0.5f + 1f && Mathf.Abs(l.z) < 4f;
                if (inDoorway || (near && !d.locked)) want = true;
            }
            if (want) d.hold = doorCloseDelay;
            else { d.hold -= dt; want = d.hold > 0f; }
            d.open = Mathf.MoveTowards(d.open, want ? 1f : 0f, doorOpenSpeed / leaf * dt);
            MoveLeaf(d.l, d.bl, d.cl, leaf, d.open);
            MoveLeaf(d.r, d.br, d.cr, leaf, d.open);
        }
    }

    // A door is locked by enemies and the truck (outside the garage) stands in its approach zone: HUD shows "E - open".
    Door ManualDoorFor(TruckEntity truck)
    {
        if (truck == null || !truck.IsAlive || truck.InGarage) return null;
        foreach (var d in doors)
        {
            if (!d.locked || d.open > 0.05f) continue;
            Vector3 l = transform.InverseTransformPoint(truck.transform.position) - DoorCenter(d);
            if (Mathf.Abs(l.x) < doorWidth * 0.5f + 4f && Mathf.Abs(l.z) < doorApproachDepth) return d;
        }
        return null;
    }

    public bool CanManualOpen(TruckEntity truck) => ManualDoorFor(truck) != null;

    public bool TryManualOpen(TruckEntity truck)
    {
        var d = ManualDoorFor(truck);
        if (d == null) return false;
        d.manual = doorManualSeconds;
        return true;
    }

    // Enemies near the door (or inside the walls) keep it shut. Same idea as the base gate, with its own radius and hysteresis.
    void RefreshDoorLock(Door d)
    {
        d.enemyTimer = 0.2f;
        bool was = d.locked;
        d.locked = false;
        if (baseCtl == null) baseCtl = GetComponentInParent<BaseController>() ?? FindFirstObjectByType<BaseController>();
        var bc = baseCtl;
        if (bc != null && bc.Invaded) { d.locked = true; return; }
        var ants = AntManager.Instance;
        if (ants == null) return;
        Vector3 c = transform.TransformPoint(DoorCenter(d));
        float r = doorEnemyRadius + (was ? 10f : 0f);
        var list = ants.Alive;
        for (int i = 0; i < list.Count; i++)
        {
            Vector3 dd = list[i].position - c;
            if (dd.x * dd.x + dd.z * dd.z < r * r) { d.locked = true; return; }
        }
    }

    // Each leaf slides away from the middle of the opening (whichever side its name says).
    void MoveLeaf(Transform leaf, Rigidbody body, Vector3 closed, float width, float open)
    {
        if (leaf == null) return;
        float dir = closed.x >= 0f ? 1f : -1f;
        Vector3 target = transform.TransformPoint(closed + Vector3.right * dir * width * Mathf.SmoothStep(0f, 1f, open));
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
