using UnityEngine;

// The base's fuel station: a canopy over a pump lane with two pumps and a tank on a cradle behind
// them. A truck that stops in the lane (slow, inside the zone) is refilled through WorldActions
// (a full tank takes refuelSeconds whatever its size). Built at runtime from the Blender model
// (a model whose name starts with FuelStation) or from placeholder boxes / cylinders while it is
// missing. Brief: Docs/Blender/FUEL_BRIEF.md. Local axes: pumps on +X, the lane runs along Z.
public class FuelStation : MonoBehaviour
{
    [Header("Service zone (station-local, metres)")]
    public Vector3 zoneCenter = new Vector3(-3.2f, 0f, 0f);
    public Vector2 zoneHalfSize = new Vector2(3.2f, 8f);
    [Tooltip("Faster than this (m/s) and the pump does not engage.")]
    public float maxSpeed = 5f;

    [Header("Service")]
    [Tooltip("Seconds from empty to full, whatever the tank size.")]
    public float refuelSeconds = 8f;
    [Tooltip("Biomass per litre taken from the base storage. 0 = free, so a broke player is never stranded.")]
    public float pricePerLitre = 0f;

    [Header("Models (Assets/Models/Base/FuelStation); placeholders when empty")]
    public GameObject[] models = new GameObject[0];
    public Material concreteMaterial, steelMaterial, canopyMaterial, accentMaterial, pumpMaterial, glassMaterial;

    public BaseController baseController;
    float owedCost;

    public bool InZone(Vector3 world)
    {
        Vector3 l = transform.InverseTransformPoint(world) - zoneCenter;
        return Mathf.Abs(l.x) < zoneHalfSize.x && Mathf.Abs(l.z) < zoneHalfSize.y;
    }

