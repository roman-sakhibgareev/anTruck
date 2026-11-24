using System;
using UnityEngine;

// Small procedural fallbacks; authored models may be supplied through Resources/SupaCards.
public static class SupaCardModels
{
    public const string EscapeId = "EmergencyBuggy";
    public static readonly TruckSpec EscapeSpec = new TruckSpec
    {
        id = EscapeId, name = "Аварийная машина", engineName = "Аварийный двигатель", year = 1975,
        massKg = 900f, topSpeedKmh = 65f, powerHp = 60f, gears = 4, cylinders = 4, redlineRpm = 4500f,
        fuelLiters = 40f, displacementL = 1.5f, torqueNm = 105f, torqueRpm = 2500f, ratedRpm = 4000f,
        sfcLitresPerHpHour = 0.33f, halfWidth = 0.78f, zFront = 1.5f, zRear = -1.5f,
        height = 1.5f, cabRoof = 1.5f, cabRear = -0.7f, windshield = 0.5f, rearAxleZ = -0.95f,
        allWheelDrive = true, vee = false, coverSize = 'S',
    };
    static Material steel, rubber, amber;
    static Material Mat(ref Material field, Color color)
    {
        if (field == null)
        {
            field = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            field.color = color;
        }
        return field;
    }
    static Material Steel => Mat(ref steel, new Color(0.32f, 0.30f, 0.20f));
    static Material Rubber => Mat(ref rubber, new Color(0.07f, 0.07f, 0.06f));
    static Material Amber => Mat(ref amber, new Color(0.95f, 0.58f, 0.08f));

    public static GameObject Part(string name, Transform parent, Vector3 position, Vector3 size, bool yellow = false)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name; go.transform.SetParent(parent, false);
        go.transform.localPosition = position; go.transform.localScale = size;
        var collider = go.GetComponent<Collider>(); collider.enabled = false; UnityEngine.Object.Destroy(collider);
        go.GetComponent<Renderer>().sharedMaterial = yellow ? Amber : Steel;
        return go;
    }

    public static GameObject ScrapPanel(Transform parent, Vector3 p, float side)
    {
        var prefab = Resources.Load<GameObject>("SupaCards/ScrapPanel");
        var go = prefab != null ? UnityEngine.Object.Instantiate(prefab, parent) : Part("ScrapPanel", parent, p, new Vector3(0.08f, 0.6f, 0.85f));
        go.transform.localPosition = p;
        go.transform.localRotation = Quaternion.Euler(0f, 0f, side * 8f);
        return go;
    }

    public static GameObject Decoy(Vector3 p)
    {
        var prefab = Resources.Load<GameObject>("SupaCards/Decoy");
        var root = prefab != null ? UnityEngine.Object.Instantiate(prefab) : new GameObject("FalseConvoy");
        root.transform.position = p;
        if (prefab == null)
        {
            Part("Speaker", root.transform, Vector3.up * 0.45f, new Vector3(0.9f, 0.65f, 0.7f));
            Part("Antenna", root.transform, Vector3.up * 1.1f, new Vector3(0.05f, 1f, 0.05f));
            Part("Beacon", root.transform, Vector3.up * 1.65f, Vector3.one * 0.18f, true);
        }
        return root;
    }

    public static void AppendEscapeVariant(TruckChassis chassis)
    {
        foreach (var v in chassis.variants) if (v.id == EscapeId) return;
        var model = new GameObject(EscapeId); model.transform.SetParent(chassis.transform, false);
        var prefab = Resources.Load<GameObject>("SupaCards/EmergencyBuggy");
        if (prefab != null) UnityEngine.Object.Instantiate(prefab, model.transform);
        else
        {
            Part("Floor", model.transform, new Vector3(0f, 0.65f, 0f), new Vector3(1.4f, 0.3f, 2.8f));
            Part("Bonnet", model.transform, new Vector3(0f, 0.95f, 0.9f), new Vector3(1.3f, 0.4f, 0.9f));
            Part("Cab", model.transform, new Vector3(0f, 1.1f, -0.2f), new Vector3(1.25f, 0.7f, 1.1f));
            Part("RescueStripe", model.transform, new Vector3(0f, 1.5f, -0.2f), new Vector3(1f, 0.08f, 0.25f), true);
        }
        var colliders = new GameObject("EmergencyHull"); colliders.transform.SetParent(chassis.transform, false);
        var box = colliders.AddComponent<BoxCollider>(); box.center = new Vector3(0f, 0.9f, 0f); box.size = new Vector3(1.5f, 0.9f, 2.9f);
        var variant = new TruckChassis.Variant
        {
            id = EscapeId, model = model, collidersRoot = colliders.transform,
            hullCenter = box.center, hullSize = box.size, cabRoofHeight = 1.5f,
            mountSets = new[] { new TruckWeapons.MountSet { name = "Аварийная машина", mounts = new Transform[0] } },
        };
        for (int i = 0; i < 4; i++)
        {
            var p = new Vector3((i & 1) == 0 ? -0.73f : 0.73f, 0.36f, i < 2 ? 0.95f : -0.95f);
            var pivot = new GameObject("EmergencyWheelPivot" + i).transform;
            pivot.SetParent(model.transform, false); pivot.localPosition = p;
            var wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wheel.name = "EmergencyWheel" + i; wheel.transform.SetParent(pivot, false);
            wheel.transform.localPosition = Vector3.zero; wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            wheel.transform.localScale = new Vector3(0.68f, 0.13f, 0.68f);
            var c = wheel.GetComponent<Collider>(); c.enabled = false; UnityEngine.Object.Destroy(c);
            wheel.GetComponent<Renderer>().sharedMaterial = Rubber;
            variant.wheelMeshes[i] = pivot; variant.colliderPositions[i] = p; variant.colliderRadius[i] = 0.34f;
        }
        model.SetActive(false); colliders.SetActive(false);
        var variants = chassis.variants; Array.Resize(ref variants, variants.Length + 1);
        variants[variants.Length - 1] = variant; chassis.variants = variants;
    }
}