    void Awake() => Build();

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        foreach (var truck in TruckEntity.All)
        {
            if (truck.Fuel == null || !truck.IsAlive || truck.Speed > maxSpeed || !InZone(truck.transform.position)) continue;
            if (baseController != null && baseController.Invaded) continue;
            float want = truck.Fuel.Capacity / Mathf.Max(0.5f, refuelSeconds) * dt;
            want = Mathf.Min(want, truck.Fuel.Capacity - truck.Fuel.Amount);
            if (want <= 0f) continue;
            if (pricePerLitre > 0f && baseController != null)
            {
                owedCost += want * pricePerLitre;
                int whole = Mathf.FloorToInt(owedCost);
                if (whole > 0)
                {
                    if (!baseController.TrySpend(whole)) continue;
                    owedCost -= whole;
                }
            }
            WorldActions.Refuel(truck.Id, want);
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
        if (!fromModels) BuildPlaceholder(visuals);

        // Solid parts (the model's COL_<name> empties are boxes, scale = half size).
        var colliders = new GameObject("Colliders").transform;
        colliders.SetParent(transform, false);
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
            ColliderBox(colliders, "PumpA", new Vector3(4.2f, 0.8f, -2.2f), new Vector3(0.9f, 1.6f, 0.7f));
            ColliderBox(colliders, "PumpB", new Vector3(4.2f, 0.8f, 2.2f), new Vector3(0.9f, 1.6f, 0.7f));
            ColliderBox(colliders, "Tank", new Vector3(7.6f, 1.3f, 0f), new Vector3(2.6f, 2.6f, 7.4f));
        }
    }

    static void ColliderBox(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var go = new GameObject("COL_" + name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.AddComponent<BoxCollider>().size = size;
    }

    void BuildPlaceholder(Transform root)
    {
        // Concrete apron with a kerb, the pump island and painted lane edges.
        Prim(root, PrimitiveType.Cube, "FuelStation_Apron", new Vector3(1f, 0.04f, 0f), new Vector3(15f, 0.08f, 18f), concreteMaterial);
        Prim(root, PrimitiveType.Cube, "FuelStation_Island", new Vector3(4.2f, 0.12f, 0f), new Vector3(1.6f, 0.24f, 8f), concreteMaterial);
        foreach (var x in new[] { -1.6f, 2.6f })
            Prim(root, PrimitiveType.Cube, "FuelStation_LaneEdge", new Vector3(x, 0.09f, 0f), new Vector3(0.2f, 0.02f, 16f), accentMaterial);

        // Canopy: four steel columns and a flat roof with a hazard edge.
        // (Over the pump island only: the camera looks down on the lane, a roof there would hide the truck.)
        foreach (var x in new[] { 3.2f, 5.6f })
            foreach (var z in new[] { -6.5f, 6.5f })
                Prim(root, PrimitiveType.Cylinder, "FuelStation_Column", new Vector3(x, 2.4f, z), new Vector3(0.35f, 2.4f, 0.35f), steelMaterial);
        Prim(root, PrimitiveType.Cube, "FuelStation_Roof", new Vector3(4.4f, 4.9f, 0f), new Vector3(3.2f, 0.3f, 15f), canopyMaterial);
        Prim(root, PrimitiveType.Cube, "FuelStation_RoofEdge", new Vector3(4.4f, 4.7f, 0f), new Vector3(3.4f, 0.12f, 15.2f), accentMaterial);

        // Two pumps on the island: body, display, nozzle holster and a hose loop.
        foreach (var z in new[] { -2.2f, 2.2f })
        {
            Prim(root, PrimitiveType.Cube, "FuelStation_Pump", new Vector3(4.2f, 0.95f, z), new Vector3(0.8f, 1.5f, 0.6f), pumpMaterial);
            Prim(root, PrimitiveType.Cube, "FuelStation_PumpTop", new Vector3(4.2f, 1.78f, z), new Vector3(0.9f, 0.18f, 0.7f), accentMaterial);
            Prim(root, PrimitiveType.Cube, "FuelStation_PumpDisplay", new Vector3(3.78f, 1.3f, z), new Vector3(0.04f, 0.3f, 0.4f), glassMaterial);
            var hose = Prim(root, PrimitiveType.Cylinder, "FuelStation_Hose", new Vector3(3.55f, 0.9f, z + 0.28f), new Vector3(0.07f, 0.55f, 0.07f), steelMaterial);
            hose.transform.localRotation = Quaternion.Euler(0f, 0f, 20f);
        }

        // Tank behind the pumps: a horizontal cylinder on two concrete saddles, with a ladder and a manhole.
        var tank = Prim(root, PrimitiveType.Cylinder, "FuelStation_Tank", new Vector3(7.6f, 1.45f, 0f), new Vector3(2.4f, 3.4f, 2.4f), steelMaterial);
        tank.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        foreach (var z in new[] { -2.4f, 2.4f })
            Prim(root, PrimitiveType.Cube, "FuelStation_Saddle", new Vector3(7.6f, 0.3f, z), new Vector3(2.8f, 0.6f, 0.5f), concreteMaterial);
        Prim(root, PrimitiveType.Cylinder, "FuelStation_Manhole", new Vector3(7.6f, 2.72f, 0f), new Vector3(0.7f, 0.1f, 0.7f), accentMaterial);
        Prim(root, PrimitiveType.Cube, "FuelStation_Ladder", new Vector3(6.35f, 1.4f, 3.2f), new Vector3(0.05f, 2.4f, 0.4f), steelMaterial);

        // Barrels and a sign post on the lane side.
        for (int i = 0; i < 3; i++)
            Prim(root, PrimitiveType.Cylinder, "FuelStation_Barrel", new Vector3(5.6f + (i % 2) * 0.62f, 0.45f, -6.2f - (i / 2) * 0.62f), new Vector3(0.58f, 0.45f, 0.58f), accentMaterial);
        Prim(root, PrimitiveType.Cube, "FuelStation_Sign", new Vector3(3.2f, 3.6f, -6.5f), new Vector3(0.15f, 1f, 1.8f), canopyMaterial);
    }

    static GameObject Prim(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }
}
